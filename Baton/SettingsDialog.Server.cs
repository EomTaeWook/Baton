using System.Globalization;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Baton.Core;
using Baton.Localization;

namespace Baton
{
    // 이 PC의 보드를 여는 로컬 서버와 다른 곳의 원격 서버 중에서 고른다.
    public partial class SettingsDialog
    {
        private BoardClient _current;
        // 저장된 접속 키를 그대로 쓸 때 연결할 원격 서버다.
        private ConnectionSelection _savedServer;
        private bool _busy;
        private bool _useSavedKey;
        // 작업 폴더에 원격 서버 설정이 저장되어 있다. 로컬 서버로 연결하면 그 설정을 지우므로 먼저 알린다.
        private bool _folderHasServer;
        // 작업 폴더에 저장된 접속 설정을 읽지 못한 이유다. 로컬 서버로 연결하면 그 설정을 지우므로 먼저 알린다.
        private string _savedServerFailure = string.Empty;

        // 보드를 열 서버다. 바꾸지 않았으면 null이다.
        internal BoardClient Target { get; private set; }

        // 서버는 그대로 두고 저장할 DB만 바꿨다. 창을 닫은 뒤 보드를 다시 읽어야 한다.
        internal bool DatabaseChanged => TeamServer.DatabaseChanged;

        private bool IsFolderChanged => string.Equals(WorkspacePath.Text, _current.WorkspacePath, StringComparison.OrdinalIgnoreCase) == false;

        // 지금 이 폴더의 보드를 로컬 서버로 열고 있다. 원격 서버를 쓰는 동안에는 이 폴더의 보드를 연 것이 아니다.
        private bool IsFolderOpened
        {
            get
            {
                if (_current.Connection.IsRemote == true)
                {
                    return false;
                }
                return IsFolderChanged == false;
            }
        }

        private void OpenServer(BoardClient current, ServerController teamServer)
        {
            _current = current;
            WorkspacePath.Text = current.WorkspacePath;
            TeamServer.Open(teamServer, current.WorkspacePath, IsFolderOpened);
            // 원격 서버를 쓰는 동안에는 이 작업 폴더를 새로 공유하지 않는다. 이미 공유한 폴더는 여기서 끌 수 있다.
            TeamServer.IsVisible = current.Connection.IsRemote == false || teamServer.Status != ServerStatus.Stopped;
            CurrentServer.Text = StringHelper.Format("Server.Current", current.Label);
            ToolTip.SetTip(CurrentServer, CurrentServer.Text);
            RemotePort.Text = ConnectionSelection.DefaultPort.ToString(CultureInfo.InvariantCulture);
            var saved = ReadCurrentServer();
            _folderHasServer = saved.IsRemote;
            if (saved.IsRemote == true)
            {
                ShowSavedServer(saved);
            }

            ShowServerSettings();
            RemoteOption.IsCheckedChanged += (_, _) => ShowServerSettings();
            foreach (var field in new[] { RemoteHost, RemotePort, RemoteKey })
            {
                field.TextChanging += (_, _) => ForgetSavedKey();
            }
        }

        // 저장된 설정을 읽지 못하면 앱은 로컬 서버로 열려 있다. 그 설정을 모르고 지우지 않도록 다시 읽는다.
        private ConnectionSelection ReadCurrentServer()
        {
            if (_current.Connection.IsRemote == true)
            {
                return _current.Connection;
            }
            try
            {
                (var saved, _savedServerFailure) = ReadSavedServer(_current.WorkspacePath);
                return saved;
            }
            catch (IOException exception)
            {
                _savedServerFailure = exception.Message;
                return _current.Connection;
            }
        }

        // 손상된 설정은 다시 읽을 수 없다. 새로 연결해 바꿀 수 있도록 저장된 서버가 없는 것으로 다루고 이유를 돌려준다.
        private static (ConnectionSelection Server, string Failure) ReadSavedServer(string directory)
        {
            try
            {
                return (ConnectionSelection.Load(directory), string.Empty);
            }
            catch (InvalidDataException exception)
            {
                return (new(), exception.Message);
            }
        }

        // 접속 키는 화면에 보이지 않고 저장된 값을 쓴다.
        private void ShowSavedServer(ConnectionSelection server)
        {
            RemoteHost.Text = server.Host;
            RemotePort.Text = server.Port.ToString(CultureInfo.InvariantCulture);
            RemoteKey.Text = string.Empty;
            // 칸을 채우면 저장된 키를 쓰지 않게 되므로 그 뒤에 정한다.
            RemoteKey.PlaceholderText = StringHelper.GetString("Server.SavedAccessKey");
            _savedServer = server;
            _useSavedKey = true;
            RemoteOption.IsChecked = true;
        }

        private void ForgetSavedKey()
        {
            _useSavedKey = false;
            RemoteKey.PlaceholderText = StringHelper.GetString("Server.AccessKeyPlaceholder");
            ShowServerSettings();
        }

