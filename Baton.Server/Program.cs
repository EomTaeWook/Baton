using System.Globalization;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Baton.Core;
using Baton.Server.Internals;
using Baton.Server.Networks;

namespace Baton.Server
{
    internal static class Program
    {
        private static int Main(string[] arguments)
        {
            Console.OutputEncoding = new UTF8Encoding(false);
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
            if (ushort.TryParse(arguments[1], NumberStyles.None, CultureInfo.InvariantCulture, out var port) == false)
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
            if (PrepareDatabase(directory) == false)
            {
                return 1;
            }
            return Start(new() { DirectoryPath = directory, IsLocalOnly = false, Port = port });
        }

        private static bool PrepareDatabase(string directory)
        {
            try
            {
                if (BundledDatabase.Prepare(directory) == true)
                {
                    Console.WriteLine("서버와 함께 받은 MySQL에 저장하도록 설정했습니다.");
                }
                return true;
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine($"서버와 함께 받은 MySQL을 준비하지 못했습니다. {exception.Message}");
                return false;
            }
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
            Console.Error.WriteLine("바통 앱을 켜지 않는 PC나 리눅스에서 팀 서버를 실행하는 프로그램입니다.");
            Console.Error.WriteLine("바통 앱에는 서버가 들어 있습니다. 앱을 쓰는 PC에서는 앱의 설정에서 다른 PC의 접속을 허용하세요.");
            Console.Error.WriteLine();
            Console.Error.WriteLine("팀 서버 시작: dotnet Baton.Server.dll <작업 폴더 절대경로> <포트>");
            Console.Error.WriteLine($"저장할 DB 바꾸기: dotnet Baton.Server.dll <작업 폴더 절대경로> {DatabaseSetup.Option}");
            Console.Error.WriteLine($"예: dotnet Baton.Server.dll \"{DefaultWorkspace.DirectoryPath}\" {ConnectionSelection.DefaultPort}");
            return 2;
        }

        private static void Run(BoardServerOptions options)
        {
            using ManualResetEventSlim stopping = new();
            using var server = BoardServer.Start(options, null);
            // 서비스와 컨테이너는 SIGTERM으로 멈춘다. Ctrl+C와 같이 접수한 저장을 마치고 끝낸다.
            using var interrupt = PosixSignalRegistration.Create(PosixSignal.SIGINT, Stop);
            using var terminate = PosixSignalRegistration.Create(PosixSignal.SIGTERM, Stop);
            Console.WriteLine($"바통 서버를 시작했습니다. 작업 폴더 {options.DirectoryPath}");
            Console.WriteLine("앱의 설정에서 원격 서버를 고르고 아래 값을 입력하세요. 접속 키가 있으면 모든 티켓을 읽고 바꿀 수 있습니다.");
            Console.WriteLine();
            Console.WriteLine($"서버 주소: {DescribeAddress()}");
            Console.WriteLine($"포트: {options.Port}");
            Console.WriteLine("접속 키:");
            Console.WriteLine(server.TeamKey);
            Console.WriteLine();
            Console.WriteLine($"키를 바꾸려면 서버를 끄고 이 파일을 지운 뒤 다시 실행하세요. {ServerIdentity.PathFor(options.DirectoryPath)}");
            Console.WriteLine("Ctrl+C를 누르면 서버를 종료합니다.");
            ShowDatabase(server);
            stopping.Wait();
            Console.WriteLine("접수한 저장을 마치고 서버를 종료합니다.");

            void Stop(PosixSignalContext context)
            {
                context.Cancel = true;
                stopping.Set();
            }
        }

        private static string DescribeAddress()
        {
            // .NET 컨테이너 이미지가 지정하는 값이다. 컨테이너 안에서 찾은 주소로는 다른 PC에서 접속할 수 없다.
            if (Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER") == "true")
            {
                return "컨테이너를 실행하는 PC의 주소";
            }
            return string.Join(" 또는 ", BoardServer.FindAddresses());
        }

        // DB를 열지 못해도 서버는 켜 둔다. DB가 나중에 켜지거나 설정을 고치면 다시 시작하지 않아도 접속할 수 있다.
        private static void ShowDatabase(BoardServer server)
        {
            Console.WriteLine();
            try
            {
                var board = server.LoadBoardAsync().GetAwaiter().GetResult();
                Console.WriteLine($"저장할 DB: {board.State.DatabaseLabel} · 티켓 {board.Tickets.Count}건 · 팀 일정 {board.Schedules.Count}건");
                foreach (var warning in board.Warnings)
                {
                    Console.WriteLine($"확인 필요: {warning}");
                }
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine($"서버는 켜져 있지만 저장할 DB를 열지 못했습니다. {exception.Message}");
            }
        }
    }
}
