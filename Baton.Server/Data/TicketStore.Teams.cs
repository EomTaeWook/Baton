using Baton.Core;
using MySqlConnector;

namespace Baton.Server.Data
{
    // 보드에 등록한 팀과 멤버다. 티켓과 일정은 팀 이름을 그대로 담고 있으므로 이름을 바꿀 때 같은 트랜잭션에서 함께 고친다.
    internal partial class TicketStore
    {
        private const string TeamColumns = "Name, Members";
        private const string CreateTeams = "CREATE TABLE IF NOT EXISTS Teams (Name TEXT NOT NULL PRIMARY KEY, Members TEXT NOT NULL)";
        private const string MySqlTeamFields = "Name VARCHAR(40) PRIMARY KEY, Members LONGTEXT NOT NULL";
        // 앱의 팀 필터에서 쓰는 이름이다. 서버에는 화면 문구가 없으므로 String.xlsx의 Team.All, Team.None과 같은 값을 둔다.
        private static readonly string[] TeamFilterNames = ["모든 팀", "팀 미지정"];

        // originalValues가 비어 있으면 새로 만들고, values가 비어 있으면 지운다.
        // 아직 만들지 않고 티켓이나 일정에만 적혀 있던 이름으로 만들 때는 그 이름을 usedName으로 받는다. 멤버가 없는 팀의 원본과 섞이면 지운 팀이 다시 생긴다.
        internal TeamSnapshot SaveTeam(string[] values, string[] originalValues, string usedName)
        {
            if (values.Length + originalValues.Length == 0)
            {
                throw new FormatException("저장할 팀이 없습니다. 앱과 서버의 버전을 확인하세요.");
            }
            TeamSnapshot saved = null;
            using var writeLock = DatabaseSelection.LockForWrite(DirectoryPath);
            CheckSelection();
            if (Selection.IsMySql)
            {
                UseMySql(connection =>
                {
                    CreateMySqlTable(connection, "WorkboardTeams", MySqlTeamFields);
                    using var transaction = connection.BeginTransaction();
                    var current = ReadTeams(Query(transaction, $"SELECT {TeamColumns} FROM WorkboardTeams ORDER BY Name FOR UPDATE"));
                    var usedNames = ReadUsedNames(transaction);
                    var people = ReadPeople(transaction);
                    var original = ReadOriginalTeam(current, originalValues);
                    CheckUsedName(current, usedNames, usedName);
                    var previousName = original?.Name ?? usedName;
                    var team = ReadNewTeam(current, previousName, people, usedNames, values);
                    if (original != null)
                    {
                        Query(transaction, "DELETE FROM WorkboardTeams WHERE Name = @p0", original.Name);
                    }
                    if (team != null)
                    {
                        InsertRow(transaction, "WorkboardTeams", TeamColumns, team.Values);
                        foreach (var name in FindRenamed(team, previousName, usedNames))
                        {
                            Query(transaction, "UPDATE WorkboardTickets SET GroupName = @p1 WHERE GroupName = @p0", name, team.Name);
                            Query(transaction, "UPDATE WorkboardSchedules SET Team = @p1 WHERE Team = @p0", name, team.Name);
                        }
                    }
                    saved = new() { Teams = ReadTeams(transaction), People = people, UsedNames = ReadUsedNames(transaction).ToArray() };
                    CheckSaved(saved.Teams, team);
                    Commit(transaction);
                });
                return saved;
            }
            WithDatabase(true, database =>
            {
                Execute(database, CreateTeams);
                Execute(database, CreateSchedules);
                var current = ReadTeams(database);
                var usedNames = ReadUsedNames(database);
                var people = ReadPeople(database);
                var original = ReadOriginalTeam(current, originalValues);
                CheckUsedName(current, usedNames, usedName);
                var previousName = original?.Name ?? usedName;
                var team = ReadNewTeam(current, previousName, people, usedNames, values);
                if (original != null)
                {
                    Execute(database, "DELETE FROM Teams WHERE Name = ?", original.Name);
                }
                if (team != null)
                {
                    InsertTeam(database, team);
                    foreach (var name in FindRenamed(team, previousName, usedNames))
                    {
                        Execute(database, "UPDATE Tickets SET GroupName = ?2 WHERE GroupName = ?1", name, team.Name);
                        Execute(database, "UPDATE TeamSchedules SET Team = ?2 WHERE Team = ?1", name, team.Name);
                    }
                }
                saved = new() { Teams = ReadTeams(database), People = people, UsedNames = ReadUsedNames(database).ToArray() };
                CheckSaved(saved.Teams, team);
            });
            return saved;
        }

        // 고칠 팀이다. 새로 만들 때는 null이다. 화면을 연 뒤 다른 곳에서 바뀌었거나 없어졌으면 저장하지 않는다.
        private static BoardTeam ReadOriginalTeam(BoardTeams current, string[] originalValues)
        {
            if (originalValues.Length == 0)
            {
                return null;
            }
            var original = BoardTeam.Read(originalValues);
            var registered = current.Find(original.Name);
            if (registered == null)
            {
                throw new IOException("다른 곳에서 삭제했거나 이름을 바꾼 팀입니다. 설정을 닫고 F5로 새로 고친 뒤 확인하세요.");
            }
            if (registered.Values.SequenceEqual(original.Values) == false)
            {
                throw new IOException("팀이 다른 곳에서 변경됐습니다. 설정을 닫고 F5로 새로 고친 뒤 다시 바꾸세요.");
            }
            return registered;
        }

