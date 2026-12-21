using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using System.Globalization;
using Workboard.Core;

namespace Workboard
{
    public partial class TeamDates : UserControl
    {
        private const string DateFormat = "yyyy-MM-dd";
        private bool _schedule;
        private string _validationMessage;

        internal string ProjectName => ProjectInput.SelectedItem as string ?? string.Empty;
        internal string Team => TeamInput.Text?.Trim() ?? string.Empty;
        internal string StartDate => StartInput.Text?.Trim() ?? string.Empty;
        internal string EndDate => EndInput.Text?.Trim() ?? string.Empty;

        public TeamDates()
        {
            InitializeComponent();
            ConnectCalendar(StartInput, EndInput, StartPicker, ClearStart);
            ConnectCalendar(EndInput, StartInput, EndPicker, ClearEnd);
        }

        internal void SetValues(List<BoardProject> projects, string projectName, bool existing, string[] teams, string team, string startDate, string endDate, bool schedule, TextBlock notice)
        {
            _schedule = schedule;
            ProjectInput.ItemsSource = projects.Select(project => project.Name).ToArray();
            ProjectInput.SelectedIndex = projects.FindIndex(project => string.Equals(project.Name, projectName, StringComparison.OrdinalIgnoreCase));
            ProjectInput.IsEnabled = !existing;
            if (!existing)
            {
                if (projects.Count == 1)
                {
                    ProjectInput.SelectedIndex = 0;
                }
            }
            ToolTip.SetTip(ProjectInput, ProjectName);
            ProjectInput.SelectionChanged += (_, _) =>
            {
                ToolTip.SetTip(ProjectInput, ProjectName);
                if (notice.Text == _validationMessage)
                {
                    notice.Text = string.Empty;
                }
            };
            TeamInput.ItemsSource = teams;
            TeamInput.Text = team;
            StartInput.Text = startDate;
            EndInput.Text = endDate;
            TeamLabel.Text = "팀";
            StartLabel.Text = "시작일";
            EndLabel.Text = "마감일";
            EndInput.PlaceholderText = DateFormat;
            ClearTeam.IsVisible = schedule == false;
            if (schedule == true)
            {
                TeamLabel.Text = "팀 (필수)";
                StartLabel.Text = "시작일 (필수)";
                EndLabel.Text = "종료일";
                EndInput.PlaceholderText = "비우면 당일";
            }
            AutomationProperties.SetName(EndInput, EndLabel.Text);
            AutomationProperties.SetName(EndPicker, $"{EndLabel.Text} 달력");
            AutomationProperties.SetName(ClearEnd, $"{EndLabel.Text} 비우기");
            AddHandler(TextBox.TextChangedEvent, (_, _) =>
            {
                if (notice.Text == _validationMessage)
                {
                    notice.Text = string.Empty;
                }
            });
        }

        internal bool ValidateInputs(out string message)
        {
            message = string.Empty;
            if (ProjectName.Length == 0)
            {
                return ShowError(ProjectInput, "프로젝트를 선택하세요.", out message);
            }
            if (_schedule == true)
            {
                if (Team.Length == 0)
                {
                    return ShowError(TeamInput, "일정을 관리할 팀을 선택하거나 입력하세요.", out message);
                }
                if (StartDate.Length == 0)
                {
                    return ShowError(StartInput, "일정 시작일을 입력하세요.", out message);
                }
            }
            if (StartDate.Length > 0)
            {
                if (TryReadDate(StartDate, out _) == false)
                {
                    return ShowError(StartInput, $"시작일에 {DateFormat} 형식의 올바른 날짜를 입력하세요.", out message);
                }
            }
            if (EndDate.Length == 0)
            {
                return true;
            }
            if (TryReadDate(EndDate, out _) == false)
            {
                return ShowError(EndInput, $"{EndLabel.Text}에 {DateFormat} 형식의 올바른 날짜를 입력하세요.", out message);
            }
            if (string.CompareOrdinal(StartDate, EndDate) > 0)
            {
                return ShowError(EndInput, $"{EndLabel.Text}은 시작일과 같거나 이후여야 합니다.", out message);
            }
            return true;
        }

        private bool ShowError(Control input, string description, out string message)
        {
            _validationMessage = description;
            message = description;
            input.Focus();
            input.BringIntoView();
            return false;
        }

        private static bool TryReadDate(string text, out DateOnly date)
        {
            return DateOnly.TryParseExact(text, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
        }

        internal static void ConnectCalendar(TextBox input, TextBox otherInput, Button picker, Button clear = null)
        {
            var flyout = (Flyout)picker.Flyout;
            var calendar = (Avalonia.Controls.Calendar)flyout.Content;
            flyout.Opening += (_, _) =>
            {
                calendar.SelectedDate = null;
                calendar.DisplayMode = CalendarMode.Month;
                if (TryReadDate(input.Text?.Trim(), out var date) == false)
                {
                    if (TryReadDate(otherInput.Text?.Trim(), out date) == false)
                    {
                        date = DateOnly.FromDateTime(DateTime.Today);
                    }
                }
                calendar.DisplayDate = date.ToDateTime(TimeOnly.MinValue);
            };
            calendar.SelectedDatesChanged += (_, _) =>
            {
                if (calendar.SelectedDate is DateTime date)
                {
                    input.Text = date.ToString(DateFormat, CultureInfo.InvariantCulture);
                    flyout.Hide();
                    input.Focus();
                }
            };
            if (clear == null)
            {
                return;
            }
            clear.Click += (_, _) =>
            {
                input.Text = string.Empty;
                input.Focus();
            };
        }

        private void ClearTeamClicked(object sender, RoutedEventArgs arguments)
        {
            TeamInput.SelectedIndex = -1;
            TeamInput.Text = string.Empty;
            TeamInput.Focus();
        }
    }
}
