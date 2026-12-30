using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Baton.Localization;
using Baton.Server.Internals;
using Baton.Server.Networks;

namespace Baton
{
    // 설정 창에서 다른 PC의 접속과 저장할 DB를 정한다. 누르면 바로 적용하며 창을 닫아도 유지된다.
    public partial class TeamServerPanel : UserControl
    {
        private ServerController _controller;
        // 접속을 허용하지 않았을 때 다룰 작업 폴더다. 이미 허용했으면 허용한 폴더를 다룬다.
        private string _directory = string.Empty;
        // 앱이 이 폴더의 보드를 열고 있다. 서버 연결로 확정하지 않은 폴더는 공유하거나 DB를 바꾸지 않는다. 창을 취소해도 되돌릴 수 없기 때문이다.
        private bool _isFolderOpened;
        private string _message = string.Empty;
        private bool _messageIsError;
        private bool _changingAutoStart;

        internal bool DatabaseChanged { get; private set; }

        public TeamServerPanel()
        {
            InitializeComponent();
        }

        internal void Open(ServerController controller, string directory, bool isFolderOpened)
        {
            _controller = controller;
            _directory = directory;
            _isFolderOpened = isFolderOpened;
            PortField.Text = controller.Settings.Port.ToString(CultureInfo.InvariantCulture);
            PortField.TextChanging += (_, _) => ForgetMessage();
            ShowAutoStart();
            AutoStartOption.IsCheckedChanged += (_, _) => ChangeAutoStart();
            // 펼친 내용은 배치가 끝난 뒤에 크기가 정해진다.
            AdvancedSettings.Expanded += (_, _) => Dispatcher.UIThread.Post(AdvancedSettings.BringIntoView, DispatcherPriority.Background);
            controller.Changed += ShowServer;
            ShowServer();
        }

        // 설정 창에서 고른 작업 폴더의 DB를 보여 준다.
        internal void ChangeDirectory(string directory, bool isFolderOpened)
        {
            _directory = directory;
            _isFolderOpened = isFolderOpened;
            ForgetMessage();
            ShowServer();
        }

        // 컨트롤러는 창보다 오래 남으므로 창을 닫을 때 연결을 푼다.
        internal void Release()
        {
            _controller.Changed -= ShowServer;
        }

        private string TargetDirectory
        {
            get
            {
                if (_controller.Status == ServerStatus.Stopped)
                {
                    return _directory;
                }
                return _controller.DirectoryPath;
            }
        }

        // 접속을 꺼 둔 상태에서 이 폴더의 접속을 허용하거나 DB를 바꿀 수 있다.
        private bool CanChange
        {
            get
            {
                if (_controller.Status != ServerStatus.Stopped)
                {
                    return false;
                }
                return _isFolderOpened;
            }
        }

        private void ShowServer()
        {
            var running = _controller.Status == ServerStatus.Running;
            var stopped = _controller.Status == ServerStatus.Stopped;
            StatusText.Text = StringHelper.GetString($"TeamServer.{_controller.Status}");
            StatusMark.Fill = Brush.Parse("#98A2B3");
            if (running == true)
            {
                StatusMark.Fill = Brush.Parse("#12A17A");
            }
            PortField.IsEnabled = CanChange;
            ToggleButton.IsEnabled = running || CanChange;
            ToggleButton.Classes.Set("primary", running == false);
            ToggleButton.Content = StringHelper.GetString("TeamServer.Start");
            ConnectionPanel.IsVisible = running;
            RunningOptions.IsVisible = running;
            KeySettings.IsVisible = running;
            SharedFolder.IsVisible = false;
            DatabaseButton.IsEnabled = running || CanChange;
            FolderNotice.IsVisible = stopped && CanChange == false;
            if (running == true)
            {
                ToggleButton.Content = StringHelper.GetString("TeamServer.Stop");
                ShowConnection();
            }
            ShowBoard(running);
            ShowNotice();
        }

        private void ShowConnection()
        {
            var settings = _controller.Settings;
            PortField.Text = settings.Port.ToString(CultureInfo.InvariantCulture);
            PortText.Text = PortField.Text;
            KeyText.Text = _controller.AccessKey;
            AddressText.Text = string.Join(Environment.NewLine, BoardServer.FindAddresses());
            IdentityPath.Text = ServerIdentity.PathFor(settings.DirectoryPath);
            // 다른 작업 폴더의 접속을 받는 중에 이 창의 폴더로 오해하지 않게 한다.
            SharedFolder.IsVisible = _controller.IsSharing(_directory) == false;
            SharedFolder.Text = StringHelper.Format("TeamServer.SharedFolder", settings.DirectoryPath);
        }

