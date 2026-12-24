using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Baton.Core
{
    // 앱과 MCP가 보드 자료를 읽고 저장하는 유일한 경로다. DB는 서버만 연다.
    internal class BoardClient : IDisposable
    {
        private readonly ServerConnection _server;
        private readonly Lock _queueLock = new();
        private Task _lastOperation = Task.CompletedTask;
        private bool _disposed;
        private ServerState _state = new();
        private string _attachments = string.Empty;
        private bool _supportsMilestones;

        internal string WorkspacePath { get; }
        internal ConnectionSelection Connection { get; }
        internal string DirectoryPath => _state.DirectoryPath;
        internal string DatabaseLabel => _state.DatabaseLabel;
        internal string Source => $"{WorkspacePath}\n{Connection.Label}\n{DirectoryPath}\n{DatabaseLabel}";
        internal string Label => Describe(_state);

        internal BoardClient(string directory, ConnectionSelection connection)
        {
            WorkspacePath = Path.GetFullPath(directory);
            Connection = connection;
            _server = new(WorkspacePath, connection);
            _state.DirectoryPath = WorkspacePath;
        }

        internal Task RunAsync(Action operation)
        {
            return RunAsync(() =>
            {
                operation();
                return true;
            });
        }

        // 화면 스레드를 막지 않고 접수한 순서대로 하나씩 처리한다.
        internal Task<T> RunAsync<T>(Func<T> operation)
        {
            lock (_queueLock)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                var task = _lastOperation.ContinueWith(_ => operation(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
                _lastOperation = task;
                return task;
            }
        }

        // 접수한 저장이 끝날 때까지 기다린 뒤 연결을 닫는다. 실패는 각 호출자에게 이미 전달된다.
        public void Dispose()
        {
            Task lastOperation;
            lock (_queueLock)
            {
                if (_disposed == true)
                {
                    return;
                }
                _disposed = true;
                lastOperation = _lastOperation;
            }
            Task.WhenAny(lastOperation).GetAwaiter().GetResult();
            _server.Dispose();
        }

        // 서버의 현재 상태만 읽는다. 저장 대상은 보드를 읽을 때만 바꿔야 이전 화면의 저장을 서버가 거부할 수 있다.
        internal ServerState ReadStatus()
        {
            return _server.Execute(new() { Operation = ServerOperation.Status }, true).State;
        }

        // DB는 서버가 정한다. 화면에는 종류만 표시하고 이름과 주소는 넣지 않는다.
        internal string Describe(ServerState state)
        {
            if (state.DatabaseLabel.Length == 0)
            {
                // 서버의 상태를 아직 받지 못해 DB 종류를 알 수 없다.
                return Connection.Label;
            }
            if (state.SettingsError.Length > 0)
            {
                // 서버가 DB 설정을 열지 못하면 상태에 기본값인 SQLite가 들어 있다. 실제 DB 종류는 알 수 없다.
                return Connection.Label;
            }
            if (state.IsMySql == false)
            {
                return $"{Connection.Label} · SQLite";
            }
            return $"{Connection.Label} · MySQL";
        }

        internal (List<Ticket> Tickets, List<TeamSchedule> Schedules, List<BoardProject> Projects, BoardStages Stages, BoardPeople People, BoardTeams Teams, BoardMilestones Milestones) LoadBoardData(List<string> errors)
        {
            // DB를 읽지 못해도 화면에 현재 저장소를 표시할 수 있도록 상태를 먼저 확인한다.
            ApplyState(ReadStatus());
            CheckRemoteSettings();
            var response = _server.Execute(new() { Operation = ServerOperation.LoadBoard }, true);
            ApplyState(response.State);
            errors.AddRange(response.Warnings);
            var projects = response.Projects.Select(row => new BoardProject { Name = row[0], DirectoryPath = row[1] }).OrderBy(project => project.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            var stages = BoardStages.Read(response.Stages);
            var people = BoardPeople.Read(response.People);
            var milestones = BoardMilestones.Read(response.Milestones);
            var tickets = response.Tickets.Select(row => BoardRows.ReadTicket(row, GetImagePath)).ToList();
            foreach (var ticket in tickets)
            {
                ticket.Stages = stages;
                ticket.People = people;
                ticket.Milestone = milestones.Find(response.TicketMilestones.GetValueOrDefault(ticket.Number));
                ticket.OriginalMilestone = ticket.Milestone;
                ticket.ProjectDirectory = projects.Find(project => project.Name == ticket.ProjectName)?.DirectoryPath ?? string.Empty;
                DownloadAttachments(ticket, response.Digests, true, errors);
            }
            return (tickets, response.Schedules.Select(BoardRows.ReadSchedule).ToList(), projects, stages, people, BoardTeams.Read(response.Teams), milestones);
        }

        internal void Save(Ticket ticket)
        {
            VerifyConnection();
            if (ticket.IsMilestoneChanged == true)
            {
                CheckMilestoneSupport();
            }
            var draft = ticket.Copy();
            draft.Before = UploadAttachments(ticket.Before);
            draft.After = UploadAttachments(ticket.After);
            var request = BoardRows.CreateSaveRequest(BoardRows.GetValues(draft), ticket.OriginalValues);
            if (ticket.IsMilestoneChanged == true)
            {
                request.Milestone = ticket.Milestone?.Values[0] ?? string.Empty;
            }
            var response = Write(request);
            var saved = ReadSaved(() => BoardRows.ReadTicket(response.Values, GetImagePath));
            ticket.ProjectDirectory = response.DirectoryPath;
            ticket.Number = saved.Number;
            // 이름으로 입력한 담당자를 서버가 고유 아이디로 바꿔 저장했을 수 있다.
            ticket.Planner = saved.Planner;
            ticket.Assignee = saved.Assignee;
            ticket.Reviewer = saved.Reviewer;
            ticket.Tester = saved.Tester;
            ticket.History = saved.History;
            ticket.Before = saved.Before;
            ticket.After = saved.After;
            ticket.OriginalValues = saved.OriginalValues;
            ticket.OriginalMilestone = ticket.Milestone;
            try
            {
                DownloadAttachments(ticket, response.Digests, false, new());
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // 티켓은 이미 저장됐다. 받지 못한 캡처는 다음 조회에서 다시 받는다.
            }
        }

        internal void SaveSchedule(TeamSchedule schedule)
        {
            VerifyConnection();
            var response = Write(new() { Operation = ServerOperation.SaveSchedule, Values = BoardRows.GetValues(schedule), OriginalValues = schedule.OriginalValues });
            var saved = ReadSaved(() => BoardRows.ReadSchedule(response.Values));
            schedule.Number = saved.Number;
            schedule.OriginalValues = saved.OriginalValues;
        }

        internal void DeleteSchedule(TeamSchedule schedule)
        {
            VerifyConnection();
            // 지울 일정의 번호와 프로젝트는 원본에 있다. 새 값까지 보내면 메모가 큰 일정은 요청의 한도를 넘어 지울 수 없다.
            Write(new() { Operation = ServerOperation.DeleteSchedule, OriginalValues = schedule.OriginalValues });
        }

        internal void AddProject(BoardProject project)
        {
            // 프로젝트 폴더는 등록하는 PC의 경로다. 원격 서버는 운영체제가 다를 수 있고 폴더도 열 수 없으므로 여기서 확인하고 다듬는다.
            if (Path.IsPathFullyQualified(project.DirectoryPath) == false)
            {
                throw new FormatException("프로젝트 폴더의 전체 경로를 지정하세요.");
            }
            project.DirectoryPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(project.DirectoryPath));
            if (Directory.Exists(project.DirectoryPath) == false)
            {
                throw new FormatException("프로젝트 폴더가 없거나 접근할 수 없습니다.");
            }
            VerifyConnection();
            Write(new() { Operation = ServerOperation.AddProject, Name = project.Name, DirectoryPath = project.DirectoryPath });
        }

        // original은 화면에 표시하던 설정이다. 그사이 다른 곳에서 바꿨으면 서버가 저장하지 않는다.
        internal void SaveStages(BoardStages stages, BoardStages original)
        {
            VerifyConnection();
            Write(new() { Operation = ServerOperation.SaveStages, Values = stages.Values, OriginalValues = original.Values });
        }

        // original이 있으면 그 사람의 이름을 바꾸고, 없으면 새로 등록한다. 이미 쓰는 아이디는 서버가 거부한다.
        // 등록하기 전부터 그 아이디로 적혀 있던 티켓이 confirmedTickets와 다르면 저장하지 않고 티켓 번호를 돌려준다. 저장했으면 비어 있다.
        internal string[] SavePerson(BoardPerson person, BoardPerson original, string[] confirmedTickets)
        {
            VerifyConnection();
            return Write(new() { Operation = ServerOperation.SavePerson, Values = person.Values, OriginalValues = original?.Values ?? [], ConfirmedTickets = confirmedTickets }).Values;
        }

        // original은 고칠 팀이고, 없으면 새로 만든다. 티켓에만 적혀 있던 이름으로 만들 때는 그 이름을 usedName에 넣는다. team이 없으면 지운다.
        // 이름을 바꾸면 서버가 그 팀의 티켓과 일정도 함께 고친다.
        internal TeamSnapshot SaveTeam(BoardTeam team, BoardTeam original, string usedName)
        {
            VerifyConnection();
            var response = Write(new() { Operation = ServerOperation.SaveTeam, Values = team?.Values ?? [], OriginalValues = original?.Values ?? [], Name = usedName });
            return ReadSaved(() => new TeamSnapshot { Teams = BoardTeams.Read(response.Teams), People = BoardPeople.Read(response.People), UsedNames = response.Values });
        }

        // original은 고칠 마일스톤이고, 없으면 새로 만든다. milestone이 없으면 지우고 null을 돌려준다.
        // 티켓은 넣거나 뺀 것의 번호만 보낸다. 전체를 보내면 그사이 다른 곳에서 넣은 티켓이 빠진다.
        internal BoardMilestone SaveMilestone(BoardMilestone milestone, BoardMilestone original, int[] addedTickets, int[] removedTickets)
        {
            VerifyConnection();
            CheckMilestoneSupport();
            var response = Write(new() { Operation = ServerOperation.SaveMilestone, Values = milestone?.Values ?? [], OriginalValues = original?.Values ?? [], AddedTickets = addedTickets, RemovedTickets = removedTickets });
            if (milestone == null)
            {
                return null;
            }
            return ReadSaved(() => BoardMilestone.Read(response.Values));
        }

        // 이전 버전의 서버는 티켓의 마일스톤을 말없이 버린다. 저장된 것처럼 보이지 않게 먼저 거부한다.
        private void CheckMilestoneSupport()
        {
            if (_supportsMilestones == true)
            {
                return;
            }
            if (Connection.IsRemote == true)
            {
                throw new FormatException("원격 서버가 마일스톤을 지원하지 않는 이전 버전입니다. 서버를 업데이트하세요.");
            }
            throw new FormatException("이전 버전의 바통이 이 폴더를 열고 있어 마일스톤을 저장할 수 없습니다. 이전 버전을 모두 끄고 F5로 새로 고치세요.");
        }

        // 유휴 상태에서 끊긴 연결을 저장 전에 찾아 다시 연결한다. 다시 연결한 서버는 버전이 다를 수 있다.
        private void VerifyConnection()
        {
            _supportsMilestones = ReadStatus().SupportsMilestones;
        }

        private ServerResponse Write(ServerRequest request)
        {
            request.DatabaseLabel = DatabaseLabel;
            return _server.Execute(request, false);
        }

        // 서버가 저장을 마쳤다고 응답한 뒤다. 응답에 빠진 값이 있어도 저장 실패로 알리지 않는다.
        private static T ReadSaved<T>(Func<T> read)
        {
            try
            {
                return read();
            }
            catch (Exception exception) when (exception is FormatException or OverflowException or JsonException)
            {
                throw new UnknownResultException(exception);
            }
        }

        // 서버의 오류 안내는 서버 PC에서 읽는 내용이다. 원격 모드에서는 서버 PC에서 고치라고 따로 안내한다.
        private void CheckRemoteSettings()
        {
            if (Connection.IsRemote == false)
            {
                return;
            }
            if (_state.SettingsError.Length > 0)
            {
                throw new InvalidDataException("원격 서버가 저장된 DB 설정을 열지 못했습니다. 서버 PC에서 DB를 다시 설정하세요.");
            }
        }

        private void ApplyState(ServerState state)
        {
            _state = state;
            _attachments = state.AttachmentsPath;
            if (Connection.IsRemote == true)
            {
                var identity = $"{Convert.ToHexString(AccessKey.ReadFingerprint(Connection.Key))}\n{state.DirectoryPath}\n{state.DatabaseLabel}";
                var folder = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
                _attachments = Path.Combine(DataFolder.DirectoryPath, "RemoteAttachments", folder);
            }
        }

        private string GetImagePath(string name)
        {
            BoardRows.ValidateImageName(name);
            return Path.Combine(_attachments, name);
        }

        // 로컬 서버의 첨부는 같은 PC의 파일을 그대로 연다. 원격 서버의 첨부만 이 PC로 내려받는다.
        private void DownloadAttachments(Ticket ticket, Dictionary<string, string> digests, bool removeMissing, List<string> errors)
        {
            if (Connection.IsRemote == false)
            {
                return;
            }
            foreach (var path in ticket.Before.Concat(ticket.After).Distinct())
            {
                var name = Path.GetFileName(path);
                if (digests.TryGetValue(name, out var digest) == false)
                {
                    // 조회에서는 서버에서 누락된 첨부다. 이전에 받은 파일이 남아 정상으로 보이지 않게 한다.
                    // 저장 응답에는 서버가 잠시 읽지 못한 첨부도 빠지므로 받은 파일을 그대로 둔다.
                    if (removeMissing == true)
                    {
                        if (File.Exists(path) == true)
                        {
                            File.Delete(path);
                        }
                    }
                    continue;
                }
                if (File.Exists(path) == true)
                {
                    if (ReadDigest(path) == digest)
                    {
                        continue;
                    }
                }
                try
                {
                    Download(name, path, digest);
                }
                catch (IOException exception) when (exception is not ServerConnectionException)
                {
                    errors.Add($"{ticket.Id} 첨부 파일을 내려받지 못했습니다. {name}");
                }
            }
        }

        private void Download(string name, string path, string digest)
        {
            Directory.CreateDirectory(_attachments);
            BoardRows.RejectLink(_attachments);
            var temporary = Path.Combine(_attachments, Path.GetRandomFileName());
            try
            {
                using (FileStream output = new(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    while (true)
                    {
                        var response = _server.Execute(new() { Operation = ServerOperation.ReadAttachment, Name = name, Offset = output.Length }, true);
                        output.Write(response.Content);
                        if (output.Length >= response.Length)
                        {
                            break;
                        }
                        if (response.Content.Length == 0)
                        {
                            throw new IOException($"첨부를 끝까지 받지 못했습니다. {name}");
                        }
                    }
                }
                if (ReadDigest(temporary) != digest)
                {
                    throw new IOException($"첨부의 내용이 서버와 다릅니다. {name}");
                }
                File.Move(temporary, path, true);
            }
            finally
            {
                File.Delete(temporary);
            }
        }

        // 서버에는 파일 이름만 전달한다. 새 캡처는 내용을 먼저 보내고 SHA-256으로 이름을 정한다.
        private List<string> UploadAttachments(List<string> sources)
        {
            List<string> names = new();
            foreach (var source in sources)
            {
                if (Path.IsPathFullyQualified(source) == false)
                {
                    throw new FormatException($"이미지의 절대 경로가 필요합니다. {source}");
                }
                var path = Path.GetFullPath(source);
                var name = Path.GetFileName(path);
                if (string.Equals(Path.GetDirectoryName(path), _attachments, StringComparison.OrdinalIgnoreCase) == false)
                {
                    name = Upload(path);
                }
                if (names.Contains(name) == false)
                {
                    names.Add(name);
                }
            }
            return names;
        }

        private string Upload(string path)
        {
            BoardRows.ValidateImage(path);
            BoardRows.RejectLink(path);
            using FileStream input = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            var digest = Convert.ToHexString(SHA256.HashData(input));
            var name = digest + Path.GetExtension(path).ToLowerInvariant().Replace(".jpeg", ".jpg");
            input.Position = 0;
            while (true)
            {
                var offset = input.Position;
                var content = new byte[Math.Min(ServerProtocol.AttachmentChunk, input.Length - offset)];
                input.ReadExactly(content);
                var completed = input.Position == input.Length;
                try
                {
                    Write(new() { Operation = ServerOperation.UploadAttachment, Name = name, Offset = offset, Content = content, Completed = completed });
                }
                catch (UnknownResultException exception)
                {
                    // 티켓은 첨부를 모두 보낸 뒤에 저장하므로 아직 저장되지 않았다.
                    throw new ServerConnectionException("첨부를 보내는 중 서버와 연결이 끊겼습니다. 다시 저장하세요.", exception);
                }
                if (completed == true)
                {
                    return name;
                }
            }
        }

        private static string ReadDigest(string path)
        {
            using var input = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(input));
        }
    }
}
