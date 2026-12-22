namespace Baton.Server.Internals
{
    internal class BoardServerOptions
    {
        internal required string DirectoryPath { get; init; }
        internal required bool IsLocalOnly { get; init; }
        // 로컬 전용 서버는 시작할 때 빈 포트를 찾아 정한다.
        internal required int Port { get; set; }
    }
}