        private void ShowBoard(bool running)
        {
            CheckButton.IsVisible = running;
            CheckButton.IsEnabled = _controller.IsCheckingBoard == false;
            BoardText.Foreground = Brush.Parse("#192239");
            if (running == false)
            {
                BoardText.Text = DatabaseSetup.OpenCurrent(TargetDirectory, out var settingsError).Selection.Label;
                if (settingsError.Length > 0)
                {
                    BoardText.Foreground = Brush.Parse("#AF3140");
                    BoardText.Text = settingsError;
                }
                return;
            }
            BoardText.Text = _controller.BoardSummary;
            if (_controller.IsCheckingBoard == true)
            {
                BoardText.Foreground = Brush.Parse("#526278");
                BoardText.Text = StringHelper.GetString("TeamServer.BoardChecking");
            }
        }

        private void ShowNotice()
        {
            Notice.Text = _message;
            var isError = _messageIsError;
            foreach (var failure in new[] { _controller.BoardFailure, _controller.Failure })
            {
                if (failure.Length > 0)
                {
                    Notice.Text = failure;
                    isError = true;
                }
            }
            Notice.Foreground = Brush.Parse("#4134B0");
            if (isError == true)
            {
                Notice.Foreground = Brush.Parse("#AF3140");
            }
            Notice.IsVisible = Notice.Text.Length > 0;
        }

        private void ShowMessage(string message, bool isError)
        {
            _message = message;
            _messageIsError = isError;
            _controller.ClearFailure();
        }

        private void ForgetMessage()
        {
            if (_controller.Status == ServerStatus.Stopped)
            {
                ShowMessage(string.Empty, false);
            }
        }

        private async void ToggleServer(object sender, RoutedEventArgs arguments)
        {
            if (_controller.Status == ServerStatus.Running)
            {
                ShowMessage(string.Empty, false);
                await _controller.StopAsync();
                return;
            }
            if (ushort.TryParse(PortField.Text?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var port) == false)
            {
                port = 0;
            }
            if (port == 0)
            {
                ShowMessage(StringHelper.GetString("TeamServer.PortInvalid"), true);
                return;
            }
            ShowMessage(string.Empty, false);
            await _controller.StartAsync(_directory, port);
        }

        private void ShowAutoStart()
        {
            _changingAutoStart = true;
            try
            {
                AutoStartOption.IsChecked = AutoStart.IsEnabled;
            }
            catch (Exception exception)
            {
                AutoStartOption.IsChecked = false;
                ShowMessage(StringHelper.Format("TeamServer.AutoStartFailed", exception.Message), true);
            }
            finally
            {
                _changingAutoStart = false;
            }
        }

        private void ChangeAutoStart()
        {
            if (_changingAutoStart == true)
            {
                return;
            }
            try
            {
                AutoStart.Set(AutoStartOption.IsChecked == true);
            }
            catch (Exception exception)
            {
                ShowMessage(StringHelper.Format("TeamServer.AutoStartFailed", exception.Message), true);
                ShowAutoStart();
            }
        }

        private async void CopyKey(object sender, RoutedEventArgs arguments)
        {
            try
            {
                await TopLevel.GetTopLevel(this).Clipboard.SetTextAsync(_controller.AccessKey);
                ShowMessage(StringHelper.GetString("TeamServer.KeyCopied"), false);
            }
            catch (Exception)
            {
                ShowMessage(StringHelper.GetString("TeamServer.CopyFailed"), true);
            }
        }

        private async void CheckBoard(object sender, RoutedEventArgs arguments)
        {
            await _controller.CheckBoardAsync();
        }

        private async void ChangeDatabase(object sender, RoutedEventArgs arguments)
        {
            DatabaseDialog dialog = new(_controller, TargetDirectory);
            if (await dialog.ShowDialog<bool>((Window)TopLevel.GetTopLevel(this)) == false)
            {
                return;
            }
            DatabaseChanged = true;
            ShowMessage(StringHelper.GetString("TeamServer.DatabaseChanged"), false);
            await _controller.CheckBoardAsync();
        }
    }
}
