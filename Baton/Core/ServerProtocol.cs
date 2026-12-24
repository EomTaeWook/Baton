using System.Buffers.Binary;
using System.Text.Encodings.Web;
using System.Text.Json;
using Dignus.Collections;
using Dignus.Sockets;

namespace Baton.Core
{
    // 프레임은 4바이트 리틀 엔디언 길이와 UTF-8 JSON 본문으로 구성한다. 한 연결에서 요청 하나에 응답 하나를 순서대로 주고받는다.
    internal static class ServerProtocol
    {
        internal const int Version = 4;
        internal const int HeaderSize = sizeof(int);
        internal const int MaximumLength = 64 * 1024 * 1024;
        internal const int ConnectLength = 4096;
        internal const int AttachmentChunk = 4 * 1024 * 1024;
        private static readonly JsonSerializerOptions Options = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

        internal static byte[] CreateFrame<T>(T message)
        {
            var body = JsonSerializer.SerializeToUtf8Bytes(message, Options);
            if (body.Length > MaximumLength)
            {
                throw new InvalidDataException("한 번에 전달할 수 있는 크기를 넘었습니다. 티켓 본문의 길이를 확인하세요.");
            }
            var frame = new byte[HeaderSize + body.Length];
            BinaryPrimitives.WriteInt32LittleEndian(frame, body.Length);
            body.CopyTo(frame, HeaderSize);
            return frame;
        }

        // 메시지를 프레임 하나로 보낼 수 있는지 확인한다. 나중에 늘어날 크기는 reserved로 남긴다.
        internal static bool Fits<T>(T message, int reserved)
        {
            return JsonSerializer.SerializeToUtf8Bytes(message, Options).Length <= MaximumLength - reserved;
        }

        // 프레임 하나가 모두 도착했을 때만 본문을 돌려준다. 본문은 버퍼의 일부이므로 받은 자리에서 바로 읽는다.
        internal static bool TryTakeFrame(ArrayQueue<byte> buffer, int maximumLength, out ArraySegment<byte> body, out int frameLength)
        {
            body = default;
            frameLength = 0;
            if (buffer.TrySlice(out var header, HeaderSize) == false)
            {
                return false;
            }
            var length = BinaryPrimitives.ReadInt32LittleEndian(header);
            if (length <= 0)
            {
                throw new InvalidDataException("전달받은 자료의 형식이 올바르지 않습니다.");
            }
            if (length > maximumLength)
            {
                throw new InvalidDataException("전달받은 자료가 허용된 크기를 넘었습니다.");
            }
            if (buffer.TrySlice(out var frame, HeaderSize + length) == false)
            {
                return false;
            }
            body = frame.Slice(HeaderSize);
            frameLength = frame.Count;
            return true;
        }

        internal static T ReadMessage<T>(ReadOnlySpan<byte> body) where T : class
        {
            var message = JsonSerializer.Deserialize<T>(body, Options);
            if (message == null)
            {
                throw new InvalidDataException("전달받은 자료가 비어 있습니다.");
            }
            return message;
        }
    }

    // 값은 번호로 주고받는다. 이전 버전의 앱도 접속할 수 있게 새 요청은 맨 뒤에 더한다.
    internal enum ServerOperation
    {
        Connect,
        Status,
        LoadBoard,
        ReadAttachment,
        UploadAttachment,
        SaveTicket,
        SaveSchedule,
        DeleteSchedule,
        AddProject,
        Shutdown,
        SaveStages,
        SavePerson,
        SaveTeam,
        SaveMilestone
    }

    internal enum ServerError
    {
        None,
        Denied,
        Format,
        Data,
        Busy,
        Access,
        Other
    }

    internal class ServerRequest
    {
        public ServerOperation Operation { get; set; }
        public int Version { get; set; }
        public string Key { get; set; } = string.Empty;
        // 화면이나 MCP가 마지막으로 읽은 DB다. 그사이 서버의 DB가 바뀌었으면 저장하지 않는다.
        public string DatabaseLabel { get; set; } = string.Empty;
        public string[] Values { get; set; } = [];
        // 수정하기 전의 값이다. 티켓은 BoardRows.CreateSaveRequest가 이력을 해시로 바꿔 넣는다. 일정을 지울 때는 이 값만 보낸다.
        public string[] OriginalValues { get; set; } = [];
        public string Name { get; set; } = string.Empty;
        public string DirectoryPath { get; set; } = string.Empty;
        public long Offset { get; set; }
        public byte[] Content { get; set; } = [];
        public bool Completed { get; set; }
        // 등록할 아이디가 이미 적혀 있다는 안내에서 확인한 티켓 번호다.
        public string[] ConfirmedTickets { get; set; } = [];
        // 티켓을 넣을 마일스톤의 번호다. 비어 있으면 마일스톤에서 뺀다. 바꾸지 않았거나 마일스톤을 모르는 이전 버전의 앱이 보냈으면 null이고, 서버는 지금 마일스톤을 그대로 둔다.
        public string Milestone { get; set; }
        // 마일스톤을 저장할 때 함께 넣고 뺄 티켓의 번호다.
        public int[] AddedTickets { get; set; } = [];
        public int[] RemovedTickets { get; set; } = [];
    }

    internal class ServerResponse
    {
        public ServerError Error { get; set; }
        public string Message { get; set; } = string.Empty;
        public ServerState State { get; set; }
        public List<string[]> Tickets { get; set; } = new();
        public List<string[]> Schedules { get; set; } = new();
        public List<string[]> Projects { get; set; } = new();
        public string[] Stages { get; set; } = [];
        public string[] People { get; set; } = [];
        public string[] Teams { get; set; } = [];
        public string[] Milestones { get; set; } = [];
        // 티켓 번호마다 들어 있는 마일스톤의 번호다. 티켓의 값에 넣으면 이전 버전의 앱이 읽지 못한다.
        public Dictionary<int, int> TicketMilestones { get; set; } = new();
        public List<string> Warnings { get; set; } = new();
        public Dictionary<string, string> Digests { get; set; } = new();
        public string[] Values { get; set; } = [];
        public string DirectoryPath { get; set; } = string.Empty;
        public byte[] Content { get; set; } = [];
        public long Length { get; set; }
    }

    internal class ServerState
    {
        public string DirectoryPath { get; set; } = string.Empty;
        public string AttachmentsPath { get; set; } = string.Empty;
        public string DatabaseLabel { get; set; } = string.Empty;
        public bool IsMySql { get; set; }
        public string SettingsError { get; set; } = string.Empty;
        // 이전 버전의 서버는 이 값을 보내지 않는다. 티켓의 마일스톤을 받아도 무시하므로 저장하기 전에 확인한다.
        public bool SupportsMilestones { get; set; }
    }
}
