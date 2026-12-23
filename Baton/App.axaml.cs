using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;
using Baton.Core;
using Baton.Localization;
using Baton.Server.Internals;
using Baton.Updates;
using DataContainer.Generated;

namespace Baton
{
    public partial class App : Application
    {
        private IClassicDesktopStyleApplicationLifetime _desktop;
        private ServerController _teamServer;
        private MainWindow _window;
        private TrayIcon _trayIcon;

        // 앱이 끝난 뒤 설치할 새 버전이다.
        internal PreparedUpdate Update { get; private set; }

        public override void Initialize()
        {
            AvaloniaXamlLoader.Load(this);
            // axaml은 StaticResource로 문구를 읽으므로 창을 만들기 전에 등록한다.
            DefinitionDataLoader.Load();
            foreach (var definition in DefinitionContainer<StringDefinition>.Values)
            {
                Resources[definition.Name] = definition.Kor;
            }
        }

        public override void OnFrameworkInitializationCompleted()
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                _desktop = desktop;
                Start(desktop.Args ?? []);
            }
            base.OnFrameworkInitializationCompleted();
        }

        private void Start(string[] arguments)
        {
            var directory = arguments.FirstOrDefault(argument => argument != Program.BackgroundOption) ?? string.Empty;
            // 다른 PC의 접속을 받는 동안에는 창을 닫아도 트레이에 남는다.
            _desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            _desktop.ShutdownRequested += KeepSwitchingDatabase;
            _desktop.Exit += (_, _) => StopServers();
            _teamServer = new();
            WindowIcon icon = new(AssetLoader.Open(new Uri("avares://Baton/Assets/Baton.ico")));
            var workspace = GetWorkspace(directory, out var folderFailure);
            _window = new(workspace, _teamServer, folderFailure) { Icon = icon };
            // 창이 닫히는 도중이므로 그 처리가 끝난 뒤 종료한다.
            _window.Closed += (_, _) => Dispatcher.UIThread.Post(() => _desktop.Shutdown());
            CreateTrayIcon(icon);
            _teamServer.Changed += ShowTeamServer;
            if (Program.ShowRequest != null)
            {
                ThreadPool.RegisterWaitForSingleObject(Program.ShowRequest, (_, _) => Dispatcher.UIThread.Post(ShowWindow), null, Timeout.Infinite, false);
            }
            if (directory.Length == 0)
            {
                ResumeTeamServer();
            }
            if (arguments.Contains(Program.BackgroundOption) == false)
            {
                ShowWindow();
            }
        }

        // 지난번에 허용한 채로 끝냈으면 다시 허용한다.
        private async void ResumeTeamServer()
        {
            if (_teamServer.Settings.IsEnabled == true)
            {
                await _teamServer.StartAsync(_teamServer.Settings.DirectoryPath, _teamServer.Settings.Port);
            }
        }

        // 이관 도중 끝나면 MySQL에 임시 테이블이 남는다.
        private void KeepSwitchingDatabase(object sender, ShutdownRequestedEventArgs arguments)
        {
            if (_teamServer.IsSwitchingDatabase == true)
            {
                arguments.Cancel = true;
            }
        }

        // 접속을 받는 동안에도 트레이에 남지 않고 끝낸다. 실행 파일은 서버까지 모두 닫힌 뒤에 바꾼다. 끝낼 수 없으면 받은 파일을 버리고 false를 돌려준다.
        internal bool ExitForUpdate(PreparedUpdate update)
        {
            UpdateLog.Write(AppContext.BaseDirectory, UpdateStep.Exit);
            Update = update;
            if (_desktop.TryShutdown() == true)
            {
                return true;
            }
            Update = null;
            UpdateInstaller.Discard(update, UpdateStep.Failed, $"Shutdown refused. Windows: {string.Join(", ", _desktop.Windows.Select(window => window.GetType().Name))}");
            return false;
        }

        private void StopServers()
        {
            _teamServer.Shutdown();
            LocalServer.StopAll();
        }

        private void CreateTrayIcon(WindowIcon icon)
        {
            NativeMenuItem openItem = new(StringHelper.GetString("TeamServer.Open"));
            openItem.Click += (_, _) => ShowWindow();
            NativeMenuItem exitItem = new(StringHelper.GetString("TeamServer.Exit"));
            exitItem.Click += (_, _) => _desktop.TryShutdown();
            _trayIcon = new() { Icon = icon, IsVisible = false, ToolTipText = StringHelper.GetString("TeamServer.TrayTip"), Menu = new() { openItem, new NativeMenuItemSeparator(), exitItem } };
            _trayIcon.Clicked += (_, _) => ShowWindow();
            TrayIcon.SetIcons(this, new() { _trayIcon });
        }

        private void ShowTeamServer()
        {
            _trayIcon.IsVisible = _teamServer.Status != ServerStatus.Stopped;
            // 창 없이 켰거나 창을 닫은 뒤에 문제가 생기면 창을 열어 알린다.
            if (_window.IsVisible == true)
            {
                return;
            }
            if (_teamServer.Failure.Length + _teamServer.BoardFailure.Length > 0)
            {
                ShowWindow();
            }
        }

        private void ShowWindow()
        {
            _window.Show();
            if (_window.WindowState == WindowState.Minimized)
            {
                _window.WindowState = WindowState.Normal;
            }
            _window.Activate();
        }

        // 저장한 작업 폴더를 읽지 못해 다른 폴더를 열면 그 이유를 failure에 담는다.
        private string GetWorkspace(string directory, out string failure)
        {
            failure = string.Empty;
            if (directory.Length > 0)
            {
                return Path.GetFullPath(directory);
            }
            var selected = WorkspaceSelection.Load(out failure);
            if (selected.Length > 0)
            {
                return selected;
            }
            if (_teamServer.Settings.IsEnabled == true)
            {
                // 없어진 폴더를 열면 그 자리에 빈 보드가 생긴다.
                if (Directory.Exists(_teamServer.Settings.DirectoryPath) == true)
                {
                    return _teamServer.Settings.DirectoryPath;
                }
            }
            DirectoryInfo parent = new(AppContext.BaseDirectory);
            while (parent != null)
            {
                if (File.Exists(Path.Combine(parent.FullName, "Baton.csproj")) == true)
                {
                    return Path.GetFullPath(Path.Combine(parent.FullName, "..", "Workspace"));
                }
                parent = parent.Parent;
            }
            return DefaultWorkspace.DirectoryPath;
        }
    }
}
