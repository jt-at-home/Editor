using System.Globalization;
using System.Text;
using HtmlAgilityPack;
using Markdig;
using Markdig.Syntax;

namespace Editor.Views;

/// <summary>
/// Converts top-level raw HTML blocks into Markdown before the preview parses
/// them. LiveMarkdown does not implement raw HTML nodes; this preserves the
/// common README structure (hero image, title, tagline and linked badge images)
/// and keeps the preview in one consistent theme.
/// </summary>
internal static class MarkdownHtmlPreprocessor
{
    private const string ImageSizeTitlePrefix = "editor-size:";

    private static readonly MarkdownPipeline Pipeline =
        new MarkdownPipelineBuilder().UseAdvancedExtensions().Build();

    public static string Prepare(string markdown)
    {
        if (string.IsNullOrEmpty(markdown) || markdown.IndexOf('<') < 0)
        {
            return markdown;
        }

        var document = Markdown.Parse(markdown, Pipeline);
        var replacements = new List<HtmlReplacement>();

        foreach (var block in document.Descendants<HtmlBlock>())
        {
            if (block.Parent is not MarkdownDocument)
            {
                continue;
            }

            var span = block.Span;
            if (span.Start < 0 || span.End < span.Start || span.End >= markdown.Length)
            {
                continue;
            }

            var length = span.End - span.Start + 1;
            var html = markdown.Substring(span.Start, length);
            var replacement = ConvertHtml(html);
            replacements.Add(new HtmlReplacement(span.Start, length, replacement));
        }

        if (replacements.Count == 0)
        {
            return markdown;
        }

        var buffer = new StringBuilder(markdown);
        foreach (var replacement in replacements.OrderByDescending(item => item.Start))
        {
            buffer.Remove(replacement.Start, replacement.Length);
            buffer.Insert(replacement.Start, replacement.Text);
        }

        return buffer.ToString();
    }

    private static string ConvertHtml(string html)
    {
        var document = new HtmlDocument();
        document.LoadHtml(html);

        var blocks = new List<string>();
        AppendBlocks(document.DocumentNode, blocks);
        return string.Join("\n\n", blocks.Where(static block => !string.IsNullOrWhiteSpace(block)));
    }

    private static void AppendBlocks(HtmlNode parent, List<string> blocks)
    {
        var inline = new StringBuilder();
        var hasInlineContent = false;
        var onlyImages = true;

        foreach (var node in parent.ChildNodes)
        {
            if (node.NodeType == HtmlNodeType.Text)
            {
                AppendInlineText(inline, node.InnerText);
                if (!string.IsNullOrWhiteSpace(node.InnerText))
                {
                    onlyImages = false;
                }

                continue;
            }

            if (node.NodeType != HtmlNodeType.Element)
            {
                continue;
            }

            var name = node.Name.ToLowerInvariant();
            if (IsBlockElement(name))
            {
                if (hasInlineContent && onlyImages && IsHeading(name))
                {
                    var imageMarkdown = inline.ToString().Trim();
                    var headingContent = ConvertInlineNodes(node.ChildNodes);
                    var heading = HeadingMarker(name);
                    blocks.Add(headingContent.Length == 0
                        ? $"{heading} {imageMarkdown}"
                        : $"{heading} {imageMarkdown} {headingContent}");
                }
                else
                {
                    FlushInline(inline, blocks);
                    var block = ConvertBlockElement(node);
                    if (!string.IsNullOrWhiteSpace(block))
                    {
                        blocks.Add(block.Trim());
                    }
                }

                inline.Clear();
                hasInlineContent = false;
                onlyImages = true;
                continue;
            }

            var markdown = ConvertInlineElement(node);
            if (markdown.Length == 0)
            {
                continue;
            }

            inline.Append(markdown);
            hasInlineContent = true;
            if (!IsImageOnly(node))
            {
                onlyImages = false;
            }
        }

        FlushInline(inline, blocks);
    }

    private static void FlushInline(StringBuilder inline, List<string> blocks)
    {
        var text = inline.ToString().Trim();
        if (text.Length > 0)
        {
            blocks.Add(text);
        }
    }

    private static string ConvertBlockElement(HtmlNode node)
    {
        var name = node.Name.ToLowerInvariant();

        if (IsHeading(name))
        {
            var content = ConvertInlineNodes(node.ChildNodes);
            return content.Length == 0 ? string.Empty : $"{HeadingMarker(name)} {content}";
        }

        return name switch
        {
            "p" => ConvertInlineNodes(node.ChildNodes),
            "hr" => "---",
            "pre" => ConvertPreformatted(node),
            "blockquote" => ConvertBlockquote(node),
            "ul" or "ol" => ConvertList(node),
            _ => ConvertBlocks(node)
        };
    }

    private static string ConvertBlocks(HtmlNode node)
    {
        var blocks = new List<string>();
        AppendBlocks(node, blocks);
        return string.Join("\n\n", blocks);
    }

