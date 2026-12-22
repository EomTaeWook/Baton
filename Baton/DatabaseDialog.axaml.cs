using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Baton.Core;
using Baton.Localization;

namespace Baton
{
    public partial class DatabaseDialog : Window
    {
        private readonly BoardClient _current;
        private BoardClient _local;
        private BoardClient _selected;
        private bool _busy;
        private bool _localSettingsRead;
        private bool _useSavedPassword;
        private bool _useSavedKey;

        public DatabaseDialog()
        {
            InitializeComponent();
        }

        internal DatabaseDialog(BoardClient current) : this()
        {
            _current = current;
            CurrentDatabase.Text = StringHelper.Format("Database.Current", current.Label);
            ToolTip.SetTip(CurrentDatabase, CurrentDatabase.Text);
            LocalPath.Text = Path.Combine(current.WorkspacePath, "tickets.sqlite3");
            RemotePort.Text = ConnectionSelection.DefaultPort.ToString(CultureInfo.InvariantCulture);
            SQLiteOption.IsChecked = current.IsMySql == false;
            MySqlOption.IsChecked = current.IsMySql;
            if (current.Connection.IsRemote == true)
            {
                SQLiteOption.IsChecked = false;
                MySqlOption.IsChecked = false;
                RemoteOption.IsChecked = true;
                RemoteHost.Text = current.Connection.Host;
                RemotePort.Text = current.Connection.Port.ToString(CultureInfo.InvariantCulture);
                RemoteKey.PlaceholderText = StringHelper.GetString("Database.SavedAccessKey");
                _useSavedKey = true;
            }

            ShowProvider();
            foreach (var option in new[] { SQLiteOption, MySqlOption, RemoteOption })
            {
                option.IsCheckedChanged += (_, _) => ProviderChanged();
            }
            foreach (var field in new[] { Server, Port, DatabaseName, UserName, Password })
            {
                field.TextChanging += (_, _) => ForgetSavedPassword();
            }
            foreach (var field in new[] { RemoteHost, RemotePort, RemoteKey })
            {
                field.TextChanging += (_, _) => ForgetSavedKey();
            }
            Opened += async (_, _) => await ReadLocalSettings();
            Closing += (_, arguments) =>
            {
                if (_busy == true)
                {
                    arguments.Cancel = true;
                }
            };
            Closed += (_, _) => ReleaseUnusedConnection();
            KeyDown += HandleKey;
        }

        private void ForgetSavedPassword()
        {
            Notice.Text = string.Empty;
            _useSavedPassword = false;
            Password.PlaceholderText = string.Empty;
        }

        private void ForgetSavedKey()
        {
            Notice.Text = string.Empty;
            _useSavedKey = false;
            RemoteKey.PlaceholderText = StringHelper.GetString("Database.AccessKeyPlaceholder");
        }

        private async void ProviderChanged()
        {
            ShowProvider();
            await ReadLocalSettings();
        }

        private void ShowProvider()
        {
            var remote = RemoteOption.IsChecked == true;
            MySqlSettings.IsVisible = MySqlOption.IsChecked == true;
            LocalSettings.IsVisible = SQLiteOption.IsChecked == true;
            RemoteSettings.IsVisible = remote;
            SwitchGuide.IsVisible = remote == false;
            SwitchButton.Content = StringHelper.GetString("Database.Switch");
            if (remote == true)
            {
                SwitchButton.Content = StringHelper.GetString("Database.Connect");
            }
            Notice.Text = string.Empty;
        }

