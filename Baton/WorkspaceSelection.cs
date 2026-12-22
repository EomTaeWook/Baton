using System.Security.Cryptography;
using System.Text;
using Avalonia.Platform.Storage;
using Baton.Core;
using Baton.Localization;

namespace Baton
{
    // 앱에서 고른 작업 폴더다. 앱의 실행 폴더마다 저장하며 앱을 다시 켜면 이 폴더를 연다.
    internal static class WorkspaceSelection
    {
        // 고른 폴더가 없거나 저장한 설정을 읽지 못하면 빈 문자열을 돌려준다. 읽지 못한 이유는 failure에 담는다.
        internal static string Load(out string failure)
        {
            failure = string.Empty;
            try
            {
                return Encoding.UTF8.GetString(ProtectedFile.Read(SettingsPath()) ?? []);
            }
            catch (CryptographicException)
            {
                failure = StringHelper.GetString("Board.FolderSettingsDamaged");
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                failure = exception.Message;
            }
            return string.Empty;
        }

        internal static void Save(string directory)
        {
            ProtectedFile.Write(SettingsPath(), Encoding.UTF8.GetBytes(directory));
        }

        // 고른 폴더가 없어졌는데 그대로 열면 그 자리에 빈 보드가 생긴다. 드라이브를 다시 연결하거나 다른 폴더를 고를 때까지 열지 않는다.
        internal static void ThrowIfMissing(string directory)
        {
            if (Directory.Exists(directory) == true)
            {
                return;
            }
            if (string.Equals(directory, Load(out _), StringComparison.OrdinalIgnoreCase) == true)
            {
                throw new IOException(StringHelper.Format("TeamServer.DirectoryMissing", directory));
            }
        }

        // 취소하면 빈 문자열을 돌려준다.
        internal static async Task<string> PickAsync(IStorageProvider storageProvider)
        {
            var folders = await storageProvider.OpenFolderPickerAsync(new() { Title = StringHelper.GetString("Board.ChooseDataFolder") });
            if (folders.Count == 0)
            {
                return string.Empty;
            }
            var directory = folders[0].TryGetLocalPath();
            if (string.IsNullOrWhiteSpace(directory) == true)
            {
                throw new InvalidOperationException(StringHelper.GetString("Board.LocalFolderRequired"));
            }
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        }

        private static string SettingsPath()
        {
            return ProtectedFile.PathFor(AppContext.BaseDirectory, "Workspaces", ".settings");
        }
    }
}
