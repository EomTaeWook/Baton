using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Avalonia;
using Baton.Localization;
using Baton.Mcp;
using Baton.Server.Internals;
using Baton.Updates;

namespace Baton
{
    internal static class Program
    {
        // 로그인할 때 자동으로 켠 앱이다. 다른 PC의 접속만 받고, 문제가 없으면 창을 띄우지 않는다.
        internal const string BackgroundOption = "--background";
        // 창을 열지 못했다고 알리기 전에 기다리는 시간이다. 업데이트한 뒤에는 이전 앱이 늦게 끝날 수 있어 더 기다린다.
        private static readonly TimeSpan OpenLimit = TimeSpan.FromSeconds(15);
        private static readonly TimeSpan RestartLimit = TimeSpan.FromSeconds(40);
        private static readonly TimeSpan RequestInterval = TimeSpan.FromMilliseconds(200);

        // 같은 실행 폴더에서 다시 실행하면 새로 켜지 않고 이 이벤트로 실행 중인 창을 연다. 작업 폴더를 지정해 실행한 앱에서는 null이다.
        internal static EventWaitHandle ShowRequest { get; private set; }

        // 실행 폴더마다 자동 시작을 따로 두기 위한 이름이다.
        internal static string InstanceName { get; } = CreateInstanceName();

        // 창을 열라는 요청에 답하는 이벤트다. 관리자 권한으로 다시 실행한 프로세스가 만든 이벤트는 열 수 없으므로, 창을 연 앱이 끝날 때까지 열어 둔다.
        private static EventWaitHandle _showAnswer;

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
            using var showRequest = CreateShowRequest(background);
            if (showRequest == null)
            {
                return 0;
            }
            ShowRequest = showRequest;
            return Run(arguments);
        }

        private static int Run(string[] arguments)
        {
            return AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(arguments);
        }

        // 창을 연 뒤에 부른다.
        internal static void AnswerShowRequest()
        {
            _showAnswer.Set();
        }

        // 이 앱이 창을 열 차례면 이벤트를 돌려준다. 실행 중인 앱이 창을 열었거나 창을 열 수 없으면 null이다.
        private static EventWaitHandle CreateShowRequest(bool background)
        {
            try
            {
                return WaitForTurn(background);
            }
            catch (UnauthorizedAccessException)
            {
                // 관리자 권한으로 켠 바통이 만든 이벤트는 일반 권한으로 열 수 없다.
                if (background == false)
                {
                    WarnNotOpened("App.RunningElevated");
                }
                return null;
            }
        }

        private static EventWaitHandle WaitForTurn(bool background)
        {
            var limit = OpenLimit;
            if (UpdateInstaller.IsUpdated == true)
            {
                limit = RestartLimit;
            }
            _showAnswer = new(false, EventResetMode.AutoReset, @"Local\" + InstanceName + ".Shown");
            // 앞선 요청에 뒤늦게 답한 신호가 남아 있을 수 있다.
            _showAnswer.Reset();
            var waiting = Stopwatch.StartNew();
            while (waiting.Elapsed < limit)
            {
                EventWaitHandle showRequest = new(false, EventResetMode.AutoReset, @"Local\" + InstanceName, out var isFirst);
                if (isFirst == true)
                {
                    return showRequest;
                }
                // 계속 열어 두면 이전 앱이 끝나도 이벤트가 사라지지 않는다.
                using (showRequest)
                {
                    if (background == true)
                    {
                        return null;
                    }
                    // 사용자가 방금 실행한 이 프로세스만 다른 창을 앞으로 가져올 수 있다. 그 권한을 넘긴다.
                    const int anyProcess = -1;
                    AllowSetForegroundWindow(anyProcess);
                    showRequest.Set();
                }
                // 끝나는 중이거나 화면이 멈춘 앱은 답하지 않는다.
                if (_showAnswer.WaitOne(RequestInterval) == true)
                {
                    return null;
                }
            }
            WarnNotOpened("App.StillClosing");
            return null;
        }

        private static void WarnNotOpened(string reasonName)
        {
            UpdateInstaller.SkipNotice();
            DefinitionDataLoader.Load();
            var text = StringHelper.GetString(reasonName);
            if (UpdateInstaller.Failure.Length > 0)
            {
                text = StringHelper.Format("Update.Failed", UpdateInstaller.Failure) + Environment.NewLine + Environment.NewLine + text;
            }
            const uint warningIcon = 0x30;
            const uint foreground = 0x10000;
            const uint topmost = 0x40000;
            _ = MessageBoxW(0, text, StringHelper.GetString("App.Name"), warningIcon | foreground | topmost);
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

        [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int MessageBoxW(nint owner, string text, string caption, uint type);
    }
}
