using Dignus.Collections;
using Dignus.Sockets.Interfaces;
using Dignus.Sockets.Processing;

namespace Baton.Core
{
    // 요청이나 응답 하나를 담은 프레임이다. 앱과 MCP, 서버가 함께 사용한다.
    internal class Packet : IPacket
    {
        internal byte[] Frame { get; }

        private Packet(byte[] frame)
        {
            Frame = frame;
        }

        internal static Packet Create<T>(T message)
        {
            return new(ServerProtocol.CreateFrame(message));
        }

        public int GetLength()
        {
            return Frame.Length;
        }
    }

    internal class PacketSerializer : IPacketSerializer
    {
        public ArraySegment<byte> MakeSendBuffer(IPacket packet)
        {
            return ((Packet)packet).Frame;
        }
    }

    // 여기서 발생한 예외는 Dignus.Sockets가 알리지 않고 연결만 끊는다. 원인은 기다리는 요청에 직접 전달한다.
    internal class PacketProcessor : SessionlessPacketProcessor
    {
        private readonly PacketHandler _packetHandler;

        internal PacketProcessor(PacketHandler packetHandler)
        {
            _packetHandler = packetHandler;
        }

        public override bool TakeReceivedPacket(ArrayQueue<byte> buffer, out ArraySegment<byte> packet, out int consumedBytes)
        {
            _packetHandler.MarkReceived();
            try
            {
                return ServerProtocol.TryTakeFrame(buffer, ServerProtocol.MaximumLength, out packet, out consumedBytes);
            }
            catch (InvalidDataException exception)
            {
                _packetHandler.FailUnreadable(exception);
                throw;
            }
        }

        public override Task ProcessPacketAsync(ArraySegment<byte> packet)
        {
            _packetHandler.Process(packet);
            return Task.CompletedTask;
        }
    }
}
