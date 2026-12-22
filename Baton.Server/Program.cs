using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Baton.Core;
using Baton.Server.Clients.Handlers;
using Baton.Server.Data;
using Baton.Server.Internals;
using Baton.Server.Networks;
using Baton.Server.Networks.Codecs;
using Baton.Server.Services;
using Dignus.Actor.Core;
using Dignus.Actor.Network.Options;
using Dignus.DependencyInjection;
using Dignus.DependencyInjection.Extensions;
using Dignus.Sockets;

namespace Baton.Server
{
    internal static class Program
    {
        private const string LocalOption = "--local";
        private static readonly TimeSpan IdleLimit = TimeSpan.FromMinutes(3);

        private static int Main(string[] arguments)
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            if (arguments.Length != 2)
            {
                return ShowUsage();
            }
            if (Path.IsPathFullyQualified(arguments[0]) == false)
            {
                return ShowUsage();
            }
            var directory = Path.GetFullPath(arguments[0]);
            var localOnly = arguments[1] == LocalOption;
            ushort port = 0;
            if (localOnly == false)
            {
                if (ushort.TryParse(arguments[1], NumberStyles.None, CultureInfo.InvariantCulture, out port) == false)
                {
                    return ShowUsage();
                }
                if (port == 0)
                {
                    return ShowUsage();
                }
                if (Directory.Exists(directory) == false)
                {
                    Console.Error.WriteLine($"작업 폴더를 찾을 수 없습니다. {directory}");
                    return 2;
                }
            }
            BoardServerOptions options = new() { DirectoryPath = directory, IsLocalOnly = localOnly, Port = port };
            try
            {
                using var ownership = ServerOwnership.Take(options);
                Run(options);
                return 0;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SocketException)
            {
                Console.Error.WriteLine($"서버를 시작할 수 없습니다. {exception.Message}");
                return 1;
            }
            catch (Exception exception) when (exception is CryptographicException or JsonException)
            {
                Console.Error.WriteLine($"저장된 서버 인증서와 접속 키를 열 수 없습니다. 새로 만들려면 이 파일을 지우고 다시 실행하세요. {ServerIdentity.PathFor(directory)}");
                return 1;
            }
        }

        private static int ShowUsage()
        {
            Console.Error.WriteLine("사용법: Baton.Server.exe <작업 폴더 절대경로> <포트>");
            Console.Error.WriteLine($"예: Baton.Server.exe \"D:\\QA\\Workspace\" {ConnectionSelection.DefaultPort}");
            return 2;
        }

        private static void Run(BoardServerOptions options)
        {
            ServerIdentity identity;
            var teamKey = string.Empty;
            if (options.IsLocalOnly == true)
            {
                identity = ServerIdentity.Create();
            }
            else
            {
                identity = ServerIdentity.LoadOrCreate(options.DirectoryPath);
                teamKey = identity.Key;
            }
            using var certificate = identity.OpenCertificate();
            using ManualResetEventSlim stopping = new();
            Action requestStop = null;
            if (options.IsLocalOnly == true)
            {
                requestStop = stopping.Set;
            }
            ServerAccess access = new(AccessKey.Create(certificate), teamKey);
            ServiceContainer container = new();
            container.RegisterType(options);
            container.RegisterType(access);
            RegisterDatabase(container);
            RegisterClient(container, requestStop);
            RegisterNetwork(container, certificate);
            var serviceProvider = container.Build();

            using var databasePool = serviceProvider.GetService<DbActorPool>();
            var host = StartHost(serviceProvider, options);
            try
            {
                ServerEndpoint.Publish(options.DirectoryPath, options.Port, access.LocalKey);
                try
                {
                    if (options.IsLocalOnly == true)
                    {
                        WaitUntilIdle(host, stopping);
                    }
                    else
                    {
                        WaitForInterrupt(options, access, stopping);
                    }
                }
                finally
                {
                    ServerEndpoint.Withdraw(options.DirectoryPath);
                }
                // 접수한 저장을 끝낸 뒤 연결을 닫는다.
                databasePool.Dispose();
            }
            finally
            {
                host.Dispose();
            }
        }

        // 여기에 등록한 ActorSystem은 DB 액터만 사용한다. 저장과 이관이 스레드를 오래 차지하므로 세션과 나눈다.
        private static void RegisterDatabase(ServiceContainer container)
        {
            container.RegisterType<ActorSystem, ActorSystem>(LifeScope.Singleton);
            container.RegisterType(provider => new DbActorPool(provider.GetService<ActorSystem>()), LifeScope.Singleton);
            container.RegisterType(provider => provider.GetService<DbActorPool>().GetDbActor(), LifeScope.Transient);
            container.RegisterType(provider => new BoardService(provider.GetService<BoardServerOptions>().DirectoryPath, provider.GetService<DbActor>(), provider.GetService<DbActor>()), LifeScope.Singleton);
        }

