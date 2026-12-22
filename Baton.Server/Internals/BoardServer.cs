using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Baton.Core;
using Baton.Server.Clients.Handlers;
using Baton.Server.Data;
using Baton.Server.Enums;
using Baton.Server.Networks;
using Baton.Server.Networks.Codecs;
using Baton.Server.Services;
using Dignus.Actor.Core;
using Dignus.Actor.Network.Options;
using Dignus.DependencyInjection;
using Dignus.DependencyInjection.Extensions;
using Dignus.Sockets;

namespace Baton.Server.Internals
{
    // 작업 폴더 하나의 서버다. 콘솔 프로그램과 팀 서버 창이 함께 쓴다. 정지한 뒤에는 새로 만들어 시작한다.
    internal class BoardServer : IDisposable
    {
        private readonly BoardServerOptions _options;
        private FileStream _ownership;
        private X509Certificate2 _certificate;
        private DbActorPool _databasePool;
        private BoardService _boardService;
        private BoardHost _host;
        private bool _published;

        // 로컬 전용 서버에서는 비어 있다.
        internal string TeamKey { get; private set; } = string.Empty;
        internal int ConnectionCount => _host.ConnectionCount;

        private BoardServer(BoardServerOptions options)
        {
            _options = options;
        }

        // 다른 서버에 자리를 넘길 수 없는 원격 서버는 requestStop에 null을 넘긴다.
        internal static BoardServer Start(BoardServerOptions options, Action requestStop)
        {
            BoardServer server = new(options);
            try
            {
                server.Open(requestStop);
                return server;
            }
            catch (Exception)
            {
                server.Dispose();
                throw;
            }
        }

        // 앱이 조회할 때와 같은 경로로 읽는다. 서버를 실행하는 화면에서 저장할 DB의 상태를 확인할 때 쓴다.
        internal Task<ServerResponse> LoadBoardAsync()
        {
            return _boardService.LoadBoardAsync(AccessRole.Local);
        }

        public void Dispose()
        {
            try
            {
                if (_published == true)
                {
                    ServerEndpoint.Withdraw(_options.DirectoryPath);
                }
            }
            finally
            {
                // 접수한 저장을 끝낸 뒤 연결을 닫는다.
                _databasePool?.Dispose();
                _host?.Dispose();
                _certificate?.Dispose();
                _ownership?.Dispose();
            }
        }

        // 다른 PC에서 접속할 수 있는 주소다. 게이트웨이가 없는 가상 어댑터는 뺀다.
        internal static List<string> FindAddresses()
        {
            List<string> addresses = new();
            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (adapter.OperationalStatus != OperationalStatus.Up)
                {
                    continue;
                }
                var properties = adapter.GetIPProperties();
                if (properties.GatewayAddresses.Count == 0)
                {
                    continue;
                }
                addresses.AddRange(properties.UnicastAddresses.Where(unicast => unicast.Address.AddressFamily == AddressFamily.InterNetwork).Select(unicast => unicast.Address.ToString()));
            }
            addresses.Add(Environment.MachineName);
            return addresses;
        }

        private void Open(Action requestStop)
        {
            _ownership = ServerOwnership.Take(_options);
            OpenIdentity();
            ServerAccess access = new(AccessKey.Create(_certificate), TeamKey);
            ServiceContainer container = new();
            container.RegisterType(_options);
            container.RegisterType(access);
            RegisterDatabase(container);
            RegisterClient(container, requestStop);
            RegisterNetwork(container, _certificate);
            var serviceProvider = container.Build();

            _databasePool = serviceProvider.GetService<DbActorPool>();
            _boardService = serviceProvider.GetService<BoardService>();
            _host = StartHost(serviceProvider, _options);
            ServerEndpoint.Publish(_options.DirectoryPath, _options.Port, access.LocalKey);
            _published = true;
        }

        private void OpenIdentity()
        {
            if (_options.IsLocalOnly == true)
            {
                _certificate = ServerIdentity.Create().OpenCertificate();
                return;
            }
            try
            {
                var identity = ServerIdentity.LoadOrCreate(_options.DirectoryPath);
                _certificate = identity.OpenCertificate();
                TeamKey = identity.Key;
            }
            catch (Exception exception) when (exception is CryptographicException or JsonException)
            {
                throw new IOException($"저장된 서버 인증서와 접속 키를 열 수 없습니다. 새로 만들려면 이 파일을 지우고 다시 시작하세요. {ServerIdentity.PathFor(_options.DirectoryPath)}", exception);
            }
        }

        // 여기에 등록한 ActorSystem은 DB 액터만 사용한다. 저장과 조회가 스레드를 오래 차지하므로 세션과 나눈다.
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
            container.RegisterType(provider => new AdministrationPacketHandler(requestStop), LifeScope.Singleton);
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
    }
}
