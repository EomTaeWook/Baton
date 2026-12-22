namespace Baton.Updates
{
    // 내려받아 확인까지 마친 새 버전이다. 앱이 끝난 뒤 설치한다.
    internal class PreparedUpdate
    {
        // 새 Baton.exe와 설치를 맡을 지금 실행 파일의 사본이 있는 임시 폴더다.
        internal string DirectoryPath { get; init; }
        internal string Hash { get; init; }
    }
}
