using Baton.Core;
using MySqlConnector;
using System.Security.Cryptography;

namespace Baton.Server.Data
{
    internal partial class TicketStore
    {
        // 지금 사용하는 DB를 검사할 때는 전환하면 일어날 일을 안내하지 않는다.
        internal string InspectTarget(bool isCurrent)
        {
            var state = InspectDatabase();
            if (isCurrent == true)
            {
                return $"지금 사용하는 DB입니다. 티켓 {state.Tickets}건 · 팀 일정 {state.Schedules}건.";
            }
            if (state.Empty)
            {
                return "빈 DB입니다. 전환하면 프로젝트·티켓·일정·첨부를 복사합니다.";
            }
            return $"기존 바통 · 티켓 {state.Tickets}건 · 팀 일정 {state.Schedules}건. 복사 없이 연결합니다.";
        }

        private (bool Empty, int Tickets, int Schedules) InspectDatabase()
        {
            if (!Selection.IsMySql)
            {
                return InspectLocal();
            }
            (bool Empty, int Tickets, int Schedules) state = default;
            UseMySql(connection =>
            {
                using var transaction = connection.BeginTransaction();
                var tables = Query(transaction, "SELECT TABLE_NAME, COALESCE(ENGINE,'') FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE()");
                if (tables.Count == 0)
                {
                    state = (true, 0, 0);
                    return;
                }
                foreach (var table in new[] { "WorkboardTickets", "WorkboardSchedules", "WorkboardAttachments", "WorkboardProjects" })
                {
                    var found = tables.Find(row => string.Equals(row[0], table, StringComparison.OrdinalIgnoreCase));
                    if (found == null)
                    {
                        throw new InvalidDataException("다른 자료가 있거나 바통 테이블이 일부 없습니다. 빈 DB 또는 기존 바통 DB를 선택하세요.");
                    }
                    if (found[1] != "InnoDB")
                    {
                        throw new InvalidDataException($"{table} 테이블이 InnoDB 형식이 아닙니다.");
                    }
                }
                Query(transaction, $"SELECT {Columns} FROM WorkboardTickets LIMIT 0");
                Query(transaction, MySqlScheduleQuery + " LIMIT 0");
                Query(transaction, ServerProjects + " LIMIT 0");
                Query(transaction, "SELECT FileName, Digest, Content FROM WorkboardAttachments LIMIT 0");
                var counts = Query(transaction, "SELECT (SELECT COUNT(*) FROM WorkboardTickets), (SELECT COUNT(*) FROM WorkboardSchedules)").Single();
                state = (false, int.Parse(counts[0]), int.Parse(counts[1]));
            });
            return state;
        }

        private (bool Empty, int Tickets, int Schedules) InspectLocal()
        {
            var path = Path.Combine(DirectoryPath, "tickets.sqlite3");
            if (File.Exists(path))
            {
                BoardRows.RejectLink(path);
                const int readOnly = 1;
                var result = sqlite3_open_v2(path, out var database, readOnly, 0);
                try
                {
                    CheckResult(database, result);
                    if (!IsEmptyDatabase(database))
                    {
                        var names = Execute(database, "SELECT name FROM pragma_table_info('Tickets') ORDER BY cid");
                        if (string.Join(", ", names.Select(row => row[0])) is not (OriginalColumns or ColumnsWithWorkNotes or ColumnsWithDates or ColumnsWithRoles or Columns))
                        {
                            throw new InvalidDataException("지원하는 바통 SQLite 파일이 아닙니다.");
                        }
                        var scheduleCount = 0;
                        if (Execute(database, "SELECT name FROM sqlite_master WHERE type='table' AND name='TeamSchedules'").Count > 0)
                        {
                            scheduleCount = int.Parse(Execute(database, "SELECT COUNT(*) FROM TeamSchedules").Single()[0]);
                        }
                        return (false, int.Parse(Execute(database, "SELECT COUNT(*) FROM Tickets").Single()[0]), scheduleCount);
                    }
                }
                finally
                {
                    sqlite3_close(database);
                }
            }
            if (Directory.Exists(DirectoryPath))
            {
                var markdown = Directory.EnumerateFiles(DirectoryPath, "QA-*.md").Count();
                if (markdown > 0)
                {
                    return (false, markdown, 0);
                }
            }
            return (true, 0, 0);
        }

