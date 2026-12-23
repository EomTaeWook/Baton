using Avalonia;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Baton.Core;
using Baton.Localization;
using Baton.Updates;

namespace Baton
{
    public partial class MainWindow
    {
        // 최신 버전을 확인하기 전에 차례로 기다리는 시간이다.
        private static readonly TimeSpan[] CheckDelays = [TimeSpan.Zero, TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(10)];
        private AppRelease _release;

        // 새 버전이 있으면 상단에 업데이트 단추를 보인다. 확인하지 못하면 잠시 뒤 다시 확인한다. 그래도 보드는 쓸 수 있으므로 알리지 않는다. 이유는 설정에서 다시 확인하면 나온다.
        private async void CheckForUpdate(object sender, EventArgs arguments)
        {
            if (UpdateInstaller.IsSupported == false)
            {
                return;
            }
            foreach (var delay in CheckDelays)
            {
                await Task.Delay(delay);
                try
                {
                    ShowUpdate(await ReleaseClient.FindLatestAsync(CancellationToken.None));
                    return;
                }
                catch (Exception)
                {
                    // 다음 차례에 다시 확인한다.
                }
            }
        }

        private void ShowUpdate(AppRelease release)
        {
            if (release == null)
            {
                return;
            }
            // 여러 곳에서 확인하므로 먼저 보낸 확인이 늦게 끝날 수 있다. 이미 찾은 더 새 버전은 그대로 둔다.
            if (release.Version < _release?.Version)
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

        private void OpenTeamSettings()
        {
            OpenSettings(SettingsPage.Teams);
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
                BoardTeams teams = null;
                if (_isBoardLoaded == true)
                {
                    stages = _stages;
                    teams = _boardTeams;
                }
                SettingsDialog dialog = new(_store, _teamServer, stages, _people, teams, UsedTeams, _release, page);
                dialog.Height = Math.Min(dialog.Height, Bounds.Height);
                await dialog.ShowDialog(this);
                ShowUpdate(dialog.Release);
                if (dialog.Update != null)
                {
                    // 단추를 마우스로 누르면 설정 창이 닫히는 도중에 여기로 이어진다. 그 창이 아직 열린 것으로 보여 종료가 거절되므로 다 닫힌 뒤에 끝낸다.
                    await Dispatcher.Yield();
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
                    return;
                }
                if (dialog.TeamsChanged == true)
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
