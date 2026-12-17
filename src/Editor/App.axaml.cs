using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Editor.Views;
using LiveMarkdown.Avalonia;

namespace Editor;

public partial class App : Application
{
    public override void Initialize()
    {
        ConfigureMarkdownPreview();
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

    private static void ConfigureMarkdownPreview()
    {
        MarkdownRenderer.ConfigurePipeline += pipeline => pipeline.UseMermaid();
        MarkdownNode.Register<MermaidBlockNode>();
        AsyncImageLoader.DefaultDecoders =
        [
            SvgImageDecoder.Shared,
            DefaultBitmapDecoder.Shared
        ];
    }
}
