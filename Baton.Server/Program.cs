using System.Diagnostics;
using System.Globalization;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Baton.Core;
using Baton.Server.Internals;

namespace Baton.Server
{
    internal static class Program
    {
        private const string LocalOption = "--local";
        private static readonly TimeSpan IdleLimit = TimeSpan.FromMinutes(3);

        private static int Main(string[] arguments)
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            if (arguments.Length == 0)
            {
                return ShowGuide();
            }
            if (arguments.Length != 2)
            {
                return ShowUsage();
            }
            if (Path.IsPathFullyQualified(arguments[0]) == false)
            {
                return ShowUsage();
            }
            var directory = Path.GetFullPath(arguments[0]);
            if (arguments[1] == DatabaseSetup.Option)
            {
                return SetUpDatabase(directory);
            }
            var localOnly = arguments[1] == LocalOption;
            ushort port = 0;
            if (localOnly == false)
            {
                if (ushort.TryParse(arguments[1], NumberStyles.None, CultureInfo.InvariantCulture, out port) == false)
                {
                    return ShowUsage();
                }
                if (port == 0)
                {
                    return ShowUsage();
                }
                if (Directory.Exists(directory) == false)
                {
                    Console.Error.WriteLine($"작업 폴더를 찾을 수 없습니다. {directory}");
                    return 2;
                }
            }
            return Start(new() { DirectoryPath = directory, IsLocalOnly = localOnly, Port = port });
        }

        // 더블클릭하면 프로그램이 끝나자마자 창이 닫힌다. 안내를 읽을 수 있게 Enter를 기다린다.
        private static int ShowGuide()
        {
            Console.Error.WriteLine("바통 앱과 MCP가 필요할 때 자동으로 켜는 로컬 서버입니다. 직접 실행하지 않아도 됩니다.");
            Console.Error.WriteLine("다른 PC와 같은 보드를 쓰려면 팀 서버 Baton.TeamServer.exe를 실행하세요.");
            Console.Error.WriteLine();
            var result = ShowUsage();
            if (Console.IsInputRedirected == false)
            {
                Console.Error.WriteLine();
                Console.Error.WriteLine("Enter를 누르면 창을 닫습니다.");
                Console.ReadLine();
            }
            return result;
        }

        private static int Start(BoardServerOptions options)
        {
            try
            {
                Run(options);
                return 0;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SocketException or CryptographicException)
            {
                Console.Error.WriteLine($"서버를 시작할 수 없습니다. {exception.Message}");
                return 1;
            }
        }

        private static int SetUpDatabase(string directory)
        {
            if (Directory.Exists(directory) == false)
            {
                Console.Error.WriteLine($"작업 폴더를 찾을 수 없습니다. {directory}");
                return 2;
            }
            try
            {
                Console.WriteLine($"작업 폴더: {directory}");
                DatabaseSetup.Run(directory);
                return 0;
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine($"DB를 바꾸지 않았습니다. {exception.Message}");
                return 1;
            }
        }

        private static int ShowUsage()
        {
            Console.Error.WriteLine("콘솔에서 팀 서버 시작: Baton.Server.exe <작업 폴더 절대경로> <포트>");
            Console.Error.WriteLine($"저장할 DB 바꾸기: Baton.Server.exe <작업 폴더 절대경로> {DatabaseSetup.Option}");
            Console.Error.WriteLine($"예: Baton.Server.exe \"D:\\QA\\Workspace\" {ConnectionSelection.DefaultPort}");
            return 2;
        }

        private static void Run(BoardServerOptions options)
        {
            using ManualResetEventSlim stopping = new();
            Action requestStop = null;
            if (options.IsLocalOnly == true)
            {
                requestStop = stopping.Set;
            }
            using var server = BoardServer.Start(options, requestStop);
            if (options.IsLocalOnly == true)
            {
                WaitUntilIdle(server, stopping);
                return;
            }
            WaitForInterrupt(options, server, stopping);
        }

        private static void WaitUntilIdle(BoardServer server, ManualResetEventSlim stopping)
        {
            var idle = Stopwatch.StartNew();
            while (stopping.Wait(TimeSpan.FromSeconds(5)) == false)
            {
                if (server.ConnectionCount > 0)
                {
                    idle.Restart();
                }
                if (idle.Elapsed >= IdleLimit)
                {
                    return;
                }
            }
        }

        private static void WaitForInterrupt(BoardServerOptions options, BoardServer server, ManualResetEventSlim stopping)
        {
            Console.CancelKeyPress += (_, arguments) =>
            {
                arguments.Cancel = true;
                stopping.Set();
            };
            Console.WriteLine($"바통 서버를 시작했습니다. 작업 폴더 {options.DirectoryPath}");
            Console.WriteLine("앱의 서버 선택에서 원격 서버를 고르고 아래 값을 입력하세요. 접속 키가 있으면 모든 티켓을 읽고 바꿀 수 있습니다.");
            Console.WriteLine();
            Console.WriteLine($"서버 주소: {string.Join(" 또는 ", BoardServer.FindAddresses())}");
            Console.WriteLine($"포트: {options.Port}");
            Console.WriteLine("접속 키:");
            Console.WriteLine(server.TeamKey);
            Console.WriteLine();
            Console.WriteLine($"키를 바꾸려면 서버를 끄고 이 파일을 지운 뒤 다시 실행하세요. {ServerIdentity.PathFor(options.DirectoryPath)}");
            Console.WriteLine("Ctrl+C를 누르면 서버를 종료합니다.");
            stopping.Wait();
        }
    }
}
