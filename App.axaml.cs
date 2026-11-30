using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using FS22ModSorter.ViewModels;
using FS22ModSorter.Views;

namespace FS22ModSorter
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
                var viewModel = new MainWindowViewModel();
                var window = new MainWindow { DataContext = viewModel };

                viewModel.SettingsDialog = () => SettingsWindow.ShowAsync(window, viewModel.Settings.Clone());

                desktop.MainWindow = window;
            }

            base.OnFrameworkInitializationCompleted();
        }
    }
}
