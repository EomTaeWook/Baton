using Baton.Core;
using System.Globalization;
using System.Security.Authentication;
using System.Security.Cryptography;
using MySqlConnector;

namespace Baton.Server.Data
{
    internal partial class TicketStore
    {
        private const string ScheduleColumns = "Number, Team, Title, StartDate, EndDate, Notes, ProjectName";
        private const string MySqlScheduleQuery = "SELECT " + ScheduleColumns + " FROM WorkboardSchedules";

        private void UseMySql(Action<MySqlConnection> operation)
        {
            try
            {
                using MySqlConnection connection = new(Selection.ConnectionString);
                connection.Open();
                operation(connection);
            }
            catch (MySqlException exception) when (exception.InnerException is AuthenticationException)
            {
                throw new IOException("MySQL 서버의 인증서를 확인할 수 없습니다. 인증서의 이름이 서버 주소와 같은지, 바통 서버를 실행하는 PC가 신뢰하는 인증 기관이 발급했는지, 그 기관의 폐기 목록(CRL)을 받을 수 있는지 확인하세요.");
            }
            catch (MySqlException exception)
            {
                var reason = exception.Number switch
                {
                    // 보낸 내용이 max_allowed_packet을 넘으면 서버는 1153을 알리기 전에 연결을 끊기도 한다. 이때는 번호가 없다.
                    0 => "연결이 끊겼습니다. MySQL이 켜져 있는지, 첨부나 본문이 서버의 max_allowed_packet보다 크지 않은지 확인하세요.",
                    1044 or 1045 => "계정과 DB 접근 권한을 확인하세요.",
                    1049 => "DB가 없습니다. 서버에 빈 DB를 먼저 만들어 주세요.",
                    1062 => "같은 이름, 폴더 또는 고유 아이디가 이미 등록돼 있습니다. 새로 고친 뒤 확인하세요.",
                    1142 => "테이블 조회·저장 또는 이관 권한을 확인하세요.",
                    1146 or 1054 => "바통 테이블 구성이 다릅니다.",
                    1153 => "첨부 파일 크기와 서버의 max_allowed_packet을 확인하세요.",
                    1205 or 1213 => "다른 작업과 충돌했습니다. 새로 고친 뒤 다시 시도하세요.",
                    _ => "서버 주소, TLS 연결 및 DB 설정을 확인하세요."
                };
                throw new IOException($"MySQL 오류 {exception.Number} · {reason}");
            }
        }

        // 커밋 응답을 받기 전에 연결이 끊겨도 서버에는 저장됐을 수 있다.
        private void Commit(MySqlTransaction transaction)
        {
            MayBeCommitted = true;
            transaction.Commit();
        }

        private static List<string[]> Query(MySqlTransaction transaction, string sql, params string[] values)
        {
            using MySqlCommand command = new(sql, transaction.Connection, transaction);
            for (var index = 0; index < values.Length; index++)
            {
                command.Parameters.AddWithValue($"@p{index}", values[index]);
            }
            using var reader = command.ExecuteReader();
            List<string[]> rows = new();
            while (reader.Read())
            {
                string[] row = new string[reader.FieldCount];
                for (var index = 0; index < row.Length; index++)
                {
                    if (reader.IsDBNull(index))
                    {
                        throw new InvalidDataException("MySQL 결과에서 필수 값이 누락됐습니다.");
                    }
                    row[index] = Convert.ToString(reader.GetValue(index), CultureInfo.InvariantCulture);
                }
                rows.Add(row);
            }
            return rows;
        }

        // 테이블과 열 이름은 이 도구의 스키마에서만 가져오며 값은 모두 매개변수로 전달한다.
        private static void InsertRow(MySqlTransaction transaction, string table, string columns, string[] values)
        {
            var parameters = string.Join(", ", Enumerable.Range(0, values.Length).Select(index => $"@p{index}"));
            Query(transaction, $"INSERT INTO {table} ({columns}) VALUES ({parameters})", values);
        }

