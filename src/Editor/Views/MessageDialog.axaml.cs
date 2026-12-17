using Avalonia.Controls;

namespace Editor.Views;

public partial class MessageDialog : Window
{
    public MessageDialog()
    {
        InitializeComponent();
        OkButton.Click += (_, _) => Close();
    }

    public string Message
    {
        set => MessageText.Text = value;
    }
}
