using LiveMarkdown.Avalonia;
using Markdig.Extensions.AutoIdentifiers;

namespace Editor.Views;

/// <summary>
/// Lazy registration for the Markdown renderer stack. This is intentionally
/// separate from App startup so LiveMarkdown, Mermaid and Svg.Skia are not
/// loaded until a preview is actually shown.
/// </summary>
internal static class MarkdownPreviewRuntime
{
    private static bool _initialized;

    public static void EnsureInitialized()
    {
        if (_initialized)
        {
            return;
        }

        DeferredThemeLoader.EnsureStyle("avares://LiveMarkdown.Avalonia/Styles.axaml");
        DeferredThemeLoader.EnsureStyle("avares://LiveMarkdown.Avalonia.Mermaid/Styles.axaml");
        DeferredThemeLoader.EnsureResources("avares://LiveMarkdown.Avalonia/Defaults.axaml");

        MarkdownRenderer.ConfigurePipeline += pipeline =>
        {
            // Use GitHub-compatible heading IDs so links such as #my-heading work
            // consistently. The extension is present from UseAdvancedExtensions;
            // replace it to opt into the GitHub slug rules.
            pipeline.Extensions.ReplaceOrAdd<AutoIdentifierExtension>(
                new AutoIdentifierExtension(AutoIdentifierOptions.GitHub | AutoIdentifierOptions.AutoLink));
            pipeline.UseMermaid();
        };
        MarkdownNode.Edit(builder => builder
            .Unregister<LineBreakInlineNode>()
            .Register<PreviewLineBreakNode>());
        MarkdownNode.Register<MermaidBlockNode>();
        AsyncImageLoader.DefaultDecoders =
        [
            SvgImageDecoder.Shared,
            DefaultBitmapDecoder.Shared
        ];

        _initialized = true;
    }
}
