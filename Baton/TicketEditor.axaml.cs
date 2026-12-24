using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Baton.Core;
using Baton.Localization;

namespace Baton
{
    public partial class TicketEditor : Window
    {
        private static readonly string MissingTitle = StringHelper.GetString("Ticket.TitleMissing");
        private readonly BoardClient _store;
        private readonly Ticket _draft;
        private readonly BoardTeams _boardTeams = BoardTeams.Empty;
        private readonly BoardMilestones _milestones = BoardMilestones.Empty;
        // 고른 프로젝트의 마일스톤이다. 화면의 첫 항목은 마일스톤 없음이다.
        private List<BoardMilestone> _milestoneChoices = new();
        private readonly List<string> _choices = new();
        private bool _saving;

        public TicketEditor()
        {
            InitializeComponent();
        }

        internal TicketEditor(BoardClient store, Ticket draft, bool advance, string[] teams, BoardTeams boardTeams, List<BoardProject> projects, BoardMilestones milestones) : this()
        {
            _store = store;
            _draft = draft;
            _boardTeams = boardTeams;
            _milestones = milestones;
            Header.Text = $"{draft.Id}  ·  {StringHelper.GetString("Ticket.Edit")}";
            if (draft.Number == 0)
            {
                Header.Text = StringHelper.GetString("Ticket.New");
                SaveButton.Content = StringHelper.GetString("Ticket.Register");
            }
            Title = Header.Text;
            SetTransitions(advance);
            Priority.ItemsSource = Ticket.Priorities;
            Priority.SelectedItem = draft.Priority;
            IssueTitle.Text = draft.Title;
            IssueTitle.TextChanged += ClearTitleWarning;
            Assignment.SetValues(projects, draft.ProjectName, draft.Number > 0, teams, draft.GroupName, draft.StartDate, draft.DueDate, false, Notice);
            ShowMilestones();
            Assignment.ProjectChanged += ShowMilestones;
            SetAssignments(advance);
            FoundBuild.Text = draft.FoundBuild;
            FixedBuild.Text = draft.FixedBuild;
            Actual.Text = draft.Actual;
            Steps.Text = draft.Steps;
            Expected.Text = draft.Expected;
            WorkNotes.Text = draft.WorkNotes;
            Fix.Text = draft.Fix;
            Review.Text = draft.Review;
            History.Text = draft.History;
            HistoryPanel.IsVisible = draft.History.Length > 0;
            Before.ShowFiles(StringHelper.GetString("Common.Before"), draft.Before, true);
            After.ShowFiles(StringHelper.GetString("Common.After"), draft.After, true);
            KeyDown += HandleKey;
            Closing += PreventCloseWhileSaving;
            Opened += FocusEntry;
        }

        private void ShowMilestones()
        {
            _milestoneChoices = _milestones.Ordered.Where(milestone => milestone.IsIn(Assignment.ProjectName)).Where(IsOffered).ToList();
            List<string> labels = new() { StringHelper.GetString("Milestone.None") };
            foreach (var milestone in _milestoneChoices)
            {
                var label = milestone.Name;
                if (milestone.IsClosed == true)
                {
                    label = StringHelper.Format("Milestone.ClosedName", label);
                }
                labels.Add(label);
            }
            Milestone.ItemsSource = labels;
            Milestone.SelectedIndex = _milestoneChoices.FindIndex(milestone => milestone.Number == _draft.Milestone?.Number) + 1;
        }

        // 완료한 마일스톤은 이 티켓이 이미 들어 있을 때만 보인다.
        private bool IsOffered(BoardMilestone milestone)
        {
            if (milestone.IsClosed == false)
            {
                return true;
            }
            return milestone.Number == _draft.Milestone?.Number;
        }

        internal static string ActionLabel(Ticket ticket)
        {
            return ticket.Status switch
            {
                "미처리" => StringHelper.GetString("Stage.StartDevelopment"),
                "작업 중" => StringHelper.Format("Stage.Request", ticket.Stages.NameOf("수정 완료")),
                "수정 완료" => StringHelper.Format("Stage.Request", ticket.Stages.NameOf("재검수")),
                "재검수" => StringHelper.GetString("Stage.PassQa"),
                "종료" => StringHelper.GetString("Stage.Reopen"),
                _ => throw new ArgumentException(StringHelper.Format("Stage.Unknown", ticket.Status))
            };
        }

