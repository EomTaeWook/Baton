using Baton.Core;
using MySqlConnector;
using System.Globalization;

namespace Baton.Server.Data
{
    // 보드 단계의 이름, 색, 순서다. 기본 단계를 쓰는 보드에는 행이 없다.
    internal partial class TicketStore
    {
        private const string StageColumns = "Status, Name, Color, Hidden";
        private const string CreateStages = "CREATE TABLE IF NOT EXISTS Stages (Status TEXT NOT NULL PRIMARY KEY, Name TEXT NOT NULL, Color TEXT NOT NULL, Hidden TEXT NOT NULL, Position INTEGER NOT NULL)";
        private const string MySqlStageFields = "Status VARCHAR(20) PRIMARY KEY, Name VARCHAR(20) NOT NULL, Color VARCHAR(7) NOT NULL, Hidden VARCHAR(1) NOT NULL, Position INT NOT NULL";
        private const string MySqlTableOptions = "ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin";
        // 앱의 상태 필터에서 전체 보기로 쓰는 이름이다. 서버에는 화면 문구가 없으므로 String.xlsx의 Filter.AllStages와 같은 값을 둔다.
        private const string FilterName = "모든 상태";

        internal void SaveStages(string[] values, string[] originalValues)
        {
            using var writeLock = DatabaseSelection.LockForWrite(DirectoryPath);
            CheckSelection();
            var stages = BoardStages.Read(values);
            RejectFilterName(stages);
            if (Selection.IsMySql)
            {
                SaveMySqlStages(stages, originalValues);
                return;
            }
            WithDatabase(true, database =>
            {
                CheckStages(ReadStages(database), originalValues);
                WriteStages(database, stages);
            });
        }

        // 앱을 거치지 않은 저장도 막는다. 이미 저장된 단계는 읽을 수 있어야 하므로 저장할 때만 확인한다.
        private static void RejectFilterName(BoardStages stages)
        {
            if (stages.Items.Any(stage => stage.Name == FilterName) == true)
            {
                throw new FormatException($"상태 필터의 '{FilterName}'와 같은 이름은 쓸 수 없습니다.");
            }
        }

        private static void CheckStages(BoardStages current, string[] originalValues)
        {
            if (current.Values.SequenceEqual(BoardStages.Read(originalValues).Values) == false)
            {
                throw new IOException("보드 단계가 다른 곳에서 변경됐습니다. 설정을 닫고 F5로 새로 고친 뒤 다시 바꾸세요.");
            }
        }

        // 이전 버전에서 만든 DB에는 테이블이 없다. 단계를 처음 저장할 때 만든다.
        private static BoardStages ReadStages(nint database)
        {
            if (HasTable(database, "Stages") == false)
            {
                return BoardStages.Default;
            }
            return ReadStages(Execute(database, $"SELECT {StageColumns} FROM Stages ORDER BY Position"));
        }

        private static BoardStages ReadStages(MySqlTransaction transaction)
        {
            if (HasTable(transaction, "WorkboardStages") == false)
            {
                return BoardStages.Default;
            }
            return ReadStages(Query(transaction, $"SELECT {StageColumns} FROM WorkboardStages ORDER BY Position"));
        }

        private static BoardStages ReadStages(List<string[]> rows)
        {
            return BoardStages.Read(rows.SelectMany(row => row).ToArray());
        }

        private static bool HasTable(nint database, string table)
        {
            return Execute(database, "SELECT name FROM sqlite_master WHERE type = 'table' AND name = ?", table).Count > 0;
        }

        // 서버 설정에 따라 테이블 이름을 소문자로 저장하는 MySQL이 있다.
        private static bool HasTable(MySqlTransaction transaction, string table)
        {
            return Query(transaction, "SELECT TABLE_NAME FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE() AND LOWER(TABLE_NAME) = LOWER(@p0)", table).Count > 0;
        }

        private static void WriteStages(nint database, BoardStages stages)
        {
            Execute(database, CreateStages);
            Execute(database, "DELETE FROM Stages");
            foreach (var row in StageRows(stages))
            {
                Execute(database, $"INSERT INTO Stages ({StageColumns}, Position) VALUES (?, ?, ?, ?, ?)", row);
            }
        }

        private void SaveMySqlStages(BoardStages stages, string[] originalValues)
        {
            UseMySql(connection =>
            {
                CreateMySqlTable(connection, "WorkboardStages", MySqlStageFields);
                using var transaction = connection.BeginTransaction();
                CheckStages(ReadStages(transaction), originalValues);
                Query(transaction, "DELETE FROM WorkboardStages");
                foreach (var row in StageRows(stages))
                {
                    InsertRow(transaction, "WorkboardStages", $"{StageColumns}, Position", row);
                }
                if (ReadStages(transaction).Values.SequenceEqual(stages.Values) == false)
                {
                    throw new IOException("저장한 보드 단계의 값이 달라 변경을 취소했습니다.");
                }
                Commit(transaction);
            });
        }

        // MySQL은 테이블을 만들 때 진행 중인 트랜잭션을 끝내므로 저장하기 전에 따로 만든다. 이미 있으면 만들 권한이 없어도 된다.
        private static void CreateMySqlTable(MySqlConnection connection, string table, string fields)
        {
            using (var transaction = connection.BeginTransaction())
            {
                if (HasTable(transaction, table) == true)
                {
                    return;
                }
            }
            using MySqlCommand command = new($"CREATE TABLE IF NOT EXISTS {table} ({fields}) {MySqlTableOptions}", connection);
            command.ExecuteNonQuery();
        }

        private static IEnumerable<string[]> StageRows(BoardStages stages)
        {
            if (stages.IsDefault == true)
            {
                return [];
            }
            return stages.Items.Select((stage, index) => (string[])[.. stage.Values, index.ToString(CultureInfo.InvariantCulture)]);
        }
    }
}
