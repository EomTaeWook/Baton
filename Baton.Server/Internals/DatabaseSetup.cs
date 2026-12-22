using System.Globalization;
using System.Text;
using Baton.Server.Data;
using MySqlConnector;

namespace Baton.Server.Internals
{
    // 저장할 DB는 서버를 실행하는 PC에서만 고른다. 앱에서는 서버 선택의 고급 설정에서, 콘솔 서버는 이 명령에서 바꾼다.
    // 같은 작업 폴더의 서버가 실행 중이어도 된다. 저장과 이관은 .workboard.lock으로 겹치지 않고, 이전 DB를 읽은 화면의 저장은 서버가 거부한다.
    internal static class DatabaseSetup
    {
        internal const string Option = "--database";

        internal static void Run(string directory)
        {
            var current = OpenCurrent(directory, out var settingsError);
            var bundled = BundledDatabase.Find();
            var saved = "1";
            if (current.Selection.IsMySql == true)
            {
                saved = "2";
                if (current.Selection.ConnectionString == bundled?.ConnectionString)
                {
                    saved = "3";
                }
            }
            if (settingsError.Length > 0)
            {
                saved = string.Empty;
                Console.WriteLine($"현재 DB: {settingsError}");
            }
            else
            {
                Console.WriteLine($"현재 DB: {current.Selection.Label}");
            }
            Console.WriteLine("1. 로컬 SQLite");
            Console.WriteLine("2. MySQL");
            if (bundled != null)
            {
                Console.WriteLine("3. 함께 받은 MySQL");
            }
            TicketStore target = new(directory, ReadSelection(current.Selection, bundled, saved));
            Console.WriteLine();
            Console.WriteLine($"{target.Selection.Label}에 연결해 자료를 바꾸지 않고 검사합니다.");
            if (settingsError.Length == 0)
            {
                if (target.Selection.ConnectionString == current.Selection.ConnectionString)
                {
                    Console.WriteLine(target.InspectTarget(true));
                    KeepLocal(target);
                    return;
                }
            }
            Console.WriteLine(target.InspectTarget(false));
            Console.WriteLine();
            Console.WriteLine("복사하는 동안에는 다른 PC에서도 원본 편집을 멈춰 주세요. 원본은 그대로 남습니다.");
            if (target.Selection.IsMySql == false)
            {
                Console.WriteLine("이 작업 폴더에 저장한 MySQL 연결 설정은 삭제합니다.");
            }
            if (Confirm("전환하려면 y를 입력하세요") == false)
            {
                Console.WriteLine("DB를 바꾸지 않았습니다.");
                return;
            }
            Console.WriteLine("전환하고 있습니다. 끝날 때까지 창을 닫지 마세요.");
            Switch(current, target);
            KeepLocal(target);
            Console.WriteLine($"{target.Selection.Label}로 바꿨습니다. 열려 있는 앱에서는 F5로 새로 고치세요.");
        }

        private static void KeepLocal(TicketStore selected)
        {
            if (selected.Selection.IsMySql == false)
            {
                BundledDatabase.KeepLocal(selected.DirectoryPath);
            }
        }

        // 저장된 연결 정보를 열 수 없어도 다른 DB를 골라 복구할 수 있게 한다.
        internal static TicketStore OpenCurrent(string directory, out string settingsError)
        {
            settingsError = string.Empty;
            try
            {
                return new(directory);
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException)
            {
                settingsError = exception.Message;
                return new(directory, new DatabaseSelection());
            }
        }

        private static DatabaseSelection ReadSelection(DatabaseSelection current, DatabaseSelection bundled, string savedChoice)
        {
            var choice = Ask("저장할 DB의 번호", savedChoice);
            if (choice == "1")
            {
                return new();
            }
            if (choice == "3")
            {
                if (bundled != null)
                {
                    return bundled;
                }
            }
            if (choice != "2")
            {
                throw new FormatException("표시된 번호를 입력하세요.");
            }
            MySqlConnectionStringBuilder saved = new() { Port = 3306 };
            if (savedChoice == "2")
            {
                saved = new(current.ConnectionString);
            }
            var server = Ask("서버 주소", saved.Server);
            if (uint.TryParse(Ask("포트", saved.Port.ToString(CultureInfo.InvariantCulture)), NumberStyles.None, CultureInfo.InvariantCulture, out var port) == false)
            {
                throw new FormatException("포트를 숫자로 입력하세요.");
            }
            var database = Ask("데이터베이스 이름", saved.Database);
            var user = Ask("사용자", saved.UserID);
            // 저장된 암호는 같은 서버의 같은 계정에만 다시 쓴다.
            if ((server, port, database, user) == (saved.Server, saved.Port, saved.Database, saved.UserID))
            {
                if (Confirm("저장된 암호를 쓰려면 y를 입력하세요") == true)
                {
                    return new(server, port, database, user, saved.Password);
                }
            }
            return new(server, port, database, user, AskPassword("암호"));
        }

        // 이관 도중 끝나면 MySQL에 임시 테이블이 남는다. 전환하는 동안에는 Ctrl+C를 받지 않는다.
        private static void Switch(TicketStore current, TicketStore target)
        {
            ConsoleCancelEventHandler ignore = (_, arguments) => arguments.Cancel = true;
            Console.CancelKeyPress += ignore;
            try
            {
                current.SwitchTo(target);
            }
            finally
            {
                Console.CancelKeyPress -= ignore;
            }
        }

        private static bool Confirm(string label)
        {
            return string.Equals(Ask(label), "y", StringComparison.OrdinalIgnoreCase);
        }

        private static string Ask(string label, string saved = "")
        {
            if (saved.Length > 0)
            {
                label = $"{label} [{saved}]";
            }
            Console.Write($"{label}: ");
            var answer = Console.ReadLine();
            if (answer == null)
            {
                throw new EndOfStreamException("입력이 끝나 설정을 마치지 못했습니다.");
            }
            answer = answer.Trim();
            if (answer.Length == 0)
            {
                return saved;
            }
            return answer;
        }

        private static string AskPassword(string label)
        {
            Console.Write($"{label}: ");
            if (Console.IsInputRedirected == true)
            {
                return Console.ReadLine() ?? string.Empty;
            }
            StringBuilder password = new();
            while (true)
            {
                var key = Console.ReadKey(true);
                if (key.Key == ConsoleKey.Enter)
                {
                    Console.WriteLine();
                    return password.ToString();
                }
                if (key.Key == ConsoleKey.Backspace)
                {
                    password.Length = Math.Max(0, password.Length - 1);
                    continue;
                }
                if (char.IsControl(key.KeyChar) == false)
                {
                    password.Append(key.KeyChar);
                }
            }
        }
    }
}
