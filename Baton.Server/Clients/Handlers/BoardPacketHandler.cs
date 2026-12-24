using Baton.Core;
using Baton.Server.Services;

namespace Baton.Server.Clients.Handlers
{
    // 보드 자료의 조회와 저장이다. 여기서 발생한 예외는 ClientActor가 오류 응답으로 바꾼다.
    internal class BoardPacketHandler
    {
        private readonly BoardService _boardService;

        internal BoardPacketHandler(BoardService boardService)
        {
            _boardService = boardService;
        }

        internal async ValueTask ReadStatusAsync(ClientActor clientActor)
        {
            clientActor.Send(await _boardService.ReadStatusAsync(clientActor.Role));
        }

        internal async ValueTask LoadBoardAsync(ClientActor clientActor)
        {
            clientActor.Send(await _boardService.LoadBoardAsync(clientActor.Role));
        }

        internal async ValueTask ReadAttachmentAsync(ClientActor clientActor, ServerRequest request)
        {
            clientActor.Send(await _boardService.ReadAttachmentAsync(request));
        }

        internal async ValueTask UploadAttachmentAsync(ClientActor clientActor, ServerRequest request)
        {
            clientActor.Send(await _boardService.UploadAttachmentAsync(request, clientActor.Upload));
        }

        internal async ValueTask SaveTicketAsync(ClientActor clientActor, ServerRequest request)
        {
            clientActor.Send(await _boardService.SaveTicketAsync(request, clientActor.Role), true);
        }

        internal async ValueTask SaveScheduleAsync(ClientActor clientActor, ServerRequest request)
        {
            clientActor.Send(await _boardService.SaveScheduleAsync(request), true);
        }

        internal async ValueTask DeleteScheduleAsync(ClientActor clientActor, ServerRequest request)
        {
            clientActor.Send(await _boardService.DeleteScheduleAsync(request));
        }

        internal async ValueTask AddProjectAsync(ClientActor clientActor, ServerRequest request)
        {
            clientActor.Send(await _boardService.AddProjectAsync(request));
        }

        internal async ValueTask SaveStagesAsync(ClientActor clientActor, ServerRequest request)
        {
            clientActor.Send(await _boardService.SaveStagesAsync(request));
        }

        internal async ValueTask SavePersonAsync(ClientActor clientActor, ServerRequest request)
        {
            clientActor.Send(await _boardService.SavePersonAsync(request));
        }

        internal async ValueTask SaveTeamAsync(ClientActor clientActor, ServerRequest request)
        {
            clientActor.Send(await _boardService.SaveTeamAsync(request));
        }

        internal async ValueTask SaveMilestoneAsync(ClientActor clientActor, ServerRequest request)
        {
            clientActor.Send(await _boardService.SaveMilestoneAsync(request));
        }
    }
}
