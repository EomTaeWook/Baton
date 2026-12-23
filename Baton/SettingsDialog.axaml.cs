using Avalonia.Controls;
using Avalonia.Interactivity;
using Baton.Core;
using Baton.Updates;

namespace Baton
{
    // 앱 설정이다. 보드를 열 서버, 보드에 보일 단계, 팀과 멤버를 정하고 앱을 업데이트한다. 고른 서버의 보드를 화면에 여는 일과 앱 파일을 바꾸는 일은 이 창을 닫은 뒤에 한다.
    public partial class SettingsDialog : Window
    {
        public SettingsDialog()
        {
            InitializeComponent();
        }

        internal SettingsDialog(BoardClient current, ServerController teamServer, BoardStages stages, BoardPeople people, BoardTeams teams, string[] usedTeams, AppRelease release, SettingsPage page) : this()
        {
            OpenServer(current, teamServer);
            OpenStages(stages);
            OpenTeams(people, teams, usedTeams);
            OpenUpdate(release);
            ShowPage(page);
            Closing += KeepConnecting;
            Closed += (_, _) =>
            {
                TeamServer.Release();
                _cancellation.Cancel();
            };
        }

        private void ShowServerPage(object sender, RoutedEventArgs arguments)
        {
            ShowPage(SettingsPage.Server);
        }

        private void ShowStagePage(object sender, RoutedEventArgs arguments)
        {
            ShowPage(SettingsPage.Stages);
        }

        private void ShowTeamPage(object sender, RoutedEventArgs arguments)
        {
            ShowPage(SettingsPage.Teams);
        }

        private void ShowUpdatePage(object sender, RoutedEventArgs arguments)
        {
            ShowPage(SettingsPage.Update);
        }

        private void ShowPage(SettingsPage page)
        {
            ShowParts(page == SettingsPage.Server, ServerTab, ServerPage, ServerNoticeArea, InspectButton, ConnectButton);
            ShowParts(page == SettingsPage.Stages, StageTab, StagePage, ResetButton, SaveButton);
            ShowParts(page == SettingsPage.Teams, TeamTab, TeamPage, AddTeamButton);
            ShowParts(page == SettingsPage.Update, UpdateTab, UpdatePage);
            if (page == SettingsPage.Update)
            {
                CheckOnce();
            }
        }

        private static void ShowParts(bool isShown, Button tab, params Control[] parts)
        {
            tab.Classes.Set("chosen", isShown);
            foreach (var part in parts)
            {
                part.IsVisible = isShown;
            }
        }

        private void CloseSettings(object sender, RoutedEventArgs arguments)
        {
            Close();
        }
    }
}
