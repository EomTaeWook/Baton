using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using System.Globalization;
using Baton.Core;
using Baton.Localization;

namespace Baton
{
    public partial class TeamDates : UserControl
    {
        private const string DateFormat = "yyyy-MM-dd";
        private bool _schedule;
        private string _validationMessage;

        // 팀을 고르거나 이름을 입력할 때마다 발생한다.
        internal event Action TeamChanged;
        internal event Action ProjectChanged;

        internal string ProjectName => ProjectInput.SelectedItem as string ?? string.Empty;
        internal string Team => TeamInput.Text?.Trim() ?? string.Empty;
        internal string StartDate => StartInput.Text?.Trim() ?? string.Empty;
        internal string EndDate => EndInput.Text?.Trim() ?? string.Empty;

        public TeamDates()
        {
            InitializeComponent();
            ConnectCalendar(StartInput, EndInput, StartPicker, ClearStart);
            ConnectCalendar(EndInput, StartInput, EndPicker, ClearEnd);
            TeamInput.PropertyChanged += (_, change) =>
            {
                if (change.Property == ComboBox.TextProperty)
                {
                    TeamChanged?.Invoke();
                }
            };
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
                ProjectChanged?.Invoke();
            };
            TeamInput.ItemsSource = teams;
            TeamInput.Text = team;
            StartInput.Text = startDate;
            EndInput.Text = endDate;
            TeamLabel.Text = StringHelper.GetString("Team.Label");
            StartLabel.Text = StringHelper.GetString("Date.Start");
            EndLabel.Text = StringHelper.GetString("Date.Due");
            EndInput.PlaceholderText = DateFormat;
            ClearTeam.IsVisible = schedule == false;
            if (schedule == true)
            {
                TeamLabel.Text = StringHelper.GetString("Team.Required");
                StartLabel.Text = StringHelper.GetString("Date.StartRequired");
                EndLabel.Text = StringHelper.GetString("Date.End");
                EndInput.PlaceholderText = StringHelper.GetString("Date.EndPlaceholder");
            }
            AutomationProperties.SetName(EndInput, EndLabel.Text);
            AutomationProperties.SetName(EndPicker, StringHelper.Format("Date.CalendarFor", EndLabel.Text));
            AutomationProperties.SetName(ClearEnd, StringHelper.Format("Date.ClearFor", EndLabel.Text));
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
                return ShowError(ProjectInput, StringHelper.GetString("Project.Missing"), out message);
            }
            if (_schedule == true)
            {
                if (Team.Length == 0)
                {
                    return ShowError(TeamInput, StringHelper.GetString("Team.Missing"), out message);
                }
                if (StartDate.Length == 0)
                {
                    return ShowError(StartInput, StringHelper.GetString("Date.StartMissing"), out message);
                }
            }
            if (StartDate.Length > 0)
            {
                if (TryReadDate(StartDate, out _) == false)
                {
                    return ShowError(StartInput, StringHelper.Format("Date.Invalid", StringHelper.GetString("Date.Start"), DateFormat), out message);
                }
            }
            if (EndDate.Length == 0)
            {
                return true;
            }
            if (TryReadDate(EndDate, out _) == false)
            {
                return ShowError(EndInput, StringHelper.Format("Date.Invalid", EndLabel.Text, DateFormat), out message);
            }
            if (string.CompareOrdinal(StartDate, EndDate) > 0)
            {
                return ShowError(EndInput, StringHelper.Format("Date.EndBeforeStart", EndLabel.Text), out message);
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
