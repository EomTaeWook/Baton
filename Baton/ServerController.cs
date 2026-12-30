using Baton.Core;
using Baton.Localization;
using Baton.Server.Data;
using Baton.Server.Internals;
using Baton.Server.Networks;

namespace Baton
{
    internal enum ServerStatus
    {
        Stopped,
        Starting,
        Running,
        Stopping
    }

    // 앱 안에서 다른 PC의 접속을 받는 팀 서버의 시작과 정지다. 보드 화면과 따로 유지되며 화면 스레드에서만 호출한다.
    internal class ServerController
    {
        private BoardServer _server;
        private int _lastCheck;
        private Task _lastStop = Task.CompletedTask;

        internal event Action Changed;

        internal ServerStatus Status { get; private set; } = ServerStatus.Stopped;
        internal ServerSettings Settings { get; private set; } = ServerSettings.Load();
        // 접속을 받거나 켜고 끄는 중인 작업 폴더다. 설정은 켜진 뒤에 바뀌므로 그 전에는 이 값을 쓴다.
        internal string DirectoryPath { get; private set; } = string.Empty;
        // 마지막으로 요청한 시작이다. 시작에 실패해도 예외 없이 끝난다.
        internal Task LastStart { get; private set; } = Task.CompletedTask;
        internal string AccessKey => _server?.TeamKey ?? string.Empty;
        // 시작하지 못했거나 설정을 저장하지 못한 이유다.
        internal string Failure { get; private set; } = string.Empty;
        internal string BoardSummary { get; private set; } = string.Empty;
        // 서버는 켜져 있지만 저장할 DB를 열지 못한 이유다.
        internal string BoardFailure { get; private set; } = string.Empty;
        internal bool IsCheckingBoard { get; private set; }
        // 이관 도중 끝나면 MySQL에 임시 테이블이 남는다. 전환하는 동안에는 서버를 끄거나 종료하지 못하게 한다.
        internal bool IsSwitchingDatabase { get; private set; }

        internal bool IsSharing(string directory)
        {
            if (Status != ServerStatus.Running)
            {
                return false;
            }
            return string.Equals(directory, Settings.DirectoryPath, StringComparison.OrdinalIgnoreCase);
        }

        internal async Task StartAsync(string directory, int port)
        {
            if (Status != ServerStatus.Stopped)
            {
                return;
            }
            LastStart = OpenAsync(new() { DirectoryPath = directory, Port = port, IsEnabled = true });
            await LastStart;
            await CheckBoardAsync();
        }

        // 서버가 켜진 뒤에만 설정을 저장한다. 시작하지 못한 값으로 다음 자동 시작이 실패하지 않게 한다.
        private async Task OpenAsync(ServerSettings settings)
        {
            Failure = string.Empty;
            DirectoryPath = settings.DirectoryPath;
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
            }
            catch (Exception exception)
            {
                Failure = StringHelper.Format("TeamServer.SaveFailed", exception.Message);
            }
            ChangeStatus(ServerStatus.Running);
        }

        // 접수한 저장을 끝낸 뒤 멈춘다. 이 PC의 앱과 MCP는 다음 요청 때 로컬 서버를 새로 켠다.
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
                Settings.IsEnabled = false;
                Settings.Save();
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
            // 확인하는 동안 DB를 바꾸면 앞선 확인은 이전 DB의 결과다. 마지막에 시작한 확인의 결과만 보여 준다.
            _lastCheck++;
            var check = _lastCheck;
            IsCheckingBoard = true;
            BoardSummary = string.Empty;
            BoardFailure = string.Empty;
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
            if (check != _lastCheck)
            {
                return;
            }
            IsCheckingBoard = false;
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
