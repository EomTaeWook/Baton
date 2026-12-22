namespace Baton.Core
{
    // 설정과 첨부 사본을 두는 사용자별 폴더다. Windows에서는 %LOCALAPPDATA%\Workboard, 리눅스에서는 $XDG_DATA_HOME/Workboard다.
    internal static class DataFolder
    {
        internal static string DirectoryPath
        {
            get
            {
                // 리눅스에서는 아직 만들지 않은 폴더일 수 있으므로 있는지 확인하지 않고 경로만 받는다.
                var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify);
                if (string.IsNullOrEmpty(root) == true)
                {
                    throw new IOException("사용자의 앱 데이터 폴더를 찾을 수 없습니다.");
                }
                return Path.Combine(root, "Workboard");
            }
        }
    }
}
