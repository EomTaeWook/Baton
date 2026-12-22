namespace Baton.Server.Internals
{
    // 여러 프로세스가 같은 자료를 함께 바꾸지 못하게 하는 잠금 파일이다. 프로세스가 강제로 끝나도 운영체제가 잠금을 푼다.
    internal static class LockFile
    {
        internal static FileStream Open(string path)
        {
            // 리눅스에서는 다른 프로세스가 연 파일도 지울 수 있다. 닫으면서 지우면 두 프로세스가 서로 다른 파일을 잠글 수 있으므로 남겨 둔다.
            var options = FileOptions.None;
            if (OperatingSystem.IsWindows() == true)
            {
                options = FileOptions.DeleteOnClose;
            }
            return new(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, options);
        }

        // 다른 프로세스가 잠근 파일을 열 때 발생한 오류인지 확인한다.
        internal static bool IsHeld(Exception exception)
        {
            if (exception is not IOException)
            {
                return false;
            }
            var code = exception.HResult & 0xffff;
            if (OperatingSystem.IsWindows() == true)
            {
                return code is 32 or 33;
            }
            const int wouldBlock = 11;
            return code == wouldBlock;
        }
    }
}
