using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Workboard.Core;

namespace Workboard
{
    public partial class TicketEditor : Window
    {
        private const string MissingTitle = "제목을 입력하세요.";
        private readonly DbActor _database;
        private readonly TicketStore _store;
        private readonly Ticket _draft;
        private readonly List<string> _choices = new();
        private bool _saving;

        public TicketEditor()
        {
            InitializeComponent();
        }

        internal TicketEditor(DbActor database, TicketStore store, Ticket draft, bool advance, string[] teams, List<BoardProject> projects) : this()
        {
            _database = database;
            _store = store;
            _draft = draft;
            Header.Text = $"{draft.Id}  ·  티켓 편집";
            if (draft.Number == 0)
            {
                Header.Text = "새 티켓";
                SaveButton.Content = "티켓 등록";
            }
            Title = Header.Text;
            SetTransitions(advance);
            Priority.ItemsSource = Ticket.Priorities;
            Priority.SelectedItem = draft.Priority;
            IssueTitle.Text = draft.Title;
            IssueTitle.TextChanged += ClearTitleWarning;
            Assignment.SetValues(projects, draft.ProjectName, draft.Number > 0, teams, draft.GroupName, draft.StartDate, draft.DueDate, false, Notice);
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
            Before.ShowFiles("수정 전", draft.Before, true);
            After.ShowFiles("수정 후", draft.After, true);
            KeyDown += HandleKey;
            Closing += PreventCloseWhileSaving;
            Opened += FocusEntry;
        }

        internal static string ActionLabel(string status)
        {
            return status switch
            {
                "미처리" => "개발 시작",
                "작업 중" => "기획 확인 요청",
                "수정 완료" => "QA 검수 요청",
                "재검수" => "검수 통과",
                "종료" => "재오픈",
                _ => throw new ArgumentException($"알 수 없는 상태입니다. {status}")
            };
        }

        private void SetTransitions(bool advance)
        {
            var current = _draft.Status;
            _choices.Add(current);
            List<string> labels = new() { _draft.StageLabel };
            if (_draft.Number > 0)
            {
                labels[0] = $"{_draft.StageLabel} 유지";
                foreach (var next in _draft.NextStatuses())
                {
                    _choices.Add(next);
                    if (next == Ticket.Statuses[0])
                    {
                        labels.Add(current switch
                        {
                            "작업 중" => "개발 대기로 되돌리기",
                            "종료" => "재오픈  →  개발 대기",
                            _ => "반려  →  개발 대기"
                        });
                        continue;
                    }
                    labels.Add(current switch
                    {
                        "작업 중" => "수정 완료  →  기획 확인",
                        "수정 완료" => "기획 확인 완료  →  QA 검수",
                        "재검수" => "검수 통과  →  종료",
                        _ => ActionLabel(current)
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
            Planner.Text = _draft.Planner;
            Assignee.Text = _draft.Assignee;
            Reviewer.Text = _draft.Reviewer;
            Tester.Text = _draft.Tester;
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

        private void ReadWorkers()
        {
            _draft.Planner = ReadText(Planner);
            _draft.Assignee = ReadText(Assignee);
            _draft.Reviewer = ReadText(Reviewer);
            _draft.Tester = ReadText(Tester);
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
            NextOwner.Text = $"저장 후 담당  {owner}";
            if (owner.Length == 0)
            {
                NextOwner.Text = "종료 후 담당 없음";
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
                await _database.ExecuteAsync(() => _store.Save(_draft));
            }
            catch (Exception exception)
            {
                Notice.Text = $"저장하지 못했습니다. {exception.Message}";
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
