using AvaloniaEdit.Document;
using AvaloniaEdit.Folding;

namespace Editor.Core.Folding;

/// <summary>
/// Tolerant HTML tag folding. Unlike XML it understands HTML void elements and
/// raw-text elements such as script and style, and ignores comments and declarations.
/// </summary>
public sealed class HtmlFoldingStrategy : IFoldingStrategy
{
    private static readonly HashSet<string> VoidElements = new(StringComparer.OrdinalIgnoreCase)
    {
        "area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta",
        "param", "source", "track", "wbr"
    };

    private static readonly HashSet<string> RawTextElements = new(StringComparer.OrdinalIgnoreCase)
    {
        "script", "style", "textarea", "title"
    };

    public FoldingResult CreateFoldings(TextDocument document)
    {
        var text = document.Text;
        var foldings = new List<NewFolding>();
        var openTags = new List<TagInfo>();
        var index = 0;

        while (index < text.Length)
        {
            if (text[index] != '<')
            {
                index++;
                continue;
            }

            if (StartsWith(text, index, "<!--"))
            {
                var end = text.IndexOf("-->", index + 4, StringComparison.Ordinal);
                index = end < 0 ? text.Length : end + 3;
                continue;
            }

            if (StartsWith(text, index, "<![CDATA["))
            {
                var end = text.IndexOf("]]>", index + 9, StringComparison.Ordinal);
                index = end < 0 ? text.Length : end + 3;
                continue;
            }

            if (StartsWith(text, index, "<!") || StartsWith(text, index, "<?"))
            {
                index = SkipDeclaration(text, index + 2);
                continue;
            }

            var isClosing = index + 1 < text.Length && text[index + 1] == '/';
            var nameStart = index + (isClosing ? 2 : 1);
            if (nameStart >= text.Length || !char.IsLetter(text[nameStart]))
            {
                index++;
                continue;
            }

            var nameEnd = nameStart;
            while (nameEnd < text.Length && IsTagNameCharacter(text[nameEnd]))
            {
                nameEnd++;
            }

            var name = text[nameStart..nameEnd];
            var tagEnd = FindTagEnd(text, nameEnd);
            if (tagEnd < 0)
            {
                index = text.Length;
                continue;
            }

            var afterTag = tagEnd + 1;
            var selfClosing = !isClosing && IsSelfClosing(text, nameEnd, tagEnd);

            if (isClosing)
            {
                CloseTag(name, index, afterTag);
                index = afterTag;
                continue;
            }

            if (selfClosing || VoidElements.Contains(name))
            {
                index = afterTag;
                continue;
            }

            openTags.Add(new TagInfo(name, index));

            if (RawTextElements.Contains(name))
            {
                var closingStart = FindRawTextClose(text, afterTag, name);
                index = closingStart < 0 ? text.Length : closingStart;
                continue;
            }

            index = afterTag;
        }

        foldings.Sort(static (left, right) => left.StartOffset.CompareTo(right.StartOffset));
        return new FoldingResult(foldings);

        void CloseTag(string name, int startIndex, int afterTagIndex)
        {
            for (var i = openTags.Count - 1; i >= 0; i--)
            {
                if (!string.Equals(openTags[i].Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var open = openTags[i];
                openTags.RemoveRange(i, openTags.Count - i);

                var startLine = document.GetLineByOffset(open.StartIndex).LineNumber;
                var endLine = document.GetLineByOffset(Math.Max(startIndex, afterTagIndex - 1)).LineNumber;
                if (startLine < endLine)
                {
                    foldings.Add(new NewFolding(open.StartIndex, afterTagIndex)
                    {
                        Name = $"<{open.Name}>"
                    });
                }

                return;
            }
        }
    }

    private static bool StartsWith(string text, int index, string value)
    {
        return index + value.Length <= text.Length
               && string.CompareOrdinal(text, index, value, 0, value.Length) == 0;
    }

    private static bool IsTagNameCharacter(char character)
    {
        return char.IsLetterOrDigit(character) || character is '-' or ':' or '_' or '.';
    }

    private static int FindTagEnd(string text, int start)
    {
        char quote = '\0';
        for (var i = start; i < text.Length; i++)
        {
            var character = text[i];
            if (quote != '\0')
            {
                if (character == quote)
                {
                    quote = '\0';
                }

                continue;
            }

            if (character is '"' or '\'')
            {
                quote = character;
            }
            else if (character == '>')
            {
                return i;
            }
        }

        return -1;
    }

    private static bool IsSelfClosing(string text, int nameEnd, int tagEnd)
    {
        for (var i = tagEnd - 1; i >= nameEnd; i--)
        {
            if (char.IsWhiteSpace(text[i]))
            {
                continue;
            }

            return text[i] == '/';
        }

        return false;
    }

    private static int SkipDeclaration(string text, int start)
    {
        char quote = '\0';
        for (var i = start; i < text.Length; i++)
        {
            var character = text[i];
            if (quote != '\0')
            {
                if (character == quote)
                {
                    quote = '\0';
                }

                continue;
            }

            if (character is '"' or '\'')
            {
                quote = character;
            }
            else if (character == '>')
            {
                return i + 1;
            }
        }

        return text.Length;
    }

    private static int FindRawTextClose(string text, int start, string name)
    {
        var searchFrom = start;
        while (searchFrom < text.Length)
        {
            var found = text.IndexOf($"</{name}", searchFrom, StringComparison.OrdinalIgnoreCase);
            if (found < 0)
            {
                return -1;
            }

            var afterName = found + 2 + name.Length;
            if (afterName >= text.Length
                || char.IsWhiteSpace(text[afterName])
                || text[afterName] == '>'
                || text[afterName] == '/')
            {
                return found;
            }

            searchFrom = afterName;
        }

        return -1;
    }

    private sealed record TagInfo(string Name, int StartIndex);
}
