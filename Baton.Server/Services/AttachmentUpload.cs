using System.Security.Cryptography;
using Baton.Core;
using Baton.Server.Data;

namespace Baton.Server.Services
{
    // 연결 하나에서 나눠 받는 첨부 파일이다. 전체 내용을 확인한 뒤에만 첨부 폴더에 정식 이름으로 둔다.
    internal class AttachmentUpload : IDisposable
    {
        private FileStream _output;
        private string _temporaryPath = string.Empty;

        internal void Receive(TicketStore store, ServerRequest request)
        {
            try
            {
                if (request.Offset == 0)
                {
                    Dispose();
                    Directory.CreateDirectory(store.AttachmentsPath);
                    BoardRows.RejectLink(store.AttachmentsPath);
                    _temporaryPath = Path.Combine(store.AttachmentsPath, Path.GetRandomFileName());
                    _output = new(_temporaryPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
                }
                if (_output?.Length != request.Offset)
                {
                    throw new IOException("첨부 전송이 중간에 끊겼습니다. 다시 저장하세요.");
                }
                _output.Write(request.Content);
                if (request.Completed == true)
                {
                    Complete(store.GetImagePath(request.Name), request.Name);
                }
            }
            catch (Exception)
            {
                Dispose();
                throw;
            }
        }

        private void Complete(string path, string name)
        {
            _output.Position = 0;
            var digest = Convert.ToHexString(SHA256.HashData(_output));
            if (Path.GetFileNameWithoutExtension(name) != digest)
            {
                throw new IOException("받은 첨부의 내용이 원본과 다릅니다. 다시 저장하세요.");
            }
            _output.Dispose();
            _output = null;
            if (File.Exists(path) == false)
            {
                File.Move(_temporaryPath, path);
            }
            else
            {
                using var existing = File.OpenRead(path);
                if (Convert.ToHexString(SHA256.HashData(existing)) != digest)
                {
                    throw new IOException($"기존 이미지가 변경됐습니다. {name}");
                }
            }
            Dispose();
        }

        // 연결이 끝날 때 액터 스레드에서도 호출한다. 여기서 예외가 나가면 서버 전체가 종료되므로 삭제 실패는 기록만 한다.
        public void Dispose()
        {
            try
            {
                try
                {
                    _output?.Dispose();
                }
                finally
                {
                    if (_temporaryPath.Length > 0)
                    {
                        File.Delete(_temporaryPath);
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine($"첨부 임시 파일을 정리하지 못했습니다. {_temporaryPath} {exception.Message}");
            }
            _output = null;
            _temporaryPath = string.Empty;
        }
    }
}
