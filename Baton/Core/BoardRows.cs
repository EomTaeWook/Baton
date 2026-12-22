using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Baton.Core
{
    // DB 행의 열 순서이자 앱·MCP와 서버가 주고받는 값의 순서다.
    internal static class BoardRows
    {
        internal const int TicketLength = 31;
        internal const int ScheduleLength = 7;
        private const int HistoryColumn = 12;
        // 서버와 앱의 운영체제가 달라도 첨부를 같은 이름으로 저장할 수 있게, Windows 파일 이름에 쓸 수 없는 문자를 어디에서나 거부한다.
        private static readonly char[] InvalidNameCharacters = [.. "\"<>|:*?\\/", .. Enumerable.Range(0, 32).Select(code => (char)code)];

        internal static string[] GetValues(Ticket ticket)
        {
            return
            [
                ticket.Number.ToString(CultureInfo.InvariantCulture), ticket.Title, ticket.Status, ticket.Priority,
                ticket.Assignee, ticket.FoundBuild, ticket.FixedBuild, ticket.Actual, ticket.Steps, ticket.Expected,
                ticket.Fix, ticket.Review, ticket.History,
                JsonSerializer.Serialize(ticket.Before.Select(Path.GetFileName)),
                JsonSerializer.Serialize(ticket.After.Select(Path.GetFileName)), ticket.WorkNotes,
                ticket.GroupName, ticket.StartDate, ticket.DueDate, ticket.Planner, ticket.Reviewer, ticket.Tester,
                ticket.PlanningStart, ticket.PlanningEnd, ticket.DevelopmentStart, ticket.DevelopmentEnd,
                ticket.ReviewStart, ticket.ReviewEnd, ticket.QaStart, ticket.QaEnd, ticket.ProjectName
            ];
        }

        internal static Ticket ReadTicket(string[] values, Func<string, string> imagePath)
        {
            CheckRow(values, TicketLength);
            return new()
            {
                Number = int.Parse(values[0], CultureInfo.InvariantCulture),
                Title = values[1],
                Status = values[2],
                Priority = values[3],
                Assignee = values[4],
                FoundBuild = values[5],
                FixedBuild = values[6],
                Actual = values[7],
                Steps = values[8],
                Expected = values[9],
                Fix = values[10],
                Review = values[11],
                History = values[12],
                Before = ReadImagePaths(values[13], imagePath),
                After = ReadImagePaths(values[14], imagePath),
                WorkNotes = values[15],
                GroupName = values[16],
                StartDate = values[17],
                DueDate = values[18],
                Planner = values[19],
                Reviewer = values[20],
                Tester = values[21],
                PlanningStart = values[22],
                PlanningEnd = values[23],
                DevelopmentStart = values[24],
                DevelopmentEnd = values[25],
                ReviewStart = values[26],
                ReviewEnd = values[27],
                QaStart = values[28],
                QaEnd = values[29],
                ProjectName = values[30],
                OriginalValues = values
            };
        }

        // 티켓 저장 요청이다. 이력은 저장할 때마다 길어지고 서버가 DB의 값에 이어 붙이므로 새 값에는 넣지 않는다.
        // 서버도 저장하기 전에 이 요청의 크기를 확인한다. 두 곳에서 따로 만들면 크기 검사가 실제 요청과 달라진다.
        internal static ServerRequest CreateSaveRequest(string[] values, string[] originalValues)
        {
            string[] edited = [.. values];
            edited[HistoryColumn] = string.Empty;
            return new() { Operation = ServerOperation.SaveTicket, Values = edited, OriginalValues = ReplaceHistory(originalValues) };
        }

        // 원본의 이력은 그사이 바뀌었는지 비교할 해시로 바꾼다.
        internal static string[] ReplaceHistory(string[] values)
        {
            if (values.Length == 0)
            {
                // 새 티켓에는 원본이 없다.
                return values;
            }
            string[] replaced = [.. values];
            replaced[HistoryColumn] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(values[HistoryColumn])));
            return replaced;
        }

        internal static List<string> ReadImagePaths(string value, Func<string, string> imagePath)
        {
            var names = JsonSerializer.Deserialize<string[]>(value);
            if (names == null)
            {
                throw new FormatException("첨부 목록이 올바르지 않습니다.");
            }
            return names.Select(imagePath).ToList();
        }

        internal static string[] GetValues(TeamSchedule schedule)
        {
            return [schedule.Number.ToString(CultureInfo.InvariantCulture), schedule.Team, schedule.Title, schedule.StartDate, schedule.EndDate, schedule.Notes, schedule.ProjectName];
        }

        internal static TeamSchedule ReadSchedule(string[] values)
        {
            CheckRow(values, ScheduleLength);
            return new()
            {
                Number = int.Parse(values[0], CultureInfo.InvariantCulture),
                Team = values[1],
                Title = values[2],
                StartDate = values[3],
                EndDate = values[4],
                Notes = values[5],
                ProjectName = values[6],
                OriginalValues = values
            };
        }

        internal static void ValidateDate(string value, string label)
        {
            if (value.Length == 0)
            {
                return;
            }
            if (DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _) == false)
            {
                throw new FormatException($"{label}에 yyyy-MM-dd 형식의 올바른 날짜를 입력하세요.");
            }
        }

        internal static void ValidateImage(string path)
        {
            var extension = Path.GetExtension(path).ToLowerInvariant();
            if (extension is not (".png" or ".jpg" or ".jpeg"))
            {
                throw new FormatException($"지원하지 않는 이미지 형식입니다. '{extension}'");
            }
        }

        internal static void ValidateImageName(string name)
        {
            if (string.IsNullOrEmpty(name) == true)
            {
                throw new FormatException("첨부 파일 이름이 비어 있습니다.");
            }
            if (name.IndexOfAny(InvalidNameCharacters) >= 0)
            {
                throw new FormatException($"이미지 파일 이름이 올바르지 않습니다. '{name}'");
            }
            ValidateImage(name);
        }

        internal static void RejectLink(string path)
        {
            if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint) == true)
            {
                throw new IOException($"링크로 연결된 경로는 사용할 수 없습니다. {path}");
            }
        }

        private static void CheckRow(string[] values, int length)
        {
            if (values?.Length != length)
            {
                throw new FormatException("자료의 항목 수가 맞지 않습니다. 앱과 서버의 버전을 확인하세요.");
            }
            if (Array.Exists(values, value => value == null) == true)
            {
                throw new FormatException("자료에 필수 값이 없습니다.");
            }
        }
    }
}
