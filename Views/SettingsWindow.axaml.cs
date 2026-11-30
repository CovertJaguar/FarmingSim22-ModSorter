using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace FS22ModSorter.Views
{
    public partial class SettingsWindow : Window
    {
        public SettingsWindow()
        {
            InitializeComponent();
        }

        public SettingsWindow(AppSettings current) : this()
        {
            this.FindControl<TextBox>("GameFolderBox").Text = current.GameFolder;
            this.FindControl<TextBox>("DisabledBox").Text = current.DisabledModsFolder;
        }

        public static async Task<AppSettings> ShowAsync(Window owner, AppSettings current)
        {
            var window = new SettingsWindow(current);
            return await window.ShowDialog<AppSettings>(owner);
        }

        private async void OnBrowseGame(object sender, RoutedEventArgs e)
        {
            string folder = await PickFolderAsync("Select the FS22 profile folder (contains mods\\)");
            if (!string.IsNullOrEmpty(folder))
            {
                this.FindControl<TextBox>("GameFolderBox").Text = folder;

                var disabled = this.FindControl<TextBox>("DisabledBox");
                if (string.IsNullOrWhiteSpace(disabled.Text))
                {
                    disabled.Text = Path.Combine(folder, "mods_disabled");
                }
            }
        }

        private async void OnBrowseDisabled(object sender, RoutedEventArgs e)
        {
            string folder = await PickFolderAsync("Select the folder for disabled mods");
            if (!string.IsNullOrEmpty(folder))
            {
                this.FindControl<TextBox>("DisabledBox").Text = folder;
            }
        }

        private async Task<string> PickFolderAsync(string title)
        {
            var options = new FolderPickerOpenOptions
            {
                Title = title,
                AllowMultiple = false
            };

            var result = await StorageProvider.OpenFolderPickerAsync(options);
            if (result == null || result.Count == 0) return null;
            return result[0].Path.LocalPath;
        }

        private void OnSave(object sender, RoutedEventArgs e)
        {
            string game = (this.FindControl<TextBox>("GameFolderBox").Text ?? "").Trim();
            string disabled = (this.FindControl<TextBox>("DisabledBox").Text ?? "").Trim();

            var error = this.FindControl<TextBlock>("ErrorText");

            if (string.IsNullOrEmpty(game))
            {
                error.Text = "Game profile folder is required.";
                error.IsVisible = true;
                return;
            }

            if (!Directory.Exists(Path.Combine(game, "mods")))
            {
                error.Text = "No 'mods' folder found under: " + game;
                error.IsVisible = true;
                return;
            }

            if (string.IsNullOrEmpty(disabled))
            {
                disabled = Path.Combine(game, "mods_disabled");
            }

            try
            {
                Directory.CreateDirectory(disabled);
            }
            catch (Exception ex)
            {
                error.Text = "Cannot create disabled folder: " + ex.Message;
                error.IsVisible = true;
                return;
            }

            Close(new AppSettings { GameFolder = game, DisabledModsFolder = disabled });
        }

        private void OnCancel(object sender, RoutedEventArgs e)
        {
            Close(null);
        }
    }
}
