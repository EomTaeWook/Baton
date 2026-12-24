using Baton.Core;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Baton.Server.Data
{
    internal partial class TicketStore
    {
        // 한도에 가까운 새 티켓이나 일정도 나중에 제목이나 담당자를 바꿀 수 있도록 남기는 크기다.
        private const int EditReserve = 1024 * 1024;
        // 이력에 값 하나를 그대로 남기는 최대 글자 수다.
        private const int HistoryTextLength = 4000;
        private const string ImagePrefix = "![화면](attachments/";
        private readonly UTF8Encoding _encoding = new(false, true);
        private readonly string _attachments;

        internal string DirectoryPath { get; }
        internal string AttachmentsPath => _attachments;
        internal DatabaseSelection Selection { get; }
        // 이 뒤에 발생한 예외는 저장 실패로 단정할 수 없다. 이미 저장됐을 수 있다.
        internal bool MayBeCommitted { get; private set; }

        internal TicketStore(string directory) : this(directory, DatabaseSelection.Load(directory))
        {
        }

        internal TicketStore(string directory, DatabaseSelection selection)
        {
            DirectoryPath = Path.GetFullPath(directory);
            Selection = selection;
            _attachments = Path.Combine(DirectoryPath, "attachments");
            if (selection.IsMySql)
            {
                var settings = new MySqlConnector.MySqlConnectionStringBuilder(selection.ConnectionString);
                var identity = $"{settings.Server.ToLowerInvariant()}:{settings.Port}/{settings.Database}";
                var folder = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
                _attachments = Path.Combine(DataFolder.DirectoryPath, "Attachments", folder);
            }
        }

        private const string OriginalColumns = "Number, Title, Status, Priority, Assignee, FoundBuild, FixedBuild, Actual, Steps, Expected, Fix, Review, History, BeforeImages, AfterImages";
        private const string ColumnsWithWorkNotes = OriginalColumns + ", WorkNotes";
        private const string ColumnsWithDates = ColumnsWithWorkNotes + ", GroupName, StartDate, DueDate";
        private const string RoleColumns = "Planner, Reviewer, Tester, PlanningStart, PlanningEnd, DevelopmentStart, DevelopmentEnd, ReviewStart, ReviewEnd, QaStart, QaEnd";
        private const string ColumnsWithRoles = ColumnsWithDates + ", " + RoleColumns;
        private const string Columns = ColumnsWithRoles + ", ProjectName";
        private static readonly string[] TicketColumns = Columns.Split(", ");
        private static readonly string InsertTicket = "INSERT INTO Tickets (" + Columns + ") VALUES (" + string.Join(", ", Enumerable.Repeat("?", TicketColumns.Length)) + ")";
        private static readonly string UpdateTicket = "UPDATE Tickets SET " + string.Join(", ", TicketColumns.Skip(1).Select((column, index) => $"{column} = ?{index + 2}")) + " WHERE Number = ?1";

        internal (List<Ticket> Tickets, List<TeamSchedule> Schedules, List<BoardProject> Projects, BoardStages Stages, BoardPeople People, BoardTeams Teams, BoardMilestones Milestones) LoadBoardData(List<string> errors)
        {
            var stages = BoardStages.Default;
            var people = BoardPeople.Empty;
            var teams = BoardTeams.Empty;
            var milestones = BoardMilestones.Empty;
            Dictionary<int, int> milestoneLinks = new();
            List<string[]> projectRows = new();
            List<string[]> ticketRows = new();
            List<string[]> scheduleRows = new();
            if (Selection.IsMySql)
            {
                UseMySql(connection =>
                {
                    using var transaction = connection.BeginTransaction(System.Data.IsolationLevel.RepeatableRead);
                    projectRows = Query(transaction, ServerProjects);
                    ticketRows = Query(transaction, $"SELECT {Columns} FROM WorkboardTickets ORDER BY Number DESC");
                    scheduleRows = Query(transaction, MySqlScheduleQuery + " ORDER BY StartDate, Number");
                    stages = ReadStages(transaction);
                    people = ReadPeople(transaction);
                    teams = ReadTeams(transaction);
                    var tables = OpenMilestones(transaction);
                    milestones = ReadMilestones(tables, false);
                    milestoneLinks = ReadMilestoneLinks(tables, false);
                    DownloadAttachments(transaction, ticketRows);
                    transaction.Commit();
                });
            }
            else
            {
                WithDatabase(false, database =>
                {
                    projectRows = Execute(database, LocalProjects);
                    ticketRows = Execute(database, "SELECT " + Columns + " FROM Tickets ORDER BY Number DESC");
                    scheduleRows = ReadScheduleRows(database);
                    stages = ReadStages(database);
                    people = ReadPeople(database);
                    teams = ReadTeams(database);
                    var tables = OpenMilestones(database);
                    milestones = ReadMilestones(tables, false);
                    milestoneLinks = ReadMilestoneLinks(tables, false);
                });
            }
            var projects = projectRows.Select(row => new BoardProject { Name = row[0], DirectoryPath = row[1] }).OrderBy(project => project.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            List<Ticket> tickets = new();
            foreach (var values in ticketRows)
            {
                var ticket = ReadTicket(values);
                ticket.Milestone = milestones.Find(milestoneLinks.GetValueOrDefault(ticket.Number));
                if (projects.Count > 0)
                {
                    ticket.ProjectDirectory = CheckProject(projectRows, ticket.ProjectName, ticket.OriginalValues);
                }
                tickets.Add(ticket);
                foreach (var image in ticket.Before.Concat(ticket.After))
                {
                    if (File.Exists(image) == false)
                    {
                        errors.Add($"{ticket.Id} 첨부 파일이 없습니다. {Path.GetFileName(image)}");
                    }
                }
            }
            var schedules = scheduleRows.Select(ReadSchedule).ToList();
            if (projects.Count > 0)
            {
                foreach (var schedule in schedules)
                {
                    CheckProject(projectRows, schedule.ProjectName, schedule.OriginalValues);
                }
            }
            else if (tickets.Count + schedules.Count > 0)
            {
                errors.Add("기존 자료에 프로젝트가 없습니다. 처음 등록하는 프로젝트에 기존 티켓과 일정이 모두 배정됩니다.");
            }
            return (tickets, schedules, projects, stages, people, teams, milestones);
        }

        // milestone은 넣을 마일스톤의 번호다. 비어 있으면 마일스톤에서 빼고, null이면 지금 마일스톤을 그대로 둔다.
        internal void Save(Ticket ticket, string milestone = null)
        {
            using var writeLock = DatabaseSelection.LockForWrite(DirectoryPath);
            CheckSelection();
            Validate(ticket);
            var saved = ticket.Copy();
            if (Selection.IsMySql)
            {
                SaveMySqlTicket(saved, milestone);
            }
            else
            {
                SaveLocalTicket(saved, milestone);
            }
            ticket.Milestone = saved.Milestone;
            ticket.ProjectDirectory = saved.ProjectDirectory;
            ticket.Number = saved.Number;
            ticket.History = saved.History;
            ticket.Before = saved.Before;
            ticket.After = saved.After;
            ticket.OriginalValues = saved.OriginalValues;
        }

        private void CheckSelection()
        {
            if (DatabaseSelection.Load(DirectoryPath).ConnectionString != Selection.ConnectionString)
            {
                throw new IOException("서버의 저장 DB가 바뀌었습니다. F5로 새로 고친 뒤 다시 확인하세요.");
            }
        }

        private void SaveLocalTicket(Ticket saved, string milestone)
        {
            WithDatabase(true, database =>
            {
                saved.ProjectDirectory = CheckProject(Execute(database, LocalProjects), saved.ProjectName, saved.OriginalValues);
                // 이력에는 보드에 보이는 단계 이름을 남긴다.
                saved.Stages = ReadStages(database);
                Ticket previous = null;
                var statement = InsertTicket;
                if (saved.Number == 0)
                {
                    var maximum = Execute(database, "SELECT COALESCE(MAX(Number), 0) FROM Tickets").Single();
                    var lastNumber = int.Parse(maximum[0], CultureInfo.InvariantCulture);
                    if (lastNumber == int.MaxValue)
                    {
                        throw new InvalidOperationException("사용 가능한 티켓 번호가 없습니다.");
                    }
                    saved.Number = lastNumber + 1;
                }
                else
                {
                    var current = Execute(database, "SELECT " + Columns + " FROM Tickets WHERE Number = ?", saved.Number.ToString(CultureInfo.InvariantCulture)).SingleOrDefault();
                    if (current == null)
                    {
                        throw new IOException($"{saved.Id} 티켓이 삭제됐습니다. 목록을 새로 고치세요.");
                    }
                    if (BoardRows.ReplaceHistory(current).SequenceEqual(saved.OriginalValues) == false)
                    {
                        throw new IOException($"{saved.Id} 티켓이 다른 곳에서 변경됐습니다. 입력 내용을 복사한 뒤 편집을 닫고 F5로 새로 고치세요.");
                    }
                    previous = ReadTicket(current);
                    statement = UpdateTicket;
                }
                ResolveWorkers(saved, previous, ReadPeople(database));
                var tables = OpenMilestones(database);
                ChooseMilestone(tables, saved, previous, milestone);
                saved.History = AppendHistory(saved, previous);
                saved.Before = ImportImages(saved.Before);
                saved.After = ImportImages(saved.After);
                saved.OriginalValues = BoardRows.GetValues(saved);
                CheckLength(saved, saved.OriginalValues, previous == null);
                Execute(database, statement, saved.OriginalValues);
                if (milestone != null)
                {
                    LinkTicket(tables, saved.Number, saved.Milestone);
                }
            });
        }

        // 저장한 뒤 응답을 보내지 못하거나 다음에 수정할 수 없는 티켓을 막는다. 이력은 서버가 이어 붙이므로 저장할 값은 요청보다 커질 수 있다.
        private void CheckLength(Ticket ticket, string[] values, bool isNew)
        {
            var reserved = 0;
            if (isNew == true)
            {
                reserved = EditReserve;
            }
            // 원격 클라이언트에는 첨부마다 SHA-256 해시를 함께 보낸다. 길이가 일정하므로 저장하기 전에 크기를 알 수 있다.
            var digest = new string('0', SHA256.HashSizeInBytes * 2);
            ServerResponse response = new() { Values = values, DirectoryPath = ticket.ProjectDirectory };
            foreach (var path in ticket.Before.Concat(ticket.After))
            {
                response.Digests[Path.GetFileName(path)] = digest;
            }
            // 앱과 MCP가 이 티켓을 다시 저장할 때 보낼 요청이다.
            var nextRequest = BoardRows.CreateSaveRequest(values, values);
            nextRequest.DatabaseLabel = Selection.Label;
            nextRequest.Milestone = int.MaxValue.ToString(CultureInfo.InvariantCulture);
            if (ServerProtocol.Fits(response, reserved) == true)
            {
                if (ServerProtocol.Fits(nextRequest, reserved) == true)
                {
                    return;
                }
            }
            throw new FormatException("티켓의 본문, 이력, 첨부 목록을 합친 크기가 저장할 수 있는 한도를 넘습니다. 본문을 줄이거나 첨부를 빼세요.");
        }

        internal Ticket ReadTicket(string[] values)
        {
            var ticket = BoardRows.ReadTicket(values, GetImagePath);
            Validate(ticket);
            return ticket;
        }

        private List<string> ReadImagePaths(string value)
        {
            return BoardRows.ReadImagePaths(value, GetImagePath);
        }

        private void CreateTickets(nint database)
        {
            Execute(database, $"""
                CREATE TABLE Tickets (
                    Number INTEGER PRIMARY KEY CHECK (Number BETWEEN 1 AND 2147483647),
                    Title TEXT NOT NULL, Status TEXT NOT NULL, Priority TEXT NOT NULL, Assignee TEXT NOT NULL,
                    FoundBuild TEXT NOT NULL, FixedBuild TEXT NOT NULL,
                    Actual TEXT NOT NULL, Steps TEXT NOT NULL, Expected TEXT NOT NULL, Fix TEXT NOT NULL,
                    Review TEXT NOT NULL, History TEXT NOT NULL, BeforeImages TEXT NOT NULL, AfterImages TEXT NOT NULL,
                    WorkNotes TEXT NOT NULL DEFAULT '', GroupName TEXT NOT NULL DEFAULT '',
                    StartDate TEXT NOT NULL DEFAULT '', DueDate TEXT NOT NULL DEFAULT '',
                    {string.Join(", ", RoleColumns.Split(", ").Select(column => column + " TEXT NOT NULL DEFAULT ''"))},
                    ProjectName TEXT NOT NULL DEFAULT ''
                )
                """);

            // 최초 이관은 기존 번호와 이력을 유지한다. 하나라도 실패하면 테이블 생성까지 롤백한다.
            foreach (var path in Directory.EnumerateFiles(DirectoryPath, "QA-*.md"))
            {
                try
                {
                    BoardRows.RejectLink(path);
                    var name = Path.GetFileNameWithoutExtension(path);
                    if (int.TryParse(name.AsSpan(3), NumberStyles.None, CultureInfo.InvariantCulture, out var number) == false)
                    {
                        throw new FormatException("티켓 번호는 1 이상의 정수여야 합니다.");
                    }
                    if (number <= 0)
                    {
                        throw new FormatException("티켓 번호는 1 이상의 정수여야 합니다.");
                    }
                    if (Path.GetFileName(path) != $"QA-{number:D3}.md")
                    {
                        throw new FormatException("파일 이름을 QA-001.md 형식으로 지정하세요.");
                    }
                    var ticket = ParseMarkdown(number, _encoding.GetString(File.ReadAllBytes(path)));
                    Execute(database, InsertTicket, BoardRows.GetValues(ticket));
                }
                catch (Exception exception)
                {
                    throw new InvalidDataException($"티켓 이관을 중단했습니다. {Path.GetFileName(path)} — {exception.Message}", exception);
                }
            }
        }

        private static void Validate(Ticket ticket)
        {
            if (string.IsNullOrWhiteSpace(ticket.Title) == true)
            {
                throw new FormatException("티켓 제목을 입력하세요.");
            }
            if (Ticket.Statuses.Contains(ticket.Status) == false)
            {
                throw new FormatException($"알 수 없는 상태입니다. '{ticket.Status}'");
            }
            if (Ticket.Priorities.Contains(ticket.Priority) == false)
            {
                throw new FormatException($"알 수 없는 우선순위입니다. '{ticket.Priority}'");
            }
            if (ticket.GroupName.ReplaceLineEndings(" ") != ticket.GroupName)
            {
                throw new FormatException("팀 이름은 한 줄로 입력하세요.");
            }
            BoardRows.ValidateDate(ticket.StartDate, "시작일");
            BoardRows.ValidateDate(ticket.DueDate, "마감일");
            if (ticket.DueDate.Length > 0)
            {
                if (string.CompareOrdinal(ticket.StartDate, ticket.DueDate) > 0)
                {
                    throw new FormatException("마감일은 시작일과 같거나 이후여야 합니다.");
                }
            }
            foreach (var assignment in ticket.Assignments())
            {
                BoardRows.ValidateDate(assignment.Start, assignment.Role + " 시작일");
                BoardRows.ValidateDate(assignment.End, assignment.Role + " 종료일");
                if (assignment.End.Length > 0)
                {
                    if (string.CompareOrdinal(assignment.Start, assignment.End) > 0)
                    {
                        throw new FormatException($"{assignment.Role} 종료일은 시작일과 같거나 이후여야 합니다.");
                    }
                }
            }
            foreach (var field in new[] { ticket.Title, ticket.Assignee, ticket.Planner, ticket.Reviewer, ticket.Tester, ticket.FoundBuild, ticket.FixedBuild })
            {
                if (field.ReplaceLineEndings(" ") != field)
                {
                    throw new FormatException("제목, 담당자, 빌드는 각각 한 줄로 입력하세요.");
                }
            }
        }

        private Ticket ParseMarkdown(int number, string content)
        {
            var sections = content.TrimStart('\uFEFF').ReplaceLineEndings("\n").Split("\n## ");
            if (sections.Length != 9)
            {
                throw new FormatException("티켓 본문에 8개 항목이 필요합니다. 빠지거나 중복된 소제목을 확인하세요.");
            }
            var header = sections[0].TrimEnd('\n').Split('\n');
            if (header.Length != 7)
            {
                throw new FormatException("티켓 상단에 제목, 빈 줄, 기본 정보 5개 항목이 필요합니다.");
            }
            if (header[1].Length != 0)
            {
                throw new FormatException("제목 다음에 한 줄을 비워 주세요.");
            }
            Ticket ticket = new()
            {
                Number = number,
                Title = ReadField(header[0], $"# QA-{number:D3}"),
                Status = ReadField(header[2], "- 상태:"),
                Priority = ReadField(header[3], "- 우선순위:"),
                Assignee = ReadField(header[4], "- 담당자:"),
                FoundBuild = ReadField(header[5], "- 발견 빌드:"),
                FixedBuild = ReadField(header[6], "- 수정 빌드:"),
                Actual = ReadSection(sections[1], "현상"),
                Steps = ReadSection(sections[2], "재현 순서"),
                Expected = ReadSection(sections[3], "기대 결과"),
                Fix = ReadSection(sections[4], "수정 내용"),
                Review = ReadSection(sections[5], "재검수 결과"),
                Before = ReadImages(ReadSection(sections[6], "수정 전")),
                After = ReadImages(ReadSection(sections[7], "수정 후")),
                History = ReadSection(sections[8], "이력")
            };
            Validate(ticket);
            return ticket;
        }

        private static string ReadField(string line, string label)
        {
            if (line == label)
            {
                return string.Empty;
            }
            if (line.StartsWith(label + " ", StringComparison.Ordinal) == false)
            {
                throw new FormatException($"티켓 상단에 '{label}' 항목이 필요합니다.");
            }
            return line[(label.Length + 1)..];
        }

        private static string ReadSection(string section, string name)
        {
            if (section == name)
            {
                return string.Empty;
            }
            if (section.StartsWith(name + "\n", StringComparison.Ordinal) == false)
            {
                throw new FormatException($"본문에 '## {name}' 항목이 필요합니다.");
            }
            var body = section[(name.Length + 1)..];
            if (body.StartsWith('\n') == true)
            {
                body = body[1..];
            }
            if (body.EndsWith('\n') == true)
            {
                body = body[..^1];
            }
            return Regex.Replace(body, @"(?m)^\\(?=\\*## )", string.Empty).ReplaceLineEndings("\r\n");
        }

        private static string AppendHistory(Ticket ticket, Ticket previous)
        {
            List<string> changes = new();
            if (previous == null)
            {
                changes.Add("등록");
                previous = new() { Status = string.Empty, Priority = string.Empty };
            }
            var history = previous.History;
            AddChange("상태", previous.Status, ticket.Status);
            AddChange("마일스톤", previous.MilestoneName, ticket.MilestoneName);
            AddChange("팀", previous.GroupName, ticket.GroupName);
            AddChange("기획", ticket.People.Label(previous.Planner), ticket.People.Label(ticket.Planner));
            AddChange("개발", ticket.People.Label(previous.Assignee), ticket.People.Label(ticket.Assignee));
            AddChange("기획 확인", ticket.People.Label(previous.Reviewer), ticket.People.Label(ticket.Reviewer));
            AddChange("QA", ticket.People.Label(previous.Tester), ticket.People.Label(ticket.Tester));
            if (previous.Status != ticket.Status)
            {
                changes.Add($"{ticket.StageLabel} · {Shorten(ticket.CurrentAssignee)}".TrimEnd(' ', '·'));
            }
            foreach (var (before, after) in previous.Assignments().Zip(ticket.Assignments()))
            {
                if ((before.Start, before.End) != (after.Start, after.End))
                {
                    AddChange(after.Role + " 시작일", before.Start, after.Start);
                    AddChange(after.Role + " 종료일", before.End, after.End);
                }
            }
            AddChange("시작일", previous.StartDate, ticket.StartDate);
            AddChange("마감일", previous.DueDate, ticket.DueDate);
            AddChange("우선순위", previous.Priority, ticket.Priority);
            AddChange("수정 빌드", previous.FixedBuild, ticket.FixedBuild);
            AddChange("재검수 결과", previous.Review.ReplaceLineEndings("\r\n"), ticket.Review.ReplaceLineEndings("\r\n"));
            if (previous.WorkNotes.ReplaceLineEndings("\n") != ticket.WorkNotes.ReplaceLineEndings("\n"))
            {
                changes.Add("작업 정보 변경");
            }
            if (changes.Count == 0)
            {
                changes.Add("내용 저장");
            }
            var entry = $"- {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz} · {string.Join(" · ", changes)}";
            if (history.Length == 0)
            {
                return entry;
            }
            return history + "\r\n" + entry;

            void AddChange(string label, string before, string after)
            {
                if (before == after)
                {
                    if (previous.Status == ticket.Status)
                    {
                        return;
                    }
                    if (after.Length == 0)
                    {
                        return;
                    }
                    before = string.Empty;
                }
                if (after.Length == 0)
                {
                    after = "없음";
                }
                after = Shorten(after);
                if (before.Length > 0)
                {
                    after = $"{Shorten(before)} → {after}";
                }
                changes.Add($"{label} {after}".ReplaceLineEndings("\r\n  "));
            }
        }

        // 긴 재검수 결과를 고칠 때마다 전문이 쌓이면 이력은 줄일 수 없으므로 그 티켓을 더 저장할 수 없게 된다. 이력에는 앞부분만 남긴다.
        private static string Shorten(string value)
        {
            if (value.Length <= HistoryTextLength)
            {
                return value;
            }
            var length = HistoryTextLength;
            if (char.IsHighSurrogate(value[length - 1]) == true)
            {
                // 이모지처럼 두 자리를 쓰는 글자를 가운데에서 자르지 않는다.
                length--;
            }
            return $"{value[..length]}… (전체 {value.Length:N0}자 중 앞 {length:N0}자만 기록)";
        }

        private List<string> ReadImages(string body)
        {
            List<string> images = new();
            foreach (var line in body.Split("\r\n", StringSplitOptions.RemoveEmptyEntries))
            {
                var link = Regex.Match(line, "^" + Regex.Escape(ImagePrefix) + @"([^/\\:()]+)\)$");
                if (link.Success == false)
                {
                    throw new FormatException("첨부는 attachments/ 폴더 안의 이미지로 연결하세요.");
                }
                images.Add(GetImagePath(link.Groups[1].Value));
            }
            return images;
        }

        internal string GetImagePath(string name)
        {
            BoardRows.ValidateImageName(name);
            var path = Path.Combine(_attachments, name);
            if (Directory.Exists(_attachments) == true)
            {
                BoardRows.RejectLink(_attachments);
            }
            if (File.Exists(path) == true)
            {
                BoardRows.RejectLink(path);
            }
            return path;
        }

        private List<string> ImportImages(List<string> sources)
        {
            List<string> images = new();
            if (sources.Count == 0)
            {
                return images;
            }
            Directory.CreateDirectory(_attachments);
            BoardRows.RejectLink(_attachments);
            foreach (var source in sources)
            {
                if (Path.IsPathFullyQualified(source) == false)
                {
                    throw new FormatException($"이미지의 절대 경로가 필요합니다. {source}");
                }
                var path = Path.GetFullPath(source);
                BoardRows.ValidateImage(path);
                BoardRows.RejectLink(path);
                var safeName = Regex.IsMatch(Path.GetFileName(path), @"^[\w.\-]+$");
                if (safeName == true)
                {
                    safeName = Path.GetDirectoryName(path) == _attachments;
                }
                if (safeName == false)
                {
                    using var input = File.OpenRead(path);
                    var digest = Convert.ToHexString(SHA256.HashData(input));
                    var extension = Path.GetExtension(path).ToLowerInvariant().Replace(".jpeg", ".jpg");
                    path = Path.Combine(_attachments, digest + extension);
                    if (File.Exists(path) == false)
                    {
                        File.Copy(source, path);
                    }
                    else
                    {
                        BoardRows.RejectLink(path);
                        using var existing = File.OpenRead(path);
                        if (Convert.ToHexString(SHA256.HashData(existing)) != digest)
                        {
                            throw new IOException($"기존 이미지가 변경됐습니다. {Path.GetFileName(path)}");
                        }
                    }
                }
                if (images.Contains(path) == false)
                {
                    images.Add(path);
                }
            }
            return images;
        }
    }
}
