namespace Baton.Updates
{
    // 업데이트가 지나는 단계다. 기록에 이 이름으로 적으므로 이름을 바꾸면 이전 버전이 남긴 기록을 읽지 못한다.
    internal enum UpdateStep
    {
        Download,
        Exit,
        Wait,
        Replace,
        Restart,
        Done,
        Canceled,
        Failed,
        Reported
    }
}
