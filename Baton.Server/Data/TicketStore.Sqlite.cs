using Baton.Core;
using System.Reflection;
using System.Runtime.InteropServices;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace Baton.Server.Data
{
    internal partial class TicketStore
    {
        private const string SQLiteLibrary = "BatonSqlite";
        private const int OpenReadWrite = 2;
        private const int OpenCreate = 4;
        private const int Row = 100;
        private const int Done = 101;

        static TicketStore()
        {
            NativeLibrary.SetDllImportResolver(typeof(TicketStore).Assembly, ResolveLibrary);
        }

        // 운영체제에 들어 있는 SQLite를 쓴다.
        private static nint ResolveLibrary(string name, Assembly assembly, DllImportSearchPath? searchPath)
        {
            if (name != SQLiteLibrary)
            {
                return 0;
            }
            if (OperatingSystem.IsWindows() == true)
            {
                return NativeLibrary.Load("winsqlite3.dll", assembly, searchPath);
            }
            if (NativeLibrary.TryLoad("libsqlite3.so.0", assembly, searchPath, out var library) == false)
            {
                throw new DllNotFoundException("서버 PC에 SQLite 라이브러리(libsqlite3.so.0)가 없습니다. Ubuntu와 Debian에서는 libsqlite3-0 패키지를 설치하세요.");
            }
            return library;
        }

        private void WithDatabase(bool writing, Action<nint> operation)
        {
            var path = Path.Combine(DirectoryPath, "tickets.sqlite3");
            var flags = OpenReadWrite;
            if (writing == false)
            {
                Directory.CreateDirectory(DirectoryPath);
                flags |= OpenCreate;
            }
            if (File.Exists(path) == true)
            {
                BoardRows.RejectLink(path);
            }
            else if (writing == true)
            {
                throw new IOException("작업 중이던 tickets.sqlite3 파일이 없습니다. 작업 폴더를 확인하세요.");
            }
            var result = sqlite3_open_v2(path, out var database, flags, 0);
            try
            {
                CheckResult(database, result);
                CheckResult(database, sqlite3_busy_timeout(database, 3000));
                var exclusive = writing;
                if (exclusive == false)
                {
                    exclusive = IsEmptyDatabase(database);
                }
                if (exclusive == false)
                {
                    exclusive = NeedsTicketMigration(database, out _);
                }
                if (exclusive == true)
                {
                    Execute(database, "BEGIN IMMEDIATE");
                    // 다른 창이 먼저 초기화를 마쳤을 수 있으므로 쓰기 잠금을 얻은 뒤 확인한다.
                    if (writing == false)
                    {
                        if (IsEmptyDatabase(database) == true)
                        {
                            Execute(database, CreateProjects);
                            CreateTickets(database);
                            Execute(database, CreateSchedules);
                        }
                        else if (NeedsTicketMigration(database, out var existingColumns) == true)
                        {
                            Execute(database, CreateProjects);
                            Execute(database, CreateSchedules);
                            var fields = Execute(database, "SELECT name FROM pragma_table_info('TeamSchedules')");
                            if (!fields.Any(row => row[0] == "ProjectName"))
                            {
                                Execute(database, "ALTER TABLE TeamSchedules ADD COLUMN ProjectName TEXT NOT NULL DEFAULT ''");
                            }
                            foreach (var column in TicketColumns.Skip(existingColumns))
                            {
                                Execute(database, $"ALTER TABLE Tickets ADD COLUMN {column} TEXT NOT NULL DEFAULT ''");
                            }
                        }
                    }
                }
                else
                {
                    Execute(database, "BEGIN");
                }
                operation(database);
                Execute(database, "COMMIT");
                MayBeCommitted = true;
            }
            finally
            {
                // 모든 문을 finalize한 뒤 연결을 닫으면 커밋하지 않은 트랜잭션은 롤백된다.
                sqlite3_close(database);
            }
        }

        private static bool IsEmptyDatabase(nint database)
        {
            return Execute(database, "SELECT name FROM sqlite_master WHERE type = 'table' LIMIT 1").Count == 0;
        }

        private static bool NeedsTicketMigration(nint database, out int existingColumns)
        {
            var columns = Execute(database, "SELECT name FROM pragma_table_info('Tickets') ORDER BY cid").Select(row => row[0]).ToArray();
            existingColumns = columns.Length;
            return string.Join(", ", columns) is OriginalColumns or ColumnsWithWorkNotes or ColumnsWithDates or ColumnsWithRoles;
        }

        private static List<string[]> Execute(nint database, string sql, params string[] parameters)
        {
            List<string[]> rows = new();
            CheckResult(database, sqlite3_prepare_v2(database, sql, -1, out var statement, 0));
            try
            {
                for (var index = 0; index < parameters.Length; index++)
                {
                    var value = parameters[index];
                    // SQLITE_TRANSIENT를 지정해 마샬링된 문자열을 호출 중에 복사한다.
                    CheckResult(database, sqlite3_bind_text16(statement, index + 1, value, checked(value.Length * sizeof(char)), -1));
                }
                var columnCount = sqlite3_column_count(statement);
                var result = sqlite3_step(statement);
                while (result == Row)
                {
                    var values = new string[columnCount];
                    for (var index = 0; index < columnCount; index++)
                    {
                        var text = sqlite3_column_text16(statement, index);
                        if (text == 0)
                        {
                            throw new InvalidDataException("SQLite에서 티켓 값을 읽을 수 없습니다.");
                        }
                        values[index] = Marshal.PtrToStringUni(text, sqlite3_column_bytes16(statement, index) / sizeof(char));
                    }
                    rows.Add(values);
                    result = sqlite3_step(statement);
                }
                if (result != Done)
                {
                    CheckResult(database, result);
                }
                return rows;
            }
            finally
            {
                sqlite3_finalize(statement);
            }
        }

        private static void CheckResult(nint database, int result)
        {
            if (result == 0)
            {
                return;
            }
            if (result is 5 or 6)
            {
                throw new IOException("다른 작업에서 티켓 DB를 사용 중입니다. 잠시 후 다시 시도하세요.");
            }
            if (result == 14)
            {
                throw new IOException("작업 폴더의 tickets.sqlite3 파일을 열거나 만들 수 없습니다. 서버를 실행하는 계정에 작업 폴더의 쓰기 권한이 있는지 확인하세요.");
            }
            if (database == 0)
            {
                throw new IOException($"티켓 DB를 열 수 없습니다. SQLite 오류 {result}");
            }
            throw new IOException($"티켓 DB 오류 {result} — {Marshal.PtrToStringUTF8(sqlite3_errmsg(database))}");
        }

        [DllImport(SQLiteLibrary, CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)] string filename, out nint database, int flags, nint virtualFileSystem);

        [DllImport(SQLiteLibrary, CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_close(nint database);

        [DllImport(SQLiteLibrary, CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_busy_timeout(nint database, int milliseconds);

        [DllImport(SQLiteLibrary, CallingConvention = CallingConvention.Cdecl)]
        private static extern nint sqlite3_errmsg(nint database);

        [DllImport(SQLiteLibrary, CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_prepare_v2(nint database, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, int byteCount, out nint statement, nint remaining);

        [DllImport(SQLiteLibrary, CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_bind_text16(nint statement, int position, [MarshalAs(UnmanagedType.LPWStr)] string value, int byteCount, nint destructor);

        [DllImport(SQLiteLibrary, CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_step(nint statement);

        [DllImport(SQLiteLibrary, CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_column_count(nint statement);

        [DllImport(SQLiteLibrary, CallingConvention = CallingConvention.Cdecl)]
        private static extern nint sqlite3_column_text16(nint statement, int index);

        [DllImport(SQLiteLibrary, CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_column_bytes16(nint statement, int index);

        [DllImport(SQLiteLibrary, CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_finalize(nint statement);
    }
}
