using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Dignus.DependencyInjection.Extensions;
using Workboard.Core;

namespace Workboard
{
    public partial class App : Application
    {
        public override void Initialize()
        {
            AvaloniaXamlLoader.Load(this);
        }

        public override void OnFrameworkInitializationCompleted()
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                var serviceProvider = DbActorPool.CreateServices();
                var databasePool = serviceProvider.GetService<DbActorPool>();
                desktop.Exit += (_, _) => databasePool.Dispose();
                desktop.MainWindow = new MainWindow(GetWorkspace(desktop.Args), serviceProvider.GetService<DbActor>(), serviceProvider.GetService<DbActor>());
            }
            base.OnFrameworkInitializationCompleted();
        }

        private static string GetWorkspace(string[] arguments)
        {
            if (arguments is { Length: > 0 })
            {
                return Path.GetFullPath(arguments[0]);
            }
            DirectoryInfo directory = new(AppContext.BaseDirectory);
            while (directory != null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "Workboard.csproj")) == true)
                {
                    return Path.GetFullPath(Path.Combine(directory.FullName, "..", "Workspace"));
                }
                directory = directory.Parent;
            }
            return Path.Combine(AppContext.BaseDirectory, "Workspace");
        }
    }
}
