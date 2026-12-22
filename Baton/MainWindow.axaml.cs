using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Baton.Core;
using Baton.Localization;
using Baton.Updates;

namespace Baton
{
    public partial class MainWindow : Window
    {
        private readonly ServerController _teamServer;
        // 저장한 작업 폴더를 읽지 못한 이유다. 서버 선택 창에서 폴더를 확정해 다시 저장할 때까지 남는다.
        private string _folderFailure = string.Empty;
        private BoardClient _store;
        private string _loadedSource = string.Empty;
        private List<Ticket> _tickets = new();
        private List<BoardProject> _projects = new();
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
            VersionItem.Header = StringHelper.Format("App.Version", typeof(MainWindow).Assembly.GetName().Version.ToString(3));
            _store = new(directory, new ConnectionSelection());
            StatusFilter.ItemsSource = new[] { StringHelper.GetString("Filter.AllStages") }.Concat(Ticket.Statuses.Select(Ticket.StageLabelFor)).ToArray();
            PriorityFilter.ItemsSource = new[] { StringHelper.GetString("Filter.AllPriorities") }.Concat(Ticket.Priorities).ToArray();
            StatusFilter.SelectedIndex = 0;
            PriorityFilter.SelectedIndex = 0;
            SearchBox.TextChanged += FilterChanged;
            StatusFilter.SelectionChanged += FilterChanged;
            PriorityFilter.SelectionChanged += FilterChanged;
            BuildFilter.SelectionChanged += FilterChanged;
            TicketSort.SelectionChanged += (_, _) => ShowTickets((Tickets.SelectedItem as Ticket)?.Number ?? 0);
            ProjectFilter.SelectionChanged += ProjectChanged;
            TeamFilter.SelectionChanged += FilterChanged;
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
            AddProjectButton.IsEnabled = available;
            EmptyProjects.IsVisible = false;
            if (_projects.Count == 0)
            {
                EmptyProjects.IsVisible = available;
                available = false;
            }
            ProjectFilter.IsEnabled = available;
            TeamFilter.IsEnabled = available;
            FilterBar.IsEnabled = available;
            ContentArea.IsVisible = available;
            ContentArea.IsEnabled = available;
            NewTicketButton.IsEnabled = available;
            NewScheduleButton.IsEnabled = available;
        }