        private void SetTransitions(bool advance)
        {
            var current = _draft.Status;
            _choices.Add(current);
            List<string> labels = new() { _draft.StageLabel };
            if (_draft.Number > 0)
            {
                labels[0] = StringHelper.Format("Stage.Keep", _draft.StageLabel);
                foreach (var next in _draft.NextStatuses())
                {
                    _choices.Add(next);
                    var nextLabel = _draft.Stages.NameOf(next);
                    if (next == Ticket.Statuses[0])
                    {
                        labels.Add(current switch
                        {
                            "작업 중" => StringHelper.Format("Stage.ReturnToWaiting", nextLabel),
                            "종료" => StringHelper.Format("Stage.ReopenToWaiting", nextLabel),
                            _ => StringHelper.Format("Stage.RejectToWaiting", nextLabel)
                        });
                        continue;
                    }
                    labels.Add(current switch
                    {
                        "작업 중" => StringHelper.Format("Stage.FixedToReview", nextLabel),
                        "수정 완료" => StringHelper.Format("Stage.ReviewedToQa", _draft.StageLabel, nextLabel),
                        "재검수" => StringHelper.Format("Stage.PassedToClosed", nextLabel),
                        _ => ActionLabel(_draft)
                    });
                }
            }
            Status.ItemsSource = labels;
            Status.SelectedIndex = 0;
            if (advance == true)
            {
                Status.SelectedIndex = 1;
            }
            Status.IsEnabled = labels.Count > 1;
        }

        private void SetAssignments(bool advance)
        {
            Roles.IsExpanded = _draft.Number == 0;
            if (advance == true)
            {
                Roles.IsExpanded = true;
            }
            ShowWorker(Planner, _draft.Planner);
            ShowWorker(Assignee, _draft.Assignee);
            ShowWorker(Reviewer, _draft.Reviewer);
            ShowWorker(Tester, _draft.Tester);
            ShowCandidates();
            Assignment.TeamChanged += ShowCandidates;
            SetPeriod(PlanningStart, PlanningEnd, PlanningStartPicker, PlanningEndPicker, _draft.PlanningStart, _draft.PlanningEnd);
            SetPeriod(DevelopmentStart, DevelopmentEnd, DevelopmentStartPicker, DevelopmentEndPicker, _draft.DevelopmentStart, _draft.DevelopmentEnd);
            SetPeriod(ReviewStart, ReviewEnd, ReviewStartPicker, ReviewEndPicker, _draft.ReviewStart, _draft.ReviewEnd);
            SetPeriod(QaStart, QaEnd, QaStartPicker, QaEndPicker, _draft.QaStart, _draft.QaEnd);
            Planner.TextChanged += UpdateHandoff;
            Assignee.TextChanged += UpdateHandoff;
            Reviewer.TextChanged += UpdateHandoff;
            Tester.TextChanged += UpdateHandoff;
            Status.SelectionChanged += UpdateHandoff;
            ShowHandoff();
        }

        private static void SetPeriod(TextBox startInput, TextBox endInput, Button startPicker, Button endPicker, string start, string end)
        {
            startInput.Text = start;
            endInput.Text = end;
            TeamDates.ConnectCalendar(startInput, endInput, startPicker);
            TeamDates.ConnectCalendar(endInput, startInput, endPicker);
        }

        // 등록한 사람은 빈칸을 눌러 목록에서 고르거나 이름이나 아이디의 일부를 입력해 고른다. 등록하지 않은 사람은 이름을 그대로 적는다.
        private void ShowWorker(AutoCompleteBox input, string worker)
        {
            input.Text = _draft.People.Describe(worker);
            input.Tapped += (_, _) =>
            {
                if (string.IsNullOrEmpty(input.Text) == true)
                {
                    input.IsDropDownOpen = true;
                }
            };
        }

        // 고른 팀의 멤버를 먼저 보인다. 다른 팀 사람도 맡을 수 있으므로 나머지도 그 아래에 둔다.
        private void ShowCandidates()
        {
            var team = _boardTeams.Find(Assignment.Team);
            var people = _draft.People.Items.OrderBy(person => team?.Members.Contains(person.Id) != true).ThenBy(person => person.FullName, StringComparer.CurrentCultureIgnoreCase).Select(person => person.FullName).ToList();
            foreach (var input in new[] { Planner, Assignee, Reviewer, Tester })
            {
                // 목록에서 고른 담당자는 목록을 바꿀 때 지워지므로 다시 넣는다.
                var worker = input.Text;
                input.ItemsSource = people;
                input.Text = worker;
            }
        }

        private string ReadWorker(AutoCompleteBox input)
        {
            return _draft.People.Recognize(input.Text?.Trim() ?? string.Empty);
        }

        private void ReadWorkers()
        {
            _draft.Planner = ReadWorker(Planner);
            _draft.Assignee = ReadWorker(Assignee);
            _draft.Reviewer = ReadWorker(Reviewer);
            _draft.Tester = ReadWorker(Tester);
        }

