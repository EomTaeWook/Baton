using System.Security.Cryptography;
using Baton.Core;
using Baton.Server.Data;
using Baton.Server.Enums;
using MySqlConnector;

namespace Baton.Server.Services
{
    // 저장을 마쳤을 수 있는 시점에 예외가 났다. 저장 실패로 알리면 같은 내용을 다시 등록할 수 있어 구분한다.
    internal class UnconfirmedSaveException : Exception
    {
        internal UnconfirmedSaveException(Exception innerException) : base(innerException.Message, innerException)
        {
        }
    }

    // 모든 저장과 DB 전환은 쓰기 액터 하나에서 접수한 순서대로 처리한다. 여러 클라이언트가 동시에 저장해도 서로 잠금 오류를 내지 않는다.
    internal class BoardService
    {
        private readonly string _directory;
        private readonly DbActor _writeActor;
        private readonly DbActor _readActor;
        private readonly Dictionary<string, (long Length, DateTime Modified, string Digest)> _digests = new(StringComparer.OrdinalIgnoreCase);

        internal BoardService(string directory, DbActor writeActor, DbActor readActor)
        {
            _directory = directory;
            _writeActor = writeActor;
            _readActor = readActor;
        }

        internal Task<ServerResponse> ReadStatusAsync(AccessRole role)
        {
            return _readActor.ExecuteAsync(() => new ServerResponse { State = ReadState(role) });
        }

        internal Task<ServerResponse> LoadBoardAsync(AccessRole role)
        {
            return _readActor.ExecuteAsync(() => LoadBoard(role));
        }

        internal Task<ServerResponse> ReadAttachmentAsync(ServerRequest request)
        {
            return _readActor.ExecuteAsync(() => ReadAttachment(request));
        }

        internal Task<ServerResponse> UploadAttachmentAsync(ServerRequest request, AttachmentUpload upload)
        {
            return _writeActor.ExecuteAsync(() =>
            {
                upload.Receive(OpenForWrite(request), request);
                return new ServerResponse();
            });
        }

        internal Task<ServerResponse> SaveTicketAsync(ServerRequest request, AccessRole role)
        {
            return SaveAsync(request, store => SaveTicket(store, request, role));
        }

        internal Task<ServerResponse> SaveScheduleAsync(ServerRequest request)
        {
            return SaveAsync(request, store =>
            {
                var schedule = ReadSchedule(request);
                store.SaveSchedule(schedule);
                return new ServerResponse { Values = schedule.OriginalValues };
            });
        }

        internal Task<ServerResponse> DeleteScheduleAsync(ServerRequest request)
        {
            return SaveAsync(request, store =>
            {
                store.DeleteSchedule(BoardRows.ReadSchedule(request.OriginalValues));
                return new ServerResponse();
            });
        }

        internal Task<ServerResponse> AddProjectAsync(ServerRequest request)
        {
            return SaveAsync(request, store =>
            {
                store.AddProject(new() { Name = request.Name, DirectoryPath = request.DirectoryPath });
                return new ServerResponse();
            });
        }

        internal Task<ServerResponse> InspectDatabaseAsync(ServerRequest request)
        {
            return _writeActor.ExecuteAsync(() => new ServerResponse { Message = OpenTarget(request.Settings).InspectTarget() });
        }

        internal Task<ServerResponse> SwitchDatabaseAsync(ServerRequest request, AccessRole role)
        {
            return _writeActor.ExecuteAsync(() =>
            {
                OpenCurrent(out _).SwitchTo(OpenTarget(request.Settings));
                return new ServerResponse { State = ReadState(role) };
            });
        }

        private Task<ServerResponse> SaveAsync(ServerRequest request, Func<TicketStore, ServerResponse> save)
        {
            return _writeActor.ExecuteAsync(() =>
            {
                var store = OpenForWrite(request);
                try
                {
                    return save(store);
                }
                catch (Exception exception) when (store.MayBeCommitted == true)
                {
                    throw new UnconfirmedSaveException(exception);
                }
            });
        }

        private ServerResponse LoadBoard(AccessRole role)
        {
            TicketStore store = new(_directory);
            ServerResponse response = new() { State = CreateState(store, role, string.Empty) };
            var (tickets, schedules, projects) = store.LoadBoardData(response.Warnings);
            response.Tickets = tickets.ConvertAll(ticket => ticket.OriginalValues);
            response.Schedules = schedules.ConvertAll(schedule => schedule.OriginalValues);
            response.Projects = projects.ConvertAll(project => new[] { project.Name, project.DirectoryPath });
            if (role == AccessRole.Team)
            {
                foreach (var ticket in tickets)
                {
                    AddDigests(response.Digests, ticket);
                }
            }
            return response;
        }