        private async void ChooseServer(object sender, RoutedEventArgs arguments)
        {
            if (_editing)
            {
                return;
            }
            _editing = true;
            try
            {
                ServerDialog dialog = new(_store, _teamServer);
                dialog.Height = Math.Min(dialog.Height, Bounds.Height);
                var target = await dialog.ShowDialog<BoardClient>(this);
                if (target != null)
                {
                    await LoadBoard(target, isChosen: true);
                    return;
                }
                if (dialog.DatabaseChanged == true)
                {
                    await LoadBoard(_store);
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
                var (items, schedules, projects) = await store.RunAsync(() => store.LoadBoardData(errors));
                if (store.Source != _loadedSource)
                {
                    _firstDay = Monday();
                    ResetWorkerSelection();
                    ResetFilters();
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
                ProjectFilter.ItemsSource = new[] { StringHelper.GetString("Filter.AllProjects") }.Concat(_projects.Select(project => project.Name)).ToArray();
                ProjectFilter.SelectedIndex = _projects.FindIndex(project => string.Equals(project.Name, selectedProject, StringComparison.OrdinalIgnoreCase)) + 1;
                ShowProjectPath();
                SetDataAvailable(true);
                _tickets = items.OrderBy(ticket => ticket.Number).ToList();
                _schedules = schedules;
                UpdateTeamChoices();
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

        private void ShowServerName()
        {
            ServerButton.Content = StringHelper.GetString("Server.LocalButton");
            ToolTip.SetTip(ServerButton, $"{_store.Label}\n{_store.WorkspacePath}");
            if (_teamServer.IsSharing(_store.WorkspacePath) == true)
            {
                ServerButton.Content = StringHelper.GetString("Server.SharedButton");
            }
            if (_store.Connection.IsRemote)
            {
                ServerButton.Content = StringHelper.GetString("Server.RemoteButton");
                ToolTip.SetTip(ServerButton, _store.Label);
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
            CancelPlacement();
            ResetWorkerSelection();
            ShowProjectPath();
            UpdateUndoButton();
            FilterChanged(sender, arguments);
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

        private void ShowLicenses(object sender, RoutedEventArgs arguments)
        {
            try
            {
                LicenseText.Open();
            }
            catch (Exception exception)
            {
                ShowError(exception);
            }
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
                ShowTickets((Tickets.SelectedItem as Ticket)?.Number ?? 0);
            }
        }

        private void ClearFilters(object sender, RoutedEventArgs arguments)
        {
            ResetFilters();
            ShowTickets(0);
        }

        private void ResetFilters()
        {
            SearchBox.Text = string.Empty;
            ProjectFilter.SelectedIndex = 0;
            TeamFilter.SelectedIndex = 0;
            DateFilter.SelectedIndex = 0;
            ResetTicketFilters();
        }

        private void ResetTicketFilters()
        {
            StatusFilter.SelectedIndex = 0;
            PriorityFilter.SelectedIndex = 0;
            BuildFilter.SelectedIndex = 0;
        }

        private bool Matches(Ticket ticket)
        {
            if (MatchesTeam(ticket.GroupName) == false)
            {
                return false;
            }
            if (StatusFilter.SelectedIndex > 0)
            {
                if (ticket.StageLabel != StatusFilter.SelectedItem as string)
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
            BoardMode.Classes.Set("chosen", BoardPanel.IsVisible);
            ListMode.Classes.Set("chosen", ListPanel.IsVisible);
            ScheduleMode.Classes.Set("chosen", SchedulePanel.IsVisible);
            StatusFilter.IsVisible = ListPanel.IsVisible;
            PriorityFilter.IsVisible = mode != ScheduleMode;
            BuildFilter.IsVisible = mode != ScheduleMode;
            TicketSort.IsVisible = mode != ScheduleMode;
            ScheduleActions.IsVisible = SchedulePanel.IsVisible;
            Grid.SetColumnSpan(SearchBox, SchedulePanel.IsVisible ? 4 : 1);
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

        private void FillBoard(List<Ticket> filtered)
        {
            BoardPanel.Children.Clear();
            string[] colors = ["#8995AB", "#3574D4", "#7054C8", "#D98C14", "#199C79"];
            for (var index = 0; index < Ticket.Statuses.Length; index++)
            {
                var status = Ticket.Statuses[index];
                var items = filtered.Where(ticket => ticket.Status == status).ToList();
                BoardPanel.ColumnDefinitions[index].MinWidth = 134;
                Grid column = new() { RowDefinitions = new("Auto,*"), RowSpacing = 12 };
                Grid.SetColumn(column, index);
                StackPanel heading = new() { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8, Margin = new(5, 6, 0, 2) };
                heading.Children.Add(new Border { Background = Brush.Parse(colors[index]), CornerRadius = new(5), Width = 10, Height = 10 });
                heading.Children.Add(new TextBlock { Text = Ticket.StageLabelFor(status), Classes = { "section" } });
                heading.Children.Add(new TextBlock { Text = items.Count.ToString(), Classes = { "caption" }, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center });
                column.Children.Add(heading);
                if (items.Count == 0)
                {
                    BoardPanel.ColumnDefinitions[index].Width = new GridLength(1, GridUnitType.Star);
                    Border empty = new() { Background = Brush.Parse("#EBEEF4"), CornerRadius = new(9), Padding = new(8, 22), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
                    empty.Child = new TextBlock { Text = StringHelper.GetString("Ticket.EmptyStage"), Foreground = Brushes.SlateGray, TextAlignment = TextAlignment.Center };
                    Grid.SetRow(empty, 1);
                    column.Children.Add(empty);
                }
                else
                {
                    BoardPanel.ColumnDefinitions[index].Width = new GridLength(2, GridUnitType.Star);
                    ItemsControl cards = new() { ItemsSource = items, ItemTemplate = (IDataTemplate)Resources["BoardCard"] };
                    ScrollViewer scroll = new() { Content = cards };
                    Grid.SetRow(scroll, 1);
                    column.Children.Add(scroll);
                }
                BoardPanel.Children.Add(column);
            }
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
            if (ticket.TeamAndDates.Length > 0)
            {
                summary = $"{ticket.TeamAndDates}     ·     {summary}";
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
            Advance.Content = TicketEditor.ActionLabel(ticket.Status);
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
            OpenEditor(new Ticket { ProjectName = SelectedProject, GroupName = SelectedTeam }, false);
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
            try
            {
                TicketEditor dialog = new(_store, draft, advance, _teams, _projects);
                dialog.Width = Math.Min(dialog.Width, Bounds.Width);
                dialog.Height = Math.Min(dialog.Height, Bounds.Height);
                var result = await dialog.ShowDialog<Ticket>(this);
                if (result != null)
                {
                    if (!MatchesProject(result.ProjectName))
                    {
                        ProjectFilter.SelectedItem = result.ProjectName;
                    }
                    if (MatchesTeam(result.GroupName) == false)
                    {
                        TeamFilter.SelectedIndex = 0;
                    }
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
                    else if (Matches(result) == false)
                    {
                        ResetTicketFilters();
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
