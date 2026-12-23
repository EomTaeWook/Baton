using System.Security.Cryptography;
using System.Text.Json;
using Baton.Core;

namespace Baton
{
    // 이 PC를 쓰는 사람이 누구인지와 내 것만 볼지 여부다. 로그인이 없으므로 이 Windows 계정에 작업 폴더별로 저장한다. 보드의 DB에는 넣지 않으며 MCP는 읽지 않는다.
    internal class ViewerSelection
    {
        // 보드에 등록한 사람은 "@아이디"이고, 등록하지 않은 사람은 담당자 칸에 적힌 이름이다.
        public string Name { get; set; } = string.Empty;
        public bool IsMineOnly { get; set; }
        public bool IsTurnOnly { get; set; }

        // 저장한 적이 없거나 읽지 못하면 이름을 고르지 않은 상태로 시작한다. 단추에 이름이 보이지 않으므로 다시 고르면 된다.
        internal static ViewerSelection Load(string directory)
        {
            try
            {
                var bytes = ProtectedFile.Read(SettingsPath(directory));
                if (bytes == null)
                {
                    return new();
                }
                var saved = JsonSerializer.Deserialize<ViewerSelection>(bytes);
                if (string.IsNullOrWhiteSpace(saved?.Name) == true)
                {
                    return new();
                }
                return saved;
            }
            catch (Exception exception) when (exception is CryptographicException or JsonException or IOException or UnauthorizedAccessException)
            {
                return new();
            }
        }

        internal void Save(string directory)
        {
            ProtectedFile.Write(SettingsPath(directory), JsonSerializer.SerializeToUtf8Bytes(this));
        }

        private static string SettingsPath(string directory)
        {
            return ProtectedFile.PathFor(directory, "Viewers", ".settings");
        }
    }
}
