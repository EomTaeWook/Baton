using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Baton.Core;
using Baton.Localization;

namespace Baton
{
    public partial class MainWindow
    {
        private Border _pressedBlock;
        private IPointer _pointer;
        private Point _pressPoint;
        private int _pressedDay;
        private int _resizeEdge;
        private bool _dragging;
        private readonly DispatcherTimer _scrollTimer = new() { Interval = TimeSpan.FromMilliseconds(60) };
        private PointerEventArgs _scrollPointer;
        private (string Team, string Start, string End) _original;
        private object _undoPlacement;
        private string _undoRole = string.Empty;
        private readonly Border _preview = new()
        {
            BorderThickness = new(2), CornerRadius = new(7), BorderBrush = Brush.Parse("#4B40CB"),
            Background = Brush.Parse("#46685ADC"), IsHitTestVisible = false
        };

        private void ResetPlacementHint()
        {
            if (WorkerPanel.IsVisible)
            {
                WorkerDetail.MinHeight = 0;
                ShowWorkerSelection();
                return;
            }
            PlacementHint.Text = StringHelper.GetString("Timeline.MoveHint");
            if (WaitingTickets.Children.Count > 0)
            {
                PlacementHint.Text = StringHelper.GetString("Timeline.PlaceHint");
            }
        }

        private void PressBlock(object sender, PointerPressedEventArgs arguments)
        {
            if (_pressedBlock != null)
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
            var block = (Border)sender;
            if (!arguments.GetCurrentPoint(block).Properties.IsLeftButtonPressed)
            {
                return;
            }
            if (block.DataContext is Ticket ticket)
            {
                _original = (ticket.GroupName, ticket.StartDate, ticket.DueDate);
                if (block.Tag is string role)
                {
                    var assignment = ticket.Assignments().First(item => item.Role == role);
                    _original = (ticket.GroupName, assignment.Start, assignment.End);
                }
            }
            else
            {
                var schedule = (TeamSchedule)block.DataContext;
                _original = (schedule.Team, schedule.StartDate, schedule.EndDate);
            }
            _resizeEdge = 0;
            _pressedDay = DayColumn(arguments);
            if (!block.Classes.Contains("waiting"))
            {
                var position = arguments.GetPosition(block);
                if (position.X <= 11)
                {
                    if (FirstDate() >= _firstDay)
                    {
                        _resizeEdge = -1;
                    }
                }
                if (position.X >= block.Bounds.Width - 11)
                {
                    if (LastDate() <= _firstDay.AddDays(DaysShown - 1))
                    {
                        _resizeEdge = 1;
                    }
                }
            }

            block.Focus();
            ToolTip.SetIsOpen(block, false);
            _pressPoint = arguments.GetPosition(this);
            _pressedBlock = block;
            _pointer = arguments.Pointer;
            _pointer.Capture(block);
            arguments.Handled = true;
        }

        private DateOnly FirstDate()
        {
            if (_original.Start.Length == 0)
            {
                return ReadDay(_original.End);
            }
            return ReadDay(_original.Start);
        }

        private DateOnly LastDate()
        {
            if (_original.End.Length == 0)
            {
                return ReadDay(_original.Start);
            }
            return ReadDay(_original.End);
        }

        private int DayColumn(PointerEventArgs arguments)
        {
            var header = TimelineHeader;
            if (WorkerPanel.IsVisible)
            {
                header = WorkerHeader;
            }
            var offset = arguments.GetPosition(header).X - header.ColumnDefinitions[0].ActualWidth;
            var width = header.Bounds.Width - header.ColumnDefinitions[0].ActualWidth;
            if (width <= 0)
            {
                return -1;
            }
            return (int)Math.Floor(offset * DaysShown / width);
        }

        private void MoveBlock(object sender, PointerEventArgs arguments)
        {
            if (sender != _pressedBlock)
            {
                return;
            }
            if (arguments.Pointer != _pointer)
            {
                return;
            }
            if (!_dragging)
            {
                var distance = arguments.GetPosition(this) - _pressPoint;
                if (Math.Max(Math.Abs(distance.X), Math.Abs(distance.Y)) < 5)
                {
                    return;
                }
                _dragging = true;
                _pressedBlock.Opacity = 0.38;
                if (WorkerPanel.IsVisible)
                {
                    WorkerDetail.MinHeight = WorkerDetail.Bounds.Height;
                }
            }
            arguments.Handled = true;
            if (WorkerPanel.IsVisible)
            {
                PreviewPlacement(arguments, out _);
                return;
            }
            _scrollPointer = arguments;
            if (!_scrollTimer.IsEnabled)
            {
                _scrollTimer.Start();
            }
            PreviewPlacement(arguments, out _);
        }

