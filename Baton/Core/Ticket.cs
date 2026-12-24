using System.Collections.Generic;
using System.Text;

namespace Baton.Core
{
    internal class Ticket
    {
        internal static readonly string[] Statuses = ["미처리", "작업 중", "수정 완료", "재검수", "종료"];
        internal static readonly string[] Priorities = ["높음", "보통", "낮음"];

        internal int Number { get; set; }
        public string Id
        {
            get
            {
                if (Number == 0)
                {
                    return string.Empty;
                }
                return $"QA-{Number:D3}";
            }
        }

        public string Title { get; internal set; } = string.Empty;
        public string Status { get; internal set; } = "미처리";
        public string Priority { get; internal set; } = "보통";
        internal string Planner { get; set; } = string.Empty;
        public string Assignee { get; internal set; } = string.Empty;
        internal string Reviewer { get; set; } = string.Empty;
        internal string Tester { get; set; } = string.Empty;
        public string ProjectName { get; internal set; } = string.Empty;
        internal string ProjectDirectory { get; set; } = string.Empty;
        public string GroupName { get; internal set; } = string.Empty;
        public string StartDate { get; internal set; } = string.Empty;
        public string DueDate { get; internal set; } = string.Empty;
        internal string PlanningStart { get; set; } = string.Empty;
        internal string PlanningEnd { get; set; } = string.Empty;
        internal string DevelopmentStart { get; set; } = string.Empty;
        internal string DevelopmentEnd { get; set; } = string.Empty;
        internal string ReviewStart { get; set; } = string.Empty;
        internal string ReviewEnd { get; set; } = string.Empty;
        internal string QaStart { get; set; } = string.Empty;
        internal string QaEnd { get; set; } = string.Empty;
        public string FoundBuild { get; internal set; } = string.Empty;
        internal string FixedBuild { get; set; } = string.Empty;
        internal string Actual { get; set; } = string.Empty;
        internal string Steps { get; set; } = string.Empty;
        internal string Expected { get; set; } = string.Empty;
        internal string WorkNotes { get; set; } = string.Empty;
        internal string Fix { get; set; } = string.Empty;
        internal string Review { get; set; } = string.Empty;
        internal string History { get; set; } = string.Empty;
        internal List<string> Before { get; set; } = new();
        internal List<string> After { get; set; } = new();
        internal string[] OriginalValues { get; set; } = [];
        // 이 티켓을 읽은 보드의 단계 이름이다. 한 앱이 서로 다른 보드를 열 수 있어 티켓마다 가지고 있는다.
        internal BoardStages Stages { get; set; } = BoardStages.Default;
        // 담당자 칸의 고유 아이디를 이름으로 바꿔 보일 때 쓴다.
        internal BoardPeople People { get; set; } = BoardPeople.Empty;
        // 이 티켓이 들어 있는 마일스톤이다. 없으면 null이다.
        internal BoardMilestone Milestone { get; set; }
        // 읽거나 저장한 때의 마일스톤이다. 바꾸지 않았으면 저장할 때 보내지 않는다.
        internal BoardMilestone OriginalMilestone { get; set; }

        public string MilestoneName => Milestone?.Name ?? string.Empty;
        internal bool IsMilestoneChanged => Milestone?.Number != OriginalMilestone?.Number;
        public string StageLabel => Stages.NameOf(Status);

        public string CurrentAssignee => AssigneeFor(Status);
        public string HandoffText => string.Join(" › ", Assignments().Select(assignment => $"{assignment.Role} {DisplayName(assignment.Name)}"));
        public string ScheduleText => FormatDates(StartDate, DueDate);

        private string ReviewOwner
        {
            get
            {
                if (string.IsNullOrWhiteSpace(Reviewer))
                {
                    return Planner;
                }
                return Reviewer;
            }
        }

        internal string AssigneeFor(string status)
        {
            if (status == "종료")
            {
                return string.Empty;
            }
            return DisplayName(WorkerFor(status));
        }

        // 그 단계를 맡은 사람의 담당자 칸에 저장된 값이다. 맡은 사람이 없거나 종료됐으면 비어 있다.
        internal string WorkerFor(string status)
        {
            return status switch
            {
                "미처리" or "작업 중" => Assignee,
                "수정 완료" => ReviewOwner,
                "재검수" => Tester,
                "종료" => string.Empty,
                _ => throw new ArgumentException($"알 수 없는 상태입니다. {status}")
            };
        }

        internal string DisplayName(string worker)
        {
            if (string.IsNullOrWhiteSpace(worker))
            {
                return "미지정";
            }
            return People.Label(worker);
        }

        internal IEnumerable<(string Role, string Name, string Start, string End)> Assignments()
        {
            yield return ("기획", Planner, PlanningStart, PlanningEnd);
            var start = DevelopmentStart;
            var end = DevelopmentEnd;
            if (start.Length == 0)
            {
                if (end.Length == 0)
                {
                    start = StartDate;
                    end = DueDate;
                }
            }
            yield return ("개발", Assignee, start, end);
            yield return ("기획 확인", ReviewOwner, ReviewStart, ReviewEnd);
            yield return ("QA", Tester, QaStart, QaEnd);
        }

        internal void SetDates(string role, string start, string end)
        {
            switch (role)
            {
                case "기획":
                    (PlanningStart, PlanningEnd) = (start, end);
                    break;
                case "개발":
                    (DevelopmentStart, DevelopmentEnd) = (start, end);
                    break;
                case "기획 확인":
                    (ReviewStart, ReviewEnd) = (start, end);
                    break;
                case "QA":
                    (QaStart, QaEnd) = (start, end);
                    break;
                default:
                    throw new ArgumentException($"알 수 없는 역할입니다. {role}", nameof(role));
            }
        }

