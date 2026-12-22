using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Avalonia;
using Baton.Mcp;
using Baton.Server.Internals;
using Baton.Updates;

namespace Baton
{
    internal static class Program
    {
        // 로그인할 때 자동으로 켠 앱이다. 다른 PC의 접속만 받고, 문제가 없으면 창을 띄우지 않는다.
        internal const string BackgroundOption = "--background";

        // 같은 실행 폴더에서 다시 실행하면 새로 켜지 않고 이 이벤트로 실행 중인 창을 연다. 작업 폴더를 지정해 실행한 앱에서는 null이다.
        internal static EventWaitHandle ShowRequest { get; private set; }

        // 실행 폴더마다 자동 시작을 따로 두기 위한 이름이다.
        internal static string InstanceName { get; } = CreateInstanceName();

        [STAThread]
        private static int Main(string[] arguments)
        {
            if (arguments.FirstOrDefault() == McpServer.Option)
            {
                return McpServer.Run(arguments[1..]);
            }
            if (arguments.FirstOrDefault() == UpdateInstaller.InstallOption)
            {
                return UpdateInstaller.Install(arguments[1..]);
            }
            arguments = UpdateInstaller.Finish(arguments);
            var background = arguments.Contains(BackgroundOption);
            if (background == true)
            {
                // 접속 허용을 끈 뒤에 자동 시작 설정만 남았다. 받을 접속이 없으므로 켜지 않는다.
                if (ServerSettings.Load().IsEnabled == false)
                {
                    return 0;
                }
            }
            // 작업 폴더를 지정하면 이미 실행 중인 앱과 관계없이 따로 연다.
            if (arguments.Any(argument => argument != BackgroundOption) == true)
            {
                return Run(arguments);
            }
            using EventWaitHandle showRequest = new(false, EventResetMode.AutoReset, @"Local\" + InstanceName, out var isFirst);
            if (isFirst == false)
            {
                if (background == false)
                {
                    // 사용자가 방금 실행한 이 프로세스만 다른 창을 앞으로 가져올 수 있다. 그 권한을 넘긴다.
                    const int anyProcess = -1;
                    AllowSetForegroundWindow(anyProcess);
                    showRequest.Set();
                }
                return 0;
            }
            ShowRequest = showRequest;
            return Run(arguments);
        }

        private static int Run(string[] arguments)
        {
            var exitCode = AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(arguments);
            if (Application.Current is App { Update: not null } app)
            {
                UpdateInstaller.Start(app.Update, arguments);
            }
            return exitCode;
        }

        private static string CreateInstanceName()
        {
            var directory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(AppContext.BaseDirectory)).ToUpperInvariant();
            return "Baton." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(directory)))[..16];
        }

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AllowSetForegroundWindow(int processId);
    }
}