    private static string ConvertBlockquote(HtmlNode node)
    {
        var content = ConvertBlocks(node);
        if (string.IsNullOrWhiteSpace(content))
        {
            return string.Empty;
        }

        return string.Join(
            "\n",
            content.Split('\n').Select(line => line.Length == 0 ? ">" : $"> {line}"));
    }

    private static string ConvertList(HtmlNode node)
    {
        var ordered = node.Name.Equals("ol", StringComparison.OrdinalIgnoreCase);
        var items = new List<string>();
        var index = 1;

        foreach (var child in node.ChildNodes)
        {
            if (child.NodeType != HtmlNodeType.Element
                || !child.Name.Equals("li", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var content = ConvertInlineNodes(child.ChildNodes);
            if (content.Length > 0)
            {
                items.Add(ordered ? $"{index}. {content}" : $"- {content}");
                index++;
            }
        }

        return string.Join("\n", items);
    }

    private static string ConvertPreformatted(HtmlNode node)
    {
        var language = ExtractCodeLanguage(node);
        var content = node.InnerText.Replace("\r\n", "\n").Replace('\r', '\n');
        var fence = new string('`', Math.Max(3, LongestBacktickRun(content) + 1));
        var header = string.IsNullOrEmpty(language) ? fence : $"{fence}{language}";
        return $"{header}\n{content}\n{fence}";
    }

    private static string ExtractCodeLanguage(HtmlNode node)
    {
        var codeNode = node.SelectSingleNode(".//code");
        var className = codeNode?.GetAttributeValue("class", string.Empty)
            ?? node.GetAttributeValue("class", string.Empty);

        foreach (var token in className.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (token.StartsWith("language-", StringComparison.OrdinalIgnoreCase))
            {
                return token["language-".Length..];
            }
        }

        return string.Empty;
    }

    private static string ConvertInlineNodes(IEnumerable<HtmlNode> nodes)
    {
        var builder = new StringBuilder();
        foreach (var node in nodes)
        {
            if (node.NodeType == HtmlNodeType.Text)
            {
                AppendInlineText(builder, node.InnerText);
                continue;
            }

            if (node.NodeType != HtmlNodeType.Element)
            {
                continue;
            }

            var markdown = ConvertInlineElement(node);
            if (markdown.Length > 0)
            {
                builder.Append(markdown);
            }
        }

        return builder.ToString().Trim();
    }

    private static string ConvertInlineElement(HtmlNode node)
    {
        var name = node.Name.ToLowerInvariant();
        return name switch
        {
            "img" => ConvertImage(node),
            "a" => ConvertLink(node),
            "strong" or "b" => WrapInline(node, "**", "**"),
            "em" or "i" => WrapInline(node, "*", "*"),
            "del" or "s" or "strike" => WrapInline(node, "~~", "~~"),
            "code" => ConvertInlineCode(node),
            "br" => "  \n",
            _ => ConvertInlineNodes(node.ChildNodes)
        };
    }

    private static string WrapInline(HtmlNode node, string prefix, string suffix)
    {
        var content = ConvertInlineNodes(node.ChildNodes);
        return content.Length == 0 ? string.Empty : prefix + content + suffix;
    }

    private static string ConvertInlineCode(HtmlNode node)
    {
        var content = node.InnerText.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ');
        var fence = new string('`', LongestBacktickRun(content) + 1);
        var padding = content.StartsWith('`') || content.EndsWith('`') ? " " : string.Empty;
        return $"{fence}{padding}{content}{padding}{fence}";
    }

    private static string ConvertLink(HtmlNode node)
    {
        var content = ConvertInlineNodes(node.ChildNodes);
        var href = node.GetAttributeValue("href", string.Empty).Trim();
        if (href.Length == 0)
        {
            return content;
        }

        if (content.Length == 0)
        {
            content = EscapeMarkdownText(href);
        }

        var title = node.GetAttributeValue("title", null);
        var titlePart = string.IsNullOrWhiteSpace(title)
            ? string.Empty
            : $" \"{EscapeTitle(title)}\"";
        return $"[{content}]({FormatDestination(href)}{titlePart})";
    }

    private static string ConvertImage(HtmlNode node)
    {
        var source = node.GetAttributeValue("src", string.Empty).Trim();
        if (source.Length == 0)
        {
            return string.Empty;
        }

        var alt = node.GetAttributeValue("alt", string.Empty);
        var marker = ImageSizeMarker(node);
        var title = marker ?? node.GetAttributeValue("title", null);
        var titlePart = string.IsNullOrWhiteSpace(title)
            ? string.Empty
            : $" \"{EscapeTitle(title)}\"";
        return $"![{EscapeImageAlt(alt)}]({FormatDestination(source)}{titlePart})";
    }

    private static string ImageSizeMarker(HtmlNode node)
    {
        TryParseSize(node.GetAttributeValue("width", null), out var width);
        TryParseSize(node.GetAttributeValue("height", null), out var height);
        if (width is null && height is null)
        {
            return string.Empty;
        }

        var widthText = width.HasValue
            ? width.Value.ToString("0.###", CultureInfo.InvariantCulture)
            : string.Empty;
        var heightText = height.HasValue
            ? height.Value.ToString("0.###", CultureInfo.InvariantCulture)
            : string.Empty;

        if (width.HasValue && height.HasValue)
        {
            return $"{ImageSizeTitlePrefix}{widthText}x{heightText}";
        }

        return width.HasValue
            ? $"{ImageSizeTitlePrefix}{widthText}"
            : $"{ImageSizeTitlePrefix}x{heightText}";
    }

    private static bool TryParseSize(string? value, out double? size)
    {
        size = null;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var text = value.Trim();
        if (text.EndsWith("px", StringComparison.OrdinalIgnoreCase))
        {
            text = text[..^2];
        }

        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
            && double.IsFinite(parsed)
            && parsed > 0)
        {
            size = parsed;
            return true;
        }

        return false;
    }

    private static void AppendInlineText(StringBuilder builder, string text)
    {
        var collapsed = CollapseWhitespace(text);
        if (collapsed.Length == 0)
        {
            return;
        }

        if (builder.Length == 0)
        {
            collapsed = collapsed.TrimStart();
        }
        else if (char.IsWhiteSpace(builder[^1]))
        {
            collapsed = collapsed.TrimStart();
        }

        if (collapsed.Length > 0)
        {
            builder.Append(EscapeMarkdownText(collapsed));
        }
    }

    private static string CollapseWhitespace(string text)
    {
        var builder = new StringBuilder(text.Length);
        var pendingSpace = false;
        foreach (var character in text)
        {
            if (char.IsWhiteSpace(character))
            {
                pendingSpace = true;
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(character);
        }

        if (pendingSpace)
        {
            builder.Append(' ');
        }

        return builder.ToString();
    }

    private static bool IsBlockElement(string name)
    {
        return name is "div" or "section" or "article" or "header" or "footer" or "main" or "aside"
            or "nav" or "p" or "h1" or "h2" or "h3" or "h4" or "h5" or "h6" or "ul" or "ol" or "li"
            or "blockquote" or "pre" or "hr" or "figure" or "figcaption" or "dl" or "dt" or "dd";
    }

    private static bool IsHeading(string name)
    {
        return name is "h1" or "h2" or "h3" or "h4" or "h5" or "h6";
    }

    private static string HeadingMarker(string name)
    {
        return new string('#', name[1] - '0');
    }

    private static bool IsImageOnly(HtmlNode node)
    {
        if (node.Name.Equals("img", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!node.Name.Equals("a", StringComparison.OrdinalIgnoreCase)
            && !node.Name.Equals("span", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var children = node.ChildNodes
            .Where(child => child.NodeType != HtmlNodeType.Comment)
            .Where(child => child.NodeType != HtmlNodeType.Text || !string.IsNullOrWhiteSpace(child.InnerText))
            .ToArray();
        return children.Length > 0 && children.All(IsImageOnly);
    }

    private static string FormatDestination(string value)
    {
        var destination = value.Trim();
        if (destination.IndexOfAny([' ', '\t', '\r', '\n', '(', ')', '<', '>']) >= 0)
        {
            return $"<{destination.Replace("<", "\\<").Replace(">", "\\>")}>";
        }

        return destination;
    }

    private static string EscapeImageAlt(string value)
    {
        return value
            .Replace("\r", " ")
            .Replace('\n', ' ')
            .Replace("\\", "\\\\")
            .Replace("[", "\\[")
            .Replace("]", "\\]");
    }

    private static string EscapeTitle(string value)
    {
        return value.Replace("\\", "\\\\").Replace("\"", "\\\"");
    }

    private static string EscapeMarkdownText(string value)
    {
        return value
            .Replace("\\", "\\\\")
            .Replace("`", "\\`")
            .Replace("*", "\\*")
            .Replace("_", "\\_")
            .Replace("{", "\\{")
            .Replace("}", "\\}")
            .Replace("[", "\\[")
            .Replace("]", "\\]")
            .Replace("<", "\\<")
            .Replace(">", "\\>")
            .Replace("#", "\\#")
            .Replace("|", "\\|")
            .Replace("~", "\\~");
    }

    private static int LongestBacktickRun(string value)
    {
        var longest = 0;
        var current = 0;
        foreach (var character in value)
        {
            if (character == '`')
            {
                longest = Math.Max(longest, ++current);
            }
            else
            {
                current = 0;
            }
        }

        return longest;
    }

    private readonly record struct HtmlReplacement(int Start, int Length, string Text);
}