        internal void SwitchTo(TicketStore target)
        {
            using var writeLock = DatabaseSelection.LockForWrite(DirectoryPath);
            var state = target.InspectDatabase();
            try
            {
                CheckSelection();
            }
            catch (InvalidDataException) when (state.Empty == false)
            {
                // 저장한 연결 정보를 열 수 없어도 기존 DB를 직접 선택해서 복구할 수 있다.
            }
            List<string> errors = new();
            if (state.Empty)
            {
                if (!Selection.IsMySql)
                {
                    if (!File.Exists(Path.Combine(DirectoryPath, "tickets.sqlite3")))
                    {
                        throw new IOException("이관할 SQLite 원본이 없습니다. 작업 폴더와 DB 설정을 확인하세요.");
                    }
                }
                var (tickets, schedules, projects, stages, people, teams, milestones) = LoadBoardData(errors);
                if (errors.Count > 0)
                {
                    throw new IOException("이관을 중단했습니다. " + errors[0]);
                }
                if (target.Selection.IsMySql)
                {
                    target.ImportMySql(tickets, schedules, projects, stages, people, teams, milestones);
                }
                else
                {
                    target.ImportLocal(tickets, schedules, projects, stages, people, teams, milestones);
                }
                try
                {
                    var copied = target.LoadBoardData(errors);
                    VerifyRows(ProjectRows(projects), ProjectRows(copied.Projects));
                    VerifyRows(tickets.Select(ticket => ticket.OriginalValues), copied.Tickets.Select(ticket => ticket.OriginalValues));
                    VerifyRows(schedules.Select(schedule => schedule.OriginalValues), copied.Schedules.Select(schedule => schedule.OriginalValues));
                    VerifyRows(StageRows(stages), StageRows(copied.Stages));
                    VerifyRows(PersonRows(people), PersonRows(copied.People));
                    VerifyRows(TeamRows(teams), TeamRows(copied.Teams));
                    VerifyRows(MilestoneRows(milestones), MilestoneRows(copied.Milestones));
                    VerifyRows(MilestoneLinkRows(tickets), MilestoneLinkRows(copied.Tickets));
                    if (errors.Count > 0)
                    {
                        throw new IOException("대상 첨부를 확인하지 못했습니다. " + errors[0]);
                    }
                    target.Selection.Save(DirectoryPath);
                }
                catch (Exception exception)
                {
                    // 복사는 끝났지만 전환하지 못했다. 대상에 남은 자료를 모르고 다시 전환하면 복사 없이 그 자료에 연결된다.
                    throw new IOException($"{target.Selection.Label}에 자료를 복사했지만 전환을 마치지 못했습니다. {exception.Message} 지금 쓰는 DB는 그대로입니다. 대상에 복사한 자료가 남아 있으니 다시 전환하기 전에 지우세요. 지우지 않으면 복사 없이 그 자료에 연결합니다.", exception);
                }
                return;
            }
            // 기존 DB로 복귀할 때 현재 서버가 오프라인이어도 대상만 확인한다.
            target.LoadBoardData(errors);
            target.Selection.Save(DirectoryPath);
        }

        // 서버와 함께 받은 MySQL로 바꾼다. 묻지 않고 바꾸므로 자료가 양쪽에 있으면 멈춘다.
        internal void SwitchToBundled(TicketStore target)
        {
            var hasBoard = target.InspectDatabase().Empty == false;
            if (InspectDatabase().Empty == false)
            {
                if (hasBoard == true)
                {
                    throw new IOException("작업 폴더의 SQLite와 함께 받은 MySQL에 모두 보드가 있습니다. --database로 저장할 DB를 고르세요.");
                }
                // 초기 가져오기용 Markdown만 있으면 이관할 SQLite를 먼저 만든다.
                LoadBoardData(new());
                SwitchTo(target);
                return;
            }
            using var writeLock = DatabaseSelection.LockForWrite(DirectoryPath);
            if (hasBoard == false)
            {
                target.ImportMySql(new(), new(), new(), BoardStages.Default, BoardPeople.Empty, BoardTeams.Empty, BoardMilestones.Empty);
            }
            target.Selection.Save(DirectoryPath);
        }

        private static void VerifyRows(IEnumerable<string[]> source, IEnumerable<string[]> destination)
        {
            using var rows = destination.GetEnumerator();
            foreach (var row in source)
            {
                if (!rows.MoveNext())
                {
                    throw new InvalidDataException("이관한 행의 수가 부족합니다.");
                }
                if (!row.SequenceEqual(rows.Current))
                {
                    throw new InvalidDataException($"이관된 자료가 원본과 다릅니다. 행 번호 {row[0]}");
                }
            }
            if (rows.MoveNext())
            {
                throw new InvalidDataException("이관한 행의 수가 원본보다 많습니다.");
            }
        }

