using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Baton.Core;
using Baton.Localization;

namespace Baton
{
    // 마일스톤 하나를 만들거나 고치고, 그 프로젝트의 티켓을 넣고 뺀다.
    public partial class MilestoneDialog : Window
    {
        private readonly BoardClient _store;
        // 고치기 전의 마일스톤이다. 새로 만들 때는 null이다.
        private readonly BoardMilestone _original;
        private readonly List<Ticket> _tickets = new();
        private List<TicketChoice> _choices = new();
        private bool _busy;

        // 저장한 마일스톤이다. 저장하지 않았거나 지웠으면 null이다.
        internal BoardMilestone Saved { get; private set; }

        // 저장을 요청했다. 결과를 확인하지 못했어도 저장됐을 수 있으므로 창을 닫은 뒤 보드를 다시 읽는다.
        internal bool IsChanged { get; private set; }

        private string ProjectName => ProjectInput.SelectedItem as string ?? string.Empty;

        public MilestoneDialog()
        {
            InitializeComponent();
        }

        internal MilestoneDialog(BoardClient store, BoardMilestone milestone, List<BoardProject> projects, string projectName, List<Ticket> tickets) : this()
        {
            _store = store;
            _original = milestone;
            _tickets = tickets;
            MilestoneName.MaxLength = BoardMilestone.NameLength;
            Description.MaxLength = BoardMilestone.DescriptionLength;
            TeamDates.ConnectCalendar(DueDate, DueDate, DuePicker);
            AutomationProperties.SetName(DuePicker, StringHelper.Format("Date.CalendarFor", StringHelper.GetString("Milestone.DueDate")));
            if (milestone != null)
            {
                Title = StringHelper.GetString("Milestone.Edit");
                projectName = milestone.ProjectName;
                MilestoneName.Text = milestone.Name;
                DueDate.Text = milestone.DueDate;
                Description.Text = milestone.Description;
                IsClosed.IsChecked = milestone.IsClosed;
                IsClosed.IsVisible = true;
                DeleteButton.IsVisible = true;
            }
            Header.Text = Title;
            ProjectInput.ItemsSource = projects.Select(project => project.Name).ToArray();
            ProjectInput.SelectedIndex = projects.FindIndex(project => string.Equals(project.Name, projectName, StringComparison.OrdinalIgnoreCase));
            if (projects.Count == 1)
            {
                ProjectInput.SelectedIndex = 0;
            }
            // 티켓이 들어 있을 수 있으므로 만든 뒤에는 프로젝트를 바꾸지 않는다.
            ProjectInput.IsEnabled = milestone == null;
            ProjectArea.IsVisible = projects.Count > 1;
            ProjectInput.SelectionChanged += (_, _) => ListTickets();
            Query.TextChanged += (_, _) => FilterTickets();
            ListTickets();
            KeyDown += HandleKey;
            Closing += PreventCloseWhileBusy;
            Opened += (_, _) => MilestoneName.Focus();
        }

        // 이미 넣은 티켓을 위에 두고, 다음으로 아직 마일스톤이 없는 끝나지 않은 티켓을 둔다.
        private void ListTickets()
        {
            _choices = _tickets.Where(ticket => ticket.ProjectName == ProjectName)
                .Select(ticket => new TicketChoice(ticket, _original, ShowChosenCount))
                .OrderBy(choice => choice.WasIn == false).ThenBy(choice => choice.Ticket.Status == "종료").ThenBy(choice => choice.Ticket.Milestone != null).ThenByDescending(choice => choice.Ticket.Number)
                .ToList();
            ShowChosenCount();
            FilterTickets();
        }

        private void FilterTickets()
        {
            var query = Query.Text?.Trim();
            var found = _choices.Where(choice => choice.Ticket.MatchesText(query)).ToList();
            Choices.ItemsSource = found;
            ChoiceScroll.Offset = default;
            NoChoices.IsVisible = found.Count == 0;
            NoChoices.Text = StringHelper.GetString("Ticket.NoMatch");
            if (_choices.Count == 0)
            {
                NoChoices.Text = StringHelper.GetString("Milestone.NoProjectTickets");
                if (ProjectName.Length == 0)
                {
                    NoChoices.Text = StringHelper.GetString("Project.Missing");
                }
            }
        }