        // 저장된 MySQL 정보는 로컬 서버가 관리한다. 로컬 DB를 고를 때 한 번만 읽어 입력란을 채운다.
        private async Task ReadLocalSettings()
        {
            if (RemoteOption.IsChecked == true)
            {
                return;
            }
            if (_localSettingsRead == true)
            {
                return;
            }
            if (_busy == true)
            {
                return;
            }
            SetBusy(true);
            try
            {
                var local = OpenLocal();
                var state = await local.RunAsync(local.ReadStatus);
                _localSettingsRead = true;
                FillMySqlSettings(state.Settings);
                Notice.Text = string.Empty;
                if (state.SettingsError.Length > 0)
                {
                    ShowFailure(state.SettingsError);
                }
            }
            catch (Exception exception)
            {
                ShowFailure(exception.Message);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void FillMySqlSettings(DatabaseSettings settings)
        {
            if (settings.IsMySql == false)
            {
                return;
            }
            Server.Text = settings.Server;
            Port.Text = settings.Port.ToString(CultureInfo.InvariantCulture);
            DatabaseName.Text = settings.Database;
            UserName.Text = settings.User;
            Password.Text = string.Empty;
            if (settings.UseSavedPassword == true)
            {
                Password.PlaceholderText = StringHelper.GetString("Database.SavedPassword");
                _useSavedPassword = true;
            }
        }

        private BoardClient OpenLocal()
        {
            if (_current.Connection.IsRemote == false)
            {
                return _current;
            }
            _local ??= new(_current.WorkspacePath, new ConnectionSelection());
            return _local;
        }

        private DatabaseSettings ReadDatabaseSettings()
        {
            if (MySqlOption.IsChecked != true)
            {
                return new();
            }
            if (_useSavedPassword == true)
            {
                return new() { IsMySql = true, UseSavedPassword = true };
            }
            if (uint.TryParse(Port.Text?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var port) == false)
            {
                throw new FormatException(StringHelper.GetString("Database.PortInvalid"));
            }
            return new()
            {
                IsMySql = true,
                Server = Server.Text?.Trim() ?? string.Empty,
                Port = port,
                Database = DatabaseName.Text?.Trim() ?? string.Empty,
                User = UserName.Text?.Trim() ?? string.Empty,
                Password = Password.Text ?? string.Empty
            };
        }

        private ConnectionSelection ReadRemoteServer()
        {
            if (_useSavedKey == true)
            {
                return _current.Connection;
            }
            if (int.TryParse(RemotePort.Text?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var port) == false)
            {
                throw new FormatException(StringHelper.GetString("Database.PortInvalid"));
            }
            return new(RemoteHost.Text?.Trim() ?? string.Empty, port, RemoteKey.Text?.Trim() ?? string.Empty);
        }

        private async void InspectDatabase(object sender, RoutedEventArgs arguments)
        {
            await Connect(false);
        }

        private async void SwitchDatabase(object sender, RoutedEventArgs arguments)
        {
            await Connect(true);
        }

        private async Task Connect(bool switchDatabase)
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
                if (RemoteOption.IsChecked == true)
                {
                    target = await ConnectRemote(switchDatabase);
                }
                else
                {
                    target = await ConnectLocal(switchDatabase);
                }
            }
            catch (Exception exception)
            {
                ShowFailure(exception.Message);
                return;
            }
            finally
            {
                SetBusy(false);
            }
            if (target != null)
            {
                _selected = target;
                Close(target);
            }
        }

        // 연결 검사만 했으면 null을 반환하고 창을 유지한다.
        private async Task<BoardClient> ConnectRemote(bool switchServer)
        {
            BoardClient target = new(_current.WorkspacePath, ReadRemoteServer());
            var connected = false;
            try
            {
                Notice.Text = StringHelper.GetString("Database.Connecting");
                var state = await target.RunAsync(target.ReadStatus);
                if (state.SettingsError.Length > 0)
                {
                    // 서버의 안내는 이 PC에서 DB를 다시 고르라는 내용이다. 원격 설정은 서버 PC에서만 고칠 수 있다.
                    throw new InvalidDataException(StringHelper.GetString("Database.RemoteSettingsError"));
                }
                if (switchServer == false)
                {
                    Notice.Text = StringHelper.Format("Database.ConnectionReady", target.Describe(state));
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

        private async Task<BoardClient> ConnectLocal(bool switchDatabase)
        {
            var target = OpenLocal();
            var settings = ReadDatabaseSettings();
            if (switchDatabase == false)
            {
                Notice.Text = StringHelper.GetString("Database.Inspecting");
                Notice.Text = await target.RunAsync(() => target.InspectDatabase(settings));
                return null;
            }
            Notice.Text = StringHelper.GetString("Database.Switching");
            var state = await target.RunAsync(target.ReadStatus);
            if (NeedsSwitch(state, settings) == true)
            {
                await target.RunAsync(() => target.SwitchDatabase(settings));
            }
            target.Connection.Save(target.WorkspacePath);
            return target;
        }

        // 원격 모드에서 이미 선택돼 있던 로컬 SQLite로 돌아올 때는 접속 모드만 바꾼다.
        private static bool NeedsSwitch(ServerState state, DatabaseSettings settings)
        {
            if (state.SettingsError.Length > 0)
            {
                return true;
            }
            if (state.IsMySql == true)
            {
                return true;
            }
            return settings.IsMySql;
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            IsEnabled = busy == false;
        }

        private void ShowFailure(string message)
        {
            Notice.Foreground = Brush.Parse("#AF3140");
            Notice.Text = message;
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

        // 이 창에서 연 로컬 연결은 선택한 경우에만 보드로 넘긴다.
        private void ReleaseUnusedConnection()
        {
            if (_local != _selected)
            {
                _local?.Dispose();
            }
        }
    }
}
