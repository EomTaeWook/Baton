using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Baton.Core;
using Baton.Localization;
using System.Globalization;

namespace Baton
{
    public partial class MainWindow
    {
        private List<TeamSchedule> _schedules = new();
        // 보드에 만든 팀과 티켓이나 일정에만 적힌 팀의 이름이다.
        private string[] _teams = [];
        private BoardTeams _boardTeams = BoardTeams.Empty;

        private string[] UsedTeams => BoardTeams.ListNames(_tickets.Select(ticket => ticket.GroupName).Concat(_schedules.Select(schedule => schedule.Team)));

        private string SelectedTeam
        {
            get
            {
                if (TeamFilter.SelectedIndex < 2)
                {
                    return string.Empty;
                }
                return TeamFilter.SelectedItem as string ?? string.Empty;
            }
        }

        private void UpdateTeamChoices()
        {
            var selected = SelectedTeam;
            var index = Math.Max(0, TeamFilter.SelectedIndex);
            _teams = BoardTeams.ListNames(_boardTeams.Items.Select(team => team.Name).Concat(UsedTeams));
            if (index >= 2)
            {
                var found = Array.FindIndex(_teams, team => string.Equals(team, selected, StringComparison.OrdinalIgnoreCase));
                index = 0;
                if (found >= 0)
                {
                    index = found + 2;
                }
            }
            List<object> choices = new() { StringHelper.GetString("Team.All"), StringHelper.GetString("Team.None") };
            choices.AddRange(_teams);
            ComboBoxItem manage = new() { Content = StringHelper.GetString("Team.Manage"), ContentTemplate = (IDataTemplate)Resources["RegisterItem"] };
            manage.Classes.Add("register");
            choices.Add(manage);
            TeamFilter.ItemsSource = choices;
            TeamFilter.SelectedIndex = index;
        }

        private void TeamChanged(object sender, SelectionChangedEventArgs arguments)
        {
            if (_loading == true)
            {
                return;
            }
            if (TeamFilter.SelectedItem is ComboBoxItem)
            {
                OpenFromFilter(TeamFilter, arguments.RemovedItems, OpenTeamSettings);
                return;
            }
            FilterChanged(sender, arguments);
        }

        private bool MatchesTeam(string team)
        {
            if (TeamFilter.SelectedIndex <= 0)
            {
                return true;
            }
            return string.Equals(team, SelectedTeam, StringComparison.OrdinalIgnoreCase);
        }

        private bool MatchesPeriod(string start, string end)
        {
            if (DateFilter.SelectedIndex <= 0)
            {
                return true;
            }
            if (start.Length == 0)
            {
                start = end;
            }
            if (DateFilter.SelectedIndex == 4)
            {
                return start.Length == 0;
            }
            if (start.Length == 0)
            {
                return false;
            }
            if (end.Length == 0)
            {
                end = start;
            }
            var first = DateTime.Today;
            var last = first;
            if (DateFilter.SelectedIndex == 2)
            {
                first = first.AddDays(-(((int)first.DayOfWeek + 6) % 7));
                last = first.AddDays(6);
            }
            if (DateFilter.SelectedIndex == 3)
            {
                first = first.AddDays(1 - first.Day);
                last = first.AddMonths(1).AddDays(-1);
            }
            if (string.CompareOrdinal(end, first.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) < 0)
            {
                return false;
            }
            return string.CompareOrdinal(start, last.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) <= 0;
        }

        private bool MatchesScheduleText(TeamSchedule schedule)
        {
            var query = SearchBox.Text?.Trim() ?? string.Empty;
            return new[] { schedule.ProjectName, schedule.Team, schedule.Title, schedule.Notes, schedule.ScheduleText }.Any(field => field.Contains(query, StringComparison.OrdinalIgnoreCase));
        }

