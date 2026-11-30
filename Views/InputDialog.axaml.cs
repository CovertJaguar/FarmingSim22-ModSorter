using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace FS22ModSorter.Views
{
    /// <summary>Small single-line text prompt, used to name a new profile.</summary>
    public partial class InputDialog : Window
    {
        public InputDialog()
        {
            InitializeComponent();
        }

        public static async Task<string> ShowAsync(Window owner, string title, string prompt, string initial)
        {
            var dialog = new InputDialog { Title = title };

            dialog.FindControl<TextBlock>("PromptText").Text = prompt;

            var box = dialog.FindControl<TextBox>("ValueBox");
            box.Text = initial ?? string.Empty;
            box.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    e.Handled = true;
                    dialog.Submit();
                }
                else if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    dialog.Close(null);
                }
            };

            return await dialog.ShowDialog<string>(owner);
        }

        protected override void OnOpened(EventArgs e)
        {
            base.OnOpened(e);

            var box = this.FindControl<TextBox>("ValueBox");
            box.Focus();
            box.SelectAll();
        }

        private void OnOk(object sender, RoutedEventArgs e)
        {
            Submit();
        }

        private void OnCancel(object sender, RoutedEventArgs e)
        {
            Close(null);
        }

        private void Submit()
        {
            string value = (this.FindControl<TextBox>("ValueBox").Text ?? string.Empty).Trim();

            if (value.Length == 0)
            {
                var error = this.FindControl<TextBlock>("ErrorText");
                error.Text = "Enter a name.";
                error.IsVisible = true;
                return;
            }

            Close(value);
        }
    }
}
