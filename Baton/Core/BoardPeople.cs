using System.Text.RegularExpressions;

namespace Baton.Core
{
    // 보드에 등록한 사람이다. 이름이 같은 사람은 고유 아이디로 구분하며, 아이디는 등록한 뒤 바꾸지 않는다.
    internal class BoardPerson
    {
        internal const int IdLength = 20;
        internal const int NameLength = 40;

        internal string Id { get; init; } = string.Empty;
        internal string Name { get; init; } = string.Empty;

        // 티켓의 담당자 칸에 저장하는 값이다. 이름만 적은 기존 티켓과 섞이지 않게 @를 붙인다.
        internal string Reference => "@" + Id;
        internal string FullName => $"{Name} {Reference}";
        internal string[] Values => [Id, Name];

        // "@아이디"는 아이디만, "이름 @아이디"는 이름까지 맞아야 이 사람이다. 아이디를 잘못 적어 다른 사람의 티켓이 되는 일을 막는다.
        internal bool IsWrittenAs(string worker)
        {
            var (name, id) = BoardPeople.Split(worker);
            if (id != Id)
            {
                return false;
            }
            if (name.Length == 0)
            {
                return true;
            }
            return string.Equals(name, Name, StringComparison.OrdinalIgnoreCase);
        }

        internal static BoardPerson Read(string[] values)
        {
            if (values.Length != BoardPeople.FieldCount)
            {
                throw new FormatException("등록할 사람의 항목 수가 맞지 않습니다. 앱과 서버의 버전을 확인하세요.");
            }
            BoardPerson person = new() { Id = values[0].Trim().ToLowerInvariant(), Name = values[1].Trim() };
            if (person.Name.Length is 0 or > NameLength)
            {
                throw new FormatException($"이름은 1~{NameLength}자로 입력하세요.");
            }
            if (person.Name.Any(char.IsControl) == true)
            {
                throw new FormatException("이름은 한 줄로 입력하세요.");
            }
            if (person.Name.Contains('@') == true)
            {
                throw new FormatException("이름에는 @를 쓸 수 없습니다. 아이디는 고유 아이디 칸에 입력하세요.");
            }
            if (Regex.IsMatch(person.Id, $"^[a-z0-9][a-z0-9._-]{{1,{IdLength - 1}}}$") == false)
            {
                throw new FormatException($"고유 아이디는 영문이나 숫자로 시작해 2~{IdLength}자로 입력하세요. 점, 밑줄, 하이픈도 쓸 수 있습니다.");
            }
            return person;
        }
    }

    // 보드에 등록한 사람 명단이다. 담당자 칸에는 등록한 사람의 "@아이디"나 등록하지 않은 사람의 이름이 들어 있다.
    internal class BoardPeople
    {
        internal const int FieldCount = 2;
        internal static readonly BoardPeople Empty = new([]);

        internal IReadOnlyList<BoardPerson> Items { get; }

        // 앱과 서버가 주고받는 값이다. 사람마다 FieldCount개씩 이어 붙인다.
        internal string[] Values => Items.SelectMany(person => person.Values).ToArray();

        private BoardPeople(List<BoardPerson> items)
        {
            Items = items;
        }

        // 등록한 사람이 없으면 빈 배열이다. 명단을 모르는 이전 서버의 응답도 비어 있다.
        internal static BoardPeople Read(string[] values)
        {
            if (values.Length == 0)
            {
                return Empty;
            }
            return new(values.Chunk(FieldCount).Select(BoardPerson.Read).ToList());
        }

        // 이름만 적혀 있으면 그 이름으로 등록한 사람이 한 명일 때만 누구인지 알 수 있다.
        internal BoardPerson Find(string worker)
        {
            if (HasId(worker) == true)
            {
                return Items.FirstOrDefault(person => person.IsWrittenAs(worker));
            }
            var named = FindByName(worker);
            if (named.Count == 1)
            {
                return named[0];
            }
            return null;
        }

