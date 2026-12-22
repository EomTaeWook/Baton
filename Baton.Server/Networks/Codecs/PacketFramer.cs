using System.Runtime.CompilerServices;
using Baton.Core;
using Baton.Server.Enums;
using Baton.Server.Internals;
using Baton.Server.Messages;
using Dignus.Actor.Abstractions;
using Dignus.Actor.Network.Codec;
using Dignus.Collections;
using Dignus.Sockets.Interfaces;

namespace Baton.Server.Networks.Codecs
{
    // 여러 세션이 함께 사용한다. 여기서 발생한 예외는 Dignus.Sockets가 해당 세션을 끊어 처리한다.
    internal class PacketFramer : IActorMessageDecoder
    {
        private readonly ServerAccess _access;
        private readonly ConditionalWeakTable<ISession, ServerAccess> _authorizedSessions = new();

        internal PacketFramer(ServerAccess access)
        {
            _access = access;
        }

        public IActorMessage Deserialize(ReadOnlySpan<byte> packet)
        {
            return new RequestMessage { Request = ServerProtocol.ReadMessage<ServerRequest>(packet) };
        }

        public bool TryFrame(ISession session, ArrayQueue<byte> buffer, out ArraySegment<byte> packet, out int consumedBytes)
        {
            // 접속 키를 확인하기 전에는 큰 요청을 버퍼에 쌓지 않는다.
            var authorized = _authorizedSessions.TryGetValue(session, out _);
            var maximumLength = ServerProtocol.ConnectLength;
            if (authorized == true)
            {
                maximumLength = ServerProtocol.MaximumLength;
            }
            if (ServerProtocol.TryTakeFrame(buffer, maximumLength, out packet, out consumedBytes) == false)
            {
                return false;
            }
            if (authorized == false)
            {
                if (_access.FindRole(ServerProtocol.ReadMessage<ServerRequest>(packet)) != AccessRole.None)
                {
                    _authorizedSessions.Add(session, _access);
                }
            }
            return true;
        }
    }
}