        private void SaveMySqlTicket(Ticket saved, string milestone)
        {
            UseMySql(connection =>
            {
                using var transaction = connection.BeginTransaction();
                saved.ProjectDirectory = CheckProject(Query(transaction, ServerProjects), saved.ProjectName, saved.OriginalValues);
                saved.Stages = ReadStages(transaction);
                Ticket previous = null;
                if (saved.Number > 0)
                {
                    var current = Query(transaction, $"SELECT {Columns} FROM WorkboardTickets WHERE Number = @p0 FOR UPDATE", saved.Number.ToString(CultureInfo.InvariantCulture)).SingleOrDefault();
                    if (current == null)
                    {
                        throw new IOException($"{saved.Id} 티켓을 찾을 수 없습니다. F5로 새로 고치세요.");
                    }
                    if (!BoardRows.ReplaceHistory(current).SequenceEqual(saved.OriginalValues))
                    {
                        throw new IOException($"{saved.Id} 티켓이 다른 곳에서 변경됐습니다. 입력 내용을 보관하고 F5로 새로 고치세요.");
                    }
                    previous = ReadTicket(current);
                }
                ResolveWorkers(saved, previous, ReadPeople(transaction));
                var tables = OpenMilestones(transaction);
                ChooseMilestone(tables, saved, previous, milestone);
                saved.History = AppendHistory(saved, previous);
                saved.Before = ImportImages(saved.Before);
                saved.After = ImportImages(saved.After);
                var values = BoardRows.GetValues(saved);
                CheckLength(saved, values, previous == null);
                if (saved.Number == 0)
                {
                    InsertRow(transaction, "WorkboardTickets", string.Join(", ", TicketColumns.Skip(1)), values[1..]);
                    values[0] = Query(transaction, "SELECT LAST_INSERT_ID()").Single()[0];
                    saved.Number = int.Parse(values[0], CultureInfo.InvariantCulture);
                }
                else
                {
                    var fields = string.Join(", ", TicketColumns.Skip(1).Select((column, index) => $"{column} = @p{index + 1}"));
                    Query(transaction, $"UPDATE WorkboardTickets SET {fields} WHERE Number = @p0", values);
                }
                if (milestone != null)
                {
                    LinkTicket(tables, saved.Number, saved.Milestone);
                }
                foreach (var path in saved.Before.Concat(saved.After).Distinct())
                {
                    UploadAttachment(transaction, "WorkboardAttachments", path);
                }
                var written = Query(transaction, $"SELECT {Columns} FROM WorkboardTickets WHERE Number = @p0", values[0]).Single();
                if (!written.SequenceEqual(values))
                {
                    throw new IOException("저장한 티켓의 값이 달라 변경을 취소했습니다.");
                }
                Commit(transaction);
                saved.OriginalValues = written;
            });
        }

        private void WriteMySqlSchedule(TeamSchedule schedule, bool delete)
        {
            UseMySql(connection =>
            {
                using var transaction = connection.BeginTransaction();
                CheckProject(Query(transaction, ServerProjects), schedule.ProjectName, schedule.OriginalValues);
                var number = schedule.Number.ToString(CultureInfo.InvariantCulture);
                if (schedule.Number > 0)
                {
                    var current = Query(transaction, MySqlScheduleQuery + " WHERE Number = @p0 FOR UPDATE", number).SingleOrDefault();
                    CheckSchedule(current, schedule);
                }
                if (delete)
                {
                    Query(transaction, "DELETE FROM WorkboardSchedules WHERE Number = @p0", number);
                    Commit(transaction);
                    return;
                }
                if (schedule.Number == 0)
                {
                    InsertRow(transaction, "WorkboardSchedules", "Team, Title, StartDate, EndDate, Notes, ProjectName", [schedule.Team, schedule.Title, schedule.StartDate, schedule.EndDate, schedule.Notes, schedule.ProjectName]);
                    number = Query(transaction, "SELECT LAST_INSERT_ID()").Single()[0];
                }
                else
                {
                    Query(transaction, "UPDATE WorkboardSchedules SET Team=@p1, Title=@p2, StartDate=@p3, EndDate=@p4, Notes=@p5 WHERE Number=@p0", number, schedule.Team, schedule.Title, schedule.StartDate, schedule.EndDate, schedule.Notes);
                }
                var written = Query(transaction, MySqlScheduleQuery + " WHERE Number = @p0", number).Single();
                if (!written.SequenceEqual(new[] { number, schedule.Team, schedule.Title, schedule.StartDate, schedule.EndDate, schedule.Notes, schedule.ProjectName }))
                {
                    throw new IOException("저장한 일정의 값이 달라 변경을 취소했습니다.");
                }
                Commit(transaction);
                schedule.Number = int.Parse(number, CultureInfo.InvariantCulture);
                schedule.OriginalValues = written;
            });
        }

