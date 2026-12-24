using System.Collections;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Baton.Core;
using Baton.Localization;
using Baton.Updates;

namespace Baton
{
    public partial class MainWindow : Window
    {
        private readonly ServerController _teamServer;
        // 저장한 작업 폴더를 읽지 못한 이유다. 설정 창에서 폴더를 확정해 다시 저장할 때까지 남는다.
        private string _folderFailure = string.Empty;
        private BoardClient _store;
        private string _loadedSource = string.Empty;
        private List<Ticket> _tickets = new();
        private List<BoardProject> _projects = new();
        private BoardStages _stages = BoardStages.Default;
        private BoardPeople _people = BoardPeople.Empty;
        private bool _isBoardLoaded;
        private bool _loading;
        private bool _editing;

        public MainWindow()
        {
            InitializeComponent();
        }

        internal MainWindow(string directory, ServerController teamServer, string folderFailure) : this()
        {
            _teamServer = teamServer;
            _folderFailure = folderFailure;
            var screen = Screens.Primary;
            if (screen != null)
            {
                Width = Math.Min(Width, screen.WorkingArea.Width / screen.Scaling - 24);
                Height = Math.Min(Height, screen.WorkingArea.Height / screen.Scaling - 48);
            }
            AppVersion.Text = StringHelper.Format("App.Version", ReleaseClient.CurrentVersion);
            _store = new(directory, new ConnectionSelection());
            ShowStages(BoardStages.Default);
            ShowViewer();
            PriorityFilter.ItemsSource = new[] { StringHelper.GetString("Filter.AllPriorities") }.Concat(Ticket.Priorities).ToArray();
            PriorityFilter.SelectedIndex = 0;
            SearchBox.TextChanged += FilterChanged;
            StatusFilter.SelectionChanged += FilterChanged;
            PriorityFilter.SelectionChanged += FilterChanged;
            BuildFilter.SelectionChanged += FilterChanged;
            MilestoneFilter.SelectionChanged += FilterChanged;
            TicketSort.SelectionChanged += (_, _) => ShowTickets((Tickets.SelectedItem as Ticket)?.Number ?? 0);
            ProjectFilter.SelectionChanged += ProjectChanged;
            TeamFilter.SelectionChanged += TeamChanged;
            DateFilter.SelectionChanged += FilterChanged;
            Deactivated += (_, _) => CancelPlacement();
            _scrollTimer.Tick += ScrollWhileDragging;
            Opened += OpenBoard;
            Opened += CheckForUpdate;
            Closing += KeepTeamServer;
            Closed += (_, _) => _store.Dispose();
            KeyDown += HandleKey;
            teamServer.Changed += ShowServerName;
        }

        // 다른 PC의 접속을 받는 동안에는 창만 숨기고 트레이에 남는다.
        private void KeepTeamServer(object sender, WindowClosingEventArgs arguments)
        {
            if (arguments.CloseReason is WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown)
            {
                return;
            }
            if (_teamServer.Status == ServerStatus.Stopped)
            {
                return;
            }
            arguments.Cancel = true;
            Hide();
        }

        private async void OpenBoard(object sender, EventArgs arguments)
        {
            UpdateInstaller.Complete();
            // 먼저 읽으면 로컬 서버를 켰다가 팀 서버에 바로 넘기게 된다.
            await _teamServer.LastStart;
            await RefreshBoard();
            ShowFailure(_teamServer.Failure);
            if (_folderFailure.Length > 0)
            {
                ShowFailure(StringHelper.Format("Board.FolderLoadFailed", _store.WorkspacePath, _folderFailure));
            }
            if (UpdateInstaller.Failure.Length > 0)
            {
                ShowFailure(StringHelper.Format("Update.Restored", UpdateInstaller.Failure));
            }
            var unfinished = UpdateLog.TakeUnfinished(AppContext.BaseDirectory);
            if (unfinished != null)
            {
                ShowFailure(StringHelper.Format("Update.Unfinished", StringHelper.GetString($"Update.Step{unfinished}")));
            }
        }

        // 보드를 읽으며 나온 안내를 지우지 않고 앞에 붙인다.
        private void ShowFailure(string failure)
        {
            if (failure.Length == 0)
            {
                return;
            }
            NoticeText.Text = string.Join(Environment.NewLine, new[] { failure, NoticeText.Text }.Where(text => string.IsNullOrEmpty(text) == false));
            Notice.IsVisible = true;
        }

        private async void RefreshBoard(object sender, RoutedEventArgs arguments)
        {
            await RefreshBoard();
        }

