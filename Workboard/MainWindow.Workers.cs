using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Workboard.Core;
using System.Globalization;

namespace Workboard
{
    public partial class MainWindow
    {
        private const string WorkerColumns = "248,*,*,*,*,*";
        private readonly HashSet<string> _expandedWorkers = new(StringComparer.OrdinalIgnoreCase);
        private bool _workersInitialized;
        private (int Number, string Role) _workerSelection;
        private Border _selectedWorkerBlock;

        private void ResetWorkerSelection()
        {
            _workersInitialized = false;
            _expandedWorkers.Clear();
            _workerSelection = default;
            _selectedWorkerBlock = null;
            WorkerScroll.Offset = default;
        }

        private void FillWorkers()
        {
            var team = TeamLabelText(SelectedTeam);
            if (TeamFilter.SelectedIndex <= 0)
            {
                team = "모든 팀";
            }
            ShowDayHeadings(WorkerHeader, WorkerColumns, team);
            WorkerRows.Children.Clear();
            _selectedWorkerBlock = null;
            var query = SearchBox.Text?.Trim();
            List<(Ticket Ticket, string Name, string Role, int Left, int Right, bool Waiting)> entries = new();
            foreach (var ticket in ProjectTickets.Where(ticket => MatchesTeam(ticket.GroupName)).Where(ticket => ticket.MatchesText(query)))
            {
                foreach (var assignment in ticket.Assignments())
                {
                    var (role, name, start, end) = assignment;
                    if (start.Length == 0)
                    {
                        start = end;
                    }
                    if (end.Length == 0)
                    {
                        end = start;
                    }
                    if (start.Length == 0)
                    {
                        if (name.Length == 0)
                        {
                            if (role != "개발")
                            {
                                continue;
                            }
                        }
                        entries.Add((ticket, name, role, 0, DaysShown - 1, true));
                        continue;
                    }
                    var first = ReadDay(start);
                    var last = ReadDay(end);
                    if (InView(first, last))
                    {
                        entries.Add((ticket, name, role, first.DayNumber - _firstDay.DayNumber, last.DayNumber - _firstDay.DayNumber, false));
                    }
                }
            }

            if (entries.Count == 0)
            {
                WorkerRows.Children.Add(new TextBlock { Classes = { "caption" }, Text = "표시할 작업이 없습니다. 프로젝트, 기간, 팀 또는 검색어를 확인하세요.", Margin = new(22), HorizontalAlignment = HorizontalAlignment.Center });
            }
            Border firstBlock = null;
            var groups = entries.GroupBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase).OrderBy(group => group.Key.Length == 0).ThenBy(group => group.Key, StringComparer.CurrentCultureIgnoreCase);
            foreach (var group in groups)
            {
                if (!_workersInitialized)
                {
                    _expandedWorkers.Add(group.Key);
                    _workersInitialized = true;
                }
                var summary = CreateDayRow(WorkerColumns);
                summary.Height = LaneHeight;
                summary.Children.Add(WorkerHeading(group.Key, group.Select(entry => entry.Ticket.Number).Distinct().Count()));
                for (var day = 0; day < DaysShown; day++)
                {
                    // 같은 티켓의 기획과 기획 확인을 한 사람이 맡아도 하루에 한 건으로 센다.
                    var count = group.Where(entry => !entry.Waiting).Where(entry => entry.Left <= day).Where(entry => entry.Right >= day).Select(entry => entry.Ticket.Number).Distinct().Count();
                    TextBlock total = new() { Text = $"{count}건", Classes = { "section" }, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                    if (count == 0)
                    {
                        total.Foreground = Brush.Parse("#929BB0");
                    }
                    Grid.SetColumn(total, day + 1);
                    summary.Children.Add(total);
                }
                WorkerRows.Children.Add(summary);
                if (!_expandedWorkers.Contains(group.Key))
                {
                    continue;
                }
                foreach (var entry in group.OrderBy(entry => entry.Waiting).ThenBy(entry => entry.Left).ThenBy(entry => entry.Ticket.Number))
                {
                    var row = CreateDayRow(WorkerColumns);
                    row.Height = LaneHeight + 8;
                    var block = CreateBlock(entry.Ticket, entry.Waiting, entry.Left < 0, entry.Right >= DaysShown, entry.Role);
                    PositionBlock(block, entry.Left, entry.Right, 0);
                    row.Children.Add(WorkerTicketHeading(entry.Ticket, entry.Role, block));
                    row.Children.Add(block);
                    WorkerRows.Children.Add(row);
                    firstBlock ??= block;
                    if (_workerSelection == (entry.Ticket.Number, entry.Role))
                    {
                        _selectedWorkerBlock = block;
                    }
                }
            }
            SelectWorkerBlock(_selectedWorkerBlock ?? firstBlock);
        }

