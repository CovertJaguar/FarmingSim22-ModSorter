using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Avalonia;

namespace FS22ModSorter
{
    internal static class Program
    {
        private static Mutex _instanceMutex;

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int MessageBox(IntPtr hWnd, string text, string caption, uint type);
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

            // Only one window may own the mod folders: two instances would each keep
            // their own in-memory paths and fight over moved files.
            bool createdNew;
            _instanceMutex = new Mutex(true, @"Local\FS22ModSorter.SingleInstance", out createdNew);
            if (!createdNew)
            {
                Process existing = Process.GetProcessesByName("FS22ModSorter")
                    .FirstOrDefault(p => p.Id != Process.GetCurrentProcess().Id && p.MainWindowHandle != IntPtr.Zero);

                if (existing != null)
                {
                    SetForegroundWindow(existing.MainWindowHandle);
                }

                MessageBox(IntPtr.Zero,
                    "FS22 Mod Sorter is already running. Use the existing window so both views stay in sync.",
                    "FS22 Mod Sorter", 0x40);
                return;
            }

            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
            GC.KeepAlive(_instanceMutex);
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