        private async Task RefreshBoard()
        {
            try
            {
                var store = _store;
                var connection = ConnectionSelection.Load(store.WorkspacePath);
                if (connection.IsRemote == false)
                {
                    WorkspaceSelection.ThrowIfMissing(store.WorkspacePath);
                }
                if (connection.Matches(store.Connection) == false)
                {
                    store = new(store.WorkspacePath, connection);
                }
                await LoadBoard(store, Tickets.SelectedItem as Ticket);
            }
            catch (Exception exception)
            {
                SetDataAvailable(false);
                ShowError(exception);
            }
        }

        private void SetDataAvailable(bool available)
        {
            _isBoardLoaded = available;
            EmptyProjects.IsVisible = false;
            if (_projects.Count == 0)
            {
                EmptyProjects.IsVisible = available;
                available = false;
            }
            // 등록한 프로젝트가 없으면 고를 것이 없으므로 화면 전환과 필터를 비워 둔다.
            ModeBar.IsVisible = EmptyProjects.IsVisible == false;
            FilterBar.IsVisible = EmptyProjects.IsVisible == false;
            ModeBar.IsEnabled = available;
            FilterBar.IsEnabled = available;
            ContentArea.IsVisible = available;
            ContentArea.IsEnabled = available;
            NewTicketButton.IsEnabled = available;
            NewScheduleButton.IsEnabled = available;
        }

        private async Task LoadBoard(BoardClient store, Ticket selected = null, string registeredProject = "", bool isChosen = false)
        {
            if (_loading == true)
            {
                return;
            }
            _loading = true;
            CancelPlacement();
            _undoPlacement = null;
            UndoPlacement.IsEnabled = false;
            IsEnabled = false;
            List<string> errors = new();
            try
            {
                var (items, schedules, projects, stages, people, teams, milestones) = await store.RunAsync(() => store.LoadBoardData(errors));
                if (store.Source != _loadedSource)
                {
                    _firstDay = Monday();
                    ResetWorkerSelection();
                    _switchedMilestones.Clear();
                    ResetFilters();
                    LoadViewer(store.WorkspacePath);
                    _loadedSource = store.Source;
                }
                var needsSave = store.WorkspacePath != _store.WorkspacePath;
                if (isChosen == true)
                {
                    // 폴더가 그대로여도 읽지 못한 설정을 새로 저장해 다음에는 알리지 않는다.
                    needsSave = needsSave || _folderFailure.Length > 0;
                }
                UseStore(store);
                if (needsSave == true)
                {
                    SaveWorkspace(errors);
                }
                ShowServerName();
                var selectedProject = SelectedProject;
                if (registeredProject.Length > 0)
                {
                    selectedProject = registeredProject;
                    ResetWorkerSelection();
                }
                _projects = projects;
                _people = people;
                IdentifyViewer(errors);
                ShowViewer();
                ShowStages(stages);
                List<object> choices = new() { StringHelper.GetString("Filter.AllProjects") };
                choices.AddRange(_projects.Select(project => project.Name));
                ComboBoxItem register = new() { Content = StringHelper.GetString("Project.Register"), ContentTemplate = (IDataTemplate)Resources["RegisterItem"] };
                register.Classes.Add("register");
                choices.Add(register);
                ProjectFilter.ItemsSource = choices;
                ProjectFilter.SelectedIndex = _projects.FindIndex(project => string.Equals(project.Name, selectedProject, StringComparison.OrdinalIgnoreCase)) + 1;
                ShowProjectPath();
                SetDataAvailable(true);
                _tickets = items.OrderBy(ticket => ticket.Number).ToList();
                _schedules = schedules;
                _boardTeams = teams;
                _milestones = milestones;
                UpdateTeamChoices();
                UpdateMilestoneChoices();
                UpdateBuildChoices();
                ShowTickets(selected?.Number ?? 0);
                NoticeText.Text = string.Join(Environment.NewLine, errors);
                Notice.IsVisible = errors.Count > 0;
            }
            catch (Exception exception)
            {
                if (store.WorkspacePath == _store.WorkspacePath)
                {
                    UseStore(store);
                    ShowServerName();
                    SetDataAvailable(false);
                }
                else
                {
                    store.Dispose();
                }
                ShowError(exception);
            }
            finally
            {
                IsEnabled = true;
                _loading = false;
            }
        }