        private void ShowChosenCount()
        {
            ChosenCount.Text = StringHelper.Format("Milestone.Chosen", _choices.Count(choice => choice.IsChosen));
        }

        private async void SaveMilestone(object sender, RoutedEventArgs arguments)
        {
            if (_busy == true)
            {
                return;
            }
            if (DeleteConfirmation.IsVisible == true)
            {
                return;
            }
            var name = MilestoneName.Text?.Trim() ?? string.Empty;
            if (name.Length == 0)
            {
                ShowNotice(StringHelper.GetString("Milestone.NameMissing"));
                MilestoneName.Focus();
                return;
            }
            if (ProjectName.Length == 0)
            {
                ShowNotice(StringHelper.GetString("Project.Missing"));
                ProjectInput.Focus();
                return;
            }
            BoardMilestone milestone = new()
            {
                Number = _original?.Number ?? 0,
                Name = name,
                DueDate = DueDate.Text?.Trim() ?? string.Empty,
                Description = Description.Text?.Trim() ?? string.Empty,
                IsClosed = IsClosed.IsChecked == true,
                ProjectName = ProjectName
            };
            if (await TryCommit(milestone) == true)
            {
                Close();
            }
        }

        private void RequestDelete(object sender, RoutedEventArgs arguments)
        {
            Notice.Text = string.Empty;
            DeleteQuestion.Text = StringHelper.Format("Milestone.DeleteQuestion", _original.Name);
            DeleteGuide.Text = StringHelper.Format("Milestone.DeleteGuide", _choices.Count(choice => choice.WasIn));
            ShowDeleteConfirmation(true);
            KeepButton.Focus();
        }

        private void CancelDelete(object sender, RoutedEventArgs arguments)
        {
            ShowDeleteConfirmation(false);
            DeleteButton.Focus();
        }

        private void ShowDeleteConfirmation(bool isShown)
        {
            Fields.IsEnabled = isShown == false;
            TicketArea.IsEnabled = isShown == false;
            Actions.IsVisible = isShown == false;
            DeleteConfirmation.IsVisible = isShown;
        }

        private async void ConfirmDelete(object sender, RoutedEventArgs arguments)
        {
            if (_busy == true)
            {
                return;
            }
            if (await TryCommit(null) == false)
            {
                CancelDelete(sender, arguments);
                return;
            }
            Close();
        }

        // milestone이 null이면 지운다.
        private async Task<bool> TryCommit(BoardMilestone milestone)
        {
            int[] added = [];
            int[] removed = [];
            if (milestone != null)
            {
                added = _choices.Where(choice => choice.IsChosen == true).Where(choice => choice.WasIn == false).Select(choice => choice.Ticket.Number).ToArray();
                removed = _choices.Where(choice => choice.IsChosen == false).Where(choice => choice.WasIn == true).Select(choice => choice.Ticket.Number).ToArray();
            }
            _busy = true;
            IsEnabled = false;
            Notice.Text = string.Empty;
            try
            {
                milestone?.Check();
                IsChanged = true;
                Saved = await _store.RunAsync(() => _store.SaveMilestone(milestone, _original, added, removed));
                return true;
            }
            catch (UnknownResultException exception)
            {
                ShowNotice(exception.Message);
                return false;
            }
            catch (Exception exception)
            {
                ShowNotice(StringHelper.Format("Milestone.ChangeFailed", exception.Message));
                return false;
            }
            finally
            {
                _busy = false;
                IsEnabled = true;
            }
        }

        private void ShowNotice(string message)
        {
            Notice.Text = message;
            ToolTip.SetTip(Notice, message);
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
            Close();
        }

        // 찾기 칸에서 누른 Enter로 저장되지 않게 한다.
        private void KeepEnter(object sender, KeyEventArgs arguments)
        {
            if (arguments.Key == Key.Enter)
            {
                arguments.Handled = true;
            }
        }

        private void HandleKey(object sender, KeyEventArgs arguments)
        {
            if (arguments.Key == Key.Escape)
            {
                arguments.Handled = true;
                if (DeleteConfirmation.IsVisible == true)
                {
                    CancelDelete(sender, arguments);
                    return;
                }
                Close();
                return;
            }
            if (arguments.KeyModifiers != KeyModifiers.Control)
            {
                return;
            }
            if (arguments.Key == Key.S)
            {
                arguments.Handled = true;
                SaveMilestone(sender, arguments);
            }
        }
    }
}
