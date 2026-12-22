using Baton.Core;
using Baton.Server.Enums;
using Baton.Server.Internals;

namespace Baton.Server.Clients.Handlers
{
    internal class AuthenticationPacketHandler
    {
        private readonly ServerAccess _access;

        internal AuthenticationPacketHandler(ServerAccess access)
        {
            _access = access;
        }

        internal void Connect(ClientActor clientActor, ServerRequest request)
        {
            var role = _access.FindRole(request);
            if (role == AccessRole.None)
            {
                clientActor.Reject(ServerError.Denied, "접속 키가 맞지 않습니다. 서버 창에 표시된 키를 다시 확인하세요.");
                return;
            }
            if (request.Version != ServerProtocol.Version)
            {
                clientActor.Reject(ServerError.Denied, "실행 중인 서버와 앱 또는 MCP의 버전이 다릅니다. 모두 닫고 같은 버전으로 다시 실행하세요.");
                return;
            }
            clientActor.Authenticate(role);
            clientActor.Send(new());
        }
    }
}