        private Button WorkerHeading(string name, int count)
        {
            var display = name;
            if (name.Length == 0)
            {
                display = "미지정";
            }
            var command = "펼치기";
            var arrow = "›";
            if (_expandedWorkers.Contains(name))
            {
                command = "접기";
                arrow = "⌄";
            }
            Grid heading = new() { ColumnDefinitions = new("16,30,*,Auto"), ColumnSpacing = 7 };
            heading.Children.Add(new TextBlock { Text = arrow, FontSize = 20, VerticalAlignment = VerticalAlignment.Center });
            TextBlock initial = new() { Text = StringInfo.GetNextTextElement(display), Foreground = Brush.Parse("#5145CD"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Border avatar = new() { Child = initial, Height = 30, CornerRadius = new(15), Background = Brush.Parse("#E6E5FF") };
            Grid.SetColumn(avatar, 1);
            heading.Children.Add(avatar);
            TextBlock label = new() { Text = display, Classes = { "section" }, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(label, 2);
            heading.Children.Add(label);
            Border badge = new() { Child = new TextBlock { Text = $"티켓 {count}건", Classes = { "number" } }, Padding = new(7, 3), Background = Brush.Parse("#F1F2FF"), CornerRadius = new(5), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(badge, 3);
            heading.Children.Add(badge);
            var button = WorkerRowButton(heading);
            AutomationProperties.SetName(button, $"{display} 티켓 {count}건 {command}");
            ToolTip.SetTip(button, $"{display}  ·  {command}");
            button.Click += (_, _) =>
            {
                if (!_expandedWorkers.Remove(name))
                {
                    _expandedWorkers.Add(name);
                }
                FillSchedules();
            };
            return button;
        }

        private Button WorkerTicketHeading(Ticket ticket, string role, Border block)
        {
            StackPanel heading = new() { Margin = new(20, 0, 0, 0), Spacing = 3 };
            heading.Children.Add(new TextBlock { Text = $"{ticket.Id}  ·  {role}  ·  {ticket.ProjectName}", Classes = { "number" }, TextTrimming = TextTrimming.CharacterEllipsis });
            heading.Children.Add(new TextBlock { Text = ticket.Title, Classes = { "blockTitle" }, TextTrimming = TextTrimming.CharacterEllipsis });
            var button = WorkerRowButton(heading);
            AutomationProperties.SetName(button, $"{ticket.Id} {ticket.ProjectName} {ticket.Title} {role} 편집");
            ToolTip.SetTip(button, $"{ticket.Title}\n{ticket.ProjectName}  ·  {TeamLabelText(ticket.GroupName)}  ·  {role}  ·  티켓 편집");
            button.Click += (_, _) =>
            {
                SelectWorkerBlock(block);
                EditBlock(ticket);
            };
            return button;
        }

        private static Button WorkerRowButton(Control content)
        {
            return new Button
            {
                Content = content, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new(12, 0), CornerRadius = new(0),
                BorderThickness = new(0, 1, 0, 0), BorderBrush = Brush.Parse("#E1E6EF")
            };
        }

        private static string WorkerDates(Ticket ticket, string role)
        {
            var assignment = ticket.Assignments().First(item => item.Role == role);
            var dates = Ticket.FormatDates(assignment.Start, assignment.End);
            if (dates.Length == 0)
            {
                return "날짜 미정";
            }
            return dates;
        }

        private void SelectWorkerBlock(Border block)
        {
            _selectedWorkerBlock?.Classes.Remove("selected");
            _selectedWorkerBlock = block;
            _workerSelection = default;
            if (block?.DataContext is Ticket ticket)
            {
                block.Classes.Set("selected", true);
                _workerSelection = (ticket.Number, (string)block.Tag);
            }
            ShowWorkerSelection();
        }

        private void ShowWorkerSelection()
        {
            WorkerEdit.IsEnabled = _selectedWorkerBlock != null;
            if (_selectedWorkerBlock?.DataContext is not Ticket ticket)
            {
                ToolTip.SetTip(WorkerSelection, null);
                WorkerSelection.Text = "작업자를 펼치고 블록을 선택하면 티켓과 단계별 담당자를 볼 수 있습니다.";
                return;
            }
            var role = _workerSelection.Role;
            WorkerSelection.Text = string.Empty;
            WorkerSelection.Inlines.Clear();
            WorkerSelection.Inlines.Add(new Run($"{ticket.Id}   ·   {ticket.ProjectName}    ") { FontWeight = FontWeight.Bold, Foreground = Brush.Parse("#5145CD") });
            WorkerSelection.Inlines.Add(new Run(ticket.Title) { FontWeight = FontWeight.SemiBold, Foreground = Brush.Parse("#192239") });
            WorkerSelection.Inlines.Add(new Run($"    {ticket.StageLabel}    ·    {role} 기간  {WorkerDates(ticket, role)}\n"));
            foreach (var assignment in ticket.Assignments())
            {
                if (assignment.Role != "기획")
                {
                    WorkerSelection.Inlines.Add(new Run("    ›    "));
                }
                var participant = assignment.Name;
                if (participant.Length == 0)
                {
                    participant = "미지정";
                }
                Run label = new($"{assignment.Role} {participant}");
                if (assignment.Role == role)
                {
                    label.Foreground = Brush.Parse("#5145CD");
                    label.FontWeight = FontWeight.Bold;
                }
                WorkerSelection.Inlines.Add(label);
            }
            ToolTip.SetTip(WorkerSelection, $"{ticket.Id}  {ticket.Title}\n{ticket.ProjectName}  ·  {ticket.TeamAndDates}\n{ticket.HandoffText}");
        }

        private void EditWorkerTicket(object sender, RoutedEventArgs arguments)
        {
            if (_selectedWorkerBlock?.DataContext is Ticket ticket)
            {
                EditBlock(ticket);
            }
        }

        private void RevealTicketDates(Ticket ticket)
        {
            if (!WorkerPanel.IsVisible)
            {
                RevealDates(ticket.StartDate, ticket.DueDate);
                return;
            }
            var role = "개발";
            if (_workerSelection.Number == ticket.Number)
            {
                role = _workerSelection.Role;
            }
            var assignment = ticket.Assignments().First(item => item.Role == role);
            _expandedWorkers.Add(assignment.Name);
            _workerSelection = (ticket.Number, role);
            RevealDates(assignment.Start, assignment.End);
        }
    }
}
