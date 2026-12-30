using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Baton.Core;
using Baton.Server.Clients;
using Baton.Server.Clients.Handlers;
using Baton.Server.Data;
using Baton.Server.Enums;
using Baton.Server.Internals;
using Baton.Server.Networks.Codecs;
using Baton.Server.Services;
using Dignus.Actor.Core;
using Dignus.Actor.Core.DeadLetter;
using Dignus.Actor.Network;
using Dignus.Actor.Network.Options;
using Dignus.DependencyInjection;
using Dignus.DependencyInjection.Extensions;
using Dignus.Sockets;
using Dignus.Sockets.Interfaces;

namespace Baton.Server.Networks
{
    // 작업 폴더 하나의 서버다. 접속을 받아 연결마다 ClientActor를 만든다. 앱, MCP, 콘솔 프로그램이 함께 쓴다. 정지한 뒤에는 새로 만들어 시작한다.
    internal class BoardServer : TlsServerBase<ClientActor>, IDisposable
    {
        private readonly BoardServerOptions _options;
        private readonly FileStream _ownership;
        private readonly X509Certificate2 _certificate;
        private readonly DbActorPool _databasePool;
        private readonly BoardService _boardService;
        private readonly AuthenticationPacketHandler _authenticationPacketHandler;
        private readonly BoardPacketHandler _boardPacketHandler;
        private readonly AdministrationPacketHandler _administrationPacketHandler;
        private int _connectionCount;

        // 로컬 전용 서버에서는 비어 있다.
        internal string TeamKey { get; }
        internal int ConnectionCount => Volatile.Read(ref _connectionCount);

        private BoardServer(IServiceProvider serviceProvider, FileStream ownership) : base(serviceProvider.GetService<TlsServerOptions>())
        {
            _options = serviceProvider.GetService<BoardServerOptions>();
            _ownership = ownership;
            _certificate = serviceProvider.GetService<X509Certificate2>();
            _databasePool = serviceProvider.GetService<DbActorPool>();
            _boardService = serviceProvider.GetService<BoardService>();
            _authenticationPacketHandler = serviceProvider.GetService<AuthenticationPacketHandler>();
            _boardPacketHandler = serviceProvider.GetService<BoardPacketHandler>();
            _administrationPacketHandler = serviceProvider.GetService<AdministrationPacketHandler>();
            TeamKey = serviceProvider.GetService<ServerAccess>().TeamKey;
        }

        // 다른 서버에 자리를 넘길 수 없는 원격 서버는 requestStop에 null을 넘긴다.
        internal static BoardServer Start(BoardServerOptions options, Action requestStop)
        {
            var ownership = ServerOwnership.Take(options);
            X509Certificate2 certificate = null;
            DbActorPool databasePool = null;
            BoardServer server = null;
            try
            {
                (certificate, var teamKey) = OpenIdentity(options);
                ServerAccess access = new(AccessKey.Create(certificate), teamKey);
                ServiceContainer container = new();
                container.RegisterType(options);
                container.RegisterType(certificate);
                container.RegisterType(access);
                RegisterDatabase(container);
                RegisterClient(container, requestStop);
                RegisterNetwork(container);
                var serviceProvider = container.Build();

                databasePool = serviceProvider.GetService<DbActorPool>();
                server = Listen(serviceProvider, options, ownership);
                ServerEndpoint.Publish(options.DirectoryPath, options.Port, access.LocalKey);
                return server;
            }
            catch (Exception)
            {
                Release(databasePool, server, certificate, ownership);
                throw;
            }
        }

        // 앱이 조회할 때와 같은 경로로 읽는다. 서버를 실행하는 화면에서 저장할 DB의 상태를 확인할 때 쓴다.
        internal Task<ServerResponse> LoadBoardAsync()
        {
            return _boardService.LoadBoardAsync(AccessRole.Local);
        }

