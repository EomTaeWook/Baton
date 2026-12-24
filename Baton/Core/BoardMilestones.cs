using System.Globalization;

namespace Baton.Core
{
    // 티켓을 묶어 목표일까지 얼마나 끝났는지 보는 단위다. 프로젝트마다 따로 만들고, 티켓 하나는 마일스톤 하나에만 들어간다.
    internal class BoardMilestone
    {
        internal const int NameLength = 60;
        internal const int DescriptionLength = 2000;
        private const string ClosedMark = "1";

        // 새로 만들 때는 0이고 서버가 정한다. 티켓은 이 번호로 가리키므로 이름을 바꿔도 연결이 남는다.
        internal int Number { get; init; }
        internal string Name { get; init; } = string.Empty;
        internal string DueDate { get; init; } = string.Empty;
        internal string Description { get; init; } = string.Empty;
        internal bool IsClosed { get; init; }
        internal string ProjectName { get; init; } = string.Empty;

        // DB 행의 열 순서다. 티켓처럼 프로젝트를 맨 뒤에 둬야 서버가 같은 방법으로 프로젝트가 바뀌었는지 확인할 수 있다.
        internal string[] Values
        {
            get
            {
                var closed = string.Empty;
                if (IsClosed == true)
                {
                    closed = ClosedMark;
                }
                return [Number.ToString(CultureInfo.InvariantCulture), Name, DueDate, Description, closed, ProjectName];
            }
        }

        internal static BoardMilestone Read(string[] values)
        {
            if (values.Length != BoardMilestones.FieldCount)
            {
                throw new FormatException("마일스톤의 항목 수가 맞지 않습니다. 앱과 서버의 버전을 확인하세요.");
            }
            return new()
            {
                Number = int.Parse(values[0], CultureInfo.InvariantCulture),
                Name = values[1],
                DueDate = values[2],
                Description = values[3],
                IsClosed = values[4] == ClosedMark,
                ProjectName = values[5]
            };
        }

        internal bool IsNamed(string name)
        {
            return string.Equals(Name, name, StringComparison.OrdinalIgnoreCase);
        }

        internal bool IsIn(string projectName)
        {
            return string.Equals(ProjectName, projectName, StringComparison.OrdinalIgnoreCase);
        }

        internal void Check()
        {
            if (Name.Length is 0 or > NameLength)
            {
                throw new FormatException($"마일스톤 이름은 1~{NameLength}자로 입력하세요.");
            }
            if (Name.Any(char.IsControl) == true)
            {
                throw new FormatException("마일스톤 이름은 한 줄로 입력하세요.");
            }
            if (Name != Name.Trim())
            {
                throw new FormatException("마일스톤 이름의 앞뒤에는 빈칸을 쓸 수 없습니다.");
            }
            if (Description.Length > DescriptionLength)
            {
                throw new FormatException($"마일스톤 설명은 {DescriptionLength}자까지 입력할 수 있습니다.");
            }
            BoardRows.ValidateDate(DueDate, "목표일");
        }
    }

    internal class BoardMilestones
    {
        internal const int FieldCount = 6;
        internal static readonly BoardMilestones Empty = new([]);

        internal IReadOnlyList<BoardMilestone> Items { get; }

        // 앱과 서버가 주고받는 값이다. 마일스톤마다 FieldCount개씩 이어 붙인다.
        internal string[] Values => Items.SelectMany(milestone => milestone.Values).ToArray();

        // 목표일이 가까운 것부터 보인다. 목표일이 없는 것은 그 뒤에, 완료한 것은 맨 뒤에 둔다.
        internal IEnumerable<BoardMilestone> Ordered => Items.OrderBy(milestone => milestone.IsClosed).ThenBy(milestone => milestone.DueDate.Length == 0).ThenBy(milestone => milestone.DueDate, StringComparer.Ordinal).ThenBy(milestone => milestone.Name, StringComparer.CurrentCultureIgnoreCase);

        private BoardMilestones(List<BoardMilestone> items)
        {
            Items = items;
        }

        // 만든 마일스톤이 없으면 빈 배열이다. 마일스톤을 모르는 이전 서버의 응답도 비어 있다.
        internal static BoardMilestones Read(string[] values)
        {
            if (values.Length == 0)
            {
                return Empty;
            }
            return new(values.Chunk(FieldCount).Select(BoardMilestone.Read).ToList());
        }

        internal BoardMilestone Find(int number)
        {
            return Items.FirstOrDefault(milestone => milestone.Number == number);
        }

        internal BoardMilestone Find(string projectName, string name)
        {
            return Items.Where(milestone => milestone.IsIn(projectName)).FirstOrDefault(milestone => milestone.IsNamed(name));
        }
    }
}
