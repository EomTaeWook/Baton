using Baton.Core;

namespace Baton.Server.Clients.State
{
    internal abstract class ClientStateBase
    {
        protected readonly ClientActor _clientActor;

        protected ClientStateBase(ClientActor clientActor)
        {
            _clientActor = clientActor;
        }

        internal virtual void Enter()
        {
        }

        internal abstract ValueTask HandleAsync(ServerRequest request);
    }
}
