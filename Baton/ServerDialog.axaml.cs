using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Baton.Core;
using Baton.Localization;

namespace Baton
{
    public partial class ServerDialog : Window
    {
        private readonly BoardClient _current;
        // 저장된 접속 키를 그대로 쓸 때 연결할 원격 서버다.
        private ConnectionSelection _savedServer;
        private bool _busy;
        private bool _useSavedKey;
        // 새로 고른 작업 폴더에 원격 서버 설정이 저장되어 있다.
        private bool _folderHasServer;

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

        public ServerDialog()
        {
            InitializeComponent();
        }

        internal ServerDialog(BoardClient current, ServerController teamServer) : this()
        {
            _current = current;
            WorkspacePath.Text = current.WorkspacePath;
            TeamServer.Open(teamServer, current.WorkspacePath, IsFolderOpened);
            // 원격 서버를 쓰는 동안에는 이 작업 폴더를 새로 공유하지 않는다. 이미 공유한 폴더는 여기서 끌 수 있다.
            TeamServer.IsVisible = current.Connection.IsRemote == false || teamServer.Status != ServerStatus.Stopped;
            Closed += (_, _) => TeamServer.Release();
            CurrentServer.Text = StringHelper.Format("Server.Current", current.Label);
            ToolTip.SetTip(CurrentServer, CurrentServer.Text);
            RemotePort.Text = ConnectionSelection.DefaultPort.ToString(CultureInfo.InvariantCulture);
            if (current.Connection.IsRemote == true)
            {
                ShowSavedServer(current.Connection);
            }

            ShowSettings();
            RemoteOption.IsCheckedChanged += (_, _) => ShowSettings();
            foreach (var field in new[] { RemoteHost, RemotePort, RemoteKey })
            {
                field.TextChanging += (_, _) => ForgetSavedKey();
            }
            Closing += (_, arguments) =>
            {
                if (_busy == true)
                {
                    arguments.Cancel = true;
                }
            };
            KeyDown += HandleKey;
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
            ShowSettings();
        }

        private void ShowSettings()
        {
            RemoteSettings.IsVisible = RemoteOption.IsChecked == true;
            LocalSettings.IsVisible = RemoteSettings.IsVisible == false;
            Notice.Foreground = Brush.Parse("#4134B0");
            Notice.Text = string.Empty;
            InspectButton.IsEnabled = true;
            if (IsFolderChanged == false)
            {
                return;
            }
            if (RemoteSettings.IsVisible == true)
            {
                ShowRemoteFolder();
                return;
            }
            // 연결 검사도 보드를 읽으므로 빈 폴더에는 새 보드가 생긴다. 새로 고른 폴더는 연결할 때만 연다.
            InspectButton.IsEnabled = false;
            Notice.Text = StringHelper.GetString("Server.WorkspaceChanged");
            if (_folderHasServer == true)
            {
                Notice.Text = $"{StringHelper.GetString("Server.SavedServerRemoved")}\n{Notice.Text}";
            }
        }

        // 원격 서버를 고르면 작업 폴더가 화면에 없으므로 어느 폴더를 바꾸는지 알린다.
        private void ShowRemoteFolder()
        {
            Notice.Text = StringHelper.Format("Server.RemoteWorkspaceChanged", WorkspacePath.Text);
            if (_folderHasServer == false)
            {
                return;
            }
            if (_useSavedKey == true)
            {
                Notice.Text = StringHelper.Format("Server.SavedServerLoaded", WorkspacePath.Text);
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
                WorkspacePath.Text = directory;
                _folderHasServer = false;
                TeamServer.ChangeDirectory(directory, IsFolderOpened);
                ShowSettings();
                // 그대로 로컬 서버로 연결하면 이 폴더에 저장된 원격 주소와 접속 키를 모르고 지우게 된다.
                var saved = ConnectionSelection.Load(directory);
                if (saved.IsRemote == true)
                {
                    _folderHasServer = true;
                    ShowSavedServer(saved);
                }
            }
            catch (Exception exception)
            {
                ShowError(exception);
            }
        }

        private void ShowError(Exception exception)
        {
            Notice.Foreground = Brush.Parse("#AF3140");
            Notice.Text = exception.Message;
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
            Notice.Foreground = Brush.Parse("#4134B0");
            BoardClient target;
            try
            {
                target = await OpenServer(switchServer);
            }
            catch (Exception exception)
            {
                ShowError(exception);
                return;
            }
            finally
            {
                SetBusy(false);
            }
            if (target != null)
            {
                Close(target);
            }
        }

        // 연결 검사만 했으면 null을 반환하고 창을 유지한다.
        private async Task<BoardClient> OpenServer(bool switchServer)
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
                Notice.Text = StringHelper.GetString("Server.Connecting");
                // 서버가 응답해도 DB를 열지 못할 수 있다. 보드를 읽은 서버만 저장해 쓰던 연결을 잃지 않게 한다.
                await target.RunAsync(() => target.LoadBoardData(new()));
                if (switchServer == false)
                {
                    Notice.Text = StringHelper.Format("Server.ConnectionReady", target.Label);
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

        private void HandleKey(object sender, KeyEventArgs arguments)
        {
            if (arguments.Key == Key.Escape)
            {
                arguments.Handled = true;
                CancelSelection(sender, arguments);
            }
        }

        private void CancelSelection(object sender, RoutedEventArgs arguments)
        {
            if (_busy == false)
            {
                Close(null);
            }
        }
    }
}
