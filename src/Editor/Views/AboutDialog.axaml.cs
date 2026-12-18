using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Editor.Services;

namespace Editor.Views;

public partial class AboutDialog : Window
{
    public AboutDialog()
    {
        InitializeComponent();
        AppNameText.Text = AppInfo.Name;
        VersionText.Text = $"Version {AppInfo.Version}";
        DescriptionText.Text = AppInfo.Description;
        CreditsText.Text = AppInfo.Credits;
        CopyrightText.Text = AppInfo.Copyright;
        RepositoryLink.NavigateUri = new Uri(AppInfo.RepositoryUrl);
        ReleasesLink.NavigateUri = new Uri(AppInfo.ReleasesUrl);
        IssuesLink.NavigateUri = new Uri(AppInfo.IssuesUrl);
        LicenseLink.NavigateUri = new Uri(AppInfo.LicenseUrl);
        AppIcon.Source = LoadIcon();
        CloseButton.Click += (_, _) => Close();
        Opened += (_, _) => CloseButton.Focus();
    }

    private static Bitmap LoadIcon()
    {
        var isDark = Application.Current?.ActualThemeVariant == ThemeVariant.Dark;
        var uri = new Uri(isDark
            ? "avares://Editor/Assets/editor-dark.png"
            : "avares://Editor/Assets/editor-light.png");
        using var stream = AssetLoader.Open(uri);
        return new Bitmap(stream);
    }
}
