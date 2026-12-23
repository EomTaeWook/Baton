using Avalonia.Interactivity;
using Baton.Core;

namespace Baton
{
    // 팀을 만들고 멤버를 넣고 뺀다. 팀마다 편집 창에서 저장하면 바로 보드의 DB에 적용된다.
    public partial class SettingsDialog
    {
        private BoardPeople _people;
        private BoardTeams _teams;
        // 티켓과 일정에 적힌 팀 이름이다. 만들지 않은 팀도 들어 있다.
        private string[] _usedTeams;

        // 저장을 요청했거나 사람을 등록했다. 결과를 확인하지 못했어도 저장됐을 수 있으므로 창을 닫은 뒤 보드를 다시 읽는다.
        internal bool TeamsChanged { get; private set; }

        // 보드를 읽지 못했으면 팀도 알 수 없으므로 바꾸지 못하게 한다.
        private void OpenTeams(BoardPeople people, BoardTeams teams, string[] usedTeams)
        {
            _people = people;
            _teams = teams;
            _usedTeams = usedTeams;
            TeamTab.IsEnabled = teams != null;
            if (teams != null)
            {
                ShowTeams();
            }
        }

        private void ShowTeams()
        {
            TeamRows.Children.Clear();
            foreach (var team in _teams.Items.OrderBy(team => team.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                TeamRows.Children.Add(CreateTeamRow(team, true));
            }
            NoTeams.IsVisible = TeamRows.Children.Count == 0;
            UnregisteredRows.Children.Clear();
            foreach (var name in _usedTeams.Where(name => _teams.Find(name) == null))
            {
                UnregisteredRows.Children.Add(CreateTeamRow(new([]) { Name = name }, false));
            }
            UnregisteredTeams.IsVisible = UnregisteredRows.Children.Count > 0;
        }

        private TeamRow CreateTeamRow(BoardTeam team, bool isRegistered)
        {
            TeamRow row = new(team, _people, isRegistered);
            row.EditRequested += EditTeam;
            return row;
        }

        private void AddTeam(object sender, RoutedEventArgs arguments)
        {
            EditTeam(null);
        }

        private async void EditTeam(BoardTeam team)
        {
            TeamDialog dialog = new(_current, team, _teams, _people);
            await dialog.ShowDialog(this);
            if (dialog.IsChanged == true)
            {
                TeamsChanged = true;
            }
            _people = dialog.RegisteredPeople;
            if (dialog.Saved != null)
            {
                _teams = dialog.Saved.Teams;
                _people = dialog.Saved.People;
                _usedTeams = BoardTeams.ListNames(dialog.Saved.UsedNames);
            }
            ShowTeams();
        }
    }
}
