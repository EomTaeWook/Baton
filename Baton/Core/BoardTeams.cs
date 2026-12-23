namespace Baton.Core
{
    // 보드에 등록한 팀이다. 티켓과 일정에는 팀 이름이 그대로 들어 있으므로 이름을 바꾸면 서버가 함께 고친다.
    internal class BoardTeam
    {
        internal const int NameLength = 40;

        internal string Name { get; init; } = string.Empty;

        // 멤버의 고유 아이디다. 저장한 값과 비교할 수 있게 항상 같은 순서로 둔다.
        internal IReadOnlyList<string> Members { get; }

        // 아이디에는 빈칸을 쓸 수 없으므로 빈칸으로 이어 붙인다.
        internal string[] Values => [Name, string.Join(' ', Members)];

        internal BoardTeam(IEnumerable<string> members)
        {
            Members = members.Distinct().Order(StringComparer.Ordinal).ToArray();
        }

        // 티켓에 적힌 팀 이름은 대소문자를 구분하지 않는다.
        internal bool IsNamed(string name)
        {
            return string.Equals(Name, name, StringComparison.OrdinalIgnoreCase);
        }

        internal static BoardTeam Read(string[] values)
        {
            if (values.Length != BoardTeams.FieldCount)
            {
                throw new FormatException("팀의 항목 수가 맞지 않습니다. 앱과 서버의 버전을 확인하세요.");
            }
            return new(values[1].Split(' ', StringSplitOptions.RemoveEmptyEntries)) { Name = values[0] };
        }

        // 티켓에 직접 적은 이름에는 이런 제한이 없었다. 그 이름도 읽어서 고칠 수 있어야 하므로 저장할 때만 확인한다.
        internal void CheckName()
        {
            if (Name.Length is 0 or > NameLength)
            {
                throw new FormatException($"팀 이름은 1~{NameLength}자로 입력하세요.");
            }
            if (Name.Any(char.IsControl) == true)
            {
                throw new FormatException("팀 이름은 한 줄로 입력하세요.");
            }
            if (Name != Name.Trim())
            {
                throw new FormatException("팀 이름의 앞뒤에는 빈칸을 쓸 수 없습니다.");
            }
        }
    }

    // 보드에 등록한 팀 명단이다. 한 사람이 여러 팀에 들어갈 수 있다.
    internal class BoardTeams
    {
        internal const int FieldCount = 2;
        internal static readonly BoardTeams Empty = new([]);

        internal IReadOnlyList<BoardTeam> Items { get; }

        // 앱과 서버가 주고받는 값이다. 팀마다 FieldCount개씩 이어 붙인다.
        internal string[] Values => Items.SelectMany(team => team.Values).ToArray();

        private BoardTeams(List<BoardTeam> items)
        {
            Items = items;
        }

        // 등록한 팀이 없으면 빈 배열이다. 팀 명단을 모르는 이전 서버의 응답도 비어 있다.
        internal static BoardTeams Read(string[] values)
        {
            if (values.Length == 0)
            {
                return Empty;
            }
            return new(values.Chunk(FieldCount).Select(BoardTeam.Read).ToList());
        }

        internal BoardTeam Find(string name)
        {
            return Items.FirstOrDefault(team => team.IsNamed(name));
        }

        // 티켓과 일정에 적힌 이름에서 팀을 하나씩만 남긴다. 대소문자만 다르면 같은 팀이다.
        internal static string[] ListNames(IEnumerable<string> names)
        {
            return names.Where(name => name.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase).ToArray();
        }
    }

    // 팀을 저장한 직후의 팀 화면 자료다. 일부만 새로 받으면 그사이 등록한 멤버나 바뀐 팀 이름을 알아보지 못하므로 한 번에 읽어 함께 돌려준다.
    internal class TeamSnapshot
    {
        internal BoardTeams Teams { get; init; } = BoardTeams.Empty;
        internal BoardPeople People { get; init; } = BoardPeople.Empty;
        // 티켓과 일정에 적힌 팀 이름이다.
        internal string[] UsedNames { get; init; } = [];
    }
}
