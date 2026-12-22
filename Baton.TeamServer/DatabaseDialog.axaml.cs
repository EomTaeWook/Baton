using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Baton.Localization;
using Baton.Server.Data;
using Baton.Server.Internals;
using MySqlConnector;

namespace Baton.TeamServer
{
    // 저장할 DB를 바꾼 뒤 닫으면 true를 돌려준다. 서버는 켜진 채로 다음 요청부터 새 DB를 쓴다.
    public partial class DatabaseDialog : Window
    {
        private readonly ServerController _controller;
        private readonly TicketStore _current;
        private readonly bool _canReadSettings;
        private readonly MySqlConnectionStringBuilder _saved;
        private bool _busy;

        public DatabaseDialog()
        {
            InitializeComponent();
        }

        internal DatabaseDialog(ServerController controller) : this()
        {
            _controller = controller;
            _current = DatabaseSetup.OpenCurrent(controller.Settings.DirectoryPath, out var settingsError);
            _canReadSettings = settingsError.Length == 0;
            CurrentDatabase.Text = settingsError;
            if (_canReadSettings == true)
            {
                CurrentDatabase.Text = StringHelper.Format("Database.Current", _current.Selection.Label);
            }
            LocalPath.Text = Path.Combine(controller.Settings.DirectoryPath, "tickets.sqlite3");
            if (_current.Selection.IsMySql == true)
            {
                _saved = new(_current.Selection.ConnectionString);
                MySqlOption.IsChecked = true;
                ServerField.Text = _saved.Server;
                PortField.Text = _saved.Port.ToString(CultureInfo.InvariantCulture);
                NameField.Text = _saved.Database;
                UserField.Text = _saved.UserID;
                SavedPasswordOption.IsChecked = true;
            }

            ShowProvider();
            ShowPassword();
            MySqlOption.IsCheckedChanged += (_, _) => ShowProvider();
            SavedPasswordOption.IsCheckedChanged += (_, _) => ShowPassword();
            foreach (var field in new[] { ServerField, PortField, NameField, UserField })
            {
                field.TextChanging += (_, _) => ShowPassword();
            }
            PasswordField.TextChanging += (_, _) => Notice.Text = string.Empty;
            Closing += (_, arguments) =>
            {
                if (_busy == true)
                {
                    arguments.Cancel = true;
                }
            };
            KeyDown += HandleKey;
        }

        private void ShowProvider()
        {
            MySqlSettings.IsVisible = MySqlOption.IsChecked == true;
            LocalSettings.IsVisible = MySqlSettings.IsVisible == false;
            Notice.Text = string.Empty;
        }

        private void ShowPassword()
        {
            SavedPasswordOption.IsVisible = MatchesSaved();
            PasswordField.IsEnabled = UsesSavedPassword() == false;
            if (PasswordField.IsEnabled == false)
            {
                PasswordField.Text = string.Empty;
            }
            Notice.Text = string.Empty;
        }

        // 저장된 암호는 같은 서버의 같은 계정에만 다시 쓴다.
        private bool MatchesSaved()
        {
            if (_saved == null)
            {
                return false;
            }
            return (ReadText(ServerField), ReadText(PortField), ReadText(NameField), ReadText(UserField)) == (_saved.Server, _saved.Port.ToString(CultureInfo.InvariantCulture), _saved.Database, _saved.UserID);
        }

        private bool UsesSavedPassword()
        {
            if (MatchesSaved() == false)
            {
                return false;
            }
            return SavedPasswordOption.IsChecked == true;
        }

        private static string ReadText(TextBox field)
        {
            return field.Text?.Trim() ?? string.Empty;
        }

        private DatabaseSelection ReadSelection()
        {
            if (MySqlOption.IsChecked != true)
            {
                return new();
            }
            if (uint.TryParse(ReadText(PortField), NumberStyles.None, CultureInfo.InvariantCulture, out var port) == false)
            {
                throw new FormatException(StringHelper.GetString("Server.PortInvalid"));
            }
            var password = PasswordField.Text ?? string.Empty;
            if (UsesSavedPassword() == true)
            {
                password = _saved.Password;
            }
            return new(ReadText(ServerField), port, ReadText(NameField), ReadText(UserField), password);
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
            var switched = false;
            try
            {
                TicketStore target = new(_current.DirectoryPath, ReadSelection());
                var isCurrent = IsCurrent(target);
                if (isCurrent == true)
                {
                    switchDatabase = false;
                }
                if (switchDatabase == false)
                {
                    Notice.Text = StringHelper.GetString("Database.Inspecting");
                    Notice.Text = await Task.Run(() => target.InspectTarget(isCurrent));
                    return;
                }
                Notice.Text = StringHelper.GetString("Database.Switching");
                await _controller.SwitchDatabaseAsync(_current, target);
                switched = true;
            }
            catch (Exception exception)
            {
                Notice.Foreground = Brush.Parse("#AF3140");
                Notice.Text = exception.Message;
            }
            finally
            {
                SetBusy(false);
            }
            if (switched == true)
            {
                Close(true);
            }
        }

        private bool IsCurrent(TicketStore target)
        {
            if (_canReadSettings == false)
            {
                return false;
            }
            return target.Selection.ConnectionString == _current.Selection.ConnectionString;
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
                Close(false);
            }
        }
    }
}
