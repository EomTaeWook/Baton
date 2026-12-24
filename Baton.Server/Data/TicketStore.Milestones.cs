using Baton.Core;
using MySqlConnector;
using System.Globalization;

namespace Baton.Server.Data
{
    // 프로젝트마다 만드는 마일스톤과 그 안의 티켓이다. 이전 버전의 앱도 같은 DB를 열 수 있게 티켓의 열을 늘리지 않고 연결을 따로 저장한다.
    internal partial class TicketStore
    {
        private const string MilestoneColumns = "Number, Name, DueDate, Description, Closed, ProjectName";
        private const string MilestoneLinkColumns = "TicketNumber, MilestoneNumber";
        // 지운 번호를 다시 쓰면 화면을 연 지 오래된 앱이 다른 마일스톤에 티켓을 넣는다.
        private const string CreateMilestones = "CREATE TABLE IF NOT EXISTS Milestones (Number INTEGER PRIMARY KEY AUTOINCREMENT CHECK (Number BETWEEN 1 AND 2147483647), Name TEXT NOT NULL, DueDate TEXT NOT NULL, Description TEXT NOT NULL, Closed TEXT NOT NULL, ProjectName TEXT NOT NULL)";
        private const string CreateMilestoneTickets = "CREATE TABLE IF NOT EXISTS MilestoneTickets (TicketNumber INTEGER PRIMARY KEY, MilestoneNumber INTEGER NOT NULL)";
        private const string MySqlMilestoneFields = "Number INT PRIMARY KEY AUTO_INCREMENT, Name VARCHAR(60) NOT NULL, DueDate VARCHAR(10) NOT NULL, Description LONGTEXT NOT NULL, Closed VARCHAR(1) NOT NULL, ProjectName VARCHAR(128) NOT NULL";
        private const string MySqlMilestoneTicketFields = "TicketNumber INT PRIMARY KEY, MilestoneNumber INT NOT NULL";

        private delegate List<string[]> SqlRunner(string sql, params string[] values);

        // 두 DB에서 같은 순서로 확인하고 저장하도록 서로 다른 부분만 담는다. SQLite는 매개변수를 처음 나온 순서로 채우므로 SQL에 @p0부터 차례로 적어야 한다.
        private class MilestoneTables
        {
            internal SqlRunner Run { get; init; }
            internal string Prefix { get; init; } = string.Empty;
            internal string LockRows { get; init; } = string.Empty;
            internal string LastNumber { get; init; }
            // 마일스톤을 만든 적이 없는 DB에는 테이블이 없다. 처음 저장할 때 만든다.
            internal bool Exist { get; init; }
        }

        private static MilestoneTables OpenMilestones(nint database)
        {
            return new() { Run = (sql, values) => Execute(database, sql, values), LastNumber = "SELECT last_insert_rowid()", Exist = HasTable(database, "MilestoneTickets") };
        }

        private static MilestoneTables OpenMilestones(MySqlTransaction transaction)
        {
            return new() { Run = (sql, values) => Query(transaction, sql, values), Prefix = "Workboard", LockRows = " FOR UPDATE", LastNumber = "SELECT LAST_INSERT_ID()", Exist = HasTable(transaction, "WorkboardMilestoneTickets") };
        }

        // originalValues가 비어 있으면 새로 만들고, values가 비어 있으면 지운다. 티켓은 넣거나 뺄 번호만 받는다.
        internal BoardMilestone SaveMilestone(string[] values, string[] originalValues, int[] addedTickets, int[] removedTickets)
        {
            if (values.Length + originalValues.Length == 0)
            {
                throw new FormatException("저장할 마일스톤이 없습니다. 앱과 서버의 버전을 확인하세요.");
            }
            BoardMilestone saved = null;
            using var writeLock = DatabaseSelection.LockForWrite(DirectoryPath);
            CheckSelection();
            if (Selection.IsMySql)
            {
                UseMySql(connection =>
                {
                    CreateMySqlTable(connection, "WorkboardMilestones", MySqlMilestoneFields);
                    CreateMySqlTable(connection, "WorkboardMilestoneTickets", MySqlMilestoneTicketFields);
                    using var transaction = connection.BeginTransaction();
                    saved = WriteMilestone(OpenMilestones(transaction), values, originalValues, addedTickets, removedTickets);
                    Commit(transaction);
                });
                return saved;
            }
            WithDatabase(true, database =>
            {
                Execute(database, CreateMilestones);
                Execute(database, CreateMilestoneTickets);
                saved = WriteMilestone(OpenMilestones(database), values, originalValues, addedTickets, removedTickets);
            });
            return saved;
        }

