using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using Baton.Localization;

namespace Baton.Updates
{
    // Baton.exe를 새 버전으로 바꾸고 다시 켠다. 단일 파일 앱은 실행 중에도 자기 파일에서 코드를 읽으므로, 앱이 끝난 뒤 임시 폴더에 둔 사본이 파일을 바꾼다.
    internal static class UpdateInstaller
    {
        // 사본에 설치를 맡기는 인수다. 뒤에 앱의 프로세스 번호, 실행 파일, 새 파일의 해시, 앱을 켤 때 받은 인수가 온다.
        internal const string InstallOption = "--install-update";
        // 설치를 마치고 앱을 켜는 인수다. 뒤에 사본의 프로세스 번호, 임시 폴더, 실패한 이유, 앱을 켤 때 받은 인수가 온다. 새 버전도 이 순서로 읽어야 한다.
        internal const string FinishOption = "--finish-update";
        private const int FinishArgumentCount = 4;
        private const string CandidateName = "Baton.exe";
        private const string HelperName = "helper.exe";
        private const string FilePrefix = ".baton-update-";
        private const string BackupExtension = ".old";
        // 이전 앱은 접수한 저장을 마치고 서버를 닫은 뒤에 끝난다.
        private static readonly TimeSpan ExitLimit = TimeSpan.FromSeconds(60);

        // 바꾸지 못해 이전 버전을 다시 켠 이유다.
        internal static string Failure { get; private set; } = string.Empty;

        // 설치를 마치고 다시 켠 앱이다.
        internal static bool IsRestarted { get; private set; }

        // 새 버전으로 바꾸고 다시 켠 앱이다.
        internal static bool IsUpdated => IsRestarted == true && Failure.Length == 0;

        // 소스에서 빌드한 앱은 옆에 있는 Baton.dll을 실행하므로 Baton.exe만 바꿀 수 없다.
        internal static bool IsSupported => File.Exists(Path.Combine(AppContext.BaseDirectory, "Baton.dll")) == false;

        internal static async Task<PreparedUpdate> PrepareAsync(AppRelease release, IProgress<int> progress, CancellationToken cancellationToken)
        {
            UpdateLog.Write(AppContext.BaseDirectory, UpdateStep.Download, $"{ReleaseClient.CurrentVersion} -> {release.Version}");
            try
            {
                return await DownloadAsync(release, progress, cancellationToken);
            }
            catch (Exception exception)
            {
                var step = UpdateStep.Failed;
                if (cancellationToken.IsCancellationRequested == true)
                {
                    step = UpdateStep.Canceled;
                }
                UpdateLog.Write(AppContext.BaseDirectory, step, exception.Message);
                throw;
            }
        }

        // 받은 새 버전을 설치하지 않고 버린다.
        internal static void Discard(PreparedUpdate update, UpdateStep step, string reason = "")
        {
            DeleteDirectory(update.DirectoryPath);
            UpdateLog.Write(AppContext.BaseDirectory, step, reason);
        }

        // 앱이나 설치를 맡은 사본의 프로세스 이름인지 확인한다.
        internal static bool IsUpdateProcess(string processName)
        {
            return new[] { Environment.ProcessPath, HelperName }.Any(path => string.Equals(processName, Path.GetFileNameWithoutExtension(path), StringComparison.OrdinalIgnoreCase));
        }

        private static async Task<PreparedUpdate> DownloadAsync(AppRelease release, IProgress<int> progress, CancellationToken cancellationToken)
        {
            ThrowIfReadOnly();
            var directory = Directory.CreateTempSubdirectory("Baton-update-").FullName;
            try
            {
                await ReleaseClient.DownloadAsync(release, Path.Combine(directory, CandidateName), progress, cancellationToken);
                File.Copy(Environment.ProcessPath, Path.Combine(directory, HelperName));
                return new() { DirectoryPath = directory, Hash = release.Hash };
            }
            catch
            {
                DeleteDirectory(directory);
                throw;
            }
        }

        // 창을 모두 닫은 뒤 서버를 닫기 전에 부른다. 서버를 닫다가 멈춰도 사본이 알린다.
        internal static void Start(PreparedUpdate update, string[] arguments)
        {
            // 업데이트를 누른 사용자가 결과를 볼 수 있게 창을 연다.
            var remaining = arguments.Where(argument => argument != Program.BackgroundOption).ToArray();
            try
            {
                Launch(Path.Combine(update.DirectoryPath, HelperName), [InstallOption, ProcessNumber, Environment.ProcessPath, update.Hash, .. remaining]);
            }
            catch (Exception exception)
            {
                Launch(Environment.ProcessPath, [FinishOption, ProcessNumber, update.DirectoryPath, exception.Message, .. remaining]);
            }
        }

        // 임시 폴더의 사본에서 실행한다.
        internal static int Install(string[] arguments)
        {
            var executablePath = arguments[1];
            var directory = Path.GetDirectoryName(Environment.ProcessPath);
            var executableDirectory = Path.GetDirectoryName(executablePath);
            var backupPath = CreatePath(executablePath, BackupExtension);
            var failure = string.Empty;
            UpdateLog.Write(executableDirectory, UpdateStep.Wait);
            try
            {
                if (WaitForExit(arguments[0], executablePath, ExitLimit) == false)
                {
                    DefinitionDataLoader.Load();
                    throw new TimeoutException(StringHelper.GetString("Update.StillRunning"));
                }
                UpdateLog.Write(executableDirectory, UpdateStep.Replace);
                Replace(Path.Combine(directory, CandidateName), executablePath, backupPath, arguments[2]);
            }
            catch (Exception exception)
            {
                failure = exception.Message;
            }
            UpdateLog.Write(executableDirectory, UpdateStep.Restart, failure);
            try
            {
                Launch(executablePath, [FinishOption, ProcessNumber, directory, failure, .. arguments[3..]]);
                return 0;
            }
            catch (Exception exception) when (File.Exists(backupPath) == true)
            {
                failure = exception.Message;
            }
            // 새 파일을 실행할 수 없으면 이전 버전으로 되돌린다.
            File.Replace(backupPath, executablePath, null);
            UpdateLog.Write(executableDirectory, UpdateStep.Restart, failure);
            Launch(executablePath, [FinishOption, ProcessNumber, directory, failure, .. arguments[3..]]);
            return 1;
        }

