using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Baton.Core;
using Baton.Localization;

namespace Baton
{
    // 앱을 쓰는 사람이 자기 티켓만 본다. 화면만 좁히므로 MCP로 읽는 티켓은 그대로다.
    public partial class MainWindow
    {
        // 티켓의 담당자 칸과 비교할 값이다. 등록한 사람은 "@아이디"이고, 등록하지 않은 사람은 이름이다.
        private string _viewer = string.Empty;
        private bool _isTurnOnly;

        private IEnumerable<Ticket> ViewerTickets => ProjectTickets.Where(MatchesViewer);

        // 팀 일정에는 담당자가 없어 누구의 것인지 알 수 없다. 내 것만 볼 때는 뺀다.
        private IEnumerable<TeamSchedule> ViewerSchedules => ProjectSchedules.Where(schedule => MineFilter.IsChecked == false);

        private bool MatchesViewer(Ticket ticket)
        {
            if (_isTurnOnly == true)
            {
                return MatchesViewer(ticket.WorkerFor(ticket.Status));
            }
            return HasViewer(ticket);
        }

        private bool HasViewer(Ticket ticket)
        {
            return ticket.Assignments().Any(assignment => MatchesViewer(assignment.Name));
        }

        private bool MatchesViewer(string name)
        {
            if (MineFilter.IsChecked == false)
            {
                return true;
            }
            return _people.IsSame(name, _viewer);
        }

        // 저장한 내용이 숨겨져 저장되지 않은 것처럼 보이지 않게 한다. 다음 실행에도 꺼진 상태로 시작한다.
        private void ShowEveryone()
        {
            if (MineFilter.IsChecked == false)
            {
                return;
            }
            MineFilter.IsChecked = false;
            SaveViewer();
        }

        // 지금 내 차례만 볼 때 다음 사람에게 넘긴 티켓은 목록에서 빠지는 것이 맞다. 새로 등록한 티켓은 보여야 한다.
        private void RevealFromViewer(Ticket ticket, bool isNew)
        {
            if (MatchesViewer(ticket) == true)
            {
                return;
            }
            if (isNew == false)
            {
                if (HasViewer(ticket) == true)
                {
                    return;
                }
            }
            ShowEveryone();
        }

        private void LoadViewer(string directory)
        {
            var saved = ViewerSelection.Load(directory);
            _viewer = saved.Name;
            _isTurnOnly = saved.IsTurnOnly;
            MineFilter.IsChecked = saved.IsMineOnly;
        }

        private void ShowViewer()
        {
            MineLabel.Text = StringHelper.GetString("Viewer.MineOnly");
            var tip = StringHelper.GetString("Viewer.ChooseTip");
            if (_viewer.Length > 0)
            {
                var name = _people.Label(_viewer);
                MineLabel.Text = StringHelper.Format("Viewer.MineOnlyNamed", name);
                tip = StringHelper.Format("Viewer.MineOnlyTip", name);
                if (_isTurnOnly == true)
                {
                    MineLabel.Text = StringHelper.Format("Viewer.TurnNamed", name);
                    tip = StringHelper.Format("Viewer.TurnTip", name);
                }
            }
            AutomationProperties.SetName(MineFilter, MineLabel.Text);
            ToolTip.SetTip(MineFilter, tip);
        }

        private void ToggleMine(object sender, RoutedEventArgs arguments)
        {
            if (_viewer.Length == 0)
            {
                // 누구의 것인지 모르면 좁힐 수 없으므로 이름부터 고르게 한다.
                MineFilter.IsChecked = false;
                MineFilter.Flyout.ShowAt(MineFilter);
                return;
            }
            ApplyViewer();
        }

