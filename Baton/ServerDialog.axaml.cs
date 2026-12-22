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
        private bool _busy;
        private bool _useSavedKey;

        // 서버는 그대로 두고 저장할 DB만 바꿨다. 창을 닫은 뒤 보드를 다시 읽어야 한다.
        internal bool DatabaseChanged => TeamServer.DatabaseChanged;

        public ServerDialog()
        {
            InitializeComponent();
        }

        internal ServerDialog(BoardClient current, ServerController teamServer) : this()
        {
            _current = current;
            TeamServer.Open(teamServer, current.WorkspacePath);
            // 원격 서버를 쓰는 동안에는 이 작업 폴더를 새로 공유하지 않는다. 이미 공유한 폴더는 여기서 끌 수 있다.
            TeamServer.IsVisible = current.Connection.IsRemote == false || teamServer.Status != ServerStatus.Stopped;
            Closed += (_, _) => TeamServer.Release();
            CurrentServer.Text = StringHelper.Format("Server.Current", current.Label);
            ToolTip.SetTip(CurrentServer, CurrentServer.Text);
            WorkspacePath.Text = current.WorkspacePath;
            RemotePort.Text = ConnectionSelection.DefaultPort.ToString(CultureInfo.InvariantCulture);
            if (current.Connection.IsRemote == true)
            {
                RemoteOption.IsChecked = true;
                RemoteHost.Text = current.Connection.Host;
                RemotePort.Text = current.Connection.Port.ToString(CultureInfo.InvariantCulture);
                RemoteKey.PlaceholderText = StringHelper.GetString("Server.SavedAccessKey");
                _useSavedKey = true;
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

        private void ForgetSavedKey()
        {
            Notice.Text = string.Empty;
            _useSavedKey = false;
            RemoteKey.PlaceholderText = StringHelper.GetString("Server.AccessKeyPlaceholder");
        }

        private void ShowSettings()
        {
            RemoteSettings.IsVisible = RemoteOption.IsChecked == true;
            LocalSettings.IsVisible = RemoteSettings.IsVisible == false;
            Notice.Text = string.Empty;
        }

        private ConnectionSelection ReadSelection()
        {
            if (RemoteOption.IsChecked != true)
            {
                return new();
            }
            if (_useSavedKey == true)
            {
                return _current.Connection;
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
                Notice.Foreground = Brush.Parse("#AF3140");
                Notice.Text = exception.Message;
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
            BoardClient target = new(_current.WorkspacePath, ReadSelection());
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