        private BoardMilestone WriteMilestone(MilestoneTables tables, string[] values, string[] originalValues, int[] addedTickets, int[] removedTickets)
        {
            var projects = tables.Run($"SELECT {ProjectColumns} FROM {tables.Prefix}Projects");
            var current = ReadMilestones(tables, true);
            var links = ReadMilestoneLinks(tables, true);
            var original = ReadOriginalMilestone(current, originalValues);
            if (values.Length == 0)
            {
                MoveTickets(tables, projects, current, links, links.Where(link => link.Value == original.Number).Select(link => link.Key), null);
                tables.Run($"DELETE FROM {tables.Prefix}Milestones WHERE Number = @p0", originalValues[0]);
                return null;
            }
            var milestone = BoardMilestone.Read(values);
            milestone.Check();
            CheckProject(projects, milestone.ProjectName, originalValues);
            if (milestone.Number != (original?.Number ?? 0))
            {
                throw new FormatException("마일스톤의 번호를 바꿀 수 없습니다.");
            }
            var sameName = current.Find(milestone.ProjectName, milestone.Name);
            if (sameName != null)
            {
                if (sameName.Number != milestone.Number)
                {
                    throw new FormatException($"이 프로젝트에 이미 있는 마일스톤 이름입니다. '{sameName.Name}'");
                }
            }
            string[] row = [.. milestone.Values];
            if (original == null)
            {
                tables.Run($"INSERT INTO {tables.Prefix}Milestones (Name, DueDate, Description, Closed, ProjectName) VALUES (@p0, @p1, @p2, @p3, @p4)", row[1..]);
                row[0] = tables.Run(tables.LastNumber).Single()[0];
            }
            else
            {
                tables.Run($"UPDATE {tables.Prefix}Milestones SET Name = @p0, DueDate = @p1, Description = @p2, Closed = @p3 WHERE Number = @p4", row[1], row[2], row[3], row[4], row[0]);
            }
            var written = tables.Run($"SELECT {MilestoneColumns} FROM {tables.Prefix}Milestones WHERE Number = @p0", row[0]).Single();
            if (written.SequenceEqual(row) == false)
            {
                throw new IOException("저장한 마일스톤의 값이 달라 변경을 취소했습니다.");
            }
            var saved = BoardMilestone.Read(written);
            MoveTickets(tables, projects, current, links, addedTickets.Where(number => links.GetValueOrDefault(number) != saved.Number), saved);
            // 그사이 다른 마일스톤으로 옮긴 티켓은 빼지 않는다.
            MoveTickets(tables, projects, current, links, removedTickets.Where(number => links.GetValueOrDefault(number) == saved.Number), null);
            return saved;
        }

        // 고칠 마일스톤이다. 새로 만들 때는 null이다. 화면을 연 뒤 다른 곳에서 바뀌었거나 없어졌으면 저장하지 않는다.
        private static BoardMilestone ReadOriginalMilestone(BoardMilestones current, string[] originalValues)
        {
            if (originalValues.Length == 0)
            {
                return null;
            }
            var original = BoardMilestone.Read(originalValues);
            var registered = current.Find(original.Number);
            if (registered == null)
            {
                throw new IOException("다른 곳에서 삭제한 마일스톤입니다. 창을 닫고 F5로 새로 고친 뒤 확인하세요.");
            }
            if (registered.Values.SequenceEqual(originalValues) == false)
            {
                throw new IOException("마일스톤이 다른 곳에서 변경됐습니다. 창을 닫고 F5로 새로 고친 뒤 다시 바꾸세요.");
            }
            return registered;
        }

        // 티켓을 편집 창에서 저장할 때처럼 이력을 남긴다. 이력이 바뀌므로 그 티켓을 열어 둔 다른 화면이 옛 마일스톤으로 덮어쓰지도 못한다.
        private void MoveTickets(MilestoneTables tables, List<string[]> projects, BoardMilestones current, Dictionary<int, int> links, IEnumerable<int> numbers, BoardMilestone target)
        {
            foreach (var number in numbers.Distinct().Order().ToList())
            {
                var key = number.ToString(CultureInfo.InvariantCulture);
                var row = tables.Run($"SELECT {Columns} FROM {tables.Prefix}Tickets WHERE Number = @p0{tables.LockRows}", key).SingleOrDefault();
                if (row == null)
                {
                    if (target == null)
                    {
                        // DB에서 직접 지운 티켓의 연결이 남아 있다. 마일스톤을 지우지 못하게 막을 이유는 아니다.
                        LinkTicket(tables, number, null);
                        continue;
                    }
                    throw new IOException($"{new Ticket { Number = number }.Id} 티켓을 찾을 수 없습니다. 창을 닫고 F5로 새로 고치세요.");
                }
                var previous = ReadTicket(row);
                previous.Milestone = current.Find(links.GetValueOrDefault(number));
                var ticket = previous.Copy();
                ticket.Milestone = target;
                CheckMilestoneProject(ticket);
                ticket.ProjectDirectory = CheckProject(projects, ticket.ProjectName, row);
                ticket.History = AppendHistory(ticket, previous);
                CheckLength(ticket, BoardRows.GetValues(ticket), false);
                tables.Run($"UPDATE {tables.Prefix}Tickets SET History = @p0 WHERE Number = @p1", ticket.History, key);
                LinkTicket(tables, number, target);
            }
        }

