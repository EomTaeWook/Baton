using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Avalonia;

namespace Baton.TeamServer
{
    internal static class Program
    {
        // 로그인할 때 자동으로 켠 서버다. 문제가 없으면 창을 띄우지 않는다.
        internal const string BackgroundOption = "--background";

        // 같은 실행 폴더에서 다시 실행하면 새로 켜지 않고 이 이벤트로 실행 중인 창을 연다.
        internal static EventWaitHandle ShowRequest { get; private set; }

        // 실행 폴더마다 설정과 자동 시작을 따로 두기 위한 이름이다.
        internal static string InstanceName { get; } = CreateInstanceName();

        [STAThread]
        private static void Main(string[] arguments)
        {
            using EventWaitHandle showRequest = new(false, EventResetMode.AutoReset, @"Local\" + InstanceName, out var isFirst);
            if (isFirst == false)
            {
                if (arguments.Contains(BackgroundOption) == false)
                {
                    // 사용자가 방금 실행한 이 프로세스만 다른 창을 앞으로 가져올 수 있다. 그 권한을 넘긴다.
                    const int anyProcess = -1;
                    AllowSetForegroundWindow(anyProcess);
                    showRequest.Set();
                }
                return;
            }
            ShowRequest = showRequest;
            AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(arguments);
        }

        private static string CreateInstanceName()
        {
            var directory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(AppContext.BaseDirectory)).ToUpperInvariant();
            return "Baton.TeamServer." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(directory)))[..16];
        }

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AllowSetForegroundWindow(int processId);
    }
}
