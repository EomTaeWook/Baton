using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Baton.Core;
using Baton.Localization;

namespace Baton
{
    public partial class ScheduleEditor : Window
    {
        private static readonly string MissingTitle = StringHelper.GetString("Schedule.TitleMissing");
        private readonly BoardClient _store;
        private readonly TeamSchedule _schedule;
        private bool _busy;

        internal TeamSchedule SavedSchedule { get; private set; }

        public ScheduleEditor()
        {
            InitializeComponent();
        }

        internal ScheduleEditor(BoardClient store, TeamSchedule schedule, string[] teams, List<BoardProject> projects) : this()
        {
            _store = store;
            _schedule = schedule;
            if (schedule.Number == 0)
            {
                Title = StringHelper.GetString("Schedule.New");
                SaveButton.Content = StringHelper.GetString("Schedule.Register");
            }
            else
            {
                DeleteButton.IsVisible = true;
                DeleteTarget.Text = schedule.Description;
                ToolTip.SetTip(DeleteTarget, DeleteTarget.Text);
            }
            Header.Text = Title;
            ScheduleTitle.Text = schedule.Title;
            Assignment.SetValues(projects, schedule.ProjectName, schedule.Number > 0, teams, schedule.Team, schedule.StartDate, schedule.EndDate, true, Notice);
            ScheduleTitle.TextChanged += (_, _) =>
            {
                if (Notice.Text == MissingTitle)
                {
                    Notice.Text = string.Empty;
                }
            };
            Notes.Text = schedule.Notes;
            Opened += (_, _) => ScheduleTitle.Focus();
            KeyDown += HandleKey;
            Closing += PreventCloseWhileBusy;
        }

        private async void SaveSchedule(object sender, RoutedEventArgs arguments)
        {
            if (_busy == true)
            {
                return;
            }
            if (DeleteConfirmation.IsVisible == true)
            {
                return;
            }
            var title = ScheduleTitle.Text?.Trim() ?? string.Empty;
            if (title.Length == 0)
            {
                Notice.Text = MissingTitle;
                ScheduleTitle.Focus();
                ScheduleTitle.BringIntoView();
                return;
            }
            if (Assignment.ValidateInputs(out var message) == false)
            {
                Notice.Text = message;
                return;
            }
            TeamSchedule edited = new()
            {
                Number = _schedule.Number,
                ProjectName = _schedule.ProjectName,
                Title = title,
                Team = Assignment.Team,
                StartDate = Assignment.StartDate,
                EndDate = Assignment.EndDate,
                Notes = Notes.Text?.Trim() ?? string.Empty,
                OriginalValues = [.. _schedule.OriginalValues]
            };
            if (edited.Number == 0)
            {
                edited.ProjectName = Assignment.ProjectName;
            }
            if (await TryCommit(() => _store.SaveSchedule(edited)) == true)
            {
                SavedSchedule = edited;
                Close(true);
            }
        }

        private void RequestDelete(object sender, RoutedEventArgs arguments)
        {
            if (_busy == true)
            {
                return;
            }
            if (_schedule.Number == 0)
            {
                return;
            }
            Notice.Text = string.Empty;
            EditorScroll.IsEnabled = false;
            Actions.IsVisible = false;
            DeleteConfirmation.IsVisible = true;
            KeepButton.Focus();
        }

        private void CancelDelete(object sender, RoutedEventArgs arguments)
        {
            DeleteConfirmation.IsVisible = false;
            Actions.IsVisible = true;
            EditorScroll.IsEnabled = true;
            DeleteButton.Focus();
        }

        private async void ConfirmDelete(object sender, RoutedEventArgs arguments)
        {
            if (_busy == true)
            {
                return;
            }
            if (_schedule.Number == 0)
            {
                return;
            }
            if (DeleteConfirmation.IsVisible == false)
            {
                return;
            }
            if (await TryCommit(() => _store.DeleteSchedule(_schedule)) == false)
            {
                CancelDelete(sender, arguments);
                return;
            }
            Close(true);
        }

        private async Task<bool> TryCommit(Action operation)
        {
            _busy = true;
            IsEnabled = false;
            Notice.Text = string.Empty;
            try
            {
                await _store.RunAsync(operation);
                return true;
            }
            catch (UnknownResultException exception)
            {
                Notice.Text = exception.Message;
                return false;
            }
            catch (Exception exception)
            {
                Notice.Text = StringHelper.Format("Schedule.ChangeFailed", exception.Message);
                return false;
            }
            finally
            {
                _busy = false;
                IsEnabled = true;
            }
        }

        private void PreventCloseWhileBusy(object sender, WindowClosingEventArgs arguments)
        {
            if (_busy == true)
            {
                arguments.Cancel = true;
            }
        }

        private void CancelEdit(object sender, RoutedEventArgs arguments)
        {
            if (_busy == false)
            {
                Close(false);
            }
        }

        private void HandleKey(object sender, KeyEventArgs arguments)
        {
            if (_busy == true)
            {
                return;
            }
            if (arguments.Key == Key.Escape)
            {
                arguments.Handled = true;
                if (DeleteConfirmation.IsVisible == true)
                {
                    CancelDelete(sender, arguments);
                    return;
                }
                CancelEdit(sender, arguments);
                return;
            }
            if (arguments.KeyModifiers != KeyModifiers.Control)
            {
                return;
            }
            if (arguments.Key == Key.S)
            {
                arguments.Handled = true;
                SaveSchedule(sender, arguments);
            }
        }
    }
}
