using Baton.Server.Networks;

namespace Baton.Server.Internals
{
    // 앱과 MCP가 자기 프로세스 안에서 켜는 로컬 전용 서버다. 같은 작업 폴더를 쓰는 다른 앱과 MCP도 먼저 켠 쪽의 서버에 접속한다.
    // 접속이 없으면 스스로 멈춘다. 프로세스를 끝내기 전에는 StopAll을 불러 접수한 저장을 마친다.
    internal class LocalServer
    {
        private static readonly TimeSpan IdleLimit = TimeSpan.FromMinutes(3);
        private static readonly Lock ServersLock = new();
        private static readonly Dictionary<string, LocalServer> Servers = new(StringComparer.OrdinalIgnoreCase);

        private readonly ManualResetEventSlim _stopping = new();
        private readonly Task _completion;
        private volatile bool _opened;

        private LocalServer(string directory)
        {
            _completion = Task.Factory.StartNew(() => Run(directory), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }

        // 서버가 멈추거나 시작하지 못하면 끝나는 작업을 돌려준다. 이 프로세스에서 이미 켰으면 새로 켜지 않는다.
        internal static Task Start(string directory)
        {
            lock (ServersLock)
            {
                if (Servers.TryGetValue(directory, out var server) == true)
                {
                    if (server._completion.IsCompleted == false)
                    {
                        return server._completion;
                    }
                }
                server = new(directory);
                Servers[directory] = server;
                return server._completion;
            }
        }

        internal static void StopAll()
        {
            List<LocalServer> servers;
            lock (ServersLock)
            {
                servers = Servers.Values.ToList();
            }
            foreach (var server in servers)
            {
                server._stopping.Set();
            }
            // 다른 서버가 끝나기를 기다리는 서버는 아직 받은 요청이 없으므로 기다리지 않는다.
            foreach (var server in servers.Where(server => server._opened == true))
            {
                Task.WhenAny(server._completion).GetAwaiter().GetResult();
            }
        }

        private void Run(string directory)
        {
            using var server = BoardServer.Start(new() { DirectoryPath = directory, IsLocalOnly = true, Port = 0 }, _stopping.Set);
            _opened = true;
            var lastUse = Environment.TickCount64;
            while (_stopping.Wait(TimeSpan.FromSeconds(5)) == false)
            {
                if (server.ConnectionCount > 0)
                {
                    lastUse = Environment.TickCount64;
                }
                if (Environment.TickCount64 - lastUse >= IdleLimit.TotalMilliseconds)
                {
                    return;
                }
            }
        }
    }
}