        private void UpdateHandoff(object sender, EventArgs arguments)
        {
            if (_saving == true)
            {
                return;
            }
            ReadWorkers();
            ShowHandoff();
        }

        private void ShowHandoff()
        {
            Handoff.Text = _draft.HandoffText;
            ToolTip.SetTip(Handoff, Handoff.Text);
            if (Status.SelectedIndex < 0)
            {
                return;
            }
            var owner = _draft.AssigneeFor(_choices[Status.SelectedIndex]);
            NextOwner.Text = StringHelper.Format("Stage.NextOwner", owner);
            if (owner.Length == 0)
            {
                NextOwner.Text = StringHelper.Format("Stage.NoNextOwner", _draft.Stages.NameOf(_choices[Status.SelectedIndex]));
            }
            ToolTip.SetTip(NextOwner, NextOwner.Text);
        }

        private void FocusEntry(object sender, EventArgs arguments)
        {
            if (Status.SelectedIndex == 0)
            {
                IssueTitle.Focus();
                return;
            }
            switch (_draft.Status)
            {
                case "미처리":
                case "종료":
                    Assignee.Focus();
                    Assignee.BringIntoView();
                    break;
                case "작업 중":
                    Fix.Focus();
                    Fix.BringIntoView();
                    break;
                default:
                    Review.Focus();
                    Review.BringIntoView();
                    break;
            }
        }

        private void PreventCloseWhileSaving(object sender, WindowClosingEventArgs arguments)
        {
            if (_saving == true)
            {
                arguments.Cancel = true;
            }
        }

        private static string ReadText(TextBox input)
        {
            return input.Text?.Trim() ?? string.Empty;
        }

        private void ClearTitleWarning(object sender, TextChangedEventArgs arguments)
        {
            if (Notice.Text == MissingTitle)
            {
                if (ReadText(IssueTitle).Length > 0)
                {
                    Notice.Text = string.Empty;
                }
            }
        }

        private async void SaveTicket(object sender, RoutedEventArgs arguments)
        {
            if (_saving == true)
            {
                return;
            }
            if (ReadText(IssueTitle).Length == 0)
            {
                Notice.Text = MissingTitle;
                IssueTitle.Focus();
                IssueTitle.BringIntoView();
                return;
            }
            if (Assignment.ValidateInputs(out var message) == false)
            {
                Notice.Text = message;
                return;
            }
            _saving = true;
            IsEnabled = false;
            try
            {
                _draft.Title = ReadText(IssueTitle);
                _draft.Status = _choices[Status.SelectedIndex];
                _draft.Priority = (string)Priority.SelectedItem;
                if (_draft.Number == 0)
                {
                    _draft.ProjectName = Assignment.ProjectName;
                }
                _draft.Milestone = null;
                if (Milestone.SelectedIndex > 0)
                {
                    _draft.Milestone = _milestoneChoices[Milestone.SelectedIndex - 1];
                }
                _draft.GroupName = Assignment.Team;
                _draft.StartDate = Assignment.StartDate;
                _draft.DueDate = Assignment.EndDate;
                ReadWorkers();
                _draft.SetDates("기획", ReadText(PlanningStart), ReadText(PlanningEnd));
                _draft.SetDates("개발", ReadText(DevelopmentStart), ReadText(DevelopmentEnd));
                _draft.SetDates("기획 확인", ReadText(ReviewStart), ReadText(ReviewEnd));
                _draft.SetDates("QA", ReadText(QaStart), ReadText(QaEnd));
                _draft.FoundBuild = ReadText(FoundBuild);
                _draft.FixedBuild = ReadText(FixedBuild);
                _draft.Actual = ReadText(Actual);
                _draft.Steps = ReadText(Steps);
                _draft.Expected = ReadText(Expected);
                _draft.WorkNotes = ReadText(WorkNotes);
                _draft.Fix = ReadText(Fix);
                _draft.Review = ReadText(Review);
                await _store.RunAsync(() => _store.Save(_draft));
            }
            catch (UnknownResultException exception)
            {
                Notice.Text = exception.Message;
                return;
            }
            catch (Exception exception)
            {
                Notice.Text = StringHelper.Format("Ticket.SaveFailed", exception.Message);
                return;
            }
            finally
            {
                _saving = false;
                IsEnabled = true;
            }
            Close(_draft);
        }

        private void CancelEdit(object sender, RoutedEventArgs arguments)
        {
            Close();
        }

        private void HandleKey(object sender, KeyEventArgs arguments)
        {
            if (arguments.Key == Key.Escape)
            {
                arguments.Handled = true;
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
                SaveTicket(sender, arguments);
            }
        }
    }
}
