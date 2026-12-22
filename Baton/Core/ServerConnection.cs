using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Authentication;

namespace Baton.Core
{
    internal class ServerConnectionException : IOException
    {
        internal ServerConnectionException(string message, Exception innerException = null) : base(message, innerException)
        {
        }
    }

    // 저장 요청을 보냈지만 반영됐는지 알 수 없다. 저장 실패로 안내하면 같은 내용을 다시 등록할 수 있어 구분한다.
    internal class UnknownResultException : ServerConnectionException
    {
        internal UnknownResultException(Exception innerException) : base("서버 응답을 받지 못해 처리 결과를 알 수 없습니다. 최신 내용을 다시 조회해 반영 여부를 확인하세요.", innerException)
        {
        }
    }

    // 동시에 호출하지 않는다. BoardClient가 요청 순서를 맞춘다.
    internal class ServerConnection : IDisposable
    {
        private const int ConnectTimeout = 5000;
        private const int ResponseTimeout = 120000;
        private const int MaximumStarts = 5;
        private static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(20);

        private readonly string _workspacePath;
        private readonly ConnectionSelection _selection;
        private ServerTlsClient _client;

        internal ServerConnection(string workspacePath, ConnectionSelection selection)
        {
            _workspacePath = workspacePath;
            _selection = selection;
        }

        // 저장 요청은 응답을 받지 못해도 다시 보내지 않는다. 이미 저장됐을 수 있기 때문이다.
        internal ServerResponse Execute(ServerRequest request, bool repeatable)
        {
            var retried = false;
            while (true)
            {
                if (_client == null)
                {
                    Connect();
                }
                ServerResponse response;
                try
                {
                    response = Exchange(request);
                }
                catch (Exception exception) when (IsConnectionFailure(exception))
                {
                    Disconnect();
                    if (repeatable == false)
                    {
                        throw new UnknownResultException(exception);
                    }
                    if (retried == true)
                    {
                        throw new ServerConnectionException("서버와 연결이 끊겼습니다. 서버 상태를 확인하고 다시 시도하세요.", exception);
                    }
                    retried = true;
                    continue;
                }
                ThrowIfFailed(response);
                return response;
            }
        }

        public void Dispose()
        {
            Disconnect();
        }

        private void Connect()
        {
            if (_selection.IsRemote == false)
            {
                ConnectLocal();
                return;
            }
            try
            {
                Open(_selection);
            }
            catch (AuthenticationException exception)
            {
                throw new ServerConnectionException("서버를 확인할 수 없습니다. 주소와 접속 키가 같은 서버의 것인지 확인하세요.", exception);
            }
            catch (Exception exception) when (IsConnectionFailure(exception))
            {
                throw new ServerConnectionException($"원격 서버에 연결할 수 없습니다. {_selection.Host}, 포트 {_selection.Port}의 서버 실행 상태와 방화벽을 확인하세요.", exception);
            }
        }

        private void ConnectLocal()
        {
            var elapsed = Stopwatch.StartNew();
            Exception failure = null;
            Process server = null;
            var starts = 0;
            try
            {
                while (elapsed.Elapsed < StartTimeout)
                {
                    var endpoint = ServerEndpoint.Find(_workspacePath);
                    if (endpoint != null)
                    {
                        try
                        {
                            Open(endpoint);
                            return;
                        }
                        catch (Exception exception) when (IsConnectionFailure(exception))
                        {
                            // 종료된 서버가 남긴 위치일 수 있다. 새 서버를 시작하고 다시 읽는다.
                            failure = exception;
                        }
                    }
                    if (IsRunning(server) == false)
                    {
                        if (starts == MaximumStarts)
                        {
                            break;
                        }
                        server?.Dispose();
                        server = StartLocalServer();
                        starts++;
                    }
                    Thread.Sleep(200);
                }
            }
            finally
            {
                server?.Dispose();
            }
            throw new ServerConnectionException("로컬 서버를 시작하지 못했습니다. 실행 파일 폴더의 Baton.Server.exe와 .NET 10 런타임을 확인하세요.", failure);
        }

        private static bool IsRunning(Process server)
        {
            if (server == null)
            {
                return false;
            }
            return server.HasExited == false;
        }

