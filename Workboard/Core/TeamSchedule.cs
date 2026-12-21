namespace Workboard.Core
{
    internal class TeamSchedule
    {
        public int Number { get; internal set; }
        public string ProjectName { get; internal set; } = string.Empty;
        public string Team { get; internal set; } = string.Empty;
        public string Title { get; internal set; } = string.Empty;
        public string StartDate { get; internal set; } = string.Empty;
        public string EndDate { get; internal set; } = string.Empty;
        public string Notes { get; internal set; } = string.Empty;
        internal string[] OriginalValues { get; set; } = [];

        internal TeamSchedule Copy()
        {
            return (TeamSchedule)MemberwiseClone();
        }

        public string ScheduleText
        {
            get
            {
                if (EndDate.Length == 0)
                {
                    return StartDate;
                }
                if (EndDate == StartDate)
                {
                    return StartDate;
                }
                return $"{StartDate} ~ {EndDate}";
            }
        }
    }
}