        // 앱을 켤 때마다 부른다. 업데이트에 쓴 파일을 지우고, 업데이트 인수를 뺀 나머지 인수를 돌려준다.
        internal static string[] Finish(string[] arguments)
        {
            if (arguments.FirstOrDefault() != FinishOption)
            {
                _ = Task.Run(DeleteBackups);
                return arguments;
            }
            Failure = arguments[3];
            IsRestarted = true;
            _ = Task.Run(() =>
            {
                WaitForExit(arguments[1], HelperName, TimeSpan.FromSeconds(30));
                DeleteDirectory(arguments[2]);
                DeleteBackups();
            });
            return arguments[FinishArgumentCount..];
        }

        // 창을 연 뒤에 부른다. 그 전에 꺼지면 끝내지 못한 업데이트로 남아 다음에 켤 때 알린다.
        internal static void Complete()
        {
            if (IsRestarted == false)
            {
                return;
            }
            var step = UpdateStep.Done;
            if (Failure.Length > 0)
            {
                step = UpdateStep.Failed;
            }
            UpdateLog.Write(AppContext.BaseDirectory, step, $"{ReleaseClient.CurrentVersion} {Failure}".TrimEnd());
            // 숨긴 창을 다시 열 때도 불리므로 한 번만 적는다.
            IsRestarted = false;
        }

        // 다시 켠 앱이 창을 열지 못했다고 바로 알릴 때 부른다. 다음에 켤 때 업데이트를 마치지 못했다고 다시 알리지 않는다.
        internal static void SkipNotice()
        {
            if (IsRestarted == false)
            {
                return;
            }
            UpdateLog.Write(AppContext.BaseDirectory, UpdateStep.Reported, $"{ReleaseClient.CurrentVersion} {Failure}".TrimEnd());
        }

        // 앱을 끄기 전에 실행 파일을 바꿀 수 있는 폴더인지 확인한다.
        private static void ThrowIfReadOnly()
        {
            try
            {
                using FileStream probe = new(CreatePath(Environment.ProcessPath, ".tmp"), FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            }
            catch (UnauthorizedAccessException exception)
            {
                throw new UnauthorizedAccessException(StringHelper.GetString("Update.FolderReadOnly"), exception);
            }
        }

        private static void Replace(string candidatePath, string executablePath, string backupPath, string hash)
        {
            // 임시 폴더와 드라이브가 다를 수 있으므로 같은 폴더에 복사한 뒤 한 번에 바꾼다.
            var incomingPath = CreatePath(executablePath, ".new");
            try
            {
                File.Copy(candidatePath, incomingPath);
                if (string.Equals(ReadHash(incomingPath), hash, StringComparison.OrdinalIgnoreCase) == false)
                {
                    DefinitionDataLoader.Load();
                    throw new InvalidDataException(StringHelper.GetString("Update.FileMismatch"));
                }
                File.Replace(incomingPath, executablePath, backupPath);
            }
            finally
            {
                Delete(incomingPath);
            }
        }

        private static string ReadHash(string path)
        {
            using var stream = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(stream));
        }

        // limit 안에 끝나지 않으면 false를 돌려준다.
        private static bool WaitForExit(string processNumber, string executableName, TimeSpan limit)
        {
            try
            {
                using var process = Process.GetProcessById(int.Parse(processNumber, CultureInfo.InvariantCulture));
                // 이미 끝났으면 같은 번호를 다른 프로그램이 받았을 수 있다.
                if (string.Equals(process.ProcessName, Path.GetFileNameWithoutExtension(executableName), StringComparison.OrdinalIgnoreCase) == true)
                {
                    return process.WaitForExit(limit);
                }
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
            {
                // 기다릴 프로세스가 이미 끝났다.
            }
            return true;
        }

        // MCP로 실행 중인 이전 파일은 지울 수 없다. 남은 파일은 다음에 앱을 켤 때 지운다.
        private static void DeleteBackups()
        {
            foreach (var path in Directory.EnumerateFiles(AppContext.BaseDirectory, $"{FilePrefix}*{BackupExtension}"))
            {
                Delete(path);
            }
        }

        private static void DeleteDirectory(string directory)
        {
            Delete(Path.Combine(directory, CandidateName));
            Delete(Path.Combine(directory, HelperName));
            try
            {
                Directory.Delete(directory);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // 임시 폴더이므로 지우지 못해도 앱을 쓰는 데 문제가 없다.
            }
        }

        private static void Delete(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // 아직 쓰는 중인 파일은 남겨 둔다.
            }
        }

        private static string ProcessNumber => Environment.ProcessId.ToString(CultureInfo.InvariantCulture);

        private static string CreatePath(string executablePath, string extension)
        {
            return Path.Combine(Path.GetDirectoryName(executablePath), $"{FilePrefix}{Guid.NewGuid():N}{extension}");
        }

        private static void Launch(string path, IEnumerable<string> arguments)
        {
            // 작업 폴더를 상대 경로로 지정해 켰을 수 있으므로 현재 폴더를 그대로 이어받는다.
            using var process = Process.Start(new ProcessStartInfo(path, arguments) { UseShellExecute = false });
        }
    }
}
