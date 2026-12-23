using Avalonia;
using Avalonia.Interactivity;
using Baton.Core;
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

        private void OpenServerSettings(object sender, RoutedEventArgs arguments)
        {
            OpenSettings(SettingsPage.Server);
        }

        private void OpenStageSettings(object sender, RoutedEventArgs arguments)
        {
            OpenSettings(SettingsPage.Stages);
        }

        private void OpenUpdateSettings(object sender, RoutedEventArgs arguments)
        {
            OpenSettings(SettingsPage.Update);
        }

        private async void OpenSettings(SettingsPage page)
        {
            if (_editing == true)
            {
                return;
            }
            _editing = true;
            try
            {
                BoardStages stages = null;
                if (_isBoardLoaded == true)
                {
                    stages = _stages;
                }
                SettingsDialog dialog = new(_store, _teamServer, stages, _release, page);
                dialog.Height = Math.Min(dialog.Height, Bounds.Height);
                await dialog.ShowDialog(this);
                ShowUpdate(dialog.Release);
                if (dialog.Update != null)
                {
                    if (((App)Application.Current).ExitForUpdate(dialog.Update) == false)
                    {
                        ShowFailure(StringHelper.GetString("Update.ExitRefused"));
                    }
                    return;
                }
                if (dialog.Target != null)
                {
                    await LoadBoard(dialog.Target, isChosen: true);
                    return;
                }
                if (dialog.DatabaseChanged == true)
                {
                    await LoadBoard(_store);
                    return;
                }
                if (dialog.StagesChanged == true)
                {
                    await LoadBoard(_store, Tickets.SelectedItem as Ticket);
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