        private void ShowServerSettings()
        {
            RemoteSettings.IsVisible = RemoteOption.IsChecked == true;
            LocalSettings.IsVisible = RemoteSettings.IsVisible == false;
            ServerNotice.Foreground = Brush.Parse("#4134B0");
            ServerNotice.Text = string.Empty;
            // 연결 검사나 폴더 선택의 결과가 안내를 바꿔도 남도록 삭제 경고는 따로 보인다.
            SavedServerWarning.IsVisible = false;
            InspectButton.IsEnabled = true;
            if (RemoteSettings.IsVisible == true)
            {
                ShowRemoteFolder();
                return;
            }
            // 연결 검사도 보드를 읽으므로 빈 폴더에는 새 보드가 생긴다. 새로 고른 폴더는 연결할 때만 연다.
            InspectButton.IsEnabled = IsFolderChanged == false;
            SavedServerWarning.IsVisible = _folderHasServer;
            if (_savedServerFailure.Length > 0)
            {
                ShowServerFailure(_savedServerFailure);
                SavedServerWarning.IsVisible = true;
                return;
            }
            if (IsFolderChanged == false)
            {
                return;
            }
            ServerNotice.Text = StringHelper.GetString("Server.WorkspaceChanged");
        }

        // 원격 서버를 고르면 작업 폴더가 화면에 없으므로 어느 폴더를 바꾸는지 알린다.
        private void ShowRemoteFolder()
        {
            if (IsFolderChanged == false)
            {
                return;
            }
            ServerNotice.Text = StringHelper.Format("Server.RemoteWorkspaceChanged", WorkspacePath.Text);
            if (_folderHasServer == false)
            {
                return;
            }
            if (_useSavedKey == true)
            {
                ServerNotice.Text = StringHelper.Format("Server.SavedServerLoaded", WorkspacePath.Text);
            }
        }

        // 고른 폴더는 서버 연결을 눌러야 연다.
        private async void ChooseWorkspace(object sender, RoutedEventArgs arguments)
        {
            try
            {
                var directory = await WorkspaceSelection.PickAsync(StorageProvider);
                if (directory.Length == 0)
                {
                    return;
                }
                if (string.Equals(directory, WorkspacePath.Text, StringComparison.OrdinalIgnoreCase) == true)
                {
                    return;
                }
                OpenFolder(directory);
            }
            catch (Exception exception)
            {
                ShowServerFailure(exception.Message);
            }
        }

        // 저장된 접속 설정을 읽은 뒤에 폴더를 바꾼다. 파일에 접근하지 못하면 폴더를 바꾸지 않는다.
        private void OpenFolder(string directory)
        {
            (var saved, _savedServerFailure) = ReadSavedServer(directory);
            WorkspacePath.Text = directory;
            _folderHasServer = saved.IsRemote;
            TeamServer.ChangeDirectory(directory, IsFolderOpened);
            ClearServer();
            if (saved.IsRemote == true)
            {
                ShowSavedServer(saved);
            }
        }

        // 앞에서 고른 폴더의 서버에 연결하지 않도록 접속 정보를 비운다.
        private void ClearServer()
        {
            RemoteHost.Text = string.Empty;
            RemotePort.Text = ConnectionSelection.DefaultPort.ToString(CultureInfo.InvariantCulture);
            RemoteKey.Text = string.Empty;
            _savedServer = null;
            ForgetSavedKey();
        }

        private void ShowServerFailure(string failure)
        {
            ServerNotice.Foreground = Brush.Parse("#AF3140");
            ServerNotice.Text = failure;
        }

        private ConnectionSelection ReadSelection()
        {
            if (RemoteOption.IsChecked != true)
            {
                return new();
            }
            if (_useSavedKey == true)
            {
                return _savedServer;
            }
            if (int.TryParse(RemotePort.Text?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var port) == false)
            {
                throw new FormatException(StringHelper.GetString("Server.PortInvalid"));
            }
            return new(RemoteHost.Text?.Trim() ?? string.Empty, port, RemoteKey.Text?.Trim() ?? string.Empty);
        }

        private async void InspectServer(object sender, RoutedEventArgs arguments)
        {
            await Connect(false);
        }

        private async void ConnectServer(object sender, RoutedEventArgs arguments)
        {
            await Connect(true);
        }

        private async Task Connect(bool switchServer)
        {
            if (_busy == true)
            {
                return;
            }
            SetBusy(true);
            ServerNotice.Foreground = Brush.Parse("#4134B0");
            BoardClient target;
            try
            {
                target = await LoadServer(switchServer);
            }
            catch (Exception exception)
            {
                ShowServerFailure(exception.Message);
                return;
            }
            finally
            {
                SetBusy(false);
            }
            if (target != null)
            {
                Target = target;
                Close();
            }
        }

        // 연결 검사만 했으면 null을 반환하고 창을 유지한다.
        private async Task<BoardClient> LoadServer(bool switchServer)
        {
            var selection = ReadSelection();
            var directory = WorkspacePath.Text;
            if (selection.IsRemote == false)
            {
                WorkspaceSelection.ThrowIfMissing(directory);
            }
            BoardClient target = new(directory, selection);
            var connected = false;
            try
            {
                ServerNotice.Text = StringHelper.GetString("Server.Connecting");
                // 서버가 응답해도 DB를 열지 못할 수 있다. 보드를 읽은 서버만 저장해 쓰던 연결을 잃지 않게 한다.
                await target.RunAsync(() => target.LoadBoardData(new()));
                if (switchServer == false)
                {
                    ServerNotice.Text = StringHelper.Format("Server.ConnectionReady", target.Label);
                    return null;
                }
                target.Connection.Save(target.WorkspacePath);
                connected = true;
                return target;
            }
            finally
            {
                if (connected == false)
                {
                    target.Dispose();
                }
            }
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            IsEnabled = busy == false;
        }

        private void KeepConnecting(object sender, WindowClosingEventArgs arguments)
        {
            if (_busy == true)
            {
                arguments.Cancel = true;
            }
        }
    }
}
