using Avalonia.Controls;

namespace Editor.Views;

public enum SaveChangesChoice
{
    Cancel,
    Save,
    Discard
}

public partial class SaveChangesDialog : Window
{
    public SaveChangesDialog()
    {
        InitializeComponent();

        SaveButton.Click += (_, _) => Close(SaveChangesChoice.Save);
        DiscardButton.Click += (_, _) => Close(SaveChangesChoice.Discard);
        CancelButton.Click += (_, _) => Close(SaveChangesChoice.Cancel);
    }

    public string Message
    {
        set => MessageText.Text = value;
    }

    public string SaveLabel
    {
        set => SaveButton.Content = value;
    }

    public string DiscardLabel
    {
        set => DiscardButton.Content = value;
    }
}
