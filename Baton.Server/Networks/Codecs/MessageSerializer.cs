using Baton.Core;
using Dignus.Actor.Network.Codec;
using Dignus.Actor.Network.Messages;

namespace Baton.Server.Networks.Codecs
{
    // 응답은 클라이언트의 요청과 같은 Packet으로 보낸다.
    internal class MessageSerializer : PacketSerializer, IActorMessageSerializer
    {
        public ArraySegment<byte> MakeSendBuffer(INetworkActorMessage message)
        {
            throw new NotSupportedException($"지원하지 않는 메시지입니다. {message.GetType().FullName}");
        }
    }
}
