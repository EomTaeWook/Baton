using Baton.Core;
using Baton.Server.Enums;
using Baton.Server.Services;

namespace Baton.Server.Clients.Handlers
{
    // DB 설정과 서버 종료다. 서버와 같은 PC의 로컬 연결만 사용할 수 있다.
    internal class AdministrationPacketHandler
    {
        private readonly BoardService _boardService;
        private readonly Action _requestStop;

        // 다른 서버에 자리를 넘길 수 없는 원격 서버에서는 requestStop이 null이다.
        internal AdministrationPacketHandler(BoardService boardService, Action requestStop)
        {
            _boardService = boardService;
            _requestStop = requestStop;
        }

        internal async ValueTask InspectDatabaseAsync(ClientActor clientActor, ServerRequest request)
        {
            if (RejectTeam(clientActor) == true)
            {
                return;
            }
            clientActor.Send(await _boardService.InspectDatabaseAsync(request));
        }

        internal async ValueTask SwitchDatabaseAsync(ClientActor clientActor, ServerRequest request)
        {
            if (RejectTeam(clientActor) == true)
            {
                return;
            }
            clientActor.Send(await _boardService.SwitchDatabaseAsync(request, clientActor.Role));
        }

        internal void Shutdown(ClientActor clientActor)
        {
            if (RejectTeam(clientActor) == true)
            {
                return;
            }
            if (_requestStop == null)
            {
                clientActor.Reject(ServerError.Denied, "이 작업 폴더의 원격 서버가 이미 실행 중입니다.");
                return;
            }
            if (clientActor.Send(new()) == true)
            {
                _requestStop();
            }
        }

        private static bool RejectTeam(ClientActor clientActor)
        {
            if (clientActor.Role == AccessRole.Local)
            {
                return false;
            }
            clientActor.Reject(ServerError.Denied, "DB 설정은 서버 PC의 로컬 모드에서만 바꿀 수 있습니다.");
            return true;
        }
    }
}
