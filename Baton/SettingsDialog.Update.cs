using System.Diagnostics;
using Avalonia.Interactivity;
using Avalonia.Media;
using Baton.Localization;
using Baton.Updates;

namespace Baton
{
    // 최신 버전을 확인하고 내려받는다. 앱을 끄고 파일을 바꾸는 일은 이 창을 닫은 뒤에 한다.
    public partial class SettingsDialog
    {
        private readonly CancellationTokenSource _cancellation = new();
        private bool _isChecked;

        // 마지막으로 확인한 최신 릴리스다. 확인하지 못했으면 null이다.
        internal AppRelease Release { get; private set; }

        // 내려받아 설치할 새 버전이다. 받지 않았으면 null이다.
        internal PreparedUpdate Update { get; private set; }

        private bool HasUpdate => Release?.Version > ReleaseClient.CurrentVersion;

        private void OpenUpdate(AppRelease release)
        {
            Release = release;
            CurrentVersion.Text = ReleaseClient.CurrentVersion.ToString();
            ShowRelease();
        }

        // 서버만 바꾸러 온 사용자를 위해 업데이트 화면을 처음 열 때 확인한다.
        private async void CheckOnce()
        {
            if (_isChecked == true)
            {
                return;
            }
            _isChecked = true;
            if (Release == null)
            {
                await CheckAsync();
            }
        }

        private async void Proceed(object sender, RoutedEventArgs arguments)
        {
            if (HasUpdate == true)
            {
                await DownloadAsync();
                return;
            }
            await CheckAsync();
        }

        private async Task CheckAsync()
        {
            ProceedButton.IsEnabled = false;
            ShowNotice(StringHelper.GetString("Update.Checking"));
            try
            {
                Release = await ReleaseClient.FindLatestAsync(_cancellation.Token);
                ShowRelease();
            }
            catch (Exception exception)
            {
                ProceedButton.IsEnabled = true;
                ShowFailure(StringHelper.Format("Update.CheckFailed", exception.Message));
            }
        }

        private async Task DownloadAsync()
        {
            SetDownloading(true);
            ShowProgress(0);
            try
            {
                Progress<int> progress = new(ShowProgress);
                var update = await Task.Run(() => UpdateInstaller.PrepareAsync(Release, progress, _cancellation.Token));
                // 받기를 마치는 순간에 창을 닫았으면 취소한 것이다.
                if (_cancellation.IsCancellationRequested == true)
                {
                    UpdateInstaller.Discard(update, UpdateStep.Canceled);
                    return;
                }
                Update = update;
                Close();
            }
            catch (Exception exception)
            {
                SetDownloading(false);
                ShowFailure(StringHelper.Format("Update.Failed", exception.Message));
            }
        }

        // 받는 동안 서버를 바꾸거나 단계를 저장하면 창이 닫혀 받기가 취소되므로 다른 화면으로 옮기지 못하게 한다.
        private void SetDownloading(bool isDownloading)
        {
            ProceedButton.IsEnabled = isDownloading == false;
            ServerTab.IsEnabled = isDownloading == false;
            StageTab.IsEnabled = isDownloading == false && _stages != null;
            TeamTab.IsEnabled = isDownloading == false && _teams != null;
            Progress.IsVisible = isDownloading;
            CloseButton.Content = StringHelper.GetString("Common.Close");
            if (isDownloading == true)
            {
                CloseButton.Content = StringHelper.GetString("Common.Cancel");
            }
        }

        private void ShowRelease()
        {
            LatestVersion.Text = Release?.Version.ToString() ?? "-";
            UpdateGuide.IsVisible = HasUpdate;
            ProceedButton.IsEnabled = true;
            ProceedButton.Classes.Set("primary", HasUpdate);
            ProceedButton.Content = StringHelper.GetString("Update.Check");
            ShowNotice(string.Empty);
            if (Release == null)
            {
                return;
            }
            if (HasUpdate == false)
            {
                ShowNotice(StringHelper.GetString("Update.UpToDate"));
                return;
            }
            ProceedButton.Content = StringHelper.GetString("Update.Install");
            if (UpdateInstaller.IsSupported == false)
            {
                ProceedButton.IsEnabled = false;
                ShowNotice(StringHelper.GetString("Update.SourceBuild"));
            }
        }

        private void ShowProgress(int percentage)
        {
            Progress.Value = percentage;
            ShowNotice(StringHelper.Format("Update.Downloading", percentage));
        }

        private void ShowNotice(string text)
        {
            UpdateNotice.Foreground = Brush.Parse("#4134B0");
            UpdateNotice.Text = text;
            UpdateNotice.IsVisible = text.Length > 0;
        }

        private void ShowFailure(string text)
        {
            ShowNotice(text);
            UpdateNotice.Foreground = Brush.Parse("#AF3140");
        }

        private void OpenNotes(object sender, RoutedEventArgs arguments)
        {
            OpenOutside(() =>
            {
                using var browser = Process.Start(new ProcessStartInfo(ReleaseClient.PageAddress) { UseShellExecute = true });
            });
        }

        private void ShowLicenses(object sender, RoutedEventArgs arguments)
        {
            OpenOutside(LicenseText.Open);
        }

        // 최신 버전 확인과 내려받기가 끝나면 UpdateNotice의 글이 바뀌므로 열지 못한 이유는 따로 보인다.
        private void OpenOutside(Action open)
        {
            OpenFailure.IsVisible = false;
            try
            {
                open();
            }
            catch (Exception exception)
            {
                OpenFailure.Text = exception.Message;
                OpenFailure.IsVisible = true;
            }
        }
    }
}
