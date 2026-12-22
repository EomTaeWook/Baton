using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Baton.Server.Internals;

namespace Baton.Mcp
{
    // Codex와 Claude Code가 창 없이 실행하는 STDIO MCP 서버다. 앱이 꺼져 있으면 보드 서버도 이 프로세스 안에서 켠다.
    internal static class McpServer
    {
        internal const string Option = "--mcp";
        private const string PreferredVersion = "2025-11-25";
        private static readonly TimeSpan ReplacementCheckInterval = TimeSpan.FromSeconds(2);
        private static DateTime _executableTime;

        internal static int Run(string[] arguments)
        {
            Console.InputEncoding = new UTF8Encoding(false);
            Console.OutputEncoding = new UTF8Encoding(false);
            if (arguments.Length != 1)
            {
                Console.Error.WriteLine($"사용법: Baton.exe {Option} <공용 Workspace 절대경로>");
                return 2;
            }
            if (Path.IsPathFullyQualified(arguments[0]) == false)
            {
                Console.Error.WriteLine("공용 Workspace 폴더를 절대경로로 지정하세요.");
                return 2;
            }
            if (Directory.Exists(arguments[0]) == false)
            {
                Console.Error.WriteLine($"공용 Workspace 폴더를 찾을 수 없습니다. {arguments[0]}");
                return 2;
            }

            _executableTime = File.GetLastWriteTimeUtc(Environment.ProcessPath);
            using (Timer replacementCheck = new(_ => StopReplacedServer(), null, ReplacementCheckInterval, ReplacementCheckInterval))
            using (TicketTools tools = new(arguments[0]))
            {
                HandleLines(tools);
            }
            // 다른 앱과 MCP가 이 프로세스의 서버에 접속해 있으면 접수한 저장을 마치고 끝낸다. 그쪽은 다음 요청 때 서버를 새로 켠다.
            LocalServer.StopAll();
            return 0;
        }

        // 앱이 업데이트하면 실행 파일이 새 파일로 바뀐다. 단일 파일 앱은 실행 중에도 이 파일에서 코드를 읽으므로 이 프로세스는 보드를 더 다룰 수 없다.
        private static bool IsReplaced => File.GetLastWriteTimeUtc(Environment.ProcessPath) != _executableTime;

        // 업데이트한 앱이 이전 버전의 서버에 접속하지 않고 새 서버를 켜게 한다.
        private static void StopReplacedServer()
        {
            if (IsReplaced == true)
            {
                LocalServer.StopAll();
            }
        }

        private static void HandleLines(TicketTools tools)
        {
            var version = PreferredVersion;
            while (Console.ReadLine() is string line)
            {
                var response = HandleLine(line, tools, ref version);
                if (response.Length > 0)
                {
                    Console.WriteLine(response);
                }
            }
        }

        private static string HandleLine(string line, TicketTools tools, ref string version)
        {
            JsonElement message;
            try
            {
                message = JsonSerializer.Deserialize<JsonElement>(line);
            }
            catch (JsonException)
            {
                return Error(default, -32700, "Parse error");
            }
            if (message.ValueKind != JsonValueKind.Array)
            {
                return HandleRequest(message, tools, ref version);
            }
            // 2025-03-26에서만 한 줄에 여러 요청을 묶을 수 있다.
            if (version != "2025-03-26")
            {
                return Error(default, -32600, "Invalid Request");
            }
            if (message.GetArrayLength() == 0)
            {
                return Error(default, -32600, "Invalid Request");
            }
            List<string> responses = new();
            foreach (var request in message.EnumerateArray())
            {
                var response = HandleRequest(request, tools, ref version);
                if (response.Length > 0)
                {
                    responses.Add(response);
                }
            }
            if (responses.Count == 0)
            {
                return string.Empty;
            }
            return "[" + string.Join(",", responses) + "]";
        }

