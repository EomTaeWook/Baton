using System.Security.Cryptography;
using System.Text.Json;

namespace Baton.Core
{
    // 앱과 MCP가 작업 폴더별로 공유하는 접속 모드다. 저장된 원격 주소가 없으면 로컬 서버를 사용한다.
    internal class ConnectionSelection
    {
        internal const int DefaultPort = 7070;

        internal bool IsRemote { get; }
        internal string Host { get; } = string.Empty;
        internal int Port { get; }
        internal string Key { get; } = string.Empty;
        internal string Label { get; } = "로컬 서버";

        internal ConnectionSelection()
        {
        }

        internal ConnectionSelection(string host, int port, string key)
        {
            if (Uri.CheckHostName(host) == UriHostNameType.Unknown)
            {
                throw new FormatException("서버 주소에 호스트 이름이나 IP 주소 한 개를 입력하세요.");
            }
            if (port is < 1 or > ushort.MaxValue)
            {
                throw new FormatException("포트는 1부터 65535까지 입력하세요.");
            }
            if (AccessKey.IsValid(key) == false)
            {
                throw new FormatException("접속 키가 올바르지 않습니다. 서버에 표시된 키 전체를 붙여 넣으세요.");
            }
            IsRemote = true;
            Host = host;
            Port = port;
            Key = key;
            Label = $"원격 서버 · {host}, 포트 {port}";
        }

        internal bool Matches(ConnectionSelection other)
        {
            return (IsRemote, Host, Port, Key) == (other.IsRemote, other.Host, other.Port, other.Key);
        }

        internal static ConnectionSelection Load(string directory)
        {
            try
            {
                var bytes = ProtectedFile.Read(SettingsPath(directory));
                if (bytes == null)
                {
                    return new();
                }
                var saved = JsonSerializer.Deserialize<ServerEndpoint>(bytes);
                if (saved == null)
                {
                    throw new JsonException();
                }
                return new(saved.Host, saved.Port, saved.Key);
            }
            catch (Exception exception) when (exception is CryptographicException or JsonException or FormatException)
            {
                throw new InvalidDataException("이 Windows 계정에서 저장된 서버 접속 설정을 열 수 없습니다. 바통의 설정에서 원격 서버 정보를 다시 입력하거나 로컬 서버를 선택하세요.");
            }
            catch (UnauthorizedAccessException)
            {
                throw new IOException("저장된 서버 접속 설정을 읽을 권한이 없습니다.");
            }
            catch (IOException exception)
            {
                throw new IOException("저장된 서버 접속 설정을 읽을 수 없습니다. 다른 프로그램이 파일을 쓰고 있을 수 있으니 잠시 뒤 다시 시도하세요.", exception);
            }
        }

        internal void Save(string directory)
        {
            var path = SettingsPath(directory);
            try
            {
                if (IsRemote == false)
                {
                    ProtectedFile.Delete(path);
                    return;
                }
                ProtectedFile.Write(path, JsonSerializer.SerializeToUtf8Bytes(new ServerEndpoint { Host = Host, Port = Port, Key = Key }));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or CryptographicException)
            {
                throw new IOException("현재 Windows 계정에 서버 접속 설정을 저장할 수 없습니다. 로컬 앱 데이터 폴더의 권한과 여유 공간을 확인하세요.");
            }
        }

        private static string SettingsPath(string directory)
        {
            return ProtectedFile.PathFor(directory, "Connections", ".bin");
        }
    }
}
