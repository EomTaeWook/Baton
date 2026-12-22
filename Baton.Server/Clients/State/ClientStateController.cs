using Baton.Core;
using Baton.Server.Clients.Handlers;
using Baton.Server.Enums;

namespace Baton.Server.Clients.State
{
    internal class ClientStateController
    {
        private readonly Dictionary<ClientStateType, ClientStateBase> _states = new();
        private ClientStateBase _currentState;

        internal ClientStateController(ClientActor clientActor, AuthenticationPacketHandler authenticationPacketHandler, BoardPacketHandler boardPacketHandler, AdministrationPacketHandler administrationPacketHandler)
        {
            _states.Add(ClientStateType.Initial, new InitialState(clientActor, authenticationPacketHandler));
            _states.Add(ClientStateType.Connected, new ConnectedState(clientActor, boardPacketHandler, administrationPacketHandler));
            _states.Add(ClientStateType.Disconnected, new DisconnectedState(clientActor));
        }

        internal void ChangeState(ClientStateType stateType)
        {
            _currentState = _states[stateType];
            _currentState.Enter();
        }

        internal ValueTask HandleAsync(ServerRequest request)
        {
            return _currentState.HandleAsync(request);
        }
    }
}