        internal List<BoardPerson> FindByName(string name)
        {
            return Items.Where(person => IsSameText(person.Name, name)).ToList();
        }

        // 화면에 보이는 이름이다. 이름이 같은 사람이 있을 때만 아이디를 붙인다.
        internal string Label(string worker)
        {
            var person = Find(worker);
            if (person == null)
            {
                return worker;
            }
            if (FindByName(person.Name).Count > 1)
            {
                return person.FullName;
            }
            return person.Name;
        }

        // 편집하거나 검색할 때 쓰는 글자다. 아이디로 적힌 담당자는 이름과 아이디를 함께 보인다.
        internal string Describe(string worker)
        {
            if (HasId(worker) == false)
            {
                return worker;
            }
            return Find(worker)?.FullName ?? worker;
        }

        // Describe로 보인 글자를 저장하는 값으로 되돌린다. 편집하는 동안 그 사람의 이름이 바뀌어도 저장할 수 있다. 이름만 적은 글자는 서버가 누구인지 정한다.
        internal string Recognize(string worker)
        {
            if (HasId(worker) == false)
            {
                return worker;
            }
            return Find(worker)?.Reference ?? worker;
        }

        // 지금은 누구인지 모르지만 person을 저장하면 그 사람의 것이 되는 담당자인지 확인한다. 등록하기 전부터 "@아이디"로 적혀 있던 글자다.
        internal bool IsClaimedBy(BoardPerson person, string worker)
        {
            if (person.IsWrittenAs(worker) == false)
            {
                return false;
            }
            return Find(worker) == null;
        }

        // 작업자별로 묶는 기준이다.
        internal string Key(string worker)
        {
            return Find(worker)?.Reference ?? worker;
        }

        // 한쪽이라도 누구인지 정할 수 없으면 이름으로 비교한다. 아이디 없이 적은 티켓이 동명이인 중 누구에게도 보이지 않는 일을 막는다.
        internal bool IsSame(string worker, string other)
        {
            var person = Find(worker);
            var otherPerson = Find(other);
            if (person != null)
            {
                if (otherPerson != null)
                {
                    return person == otherPerson;
                }
            }
            return IsSameText(person?.Name ?? worker, otherPerson?.Name ?? other);
        }

        // 담당자 칸에 입력한 글자를 저장할 값으로 바꾼다. 누구인지 정할 수 없으면 저장하지 않는다.
        internal string Resolve(string worker)
        {
            var person = Find(worker);
            if (person != null)
            {
                return person.Reference;
            }
            if (HasId(worker) == true)
            {
                var id = Split(worker).Id;
                var registered = Items.FirstOrDefault(item => item.Id == id);
                if (registered != null)
                {
                    throw new FormatException($"'{worker}'의 이름과 고유 아이디가 맞지 않습니다. @{id} 아이디로 등록한 사람은 {registered.Name}입니다.");
                }
                throw new FormatException($"등록되지 않은 고유 아이디입니다. '@{id}'");
            }
            var named = FindByName(worker);
            if (named.Count > 1)
            {
                throw new FormatException($"이름이 '{worker}'인 사람이 여러 명입니다. 고유 아이디까지 적으세요. {string.Join(", ", named.Select(item => item.FullName))}");
            }
            return worker;
        }

        // "@아이디"나 "이름 @아이디"를 나눈다. 이름만 적혀 있으면 아이디가 비어 있다.
        internal static (string Name, string Id) Split(string worker)
        {
            var match = Regex.Match(worker, @"^(?:(.*)\s)?@([A-Za-z0-9._-]+)$");
            if (match.Success == false)
            {
                return (worker, string.Empty);
            }
            return (match.Groups[1].Value.Trim(), match.Groups[2].Value.ToLowerInvariant());
        }

        private static bool HasId(string worker)
        {
            return Split(worker).Id.Length > 0;
        }

        private static bool IsSameText(string text, string other)
        {
            return string.Equals(text, other, StringComparison.OrdinalIgnoreCase);
        }
    }
}