        // 작업 폴더를 지정해 실행한 앱은 다음에도 지정한 폴더를 열므로 저장하지 않는다.
        private void SaveWorkspace(List<string> errors)
        {
            if (Program.ShowRequest == null)
            {
                return;
            }
            try
            {
                WorkspaceSelection.Save(_store.WorkspacePath);
                _folderFailure = string.Empty;
            }
            catch (Exception exception)
            {
                errors.Add(StringHelper.Format("Board.FolderSaveFailed", exception.Message));
            }
        }

        private void UseStore(BoardClient store)
        {
            if (store == _store)
            {
                return;
            }
            _store.Dispose();
            _store = store;
        }

        // 설정을 열지 않아도 어느 서버와 폴더의 보드인지 설정 단추의 도움말로 알 수 있게 한다.
        private void ShowServerName()
        {
            List<string> lines = new() { StringHelper.GetString("Settings.Title"), _store.Label };
            if (_store.Connection.IsRemote == false)
            {
                lines.Add(_store.WorkspacePath);
            }
            if (_teamServer.Status == ServerStatus.Running)
            {
                lines.Add($"{StringHelper.GetString("TeamServer.Title")} {StringHelper.GetString("TeamServer.Running")}");
                if (IsSharingOtherFolder == true)
                {
                    lines.Add(StringHelper.Format("TeamServer.SharedFolder", _teamServer.Settings.DirectoryPath));
                }
            }
            ToolTip.SetTip(SettingsButton, string.Join(Environment.NewLine, lines));
        }

        // 다른 PC가 접속하는 폴더가 지금 연 보드의 폴더가 아니다. 원격 서버의 보드를 열었으면 이 PC의 폴더는 화면에 없다.
        private bool IsSharingOtherFolder
        {
            get
            {
                if (_store.Connection.IsRemote == true)
                {
                    return true;
                }
                return _teamServer.IsSharing(_store.WorkspacePath) == false;
            }
        }

        // 이름이나 순서가 바뀌어도 골라 둔 단계는 그대로 둔다.
        private void ShowStages(BoardStages stages)
        {
            var status = SelectedStatus;
            _stages = stages;
            StatusFilter.ItemsSource = new[] { StringHelper.GetString("Filter.AllStages") }.Concat(stages.Items.Select(stage => stage.Name)).ToArray();
            StatusFilter.SelectedIndex = stages.Items.ToList().FindIndex(stage => stage.Status == status) + 1;
        }

        private string SelectedStatus
        {
            get
            {
                if (StatusFilter.SelectedIndex <= 0)
                {
                    return string.Empty;
                }
                return _stages.Items[StatusFilter.SelectedIndex - 1].Status;
            }
        }

        private string SelectedProject
        {
            get
            {
                if (ProjectFilter.SelectedIndex <= 0)
                {
                    return string.Empty;
                }
                return ProjectFilter.SelectedItem as string ?? string.Empty;
            }
        }

        private bool MatchesProject(string name)
        {
            if (ProjectFilter.SelectedIndex <= 0)
            {
                return true;
            }
            return string.Equals(SelectedProject, name, StringComparison.OrdinalIgnoreCase);
        }

        private IEnumerable<Ticket> ProjectTickets => _tickets.Where(ticket => MatchesProject(ticket.ProjectName));
        private IEnumerable<TeamSchedule> ProjectSchedules => _schedules.Where(schedule => MatchesProject(schedule.ProjectName));

        private void ShowProjectPath()
        {
            var project = _projects.Find(item => string.Equals(item.Name, SelectedProject, StringComparison.OrdinalIgnoreCase));
            if (project == null)
            {
                ToolTip.SetTip(ProjectFilter, StringHelper.GetString("Filter.AllProjectsTip"));
                return;
            }
            ToolTip.SetTip(ProjectFilter, $"{project.Name}\n{project.DirectoryPath}");
        }

        private void ProjectChanged(object sender, SelectionChangedEventArgs arguments)
        {
            if (_loading)
            {
                return;
            }
            if (ProjectFilter.SelectedItem is ComboBoxItem)
            {
                OpenFromFilter(ProjectFilter, arguments.RemovedItems, () => AddProject(ProjectFilter, new RoutedEventArgs()));
                return;
            }
            CancelPlacement();
            ResetWorkerSelection();
            ShowProjectPath();
            _loading = true;
            UpdateMilestoneChoices();
            _loading = false;
            UpdateUndoButton();
            FilterChanged(sender, arguments);
        }

