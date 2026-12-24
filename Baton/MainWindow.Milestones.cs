using Avalonia.Controls;
using Avalonia.Interactivity;
using Baton.Core;
using Baton.Localization;

namespace Baton
{
    // 마일스톤마다 목표일과 진행을 보여 주고, 목록과 보드를 마일스톤으로 좁힌다.
    public partial class MainWindow
    {
        private BoardMilestones _milestones = BoardMilestones.Empty;
        // 필터에 보이는 순서다. 필터의 앞 두 항목은 모든 마일스톤과 마일스톤 없음이다.
        private List<BoardMilestone> _milestoneChoices = new();
        // 처음 상태에서 바꾼 것만 기억한다. 진행 중인 마일스톤은 펼쳐 두고 완료한 것은 접어 둔다.
        private readonly HashSet<int> _switchedMilestones = new();

        private BoardMilestone SelectedMilestone
        {
            get
            {
                if (MilestoneFilter.SelectedIndex < 2)
                {
                    return null;
                }
                return _milestoneChoices[MilestoneFilter.SelectedIndex - 2];
            }
        }

        // 고른 프로젝트의 마일스톤만 고르게 한다. 만든 마일스톤이 없으면 필터를 숨긴다.
        private void UpdateMilestoneChoices()
        {
            var index = MilestoneFilter.SelectedIndex;
            var selected = SelectedMilestone?.Number ?? 0;
            _milestoneChoices = _milestones.Ordered.Where(milestone => MatchesProject(milestone.ProjectName)).ToList();
            if (index >= 2)
            {
                var found = _milestoneChoices.FindIndex(milestone => milestone.Number == selected);
                index = 0;
                if (found >= 0)
                {
                    index = found + 2;
                }
            }
            if (_milestoneChoices.Count == 0)
            {
                index = 0;
            }
            MilestoneFilter.ItemsSource = new[] { StringHelper.GetString("Milestone.All"), StringHelper.GetString("Milestone.None") }.Concat(_milestoneChoices.Select(MilestoneLabel)).ToArray();
            MilestoneFilter.SelectedIndex = Math.Max(0, index);
            MilestoneFilter.IsVisible = _milestoneChoices.Count > 0;
            ArrangeFilters();
        }

        // 여러 프로젝트를 함께 볼 때는 같은 이름의 마일스톤이 있을 수 있어 프로젝트를 함께 적는다.
        private string MilestoneLabel(BoardMilestone milestone)
        {
            var label = milestone.Name;
            if (milestone.IsClosed == true)
            {
                label = StringHelper.Format("Milestone.ClosedName", label);
            }
            if (SelectedProject.Length > 0)
            {
                return label;
            }
            if (_projects.Count < 2)
            {
                return label;
            }
            return $"{label}  ·  {milestone.ProjectName}";
        }

        private bool MatchesMilestone(Ticket ticket)
        {
            if (MilestoneFilter.SelectedIndex <= 0)
            {
                return true;
            }
            return ticket.Milestone?.Number == SelectedMilestone?.Number;
        }

        private void ShowMilestones(object sender, RoutedEventArgs arguments)
        {
            SetMode(MilestoneMode);
        }

        private void ToggleClosedMilestones(object sender, RoutedEventArgs arguments)
        {
            FillMilestones();
        }

        private void FillMilestones()
        {
            var milestones = _milestones.Ordered.Where(milestone => MatchesProject(milestone.ProjectName)).ToList();
            var closed = milestones.Count(milestone => milestone.IsClosed);
            if (ShowClosed.IsChecked == false)
            {
                milestones.RemoveAll(milestone => milestone.IsClosed);
            }
            MilestoneCards.Children.Clear();
            foreach (var milestone in milestones)
            {
                var tickets = _tickets.Where(ticket => ticket.Milestone?.Number == milestone.Number).ToList();
                MilestoneCard card = new(milestone, tickets, _stages, _switchedMilestones.Contains(milestone.Number) != milestone.IsClosed);
                card.EditRequested += OpenMilestone;
                card.ListRequested += ShowMilestoneTickets;
                card.TicketAdded += AddMilestoneTicket;
                card.TicketRequested += ShowMilestoneTicket;
                card.Folded += RememberFold;
                MilestoneCards.Children.Add(card);
            }
            ShowClosed.IsVisible = closed > 0;
            NoMilestones.IsVisible = milestones.Count == 0;
            NoMilestonesTitle.Text = StringHelper.GetString("Milestone.Empty");
            NoMilestonesGuide.Text = StringHelper.GetString("Milestone.EmptyGuide");
            if (closed > 0)
            {
                NoMilestonesTitle.Text = StringHelper.GetString("Milestone.AllClosed");
                NoMilestonesGuide.Text = StringHelper.Format("Milestone.AllClosedGuide", closed);
            }
        }

        private void RememberFold(BoardMilestone milestone, bool isFolded)
        {
            if (isFolded == milestone.IsClosed)
            {
                _switchedMilestones.Remove(milestone.Number);
                return;
            }
            _switchedMilestones.Add(milestone.Number);
        }

        // 마일스톤 화면에는 팀, 내 것만, 검색, 상태 필터가 적용되지 않는다. 목록으로 갈 때 이 필터에 걸려 티켓이 빠지지 않게 푼다.
        private void ShowMilestoneTickets(BoardMilestone milestone)
        {
            ClearListFilters();
            _loading = true;
            MilestoneFilter.SelectedIndex = _milestoneChoices.FindIndex(choice => choice.Number == milestone.Number) + 2;
            _loading = false;
            SetMode(ListMode);
        }

        private void ShowMilestoneTicket(Ticket ticket)
        {
            if (Matches(ticket) == false)
            {
                ClearListFilters();
            }
            SetMode(ListMode, ticket.Number);
        }

        // 고른 프로젝트는 그대로 둔다.
        private void ClearListFilters()
        {
            _loading = true;
            SearchBox.Text = string.Empty;
            TeamFilter.SelectedIndex = 0;
            ResetTicketFilters();
            _loading = false;
            ShowEveryone();
        }

        private void NewMilestone(object sender, RoutedEventArgs arguments)
        {
            OpenMilestone(null);
        }

        private void AddMilestoneTicket(BoardMilestone milestone)
        {
            OpenEditor(new Ticket { ProjectName = milestone.ProjectName, Milestone = milestone, Stages = _stages, People = _people }, false);
        }

        private async void OpenMilestone(BoardMilestone milestone)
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
                MilestoneDialog dialog = new(_store, milestone, _projects, SelectedProject, _tickets);
                dialog.Width = Math.Min(dialog.Width, Bounds.Width);
                dialog.Height = Math.Min(dialog.Height, Bounds.Height);
                await dialog.ShowDialog(this);
                if (dialog.IsChanged == false)
                {
                    return;
                }
                if (dialog.Saved != null)
                {
                    if (MatchesProject(dialog.Saved.ProjectName) == false)
                    {
                        ProjectFilter.SelectedItem = dialog.Saved.ProjectName;
                    }
                }
                await LoadBoard(_store, Tickets.SelectedItem as Ticket);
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
