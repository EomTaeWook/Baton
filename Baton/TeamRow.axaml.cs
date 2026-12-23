using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Baton.Core;
using Baton.Localization;

namespace Baton
{
    // 설정의 팀 화면에서 팀 하나를 보여 주는 줄이다.
    public partial class TeamRow : UserControl
    {
        private readonly BoardTeam _team;

        internal event Action<BoardTeam> EditRequested;

        public TeamRow()
        {
            InitializeComponent();
        }

        // isRegistered가 아니면 아직 만들지 않고 티켓이나 일정에만 적혀 있는 이름이다.
        internal TeamRow(BoardTeam team, BoardPeople people, bool isRegistered) : this()
        {
            _team = team;
            TeamName.Text = team.Name;
            ToolTip.SetTip(TeamName, team.Name);
            if (isRegistered == false)
            {
                Members.IsVisible = false;
                Describe("Team.Create", "Team.CreateLabel");
                return;
            }
            Describe("Common.Edit", "Team.EditLabel");
            Members.Text = StringHelper.GetString("Team.NoMembers");
            if (team.Members.Count > 0)
            {
                var names = people.Items.Where(person => team.Members.Contains(person.Id)).Select(person => people.Label(person.Reference)).Order(StringComparer.CurrentCultureIgnoreCase);
                Members.Text = $"{StringHelper.Format("Team.Members", team.Members.Count)}  ·  {string.Join(", ", names)}";
            }
        }

        private void Describe(string content, string label)
        {
            EditButton.Content = StringHelper.GetString(content);
            AutomationProperties.SetName(EditButton, StringHelper.Format(label, _team.Name));
        }

        private void Edit(object sender, RoutedEventArgs arguments)
        {
            EditRequested?.Invoke(_team);
        }
    }
}
