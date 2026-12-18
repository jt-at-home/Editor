using Avalonia;
using Avalonia.Media;
using Editor.Core.Settings;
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
    private const double LiveMarkdownBaseFontSize = 14;
    private const string DefaultPreviewFontFamily = "Arial, 'Segoe UI', sans-serif";
    private const string PreviewFontFamilyResourceKey = "EditorPreviewFontFamily";

    // LiveMarkdown's MarkdownTextBlock style resolves FontFamily from a templated
    // ancestor, so setting MarkdownRenderer.FontFamily alone does not reach the
    // rendered document text. Styles/MarkdownPreview.axaml binds the text blocks
    // to this resource instead.

    private static readonly (string Key, double DefaultSize)[] PreviewFontSizes =
    [
        ("FontSizeS", 12.8),
        ("FontSizeM", 14),
        ("FontSizeL", 16),
        ("FontSizeXl", 18),
        ("FontSize2Xl", 20),
        ("FontSize3Xl", 24)
    ];

    private static bool _initialized;
    private static double _previewBaseFontSize = EditorSettings.DefaultFontSize;
    private static double _previewZoom = EditorSettings.DefaultZoom;
    private static string? _previewFontFamily;

    public static void SetPreviewTypography(EditorSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var normalized = settings.Normalize();
        _previewBaseFontSize = normalized.PreviewFontSize;
        _previewZoom = normalized.Zoom;
        _previewFontFamily = normalized.PreviewFontFamily;

        if (_initialized)
        {
            ApplyPreviewTypography();
        }
    }

    public static void EnsureInitialized()
    {
        if (_initialized)
        {
            return;
        }

        DeferredThemeLoader.EnsureStyle("avares://LiveMarkdown.Avalonia/Styles.axaml");
        DeferredThemeLoader.EnsureStyle("avares://LiveMarkdown.Avalonia.Mermaid/Styles.axaml");
        DeferredThemeLoader.EnsureStyle("avares://Editor/Styles/MarkdownPreview.axaml");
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

        ApplyPreviewTypography();
        _initialized = true;
    }

    private static void ApplyPreviewTypography()
    {
        if (Application.Current is not { } application)
        {
            return;
        }

        var scale = _previewBaseFontSize * _previewZoom / LiveMarkdownBaseFontSize;
        foreach (var (key, defaultSize) in PreviewFontSizes)
        {
            application.Resources[key] = defaultSize * scale;
        }

        application.Resources[PreviewFontFamilyResourceKey] = CreatePreviewFontFamily(_previewFontFamily);
    }

    private static FontFamily CreatePreviewFontFamily(string? family)
    {
        try
        {
            return new FontFamily(
                string.IsNullOrWhiteSpace(family) ? DefaultPreviewFontFamily : family);
        }
        catch (Exception)
        {
            return new FontFamily(DefaultPreviewFontFamily);
        }
    }
}
