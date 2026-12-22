using Baton.Core;

namespace Baton.Server.Clients.State
{
    internal class DisconnectedState : ClientStateBase
    {
        internal DisconnectedState(ClientActor clientActor) : base(clientActor)
        {
        }

        internal override void Enter()
        {
            // 끝까지 받지 못한 첨부의 임시 파일을 지운다.
            _clientActor.Upload.Dispose();
        }

        internal override ValueTask HandleAsync(ServerRequest request)
        {
            return ValueTask.CompletedTask;
        }
    }
}