        private static string HandleRequest(JsonElement request, TicketTools tools, ref string version)
        {
            if (request.ValueKind != JsonValueKind.Object)
            {
                return Error(default, -32600, "Invalid Request");
            }
            request.TryGetProperty("id", out var identifier);
            if (identifier.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.String or JsonValueKind.Number))
            {
                return Error(default, -32600, "Invalid request ID");
            }
            if (identifier.ValueKind == JsonValueKind.Number)
            {
                if (identifier.GetRawText().IndexOfAny(['.', 'e', 'E']) >= 0)
                {
                    return Error(default, -32600, "Expected an integer request ID");
                }
            }
            try
            {
                if (ReadString(request, "jsonrpc") != "2.0")
                {
                    return Error(identifier, -32600, "Invalid JSON-RPC version");
                }
                var method = ReadString(request, "method");
                if (method == null)
                {
                    return Error(identifier, -32600, "Missing or invalid method");
                }
                // notifications/initialized를 포함한 알림에는 응답하거나 도구를 실행하지 않는다.
                if (identifier.ValueKind == JsonValueKind.Undefined)
                {
                    return string.Empty;
                }
                request.TryGetProperty("params", out var parameters);
                if (parameters.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Object))
                {
                    return Error(identifier, -32602, "Expected an object for params");
                }
                switch (method)
                {
                    case "initialize":
                        var requested = ReadString(parameters, "protocolVersion");
                        if (string.IsNullOrEmpty(requested) == true)
                        {
                            return Error(identifier, -32602, "Missing or invalid protocolVersion");
                        }
                        version = PreferredVersion;
                        if (requested is "2024-11-05" or "2025-03-26" or "2025-06-18" or PreferredVersion)
                        {
                            version = requested;
                        }
                        JsonObject initialization = new()
                        {
                            ["protocolVersion"] = version,
                            ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
                            ["instructions"] = "list_projects로 등록명과 폴더를 확인하고 project에 대상 프로젝트의 등록명 또는 현재 작업 폴더의 절대경로를 지정하세요. list_tickets와 list_schedules에서 project를 생략하면 모든 프로젝트가 표시됩니다. 개별 조회와 변경에는 project가 필수입니다.",
                            ["serverInfo"] = new JsonObject { ["name"] = "baton", ["title"] = "바통", ["version"] = typeof(McpServer).Assembly.GetName().Version.ToString(3) }
                        };
                        return Reply(identifier, "result", initialization);
                    case "ping":
                        return Reply(identifier, "result", new JsonObject());
                    case "tools/list":
                        return Reply(identifier, "result", tools.ListTools());
                    case "tools/call":
                        if (parameters.ValueKind == JsonValueKind.Undefined)
                        {
                            return Error(identifier, -32602, "Missing tool parameters");
                        }
                        if (IsReplaced == true)
                        {
                            return Reply(identifier, "result", TicketTools.Text("바통이 업데이트되어 이 연결로는 티켓과 일정을 다룰 수 없습니다. 사용자에게 Codex 또는 Claude Code를 다시 시작하라고 안내하세요.", true));
                        }
                        return Reply(identifier, "result", tools.Call(parameters));
                    default:
                        return Error(identifier, -32601, "Method not found");
                }
            }
            catch (ArgumentException exception)
            {
                return Error(identifier, -32602, exception.Message);
            }
            catch (Exception)
            {
                return Error(identifier, -32603, "Internal error");
            }
        }

        private static string ReadString(JsonElement value, string name)
        {
            if (value.ValueKind != JsonValueKind.Object)
            {
                return null;
            }
            if (value.TryGetProperty(name, out var property) == false)
            {
                return null;
            }
            if (property.ValueKind != JsonValueKind.String)
            {
                return null;
            }
            return property.GetString();
        }

        private static string Error(JsonElement identifier, int code, string message)
        {
            return Reply(identifier, "error", new JsonObject { ["code"] = code, ["message"] = message });
        }

        private static string Reply(JsonElement identifier, string property, object body)
        {
            Dictionary<string, object> response = new()
            {
                ["jsonrpc"] = "2.0",
                ["id"] = null,
                [property] = body
            };
            if (identifier.ValueKind != JsonValueKind.Undefined)
            {
                response["id"] = identifier;
            }
            return JsonSerializer.Serialize(response);
        }
    }
}
