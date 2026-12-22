using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Baton.Core;
using Baton.Localization;
using Baton.Server.Internals;

namespace Baton.TeamServer
{
    public partial class MainWindow : Window
    {
        private readonly ServerController _controller;
        private readonly Action _exit;
        // 없는 폴더는 한 번 더 눌러야 만든다. 잘못 입력한 경로에 빈 보드가 생기지 않게 한다.
        private string _directoryToCreate = string.Empty;
        private string _message = string.Empty;
        private bool _messageIsError;
        private bool _changingAutoStart;

        public MainWindow()
        {
            InitializeComponent();
        }

        internal MainWindow(ServerController controller, Action exit) : this()
        {
            _controller = controller;
            _exit = exit;
            DirectoryField.Text = controller.Settings.DirectoryPath;
            PortField.Text = controller.Settings.Port.ToString(CultureInfo.InvariantCulture);
            ShowAutoStart();
            foreach (var field in new[] { DirectoryField, PortField })
            {
                field.TextChanging += (_, _) => ForgetMessage();
            }
            AutoStartOption.IsCheckedChanged += (_, _) => ChangeAutoStart();
            // 펼친 내용은 배치가 끝난 뒤에 크기가 정해진다.
            AdvancedSettings.Expanded += (_, _) => Dispatcher.UIThread.Post(AdvancedSettings.BringIntoView, DispatcherPriority.Background);
            controller.Changed += ShowServer;
            Closing += HandleClosing;
            ShowServer();
        }

        // 서버가 꺼져 있으면 트레이에 남길 이유가 없으므로 프로그램을 끝낸다.
        private void HandleClosing(object sender, WindowClosingEventArgs arguments)
        {
            if (arguments.CloseReason is WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown)
            {
                return;
            }
            arguments.Cancel = true;
            if (_controller.Status == ServerStatus.Stopped)
            {
                _exit();
                return;
            }
            Hide();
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
            SettingFields.IsEnabled = stopped;
            ConnectionPanel.IsVisible = running;
            BoardPanel.IsVisible = running;
            CloseGuide.IsVisible = running;
            DatabaseButton.IsEnabled = running;
            IdentityPath.Text = ServerIdentity.PathFor(_controller.Settings.DirectoryPath);
            ShowToggle(running, stopped);
            if (running == true)
            {
                ShowConnection();
                ShowBoard();
            }
            ShowNotice();
        }

        private void ShowToggle(bool running, bool stopped)
        {
            ToggleButton.IsEnabled = running || stopped;
            ToggleButton.Classes.Set("primary", running == false);
            var name = "TeamServer.Start";
            if (_directoryToCreate.Length > 0)
            {
                name = "TeamServer.CreateAndStart";
            }
            if (running == true)
            {
                name = "TeamServer.Stop";
            }
            ToggleButton.Content = StringHelper.GetString(name);
        }

        private void ShowConnection()
        {
            var settings = _controller.Settings;
            DirectoryField.Text = settings.DirectoryPath;
            PortField.Text = settings.Port.ToString(CultureInfo.InvariantCulture);
            PortText.Text = PortField.Text;
            KeyText.Text = _controller.AccessKey;
            AddressText.Text = string.Join(Environment.NewLine, BoardServer.FindAddresses());
        }

        private void ShowBoard()
        {
            CheckButton.IsEnabled = _controller.IsCheckingBoard == false;
            BoardText.Foreground = Brush.Parse("#192239");
            BoardText.Text = _controller.BoardSummary;
            if (_controller.BoardFailure.Length > 0)
            {
                BoardText.Foreground = Brush.Parse("#AF3140");
                BoardText.Text = _controller.BoardFailure;
            }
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
            if (_controller.Failure.Length > 0)
            {
                Notice.Text = _controller.Failure;
                isError = true;
            }
            Notice.Foreground = Brush.Parse("#4134B0");
            if (isError == true)
            {
                Notice.Foreground = Brush.Parse("#AF3140");
            }
            NoticePanel.IsVisible = Notice.Text.Length > 0;
        }

        private void ShowMessage(string message, bool isError)
        {
            _message = message;
            _messageIsError = isError;
            _controller.ClearFailure();
        }

        private void ForgetMessage()
        {
            if (_controller.Status != ServerStatus.Stopped)
            {
                return;
            }
            _directoryToCreate = string.Empty;
            ShowMessage(string.Empty, false);
        }

        private async void ToggleServer(object sender, RoutedEventArgs arguments)
        {
            if (_controller.Status == ServerStatus.Running)
            {
                ShowMessage(string.Empty, false);
                await _controller.StopAsync();
                return;
            }
            ServerSettings settings;
            try
            {
                settings = ReadSettings();
            }
            catch (Exception exception) when (exception is FormatException or IOException or UnauthorizedAccessException)
            {
                ShowMessage(exception.Message, true);
                return;
            }
            if (settings == null)
            {
                return;
            }
            _directoryToCreate = string.Empty;
            ShowMessage(string.Empty, false);
            await _controller.StartAsync(settings);
        }

        // 폴더를 만들지 확인해야 하면 null을 돌려준다.
        private ServerSettings ReadSettings()
        {
            // 탐색기의 '경로로 복사'는 경로를 따옴표로 묶는다.
            var path = DirectoryField.Text?.Trim().Trim('"') ?? string.Empty;
            if (Path.IsPathFullyQualified(path) == false)
            {
                throw new FormatException(StringHelper.GetString("TeamServer.DirectoryInvalid"));
            }
            path = Path.GetFullPath(path);
            if (ushort.TryParse(PortField.Text?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var port) == false)
            {
                throw new FormatException(StringHelper.GetString("TeamServer.PortInvalid"));
            }
            if (port == 0)
            {
                throw new FormatException(StringHelper.GetString("TeamServer.PortInvalid"));
            }
            if (Directory.Exists(path) == false)
            {
                if (CanCreate(path) == false)
                {
                    _directoryToCreate = path;
                    ShowMessage(StringHelper.GetString("TeamServer.ConfirmCreate"), false);
                    return null;
                }
                Directory.CreateDirectory(path);
            }
            return new() { DirectoryPath = path, Port = port };
        }

        // 처음 설정할 때 기본 폴더를 그대로 쓰면 묻지 않고 만든다.
        private bool CanCreate(string path)
        {
            if (path == _directoryToCreate)
            {
                return true;
            }
            if (_controller.IsConfigured == true)
            {
                return false;
            }
            return string.Equals(path, DefaultWorkspace.DirectoryPath, StringComparison.OrdinalIgnoreCase);
        }

        private async void ChooseDirectory(object sender, RoutedEventArgs arguments)
        {
            try
            {
                var folders = await StorageProvider.OpenFolderPickerAsync(new() { Title = StringHelper.GetString("Board.ChooseDataFolder") });
                if (folders.Count == 0)
                {
                    return;
                }
                var directory = folders[0].TryGetLocalPath();
                if (string.IsNullOrWhiteSpace(directory) == true)
                {
                    throw new InvalidOperationException(StringHelper.GetString("Board.LocalFolderRequired"));
                }
                DirectoryField.Text = directory;
            }
            catch (Exception exception)
            {
                ShowMessage(exception.Message, true);
            }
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
                await Clipboard.SetTextAsync(_controller.AccessKey);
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
            DatabaseDialog dialog = new(_controller);
            if (await dialog.ShowDialog<bool>(this) == false)
            {
                return;
            }
            ShowMessage(StringHelper.GetString("TeamServer.DatabaseChanged"), false);
            await _controller.CheckBoardAsync();
        }
    }
}
