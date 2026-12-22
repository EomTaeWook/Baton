using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;
using Baton.Localization;
using DataContainer.Generated;

namespace Baton.TeamServer
{
    public partial class App : Application
    {
        private readonly NativeMenuItem _toggleItem = new();
        private readonly NativeMenuItem _exitItem = new();
        private IClassicDesktopStyleApplicationLifetime _desktop;
        private ServerController _controller;
        private MainWindow _window;
        private TrayIcon _trayIcon;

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
                Start(desktop.Args?.Contains(Program.BackgroundOption) == true);
            }
            base.OnFrameworkInitializationCompleted();
        }

        private async void Start(bool background)
        {
            // 창을 닫아도 서버가 실행되는 동안에는 트레이에 남는다.
            _desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            _desktop.ShutdownRequested += (_, arguments) => arguments.Cancel = _controller.IsSwitchingDatabase;
            _desktop.Exit += (_, _) => _controller.Shutdown();
            _controller = new();
            WindowIcon icon = new(AssetLoader.Open(new Uri("avares://Baton.TeamServer/Assets/Baton.ico")));
            _window = new(_controller, Exit) { Icon = icon };
            CreateTrayIcon(icon);
            _controller.Changed += ShowStatus;
            ShowStatus();
            ThreadPool.RegisterWaitForSingleObject(Program.ShowRequest, (_, _) => Dispatcher.UIThread.Post(ShowWindow), null, Timeout.Infinite, false);

            if (background == false)
            {
                ShowWindow();
            }
            if (_controller.IsConfigured == false)
            {
                ShowWindow();
                return;
            }
            await _controller.StartAsync(_controller.Settings);
        }

        private void CreateTrayIcon(WindowIcon icon)
        {
            NativeMenuItem openItem = new(StringHelper.GetString("TeamServer.Open"));
            openItem.Click += (_, _) => ShowWindow();
            _toggleItem.Click += (_, _) => ToggleServer();
            _exitItem.Header = StringHelper.GetString("TeamServer.Exit");
            _exitItem.Click += (_, _) => Exit();
            _trayIcon = new() { Icon = icon, Menu = new() { openItem, _toggleItem, new NativeMenuItemSeparator(), _exitItem } };
            _trayIcon.Clicked += (_, _) => ShowWindow();
            TrayIcon.SetIcons(this, new() { _trayIcon });
        }

        private void ShowStatus()
        {
            _trayIcon.ToolTipText = StringHelper.Format("TeamServer.TrayTip", StringHelper.GetString($"TeamServer.{_controller.Status}"));
            var running = _controller.Status == ServerStatus.Running;
            _toggleItem.Header = StringHelper.GetString("TeamServer.Start");
            if (running == true)
            {
                _toggleItem.Header = StringHelper.GetString("TeamServer.Stop");
            }
            _toggleItem.IsEnabled = _controller.Status is ServerStatus.Running or ServerStatus.Stopped;
            _exitItem.IsEnabled = true;
            if (_controller.IsSwitchingDatabase == true)
            {
                _toggleItem.IsEnabled = false;
                _exitItem.IsEnabled = false;
            }
            // 창 없이 켰거나 창을 닫은 뒤에 문제가 생기면 창을 열어 알린다.
            if (_window.IsVisible == true)
            {
                return;
            }
            if (_controller.Failure.Length + _controller.BoardFailure.Length > 0)
            {
                ShowWindow();
            }
        }

        private async void ToggleServer()
        {
            if (_controller.Status == ServerStatus.Running)
            {
                await _controller.StopAsync();
                return;
            }
            if (_controller.IsConfigured == false)
            {
                ShowWindow();
                return;
            }
            await _controller.StartAsync(_controller.Settings);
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

        private void Exit()
        {
            if (_controller.IsSwitchingDatabase == false)
            {
                // 창이 닫히는 도중에도 부르므로 그 처리가 끝난 뒤 종료한다.
                Dispatcher.UIThread.Post(() => _desktop.Shutdown());
            }
        }
    }
}
