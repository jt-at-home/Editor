using Avalonia.Controls;

namespace Editor.Views;

public partial class ConfirmationDialog : Window
{
    public ConfirmationDialog()
    {
        InitializeComponent();

        ConfirmButton.Click += (_, _) => Close(true);
        CancelButton.Click += (_, _) => Close(false);
        Opened += (_, _) => CancelButton.Focus();
    }

    public string Message
    {
        set => MessageText.Text = value;
    }

    public string ConfirmLabel
    {
        set => ConfirmButton.Content = value;
    }
}
