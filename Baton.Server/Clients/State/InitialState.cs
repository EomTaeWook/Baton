using Baton.Core;
using Baton.Server.Clients.Handlers;

namespace Baton.Server.Clients.State
{
    internal class InitialState : ClientStateBase
    {
        private readonly AuthenticationPacketHandler _authenticationPacketHandler;

        internal InitialState(ClientActor clientActor, AuthenticationPacketHandler authenticationPacketHandler) : base(clientActor)
        {
            _authenticationPacketHandler = authenticationPacketHandler;
        }

        internal override ValueTask HandleAsync(ServerRequest request)
        {
            if (request.Operation != ServerOperation.Connect)
            {
                _clientActor.Reject(ServerError.Denied, "접속 키를 먼저 확인해야 합니다.");
                return ValueTask.CompletedTask;
            }
            _authenticationPacketHandler.Connect(_clientActor, request);
            return ValueTask.CompletedTask;
        }
    }
}
