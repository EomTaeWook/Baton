using System.Globalization;
using Baton.Core;
using MySqlConnector;

namespace Baton.Server.Data
{
    // 보드에 등록한 사람의 고유 아이디와 이름이다. 티켓의 담당자 칸은 "@아이디"로 이 행을 가리킨다.
    internal partial class TicketStore
    {
        private const string PersonColumns = "Id, Name";
        private const string WorkerColumns = "Number, Planner, Assignee, Reviewer, Tester";
        private const string CreatePeople = "CREATE TABLE IF NOT EXISTS People (Id TEXT NOT NULL PRIMARY KEY, Name TEXT NOT NULL)";
        private const string MySqlPersonFields = "Id VARCHAR(20) PRIMARY KEY, Name VARCHAR(40) NOT NULL";

        // originalValues가 비어 있으면 새로 등록하고, 있으면 그 사람의 이름을 바꾼다.
        // 이미 그 아이디로 적혀 있던 티켓이 있으면 저장하지 않고 티켓 번호를 돌려준다. 다른 사람을 적은 티켓일 수 있으므로 등록하는 사람이 확인해야 저장한다.
        // confirmedTickets는 등록하는 사람이 확인한 티켓이다. 그사이 티켓이 달라졌으면 저장하지 않고 새 목록을 돌려준다.
        internal List<string> SavePerson(string[] values, string[] originalValues, string[] confirmedTickets)
        {
            List<string> claimed = new();
            using var writeLock = DatabaseSelection.LockForWrite(DirectoryPath);
            CheckSelection();
            var person = BoardPerson.Read(values);
            if (Selection.IsMySql)
            {
                UseMySql(connection =>
                {
                    CreateMySqlTable(connection, "WorkboardPeople", MySqlPersonFields);
                    using var transaction = connection.BeginTransaction();
                    var people = ReadPeople(transaction);
                    CheckPerson(people, person, originalValues);
                    // 확인한 뒤 고치기 전에 다른 곳에서 담당자를 바꾸지 못하게 잠근다.
                    var rows = Query(transaction, $"SELECT {WorkerColumns} FROM WorkboardTickets ORDER BY Number FOR UPDATE");
                    claimed = FindUnconfirmed(people, person, rows, confirmedTickets);
                    if (claimed.Count > 0)
                    {
                        return;
                    }
                    foreach (var row in LinkWorkers(people, person, rows))
                    {
                        Query(transaction, "UPDATE WorkboardTickets SET Planner = @p1, Assignee = @p2, Reviewer = @p3, Tester = @p4 WHERE Number = @p0", row);
                    }
                    if (originalValues.Length == 0)
                    {
                        InsertRow(transaction, "WorkboardPeople", PersonColumns, person.Values);
                    }
                    else
                    {
                        Query(transaction, "UPDATE WorkboardPeople SET Name = @p1 WHERE Id = @p0", person.Values);
                    }
                    Commit(transaction);
                });
                return claimed;
            }
            WithDatabase(true, database =>
            {
                var people = ReadPeople(database);
                CheckPerson(people, person, originalValues);
                var rows = Execute(database, $"SELECT {WorkerColumns} FROM Tickets ORDER BY Number");
                claimed = FindUnconfirmed(people, person, rows, confirmedTickets);
                if (claimed.Count > 0)
                {
                    return;
                }
                foreach (var row in LinkWorkers(people, person, rows))
                {
                    Execute(database, "UPDATE Tickets SET Planner = ?2, Assignee = ?3, Reviewer = ?4, Tester = ?5 WHERE Number = ?1", row);
                }
                Execute(database, CreatePeople);
                if (originalValues.Length == 0)
                {
                    InsertPerson(database, person);
                    return;
                }
                Execute(database, "UPDATE People SET Name = ?2 WHERE Id = ?1", person.Values);
            });
            return claimed;
        }

