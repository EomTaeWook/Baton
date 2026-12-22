using Baton.Server.Clients;
using Baton.Server.Clients.Handlers;
using Dignus.Actor.Core.DeadLetter;
using Dignus.Actor.Network;
using Dignus.Actor.Network.Options;
using Dignus.Sockets.Interfaces;

namespace Baton.Server.Networks
{
    // 접속을 받아 연결마다 ClientActor를 만든다. 시작에 실패하면 다시 쓰지 않고 새로 만든다.
    internal class BoardHost : TlsServerBase<ClientActor>
    {
        private readonly AuthenticationPacketHandler _authenticationPacketHandler;
        private readonly BoardPacketHandler _boardPacketHandler;
        private readonly AdministrationPacketHandler _administrationPacketHandler;
        private int _connectionCount;

        internal int ConnectionCount => Volatile.Read(ref _connectionCount);

        internal BoardHost(TlsServerOptions options, AuthenticationPacketHandler authenticationPacketHandler, BoardPacketHandler boardPacketHandler, AdministrationPacketHandler administrationPacketHandler) : base(options)
        {
            _authenticationPacketHandler = authenticationPacketHandler;
            _boardPacketHandler = boardPacketHandler;
            _administrationPacketHandler = administrationPacketHandler;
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
    }
}
