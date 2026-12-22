namespace Baton.Core
{
    // 앱과 팀 서버의 기본 작업 폴더다. 실행 파일의 위치와 관계없이 같은 폴더를 쓴다.
    internal static class DefaultWorkspace
    {
        internal static string DirectoryPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Baton");
    }
}
