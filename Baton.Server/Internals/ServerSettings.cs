using System.Security.Cryptography;
using System.Text.Json;
using Baton.Core;

namespace Baton.Server.Internals
{
    // 앱의 실행 폴더마다 저장하는 팀 서버 설정이다. 앱을 다시 켤 때 같은 작업 폴더와 포트로 이어서 접속을 받는다.
    internal class ServerSettings
    {
        public string DirectoryPath { get; set; } = string.Empty;
        public int Port { get; set; } = ConnectionSelection.DefaultPort;
        // 사용자가 다른 PC의 접속을 끄면 false다.
        public bool IsEnabled { get; set; }

        // 저장한 설정이 없거나 열 수 없으면 접속을 받지 않는 기본값을 돌려준다.
        internal static ServerSettings Load()
        {
            try
            {
                var bytes = ProtectedFile.Read(SettingsPath());
                if (bytes == null)
                {
                    return new();
                }
                return JsonSerializer.Deserialize<ServerSettings>(bytes) ?? new();
            }
            catch (Exception exception) when (exception is CryptographicException or JsonException or IOException or UnauthorizedAccessException)
            {
                return new();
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
