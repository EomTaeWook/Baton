using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using MySqlConnector;
using Workboard.Core;

namespace Workboard
{
    public partial class DatabaseDialog : Window
    {
        private readonly DbActor _dbActor;
        private readonly TicketStore _current;
        private bool _busy;
        private bool _useSavedPassword;

        public DatabaseDialog()
        {
            InitializeComponent();
        }

        internal DatabaseDialog(DbActor dbActor, TicketStore current) : this()
        {
            _dbActor = dbActor;
            _current = current;
            CurrentDatabase.Text = $"현재 설정    {current.Selection.Label}";
            ToolTip.SetTip(CurrentDatabase, CurrentDatabase.Text);
            LocalPath.Text = Path.Combine(current.DirectoryPath, "tickets.sqlite3");
            if (current.Selection.IsMySql == true)
            {
                MySqlConnectionStringBuilder settings = new(current.Selection.ConnectionString);
                SQLiteOption.IsChecked = false;
                MySqlOption.IsChecked = true;
                Server.Text = settings.Server;
                Port.Text = settings.Port.ToString(CultureInfo.InvariantCulture);
                DatabaseName.Text = settings.Database;
                UserName.Text = settings.UserID;
                if (settings.Password.Length > 0)
                {
                    Password.PlaceholderText = "저장된 암호 사용";
                    _useSavedPassword = true;
                }
            }

            ShowProvider();
            MySqlOption.IsCheckedChanged += (_, _) => ShowProvider();
            foreach (var field in new[] { Server, Port, DatabaseName, UserName, Password })
            {
                field.TextChanging += (_, _) =>
                {
                    Notice.Text = string.Empty;
                    _useSavedPassword = false;
                    Password.PlaceholderText = string.Empty;
                };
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

        private void ShowProvider()
        {
            MySqlSettings.IsVisible = MySqlOption.IsChecked == true;
            LocalSettings.IsVisible = MySqlOption.IsChecked != true;
            Notice.Text = string.Empty;
        }

        private DatabaseSelection ReadSelection()
        {
            if (MySqlOption.IsChecked != true)
            {
                return new();
            }
            if (_useSavedPassword == true)
            {
                return _current.Selection;
            }
            if (uint.TryParse(Port.Text?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var port) == false)
            {
                throw new FormatException("포트를 숫자로 입력하세요.");
            }
            return new(Server.Text?.Trim() ?? string.Empty, port, DatabaseName.Text?.Trim() ?? string.Empty, UserName.Text?.Trim() ?? string.Empty, Password.Text ?? string.Empty);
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
            _busy = true;
            IsEnabled = false;
            TicketStore target;
            try
            {
                target = new(_current.DirectoryPath, ReadSelection());
                Notice.Foreground = Brush.Parse("#4134B0");
                if (switchDatabase == false)
                {
                    Notice.Text = "자료를 변경하지 않고 연결을 검사하고 있습니다.";
                    Notice.Text = await _dbActor.ExecuteAsync(target.InspectTarget);
                    return;
                }
                Notice.Text = "대상 DB를 확인하고 전환하고 있습니다.";
                await _dbActor.ExecuteAsync(() => _current.SwitchTo(target));
            }
            catch (Exception exception)
            {
                Notice.Foreground = Brush.Parse("#AF3140");
                if (exception is IOException or InvalidDataException or FormatException or InvalidOperationException)
                {
                    Notice.Text = exception.Message;
                }
                else
                {
                    Notice.Text = "DB에 연결할 수 없습니다. 연결 정보와 권한을 확인하세요.";
                }
                return;
            }
            finally
            {
                _busy = false;
                IsEnabled = true;
            }
            Close(target);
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
