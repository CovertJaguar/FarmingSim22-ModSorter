using System;
using System.Linq;
using Avalonia;

namespace FS22ModSorter
{
    internal static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                try
                {
                    System.IO.File.WriteAllText(
                        System.IO.Path.Combine(AppContext.BaseDirectory, "error.log"),
                        e.ExceptionObject != null ? e.ExceptionObject.ToString() : "unknown error");
                }
                catch { }
            };

            if (args.Any(a => string.Equals(a, "--scan", StringComparison.OrdinalIgnoreCase)))
            {
                ConsoleRunner.RunScan(args);
                return;
            }

            if (args.Any(a => string.Equals(a, "--saves", StringComparison.OrdinalIgnoreCase)))
            {
                ConsoleRunner.RunSaves(args);
                return;
            }

            if (args.Any(a => string.Equals(a, "--image", StringComparison.OrdinalIgnoreCase)))
            {
                ConsoleRunner.RunImageTest(args);
                return;
            }

            App.StartApiServer = !args.Any(a => string.Equals(a, "--no-api", StringComparison.OrdinalIgnoreCase));

            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }

        public static AppBuilder BuildAvaloniaApp()
        {
            return AppBuilder.Configure<App>()
                .UsePlatformDetect()
                .WithInterFont()
                .LogToTrace();
        }
    }
}