        // 저장하면 이 사람의 것이 되는 티켓이 확인한 목록과 다르면 돌려준다. 저장해도 되면 비어 있다.
        private static List<string> FindUnconfirmed(BoardPeople people, BoardPerson person, List<string[]> rows, string[] confirmedTickets)
        {
            var claimed = rows.Where(row => row.Skip(1).Any(worker => people.IsClaimedBy(person, worker))).Select(row => new Ticket { Number = int.Parse(row[0], CultureInfo.InvariantCulture) }.Id).ToList();
            if (claimed.SequenceEqual(confirmedTickets) == true)
            {
                return new();
            }
            return claimed;
        }

        // 이름과 함께 적힌 담당자를 "@아이디"로 통일한다. "이름 @아이디"로 두면 이름을 바꿀 때 이 사람의 티켓에서 빠진다. 바꿀 티켓만 돌려준다.
        private static List<string[]> LinkWorkers(BoardPeople people, BoardPerson person, List<string[]> rows)
        {
            var current = people.Items.FirstOrDefault(item => item.Id == person.Id);
            List<string[]> linked = new();
            foreach (var row in rows)
            {
                string[] values = [row[0], .. row.Skip(1).Select(Link)];
                if (values.SequenceEqual(row) == false)
                {
                    linked.Add(values);
                }
            }
            return linked;

            string Link(string worker)
            {
                if (person.IsWrittenAs(worker) == true)
                {
                    return person.Reference;
                }
                if (current?.IsWrittenAs(worker) == true)
                {
                    return person.Reference;
                }
                return worker;
            }
        }

        private static void CheckPerson(BoardPeople people, BoardPerson person, string[] originalValues)
        {
            var current = people.Items.FirstOrDefault(item => item.Id == person.Id);
            if (originalValues.Length == 0)
            {
                if (current != null)
                {
                    throw new FormatException($"이미 등록된 고유 아이디입니다. 다른 아이디를 입력하세요. {current.FullName}");
                }
                return;
            }
            if (originalValues[0] != person.Id)
            {
                throw new FormatException("등록한 고유 아이디는 바꿀 수 없습니다.");
            }
            if (current?.Values.SequenceEqual(originalValues) != true)
            {
                throw new IOException("등록한 이름이 다른 곳에서 변경됐습니다. 창을 닫고 F5로 새로 고친 뒤 다시 바꾸세요.");
            }
        }

        // 고치지 않은 담당자는 그대로 둔다. 이름만 적힌 기존 티켓은 먼저 등록한 동명이인의 것이 아닐 수 있다.
        private static void ResolveWorkers(Ticket ticket, Ticket previous, BoardPeople people)
        {
            previous ??= new();
            ticket.People = people;
            previous.People = people;
            ticket.Planner = Resolve(ticket.Planner, previous.Planner);
            ticket.Assignee = Resolve(ticket.Assignee, previous.Assignee);
            ticket.Reviewer = Resolve(ticket.Reviewer, previous.Reviewer);
            ticket.Tester = Resolve(ticket.Tester, previous.Tester);

            string Resolve(string worker, string saved)
            {
                if (worker == saved)
                {
                    return worker;
                }
                return people.Resolve(worker);
            }
        }

        // 아무도 등록하지 않은 DB에는 테이블이 없다. 처음 등록할 때 만든다.
        private static BoardPeople ReadPeople(nint database)
        {
            if (HasTable(database, "People") == false)
            {
                return BoardPeople.Empty;
            }
            return ReadPeople(Execute(database, $"SELECT {PersonColumns} FROM People ORDER BY Id"));
        }

        private static BoardPeople ReadPeople(MySqlTransaction transaction)
        {
            if (HasTable(transaction, "WorkboardPeople") == false)
            {
                return BoardPeople.Empty;
            }
            return ReadPeople(Query(transaction, $"SELECT {PersonColumns} FROM WorkboardPeople ORDER BY Id"));
        }

        private static BoardPeople ReadPeople(List<string[]> rows)
        {
            return BoardPeople.Read(rows.SelectMany(row => row).ToArray());
        }

        private static void InsertPerson(nint database, BoardPerson person)
        {
            Execute(database, $"INSERT INTO People ({PersonColumns}) VALUES (?, ?)", person.Values);
        }

        private static IEnumerable<string[]> PersonRows(BoardPeople people)
        {
            return people.Items.Select(person => person.Values);
        }
    }
}
