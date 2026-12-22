using System.Diagnostics;
using System.Text.Json;

namespace Baton.Core
{
    // 받은 응답을 기다리는 요청에 전달한다. 한 연결에서는 요청을 하나씩 보내므로 기다리는 요청도 하나다.
    internal class PacketHandler
    {
        private volatile TaskCompletionSource<ServerResponse> _waiting;
        private long _lastReceived;

        // 요청을 보내기 전에 호출한다. 응답이 바로 도착해도 놓치지 않는다.
        internal void StartWaiting()
        {
            _waiting = new();
        }

        // 큰 응답은 여러 번에 나눠 도착한다. 마지막으로 받은 때부터 제한 시간이 지났을 때만 실패로 처리한다.
        internal ServerResponse WaitForResponse(int timeout)
        {
            var response = _waiting.Task;
            var remaining = timeout;
            while (Task.WaitAny([response], remaining) < 0)
            {
                var idle = Stopwatch.GetElapsedTime(Volatile.Read(ref _lastReceived)).TotalMilliseconds;
                if (idle >= timeout)
                {
                    throw new TimeoutException("서버가 제한 시간 안에 응답하지 않았습니다.");
                }
                remaining = timeout - (int)idle;
            }
            return response.GetAwaiter().GetResult();
        }

        internal void MarkReceived()
        {
            Volatile.Write(ref _lastReceived, Stopwatch.GetTimestamp());
        }

        internal void Process(ReadOnlySpan<byte> body)
        {
            try
            {
                _waiting?.TrySetResult(ServerProtocol.ReadMessage<ServerResponse>(body));
            }
            catch (Exception exception) when (exception is InvalidDataException or JsonException)
            {
                FailUnreadable(exception);
            }
        }

        // 서버는 요청을 이미 처리했을 수 있다. 보내기 전의 자료 오류와 구분하도록 연결 실패로 알린다.
        internal void FailUnreadable(Exception exception)
        {
            Fail(new IOException("서버 응답을 읽을 수 없습니다.", exception));
        }

        internal void Fail(Exception exception)
        {
            _waiting?.TrySetException(exception);
        }
    }
}
