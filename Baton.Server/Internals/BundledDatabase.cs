using Baton.Core;
using Baton.Server.Data;

namespace Baton.Server.Internals
{
    // docker-compose.yaml이 서버와 함께 받는 MySQL이다. 서버를 처음 켤 때 한 번만 이 DB로 바꾸고, 그 뒤에는 --database로 고른 DB를 쓴다.
    internal static class BundledDatabase
    {
        // MySQL의 소켓 파일과 암호 파일이 있는 폴더다. docker-compose.yaml이 지정한다.
        private const string FolderVariable = "BATON_MYSQL_FOLDER";
        // docker-compose.yaml의 MYSQL_DATABASE, MYSQL_USER와 같아야 한다.
        private const string Name = "baton";

        private static string Folder => Environment.GetEnvironmentVariable(FolderVariable) ?? string.Empty;

        internal static bool IsProvided => Folder.Length > 0;

        // 다른 DB를 쓰면 암호 파일이 없을 수 있으므로, 이 MySQL에 접속할 때만 부른다.
        internal static DatabaseSelection Load()
        {
            return Create(File.ReadAllText(Path.Combine(Folder, "password")).Trim());
        }

        // 이름표에는 암호를 뺀 연결 정보가 들어 있다.
        internal static bool IsSelected(DatabaseSelection selection)
        {
            if (IsProvided == false)
            {
                return false;
            }
            return selection.Label == Create(string.Empty).Label;
        }

        private static DatabaseSelection Create(string password)
        {
            return new(Path.Combine(Folder, "mysqld.sock"), 3306, Name, Name, password);
        }

        // 이번에 바꿨으면 true를 돌려준다.
        internal static bool Prepare(string directory)
        {
            if (IsProvided == false)
            {
                return false;
            }
            TicketStore current = new(directory);
            if (IsSelected(current.Selection) == true)
            {
                RefreshPassword(directory, current.Selection);
                return false;
            }
            if (current.Selection.IsMySql == true)
            {
                return false;
            }
            if (File.Exists(LocalChoicePath(directory)) == true)
            {
                return false;
            }
            current.SwitchToBundled(new(directory, Load()));
            return true;
        }

        // 다른 서버에서 백업한 설정을 가져오면 암호가 이 MySQL의 암호와 다르다.
        private static void RefreshPassword(string directory, DatabaseSelection saved)
        {
            var bundled = Load();
            if (saved.ConnectionString != bundled.ConnectionString)
            {
                bundled.Save(directory);
            }
        }

        // SQLite를 고르면 DB 설정 파일이 없어 처음 켠 서버와 구분되지 않는다. 다음에 켤 때 MySQL로 되돌리지 않도록 남긴다.
        internal static void KeepLocal(string directory)
        {
            ProtectedFile.Write(LocalChoicePath(directory), []);
        }

        private static string LocalChoicePath(string directory)
        {
            return ProtectedFile.PathFor(directory, "Databases", ".local");
        }
    }
}