        private void FillSchedules()
        {
            CancelPlacement();
            if (WorkerPanel.IsVisible)
            {
                FillWorkers();
                return;
            }
            if (TimelinePanel.IsVisible)
            {
                FillTimeline();
                return;
            }
            List<(string Team, string Date, object Item)> rows = new();
            var query = SearchBox.Text?.Trim();
            foreach (var ticket in ViewerTickets.Where(ticket => MatchesTeam(ticket.GroupName)).Where(ticket => ticket.MatchesText(query)).Where(ticket => MatchesPeriod(ticket.StartDate, ticket.DueDate)))
            {
                var date = ticket.StartDate;
                if (date.Length == 0)
                {
                    date = ticket.DueDate;
                }
                rows.Add((ticket.GroupName, date, ticket));
            }
            var ticketCount = rows.Count;
            foreach (var schedule in ViewerSchedules.Where(schedule => MatchesTeam(schedule.Team)).Where(MatchesScheduleText).Where(schedule => MatchesPeriod(schedule.StartDate, schedule.EndDate)))
            {
                rows.Add((schedule.Team, schedule.StartDate, schedule));
            }

            TeamGroups.Children.Clear();
            ScheduleSummary.Text = ScheduleCounts("Schedule.Counts", ticketCount, rows.Count - ticketCount);
            EmptySchedule.IsVisible = rows.Count == 0;
            var groups = rows.GroupBy(row => row.Team, StringComparer.OrdinalIgnoreCase).OrderBy(group => group.Key.Length == 0).ThenBy(group => group.Key, StringComparer.CurrentCultureIgnoreCase);
            foreach (var group in groups)
            {
                var name = group.Key;
                if (name.Length == 0)
                {
                    name = StringHelper.GetString("Team.None");
                }
                StackPanel section = new();
                Grid heading = new() { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 14, Margin = new(18, 14) };
                heading.Children.Add(new TextBlock { Text = name, Classes = { "section" }, TextWrapping = TextWrapping.Wrap });
                if (group.Count() < rows.Count)
                {
                    var tickets = group.Count(row => row.Item is Ticket);
                    TextBlock counts = new() { Text = ScheduleCounts("Schedule.GroupCounts", tickets, group.Count() - tickets), Classes = { "caption" }, VerticalAlignment = VerticalAlignment.Center };
                    Grid.SetColumn(counts, 1);
                    heading.Children.Add(counts);
                }
                section.Children.Add(heading);
                foreach (var row in group.OrderBy(row => row.Date.Length == 0).ThenBy(row => row.Date, StringComparer.Ordinal))
                {
                    var template = "ScheduledTicket";
                    if (row.Item is TeamSchedule)
                    {
                        template = "ScheduleEntry";
                    }
                    section.Children.Add(new ContentControl { Content = row.Item, ContentTemplate = (IDataTemplate)Resources[template], HorizontalContentAlignment = HorizontalAlignment.Stretch });
                }
                TeamGroups.Children.Add(new Border { Classes = { "surface" }, Child = section, ClipToBounds = true });
            }
        }

        // 내 것만 볼 때는 팀 일정을 숨기므로 없는 것처럼 0건이라고 적지 않는다.
        private string ScheduleCounts(string key, int tickets, int schedules)
        {
            if (MineFilter.IsChecked == true)
            {
                return StringHelper.Format("Ticket.Count", tickets);
            }
            return StringHelper.Format(key, tickets, schedules);
        }

        private void ShowSchedules(object sender, RoutedEventArgs arguments)
        {
            SetMode(ScheduleMode);
        }

        private void ShowScheduledTicket(object sender, RoutedEventArgs arguments)
        {
            if (sender is Button { DataContext: Ticket ticket })
            {
                if (Matches(ticket) == false)
                {
                    ResetTicketFilters();
                }
                SetMode(ListMode, ticket.Number);
            }
        }

        private void NewSchedule(object sender, RoutedEventArgs arguments)
        {
            var date = DateOnly.FromDateTime(DateTime.Today);
            if (TimelinePanel.IsVisible)
            {
                if (InView(date, date) == false)
                {
                    date = _firstDay;
                }
            }
            OpenSchedule(new TeamSchedule { ProjectName = SelectedProject, Team = SelectedTeam, StartDate = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) });
        }

        private void EditSchedule(object sender, RoutedEventArgs arguments)
        {
            if (sender is Button { DataContext: TeamSchedule schedule })
            {
                OpenSchedule(schedule);
            }
        }

        private void CancelScheduleDelete(object sender, RoutedEventArgs arguments)
        {
            CloseFlyout(sender);
        }

        private async void DeleteSchedule(object sender, RoutedEventArgs arguments)
        {
            if (sender is not Button { DataContext: TeamSchedule schedule })
            {
                return;
            }
            if (_editing)
            {
                return;
            }
            if (_loading)
            {
                return;
            }
            _editing = true;
            CloseFlyout(sender);
            IsEnabled = false;
            try
            {
                await _store.RunAsync(() => _store.DeleteSchedule(schedule));
                await LoadBoard(_store);
            }
            catch (Exception exception)
            {
                ShowError(exception);
            }
            finally
            {
                IsEnabled = true;
                _editing = false;
            }
        }

        private static void CloseFlyout(object sender)
        {
            ((Control)sender).FindLogicalAncestorOfType<Popup>().Close();
        }

        private async void OpenSchedule(TeamSchedule schedule)
        {
            if (_editing)
            {
                return;
            }
            if (_loading)
            {
                return;
            }
            _editing = true;
            try
            {
                ScheduleEditor dialog = new(_store, schedule, _teams, _projects);
                dialog.Width = Math.Min(dialog.Width, Bounds.Width);
                dialog.Height = Math.Min(dialog.Height, Bounds.Height);
                if (await dialog.ShowDialog<bool>(this) == false)
                {
                    return;
                }
                var saved = dialog.SavedSchedule;
                if (saved != null)
                {
                    if (!MatchesProject(saved.ProjectName))
                    {
                        ProjectFilter.SelectedItem = saved.ProjectName;
                    }
                    RevealDates(saved.StartDate, saved.EndDate);
                    if (MatchesTeam(saved.Team) == false)
                    {
                        TeamFilter.SelectedIndex = 0;
                    }
                    ShowEveryone();
                    if (MatchesPeriod(saved.StartDate, saved.EndDate) == false)
                    {
                        DateFilter.SelectedIndex = 0;
                    }
                    if (MatchesScheduleText(saved) == false)
                    {
                        SearchBox.Text = string.Empty;
                    }
                }
                await LoadBoard(_store);
            }
            catch (Exception exception)
            {
                ShowError(exception);
            }
            finally
            {
                _editing = false;
            }
        }
    }
}
