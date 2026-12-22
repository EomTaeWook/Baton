using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Dignus.Sockets;
using Dignus.Sockets.Interfaces;
using Dignus.Sockets.Tls;

namespace Baton.Core
{
    // 서버와 맺은 연결 하나다. 끊긴 뒤에는 다시 쓰지 않고 새로 만든다.
    internal class ServerTlsClient : TlsClientBase
    {
        private readonly int _handshakeTimeout;
        private readonly PacketHandler _packetHandler;
        private ISession _session;

        internal ServerTlsClient(ConnectionSelection target, int handshakeTimeout) : this(target, handshakeTimeout, new PacketHandler())
        {
        }

        private ServerTlsClient(ConnectionSelection target, int handshakeTimeout, PacketHandler packetHandler) : base(CreateConfiguration(packetHandler), CreateOptions(target))
        {
            _handshakeTimeout = handshakeTimeout;
            _packetHandler = packetHandler;
        }

        internal ServerResponse Exchange(ServerRequest request, int timeout)
        {
            var packet = Packet.Create(request);
            _packetHandler.StartWaiting();
            var result = _session.Send(packet);
            if (result != SendResult.Success)
            {
                throw new IOException($"서버에 요청을 보낼 수 없습니다. {result}");
            }
            return _packetHandler.WaitForResponse(timeout);
        }

        // Dignus.Sockets의 TLS 인증은 동기 방식이고 시간 제한이 없어 소켓에 지정한다. 이후의 비동기 송수신에는 적용되지 않는다.
        protected override void OnTcpConnected(ISession session)
        {
            var socket = session.GetSocket();
            socket.ReceiveTimeout = _handshakeTimeout;
            socket.SendTimeout = _handshakeTimeout;
        }

        protected override void OnConnected(ISession session)
        {
            _session = session;
        }

        protected override void OnDisconnected(ISession session)
        {
            _packetHandler.Fail(new IOException("서버와 연결이 끊겼습니다."));
        }

        private static SessionConfiguration CreateConfiguration(PacketHandler packetHandler)
        {
            SocketOption socketOption = new() { KeepAlive = true, MaxPendingSendBytes = ServerProtocol.HeaderSize + ServerProtocol.MaximumLength };
            return new(() => new SessionSetup(new PacketSerializer(), new PacketProcessor(packetHandler), []), socketOption);
        }

        private static TlsClientOptions CreateOptions(ConnectionSelection target)
        {
            var fingerprint = AccessKey.ReadFingerprint(target.Key);
            // 서버 인증서는 자체 서명이다. 인증 기관 대신 접속 키에 담긴 지문으로 확인한다.
            return new(target.Host, remoteCertificateValidationCallback: (_, certificate, _, _) => MatchesFingerprint(certificate, fingerprint));
        }

        private static bool MatchesFingerprint(X509Certificate certificate, byte[] fingerprint)
        {
            if (certificate == null)
            {
                return false;
            }
            return CryptographicOperations.FixedTimeEquals(SHA256.HashData(certificate.GetRawCertData()), fingerprint);
        }
    }
}