        private void ScrollWhileDragging(object sender, EventArgs arguments)
        {
            if (!ContainsPointer(TimelineScroll, _scrollPointer))
            {
                return;
            }
            var height = TimelineScroll.Bounds.Height;
            var position = _scrollPointer.GetPosition(TimelineScroll).Y;
            var direction = 0;
            if (position < 22)
            {
                direction = -1;
            }
            if (position > height - 22)
            {
                direction = 1;
            }
            if (direction == 0)
            {
                return;
            }
            var before = TimelineScroll.Offset;
            TimelineScroll.Offset += new Vector(0, direction * 12);
            if (before != TimelineScroll.Offset)
            {
                PreviewPlacement(_scrollPointer, out _);
            }
        }

        private static bool ContainsPointer(Control control, PointerEventArgs arguments)
        {
            return new Rect(control.Bounds.Size).Contains(arguments.GetPosition(control));
        }

        private void RemovePreview()
        {
            if (_preview.Parent is Grid grid)
            {
                grid.Children.Remove(_preview);
            }
            WaitingTray.ClearValue(Border.BorderBrushProperty);
            WaitingTray.ClearValue(Border.BackgroundProperty);
        }

        private bool PreviewPlacement(PointerEventArgs arguments, out (string Team, string Start, string End) result)
        {
            result = _original;
            RemovePreview();
            var hint = PlacementHint;
            var scroll = TimelineScroll;
            hint.Text = StringHelper.GetString("Timeline.DropHint");
            if (WorkerPanel.IsVisible)
            {
                hint = WorkerSelection;
                scroll = WorkerScroll;
                hint.Text = StringHelper.GetString("Timeline.DropRowHint");
            }
            else if (ContainsPointer(WaitingTray, arguments))
            {
                if (_pressedBlock.DataContext is TeamSchedule)
                {
                    PlacementHint.Text = StringHelper.GetString("Timeline.StartRequired");
                    return false;
                }
                if (_resizeEdge != 0)
                {
                    return false;
                }
                if (_pressedBlock.Classes.Contains("waiting"))
                {
                    return false;
                }
                WaitingTray.BorderBrush = Brush.Parse("#5145CD");
                WaitingTray.Background = Brush.Parse("#F0EFFF");
                PlacementHint.Text = StringHelper.GetString("Timeline.UnscheduleHint");
                result = (_original.Team, string.Empty, string.Empty);
                return true;
            }
            if (!ContainsPointer(scroll, arguments))
            {
                return false;
            }
            var column = DayColumn(arguments);
            if (column < 0)
            {
                return false;
            }
            if (column >= DaysShown)
            {
                return false;
            }
            Grid row;
            var team = _original.Team;
            if (WorkerPanel.IsVisible)
            {
                row = (Grid)_pressedBlock.Parent;
                if (!ContainsPointer(row, arguments))
                {
                    return false;
                }
            }
            else
            {
                row = TimelineTeams.Children.OfType<Grid>().FirstOrDefault(grid => ContainsPointer(grid, arguments));
                if (row == null)
                {
                    return false;
                }
                if (!string.Equals((string)row.Tag, _original.Team, StringComparison.OrdinalIgnoreCase))
                {
                    team = (string)row.Tag;
                }
            }
            if (team.Length == 0)
            {
                if (_pressedBlock.DataContext is TeamSchedule)
                {
                    PlacementHint.Text = StringHelper.GetString("Timeline.TeamRequired");
                    return false;
                }
            }
            if (_resizeEdge != 0)
            {
                if (team != _original.Team)
                {
                    PlacementHint.Text = StringHelper.GetString("Timeline.SameTeamOnly");
                    return false;
                }
            }
            var first = _firstDay.AddDays(column);
            var last = first;
            result = (team, FormatDay(first), FormatDay(last));
            if (!_pressedBlock.Classes.Contains("waiting"))
            {
                var start = FirstDate();
                var end = LastDate();
                if (_resizeEdge < 0)
                {
                    last = end;
                    if (first > last)
                    {
                        first = last;
                    }
                    result = (team, FormatDay(first), FormatDay(last));
                }
                else if (_resizeEdge > 0)
                {
                    first = start;
                    if (last < first)
                    {
                        last = first;
                    }
                    result = (team, FormatDay(first), FormatDay(last));
                }
                else
                {
                    var shift = column - _pressedDay;
                    if (start.DayNumber + shift < 0)
                    {
                        return false;
                    }
                    if (end.DayNumber + shift > DateOnly.MaxValue.DayNumber)
                    {
                        return false;
                    }
                    first = start.AddDays(shift);
                    last = end.AddDays(shift);
                    result = (team, FormatDay(first), FormatDay(last));
                    if (_original.Start.Length == 0)
                    {
                        result.Start = string.Empty;
                    }
                    if (_original.End.Length == 0)
                    {
                        result.End = string.Empty;
                    }
                }
                if ((team, first, last) == (_original.Team, start, end))
                {
                    hint.Text = StringHelper.GetString("Timeline.Unchanged");
                    return false;
                }
            }
            var lane = Math.Clamp((int)(arguments.GetPosition(row).Y - 4) / LaneHeight, 0, Math.Max(0, (int)(row.Bounds.Height - 8) / LaneHeight - 1));
            PositionBlock(_preview, first.DayNumber - _firstDay.DayNumber, last.DayNumber - _firstDay.DayNumber, lane);
            row.Children.Add(_preview);
            var dates = FormatDay(first);
            if (first != last)
            {
                dates += $" – {FormatDay(last)}";
            }
            var target = TeamLabelText(team);
            if (_pressedBlock.Tag is string role)
            {
                target = $"{((Ticket)_pressedBlock.DataContext).Id}    {role}";
            }
            hint.Text = StringHelper.Format("Timeline.ReleaseHint", target, dates);
            return true;
        }

