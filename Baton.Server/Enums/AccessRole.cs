namespace Baton.Server.Enums
{
    internal enum AccessRole
    {
        None,
        // 팀에 공유한 접속 키로 들어온 원격 클라이언트다. DB 설정은 바꿀 수 없다.
        Team,
        // 서버와 같은 Windows 계정에서 접속 위치 파일을 읽은 앱과 MCP다.
        Local
    }
}
