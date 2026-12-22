using Dignus.Actor.Abstractions;
using Dignus.Actor.Core;
using Dignus.Actor.Core.DeadLetter;

namespace Baton.Server.Data
{
    // 서버가 멈추는 중이라 작업을 실행하지 않고 돌려보냈다. 실행을 시작한 작업의 오류에는 쓰지 않는다.
    internal class NotExecutedException : Exception
    {
    }

    internal class DbActor : ActorBase
    {
        private class Request : IActorMessage
        {
            internal required DbActor Owner { get; init; }
            internal required Action Execute { get; init; }
            internal required Action<Exception> Fail { get; init; }
        }

        private readonly HashSet<Request> _pending = new();
        private Thread _dispatcherThread;
        private bool _stopping;

        internal bool IsDispatcherThread => Thread.CurrentThread == _dispatcherThread;

        internal Task ExecuteAsync(Action operation)
        {
            ArgumentNullException.ThrowIfNull(operation);
            return ExecuteAsync(() =>
            {
                operation();
                return true;
            });
        }

        internal Task<T> ExecuteAsync<T>(Func<T> operation)
        {
            ArgumentNullException.ThrowIfNull(operation);
            TaskCompletionSource<T> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Request request = new()
            {
                Owner = this,
                Execute = () => completion.TrySetResult(operation()),
                Fail = exception => completion.TrySetException(exception)
            };
            lock (_pending)
            {
                if (_stopping == true)
                {
                    throw new NotExecutedException();
                }
                _pending.Add(request);
                try
                {
                    Self.Post(request);
                }
                catch (Exception exception)
                {
                    Complete(request, exception);
                }
            }
            return completion.Task;
        }

        protected override ValueTask OnReceive(IActorMessage message, IActorRef sender)
        {
            if (message is not Request request)
            {
                return ValueTask.CompletedTask;
            }
            lock (_pending)
            {
                if (_pending.Contains(request) == false)
                {
                    return ValueTask.CompletedTask;
                }
                _dispatcherThread = Thread.CurrentThread;
            }
            try
            {
                request.Execute();
                Complete(request, null);
            }
            catch (Exception exception)
            {
                Complete(request, exception);
            }
            return ValueTask.CompletedTask;
        }

        internal static void OnDeadLetter(DeadLetterMessage delivery)
        {
            if (delivery.Message is Request request)
            {
                request.Owner.Complete(request, new InvalidOperationException($"DB 작업을 전달할 수 없습니다. {delivery.Reason}"));
            }
        }

        private void Complete(Request request, Exception failure)
        {
            lock (_pending)
            {
                if (_pending.Remove(request) == false)
                {
                    return;
                }
                if (failure != null)
                {
                    request.Fail(failure);
                }
                if (_pending.Count == 0)
                {
                    Monitor.PulseAll(_pending);
                }
            }
        }

        protected override void OnKill()
        {
            // 강제 종료 시 ActorRunner가 남은 메시지를 버리므로 대기 중인 호출을 직접 끝낸다.
            lock (_pending)
            {
                _stopping = true;
                foreach (var request in _pending)
                {
                    request.Fail(new NotExecutedException());
                }
                _pending.Clear();
                Monitor.PulseAll(_pending);
            }
        }

        internal void StopAccepting()
        {
            lock (_pending)
            {
                _stopping = true;
            }
        }

        internal void WaitForCompletion()
        {
            lock (_pending)
            {
                while (_pending.Count > 0)
                {
                    Monitor.Wait(_pending);
                }
            }
        }
    }
}