        private void CancelPlacement()
        {
            if (_pressedBlock == null)
            {
                return;
            }
            var pointer = _pointer;
            var block = _pressedBlock;
            _pressedBlock = null;
            _scrollTimer.Stop();
            _scrollPointer = null;
            _pointer = null;
            _dragging = false;
            block.Opacity = 1;
            if (pointer.Captured == block)
            {
                pointer.Capture(null);
            }
            RemovePreview();
            ResetPlacementHint();
        }

        private async void ReleaseBlock(object sender, PointerReleasedEventArgs arguments)
        {
            if (sender != _pressedBlock)
            {
                return;
            }
            if (arguments.Pointer != _pointer)
            {
                return;
            }
            arguments.Handled = true;
            var source = _pressedBlock.DataContext;
            var role = _pressedBlock.Tag as string ?? string.Empty;
            if (!_dragging)
            {
                var inside = ContainsPointer(_pressedBlock, arguments);
                CancelPlacement();
                if (inside)
                {
                    if (role.Length > 0)
                    {
                        SelectWorkerBlock((Border)sender);
                        return;
                    }
                    EditBlock(source);
                }
                return;
            }
            var valid = PreviewPlacement(arguments, out var result);
            CancelPlacement();
            if (!valid)
            {
                return;
            }
            if (source is Ticket ticket)
            {
                var edited = ticket.Copy();
                if (role.Length > 0)
                {
                    edited.SetDates(role, result.Start, result.End);
                }
                else
                {
                    edited.GroupName = result.Team;
                    edited.StartDate = result.Start;
                    edited.DueDate = result.End;
                }
                await SavePlacement(edited, ticket.Copy(), role);
            }
            else if (source is TeamSchedule schedule)
            {
                var edited = schedule.Copy();
                edited.Team = result.Team;
                edited.StartDate = result.Start;
                edited.EndDate = result.End;
                await SavePlacement(edited, schedule.Copy());
            }
        }

        private async void UndoLastPlacement(object sender, RoutedEventArgs arguments)
        {
            if (UndoPlacement.IsEnabled)
            {
                await SavePlacement(_undoPlacement, null, _undoRole);
            }
        }

        // 화면에서 숨긴 티켓이나 일정을 모르고 되돌리지 않게 한다.
        private void UpdateUndoButton()
        {
            UndoPlacement.IsEnabled = _undoPlacement switch
            {
                Ticket ticket => MatchesProject(ticket.ProjectName) && MatchesViewer(ticket),
                TeamSchedule schedule => MatchesProject(schedule.ProjectName) && MineFilter.IsChecked == false,
                _ => false
            };
        }

        private async Task SavePlacement(object edited, object previous, string role = "")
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
            IsEnabled = false;
            try
            {
                if (edited is Ticket ticket)
                {
                    await _store.RunAsync(() => _store.Save(ticket));
                    if (previous is Ticket oldTicket)
                    {
                        oldTicket.OriginalValues = ticket.OriginalValues;
                    }
                    if (!MatchesTeam(ticket.GroupName))
                    {
                        TeamFilter.SelectedIndex = 0;
                    }
                    RevealFromViewer(ticket, false);
                    if (!ticket.MatchesText(SearchBox.Text?.Trim()))
                    {
                        SearchBox.Text = string.Empty;
                    }
                    if (role.Length > 0)
                    {
                        _workerSelection = (ticket.Number, role);
                    }
                    RevealTicketDates(ticket);
                }
                else if (edited is TeamSchedule schedule)
                {
                    await _store.RunAsync(() => _store.SaveSchedule(schedule));
                    if (previous is TeamSchedule oldSchedule)
                    {
                        oldSchedule.OriginalValues = schedule.OriginalValues;
                    }
                    if (!MatchesTeam(schedule.Team))
                    {
                        TeamFilter.SelectedIndex = 0;
                    }
                    ShowEveryone();
                    if (!MatchesScheduleText(schedule))
                    {
                        SearchBox.Text = string.Empty;
                    }
                    RevealDates(schedule.StartDate, schedule.EndDate);
                }
                await LoadBoard(_store);
                _undoPlacement = previous;
                _undoRole = role;
                UpdateUndoButton();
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
    }
}
