using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Baton.Core;
using Baton.Localization;

namespace Baton
{
    // 팀 하나를 만들거나 고친다. 멤버는 보드에 등록한 사람 중에서 고르고, 없으면 여기서 바로 등록한다.
    public partial class TeamDialog : Window
    {
        private readonly BoardClient _store;
        // 고치기 전의 팀이다. 새로 만들 때는 null이다.
        private readonly BoardTeam _original;
        // 아직 만들지 않고 티켓이나 일정에만 적혀 있던 이름이다. 그 이름으로 팀을 만들 때만 있다.
        private readonly string _usedName = string.Empty;
        private bool _busy;

        internal BoardPeople RegisteredPeople { get; private set; } = BoardPeople.Empty;

        // 저장한 뒤의 팀과 사람 명단이다. 저장하지 않았으면 null이다.
        internal TeamSnapshot Saved { get; private set; }

        // 저장을 요청했거나 사람을 등록했다. 결과를 확인하지 못한 저장도 포함한다.
        internal bool IsChanged { get; private set; }

        private IEnumerable<CheckBox> Choices => People.Children.OfType<CheckBox>();

        public TeamDialog()
        {
            InitializeComponent();
        }

        internal TeamDialog(BoardClient store, BoardTeam team, BoardTeams teams, BoardPeople people) : this()
        {
            _store = store;
            RegisteredPeople = people;
            TeamName.MaxLength = BoardTeam.NameLength;
            if (team != null)
            {
                // 티켓에 적힌 이름은 더 길 수 있다. 잘린 이름으로 저장되지 않게 그대로 보이고 저장할 때 알린다.
                TeamName.MaxLength = Math.Max(BoardTeam.NameLength, team.Name.Length);
                TeamName.Text = team.Name;
                RenameGuide.IsVisible = true;
                if (teams.Items.Contains(team) == true)
                {
                    _original = team;
                    Title = StringHelper.GetString("Team.Edit");
                    DeleteButton.IsVisible = true;
                }
                else
                {
                    _usedName = team.Name;
                }
            }
            Header.Text = Title;
            // 멤버가 많은 보드에서도 뺄 사람을 바로 찾게 지금 멤버를 위에 둔다.
            foreach (var person in people.Items.OrderBy(person => IsMember(person) == false).ThenBy(person => person.FullName, StringComparer.CurrentCultureIgnoreCase))
            {
                People.Children.Add(CreateChoice(person, IsMember(person)));
            }
            ShowMemberCount();
            KeyDown += HandleKey;
            Closing += PreventCloseWhileBusy;
            Opened += (_, _) => TeamName.Focus();
        }

        private bool IsMember(BoardPerson person)
        {
            return _original?.Members.Contains(person.Id) == true;
        }

        private CheckBox CreateChoice(BoardPerson person, bool isMember)
        {
            // 이름의 밑줄을 단축키 표시로 읽지 않게 글자 그대로 보인다.
            CheckBox choice = new() { Content = new TextBlock { Text = person.FullName }, Tag = person.Id, IsChecked = isMember };
            AutomationProperties.SetName(choice, person.FullName);
            choice.IsCheckedChanged += (_, _) => ShowMemberCount();
            return choice;
        }

        private void ShowMemberCount()
        {
            MemberCount.Text = StringHelper.Format("Team.Members", Choices.Count(choice => choice.IsChecked == true));
            NoPeople.IsVisible = People.Children.Count == 0;
        }

        private async void RegisterPerson(object sender, RoutedEventArgs arguments)
        {
            ViewerDialog dialog = new(_store);
            var person = await dialog.ShowDialog<BoardPerson>(this);
            if (person == null)
            {
                return;
            }
            IsChanged = true;
            RegisteredPeople = BoardPeople.Read([.. RegisteredPeople.Values, .. person.Values]);
            People.Children.Insert(0, CreateChoice(person, true));
            ShowMemberCount();
        }

        private async void SaveTeam(object sender, RoutedEventArgs arguments)
        {
            if (_busy == true)
            {
                return;
            }
            if (DeleteConfirmation.IsVisible == true)
            {
                return;
            }
            var name = TeamName.Text?.Trim() ?? string.Empty;
            if (name.Length == 0)
            {
                Notice.Text = StringHelper.GetString("Team.NameMissing");
                TeamName.Focus();
                return;
            }
            BoardTeam team = new(Choices.Where(choice => choice.IsChecked == true).Select(choice => (string)choice.Tag)) { Name = name };
            if (await TryCommit(team) == true)
            {
                Close();
            }
        }

        private void RequestDelete(object sender, RoutedEventArgs arguments)
        {
            Notice.Text = string.Empty;
            DeleteQuestion.Text = StringHelper.Format("Team.DeleteQuestion", _original.Name);
            ShowDeleteConfirmation(true);
            KeepButton.Focus();
        }

        private void CancelDelete(object sender, RoutedEventArgs arguments)
        {
            ShowDeleteConfirmation(false);
            DeleteButton.Focus();
        }

        private void ShowDeleteConfirmation(bool isShown)
        {
            NameArea.IsEnabled = isShown == false;
            MemberArea.IsEnabled = isShown == false;
            Actions.IsVisible = isShown == false;
            DeleteConfirmation.IsVisible = isShown;
        }

        private async void ConfirmDelete(object sender, RoutedEventArgs arguments)
        {
            if (_busy == true)
            {
                return;
            }
            if (await TryCommit(null) == false)
            {
                CancelDelete(sender, arguments);
                return;
            }
            Close();
        }

        // team이 null이면 지운다.
        private async Task<bool> TryCommit(BoardTeam team)
        {
            _busy = true;
            IsEnabled = false;
            IsChanged = true;
            Notice.Text = string.Empty;
            try
            {
                Saved = await _store.RunAsync(() => _store.SaveTeam(team, _original, _usedName));
                return true;
            }
            catch (UnknownResultException exception)
            {
                ShowNotice(exception.Message);
                return false;
            }
            catch (Exception exception)
            {
                ShowNotice(StringHelper.Format("Team.ChangeFailed", exception.Message));
                return false;
            }
            finally
            {
                _busy = false;
                IsEnabled = true;
            }
        }

        private void ShowNotice(string message)
        {
            Notice.Text = message;
            ToolTip.SetTip(Notice, message);
        }

        private void PreventCloseWhileBusy(object sender, WindowClosingEventArgs arguments)
        {
            if (_busy == true)
            {
                arguments.Cancel = true;
            }
        }

        private void CancelEdit(object sender, RoutedEventArgs arguments)
        {
            Close();
        }

        private void HandleKey(object sender, KeyEventArgs arguments)
        {
            if (arguments.Key == Key.Escape)
            {
                arguments.Handled = true;
                if (DeleteConfirmation.IsVisible == true)
                {
                    CancelDelete(sender, arguments);
                    return;
                }
                Close();
                return;
            }
            if (arguments.KeyModifiers != KeyModifiers.Control)
            {
                return;
            }
            if (arguments.Key == Key.S)
            {
                arguments.Handled = true;
                SaveTeam(sender, arguments);
            }
        }
    }
}
