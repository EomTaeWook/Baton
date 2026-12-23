using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Baton.Core;
using Baton.Localization;
using System.Globalization;

namespace Baton
{
    public partial class MainWindow
    {
        private const int WeekLength = 7;
        private const int LaneHeight = 64;
        private const string WeekColumns = "138,*,*,*,*,*,*,*";
        private DateOnly _firstDay = Monday();

        private int DaysShown
        {
            get
            {
                if (WorkerPanel.IsVisible)
                {
                    return 5;
                }
                return WeekLength;
            }
        }

        private static DateOnly Monday()
        {
            var today = DateOnly.FromDateTime(DateTime.Today);
            return today.AddDays(-(((int)today.DayOfWeek + 6) % WeekLength));
        }

        private static DateOnly ReadDay(string date)
        {
            return DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        private static string FormatDay(DateOnly date)
        {
            return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        private void ChangeScheduleView(object sender, RoutedEventArgs arguments)
        {
            CancelPlacement();
            var timeline = sender == TimelineMode;
            var workers = sender == WorkerMode;
            var agenda = sender == AgendaMode;
            TimelinePanel.IsVisible = timeline;
            WorkerPanel.IsVisible = workers;
            TimelineActions.IsVisible = !agenda;
            TimelineLegend.IsVisible = timeline;
            NewScheduleButton.IsVisible = !workers;
            TimelineMode.Classes.Set("chosen", timeline);
            WorkerMode.Classes.Set("chosen", workers);
            AgendaMode.Classes.Set("chosen", agenda);
            ScheduleScroll.IsVisible = agenda;
            DateFilter.IsVisible = agenda;
            ScheduleSummary.IsVisible = agenda;
            EmptySchedule.IsVisible = false;
            SetFirstDay(_firstDay.DayNumber);
            FillSchedules();
        }

        private void ShiftTimeline(object sender, RoutedEventArgs arguments)
        {
            var day = Monday().DayNumber;
            if (sender == PreviousWeek)
            {
                day = _firstDay.DayNumber - WeekLength;
            }
            if (sender == NextWeek)
            {
                day = _firstDay.DayNumber + WeekLength;
            }
            if (sender == PreviousDay)
            {
                day = _firstDay.DayNumber - 1;
            }
            if (sender == NextDay)
            {
                day = _firstDay.DayNumber + 1;
            }
            SetFirstDay(day);
            FillSchedules();
        }

        private void PrepareCalendar(object sender, EventArgs arguments)
        {
            var calendar = (Avalonia.Controls.Calendar)((Flyout)PeriodButton.Flyout).Content;
            calendar.SelectedDate = null;
            calendar.DisplayMode = CalendarMode.Month;
            calendar.DisplayDate = _firstDay.ToDateTime(TimeOnly.MinValue);
        }

        private void GoToDate(object sender, SelectionChangedEventArgs arguments)
        {
            if (sender is Avalonia.Controls.Calendar { SelectedDate: DateTime day })
            {
                PeriodButton.Flyout.Hide();
                SetFirstDay(DateOnly.FromDateTime(day).DayNumber);
                FillSchedules();
            }
        }

        private void SetFirstDay(int number)
        {
            _firstDay = DateOnly.FromDayNumber(Math.Clamp(number, 0, DateOnly.MaxValue.DayNumber - DaysShown + 1));
        }

        private bool InView(DateOnly start, DateOnly end)
        {
            if (end < _firstDay)
            {
                return false;
            }
            return start.DayNumber < _firstDay.DayNumber + DaysShown;
        }

        private void RevealDates(string start, string end)
        {
            if (!TimelineActions.IsVisible)
            {
                return;
            }
            if (start.Length == 0)
            {
                start = end;
            }
            if (start.Length == 0)
            {
                return;
            }
            if (end.Length == 0)
            {
                end = start;
            }
            var first = ReadDay(start);
            if (!InView(first, ReadDay(end)))
            {
                SetFirstDay(first.DayNumber);
            }
        }

        private void AdjustTray(object sender, SizeChangedEventArgs arguments)
        {
            SetTrayHeight(arguments.NewSize.Height);
            WaitingTickets.ItemWidth = (arguments.NewSize.Width - 24) / Math.Max(1, Math.Floor((arguments.NewSize.Width - 24) / 264));
        }

        private void SetTrayHeight(double height)
        {
            var teamsHeight = TimelineTeams.RowDefinitions.Sum(row => row.MinHeight);
            var space = Math.Max(height * 0.27, height - TimelineHeader.Height - 60 - teamsHeight);
            var ticketHeight = LaneHeight + 2;
            WaitingScroll.MaxHeight = Math.Max(1, Math.Floor(space / ticketHeight)) * ticketHeight;
        }

        private void FillTimeline()
        {
            TimelineTeams.Children.Clear();
            TimelineTeams.RowDefinitions.Clear();
            WaitingTickets.Children.Clear();
            ShowDayHeadings(TimelineHeader, WeekColumns, StringHelper.GetString("Timeline.TeamColumn"));
            var query = SearchBox.Text?.Trim();
            var tickets = ViewerTickets.Where(ticket => MatchesTeam(ticket.GroupName)).Where(ticket => ticket.MatchesText(query)).ToList();
            var schedules = ViewerSchedules.Where(schedule => MatchesTeam(schedule.Team)).Where(MatchesScheduleText).ToList();
            // 만든 팀은 티켓이 없어도 줄을 보여 티켓을 끌어 놓을 수 있게 한다. 내 것만 볼 때는 내 티켓이 있는 팀만 남긴다.
            var boardTeams = _boardTeams.Items.Where(team => MineFilter.IsChecked == false).Select(team => team.Name);
            var teams = boardTeams.Concat(ViewerTickets.Select(ticket => ticket.GroupName)).Concat(ViewerSchedules.Select(schedule => schedule.Team)).Where(team => team.Length > 0)
                .Where(MatchesTeam).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase).ToList();
            if (tickets.Any(ticket => ticket.GroupName.Length == 0))
            {
                teams.Add(string.Empty);
            }
            if (teams.Count == 0)
            {
                teams.Add(SelectedTeam);
            }
            foreach (var team in teams)
            {
                List<(DateOnly Start, DateOnly End, object Item)> entries = new();
                foreach (var ticket in tickets.Where(ticket => string.Equals(ticket.GroupName, team, StringComparison.OrdinalIgnoreCase)))
                {
                    if (ticket.ScheduleText.Length == 0)
                    {
                        WaitingTickets.Children.Add(CreateBlock(ticket, true, false, false));
                        continue;
                    }
                    AddEntry(ticket.StartDate, ticket.DueDate, ticket);
                }
                foreach (var schedule in schedules.Where(schedule => string.Equals(schedule.Team, team, StringComparison.OrdinalIgnoreCase)))
                {
                    AddEntry(schedule.StartDate, schedule.EndDate, schedule);
                }
                ShowTeamLanes(team, entries);

                void AddEntry(string start, string end, object item)
                {
                    if (start.Length == 0)
                    {
                        start = end;
                    }
                    if (end.Length == 0)
                    {
                        end = start;
                    }
                    var first = ReadDay(start);
                    var last = ReadDay(end);
                    if (InView(first, last))
                    {
                        entries.Add((first, last, item));
                    }
                }
            }
            WaitingCount.Text = StringHelper.Format("Timeline.WaitingCount", WaitingTickets.Children.Count);
            WaitingScroll.IsVisible = WaitingTickets.Children.Count > 0;
            SetTrayHeight(TimelinePanel.Bounds.Height);
            ResetPlacementHint();
        }

        private void ShowDayHeadings(Grid header, string columns, string headingText)
        {
            var last = _firstDay.AddDays(DaysShown - 1);
            PeriodLabel.Text = $"{_firstDay:yyyy.MM.dd} – {last:MM.dd}";
            if (_firstDay.Year != last.Year)
            {
                PeriodLabel.Text = $"{_firstDay:yyyy.MM.dd} – {last:yyyy.MM.dd}";
            }
            PreviousDay.IsEnabled = _firstDay != DateOnly.MinValue;
            PreviousWeek.IsEnabled = PreviousDay.IsEnabled;
            NextDay.IsEnabled = last != DateOnly.MaxValue;
            NextWeek.IsEnabled = NextDay.IsEnabled;
            header.Children.Clear();
            header.ColumnDefinitions = new(columns);
            header.Children.Add(new TextBlock { Text = headingText, Classes = { "caption" }, Margin = new(16, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            for (var index = 0; index < DaysShown; index++)
            {
                var day = _firstDay.AddDays(index);
                var label = $"{day.Month}/{day.Day}  {StringHelper.GetString($"Weekday.{day.DayOfWeek}")}";
                var color = day.DayOfWeek switch
                {
                    DayOfWeek.Saturday => "#376ABB",
                    DayOfWeek.Sunday => "#BE455B",
                    _ => "#3D4861"
                };
                Border heading = new() { CornerRadius = new(7), Margin = new(4, 6) };
                if (day == DateOnly.FromDateTime(DateTime.Today))
                {
                    color = "#FFFFFF";
                    heading.Background = Brush.Parse("#5145CD");
                }
                heading.Child = new TextBlock { Text = label, FontWeight = FontWeight.SemiBold, Foreground = Brush.Parse(color), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
                Grid.SetColumn(heading, index + 1);
                header.Children.Add(heading);
            }
        }

        private Grid CreateDayRow(string columns)
        {
            Grid row = new() { ColumnDefinitions = new(columns) };
            var divider = Brush.Parse("#E1E6EF");
            for (var index = 0; index < DaysShown; index++)
            {
                var day = _firstDay.AddDays(index);
                Border cell = new() { BorderThickness = new(1, 1, 0, 0), BorderBrush = divider };
                if (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
                {
                    cell.Background = Brush.Parse("#F8F9FC");
                }
                if (day == DateOnly.FromDateTime(DateTime.Today))
                {
                    cell.Background = Brush.Parse("#F3F3FF");
                }
                Grid.SetColumn(cell, index + 1);
                row.Children.Add(cell);
            }
            return row;
        }

        private void ShowTeamLanes(string team, List<(DateOnly Start, DateOnly End, object Item)> entries)
        {
            var row = CreateDayRow(WeekColumns);
            row.Tag = team;
            StackPanel label = new() { VerticalAlignment = VerticalAlignment.Center, Spacing = 4, Margin = new(14, 0, 7, 0) };
            label.Children.Add(new TextBlock { Text = TeamLabelText(team), Classes = { "section" }, TextTrimming = TextTrimming.CharacterEllipsis });
            ToolTip.SetTip(label, TeamLabelText(team));
            label.Children.Add(new TextBlock { Text = StringHelper.Format("Common.Count", entries.Count), Classes = { "caption" } });
            row.Children.Add(new Border { Child = label, Background = Brush.Parse("#FAFBFD"), BorderThickness = new(0, 1, 0, 0), BorderBrush = Brush.Parse("#E1E6EF") });
            if (entries.Count == 0)
            {
                TextBlock hint = new() { Text = StringHelper.GetString("Timeline.DropTicketHint"), Classes = { "caption" }, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(hint, 1);
                Grid.SetColumnSpan(hint, DaysShown);
                row.Children.Add(hint);
            }

            // 날짜 양끝을 포함하므로 바로 전 블록이 끝난 다음 날부터 같은 줄을 쓸 수 있다.
            List<DateOnly> laneEnds = new();
            foreach (var entry in entries.OrderBy(entry => entry.Start).ThenByDescending(entry => entry.End))
            {
                var lane = laneEnds.FindIndex(end => end < entry.Start);
                if (lane < 0)
                {
                    lane = laneEnds.Count;
                    laneEnds.Add(entry.End);
                }
                laneEnds[lane] = entry.End;
                var left = entry.Start.DayNumber - _firstDay.DayNumber;
                var right = entry.End.DayNumber - _firstDay.DayNumber;
                var block = CreateBlock(entry.Item, false, left < 0, right >= DaysShown);
                PositionBlock(block, left, right, lane);
                row.Children.Add(block);
            }
            Grid.SetRow(row, TimelineTeams.RowDefinitions.Count);
            TimelineTeams.RowDefinitions.Add(new RowDefinition { MinHeight = Math.Max(1, laneEnds.Count) * LaneHeight + 8 });
            TimelineTeams.Children.Add(row);
        }

        private static string TeamLabelText(string team)
        {
            if (team.Length == 0)
            {
                return StringHelper.GetString("Team.None");
            }
            return team;
        }

        private void PositionBlock(Border block, int left, int right, int lane)
        {
            var firstColumn = Math.Max(0, left);
            Grid.SetColumn(block, firstColumn + 1);
            Grid.SetColumnSpan(block, Math.Min(DaysShown - 1, right) - firstColumn + 1);
            block.VerticalAlignment = VerticalAlignment.Top;
            block.Margin = new Thickness(3, lane * LaneHeight + 8, 3, 0);
            block.Height = LaneHeight - 8;
        }

        private Border CreateBlock(object item, bool waiting, bool continuesLeft, bool continuesRight, string role = "")
        {
            var text = string.Empty;
            var title = string.Empty;
            var detail = string.Empty;
            var color = "#4940B7";
            Border block = new() { Classes = { "timeBlock" }, DataContext = item, Focusable = true, Margin = new(4), Height = LaneHeight - 6 };
            block.Classes.Set("waiting", waiting);
            if (item is Ticket ticket)
            {
                title = ticket.Title;
                text = $"{ticket.ProjectName}   ·   {ticket.Id}";
                detail = $"{ticket.Id}   ·   {ticket.ProjectName}   ·   {ticket.Status}   ·   {ticket.Priority}\n{title}\n{TeamLabelText(ticket.GroupName)}   {ticket.ScheduleText}\n{ticket.StageLabel}   {ticket.CurrentAssignee}";
                if (role.Length > 0)
                {
                    block.Tag = role;
                    text = $"{role}   ·   {ticket.ProjectName}";
                    if (waiting)
                    {
                        text += $"   ·   {StringHelper.GetString("Common.DatesUndecided")}   ·   {StringHelper.GetString("Timeline.DragToDate")}";
                    }
                    if (role is "기획 확인" or "QA")
                    {
                        block.Classes.Add("event");
                        color = "#096952";
                    }
                    detail += $"\n{role}   {WorkerDates(ticket, role)}\n{ticket.HandoffText}";
                }
                else if (waiting)
                {
                    text += $"   ·   {TeamLabelText(ticket.GroupName)}";
                }
                else
                {
                    if (ticket.StartDate.Length == 0)
                    {
                        text += $"  {StringHelper.GetString("Timeline.Due")}";
                    }
                    if (ticket.DueDate.Length == 0)
                    {
                        text += $"  {StringHelper.GetString("Timeline.Starts")}";
                    }
                    if (ticket.CurrentAssignee.Length > 0)
                    {
                        text += $"  ·  {ticket.CurrentAssignee}";
                    }
                }
                if (role.Length == 0)
                {
                    text += $"  ·  {ticket.StageLabel}";
                }
            }
            if (item is TeamSchedule schedule)
            {
                block.Classes.Add("event");
                color = "#096952";
                text = $"{schedule.ProjectName}   ·   {StringHelper.GetString("Common.TeamSchedule")}";
                title = schedule.Title;
                detail = $"{title}\n{schedule.ProjectName}   ·   {schedule.Team}   {schedule.ScheduleText}\n{schedule.NotesPreview}".TrimEnd();
            }
            AutomationProperties.SetName(block, detail);
            TipText tip = new() { Text = detail, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 440, MaxLines = 20 };
            ToolTip.SetTip(block, tip);
            if (role.Length > 0)
            {
                // 조작 안내는 따로 놓아 앞의 글이 잘려도 보이게 한다. 안내가 두 줄이라 앞의 글은 18줄까지 보인다.
                var hint = StringHelper.GetString("Timeline.BlockHint");
                AutomationProperties.SetName(block, $"{detail}\n{hint}");
                tip.MaxLines = 18;
                StackPanel tips = new();
                tips.Children.Add(tip);
                tips.Children.Add(new TextBlock { Text = hint, TextWrapping = TextWrapping.Wrap, MaxWidth = 440 });
                ToolTip.SetTip(block, tips);
            }
            ToolTip.SetShowDelay(block, 450);
            StackPanel content = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new(11, 0), Spacing = 1 };
            TextBlock number = new() { Text = text, Classes = { "number" }, TextTrimming = TextTrimming.CharacterEllipsis };
            if (role.Length == 0)
            {
                number.Foreground = Brush.Parse(color);
            }
            content.Children.Add(number);
            content.Children.Add(new TextBlock { Text = title, Classes = { "blockTitle" }, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            Grid body = new();
            body.Children.Add(content);
            if (!waiting)
            {
                AddHandle(HorizontalAlignment.Left, continuesLeft);
                AddHandle(HorizontalAlignment.Right, continuesRight);
            }
            block.Child = body;
            block.PointerPressed += PressBlock;
            block.PointerMoved += MoveBlock;
            block.PointerReleased += ReleaseBlock;
            block.PointerCaptureLost += (_, _) =>
            {
                if (_pressedBlock == block)
                {
                    CancelPlacement();
                }
            };
            block.KeyDown += (_, arguments) =>
            {
                if (arguments.Key == Key.Enter)
                {
                    arguments.Handled = true;
                    if (role.Length > 0)
                    {
                        SelectWorkerBlock(block);
                    }
                    EditBlock(item);
                }
            };
            return block;

            void AddHandle(HorizontalAlignment side, bool continuation)
            {
                Border handle = new() { Width = 10, HorizontalAlignment = side, Background = Brushes.Transparent };
                if (continuation)
                {
                    var marker = "‹";
                    if (side == HorizontalAlignment.Right)
                    {
                        marker = "›";
                    }
                    TextBlock arrow = new() { Text = marker, Classes = { "number" }, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
                    if (role.Length == 0)
                    {
                        arrow.Foreground = Brush.Parse(color);
                    }
                    handle.Child = arrow;
                }
                else
                {
                    handle.Cursor = new Cursor(StandardCursorType.SizeWestEast);
                    Border grip = new() { Classes = { "grip" }, Width = 3, Height = 17, CornerRadius = new(2), Opacity = 0.52 };
                    if (role.Length == 0)
                    {
                        grip.Background = Brush.Parse(color);
                    }
                    handle.Child = grip;
                }
                body.Children.Add(handle);
            }
        }

        private void EditBlock(object item)
        {
            if (item is Ticket ticket)
            {
                OpenEditor(ticket.Copy(), false);
            }
            if (item is TeamSchedule schedule)
            {
                OpenSchedule(schedule);
            }
        }
    }
}
