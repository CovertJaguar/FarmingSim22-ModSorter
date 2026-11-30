using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using FS22ModSorter.ViewModels;
using FS22ModSorter.Views;

namespace FS22ModSorter
{
    public partial class App : Application
    {
        private ApiServer _apiServer;

        /// <summary>Set to false by --no-api to skip the embedded HTTP server.</summary>
        public static bool StartApiServer { get; set; } = true;

        public override void Initialize()
        {
            AvaloniaXamlLoader.Load(this);
        }

        public override void OnFrameworkInitializationCompleted()
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                var viewModel = new MainWindowViewModel();
                var window = new MainWindow { DataContext = viewModel };

                viewModel.SettingsDialog = () => SettingsWindow.ShowAsync(window, viewModel.Settings.Clone());
                viewModel.ProfileNameDialog = suggested => InputDialog.ShowAsync(window, "New profile",
                    "Name for the new profile. The mods enabled right now are saved under it.", suggested);
                viewModel.ChoiceDialog = (title, message, primary, secondary) =>
                    ConfirmDialog.ShowAsync(window, title, message, primary, secondary);

                desktop.MainWindow = window;

                if (StartApiServer)
                {
                    _apiServer = new ApiServer(viewModel);
                    _ = StartApiAsync(_apiServer, viewModel);

                    desktop.Exit += (_, _) => _apiServer.Stop();
                }
            }

            base.OnFrameworkInitializationCompleted();
        }

        private static async Task StartApiAsync(ApiServer server, MainWindowViewModel viewModel)
        {
            try
            {
                await server.StartAsync();
            }
            catch (Exception ex)
            {
                Dispatcher.UIThread.Post(() =>
                    viewModel.SetStatus("HTTP API failed to start on " + ApiServer.BaseUrl +
                                        " (is port 5123 already in use?): " + ex.Message));
            }
        }
    }
}
