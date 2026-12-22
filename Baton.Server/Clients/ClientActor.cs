using Baton.Core;
using Baton.Server.Clients.Handlers;
using Baton.Server.Clients.State;
using Baton.Server.Data;
using Baton.Server.Enums;
using Baton.Server.Internals;
using Baton.Server.Messages;
using Baton.Server.Services;
using Dignus.Actor.Abstractions;
using Dignus.Actor.Core;
using Dignus.Actor.Network;
using Dignus.Sockets;

namespace Baton.Server.Clients
{
    // 연결 하나를 담당한다. 앞선 요청의 응답을 보낸 뒤 다음 요청을 처리한다.
    internal class ClientActor : SessionActorBase
    {
        private readonly ClientStateController _stateController;

        internal AccessRole Role { get; private set; }
        internal AttachmentUpload Upload { get; } = new();

        internal ClientActor(AuthenticationPacketHandler authenticationPacketHandler, BoardPacketHandler boardPacketHandler, AdministrationPacketHandler administrationPacketHandler)
        {
            _stateController = new(this, authenticationPacketHandler, boardPacketHandler, administrationPacketHandler);
            _stateController.ChangeState(ClientStateType.Initial);
        }

        protected override async ValueTask OnReceive(IActorMessage message, IActorRef sender)
        {
            if (message is not RequestMessage received)
            {
                return;
            }
            try
            {
                await _stateController.HandleAsync(received.Request);
            }
            catch (NotExecutedException)
            {
                Reject(ServerError.Denied, "서버를 전환하거나 종료하는 중이라 처리하지 않았습니다. 잠시 뒤 다시 시도하세요.");
            }
            catch (UnconfirmedSaveException exception)
            {
                Abandon(exception);
            }
            catch (Exception exception)
            {
                Reject(Classify(exception), exception.Message);
            }
        }

        // 처리 중인 요청이 있으면 끝난 뒤에 호출된다.
        protected override void OnKill()
        {
            _stateController.ChangeState(ClientStateType.Disconnected);
        }

        internal void Authenticate(AccessRole role)
        {
            Role = role;
            _stateController.ChangeState(ClientStateType.Connected);
        }

        internal void Reject(ServerError error, string message)
        {
            Send(new() { Error = error, Message = message });
        }

        // 요청 하나에 응답 하나를 보낸다. 보내지 못하면 연결을 끊고 false를 돌려준다. 저장을 마친 응답이면 saved를 true로 지정한다.
        internal bool Send(ServerResponse response, bool saved = false)
        {
            try
            {
                if (NetworkSession.SendAsync(CreatePacket(response, saved)) == SendResult.Success)
                {
                    return true;
                }
            }
            catch (Exception exception)
            {
                Abandon(exception);
                return false;
            }
            NetworkSession.Kill();
            return false;
        }

        // 저장을 마친 뒤일 수 있다. 오류로 응답하면 저장 실패로 보이므로 연결을 끊어 클라이언트가 결과를 다시 확인하게 한다.
        private void Abandon(Exception exception)
        {
            Console.Error.WriteLine($"요청의 결과를 알리지 못해 연결을 끊습니다. {exception.Message}");
            NetworkSession.Kill();
        }

        private static Packet CreatePacket(ServerResponse response, bool saved)
        {
            try
            {
                return Packet.Create(response);
            }
            catch (InvalidDataException exception) when (saved == false)
            {
                return Packet.Create(new ServerResponse { Error = ServerError.Format, Message = exception.Message });
            }
        }

        private static ServerError Classify(Exception exception)
        {
            return exception switch
            {
                FormatException => ServerError.Format,
                InvalidDataException => ServerError.Data,
                IOException when LockFile.IsHeld(exception.InnerException) == true => ServerError.Busy,
                IOException => ServerError.Access,
                _ => ServerError.Other
            };
        }
    }
}