        // 티켓에만 적혀 있던 이름이 화면을 연 뒤에도 그대로인지 확인한다. 그사이 바뀐 이름으로 만들면 티켓이 없는 팀이 새로 생긴다.
        private static void CheckUsedName(BoardTeams current, List<string> usedNames, string usedName)
        {
            if (usedName.Length == 0)
            {
                return;
            }
            if (current.Find(usedName) != null)
            {
                throw new IOException("다른 곳에서 먼저 만든 팀입니다. 설정을 닫고 F5로 새로 고친 뒤 확인하세요.");
            }
            if (usedNames.Contains(usedName, StringComparer.OrdinalIgnoreCase) == false)
            {
                throw new IOException("티켓과 일정에 더는 없는 팀 이름입니다. 설정을 닫고 F5로 새로 고친 뒤 확인하세요.");
            }
        }

        // previousName은 고치기 전의 이름이다. 새로 만들 때는 비어 있다.
        private static BoardTeam ReadNewTeam(BoardTeams current, string previousName, BoardPeople people, List<string> usedNames, string[] values)
        {
            if (values.Length == 0)
            {
                return null;
            }
            var team = BoardTeam.Read(values);
            team.CheckName();
            if (TeamFilterNames.Contains(team.Name) == true)
            {
                throw new FormatException($"팀 필터의 '{team.Name}'과 같은 이름은 쓸 수 없습니다.");
            }
            var unknown = team.Members.FirstOrDefault(member => people.Items.Any(person => person.Id == member) == false);
            if (unknown != null)
            {
                throw new FormatException($"등록되지 않은 고유 아이디입니다. '@{unknown}'");
            }
            if (team.IsNamed(previousName) == true)
            {
                return team;
            }
            var registered = current.Find(team.Name);
            if (registered != null)
            {
                throw new FormatException($"이미 있는 팀 이름입니다. '{registered.Name}'");
            }
            if (previousName.Length > 0)
            {
                // 다른 팀의 티켓과 합쳐지면 어느 팀의 것이었는지 알 수 없어 되돌릴 수 없다.
                if (usedNames.Any(team.IsNamed) == true)
                {
                    throw new FormatException($"다른 티켓이나 일정에 이미 적힌 팀 이름입니다. 두 팀의 티켓이 섞이지 않게 다른 이름을 입력하세요. '{team.Name}'");
                }
            }
            return team;
        }

        // 새 이름으로 고칠 기존 이름이다. 대소문자만 다르게 적은 티켓도 같은 팀이므로 함께 고친다.
        private static IEnumerable<string> FindRenamed(BoardTeam team, string previousName, List<string> usedNames)
        {
            // 새로 만드는 팀이다. 팀 미지정인 티켓의 빈 이름을 고칠 이름으로 보면 안 된다.
            if (previousName.Length == 0)
            {
                return [];
            }
            if (previousName == team.Name)
            {
                return [];
            }
            return usedNames.Where(name => string.Equals(name, previousName, StringComparison.OrdinalIgnoreCase)).Where(name => name != team.Name);
        }

        private static List<string> ReadUsedNames(nint database)
        {
            return Execute(database, "SELECT GroupName FROM Tickets UNION SELECT Team FROM TeamSchedules").ConvertAll(row => row[0]);
        }

        private static List<string> ReadUsedNames(MySqlTransaction transaction)
        {
            return Query(transaction, "SELECT GroupName FROM WorkboardTickets UNION SELECT Team FROM WorkboardSchedules").ConvertAll(row => row[0]);
        }

        private static void CheckSaved(BoardTeams teams, BoardTeam team)
        {
            if (team == null)
            {
                return;
            }
            if (teams.Find(team.Name)?.Values.SequenceEqual(team.Values) != true)
            {
                throw new IOException("저장한 팀의 값이 달라 변경을 취소했습니다.");
            }
        }

        // 팀을 만든 적이 없는 DB에는 테이블이 없다. 처음 저장할 때 만든다.
        private static BoardTeams ReadTeams(nint database)
        {
            if (HasTable(database, "Teams") == false)
            {
                return BoardTeams.Empty;
            }
            return ReadTeams(Execute(database, $"SELECT {TeamColumns} FROM Teams ORDER BY Name"));
        }

        private static BoardTeams ReadTeams(MySqlTransaction transaction)
        {
            if (HasTable(transaction, "WorkboardTeams") == false)
            {
                return BoardTeams.Empty;
            }
            return ReadTeams(Query(transaction, $"SELECT {TeamColumns} FROM WorkboardTeams ORDER BY Name"));
        }

        private static BoardTeams ReadTeams(List<string[]> rows)
        {
            return BoardTeams.Read(rows.SelectMany(row => row).ToArray());
        }

        private static void InsertTeam(nint database, BoardTeam team)
        {
            Execute(database, $"INSERT INTO Teams ({TeamColumns}) VALUES (?, ?)", team.Values);
        }

        // DB마다 글자를 정렬하는 기준이 다를 수 있으므로 이관한 값을 비교할 때는 앱에서 정렬한다.
        private static IEnumerable<string[]> TeamRows(BoardTeams teams)
        {
            return teams.Items.OrderBy(team => team.Name, StringComparer.Ordinal).Select(team => team.Values);
        }
    }
}
