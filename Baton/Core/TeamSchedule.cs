using System.Globalization;

namespace Baton.Core
{
    internal class TeamSchedule
    {
        // 목록에 보이는 메모 두 줄을 채우고 남는 글자 수다. 도움말에도 이만큼만 보인다.
        private const int PreviewLength = 2000;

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

        public string Description => $"{ProjectName}  ·  {Team}  ·  {ScheduleText}  ·  {Title}";

        // 목록이나 도움말에 메모 전문을 넘기면 보이지 않는 줄까지 나누느라 앱이 멈출 수 있다.
        public string NotesPreview
        {
            get
            {
                if (Notes.Length <= PreviewLength)
                {
                    return Notes;
                }
                // 이모지는 여러 자리를 쓰므로 경계에 걸친 글자는 통째로 뺀다. 걸쳤는지 알려면 다음 글자까지 봐야 한다.
                var starts = StringInfo.ParseCombiningCharacters(Notes[..Math.Min(Notes.Length, PreviewLength + 2)]);
                var length = starts.Last(start => start <= PreviewLength);
                return $"{Notes[..length].TrimEnd()}…";
            }
        }
    }
}