        private ServerResponse SaveTicket(TicketStore store, ServerRequest request, AccessRole role)
        {
            var ticket = store.ReadTicket(request.Values);
            ticket.OriginalValues = request.OriginalValues;
            store.Save(ticket);
            ServerResponse response = new() { Values = ticket.OriginalValues, DirectoryPath = ticket.ProjectDirectory };
            if (role == AccessRole.Team)
            {
                try
                {
                    AddDigests(response.Digests, ticket);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // 티켓은 이미 저장됐다. 빠진 첨부는 클라이언트가 다음 조회에서 다시 받는다.
                    Console.Error.WriteLine($"{ticket.Id} 저장 후 첨부를 확인하지 못했습니다. {exception.Message}");
                }
            }
            return response;
        }

        private static TeamSchedule ReadSchedule(ServerRequest request)
        {
            var schedule = BoardRows.ReadSchedule(request.Values);
            schedule.OriginalValues = request.OriginalValues;
            return schedule;
        }

        private ServerResponse ReadAttachment(ServerRequest request)
        {
            using var input = File.OpenRead(new TicketStore(_directory).GetImagePath(request.Name));
            if (request.Offset < 0)
            {
                throw new FormatException("첨부를 읽을 위치가 올바르지 않습니다.");
            }
            if (request.Offset > input.Length)
            {
                throw new IOException($"전송 중 첨부가 변경됐습니다. {request.Name}");
            }
            input.Position = request.Offset;
            var content = new byte[Math.Min(ServerProtocol.AttachmentChunk, input.Length - request.Offset)];
            input.ReadExactly(content);
            return new() { Content = content, Length = input.Length };
        }

        // 원격 클라이언트가 이미 받은 파일과 비교할 값이다. 서버에 없는 첨부는 넣지 않는다.
        private void AddDigests(Dictionary<string, string> digests, Ticket ticket)
        {
            foreach (var path in ticket.Before.Concat(ticket.After))
            {
                FileInfo file = new(path);
                if (file.Exists == true)
                {
                    digests[file.Name] = ReadDigest(file);
                }
            }
        }

        private string ReadDigest(FileInfo file)
        {
            // 조회와 저장이 서로 다른 액터에서 이 목록을 사용한다.
            lock (_digests)
            {
                if (_digests.TryGetValue(file.FullName, out var known) == true)
                {
                    if ((known.Length, known.Modified) == (file.Length, file.LastWriteTimeUtc))
                    {
                        return known.Digest;
                    }
                }
                using var input = file.OpenRead();
                var digest = Convert.ToHexString(SHA256.HashData(input));
                _digests[file.FullName] = (file.Length, file.LastWriteTimeUtc, digest);
                return digest;
            }
        }

        private TicketStore OpenForWrite(ServerRequest request)
        {
            TicketStore store = new(_directory);
            if (store.Selection.Label != request.DatabaseLabel)
            {
                throw new IOException("다른 창에서 저장 DB를 변경했습니다. 새로 고친 뒤 다시 확인하세요.");
            }
            return store;
        }

        // 저장된 연결 정보를 열 수 없어도 로컬 모드에서 다른 DB를 선택해 복구할 수 있게 한다.
        private TicketStore OpenCurrent(out string settingsError)
        {
            settingsError = string.Empty;
            try
            {
                return new(_directory);
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException)
            {
                settingsError = exception.Message;
                return new(_directory, new DatabaseSelection());
            }
        }

        private TicketStore OpenTarget(DatabaseSettings settings)
        {
            if (settings == null)
            {
                throw new FormatException("연결할 DB 정보가 없습니다.");
            }
            if (settings.IsMySql == false)
            {
                return new(_directory, new DatabaseSelection());
            }
            if (settings.UseSavedPassword == true)
            {
                return new(_directory);
            }
            return new(_directory, new DatabaseSelection(settings.Server, settings.Port, settings.Database, settings.User, settings.Password));
        }

        private ServerState ReadState(AccessRole role)
        {
            var store = OpenCurrent(out var settingsError);
            return CreateState(store, role, settingsError);
        }

        private static ServerState CreateState(TicketStore store, AccessRole role, string settingsError)
        {
            ServerState state = new()
            {
                DirectoryPath = store.DirectoryPath,
                DatabaseLabel = store.Selection.Label,
                IsMySql = store.Selection.IsMySql,
                SettingsError = settingsError
            };
            if (role != AccessRole.Local)
            {
                return state;
            }
            state.AttachmentsPath = store.AttachmentsPath;
            state.Settings = new();
            if (store.Selection.IsMySql == true)
            {
                MySqlConnectionStringBuilder saved = new(store.Selection.ConnectionString);
                state.Settings = new()
                {
                    IsMySql = true,
                    Server = saved.Server,
                    Port = saved.Port,
                    Database = saved.Database,
                    User = saved.UserID,
                    UseSavedPassword = saved.Password.Length > 0
                };
            }
            return state;
        }
    }
}
