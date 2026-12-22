using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Baton.Core;
using Baton.Localization;

namespace Baton
{
    public partial class ProjectDialog : Window
    {
        private readonly BoardClient _store;
        private bool _saving;

        public ProjectDialog()
        {
            InitializeComponent();
        }

        internal ProjectDialog(BoardClient store, int existingTickets, int existingSchedules) : this()
        {
            _store = store;
            if (existingTickets + existingSchedules > 0)
            {
                Description.Text = StringHelper.Format("Project.AssignExisting", existingTickets, existingSchedules);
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
                var folders = await StorageProvider.OpenFolderPickerAsync(new() { Title = StringHelper.GetString("Project.FolderPicker") });
                if (folders.Count == 0)
                {
                    return;
                }
                var directory = folders[0].TryGetLocalPath();
                if (string.IsNullOrWhiteSpace(directory))
                {
                    Notice.Text = StringHelper.GetString("Project.LocalFolderRequired");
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
                Notice.Text = StringHelper.GetString("Project.NameMissing");
                ProjectName.Focus();
                return;
            }
            var directory = ProjectDirectory.Text?.Trim() ?? string.Empty;
            if (!Path.IsPathFullyQualified(directory))
            {
                Notice.Text = StringHelper.GetString("Project.FolderMissing");
                ProjectDirectory.Focus();
                return;
            }
            BoardProject project = new() { Name = name, DirectoryPath = directory };
            _saving = true;
            IsEnabled = false;
            try
            {
                await _store.RunAsync(() => _store.AddProject(project));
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