        private Process StartLocalServer()
        {
            var path = Path.Combine(AppContext.BaseDirectory, "Baton.Server.exe");
            if (File.Exists(path) == false)
            {
                throw new ServerConnectionException($"로컬 서버 실행 파일이 없습니다. {path}");
            }
            // 셸로 실행해 MCP의 표준 입출력 핸들이 서버에 상속되지 않게 한다. 상속되면 MCP가 끝나도 호출한 쪽의 파이프가 닫히지 않는다.
            ProcessStartInfo startInfo = new(path)
            {
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                WorkingDirectory = AppContext.BaseDirectory
            };
            startInfo.ArgumentList.Add(_workspacePath);
            startInfo.ArgumentList.Add("--local");
            try
            {
                var process = Process.Start(startInfo);
                if (process != null)
                {
                    return process;
                }
            }
            catch (System.ComponentModel.Win32Exception exception)
            {
                throw new ServerConnectionException($"로컬 서버를 실행할 수 없습니다. {exception.Message}", exception);
            }
            throw new ServerConnectionException("로컬 서버를 실행할 수 없습니다.");
        }

        // Dignus.Sockets는 IPv4 주소 하나에 연결한다. 호스트 이름에 주소가 여러 개면 차례로 시도한다.
        private void Open(ConnectionSelection target)
        {
            Exception failure = null;
            foreach (var address in FindAddresses(target.Host))
            {
                try
                {
                    Open(target, address);
                    return;
                }
                catch (AuthenticationException)
                {
                    // 인증서가 접속 키와 맞지 않는다. 다른 주소로 넘어가지 않고 알린다.
                    throw;
                }
                catch (Exception exception) when (IsConnectionFailure(exception))
                {
                    // 접속 키 거부는 ServerConnectionException이므로 여기서 잡지 않는다.
                    failure = exception;
                }
            }
            throw new IOException("서버의 IPv4 주소에 연결할 수 없습니다.", failure);
        }

        private static IPAddress[] FindAddresses(string host)
        {
            if (IPAddress.TryParse(host, out var address) == false)
            {
                using CancellationTokenSource cancellation = new(ConnectTimeout);
                return Dns.GetHostAddressesAsync(host, AddressFamily.InterNetwork, cancellation.Token).GetAwaiter().GetResult();
            }
            if (address.AddressFamily != AddressFamily.InterNetwork)
            {
                throw new ServerConnectionException("서버는 IPv4로만 연결할 수 있습니다. 서버 주소에 호스트 이름이나 IPv4 주소를 입력하세요.");
            }
            return [address];
        }

        private void Open(ConnectionSelection target, IPAddress address)
        {
            ServerTlsClient client = new(target, ConnectTimeout);
            try
            {
                client.Connect(address, target.Port, ConnectTimeout);
                _client = client;
                ThrowIfFailed(Exchange(new() { Operation = ServerOperation.Connect, Version = ServerProtocol.Version, Key = target.Key }));
            }
            catch (Exception)
            {
                _client = null;
                client.Close();
                throw;
            }
        }

        private ServerResponse Exchange(ServerRequest request)
        {
            var timeout = request.Operation switch
            {
                ServerOperation.Connect => ConnectTimeout,
                // DB 이관은 자료의 양에 따라 오래 걸린다. 연결이 끊기면 TCP keep-alive로 확인한다.
                ServerOperation.InspectDatabase or ServerOperation.SwitchDatabase => Timeout.Infinite,
                _ => ResponseTimeout
            };
            return _client.Exchange(request, timeout);
        }

        private void Disconnect()
        {
            _client?.Close();
            _client = null;
        }

        private static bool IsConnectionFailure(Exception exception)
        {
            if (exception is ServerConnectionException)
            {
                return false;
            }
            return exception is IOException or SocketException or AuthenticationException or TimeoutException or OperationCanceledException or ObjectDisposedException;
        }

        // 서버에서 발생한 오류를 원래 종류로 되돌려 앱과 MCP의 기존 안내를 유지한다.
        private static void ThrowIfFailed(ServerResponse response)
        {
            const int sharingViolation = unchecked((int)0x80070020);
            switch (response.Error)
            {
                case ServerError.None:
                    return;
                case ServerError.Denied:
                    throw new ServerConnectionException(response.Message);
                case ServerError.Format:
                    throw new FormatException(response.Message);
                case ServerError.Data:
                    throw new InvalidDataException(response.Message);
                case ServerError.Busy:
                    throw new IOException(response.Message, new IOException(response.Message, sharingViolation));
                case ServerError.Access:
                    throw new IOException(response.Message);
                default:
                    throw new InvalidOperationException(response.Message);
            }
        }
    }
}
