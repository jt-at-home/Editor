using Avalonia.Controls;

namespace Editor.Views;

public partial class DocumentTabHeader : UserControl
{
    public DocumentTabHeader()
    {
        InitializeComponent();
        CloseButton.Click += (_, _) => CloseRequested?.Invoke(this, EventArgs.Empty);
        ReloadButton.Click += (_, _) => ReloadRequested?.Invoke(this, EventArgs.Empty);
        PreviewButton.Click += (_, _) => PreviewRequested?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler? CloseRequested;

    public event EventHandler? PreviewRequested;

    public event EventHandler? ReloadRequested;

    public string Title
    {
        set => TitleText.Text = value;
    }

    public bool IsDirty
    {
        set => DirtyIndicator.IsVisible = value;
    }

    public bool IsPreviewAvailable
    {
        set => PreviewButton.IsVisible = value;
    }

    public void SetFileChange(bool changed, bool missing)
    {
        ReloadButton.IsVisible = changed;
        if (changed)
        {
            ToolTip.SetTip(
                ReloadButton,
                missing
                    ? "File deleted on disk. Click to reload."
                    : "File changed on disk. Click to reload.");
        }
    }

    public bool IsPreviewVisible
    {
        set => PreviewButton.Opacity = value ? 1.0 : 0.55;
    }

    public void SetPathToolTip(string path)
    {
        ToolTip.SetTip(TitleText, path);
    }
}
