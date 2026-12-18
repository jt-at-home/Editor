using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using LiveMarkdown.Avalonia;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Editor.Views;

/// <summary>
/// Owns the live Markdown renderer and its observable text builder. This type is
/// only constructed when a preview is first shown, keeping the renderer stack
/// lazy while the rest of the tab view is plain AvaloniaEdit.
/// </summary>
internal sealed class MarkdownPreviewHost : IDisposable
{
    private readonly ObservableStringBuilder _builder = new();
    private readonly MarkdownRenderer _renderer;
    private const string ImageSizeTitlePrefix = "editor-size:";

    private readonly Dictionary<MarkdownHeading, string> _headingIds = [];
    private readonly Dictionary<MarkdownImage, ImageSizeState> _imageSizes = [];
    private readonly IDisposable _headingHook;
    private readonly IDisposable _imageSizeHook;
    private string? _filePath;
    private bool _disposed;

    public MarkdownPreviewHost(string? imageBasePath, string? filePath)
    {
        MarkdownPreviewRuntime.EnsureInitialized();

        _filePath = filePath;
        _renderer = new MarkdownRenderer();
        _headingHook = _renderer.NodeHooks.Register<HeadingBlockNode>(
            afterUpdate: OnHeadingUpdated,
            cleanup: OnHeadingCleanup);
        _imageSizeHook = _renderer.NodeHooks.Register<LinkInlineNode>(
            afterUpdate: OnImageUpdated,
            cleanup: OnImageCleanup);
        _renderer.LinkClick += OnLinkClick;
        _renderer.ImageBasePath = imageBasePath;
        _renderer.MarkdownBuilder = _builder;
    }

    public event EventHandler<string>? FileLinkRequested;

    public Control View => _renderer;

    public void SetImageBasePath(string? imageBasePath)
    {
        _renderer.ImageBasePath = imageBasePath;
    }

    public void SetFilePath(string? filePath)
    {
        _filePath = filePath;
    }

    public void SetMarkdown(string text)
    {
        _builder.Clear();
        _builder.Append(MarkdownHtmlPreprocessor.Prepare(text));
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _renderer.LinkClick -= OnLinkClick;
        _headingHook.Dispose();
        _imageSizeHook.Dispose();
        foreach (var state in _imageSizes.Values)
        {
            state.Dispose();
        }

        _imageSizes.Clear();
        _headingIds.Clear();
    }

    private void OnHeadingUpdated(NodeAfterUpdateContext<HeadingBlockNode> context)
    {
        if (context.Node.Control is not MarkdownHeading heading)
        {
            return;
        }

        if (context.Result != NodeUpdateResult.Applied
            || context.Update.MarkdownObject is not HeadingBlock headingBlock)
        {
            _headingIds.Remove(heading);
            return;
        }

        var id = headingBlock.GetAttributes().Id;
        if (string.IsNullOrWhiteSpace(id))
        {
            _headingIds.Remove(heading);
        }
        else
        {
            _headingIds[heading] = id;
        }
    }

    private void OnHeadingCleanup(NodeHookContext<HeadingBlockNode> context)
    {
        if (context.Node.Control is MarkdownHeading heading)
        {
            _headingIds.Remove(heading);
        }
    }

    private void OnImageUpdated(NodeAfterUpdateContext<LinkInlineNode> context)
    {
        if (context.Node.Inline is not Link link
            || link.ImageContent is not MarkdownImage image)
        {
            return;
        }

        if (context.Result != NodeUpdateResult.Applied
            || context.Update.MarkdownObject is not LinkInline { IsImage: true } linkInline
            || !TryReadImageSize(linkInline.Title, out var width, out var height))
        {
            ClearImageSize(image);
            return;
        }

        if (!_imageSizes.TryGetValue(image, out var state))
        {
            state = new ImageSizeState(image);
            _imageSizes.Add(image, state);
        }

        state.Update(width, height);
    }

    private void OnImageCleanup(NodeHookContext<LinkInlineNode> context)
    {
        if (context.Node.Inline is Link { ImageContent: MarkdownImage image })
        {
            ClearImageSize(image);
        }
    }

