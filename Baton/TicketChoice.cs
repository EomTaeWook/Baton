using Baton.Core;
using Baton.Localization;

namespace Baton
{
    // 마일스톤에 넣을 티켓을 고르는 줄이다. 검색으로 줄이 사라져도 고른 것이 남게 화면이 아니라 여기에 둔다.
    internal class TicketChoice
    {
        private readonly Action _changed;
        private bool _isChosen;

        internal Ticket Ticket { get; }
        // 창을 열 때 이 마일스톤에 들어 있었다.
        internal bool WasIn { get; }

        public string Id => Ticket.Id;
        public string Title => Ticket.Title;
        public string StageLabel => Ticket.StageLabel;
        public string Label => $"{Ticket.Id} {Ticket.Title}";
        // 다른 마일스톤에 있는 티켓을 고르면 거기에서 빠진다. 모르고 옮기지 않게 알린다.
        public string OtherMilestone { get; } = string.Empty;

        public bool IsChosen
        {
            get => _isChosen;
            set
            {
                if (_isChosen == value)
                {
                    return;
                }
                _isChosen = value;
                _changed();
            }
        }

        internal TicketChoice(Ticket ticket, BoardMilestone milestone, Action changed)
        {
            Ticket = ticket;
            _changed = changed;
            if (ticket.Milestone == null)
            {
                return;
            }
            if (ticket.Milestone.Number == milestone?.Number)
            {
                WasIn = true;
                _isChosen = true;
                return;
            }
            OtherMilestone = StringHelper.Format("Milestone.InOther", ticket.MilestoneName);
        }
    }
}
