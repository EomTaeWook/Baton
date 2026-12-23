using System.Diagnostics;
using System.Globalization;
using Baton.Core;

namespace Baton.Updates
{
    // 업데이트가 어디까지 갔는지 앱의 실행 폴더마다 남긴다. 앱과 설치를 맡은 사본이 한 파일에 이어서 적고, 끝내지 못한 업데이트는 다음에 켠 앱이 알린다.
    internal static class UpdateLog
    {
        private const long SizeLimit = 65536;
        private const int FieldCount = 4;

        // directory는 Baton.exe가 있는 폴더다. 설치를 맡은 사본은 임시 폴더에서 실행되므로 자기 폴더를 쓰면 안 된다.
        internal static void Write(string directory, UpdateStep step, string detail = "")
        {
            var time = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture);
            var text = detail.ReplaceLineEndings(" ").Replace('\t', ' ');
            try
            {
                var path = PathFor(directory);
                ProtectedFile.CreateFolder(Path.GetDirectoryName(path));
                FileInfo file = new(path);
                if (file.Exists == true)
                {
                    if (file.Length > SizeLimit)
                    {
                        file.Delete();
                    }
                }
                File.AppendAllText(path, string.Join('\t', time, Environment.ProcessId.ToString(CultureInfo.InvariantCulture), step, text) + Environment.NewLine);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // 기록하지 못해도 업데이트는 계속한다.
            }
        }

        // 지난번에 멈춘 단계다. 끝냈거나 다른 창에서 아직 진행 중이면 null이다. 같은 일을 켤 때마다 알리지 않도록 알렸다고 적는다.
        internal static UpdateStep? TakeUnfinished(string directory)
        {
            var fields = ReadLast(directory).Split('\t');
            if (fields.Length != FieldCount)
            {
                return null;
            }
            if (Enum.TryParse<UpdateStep>(fields[2], out var step) == false)
            {
                return null;
            }
            if (step is UpdateStep.Done or UpdateStep.Canceled or UpdateStep.Failed or UpdateStep.Reported)
            {
                return null;
            }
            if (IsRunning(fields[1]) == true)
            {
                return null;
            }
            Write(directory, UpdateStep.Reported);
            return step;
        }

        private static string ReadLast(string directory)
        {
            try
            {
                return File.ReadLines(PathFor(directory)).LastOrDefault() ?? string.Empty;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return string.Empty;
            }
        }

        private static bool IsRunning(string processNumber)
        {
            if (int.TryParse(processNumber, CultureInfo.InvariantCulture, out var number) == false)
            {
                return false;
            }
            try
            {
                using var process = Process.GetProcessById(number);
                // 끝난 앱의 번호를 다른 프로그램이 받았을 수 있다.
                return UpdateInstaller.IsUpdateProcess(process.ProcessName);
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
            {
                return false;
            }
        }

        private static string PathFor(string directory)
        {
            return ProtectedFile.PathFor(directory, "Updates", ".log");
        }
    }
}
