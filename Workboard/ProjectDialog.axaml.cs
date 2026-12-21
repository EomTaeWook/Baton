using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Workboard.Core;

namespace Workboard
{
    public partial class ProjectDialog : Window
    {
        private readonly DbActor _ticketDbActor;
        private readonly TicketStore _store;
        private bool _saving;

        public ProjectDialog()
        {
            InitializeComponent();
        }

        internal ProjectDialog(DbActor ticketDbActor, TicketStore store, int existingTickets, int existingSchedules) : this()
        {
            _ticketDbActor = ticketDbActor;
            _store = store;
            if (existingTickets + existingSchedules > 0)
            {
                Description.Text = $"등록하면 기존 티켓 {existingTickets}건과 팀 일정 {existingSchedules}건이 이 프로젝트에 배정됩니다. 등록 후에는 소속 프로젝트를 변경할 수 없습니다.";
            }
            Opened += (_, _) => ProjectName.Focus();
            Closing += (_, arguments) =>
            {
                if (_saving)
                {
                    arguments.Cancel = true;
                }
            };
        }

        private async void ChooseDirectory(object sender, RoutedEventArgs arguments)
        {
            try
            {
                var folders = await StorageProvider.OpenFolderPickerAsync(new() { Title = "프로젝트 폴더 선택" });
                if (folders.Count == 0)
                {
                    return;
                }
                var directory = folders[0].TryGetLocalPath();
                if (string.IsNullOrWhiteSpace(directory))
                {
                    Notice.Text = "로컬 프로젝트 폴더를 선택하세요.";
                    return;
                }
                ProjectDirectory.Text = directory;
                if (string.IsNullOrWhiteSpace(ProjectName.Text))
                {
                    ProjectName.Text = new DirectoryInfo(directory).Name;
                }
                Notice.Text = string.Empty;
            }
            catch (Exception exception)
            {
                Notice.Text = exception.Message;
            }
        }

        private async void Register(object sender, RoutedEventArgs arguments)
        {
            if (_saving)
            {
                return;
            }
            var name = ProjectName.Text?.Trim() ?? string.Empty;
            if (name.Length == 0)
            {
                Notice.Text = "프로젝트 이름을 입력하세요.";
                ProjectName.Focus();
                return;
            }
            var directory = ProjectDirectory.Text?.Trim() ?? string.Empty;
            if (!Path.IsPathFullyQualified(directory))
            {
                Notice.Text = "프로젝트 폴더를 선택하거나 전체 경로를 입력하세요.";
                ProjectDirectory.Focus();
                return;
            }
            BoardProject project = new() { Name = name, DirectoryPath = directory };
            _saving = true;
            IsEnabled = false;
            try
            {
                await _ticketDbActor.ExecuteAsync(() => _store.AddProject(project));
            }
            catch (Exception exception)
            {
                Notice.Text = exception.Message;
                return;
            }
            finally
            {
                _saving = false;
                IsEnabled = true;
            }
            Close(project);
        }

        private void Cancel(object sender, RoutedEventArgs arguments)
        {
            Close();
        }
    }
}