        private static void RegisterClient(ServiceContainer container, Action requestStop)
        {
            container.RegisterType(provider => new AuthenticationPacketHandler(provider.GetService<ServerAccess>()), LifeScope.Singleton);
            container.RegisterType(provider => new BoardPacketHandler(provider.GetService<BoardService>()), LifeScope.Singleton);
            container.RegisterType(provider => new AdministrationPacketHandler(provider.GetService<BoardService>(), requestStop), LifeScope.Singleton);
        }

        private static void RegisterNetwork(ServiceContainer container, X509Certificate2 certificate)
        {
            container.RegisterType(provider =>
            {
                SocketOption socketOption = new() { KeepAlive = true, MaxPendingSendBytes = ServerProtocol.HeaderSize + ServerProtocol.MaximumLength };
                return TlsServerOptions.Builder().UseCertificate(certificate).UseSerializer(new MessageSerializer()).UseDecoder(new PacketFramer(provider.GetService<ServerAccess>())).UseSocketOption(socketOption).WithDispatcherThreads(2).Build();
            }, LifeScope.Singleton);
            // 시작에 실패한 호스트는 다시 시작할 수 없으므로 요청할 때마다 새로 만든다.
            container.RegisterType(provider => new BoardHost(provider.GetService<TlsServerOptions>(), provider.GetService<AuthenticationPacketHandler>(), provider.GetService<BoardPacketHandler>(), provider.GetService<AdministrationPacketHandler>()), LifeScope.Transient);
        }

        // Dignus 서버는 자동으로 배정된 포트를 알려 주지 않는다. 로컬 전용 서버는 빈 포트를 먼저 찾고, 그사이 사용되면 다른 포트로 다시 시작한다.
        private static BoardHost StartHost(IServiceProvider serviceProvider, BoardServerOptions options)
        {
            if (options.IsLocalOnly == false)
            {
                return StartHost(serviceProvider, IPAddress.Any, options.Port);
            }
            const int maximumAttempts = 5;
            var attempt = 1;
            while (true)
            {
                using (TcpListener probe = new(IPAddress.Loopback, 0))
                {
                    probe.Start();
                    options.Port = ((IPEndPoint)probe.LocalEndpoint).Port;
                }
                try
                {
                    return StartHost(serviceProvider, IPAddress.Loopback, options.Port);
                }
                catch (SocketException) when (attempt < maximumAttempts)
                {
                    attempt++;
                }
            }
        }

        private static BoardHost StartHost(IServiceProvider serviceProvider, IPAddress address, int port)
        {
            var host = serviceProvider.GetService<BoardHost>();
            try
            {
                host.Start(new IPEndPoint(address, port), 200);
                return host;
            }
            catch (Exception)
            {
                host.Dispose();
                throw;
            }
        }

        private static void WaitUntilIdle(BoardHost host, ManualResetEventSlim stopping)
        {
            var idle = Stopwatch.StartNew();
            while (stopping.Wait(TimeSpan.FromSeconds(5)) == false)
            {
                if (host.ConnectionCount > 0)
                {
                    idle.Restart();
                }
                if (idle.Elapsed >= IdleLimit)
                {
                    return;
                }
            }
        }

        private static void WaitForInterrupt(BoardServerOptions options, ServerAccess access, ManualResetEventSlim stopping)
        {
            Console.CancelKeyPress += (_, arguments) =>
            {
                arguments.Cancel = true;
                stopping.Set();
            };
            Console.WriteLine($"바통 서버를 시작했습니다. 작업 폴더 {options.DirectoryPath}, 포트 {options.Port}");
            Console.WriteLine("아래 접속 키를 팀에 전달하세요. 키가 있으면 모든 티켓을 읽고 바꿀 수 있습니다.");
            Console.WriteLine();
            Console.WriteLine(access.TeamKey);
            Console.WriteLine();
            Console.WriteLine($"키를 바꾸려면 서버를 끄고 이 파일을 지운 뒤 다시 실행하세요. {ServerIdentity.PathFor(options.DirectoryPath)}");
            Console.WriteLine("Ctrl+C를 누르면 서버를 종료합니다.");
            stopping.Wait();
        }
    }
}
