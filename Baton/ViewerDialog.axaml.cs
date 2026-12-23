using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Baton.Core;
using Baton.Localization;

namespace Baton
{
    // 내 이름이나 팀 멤버의 이름과 고유 아이디를 보드에 등록한다. 등록한 사람을 돌려주고, 취소하면 null을 돌려준다.
    public partial class ViewerDialog : Window
    {
        private readonly BoardClient _store;
        private readonly BoardPerson _current;
        // 이미 티켓에 적혀 있던 아이디라고 알린 사람과 그 티켓이다. 같은 내용으로 다시 누르면 등록한다.
        private BoardPerson _warned;
        private string[] _warnedTickets = [];
        private bool _saving;

        public ViewerDialog()
        {
            InitializeComponent();
        }

        // current는 이미 등록한 나다. 아이디를 그대로 두면 이름만 바꾼다.
        internal ViewerDialog(BoardClient store, BoardPerson current, string name) : this()
        {
            _store = store;
            _current = current;
            ViewerName.Text = name;
            if (current != null)
            {
                ViewerName.Text = current.Name;
                ViewerId.Text = current.Id;
                RenameGuide.IsVisible = true;
            }
            ViewerName.TextChanged += ClearClaim;
            ViewerId.TextChanged += ClearClaim;
            Closing += PreventCloseWhileSaving;
            Opened += (_, _) =>
            {
                ViewerName.Focus();
                ViewerName.SelectAll();
            };
        }

        // 팀에 넣을 다른 사람을 등록한다.
        internal ViewerDialog(BoardClient store) : this(store, null, string.Empty)
        {
            Title = StringHelper.GetString("Person.Register");
            Header.Text = Title;
            Guide.Text = StringHelper.GetString("Person.RegisterGuide");
            NameLabel.Text = StringHelper.GetString("Person.Name");
            AutomationProperties.SetName(ViewerName, NameLabel.Text);
        }

        private async void Register(object sender, RoutedEventArgs arguments)
        {
            if (_saving == true)
            {
                return;
            }
            if (string.IsNullOrWhiteSpace(ViewerName.Text) == true)
            {
                Notice.Text = StringHelper.GetString("Viewer.NameMissing");
                ViewerName.Focus();
                return;
            }
            if (string.IsNullOrWhiteSpace(ViewerId.Text) == true)
            {
                Notice.Text = StringHelper.GetString("Viewer.IdMissing");
                ViewerId.Focus();
                return;
            }
            _saving = true;
            IsEnabled = false;
            Notice.Text = string.Empty;
            BoardPerson person;
            string[] claimed;
            try
            {
                person = BoardPerson.Read([ViewerId.Text, ViewerName.Text]);
                claimed = await SaveAsync(person);
            }
            catch (Exception exception) when (exception is FormatException or UnknownResultException)
            {
                ShowNotice(exception.Message);
                return;
            }
            catch (Exception exception)
            {
                ShowNotice(StringHelper.Format("Viewer.RegisterFailed", exception.Message));
                return;
            }
            finally
            {
                _saving = false;
                IsEnabled = true;
            }
            if (claimed.Length > 0)
            {
                ShowClaim(person, claimed);
                return;
            }
            Close(person);
        }

        // 저장하지 못한 이유가 티켓에 이미 적혀 있던 아이디이면 그 티켓을 돌려준다. 저장했으면 비어 있다.
        private Task<string[]> SaveAsync(BoardPerson person)
        {
            BoardPerson original = null;
            if (person.Id == _current?.Id)
            {
                original = _current;
                if (person.Name == original.Name)
                {
                    return Task.FromResult<string[]>([]);
                }
            }
            string[] confirmedTickets = [];
            if (IsWarned(person) == true)
            {
                confirmedTickets = _warnedTickets;
            }
            return _store.RunAsync(() => _store.SavePerson(person, original, confirmedTickets));
        }

        private bool IsWarned(BoardPerson person)
        {
            return _warned?.Values.SequenceEqual(person.Values) == true;
        }

        private void ShowClaim(BoardPerson person, string[] claimed)
        {
            const int shownCount = 5;
            var tickets = string.Join(", ", claimed.Take(shownCount));
            if (claimed.Length > shownCount)
            {
                tickets += " …";
            }
            if (IsWarned(person) == true)
            {
                ShowNotice(StringHelper.GetString("Viewer.ClaimChanged"));
            }
            _warned = person;
            _warnedTickets = claimed;
            Claim.Text = StringHelper.Format("Viewer.IdClaimed", person.Reference, claimed.Length, tickets, person.Name);
            ToolTip.SetTip(Claim, string.Join(", ", claimed));
            Claim.IsVisible = true;
            RegisterButton.Content = StringHelper.GetString("Viewer.RegisterAnyway");
            ViewerId.Focus();
            Claim.BringIntoView();
        }

        private void ClearClaim(object sender, TextChangedEventArgs arguments)
        {
            if (_warned == null)
            {
                return;
            }
            _warned = null;
            Notice.Text = string.Empty;
            Claim.IsVisible = false;
            RegisterButton.Content = StringHelper.GetString("Common.Register");
        }

        private void ShowNotice(string message)
        {
            Notice.Text = message;
            ToolTip.SetTip(Notice, message);
        }

        private void PreventCloseWhileSaving(object sender, WindowClosingEventArgs arguments)
        {
            if (_saving == true)
            {
                arguments.Cancel = true;
            }
        }

        private void Cancel(object sender, RoutedEventArgs arguments)
        {
            Close();
        }
    }
}