    private void ClearImageSize(MarkdownImage image)
    {
        if (!_imageSizes.Remove(image, out var state))
        {
            return;
        }

        state.Dispose();
        image.Width = double.NaN;
        image.Height = double.NaN;
        image.Image.Width = double.NaN;
        image.Image.Height = double.NaN;
    }

    private static bool TryReadImageSize(string? title, out double? width, out double? height)
    {
        width = null;
        height = null;

        if (string.IsNullOrWhiteSpace(title)
            || !title.StartsWith(ImageSizeTitlePrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var value = title[ImageSizeTitlePrefix.Length..];
        var separator = value.IndexOf('x');
        var widthText = separator >= 0 ? value[..separator] : value;
        var heightText = separator >= 0 ? value[(separator + 1)..] : string.Empty;
        width = ParseImageDimension(widthText);
        height = ParseImageDimension(heightText);
        return width is not null || height is not null;
    }

    private static double? ParseImageDimension(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
            && double.IsFinite(parsed)
            && parsed > 0
            ? parsed
            : null;
    }

    private async void OnLinkClick(object? sender, LinkClickedEventArgs e)
    {
        if (_disposed || e.HRef is not { } href)
        {
            return;
        }

        var raw = href.OriginalString;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return;
        }

        if (IsExternalUri(href))
        {
            e.Handled = true;
            await LaunchExternalAsync(href);
            return;
        }

        if (TrySplitFragment(raw, out var pathPart, out var fragment)
            && (pathPart.Length == 0 || IsCurrentDocumentPath(pathPart)))
        {
            e.Handled = true;
            ScrollToHeading(fragment);
            return;
        }

        if (TryResolveLocalPath(raw, out var path))
        {
            e.Handled = true;
            if (File.Exists(path))
            {
                FileLinkRequested?.Invoke(this, path);
            }
            else if (Directory.Exists(path))
            {
                await LaunchDirectoryAsync(path);
            }
        }
    }

    private static bool IsExternalUri(Uri uri)
    {
        if (!uri.IsAbsoluteUri)
        {
            return false;
        }

        return uri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase)
            || uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase)
            || uri.Scheme.Equals("mailto", StringComparison.OrdinalIgnoreCase)
            || uri.Scheme.Equals("ftp", StringComparison.OrdinalIgnoreCase);
    }

    private static bool TrySplitFragment(string value, out string pathPart, out string fragment)
    {
        var separator = value.IndexOf('#');
        if (separator < 0)
        {
            pathPart = value;
            fragment = string.Empty;
            return false;
        }

        pathPart = value[..separator];
        fragment = value[(separator + 1)..];
        if (fragment.Length > 0)
        {
            try
            {
                fragment = Uri.UnescapeDataString(fragment);
            }
            catch (UriFormatException)
            {
            }
        }

        return true;
    }

    private bool IsCurrentDocumentPath(string pathPart)
    {
        if (_filePath is null || !TryResolveLocalPath(pathPart, out var path))
        {
            return false;
        }

        var comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        try
        {
            return string.Equals(Path.GetFullPath(path), Path.GetFullPath(_filePath), comparison);
        }
        catch (Exception exception) when (IsPathException(exception))
        {
            return false;
        }
    }

    private bool TryResolveLocalPath(string link, out string path)
    {
        path = string.Empty;

        try
        {
            var separator = link.IndexOf('#');
            var pathPart = separator >= 0 ? link[..separator] : link;
            if (string.IsNullOrWhiteSpace(pathPart))
            {
                return false;
            }

            if (pathPart.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
            {
                if (!Uri.TryCreate(pathPart, UriKind.Absolute, out var fileUri)
                    || !fileUri.IsFile
                    || (!string.IsNullOrEmpty(fileUri.Host)
                        && !fileUri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase))
                    || !Path.IsPathFullyQualified(fileUri.LocalPath))
                {
                    return false;
                }

                path = fileUri.LocalPath;
                return File.Exists(path) || Directory.Exists(path);
            }

            string decoded;
            try
            {
                decoded = Uri.UnescapeDataString(pathPart);
            }
            catch (UriFormatException)
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(decoded))
            {
                return false;
            }

            if (Path.IsPathFullyQualified(decoded))
            {
                path = Path.GetFullPath(decoded);
            }
            else
            {
                if (Uri.TryCreate(pathPart, UriKind.Absolute, out _))
                {
                    return false;
                }

                if (_filePath is null)
                {
                    return false;
                }

                var directory = Path.GetDirectoryName(_filePath);
                if (string.IsNullOrEmpty(directory))
                {
                    return false;
                }

                path = Path.GetFullPath(Path.Combine(directory, decoded));
            }

            return File.Exists(path) || Directory.Exists(path);
        }
        catch (Exception exception) when (IsPathException(exception))
        {
            return false;
        }
    }

    private static bool IsPathException(Exception exception)
    {
        return exception is ArgumentException or NotSupportedException or PathTooLongException;
    }

    private bool ScrollToHeading(string fragment)
    {
        if (string.IsNullOrWhiteSpace(fragment))
        {
            return false;
        }

        MarkdownHeading? target = null;
        foreach (var (heading, id) in _headingIds)
        {
            if (string.Equals(id, fragment, StringComparison.OrdinalIgnoreCase))
            {
                target = heading;
                break;
            }
        }

        if (target is null
            || _renderer.FindAncestorOfType<ScrollViewer>() is not { } scrollViewer
            || target.TranslatePoint(new Point(0, 0), scrollViewer) is not { } position)
        {
            return false;
        }

        var maximum = Math.Max(0, scrollViewer.Extent.Height - scrollViewer.Viewport.Height);
        var offset = Math.Clamp(scrollViewer.Offset.Y + position.Y - 8, 0, maximum);
        scrollViewer.Offset = new Vector(scrollViewer.Offset.X, offset);
        return true;
    }

    private async Task LaunchExternalAsync(Uri uri)
    {
        try
        {
            if (TopLevel.GetTopLevel(_renderer)?.Launcher is { } launcher)
            {
                await launcher.LaunchUriAsync(uri);
            }
        }
        catch (Exception)
        {
            // Link handling is best effort; a missing browser must not crash the editor.
        }
    }

    private async Task LaunchDirectoryAsync(string path)
    {
        try
        {
            if (TopLevel.GetTopLevel(_renderer)?.Launcher is { } launcher)
            {
                await launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(path));
            }
        }
        catch (Exception)
        {
            // Link handling is best effort; a missing file manager must not crash the editor.
        }
    }

    private sealed class ImageSizeState : IDisposable
    {
        private readonly MarkdownImage _image;
        private double? _width;
        private double? _height;
        private bool _disposed;

        public ImageSizeState(MarkdownImage image)
        {
            _image = image;
            AsyncImageLoader.SetSizeToContent(image.Image, SizeToContent.Manual);
            _image.Image.PropertyChanged += OnImagePropertyChanged;
        }

        public void Update(double? width, double? height)
        {
            _width = width;
            _height = height;
            Apply();
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _image.Image.PropertyChanged -= OnImagePropertyChanged;
            AsyncImageLoader.SetSizeToContent(_image.Image, SizeToContent.WidthAndHeight);
        }

        private void OnImagePropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs change)
        {
            if (change.Property == Image.SourceProperty)
            {
                Apply();
            }
        }

        private void Apply()
        {
            var width = _width;
            var height = _height;
            var sourceSize = _image.Image.Source?.Size;

            if (width is not null && height is null)
            {
                height = sourceSize is { } size && size.Width > 0 && size.Height > 0
                    ? width.Value * size.Height / size.Width
                    : width;
            }
            else if (height is not null && width is null)
            {
                width = sourceSize is { } size && size.Width > 0 && size.Height > 0
                    ? height.Value * size.Width / size.Height
                    : height;
            }

            _image.Width = width ?? double.NaN;
            _image.Height = height ?? double.NaN;
            _image.Image.Width = width ?? double.NaN;
            _image.Image.Height = height ?? double.NaN;
        }
    }
}
