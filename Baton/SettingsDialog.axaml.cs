using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Baton.Localization;
using Baton.Updates;

namespace Baton
{
    // 앱 설정이다. 최신 버전을 확인하고 내려받는다. 앱을 끄고 파일을 바꾸는 일은 이 창을 닫은 뒤에 한다.
    public partial class SettingsDialog : Window
    {
        private readonly CancellationTokenSource _cancellation = new();

        public SettingsDialog()
        {
            InitializeComponent();
        }

        internal SettingsDialog(AppRelease release) : this()
        {
            Release = release;
            CurrentVersion.Text = ReleaseClient.CurrentVersion.ToString();
            ShowRelease();
            Opened += CheckOnOpen;
            Closed += (_, _) => _cancellation.Cancel();
        }

        // 마지막으로 확인한 최신 릴리스다. 확인하지 못했으면 null이다.
        internal AppRelease Release { get; private set; }

        private bool HasUpdate => Release?.Version > ReleaseClient.CurrentVersion;

        private async void CheckOnOpen(object sender, EventArgs arguments)
        {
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
            ProceedButton.IsEnabled = false;
            CloseButton.Content = StringHelper.GetString("Common.Cancel");
            Progress.IsVisible = true;
            ShowProgress(0);
            try
            {
                Progress<int> progress = new(ShowProgress);
                var update = await Task.Run(() => UpdateInstaller.PrepareAsync(Release, progress, _cancellation.Token));
                // 받기를 마치는 순간에 창을 닫았으면 취소한 것이다.
                if (_cancellation.IsCancellationRequested == true)
                {
                    UpdateInstaller.DeleteDirectory(update.DirectoryPath);
                    return;
                }
                Close(update);
            }
            catch (Exception exception)
            {
                Progress.IsVisible = false;
                ProceedButton.IsEnabled = true;
                CloseButton.Content = StringHelper.GetString("Common.Close");
                ShowFailure(StringHelper.Format("Update.Failed", exception.Message));
            }
        }

        private void ShowRelease()
        {
            LatestVersion.Text = Release?.Version.ToString() ?? "-";
            Guide.IsVisible = HasUpdate;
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
            Notice.Foreground = Brush.Parse("#4134B0");
            Notice.Text = text;
            Notice.IsVisible = text.Length > 0;
        }

        private void ShowFailure(string text)
        {
            ShowNotice(text);
            Notice.Foreground = Brush.Parse("#AF3140");
        }

        private void OpenNotes(object sender, RoutedEventArgs arguments)
        {
            try
            {
                using var browser = Process.Start(new ProcessStartInfo(ReleaseClient.PageAddress) { UseShellExecute = true });
            }
            catch (Exception exception)
            {
                ShowFailure(exception.Message);
            }
        }

        private void CloseSettings(object sender, RoutedEventArgs arguments)
        {
            Close();
        }
    }
}
