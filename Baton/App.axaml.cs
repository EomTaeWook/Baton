using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Baton.Localization;
using DataContainer.Generated;

namespace Baton
{
    public partial class App : Application
    {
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
                desktop.MainWindow = new MainWindow(GetWorkspace(desktop.Args));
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
                if (File.Exists(Path.Combine(directory.FullName, "Baton.csproj")) == true)
                {
                    return Path.GetFullPath(Path.Combine(directory.FullName, "..", "Workspace"));
                }
                directory = directory.Parent;
            }
            return Path.Combine(AppContext.BaseDirectory, "Workspace");
        }
    }
}
