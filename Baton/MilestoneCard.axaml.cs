using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Baton.Core;
using Baton.Localization;

namespace Baton
{
    // 마일스톤 하나의 목표일과 진행, 그 안의 티켓을 보여 준다.
    public partial class MilestoneCard : UserControl
    {
        private const string DoneStatus = "종료";
        private readonly BoardMilestone _milestone;

        internal event Action<BoardMilestone> EditRequested;
        internal event Action<BoardMilestone> ListRequested;
        internal event Action<BoardMilestone> TicketAdded;
        internal event Action<Ticket> TicketRequested;
        // 티켓을 펼치거나 접었다. 보드를 다시 읽어 화면을 새로 그려도 그대로 두기 위해 알린다.
        internal event Action<BoardMilestone, bool> Folded;

        public MilestoneCard()
        {
            InitializeComponent();
        }

        internal MilestoneCard(BoardMilestone milestone, List<Ticket> tickets, BoardStages stages, bool isFolded) : this()
        {
            _milestone = milestone;
            ProjectName.Text = milestone.ProjectName;
            MilestoneName.Text = milestone.Name;
            ClosedMark.IsVisible = milestone.IsClosed;
            Description.Text = milestone.Description;
            Description.IsVisible = milestone.Description.Length > 0;
            ToolTip.SetTip(Description, milestone.Description);
            ShowDueDate();
            // 남은 일이 위에 보이게 한다.
            Tickets.ItemsSource = tickets.OrderBy(ticket => ticket.Status == DoneStatus).ThenBy(ticket => ticket.Number).ToList();
            TicketCount.Text = StringHelper.Format("Ticket.Count", tickets.Count);
            var done = tickets.Count(ticket => ticket.Status == DoneStatus);
            var hasTickets = tickets.Count > 0;
            ProgressBar.IsVisible = hasTickets;
            ProgressText.IsVisible = hasTickets;
            ListButton.IsVisible = hasTickets;
            FoldButton.IsVisible = hasTickets;
            NoTickets.IsVisible = hasTickets == false;
            if (hasTickets == true)
            {
                ProgressBar.Maximum = tickets.Count;
                ProgressBar.Value = done;
                // 하나라도 남았으면 100%로 보이지 않게 버림한다.
                ProgressText.Text = $"{StringHelper.Format("Milestone.Progress", tickets.Count, done, stages.NameOf(DoneStatus))} · {done * 100 / tickets.Count}%";
                AutomationProperties.SetName(ProgressBar, ProgressText.Text);
            }
            AutomationProperties.SetName(EditButton, StringHelper.Format("Milestone.EditLabel", milestone.Name));
            AutomationProperties.SetName(ListButton, StringHelper.Format("Milestone.ShowInListLabel", milestone.Name));
            AutomationProperties.SetName(NewButton, StringHelper.Format("Milestone.NewTicketLabel", milestone.Name));
            AutomationProperties.SetName(FoldButton, $"{milestone.Name} {TicketCount.Text}");
            NewButton.IsVisible = milestone.IsClosed == false;
            ShowTickets(isFolded == false);
        }

        private void ShowDueDate()
        {
            if (_milestone.DueDate.Length == 0)
            {
                DueText.Text = StringHelper.GetString("Milestone.NoDue");
                return;
            }
            DueText.Text = StringHelper.Format("Milestone.Due", _milestone.DueDate);
            if (_milestone.IsClosed == true)
            {
                return;
            }
            var days = DateOnly.ParseExact(_milestone.DueDate, "yyyy-MM-dd").DayNumber - DateOnly.FromDateTime(DateTime.Today).DayNumber;
            var remaining = days switch
            {
                > 0 => StringHelper.Format("Milestone.DaysLeft", days),
                0 => StringHelper.GetString("Milestone.DueToday"),
                _ => StringHelper.Format("Milestone.DaysLate", -days)
            };
            DueText.Text += $"  ·  {remaining}";
            if (days < 0)
            {
                DueText.Foreground = Brush.Parse("#AF3140");
            }
        }

        private void ShowTickets(bool isShown)
        {
            Tickets.IsVisible = isShown;
            FoldIcon.RenderTransform = null;
            if (isShown == false)
            {
                FoldIcon.RenderTransform = new RotateTransform(-90);
            }
        }

        private void Fold(object sender, RoutedEventArgs arguments)
        {
            ShowTickets(Tickets.IsVisible == false);
            Folded?.Invoke(_milestone, Tickets.IsVisible == false);
        }

        private void Edit(object sender, RoutedEventArgs arguments)
        {
            EditRequested?.Invoke(_milestone);
        }

        private void ShowInList(object sender, RoutedEventArgs arguments)
        {
            ListRequested?.Invoke(_milestone);
        }

        private void AddTicket(object sender, RoutedEventArgs arguments)
        {
            TicketAdded?.Invoke(_milestone);
        }

        private void OpenTicket(object sender, RoutedEventArgs arguments)
        {
            if (sender is Button { DataContext: Ticket ticket })
            {
                TicketRequested?.Invoke(ticket);
            }
        }
    }
}
