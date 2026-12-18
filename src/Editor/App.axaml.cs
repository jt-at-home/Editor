using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Editor.Views;

namespace Editor;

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
            var startupFiles = desktop.Args ?? Array.Empty<string>();
            desktop.MainWindow = new MainWindow(startupFiles);
        }

        base.OnFrameworkInitializationCompleted();
    }
}
