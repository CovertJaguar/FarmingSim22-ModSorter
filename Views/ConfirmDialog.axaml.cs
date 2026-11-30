using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace FS22ModSorter.Views
{
    /// <summary>Confirmation prompt with Cancel plus one or two action buttons.</summary>
    public partial class ConfirmDialog : Window
    {
        public ConfirmDialog()
        {
            InitializeComponent();
        }

        public static async Task<DialogChoice> ShowAsync(Window owner, string title, string message,
                                                          string primaryText, string secondaryText)
        {
            var dialog = new ConfirmDialog { Title = title };

            dialog.FindControl<TextBlock>("MessageText").Text = message;

            var primary = dialog.FindControl<Button>("PrimaryButton");
            primary.Content = string.IsNullOrWhiteSpace(primaryText) ? "OK" : primaryText;
            primary.IsDefault = true;

            dialog.FindControl<Button>("CancelButton").IsCancel = true;

            if (!string.IsNullOrWhiteSpace(secondaryText))
            {
                var secondary = dialog.FindControl<Button>("SecondaryButton");
                secondary.Content = secondaryText;
                secondary.IsVisible = true;
            }

            return await dialog.ShowDialog<DialogChoice>(owner);
        }

        private void OnPrimary(object sender, RoutedEventArgs e)
        {
            Close(DialogChoice.Primary);
        }

        private void OnSecondary(object sender, RoutedEventArgs e)
        {
            Close(DialogChoice.Secondary);
        }

        private void OnCancel(object sender, RoutedEventArgs e)
        {
            Close(DialogChoice.Cancel);
        }
    }
}
