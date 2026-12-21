using Avalonia;

namespace Workboard
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] arguments)
        {
            AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(arguments);
        }
    }
}