        private static void UploadAttachment(MySqlTransaction transaction, string table, string path)
        {
            BoardRows.RejectLink(path);
            var name = Path.GetFileName(path);
            var bytes = File.ReadAllBytes(path);
            var digest = Convert.ToHexString(SHA256.HashData(bytes));
            var current = Query(transaction, $"SELECT Digest FROM {table} WHERE FileName = @p0", name).SingleOrDefault();
            if (current != null)
            {
                if (current[0] != digest)
                {
                    throw new IOException($"같은 이름의 다른 첨부가 있습니다. {name}");
                }
                return;
            }
            using MySqlCommand command = new($"INSERT INTO {table} (FileName, Digest, Content) VALUES (@name, @digest, @content)", transaction.Connection, transaction);
            command.Parameters.AddWithValue("@name", name);
            command.Parameters.AddWithValue("@digest", digest);
            command.Parameters.AddWithValue("@content", bytes);
            command.ExecuteNonQuery();
            var stored = Query(transaction, $"SELECT UPPER(SHA2(Content, 256)) FROM {table} WHERE FileName = @p0", name).Single()[0];
            if (stored != digest)
            {
                throw new IOException($"서버의 첨부 내용이 원본과 다릅니다. {name}");
            }
        }

        private void DownloadAttachments(MySqlTransaction transaction, List<string[]> rows)
        {
            var files = rows.SelectMany(row => ReadImagePaths(row[13]).Concat(ReadImagePaths(row[14]))).Distinct().ToList();
            if (files.Count == 0)
            {
                return;
            }
            Directory.CreateDirectory(_attachments);
            BoardRows.RejectLink(_attachments);
            var digests = Query(transaction, "SELECT FileName, Digest FROM WorkboardAttachments").ToDictionary(row => row[0], row => row[1], StringComparer.Ordinal);
            foreach (var path in files)
            {
                var name = Path.GetFileName(path);
                if (!digests.TryGetValue(name, out var digest))
                {
                    throw new IOException($"MySQL에 첨부가 없습니다. {name}");
                }
                if (File.Exists(path))
                {
                    using var input = File.OpenRead(path);
                    if (Convert.ToHexString(SHA256.HashData(input)) == digest)
                    {
                        continue;
                    }
                }
                using MySqlCommand command = new("SELECT Content FROM WorkboardAttachments WHERE FileName = @name", transaction.Connection, transaction);
                command.Parameters.AddWithValue("@name", name);
                var bytes = (byte[])command.ExecuteScalar();
                if (Convert.ToHexString(SHA256.HashData(bytes)) != digest)
                {
                    throw new IOException($"첨부의 내용이 저장 기록과 다릅니다. {name}");
                }
                var temporary = Path.Combine(_attachments, Path.GetRandomFileName());
                try
                {
                    File.WriteAllBytes(temporary, bytes);
                    File.Move(temporary, path, true);
                }
                finally
                {
                    File.Delete(temporary);
                }
            }
        }
    }
}
