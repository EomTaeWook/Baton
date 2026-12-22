using Baton.Core;
using Baton.Server.Internals;
using System.Security.Cryptography;
using System.Text;
using MySqlConnector;

namespace Baton.Server.Data
{
    internal class DatabaseSelection
    {
        internal bool IsMySql { get; }
        internal string ConnectionString { get; } = string.Empty;
        internal string Label { get; } = "로컬 SQLite";

        internal DatabaseSelection()
        {
        }

        internal DatabaseSelection(string server, uint port, string database, string user, string password)
        {
            if (string.IsNullOrWhiteSpace(server) == true)
            {
                throw new FormatException("MySQL 서버 주소를 입력하세요.");
            }
            if (server.Contains(',') == true)
            {
                throw new FormatException("MySQL 서버 주소는 한 개만 입력하세요.");
            }
            // 리눅스에서는 같은 PC의 MySQL이 만든 소켓 파일의 경로도 쓸 수 있다.
            var isSocketFile = false;
            if (OperatingSystem.IsWindows() == false)
            {
                isSocketFile = server.StartsWith('/');
            }
            if (isSocketFile == false)
            {
                if (Uri.CheckHostName(server) == UriHostNameType.Unknown)
                {
                    throw new FormatException("서버 주소에 호스트 이름이나 IP 주소 한 개를 입력하세요.");
                }
            }
            if (port == 0)
            {
                throw new FormatException("포트는 1부터 65535까지 입력하세요.");
            }
            if (port > ushort.MaxValue)
            {
                throw new FormatException("포트는 1부터 65535까지 입력하세요.");
            }
            if (string.IsNullOrWhiteSpace(database) == true)
            {
                throw new FormatException("데이터베이스 이름을 입력하세요.");
            }
            if (database.Any(char.IsControl) == true)
            {
                throw new FormatException("데이터베이스 이름을 한 줄로 입력하세요.");
            }
            if (string.IsNullOrWhiteSpace(user) == true)
            {
                throw new FormatException("MySQL 사용자 이름을 입력하세요.");
            }
            if (user.Any(char.IsControl) == true)
            {
                throw new FormatException("사용자 이름을 한 줄로 입력하세요.");
            }
            var sslMode = MySqlSslMode.VerifyFull;
            if (server.ToLowerInvariant() is "127.0.0.1" or "localhost" or "::1")
            {
                sslMode = MySqlSslMode.Required;
            }
            var protocol = MySqlConnectionProtocol.Tcp;
            if (isSocketFile == true)
            {
                // 네트워크를 거치지 않으므로 인증서의 이름은 확인하지 않는다.
                sslMode = MySqlSslMode.Required;
                protocol = MySqlConnectionProtocol.UnixSocket;
            }
            try
            {
                MySqlConnectionStringBuilder settings = new()
                {
                    Server = server,
                    Port = port,
                    ConnectionProtocol = protocol,
                    Database = database,
                    UserID = user,
                    Password = password,
                    SslMode = sslMode,
                    ConnectionTimeout = 5,
                    PersistSecurityInfo = false,
                    AllowLoadLocalInfile = false
                };
                ConnectionString = settings.ConnectionString;
            }
            catch (ArgumentException)
            {
                throw new FormatException("MySQL 연결 정보에 사용할 수 없는 문자가 있습니다.");
            }
            IsMySql = true;
            Label = $"MySQL · {database} ({server}, 포트 {port})";
            if (isSocketFile == true)
            {
                Label = $"MySQL · {database} ({server})";
            }
        }

        internal static DatabaseSelection Load(string directory)
        {
            const string unreadable = "지금 계정에서 저장된 DB 설정을 열 수 없습니다. 바통 앱의 서버 선택이나 콘솔 서버의 --database로 DB를 다시 설정하세요.";
            byte[] bytes;
            try
            {
                bytes = ProtectedFile.Read(SettingsPath(directory));
            }
            catch (UnauthorizedAccessException)
            {
                throw new IOException("저장된 DB 설정을 읽을 권한이 없습니다.");
            }
            catch (CryptographicException)
            {
                throw new InvalidDataException(unreadable);
            }
            if (bytes == null)
            {
                return new();
            }

            try
            {
                try
                {
                    MySqlConnectionStringBuilder settings = new(Encoding.UTF8.GetString(bytes));
                    return new(settings.Server, settings.Port, settings.Database, settings.UserID, settings.Password);
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(bytes);
                }
            }
            catch (Exception)
            {
                throw new InvalidDataException(unreadable);
            }
        }

        internal void Save(string directory)
        {
            var path = SettingsPath(directory);
            try
            {
                if (IsMySql == false)
                {
                    ProtectedFile.Delete(path);
                    return;
                }

                var bytes = Encoding.UTF8.GetBytes(ConnectionString);
                try
                {
                    ProtectedFile.Write(path, bytes);
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(bytes);
                }
            }
            catch (Exception)
            {
                throw new IOException("지금 계정에 DB 설정을 저장할 수 없습니다. 앱 데이터 폴더의 권한과 여유 공간을 확인하세요.");
            }
        }

        // 다른 계정의 서버나 이전 버전의 앱이 같은 작업 폴더를 쓸 수 있다. 저장과 이관이 겹치지 않게 막는다.
        internal static FileStream LockForWrite(string directory)
        {
            try
            {
                return LockFile.Open(Path.Combine(directory, ".workboard.lock"));
            }
            catch (IOException exception) when (LockFile.IsHeld(exception) == true)
            {
                throw new IOException("다른 작업이 저장 또는 DB 전환 중입니다. 잠시 뒤 다시 시도하세요.", exception);
            }
        }

        private static string SettingsPath(string directory)
        {
            return ProtectedFile.PathFor(directory, "Databases", ".bin");
        }
    }
}