        private void ImportLocal(List<Ticket> tickets, List<TeamSchedule> schedules, List<BoardProject> projects, BoardStages stages, BoardPeople people, BoardTeams teams, BoardMilestones milestones)
        {
            WithDatabase(false, database =>
            {
                if (Execute(database, LocalProjects).Count > 0)
                {
                    throw new IOException("대상 SQLite에 프로젝트가 생겼습니다. 다시 연결을 검사하세요.");
                }
                foreach (var row in ProjectRows(projects))
                {
                    Execute(database, "INSERT INTO Projects (Name, DirectoryPath) VALUES (?, ?)", row);
                }
                if (Execute(database, "SELECT Number FROM Tickets LIMIT 1").Count > 0)
                {
                    throw new IOException("대상 SQLite에 티켓이 생겼습니다. 다시 연결을 검사하세요.");
                }
                if (ReadScheduleRows(database).Count > 0)
                {
                    throw new IOException("대상 SQLite에 일정이 생겼습니다. 다시 연결을 검사하세요.");
                }
                foreach (var ticket in tickets)
                {
                    Execute(database, InsertTicket, ticket.OriginalValues);
                }
                Execute(database, CreateSchedules);
                foreach (var schedule in schedules)
                {
                    Execute(database, $"INSERT INTO TeamSchedules ({ScheduleColumns}) VALUES (?, ?, ?, ?, ?, ?, ?)", schedule.OriginalValues);
                }
                WriteStages(database, stages);
                Execute(database, CreatePeople);
                foreach (var person in people.Items)
                {
                    InsertPerson(database, person);
                }
                Execute(database, CreateTeams);
                foreach (var team in teams.Items)
                {
                    InsertTeam(database, team);
                }
                Execute(database, CreateMilestones);
                Execute(database, CreateMilestoneTickets);
                foreach (var row in MilestoneRows(milestones))
                {
                    Execute(database, $"INSERT INTO Milestones ({MilestoneColumns}) VALUES (?, ?, ?, ?, ?, ?)", row);
                }
                foreach (var row in MilestoneLinkRows(tickets))
                {
                    Execute(database, $"INSERT INTO MilestoneTickets ({MilestoneLinkColumns}) VALUES (?, ?)", row);
                }
                Directory.CreateDirectory(_attachments);
                BoardRows.RejectLink(_attachments);
                foreach (var path in tickets.SelectMany(ticket => ticket.Before.Concat(ticket.After)).Distinct())
                {
                    var destination = GetImagePath(Path.GetFileName(path));
                    if (!File.Exists(destination))
                    {
                        File.Copy(path, destination, false);
                    }
                    using var source = File.OpenRead(path);
                    using var copied = File.OpenRead(destination);
                    if (!SHA256.HashData(source).SequenceEqual(SHA256.HashData(copied)))
                    {
                        throw new IOException($"대상 폴더에 내용이 다른 첨부가 있습니다. {Path.GetFileName(path)}");
                    }
                }
            });
        }

