using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using MySqlConnector;

namespace Workboard.Core
{
    internal class DatabaseSelection
    {
        private const uint ForbidUserInterface = 1;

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
            if (Uri.CheckHostName(server) == UriHostNameType.Unknown)
            {
                throw new FormatException("서버 주소에 호스트 이름이나 IP 주소 한 개를 입력하세요.");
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
            try
            {
                MySqlConnectionStringBuilder settings = new()
                {
                    Server = server,
                    Port = port,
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
        }

        internal static DatabaseSelection Load(string directory)
        {
            var path = SettingsPath(directory);
            byte[] encrypted;
            try
            {
                encrypted = File.ReadAllBytes(path);
            }
            catch (FileNotFoundException)
            {
                return new();
            }
            catch (DirectoryNotFoundException)
            {
                return new();
            }
            catch (UnauthorizedAccessException)
            {
                throw new IOException("저장된 DB 설정을 읽을 권한이 없습니다.");
            }

            try
            {
                var bytes = Transform(encrypted, path, false);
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
                throw new InvalidDataException("이 Windows 계정에서 저장된 DB 설정을 열 수 없습니다. 연결 정보를 다시 입력하거나 로컬 SQLite를 선택하세요.");
            }
        }

        internal void Save(string directory)
        {
            var path = SettingsPath(directory);
            try
            {
                if (IsMySql == false)
                {
                    File.Delete(path);
                    return;
                }

                var bytes = Encoding.UTF8.GetBytes(ConnectionString);
                byte[] encrypted;
                try
                {
                    encrypted = Transform(bytes, path, true);
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(bytes);
                }
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";
                try
                {
                    using (FileStream stream = new(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        stream.Write(encrypted);
                        stream.Flush(true);
                    }
                    File.Move(temporaryPath, path, true);
                }
                finally
                {
                    File.Delete(temporaryPath);
                }
            }
            catch (DirectoryNotFoundException) when (IsMySql == false)
            {
            }
            catch (Exception)
            {
                throw new IOException("현재 Windows 계정에 DB 설정을 저장할 수 없습니다. 로컬 앱 데이터 폴더의 권한과 여유 공간을 확인하세요.");
            }
        }

        // 앱과 MCP의 DbActor는 별도 프로세스에서 동작한다. 이관 중에는 같은 작업 폴더의 쓰기를 막는다.
        internal static FileStream LockForWrite(string directory)
        {
            var path = Path.Combine(directory, ".workboard.lock");
            try
            {
                return new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            }
            catch (IOException exception) when ((exception.HResult & 0xffff) is 32 or 33 or 80 or 183)
            {
                throw new IOException("다른 창이나 MCP가 저장 또는 DB 전환 중입니다. 잠시 뒤 다시 시도하세요.", exception);
            }
        }

        private static string SettingsPath(string directory)
        {
            var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrEmpty(root) == true)
            {
                throw new IOException("Windows 로컬 앱 데이터 폴더를 찾을 수 없습니다.");
            }
            var absolutePath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory)).ToUpperInvariant();
            var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(absolutePath)));
            return Path.Combine(root, "Workboard", "Databases", key + ".bin");
        }

        private static byte[] Transform(byte[] bytes, string path, bool protect)
        {
            var entropy = Encoding.UTF8.GetBytes(Path.GetFileNameWithoutExtension(path));
            var inputHandle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            GCHandle entropyHandle = default;
            DataBlob output = default;
            try
            {
                entropyHandle = GCHandle.Alloc(entropy, GCHandleType.Pinned);
                DataBlob input = new() { Length = bytes.Length, Data = inputHandle.AddrOfPinnedObject() };
                DataBlob context = new() { Length = entropy.Length, Data = entropyHandle.AddrOfPinnedObject() };
                bool success;
                if (protect == true)
                {
                    success = CryptProtectData(ref input, 0, ref context, 0, 0, ForbidUserInterface, out output);
                }
                else
                {
                    success = CryptUnprotectData(ref input, 0, ref context, 0, 0, ForbidUserInterface, out output);
                }
                if (success == false)
                {
                    throw new CryptographicException();
                }
                var result = new byte[output.Length];
                Marshal.Copy(output.Data, result, 0, output.Length);
                return result;
            }
            finally
            {
                inputHandle.Free();
                if (entropyHandle.IsAllocated == true)
                {
                    entropyHandle.Free();
                }
                if (output.Data != 0)
                {
                    if (protect == false)
                    {
                        Marshal.Copy(new byte[output.Length], 0, output.Data, output.Length);
                    }
                    LocalFree(output.Data);
                }
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DataBlob
        {
            internal int Length;
            internal nint Data;
        }

        [DllImport("crypt32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CryptProtectData(ref DataBlob input, nint description, ref DataBlob entropy, nint reserved, nint prompt, uint flags, out DataBlob output);

        [DllImport("crypt32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CryptUnprotectData(ref DataBlob input, nint description, ref DataBlob entropy, nint reserved, nint prompt, uint flags, out DataBlob output);

        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern nint LocalFree(nint memory);
    }
}
