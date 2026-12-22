using System.Text.RegularExpressions;

namespace Baton.Core
{
    // 보드에 보이는 단계 하나다. Status는 DB와 MCP가 쓰는 상태값이므로 이름을 바꿔도 그대로 둔다.
    internal class BoardStage
    {
        internal const string HiddenMark = "1";

        internal string Status { get; init; } = string.Empty;
        internal string Name { get; init; } = string.Empty;
        internal string Color { get; init; } = string.Empty;
        internal bool IsHidden { get; init; }

        internal string[] Values
        {
            get
            {
                var hidden = string.Empty;
                if (IsHidden == true)
                {
                    hidden = HiddenMark;
                }
                return [Status, Name, Color, hidden];
            }
        }
    }

    // 보드에 보이는 단계의 이름, 색, 순서다. 담당을 넘기는 순서는 Ticket.Statuses가 정하며 여기서 바꾸지 않는다.
    internal class BoardStages
    {
        internal const int NameLength = 20;
        internal const int FieldCount = 4;

        internal static readonly BoardStages Default = new(
        [
            new() { Status = "미처리", Name = "개발 대기", Color = "#8995AB" },
            new() { Status = "작업 중", Name = "개발 중", Color = "#3574D4" },
            new() { Status = "수정 완료", Name = "기획 확인", Color = "#7054C8" },
            new() { Status = "재검수", Name = "QA 검수", Color = "#D98C14" },
            new() { Status = "종료", Name = "종료", Color = "#199C79" }
        ]);

        // 보드에 보이는 순서대로 담는다.
        internal IReadOnlyList<BoardStage> Items { get; }

        // 앱과 서버가 주고받는 값이다. 단계마다 FieldCount개씩 이어 붙인다.
        internal string[] Values { get; }

        internal bool IsDefault => Values.SequenceEqual(Default.Values);

        private BoardStages(List<BoardStage> items)
        {
            Items = items;
            Values = items.SelectMany(stage => stage.Values).ToArray();
        }

        internal string NameOf(string status)
        {
            var stage = Items.FirstOrDefault(item => item.Status == status);
            if (stage == null)
            {
                throw new ArgumentException($"알 수 없는 상태입니다. {status}");
            }
            return stage.Name;
        }

        // 저장한 설정이 없으면 빈 배열이고 기본 단계를 쓴다. 단계를 모르는 이전 서버의 응답도 비어 있다.
        internal static BoardStages Read(string[] values)
        {
            if (values.Length == 0)
            {
                return Default;
            }
            if (values.Length != Ticket.Statuses.Length * FieldCount)
            {
                throw new FormatException("보드 단계의 개수가 맞지 않습니다.");
            }
            List<BoardStage> items = new();
            foreach (var row in values.Chunk(FieldCount))
            {
                BoardStage stage = new() { Status = row[0], Name = row[1].Trim(), Color = row[2].ToUpperInvariant(), IsHidden = row[3] == BoardStage.HiddenMark };
                Validate(stage, items);
                items.Add(stage);
            }
            if (items.TrueForAll(stage => stage.IsHidden) == true)
            {
                throw new FormatException("보드에 표시할 단계를 하나 이상 남기세요.");
            }
            return new(items);
        }

        private static void Validate(BoardStage stage, List<BoardStage> others)
        {
            if (Ticket.Statuses.Contains(stage.Status) == false)
            {
                throw new FormatException($"알 수 없는 상태입니다. '{stage.Status}'");
            }
            if (others.Exists(other => other.Status == stage.Status) == true)
            {
                throw new FormatException($"같은 단계가 두 번 들어 있습니다. '{stage.Status}'");
            }
            if (stage.Name.Length == 0)
            {
                throw new FormatException($"'{Default.NameOf(stage.Status)}' 단계의 이름을 입력하세요.");
            }
            if (stage.Name.Length > NameLength)
            {
                throw new FormatException($"단계 이름은 {NameLength}자까지 입력할 수 있습니다. '{stage.Name}'");
            }
            if (stage.Name.Any(char.IsControl) == true)
            {
                throw new FormatException("단계 이름은 한 줄로 입력하세요.");
            }
            if (others.Exists(other => string.Equals(other.Name, stage.Name, StringComparison.OrdinalIgnoreCase)) == true)
            {
                throw new FormatException($"이름이 같은 단계가 있습니다. '{stage.Name}'");
            }
            if (Regex.IsMatch(stage.Color, "^#[0-9A-F]{6}$") == false)
            {
                throw new FormatException($"'{stage.Name}' 단계의 색이 올바르지 않습니다.");
            }
        }
    }
}
