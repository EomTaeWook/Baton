using System.Diagnostics;
using Baton.Core;

namespace Baton.Server.Internals
{
    // 같은 계정과 작업 폴더에서는 서버 하나만 실행한다. 원격 서버를 시작하면 실행 중인 로컬 전용 서버가 자리를 넘긴다.
    internal static class ServerOwnership
    {
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

        internal static FileStream Take(BoardServerOptions options)
        {
            var path = ProtectedFile.PathFor(options.DirectoryPath, "Servers", ".lock");
            // 이 파일을 연 서버만 자리를 잡을 수 있다. 원격 서버는 기다리는 동안 계속 열어 두어 로컬 서버가 먼저 이어받지 못하게 한다.
            // 원격 서버가 시작하지 못하고 끝나면 Windows가 파일을 닫으므로 로컬 서버가 다시 자리를 잡는다.
            var turnPath = ProtectedFile.PathFor(options.DirectoryPath, "Servers", ".turn");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var elapsed = Stopwatch.StartNew();
            ConnectionSelection stoppingServer = null;
            FileStream turn = null;
            try
            {
                while (true)
                {
                    turn ??= TryOpen(turnPath);
                    if (turn != null)
                    {
                        var ownership = TryOpen(path);
                        if (ownership != null)
                        {
                            return ownership;
                        }
                    }
                    if (elapsed.Elapsed > Timeout)
                    {
                        throw new IOException("이 작업 폴더의 서버가 이미 실행 중입니다.");
                    }
                    if (options.IsLocalOnly == true)
                    {
                        turn?.Dispose();
                        turn = null;
                    }
                    else if (turn != null)
                    {
                        stoppingServer = RequestShutdown(options.DirectoryPath, stoppingServer, elapsed);
                    }
                    Thread.Sleep(200);
                }
            }
            finally
            {
                turn?.Dispose();
            }
        }

        private static FileStream TryOpen(string path)
        {
            try
            {
                return new(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // 다른 서버가 열고 있거나 닫으면서 지우는 중이다.
                return null;
            }
        }

        // 종료 요청을 받아들인 서버를 돌려준다. 그 서버는 접수한 저장을 끝내고 멈추므로 다시 요청하지 않는다.
        private static ConnectionSelection RequestShutdown(string directory, ConnectionSelection stoppingServer, Stopwatch elapsed)
        {
            var endpoint = ServerEndpoint.Find(directory);
            if (endpoint == null)
            {
                return stoppingServer;
            }
            if (stoppingServer?.Matches(endpoint) == true)
            {
                return stoppingServer;
            }
            // 접속 위치를 읽는 데 걸린 시간도 전체 제한에 포함한다.
            var remaining = Timeout - elapsed.Elapsed;
            if (remaining <= TimeSpan.Zero)
            {
                return stoppingServer;
            }
            // 연결의 제한 시간은 응답이 조금씩 도착하면 늘어난다. 남은 시간이 지나면 요청이 끝나지 않아도 기다리지 않는다.
            var request = Task.Run(() => SendShutdown(directory, endpoint));
            if (Task.WaitAny([request], remaining) < 0)
            {
                return stoppingServer;
            }
            try
            {
                request.GetAwaiter().GetResult();
                return endpoint;
            }
            catch (ServerConnectionException exception) when (exception.InnerException != null)
            {
                // 응답보다 종료가 먼저 끝났거나 아직 시작 중인 서버다. 잠금이 풀렸는지 다시 확인한다.
                return stoppingServer;
            }
        }

        private static void SendShutdown(string directory, ConnectionSelection endpoint)
        {
            using ServerConnection connection = new(directory, endpoint);
            connection.Execute(new() { Operation = ServerOperation.Shutdown }, false);
        }
    }
}