        private void ImportMySql(List<Ticket> tickets, List<TeamSchedule> schedules, List<BoardProject> projects, BoardStages stages, BoardPeople people, BoardTeams teams, BoardMilestones milestones)
        {
            UseMySql(connection =>
            {
                // MySQL DDL은 트랜잭션과 분리된다. 데이터 검증을 끝낸 뒤 모든 테이블을 한 번에 공개한다.
                var suffix = Guid.NewGuid().ToString("N");
                var projectTable = "WorkboardProjects_" + suffix;
                var ticketTable = "WorkboardTickets_" + suffix;
                var scheduleTable = "WorkboardSchedules_" + suffix;
                var attachmentTable = "WorkboardAttachments_" + suffix;
                var stageTable = "WorkboardStages_" + suffix;
                var personTable = "WorkboardPeople_" + suffix;
                var teamTable = "WorkboardTeams_" + suffix;
                var milestoneTable = "WorkboardMilestones_" + suffix;
                var milestoneTicketTable = "WorkboardMilestoneTickets_" + suffix;
                var textFields = string.Join(", ", TicketColumns.Skip(1).Select(column => column + " LONGTEXT NOT NULL"));
                List<string> created = new();
                try
                {
                    CreateTable(projectTable, "Name VARCHAR(128) COLLATE utf8mb4_unicode_ci PRIMARY KEY, DirectoryPath VARCHAR(600) COLLATE utf8mb4_unicode_ci NOT NULL UNIQUE");
                    CreateTable(ticketTable, $"Number INT PRIMARY KEY AUTO_INCREMENT, {textFields}");
                    CreateTable(scheduleTable, "Number INT PRIMARY KEY AUTO_INCREMENT, Team LONGTEXT NOT NULL, Title LONGTEXT NOT NULL, StartDate VARCHAR(10) NOT NULL, EndDate VARCHAR(10) NOT NULL, Notes LONGTEXT NOT NULL, ProjectName VARCHAR(128) NOT NULL");
                    CreateTable(attachmentTable, "FileName VARCHAR(255) PRIMARY KEY, Digest CHAR(64) NOT NULL, Content LONGBLOB NOT NULL");
                    CreateTable(stageTable, MySqlStageFields);
                    CreateTable(personTable, MySqlPersonFields);
                    CreateTable(teamTable, MySqlTeamFields);
                    CreateTable(milestoneTable, MySqlMilestoneFields);
                    CreateTable(milestoneTicketTable, MySqlMilestoneTicketFields);
                    using (var transaction = connection.BeginTransaction())
                    {
                        foreach (var row in ProjectRows(projects))
                        {
                            InsertRow(transaction, projectTable, ProjectColumns, row);
                        }
                        VerifyRows(ProjectRows(projects), Query(transaction, $"SELECT {ProjectColumns} FROM {projectTable}").OrderBy(row => row[0], StringComparer.Ordinal));
                        foreach (var ticket in tickets)
                        {
                            InsertRow(transaction, ticketTable, Columns, ticket.OriginalValues);
                        }
                        foreach (var schedule in schedules)
                        {
                            InsertRow(transaction, scheduleTable, ScheduleColumns, schedule.OriginalValues);
                        }
                        foreach (var path in tickets.SelectMany(ticket => ticket.Before.Concat(ticket.After)).Distinct())
                        {
                            UploadAttachment(transaction, attachmentTable, path);
                        }
                        foreach (var row in StageRows(stages))
                        {
                            InsertRow(transaction, stageTable, $"{StageColumns}, Position", row);
                        }
                        foreach (var row in PersonRows(people))
                        {
                            InsertRow(transaction, personTable, PersonColumns, row);
                        }
                        foreach (var row in TeamRows(teams))
                        {
                            InsertRow(transaction, teamTable, TeamColumns, row);
                        }
                        foreach (var row in MilestoneRows(milestones))
                        {
                            InsertRow(transaction, milestoneTable, MilestoneColumns, row);
                        }
                        foreach (var row in MilestoneLinkRows(tickets))
                        {
                            InsertRow(transaction, milestoneTicketTable, MilestoneLinkColumns, row);
                        }
                        VerifyRows(tickets.Select(ticket => ticket.OriginalValues), Query(transaction, $"SELECT {Columns} FROM {ticketTable} ORDER BY Number DESC"));
                        VerifyRows(schedules.Select(schedule => schedule.OriginalValues), Query(transaction, $"SELECT {ScheduleColumns} FROM {scheduleTable} ORDER BY StartDate, Number"));
                        transaction.Commit();
                    }
                    using MySqlCommand publish = new($"RENAME TABLE {projectTable} TO WorkboardProjects, {ticketTable} TO WorkboardTickets, {scheduleTable} TO WorkboardSchedules, {attachmentTable} TO WorkboardAttachments, {stageTable} TO WorkboardStages, {personTable} TO WorkboardPeople, {teamTable} TO WorkboardTeams, {milestoneTable} TO WorkboardMilestones, {milestoneTicketTable} TO WorkboardMilestoneTickets", connection);
                    publish.ExecuteNonQuery();
                }
                catch (Exception failure)
                {
                    if (created.Count > 0)
                    {
                        try
                        {
                            // 원래 연결이 끊긴 경우에도 이번 이관에서 생성한 테이블만 정리한다.
                            UseMySql(cleanupConnection =>
                            {
                                using MySqlCommand cleanup = new("DROP TABLE IF EXISTS " + string.Join(", ", created), cleanupConnection);
                                cleanup.ExecuteNonQuery();
                            });
                        }
                        catch (Exception)
                        {
                            var reason = failure.GetType().Name;
                            if (failure is MySqlException error)
                            {
                                reason = $"MySQL 오류 {error.Number}";
                            }
                            throw new IOException($"이관 실패 · {reason}. 임시 테이블 정리를 확인하세요. {string.Join(", ", created)}", failure);
                        }
                    }
                    throw;
                }

                void CreateTable(string table, string fields)
                {
                    using MySqlCommand command = new($"CREATE TABLE {table} ({fields}) {MySqlTableOptions}", connection);
                    command.ExecuteNonQuery();
                    created.Add(table);
                }
            });
        }
    }
}
