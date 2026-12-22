using Baton.Core;
using Baton.Localization;
using Baton.Server.Data;
using Baton.Server.Internals;

namespace Baton.TeamServer
{
    internal enum ServerStatus
    {
        Stopped,
        Starting,
        Running,
        Stopping
    }

    // 창과 트레이 메뉴가 함께 쓰는 서버의 시작과 정지다. 화면 스레드에서만 호출한다.
    internal class ServerController
    {
        private BoardServer _server;
        private BoardServer _checkingServer;
        private Task _lastStop = Task.CompletedTask;

        internal event Action Changed;

        internal ServerStatus Status { get; private set; } = ServerStatus.Stopped;
        // 저장한 설정이다. 한 번도 시작하지 않았으면 기본값이며 IsConfigured가 false다.
        internal ServerSettings Settings { get; private set; }
        internal bool IsConfigured { get; private set; }
        internal string AccessKey => _server?.TeamKey ?? string.Empty;
        // 시작하지 못했거나 설정을 저장하지 못한 이유다.
        internal string Failure { get; private set; } = string.Empty;
        internal string BoardSummary { get; private set; } = string.Empty;
        // 서버는 켜져 있지만 저장할 DB를 열지 못한 이유다.
        internal string BoardFailure { get; private set; } = string.Empty;
        internal bool IsCheckingBoard => _checkingServer != null;
        // 이관 도중 끝나면 MySQL에 임시 테이블이 남는다. 전환하는 동안에는 서버를 끄거나 종료하지 못하게 한다.
        internal bool IsSwitchingDatabase { get; private set; }

        internal ServerController()
        {
            Settings = ServerSettings.Load();
            IsConfigured = Settings != null;
            Settings ??= new() { DirectoryPath = DefaultWorkspace.DirectoryPath, Port = ConnectionSelection.DefaultPort };
        }

        // 서버가 켜진 뒤에만 설정을 저장한다. 시작하지 못한 값으로 다음 자동 시작이 실패하지 않게 한다.
        internal async Task StartAsync(ServerSettings settings)
        {
            if (Status != ServerStatus.Stopped)
            {
                return;
            }
            Failure = string.Empty;
            ChangeStatus(ServerStatus.Starting);
            try
            {
                if (Directory.Exists(settings.DirectoryPath) == false)
                {
                    throw new IOException(StringHelper.Format("TeamServer.DirectoryMissing", settings.DirectoryPath));
                }
                BoardServerOptions options = new() { DirectoryPath = settings.DirectoryPath, IsLocalOnly = false, Port = settings.Port };
                _server = await Task.Run(() => BoardServer.Start(options, null));
            }
            catch (Exception exception)
            {
                Failure = StringHelper.Format("TeamServer.StartFailed", exception.Message);
                ChangeStatus(ServerStatus.Stopped);
                return;
            }
            Settings = settings;
            try
            {
                settings.Save();
                IsConfigured = true;
            }
            catch (Exception exception)
            {
                Failure = StringHelper.Format("TeamServer.SaveFailed", exception.Message);
            }
            ChangeStatus(ServerStatus.Running);
            await CheckBoardAsync();
        }

        // 접수한 저장을 끝낸 뒤 멈춘다.
        internal async Task StopAsync()
        {
            if (Status != ServerStatus.Running)
            {
                return;
            }
            if (IsSwitchingDatabase == true)
            {
                return;
            }
            Failure = string.Empty;
            BoardSummary = string.Empty;
            BoardFailure = string.Empty;
            var server = _server;
            _server = null;
            ChangeStatus(ServerStatus.Stopping);
            try
            {
                _lastStop = Task.Run(server.Dispose);
                await _lastStop;
            }
            catch (Exception exception)
            {
                Failure = StringHelper.Format("TeamServer.StopFailed", exception.Message);
            }
            ChangeStatus(ServerStatus.Stopped);
        }

        internal async Task SwitchDatabaseAsync(TicketStore current, TicketStore target)
        {
            IsSwitchingDatabase = true;
            Changed?.Invoke();
            try
            {
                await Task.Run(() => current.SwitchTo(target));
            }
            finally
            {
                IsSwitchingDatabase = false;
                Changed?.Invoke();
            }
        }

        // 프로그램이 끝나기 직전에 부른다. 접수한 저장이 끝날 때까지 기다린다.
        internal void Shutdown()
        {
            Task.WhenAny(_lastStop).GetAwaiter().GetResult();
            _server?.Dispose();
            _server = null;
        }

        // DB를 열지 못해도 서버는 켜 둔다. DB가 나중에 켜지거나 설정을 고치면 다시 시작하지 않아도 접속할 수 있다.
        internal async Task CheckBoardAsync()
        {
            if (Status != ServerStatus.Running)
            {
                return;
            }
            var server = _server;
            if (server == _checkingServer)
            {
                return;
            }
            _checkingServer = server;
            Changed?.Invoke();
            var summary = string.Empty;
            var failure = string.Empty;
            try
            {
                var board = await server.LoadBoardAsync();
                summary = StringHelper.Format("TeamServer.BoardSummary", board.State.DatabaseLabel, board.Tickets.Count, board.Schedules.Count);
                if (board.Warnings.Count > 0)
                {
                    summary = $"{summary}\n{StringHelper.Format("TeamServer.BoardWarnings", board.Warnings.Count, board.Warnings[0])}";
                }
            }
            catch (Exception exception)
            {
                failure = StringHelper.Format("TeamServer.BoardFailed", exception.Message);
            }
            if (server == _checkingServer)
            {
                _checkingServer = null;
            }
            // 확인하는 동안 서버를 껐으면 결과를 버린다.
            if (server == _server)
            {
                BoardSummary = summary;
                BoardFailure = failure;
            }
            Changed?.Invoke();
        }

        // 화면에 새 안내를 띄울 때 지난 실패 안내를 지운다.
        internal void ClearFailure()
        {
            Failure = string.Empty;
            Changed?.Invoke();
        }

        private void ChangeStatus(ServerStatus status)
        {
            Status = status;
            Changed?.Invoke();
        }
    }
}