        // 저장할 티켓의 마일스톤을 정한다. milestone이 null이면 바꾸지 않은 것이고, 비어 있으면 빼는 것이다. 마일스톤을 모르는 이전 앱의 요청에는 이 값이 없다.
        private static void ChooseMilestone(MilestoneTables tables, Ticket ticket, Ticket previous, string milestone)
        {
            var milestones = ReadMilestones(tables, milestone != null);
            ticket.Milestone = null;
            if (previous != null)
            {
                previous.Milestone = milestones.Find(ReadMilestoneNumber(tables, previous.Number));
                ticket.Milestone = previous.Milestone;
            }
            if (milestone == null)
            {
                return;
            }
            ticket.Milestone = null;
            if (milestone.Length == 0)
            {
                return;
            }
            ticket.Milestone = milestones.Find(int.Parse(milestone, CultureInfo.InvariantCulture));
            if (ticket.Milestone == null)
            {
                throw new IOException("고른 마일스톤이 삭제됐습니다. 다른 마일스톤을 고르려면 입력 내용을 복사한 뒤 편집을 닫고 F5로 새로 고치세요.");
            }
            CheckMilestoneProject(ticket);
        }

        private static void CheckMilestoneProject(Ticket ticket)
        {
            if (ticket.Milestone == null)
            {
                return;
            }
            if (ticket.Milestone.ProjectName != ticket.ProjectName)
            {
                throw new FormatException($"다른 프로젝트의 마일스톤에는 넣을 수 없습니다. 티켓은 '{ticket.ProjectName}', 마일스톤은 '{ticket.Milestone.ProjectName}' 프로젝트입니다.");
            }
        }

        private static void LinkTicket(MilestoneTables tables, int ticketNumber, BoardMilestone milestone)
        {
            if (tables.Exist == false)
            {
                // 마일스톤을 만든 적이 없으므로 뺄 연결도 없다.
                return;
            }
            var key = ticketNumber.ToString(CultureInfo.InvariantCulture);
            tables.Run($"DELETE FROM {tables.Prefix}MilestoneTickets WHERE TicketNumber = @p0", key);
            if (milestone != null)
            {
                tables.Run($"INSERT INTO {tables.Prefix}MilestoneTickets ({MilestoneLinkColumns}) VALUES (@p0, @p1)", key, milestone.Values[0]);
            }
        }

        // 저장할 때는 다른 서버가 그사이 지우지 못하게 행을 잠근다.
        private static BoardMilestones ReadMilestones(MilestoneTables tables, bool isLocked)
        {
            if (tables.Exist == false)
            {
                return BoardMilestones.Empty;
            }
            var sql = $"SELECT {MilestoneColumns} FROM {tables.Prefix}Milestones ORDER BY Number";
            if (isLocked == true)
            {
                sql += tables.LockRows;
            }
            return BoardMilestones.Read(tables.Run(sql).SelectMany(row => row).ToArray());
        }

        // 티켓이 들어 있는 마일스톤의 번호다. 없으면 0이다.
        private static int ReadMilestoneNumber(MilestoneTables tables, int ticketNumber)
        {
            if (tables.Exist == false)
            {
                return 0;
            }
            var row = tables.Run($"SELECT MilestoneNumber FROM {tables.Prefix}MilestoneTickets WHERE TicketNumber = @p0", ticketNumber.ToString(CultureInfo.InvariantCulture)).SingleOrDefault();
            if (row == null)
            {
                return 0;
            }
            return int.Parse(row[0], CultureInfo.InvariantCulture);
        }

        // 티켓 번호마다 들어 있는 마일스톤의 번호다.
        private static Dictionary<int, int> ReadMilestoneLinks(MilestoneTables tables, bool isLocked)
        {
            if (tables.Exist == false)
            {
                return new();
            }
            var sql = $"SELECT {MilestoneLinkColumns} FROM {tables.Prefix}MilestoneTickets";
            if (isLocked == true)
            {
                sql += tables.LockRows;
            }
            return tables.Run(sql).ToDictionary(row => int.Parse(row[0], CultureInfo.InvariantCulture), row => int.Parse(row[1], CultureInfo.InvariantCulture));
        }

        private static IEnumerable<string[]> MilestoneRows(BoardMilestones milestones)
        {
            return milestones.Items.Select(milestone => milestone.Values);
        }

        private static IEnumerable<string[]> MilestoneLinkRows(List<Ticket> tickets)
        {
            return tickets.Where(ticket => ticket.Milestone != null).OrderBy(ticket => ticket.Number).Select(ticket => new[] { ticket.Number.ToString(CultureInfo.InvariantCulture), ticket.Milestone.Values[0] });
        }
    }
}