        // 프로젝트와 팀 목록의 마지막 항목은 고르는 값이 아니라 등록하거나 관리하는 창을 여는 자리이므로 앞의 선택으로 되돌린다.
        private void OpenFromFilter(ComboBox filter, IList previous, Action open)
        {
            // 목록을 펼치지 않고 방향키나 휠로 지나갈 때는 창을 열지 않는다.
            var isOpen = filter.IsDropDownOpen;
            _loading = true;
            filter.SelectedIndex = 0;
            if (previous.Count > 0)
            {
                filter.SelectedItem = previous[0];
            }
            _loading = false;
            if (isOpen == true)
            {
                filter.IsDropDownOpen = false;
                Dispatcher.UIThread.Post(open);
            }
        }

        private async void AddProject(object sender, RoutedEventArgs arguments)
        {
            if (_editing)
            {
                return;
            }
            if (_loading)
            {
                return;
            }
            _editing = true;
            try
            {
                ProjectDialog dialog = new(_store, _tickets.Count(ticket => ticket.ProjectName.Length == 0), _schedules.Count(schedule => schedule.ProjectName.Length == 0));
                var project = await dialog.ShowDialog<BoardProject>(this);
                if (project != null)
                {
                    await LoadBoard(_store, registeredProject: project.Name);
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

        private void UpdateBuildChoices()
        {
            var chosen = BuildFilter.SelectedItem as string;
            ContentArea.Classes.Set("sameBuild", _tickets.Select(ticket => ticket.FoundBuild).Distinct().Take(2).Count() < 2);
            var builds = _tickets.SelectMany(ticket => new[] { ticket.FoundBuild, ticket.FixedBuild }).Where(value => value.Length > 0).Distinct().OrderDescending().ToList();
            builds.Insert(0, StringHelper.GetString("Filter.AllBuilds"));
            BuildFilter.ItemsSource = builds;
            BuildFilter.SelectedIndex = Math.Max(0, builds.IndexOf(chosen));
        }

        private void ShowError(Exception exception)
        {
            NoticeText.Text = exception.Message;
            Notice.IsVisible = true;
        }

        private void FilterChanged(object sender, EventArgs arguments)
        {
            if (_loading == false)
            {
                ScheduleScroll.Offset = default;
                WorkerScroll.Offset = default;
                TimelineScroll.Offset = default;
                WaitingScroll.Offset = default;
                MilestoneScroll.Offset = default;
                ShowTickets((Tickets.SelectedItem as Ticket)?.Number ?? 0);
            }
        }

        private void ClearFilters(object sender, RoutedEventArgs arguments)
        {
            ResetFilters();
            SaveViewer();
            UpdateUndoButton();
            ShowTickets(0);
        }

        private void ResetFilters()
        {
            SearchBox.Text = string.Empty;
            ProjectFilter.SelectedIndex = 0;
            TeamFilter.SelectedIndex = 0;
            MineFilter.IsChecked = false;
            DateFilter.SelectedIndex = 0;
            ResetTicketFilters();
        }

        private void ResetTicketFilters()
        {
            StatusFilter.SelectedIndex = 0;
            PriorityFilter.SelectedIndex = 0;
            BuildFilter.SelectedIndex = 0;
            MilestoneFilter.SelectedIndex = 0;
        }

        private bool Matches(Ticket ticket)
        {
            if (MatchesTeam(ticket.GroupName) == false)
            {
                return false;
            }
            if (MatchesViewer(ticket) == false)
            {
                return false;
            }
            if (MatchesMilestone(ticket) == false)
            {
                return false;
            }
            if (StatusFilter.SelectedIndex > 0)
            {
                if (ticket.Status != SelectedStatus)
                {
                    return false;
                }
            }
            if (PriorityFilter.SelectedIndex > 0)
            {
                if (ticket.Priority != PriorityFilter.SelectedItem as string)
                {
                    return false;
                }
            }
            if (BuildFilter.SelectedIndex > 0)
            {
                var build = BuildFilter.SelectedItem as string;
                if (ticket.FoundBuild != build)
                {
                    if (ticket.FixedBuild != build)
                    {
                        return false;
                    }
                }
            }
            return ticket.MatchesText(SearchBox.Text?.Trim());
        }

        private void ShowTickets(int number)
        {
            if (SchedulePanel.IsVisible)
            {
                FillSchedules();
                return;
            }
            if (MilestonePanel.IsVisible == true)
            {
                FillMilestones();
                return;
            }
            var projectTickets = ProjectTickets.ToList();
            var matchingTickets = projectTickets.Where(Matches);
            var filtered = (TicketSort.SelectedIndex switch
            {
                1 => matchingTickets.OrderBy(ticket => Array.IndexOf(Ticket.Priorities, ticket.Priority)),
                2 => matchingTickets.OrderByDescending(ticket => Array.IndexOf(Ticket.Priorities, ticket.Priority)),
                _ => matchingTickets
            }).ToList();
            CountTitle.Text = StringHelper.Format("Ticket.Count", filtered.Count);
            if (filtered.Count != projectTickets.Count)
            {
                CountTitle.Text += $"  /  {StringHelper.Format("Ticket.TotalCount", projectTickets.Count)}";
            }
            NoResults.IsVisible = filtered.Count == 0;
            NoResults.Text = StringHelper.GetString("Ticket.NoMatch");
            if (_tickets.Any(MatchesViewer) == false)
            {
                NoResults.Text = StringHelper.Format("Viewer.NoTickets", _people.Label(_viewer));
                if (_isTurnOnly == true)
                {
                    NoResults.Text = StringHelper.Format("Viewer.NoTurn", _people.Label(_viewer));
                }
            }
            if (projectTickets.Count == 0)
            {
                NoResults.Text = StringHelper.GetString("Ticket.Empty");
            }
            if (BoardPanel.IsVisible == true)
            {
                FillBoard(filtered);
            }
            Tickets.ItemsSource = filtered;
            var selected = filtered.Find(ticket => ticket.Number == number) ?? filtered.FirstOrDefault();
            Tickets.SelectedItem = selected;
            if (selected != null)
            {
                Tickets.ScrollIntoView(selected);
            }
        }

        private void ShowBoard(object sender, RoutedEventArgs arguments)
        {
            SetMode(BoardMode);
        }

        private void ResizeOverview(object sender, SizeChangedEventArgs arguments)
        {
            if (arguments.WidthChanged == true)
            {
                ArrangeOverview();
            }
        }

        private void ArrangeOverview()
        {
            var width = Overview.Bounds.Width;
            var beside = width >= 740;
            // 캡처가 한쪽에만 있을 때 본문 옆에 놓고, 전후 비교에는 전체 폭을 쓴다.
            if (Before.IsVisible == After.IsVisible)
            {
                beside = false;
            }
            if (beside == true)
            {
                Grid.SetColumnSpan(DescriptionPanel, 1);
                Grid.SetColumn(EvidencePanel, 1);
                Grid.SetColumnSpan(EvidencePanel, 1);
                Grid.SetRow(EvidencePanel, 0);
                EvidencePanel.Margin = default;
                width = (width - Overview.ColumnSpacing) / 2;
            }
            else
            {
                Grid.SetColumnSpan(DescriptionPanel, 2);
                Grid.SetColumn(EvidencePanel, 0);
                Grid.SetColumnSpan(EvidencePanel, 2);
                Grid.SetRow(EvidencePanel, 1);
                EvidencePanel.Margin = new Thickness(0, 16, 0, 0);
                if (Before.IsVisible == true)
                {
                    if (After.IsVisible == true)
                    {
                        width = (width - EvidencePanel.ColumnSpacing) / 2;
                    }
                }
            }
            EvidencePanel.Height = Math.Clamp(width * 2 / 3 + 50, 220, 495);
        }

        private void ShowList(object sender, RoutedEventArgs arguments)
        {
            SetMode(ListMode);
        }

        private void SetMode(Button mode, int selectedNumber = 0)
        {
            CancelPlacement();
            BoardPanel.IsVisible = mode == BoardMode;
            ListPanel.IsVisible = mode == ListMode;
            SchedulePanel.IsVisible = mode == ScheduleMode;
            MilestonePanel.IsVisible = mode == MilestoneMode;
            BoardMode.Classes.Set("chosen", BoardPanel.IsVisible);
            ListMode.Classes.Set("chosen", ListPanel.IsVisible);
            ScheduleMode.Classes.Set("chosen", SchedulePanel.IsVisible);
            MilestoneMode.Classes.Set("chosen", MilestonePanel.IsVisible);
            StatusFilter.IsVisible = ListPanel.IsVisible;
            TicketFilters.IsVisible = new[] { ListMode, BoardMode }.Contains(mode);
            ScheduleActions.IsVisible = SchedulePanel.IsVisible;
            MilestoneActions.IsVisible = MilestonePanel.IsVisible;
            // 마일스톤의 진행은 그 안의 모든 티켓으로 세므로 티켓을 좁히는 필터를 보이지 않는다.
            TeamFilter.IsVisible = MilestonePanel.IsVisible == false;
            MineFilter.IsVisible = MilestonePanel.IsVisible == false;
            SearchBox.IsVisible = MilestonePanel.IsVisible == false;
            ArrangeFilters();
            if (mode == BoardMode)
            {
                StatusFilter.SelectedIndex = 0;
            }
            if (selectedNumber == 0)
            {
                selectedNumber = (Tickets.SelectedItem as Ticket)?.Number ?? 0;
            }
            ShowTickets(selectedNumber);
        }

        private void ResizeFilters(object sender, SizeChangedEventArgs arguments)
        {
            if (arguments.WidthChanged == true)
            {
                ArrangeFilters();
            }
        }

        // 창이 좁으면 검색어와 빌드가 잘리지 않도록 티켓 필터나 일정 단추를 둘째 줄에 놓는다.
        private void ArrangeFilters()
        {
            const double ticketRowWidth = 1240;
            const double scheduleRowWidth = 1100;
            const double buildWidth = 188;
            const double milestoneWidth = 198;
            var singleRowWidth = scheduleRowWidth;
            Control actions = ScheduleActions;
            if (TicketFilters.IsVisible == true)
            {
                singleRowWidth = ticketRowWidth;
                actions = TicketFilters;
                if (MilestoneFilter.IsVisible == true)
                {
                    singleRowWidth += milestoneWidth;
                }
            }
            if (FilterBar.Bounds.Width < singleRowWidth)
            {
                Grid.SetColumnSpan(SearchBox, 2);
                Grid.SetRow(actions, 1);
                Grid.SetColumn(actions, 0);
                Grid.SetColumnSpan(actions, 5);
                actions.Margin = new Thickness(0, 8, 0, 0);
                BuildFilter.Width = double.NaN;
                return;
            }
            Grid.SetColumnSpan(SearchBox, 1);
            Grid.SetRow(actions, 0);
            Grid.SetColumn(actions, 4);
            Grid.SetColumnSpan(actions, 1);
            actions.Margin = default;
            BuildFilter.Width = buildWidth;
        }

        private void FillBoard(List<Ticket> filtered)
        {
            BoardPanel.Children.Clear();
            BoardPanel.ColumnDefinitions.Clear();
            foreach (var stage in _stages.Items.Where(stage => stage.IsHidden == false))
            {
                var items = filtered.Where(ticket => ticket.Status == stage.Status).ToList();
                Grid column = new() { RowDefinitions = new("Auto,*"), RowSpacing = 8 };
                Grid.SetColumn(column, BoardPanel.ColumnDefinitions.Count);
                ColumnDefinition definition = new() { MinWidth = 134 };
                BoardPanel.ColumnDefinitions.Add(definition);
                column.Children.Add(CreateHeading(stage, items.Count));
                if (items.Count == 0)
                {
                    definition.Width = new GridLength(1, GridUnitType.Star);
                    Border empty = new() { Background = Brush.Parse("#EBEEF4"), CornerRadius = new(9), Padding = new(8, 22), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
                    empty.Child = new TextBlock { Text = StringHelper.GetString("Ticket.EmptyStage"), Foreground = Brushes.SlateGray, TextAlignment = TextAlignment.Center };
                    Grid.SetRow(empty, 1);
                    column.Children.Add(empty);
                }
                else
                {
                    definition.Width = new GridLength(2, GridUnitType.Star);
                    ItemsControl cards = new() { ItemsSource = items, ItemTemplate = (IDataTemplate)Resources["BoardCard"] };
                    ScrollViewer scroll = new() { Content = cards };
                    Grid.SetRow(scroll, 1);
                    column.Children.Add(scroll);
                }
                BoardPanel.Children.Add(column);
            }
        }

        // 열 이름을 누르면 단계를 바꾸는 설정이 열린다.
        private Button CreateHeading(BoardStage stage, int count)
        {
            Grid content = new() { ColumnDefinitions = new("Auto,*,Auto"), ColumnSpacing = 8 };
            content.Children.Add(new Border { Background = Brush.Parse(stage.Color), CornerRadius = new(5), Width = 10, Height = 10 });
            TextBlock name = new() { Text = stage.Name, Classes = { "section" }, TextTrimming = TextTrimming.CharacterEllipsis };
            Grid.SetColumn(name, 1);
            content.Children.Add(name);
            TextBlock number = new() { Text = count.ToString(), Classes = { "caption" }, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
            Grid.SetColumn(number, 2);
            content.Children.Add(number);
            Button heading = new() { Content = content, Classes = { "mode" }, Padding = new(5, 4), MinHeight = 0, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
            AutomationProperties.SetName(heading, $"{stage.Name} {count}");
            ToolTip.SetTip(heading, $"{stage.Name}\n{StringHelper.GetString("Stage.Edit")}");
            heading.Click += OpenStageSettings;
            return heading;
        }

        private void SelectTicket(object sender, SelectionChangedEventArgs arguments)
        {
            var ticket = Tickets.SelectedItem as Ticket;
            ShowTicketDetails();
            BlankDetail.IsVisible = ticket == null;
            Detail.IsVisible = ticket != null;
            if (ticket == null)
            {
                return;
            }
            TicketNumber.Text = ticket.Id;
            TicketPriority.Text = ticket.Priority;
            TicketStatus.Text = ticket.StageLabel;
            Handoff.Text = ticket.HandoffText;
            ToolTip.SetTip(Handoff, ticket.HandoffText);
            TicketTitle.Text = ticket.Title;
            ToolTip.SetTip(TicketTitle, ticket.Title);
            var assignee = ticket.CurrentAssignee;
            if (assignee.Length == 0)
            {
                assignee = StringHelper.GetString("Common.Unassigned");
            }
            var summary = StringHelper.Format("Ticket.CurrentAssignee", assignee);
            if (ticket.Status == "종료")
            {
                summary = StringHelper.GetString("Ticket.ReviewPassed");
            }
            if (ticket.PlanText.Length > 0)
            {
                summary = $"{ticket.PlanText}     ·     {summary}";
            }
            if (ticket.FoundBuild.Length > 0)
            {
                summary += $"     ·     {StringHelper.Format("Ticket.FoundBuildValue", ticket.FoundBuild)}";
            }
            if (ticket.FixedBuild.Length > 0)
            {
                summary += $"     ·     {StringHelper.Format("Ticket.FixedBuildValue", ticket.FixedBuild)}";
            }
            summary = $"{ticket.ProjectName}     ·     {summary}";
            Summary.Text = summary;
            ToolTip.SetTip(Summary, summary);
            Advance.Content = TicketEditor.ActionLabel(ticket);
            Actual.Text = Display(ticket.Actual);
            Steps.Text = Display(ticket.Steps);
            Expected.Text = Display(ticket.Expected);
            Fix.Text = ticket.Fix;
            FixPanel.IsVisible = ticket.Fix.Length > 0;
            Review.Text = ticket.Review;
            ReviewPanel.IsVisible = ticket.Review.Length > 0;
            History.Text = Display(ticket.History);
            var hasBefore = ticket.Before.Count > 0;
            var hasAfter = ticket.After.Count > 0;
            EvidencePanel.IsVisible = ticket.Before.Count + ticket.After.Count > 0;
            Before.IsVisible = hasBefore;
            After.IsVisible = hasAfter;
            Grid.SetColumnSpan(Before, 2);
            Grid.SetColumn(After, 0);
            Grid.SetColumnSpan(After, 2);
            if (hasBefore == true)
            {
                Grid.SetColumn(After, 1);
                Grid.SetColumnSpan(After, 1);
            }
            if (hasAfter == true)
            {
                Grid.SetColumnSpan(Before, 1);
            }
            Before.ShowFiles(StringHelper.GetString("Common.Before"), ticket.Before, false);
            After.ShowFiles(StringHelper.GetString("Common.After"), ticket.After, false);
            ArrangeOverview();
            DetailScroll.Offset = default;
        }

        private void ShowTicketDetails()
        {
            WorkCardPanel.IsVisible = false;
            WorkCardButton.IsVisible = true;
            DetailScroll.IsVisible = true;
        }

        private void ToggleWorkCard(object sender, RoutedEventArgs arguments)
        {
            if (WorkCardPanel.IsVisible == true)
            {
                ShowTicketDetails();
                WorkCardButton.Focus();
                return;
            }
            if (Tickets.SelectedItem is not Ticket ticket)
            {
                return;
            }
            List<string> missing = new();
            WorkCardText.Text = ticket.CreateWorkCard(_store.DirectoryPath, missing);
            WorkCardHint.Text = StringHelper.GetString("WorkCard.CopyHint");
            if (missing.Count > 0)
            {
                WorkCardHint.Text = StringHelper.Format("WorkCard.Missing", string.Join(", ", missing));
            }
            ToolTip.SetTip(WorkCardHint, WorkCardHint.Text);
            CopyNotice.Text = string.Empty;
            DetailScroll.IsVisible = false;
            WorkCardButton.IsVisible = false;
            WorkCardPanel.IsVisible = true;
            WorkCardScroll.Offset = default;
        }

        private async void CopyWorkCard(object sender, RoutedEventArgs arguments)
        {
            if (Clipboard == null)
            {
                CopyNotice.Text = StringHelper.GetString("WorkCard.CopyManually");
                return;
            }
            CopyWorkCardButton.IsEnabled = false;
            try
            {
                await Clipboard.SetTextAsync(WorkCardText.Text);
                CopyNotice.Text = StringHelper.GetString("WorkCard.Copied");
            }
            catch (Exception)
            {
                CopyNotice.Text = StringHelper.GetString("WorkCard.CopyFailed");
            }
            finally
            {
                CopyWorkCardButton.IsEnabled = true;
            }
        }

        private static string Display(string value)
        {
            if (value.Length == 0)
            {
                return StringHelper.GetString("Common.NotEntered");
            }
            return value;
        }

        private void NewTicket(object sender, RoutedEventArgs arguments)
        {
            if (EmptyProjects.IsVisible)
            {
                AddProject(sender, arguments);
                return;
            }
            Ticket draft = new() { ProjectName = SelectedProject, GroupName = SelectedTeam, Stages = _stages, People = _people };
            if (TicketFilters.IsVisible == true)
            {
                if (SelectedMilestone != null)
                {
                    draft.Milestone = SelectedMilestone;
                    draft.ProjectName = SelectedMilestone.ProjectName;
                }
            }
            OpenEditor(draft, false);
        }

        private void OpenCard(object sender, RoutedEventArgs arguments)
        {
            if (sender is Button { DataContext: Ticket ticket })
            {
                OpenEditor(ticket.Copy(), false);
            }
        }

        private void EditTicket(object sender, RoutedEventArgs arguments)
        {
            OpenSelected(false);
        }

        private void AdvanceTicket(object sender, RoutedEventArgs arguments)
        {
            OpenSelected(true);
        }

        private void OpenSelected(bool advance)
        {
            if (Tickets.SelectedItem is Ticket ticket)
            {
                OpenEditor(ticket.Copy(), advance);
            }
        }

        private async void OpenEditor(Ticket draft, bool advance)
        {
            if (!ContentArea.IsEnabled)
            {
                return;
            }
            if (_editing == true)
            {
                return;
            }
            if (_loading == true)
            {
                return;
            }
            _editing = true;
            var isNew = draft.Number == 0;
            try
            {
                TicketEditor dialog = new(_store, draft, advance, _teams, _boardTeams, _projects, _milestones);
                dialog.Width = Math.Min(dialog.Width, Bounds.Width);
                dialog.Height = Math.Min(dialog.Height, Bounds.Height);
                var result = await dialog.ShowDialog<Ticket>(this);
                if (result != null)
                {
                    if (!MatchesProject(result.ProjectName))
                    {
                        ProjectFilter.SelectedItem = result.ProjectName;
                    }
                    if (MilestonePanel.IsVisible == true)
                    {
                        // 이 화면에는 나머지 필터가 적용되지 않는다. 보이지 않는 필터를 바꾸지 않는다.
                        await LoadBoard(_store, result);
                        return;
                    }
                    if (MatchesTeam(result.GroupName) == false)
                    {
                        TeamFilter.SelectedIndex = 0;
                    }
                    RevealFromViewer(result, isNew);
                    if (result.MatchesText(SearchBox.Text?.Trim()) == false)
                    {
                        SearchBox.Text = string.Empty;
                    }
                    if (SchedulePanel.IsVisible)
                    {
                        RevealTicketDates(result);
                        if (MatchesPeriod(result.StartDate, result.DueDate) == false)
                        {
                            DateFilter.SelectedIndex = 0;
                        }
                    }
                    else if (MatchesViewer(result) == true)
                    {
                        if (Matches(result) == false)
                        {
                            ResetTicketFilters();
                        }
                    }
                    await LoadBoard(_store, result);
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

        private void HandleKey(object sender, KeyEventArgs arguments)
        {
            if (_pressedBlock != null)
            {
                if (arguments.Key == Key.Escape)
                {
                    CancelPlacement();
                }
                arguments.Handled = true;
                return;
            }
            if (arguments.Key == Key.F5)
            {
                RefreshBoard(sender, arguments);
                arguments.Handled = true;
                return;
            }
            if (arguments.KeyModifiers != KeyModifiers.Control)
            {
                return;
            }
            if (arguments.Key == Key.N)
            {
                NewTicket(sender, arguments);
                arguments.Handled = true;
            }
            if (arguments.Key == Key.F)
            {
                SearchBox.Focus();
                SearchBox.SelectAll();
                arguments.Handled = true;
            }
        }
    }
}
