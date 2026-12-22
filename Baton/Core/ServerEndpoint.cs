using System.Security.Cryptography;
using System.Text.Json;

namespace Baton.Core
{
    // 실행 중인 서버가 같은 Windows 계정의 앱과 MCP에 알리는 접속 위치다. 키는 서버를 시작할 때마다 바뀐다.
    internal class ServerEndpoint
    {
        internal const string Loopback = "127.0.0.1";

        public string Host { get; set; } = Loopback;
        public int Port { get; set; }
        public string Key { get; set; } = string.Empty;

        internal static ConnectionSelection Find(string directory)
        {
            try
            {
                var bytes = ProtectedFile.Read(EndpointPath(directory));
                if (bytes == null)
                {
                    return null;
                }
                var endpoint = JsonSerializer.Deserialize<ServerEndpoint>(bytes);
                if (endpoint == null)
                {
                    return null;
                }
                return new(Loopback, endpoint.Port, endpoint.Key);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or CryptographicException or JsonException or FormatException)
            {
                // 서버가 파일을 교체하는 순간이거나 이전 서버가 남긴 파일이다. 호출한 쪽에서 다시 확인한다.
                return null;
            }
        }

        internal static void Publish(string directory, int port, string key)
        {
            ProtectedFile.Write(EndpointPath(directory), JsonSerializer.SerializeToUtf8Bytes(new ServerEndpoint { Port = port, Key = key }));
        }

        internal static void Withdraw(string directory)
        {
            ProtectedFile.Delete(EndpointPath(directory));
        }

        private static string EndpointPath(string directory)
        {
            return ProtectedFile.PathFor(directory, "Servers", ".endpoint");
        }
    }
}
