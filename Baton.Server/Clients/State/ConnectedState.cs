using Baton.Core;
using Baton.Server.Clients.Handlers;

namespace Baton.Server.Clients.State
{
    internal class ConnectedState : ClientStateBase
    {
        private readonly BoardPacketHandler _boardPacketHandler;
        private readonly AdministrationPacketHandler _administrationPacketHandler;

        internal ConnectedState(ClientActor clientActor, BoardPacketHandler boardPacketHandler, AdministrationPacketHandler administrationPacketHandler) : base(clientActor)
        {
            _boardPacketHandler = boardPacketHandler;
            _administrationPacketHandler = administrationPacketHandler;
        }

        internal override ValueTask HandleAsync(ServerRequest request)
        {
            switch (request.Operation)
            {
                case ServerOperation.Status:
                    return _boardPacketHandler.ReadStatusAsync(_clientActor);
                case ServerOperation.LoadBoard:
                    return _boardPacketHandler.LoadBoardAsync(_clientActor);
                case ServerOperation.ReadAttachment:
                    return _boardPacketHandler.ReadAttachmentAsync(_clientActor, request);
                case ServerOperation.UploadAttachment:
                    return _boardPacketHandler.UploadAttachmentAsync(_clientActor, request);
                case ServerOperation.SaveTicket:
                    return _boardPacketHandler.SaveTicketAsync(_clientActor, request);
                case ServerOperation.SaveSchedule:
                    return _boardPacketHandler.SaveScheduleAsync(_clientActor, request);
                case ServerOperation.DeleteSchedule:
                    return _boardPacketHandler.DeleteScheduleAsync(_clientActor, request);
                case ServerOperation.AddProject:
                    return _boardPacketHandler.AddProjectAsync(_clientActor, request);
                case ServerOperation.SaveStages:
                    return _boardPacketHandler.SaveStagesAsync(_clientActor, request);
                case ServerOperation.SavePerson:
                    return _boardPacketHandler.SavePersonAsync(_clientActor, request);
                case ServerOperation.SaveTeam:
                    return _boardPacketHandler.SaveTeamAsync(_clientActor, request);
                case ServerOperation.SaveMilestone:
                    return _boardPacketHandler.SaveMilestoneAsync(_clientActor, request);
                case ServerOperation.Shutdown:
                    _administrationPacketHandler.Shutdown(_clientActor);
                    return ValueTask.CompletedTask;
                default:
                    throw new FormatException("서버에서 지원하지 않는 요청입니다. 앱과 서버의 버전을 확인하세요.");
            }
        }
    }
}
