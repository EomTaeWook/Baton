namespace Baton.Updates
{
    // GitHub 릴리스에 올라온 Baton.exe다.
    internal class AppRelease
    {
        internal Version Version { get; init; }
        internal string Address { get; init; }
        internal long Size { get; init; }
        // GitHub가 올라온 파일에서 계산한 값이다. 받은 파일이 릴리스의 파일과 같은지 확인한다.
        internal string Hash { get; init; }
    }
}
