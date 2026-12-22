using Microsoft.Win32;

namespace Baton.TeamServer
{
    // 현재 Windows 계정으로 로그인할 때 이 실행 파일을 켜는 설정이다. 관리자 권한은 필요 없다.
    internal static class AutoStart
    {
        private const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

        internal static bool IsEnabled
        {
            get
            {
                using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
                return string.Equals(key?.GetValue(Program.InstanceName) as string, Command, StringComparison.OrdinalIgnoreCase);
            }
        }

        private static string Command => $"\"{Environment.ProcessPath}\" {Program.BackgroundOption}";

        internal static void Set(bool enabled)
        {
            using var key = Registry.CurrentUser.CreateSubKey(KeyPath);
            if (enabled == true)
            {
                key.SetValue(Program.InstanceName, Command);
                return;
            }
            key.DeleteValue(Program.InstanceName, false);
        }
    }
}
