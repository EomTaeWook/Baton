using Avalonia;
using Avalonia.Interactivity;
using Baton.Localization;
using Baton.Updates;

namespace Baton
{
    public partial class MainWindow
    {
        private AppRelease _release;

        // 새 버전이 있으면 상단에 업데이트 단추를 보인다. 확인하지 못해도 보드는 쓸 수 있으므로 알리지 않는다. 이유는 설정에서 다시 확인하면 나온다.
        private async void CheckForUpdate(object sender, EventArgs arguments)
        {
            if (UpdateInstaller.IsSupported == false)
            {
                return;
            }
            try
            {
                ShowUpdate(await ReleaseClient.FindLatestAsync(CancellationToken.None));
            }
            catch (Exception)
            {
                return;
            }
        }

        private void ShowUpdate(AppRelease release)
        {
            if (release == null)
            {
                return;
            }
            _release = release;
            UpdateButton.Content = StringHelper.Format("Update.Available", release.Version);
            UpdateButton.IsVisible = release.Version > ReleaseClient.CurrentVersion;
        }

        private async void OpenSettings(object sender, RoutedEventArgs arguments)
        {
            if (_editing == true)
            {
                return;
            }
            _editing = true;
            try
            {
                SettingsDialog dialog = new(_release);
                var update = await dialog.ShowDialog<PreparedUpdate>(this);
                ShowUpdate(dialog.Release);
                if (update != null)
                {
                    ((App)Application.Current).ExitForUpdate(update);
                }
            }
            catch (Exception exception)
            {
                ShowError(exception);
            }
            finally
            {
                _editing = false;
            }
        }
    }
}