        private void PrepareViewers(object sender, EventArgs arguments)
        {
            // 등록한 사람은 아이디로 고른다. 아이디 없이 적힌 같은 이름은 누구인지 알 수 없어 따로 넣지 않는다.
            var workers = _tickets.SelectMany(ticket => ticket.Assignments()).Select(assignment => assignment.Name).Append(_viewer)
                .Where(worker => worker.Length > 0).Where(worker => _people.FindByName(worker).Count == 0)
                .Concat(_people.Items.Select(person => person.Reference))
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(_people.Describe, StringComparer.CurrentCultureIgnoreCase).ToList();
            // 맨 위의 제목과 그 아래의 구분선, 보기 두 개, 구분선, 이름 등록은 남기고 이름만 바꾼다.
            const int itemsBelow = 5;
            var menu = (MenuFlyout)MineFilter.Flyout;
            while (menu.Items.Count > itemsBelow + 1)
            {
                menu.Items.RemoveAt(1);
            }
            ShowScope((MenuItem)menu.Items[2], false);
            ShowScope((MenuItem)menu.Items[3], true);
            var current = _people.Key(_viewer);
            foreach (var worker in workers)
            {
                // 이름의 밑줄을 단축키 표시로 읽지 않게 글자 그대로 보인다.
                var name = _people.Describe(worker);
                MenuItem choice = new() { Header = new TextBlock { Text = name }, ToggleType = MenuItemToggleType.Radio, GroupName = "Viewer", IsChecked = string.Equals(worker, current, StringComparison.OrdinalIgnoreCase) };
                AutomationProperties.SetName(choice, name);
                choice.Click += (_, _) => ChooseViewer(worker);
                menu.Items.Insert(menu.Items.Count - itemsBelow, choice);
            }
        }

        private void ShowScope(MenuItem choice, bool isTurnOnly)
        {
            choice.IsEnabled = _viewer.Length > 0;
            choice.IsChecked = _isTurnOnly == isTurnOnly;
        }

        private void ShowAssigned(object sender, RoutedEventArgs arguments)
        {
            _isTurnOnly = false;
            ChooseViewer(_viewer);
        }

        private void ShowTurn(object sender, RoutedEventArgs arguments)
        {
            _isTurnOnly = true;
            ChooseViewer(_viewer);
        }

        private async void RegisterViewer(object sender, RoutedEventArgs arguments)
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
                ViewerDialog dialog = new(_store, _people.Find(_viewer), _viewer);
                var person = await dialog.ShowDialog<BoardPerson>(this);
                if (person != null)
                {
                    // 명단을 먼저 읽어야 아이디 대신 이름이 보인다. 직접 등록했으므로 이름을 아이디로 바꿨다고 알리지 않는다.
                    _viewer = person.Reference;
                    await LoadBoard(_store, Tickets.SelectedItem as Ticket);
                    ChooseViewer(person.Reference);
                }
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

        private void ChooseViewer(string worker)
        {
            _viewer = worker;
            MineFilter.IsChecked = true;
            ShowViewer();
            ApplyViewer();
        }

        private void ApplyViewer()
        {
            if (MineFilter.IsChecked == true)
            {
                // 작업자별 화면에서는 내 줄만 남으므로 접어 두었어도 펼친다. 아이디 없이 적힌 같은 이름은 줄이 따로 있다.
                _expandedWorkers.Add(_people.Key(_viewer));
                _expandedWorkers.Add(_people.Find(_viewer)?.Name ?? _viewer);
            }
            CancelPlacement();
            UpdateUndoButton();
            FilterChanged(MineFilter, EventArgs.Empty);
            SaveViewer();
        }

        private void SaveViewer()
        {
            if (_viewer.Length == 0)
            {
                return;
            }
            List<string> errors = new();
            WriteViewer(errors);
            if (errors.Count > 0)
            {
                ShowError(new IOException(errors[0]));
            }
        }

        private void WriteViewer(List<string> errors)
        {
            try
            {
                ViewerSelection selection = new() { Name = _viewer, IsMineOnly = MineFilter.IsChecked, IsTurnOnly = _isTurnOnly };
                selection.Save(_store.WorkspacePath);
            }
            catch (Exception exception)
            {
                errors.Add(StringHelper.Format("Viewer.SaveFailed", exception.Message));
            }
        }

        // 이름으로 골라 둔 사람이 보드에 한 명만 등록돼 있으면 아이디로 바꿔 둔다. 나중에 이름이 같은 사람이 등록돼도 그 사람의 티켓이 섞이지 않는다.
        private void IdentifyViewer(List<string> errors)
        {
            var person = _people.Find(_viewer);
            if (person == null)
            {
                return;
            }
            if (person.Reference == _viewer)
            {
                return;
            }
            errors.Add(StringHelper.Format("Viewer.Identified", _viewer, person.FullName));
            _viewer = person.Reference;
            WriteViewer(errors);
        }
    }
}