        // 기반 클래스의 Dispose는 연결만 닫는다. 접수한 저장까지 마치도록 이 메서드로 가린다.
        public new void Dispose()
        {
            try
            {
                ServerEndpoint.Withdraw(_options.DirectoryPath);
            }
            finally
            {
                Release(_databasePool, this, _certificate, _ownership);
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

        protected override ClientActor CreateSessionActor()
        {
            return new(_authenticationPacketHandler, _boardPacketHandler, _administrationPacketHandler);
        }

        protected override void OnAccepted(INetworkSessionRef connectedSessionRef)
        {
            Interlocked.Increment(ref _connectionCount);
        }

        protected override void OnDisconnected(INetworkSessionRef disconnectedSessionRef)
        {
            Interlocked.Decrement(ref _connectionCount);
        }

        protected override void OnHandshakeFailed(ISession session, Exception exception)
        {
            Console.Error.WriteLine($"TLS 연결을 완료하지 못했습니다. {exception.Message}");
        }

        protected override void OnDeadLetterMessage(DeadLetterMessage deadLetterMessage)
        {
            Console.Error.WriteLine($"처리하지 못한 요청이 있습니다. {deadLetterMessage.Reason}");
        }

        // 접수한 저장을 끝낸 뒤 연결을 닫는다. 시작하다 실패했으면 그때까지 만든 것만 넘겨받는다.
        private static void Release(DbActorPool databasePool, BoardServer server, X509Certificate2 certificate, FileStream ownership)
        {
            databasePool?.Dispose();
            server?.CloseConnections();
            certificate?.Dispose();
            ownership.Dispose();
        }

        private void CloseConnections()
        {
            base.Dispose();
        }

        private static (X509Certificate2 Certificate, string TeamKey) OpenIdentity(BoardServerOptions options)
        {
            if (options.IsLocalOnly == true)
            {
                return (ServerIdentity.Create().OpenCertificate(), string.Empty);
            }
            try
            {
                var identity = ServerIdentity.LoadOrCreate(options.DirectoryPath);
                return (identity.OpenCertificate(), identity.Key);
            }
            catch (Exception exception) when (exception is CryptographicException or JsonException)
            {
                throw new IOException($"저장된 서버 인증서와 접속 키를 열 수 없습니다. 새로 만들려면 이 파일을 지우고 다시 시작하세요. {ServerIdentity.PathFor(options.DirectoryPath)}", exception);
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

        private static void RegisterNetwork(ServiceContainer container)
        {
            container.RegisterType(provider =>
            {
                SocketOption socketOption = new() { KeepAlive = true, MaxPendingSendBytes = ServerProtocol.HeaderSize + ServerProtocol.MaximumLength };
                return TlsServerOptions.Builder().UseCertificate(provider.GetService<X509Certificate2>()).UseSerializer(new MessageSerializer()).UseDecoder(new PacketFramer(provider.GetService<ServerAccess>())).UseSocketOption(socketOption).WithDispatcherThreads(2).Build();
            }, LifeScope.Singleton);
        }

        // Dignus 서버는 자동으로 배정된 포트를 알려 주지 않는다. 로컬 전용 서버는 빈 포트를 먼저 찾고, 그사이 사용되면 다른 포트로 다시 시작한다.
        private static BoardServer Listen(IServiceProvider serviceProvider, BoardServerOptions options, FileStream ownership)
        {
            if (options.IsLocalOnly == false)
            {
                return Listen(serviceProvider, ownership, IPAddress.Any, options.Port);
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
                    return Listen(serviceProvider, ownership, IPAddress.Loopback, options.Port);
                }
                catch (SocketException) when (attempt < maximumAttempts)
                {
                    attempt++;
                }
            }
        }

        // 시작에 실패한 서버는 다시 시작할 수 없으므로 시도할 때마다 새로 만든다.
        private static BoardServer Listen(IServiceProvider serviceProvider, FileStream ownership, IPAddress address, int port)
        {
            BoardServer server = new(serviceProvider, ownership);
            try
            {
                server.Start(new IPEndPoint(address, port), 200);
                return server;
            }
            catch (Exception)
            {
                server.CloseConnections();
                throw;
            }
        }
    }
}
