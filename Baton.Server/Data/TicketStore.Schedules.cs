using Baton.Core;
using System.Globalization;

namespace Baton.Server.Data
{
    internal partial class TicketStore
    {
        private const string ScheduleQuery = "SELECT " + ScheduleColumns + " FROM TeamSchedules";

        private const string CreateSchedules = """
            CREATE TABLE IF NOT EXISTS TeamSchedules (
                Number INTEGER PRIMARY KEY AUTOINCREMENT CHECK (Number BETWEEN 1 AND 2147483647),
                Team TEXT NOT NULL, Title TEXT NOT NULL, StartDate TEXT NOT NULL, EndDate TEXT NOT NULL, Notes TEXT NOT NULL, ProjectName TEXT NOT NULL
            )
            """;

        private static List<string[]> ReadScheduleRows(nint database)
        {
            if (Execute(database, "SELECT name FROM sqlite_master WHERE type = 'table' AND name = 'TeamSchedules'").Count == 0)
            {
                return new();
            }
            return Execute(database, ScheduleQuery + " ORDER BY StartDate, Number");
        }

        private static TeamSchedule ReadSchedule(string[] row)
        {
            var schedule = BoardRows.ReadSchedule(row);
            ValidateSchedule(schedule);
            return schedule;
        }

        internal void SaveSchedule(TeamSchedule schedule)
        {
            using var writeLock = DatabaseSelection.LockForWrite(DirectoryPath);
            CheckSelection();
            ValidateSchedule(schedule);
            CheckLength(schedule);
            if (Selection.IsMySql)
            {
                WriteMySqlSchedule(schedule, false);
                return;
            }
            string[] saved = [];
            WithDatabase(true, database =>
            {
                CheckProject(Execute(database, LocalProjects), schedule.ProjectName, schedule.OriginalValues);
                var number = schedule.Number.ToString(CultureInfo.InvariantCulture);
                if (schedule.Number == 0)
                {
                    Execute(database, CreateSchedules);
                    Execute(database, "INSERT INTO TeamSchedules (Team, Title, StartDate, EndDate, Notes, ProjectName) VALUES (?, ?, ?, ?, ?, ?)", schedule.Team, schedule.Title, schedule.StartDate, schedule.EndDate, schedule.Notes, schedule.ProjectName);
                    number = Execute(database, "SELECT last_insert_rowid()").Single()[0];
                }
                else
                {
                    CheckSchedule(database, schedule);
                    Execute(database, "UPDATE TeamSchedules SET Team = ?, Title = ?, StartDate = ?, EndDate = ?, Notes = ? WHERE Number = ?", schedule.Team, schedule.Title, schedule.StartDate, schedule.EndDate, schedule.Notes, number);
                }
                saved = Execute(database, ScheduleQuery + " WHERE Number = ?", number).Single();
            });
            schedule.Number = int.Parse(saved[0], CultureInfo.InvariantCulture);
            schedule.OriginalValues = saved;
        }

        // 일정을 고치거나 지울 때는 새 값과 원본을 함께 보낸다. 그 요청을 보낼 수 없는 일정은 저장하지 않는다.
        private void CheckLength(TeamSchedule schedule)
        {
            var reserved = 0;
            if (schedule.Number == 0)
            {
                reserved = EditReserve;
            }
            var values = BoardRows.GetValues(schedule);
            ServerRequest nextRequest = new() { Operation = ServerOperation.SaveSchedule, DatabaseLabel = Selection.Label, Values = values, OriginalValues = values };
            if (ServerProtocol.Fits(nextRequest, reserved) == false)
            {
                throw new FormatException("일정의 크기가 저장할 수 있는 한도를 넘습니다. 메모를 줄이세요.");
            }
        }

        internal void DeleteSchedule(TeamSchedule schedule)
        {
            using var writeLock = DatabaseSelection.LockForWrite(DirectoryPath);
            CheckSelection();
            if (Selection.IsMySql)
            {
                WriteMySqlSchedule(schedule, true);
                return;
            }
            WithDatabase(true, database =>
            {
                CheckProject(Execute(database, LocalProjects), schedule.ProjectName, schedule.OriginalValues);
                CheckSchedule(database, schedule);
                Execute(database, "DELETE FROM TeamSchedules WHERE Number = ?", schedule.Number.ToString(CultureInfo.InvariantCulture));
            });
        }

        private static void CheckSchedule(nint database, TeamSchedule schedule)
        {
            var current = Execute(database, ScheduleQuery + " WHERE Number = ?", schedule.Number.ToString(CultureInfo.InvariantCulture)).SingleOrDefault();
            CheckSchedule(current, schedule);
        }

        private static void CheckSchedule(string[] current, TeamSchedule schedule)
        {
            if (current == null)
            {
                throw new IOException("이미 삭제된 일정입니다. 목록을 새로 고치세요.");
            }
            if (current.SequenceEqual(schedule.OriginalValues) == false)
            {
                throw new IOException("다른 곳에서 일정을 변경했습니다. F5로 새로 고친 뒤 확인하세요.");
            }
        }

        private static void ValidateSchedule(TeamSchedule schedule)
        {
            if (string.IsNullOrWhiteSpace(schedule.Team) == true)
            {
                throw new FormatException("일정을 관리할 팀을 입력하세요.");
            }
            if (schedule.Team.ReplaceLineEndings(" ") != schedule.Team)
            {
                throw new FormatException("팀 이름은 한 줄로 입력하세요.");
            }
            if (string.IsNullOrWhiteSpace(schedule.Title) == true)
            {
                throw new FormatException("일정 제목을 입력하세요.");
            }
            if (schedule.Title.ReplaceLineEndings(" ") != schedule.Title)
            {
                throw new FormatException("일정 제목은 한 줄로 입력하세요.");
            }
            if (schedule.StartDate.Length == 0)
            {
                throw new FormatException("일정 시작일을 입력하세요.");
            }
            BoardRows.ValidateDate(schedule.StartDate, "시작일");
            BoardRows.ValidateDate(schedule.EndDate, "종료일");
            if (schedule.EndDate.Length > 0)
            {
                if (string.CompareOrdinal(schedule.StartDate, schedule.EndDate) > 0)
                {
                    throw new FormatException("종료일은 시작일보다 빠를 수 없습니다.");
                }
            }
        }
    }
}
