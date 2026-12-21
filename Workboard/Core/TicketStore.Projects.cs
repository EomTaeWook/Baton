namespace Workboard.Core
{
    internal partial class TicketStore
    {
        private const string ProjectColumns = "Name, DirectoryPath";
        private const string LocalProjects = "SELECT Name, DirectoryPath FROM Projects";
        private const string ServerProjects = "SELECT Name, DirectoryPath FROM WorkboardProjects";
        private const string CreateProjects = "CREATE TABLE IF NOT EXISTS Projects (Name TEXT NOT NULL COLLATE NOCASE PRIMARY KEY, DirectoryPath TEXT NOT NULL COLLATE NOCASE UNIQUE)";

        internal void AddProject(BoardProject project)
        {
            project.Name = project.Name.Trim();
            if (project.Name.Length is 0 or > 128)
            {
                throw new FormatException("프로젝트 이름은 1~128자로 입력하세요.");
            }
            if (project.Name.Any(char.IsControl))
            {
                throw new FormatException("프로젝트 이름은 한 줄로 입력하세요.");
            }
            if (project.Name.IndexOfAny([':', '/', '\\']) >= 0)
            {
                throw new FormatException("프로젝트 이름에 경로 구분 기호를 사용할 수 없습니다.");
            }
            if (project.Name == "전체 프로젝트")
            {
                throw new FormatException("전체 보기와 구분할 수 있는 프로젝트 이름을 입력하세요.");
            }
            if (!Path.IsPathFullyQualified(project.DirectoryPath))
            {
                throw new FormatException("프로젝트 폴더의 전체 경로를 지정하세요.");
            }
            project.DirectoryPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(project.DirectoryPath));
            if (project.DirectoryPath.Length > 600)
            {
                throw new FormatException("프로젝트 폴더 경로는 600자까지 등록할 수 있습니다.");
            }
            if (!Directory.Exists(project.DirectoryPath))
            {
                throw new FormatException("프로젝트 폴더가 없거나 접근할 수 없습니다.");
            }
            using var writeLock = DatabaseSelection.LockForWrite(DirectoryPath);
            CheckSelection();
            if (Selection.IsMySql)
            {
                UseMySql(connection =>
                {
                    using var transaction = connection.BeginTransaction();
                    var rows = Query(transaction, ServerProjects + " FOR UPDATE");
                    CheckNewProject(rows, project);
                    InsertRow(transaction, "WorkboardProjects", ProjectColumns, [project.Name, project.DirectoryPath]);
                    transaction.Commit();
                });
                return;
            }
            WithDatabase(true, database =>
            {
                var rows = Execute(database, LocalProjects);
                CheckNewProject(rows, project);
                Execute(database, "INSERT INTO Projects (Name, DirectoryPath) VALUES (?, ?)", project.Name, project.DirectoryPath);
                if (rows.Count == 0)
                {
                    // 단일 프로젝트 SQLite 자료는 최초 등록과 같은 트랜잭션에서 귀속한다.
                    Execute(database, "UPDATE Tickets SET ProjectName = ? WHERE ProjectName = ''", project.Name);
                    Execute(database, "UPDATE TeamSchedules SET ProjectName = ? WHERE ProjectName = ''", project.Name);
                }
            });
        }

        private static void CheckNewProject(List<string[]> rows, BoardProject project)
        {
            foreach (var row in rows)
            {
                if (string.Equals(row[0], project.Name, StringComparison.OrdinalIgnoreCase))
                {
                    throw new FormatException("이미 등록된 프로젝트 이름입니다.");
                }
                if (string.Equals(row[1], project.DirectoryPath, StringComparison.OrdinalIgnoreCase))
                {
                    throw new FormatException($"이미 {row[0]}에 등록된 폴더입니다.");
                }
            }
        }

        private static string CheckProject(List<string[]> rows, string name, string[] originalValues)
        {
            if (originalValues.Length > 0)
            {
                if (originalValues[^1] != name)
                {
                    throw new FormatException("기존 티켓이나 일정의 프로젝트를 변경할 수 없습니다.");
                }
            }
            var project = rows.SingleOrDefault(row => row[0] == name);
            if (project == null)
            {
                throw new FormatException("등록된 프로젝트를 선택하세요.");
            }
            return project[1];
        }

        private static IEnumerable<string[]> ProjectRows(List<BoardProject> projects)
        {
            return projects.OrderBy(project => project.Name, StringComparer.Ordinal).Select(project => new[] { project.Name, project.DirectoryPath });
        }
    }
}