        internal static string FormatDates(string start, string end)
        {
            if (start.Length == 0)
            {
                if (end.Length == 0)
                {
                    return string.Empty;
                }
                return $"마감 {end}";
            }
            if (end.Length == 0)
            {
                return $"시작 {start}";
            }
            return $"{start} ~ {end}";
        }

        // 마일스톤, 팀, 기간 중에 있는 것만 한 줄로 보인다.
        public string PlanText => string.Join("  ·  ", new[] { MilestoneName, GroupName, ScheduleText }.Where(text => text.Length > 0));

        internal bool MatchesText(string query)
        {
            if (string.IsNullOrEmpty(query) == true)
            {
                return true;
            }
            var fields = new[] { Id, Title, Status, StageLabel, CurrentAssignee, People.Describe(Planner), People.Describe(Assignee), People.Describe(Reviewer), People.Describe(Tester), ProjectName, MilestoneName, GroupName, ScheduleText, Actual, Steps, Expected, WorkNotes, Fix, Review, FoundBuild, FixedBuild };
            if (fields.Any(field => field.Contains(query, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
            return Assignments().Any(assignment => FormatDates(assignment.Start, assignment.End).Contains(query, StringComparison.OrdinalIgnoreCase));
        }

        internal IEnumerable<string> NextStatuses()
        {
            var index = Array.IndexOf(Statuses, Status);
            if (index + 1 < Statuses.Length)
            {
                yield return Statuses[index + 1];
            }
            if (index > 0)
            {
                yield return Statuses[0];
            }
        }

        internal string CreateWorkCard(string directory, List<string> missing)
        {
            StringBuilder card = new();
            card.AppendLine($"# {Id} {Title}").AppendLine();
            card.AppendLine($"- 상태 {Status} · 우선순위 {Priority}");
            if (Status != "종료")
            {
                card.AppendLine($"- 현재 단계 {StageLabel} · 담당자 {CurrentAssignee}");
            }
            else if (StageLabel != Status)
            {
                // 보드에서 종료 단계의 이름을 바꿨다.
                card.AppendLine($"- 현재 단계 {StageLabel}");
            }
            AddField("프로젝트", ProjectName);
            AddField("마일스톤", MilestoneName);
            if (Milestone?.DueDate.Length > 0)
            {
                AddField("마일스톤 목표일", Milestone.DueDate);
            }
            AddField("팀", GroupName);
            AddField("인계 순서", HandoffText);
            AddField("전체 기간", ScheduleText);
            foreach (var assignment in Assignments())
            {
                AddField($"{assignment.Role} 일정", FormatDates(assignment.Start, assignment.End));
            }
            AddField("발견 빌드", FoundBuild);
            AddField("수정 빌드", FixedBuild);
            if (ProjectDirectory.Length > 0)
            {
                card.AppendLine($"- 프로젝트 폴더 `{ProjectDirectory}`");
            }
            else
            {
                card.AppendLine($"- 티켓 폴더 `{directory}`");
            }

            var action = Status switch
            {
                "수정 완료" => "기획 의도와 완료 기준에 맞게 수정됐는지 확인하고 QA에 넘길 항목과 개발자가 다시 볼 문제를 구분한다.",
                "재검수" => "재현 순서에 따라 수정 빌드를 검수하고 통과한 항목과 개발자가 다시 볼 문제를 구분한다.",
                "종료" => "종료된 티켓이다. 재작업 요청이 있는지 먼저 확인한다.",
                _ => "현재 구현과 재현 조건을 확인한 뒤 이 티켓의 범위에서 완료 기준을 충족하도록 작업한다."
            };
            card.AppendLine().AppendLine(action);
            card.AppendLine("작업 폴더와 프로젝트가 일치하는지 확인한다. 프로젝트의 AGENTS.md 등 작업 지침과 사용자가 허용한 범위를 따른다. 작업 결과에 변경 파일, 확인한 동작과 미확인 항목을 구분해 남긴다.");
            AddSection("현상 또는 작업 배경", Actual);
            AddSection("작업 범위와 참고 파일", WorkNotes);
            AddSection("재현 순서 또는 확인 방법", Steps);
            AddSection("기대 결과와 완료 기준", Expected);
            if (Fix.Length > 0)
            {
                AddSection("수정 내용", Fix);
            }
            if (Review.Length > 0)
            {
                AddSection("기획 확인 및 QA 검수 결과", Review);
            }
            AddImages("수정 전", Before);
            AddImages("수정 후", After);
            if (History.Length > 0)
            {
                AddSection("처리 이력", History);
            }
            return card.ToString().TrimEnd().ReplaceLineEndings("\r\n");

            void AddField(string name, string value)
            {
                if (value.Length > 0)
                {
                    card.AppendLine($"- {name} {value}");
                }
            }

            void AddSection(string name, string value)
            {
                card.AppendLine().AppendLine($"## {name}").AppendLine();
                if (string.IsNullOrWhiteSpace(value) == true)
                {
                    missing.Add(name);
                    value = "미입력";
                }
                card.AppendLine(value);
            }

            void AddImages(string name, List<string> files)
            {
                if (files.Count == 0)
                {
                    return;
                }
                card.AppendLine().AppendLine($"## {name} 캡처").AppendLine();
                foreach (var file in files)
                {
                    card.Append($"- `{file}`");
                    if (File.Exists(file) == false)
                    {
                        missing.Add(Path.GetFileName(file));
                        card.Append(" (파일 없음)");
                    }
                    card.AppendLine();
                }
            }
        }

        internal Ticket Copy()
        {
            Ticket copy = (Ticket)MemberwiseClone();
            copy.Before = new(Before);
            copy.After = new(After);
            return copy;
        }
    }
}
