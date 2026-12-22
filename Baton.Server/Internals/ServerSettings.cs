using System.Security.Cryptography;
using System.Text.Json;
using Baton.Core;

namespace Baton.Server.Internals
{
    // 팀 서버의 실행 폴더마다 저장하는 작업 폴더와 포트다. 폴더를 복사해 두면 한 PC에서 서버를 여러 개 설정할 수 있다.
    internal class ServerSettings
    {
        public string DirectoryPath { get; set; } = string.Empty;
        public int Port { get; set; }

        // 저장한 설정이 없거나 열 수 없으면 null을 돌려준다. 처음 설정할 때처럼 다시 입력받는다.
        internal static ServerSettings Load()
        {
            try
            {
                var bytes = ProtectedFile.Read(SettingsPath());
                if (bytes == null)
                {
                    return null;
                }
                return JsonSerializer.Deserialize<ServerSettings>(bytes);
            }
            catch (Exception exception) when (exception is CryptographicException or JsonException or IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }

        internal void Save()
        {
            ProtectedFile.Write(SettingsPath(), JsonSerializer.SerializeToUtf8Bytes(this));
        }

        private static string SettingsPath()
        {
            return ProtectedFile.PathFor(AppContext.BaseDirectory, "Servers", ".settings");
        }
    }
}
