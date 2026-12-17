using AvaloniaEdit.Document;
using AvaloniaEdit.Folding;

namespace Editor.Core.Folding;

/// <summary>
/// Folds Markdown sections under ATX and Setext headings. A section runs from
/// its heading until the line before the next heading of the same or a higher
/// level. Fenced code blocks and YAML front matter are not treated as headings.
/// </summary>
public sealed class MarkdownHeadingFoldingStrategy : IFoldingStrategy
{
    public FoldingResult CreateFoldings(TextDocument document)
    {
        var headings = new List<Heading>();
        var startLine = GetStartLine(document);

        char fenceCharacter = '\0';
        var fenceLength = 0;
        string? previousLineText = null;
        var previousLineNumber = 0;

        for (var lineNumber = startLine; lineNumber <= document.LineCount; lineNumber++)
        {
            var line = document.GetLineByNumber(lineNumber);
            var lineText = document.GetText(line.Offset, line.Length);

            if (TryGetFence(lineText, out var fenceChar, out var fenceRun, out var fenceRest))
            {
                if (fenceCharacter == '\0')
                {
                    fenceCharacter = fenceChar;
                    fenceLength = fenceRun;
                    previousLineText = null;
                    continue;
                }

                if (fenceChar == fenceCharacter
                    && fenceRun >= fenceLength
                    && string.IsNullOrWhiteSpace(fenceRest))
                {
                    fenceCharacter = '\0';
                    fenceLength = 0;
                }

                previousLineText = null;
                continue;
            }

            if (fenceCharacter != '\0')
            {
                previousLineText = null;
                continue;
            }

            if (TryGetAtxHeadingLevel(lineText, out var atxLevel))
            {
                headings.Add(new Heading(lineNumber, atxLevel));
                previousLineText = null;
                continue;
            }

            if (previousLineText is not null
                && !string.IsNullOrWhiteSpace(previousLineText)
                && TryGetSetextLevel(lineText, out var setextLevel))
            {
                headings.Add(new Heading(previousLineNumber, setextLevel));
                previousLineText = null;
                continue;
            }

            previousLineText = lineText;
            previousLineNumber = lineNumber;
        }

        if (headings.Count == 0)
        {
            return new FoldingResult([]);
        }

        var foldings = new List<NewFolding>();
        for (var i = 0; i < headings.Count; i++)
        {
            var heading = headings[i];
            var endLine = document.LineCount;

            for (var j = i + 1; j < headings.Count; j++)
            {
                if (headings[j].Level <= heading.Level)
                {
                    endLine = headings[j].LineNumber - 1;
                    break;
                }
            }

            if (endLine <= heading.LineNumber)
            {
                continue;
            }

            var start = document.GetLineByNumber(heading.LineNumber);
            var end = document.GetLineByNumber(endLine);
            foldings.Add(new NewFolding(start.Offset, end.EndOffset));
        }

        foldings.Sort(static (left, right) => left.StartOffset.CompareTo(right.StartOffset));
        return new FoldingResult(foldings);
    }

    private static int GetStartLine(TextDocument document)
    {
        if (document.LineCount < 2)
        {
            return 1;
        }

        var firstLine = document.GetText(document.GetLineByNumber(1).Offset, document.GetLineByNumber(1).Length);
        if (!string.Equals(firstLine.Trim(), "---", StringComparison.Ordinal))
        {
            return 1;
        }

        for (var lineNumber = 2; lineNumber <= document.LineCount; lineNumber++)
        {
            var line = document.GetLineByNumber(lineNumber);
            var trimmed = document.GetText(line.Offset, line.Length).Trim();
            if (trimmed is "---" or "...")
            {
                return lineNumber + 1;
            }
        }

        return 1;
    }

    private static bool TryGetFence(string lineText, out char character, out int runLength, out string remaining)
    {
        character = '\0';
        runLength = 0;
        remaining = string.Empty;

        var index = GetLeadingSpaceCount(lineText);
        if (index > 3 || index >= lineText.Length)
        {
            return false;
        }

        var candidate = lineText[index];
        if (candidate is not ('`' or '~'))
        {
            return false;
        }

        var runStart = index;
        while (index < lineText.Length && lineText[index] == candidate)
        {
            index++;
        }

        runLength = index - runStart;
        if (runLength < 3)
        {
            return false;
        }

        character = candidate;
        remaining = lineText[index..];
        return true;
    }

    private static bool TryGetAtxHeadingLevel(string lineText, out int level)
    {
        level = 0;
        var index = GetLeadingSpaceCount(lineText);
        if (index > 3)
        {
            return false;
        }

        var start = index;
        while (index < lineText.Length && lineText[index] == '#')
        {
            index++;
        }

        var count = index - start;
        if (count is < 1 or > 6)
        {
            return false;
        }

        if (index < lineText.Length && lineText[index] is not (' ' or '\t'))
        {
            return false;
        }

        level = count;
        return true;
    }

    private static bool TryGetSetextLevel(string lineText, out int level)
    {
        level = 0;
        var index = GetLeadingSpaceCount(lineText);
        if (index > 3 || index >= lineText.Length)
        {
            return false;
        }

        var character = lineText[index];
        if (character is not ('=' or '-'))
        {
            return false;
        }

        while (index < lineText.Length && lineText[index] == character)
        {
            index++;
        }

        while (index < lineText.Length && char.IsWhiteSpace(lineText[index]))
        {
            index++;
        }

        if (index != lineText.Length)
        {
            return false;
        }

        level = character == '=' ? 1 : 2;
        return true;
    }

    private static int GetLeadingSpaceCount(string lineText)
    {
        var count = 0;
        while (count < lineText.Length && lineText[count] == ' ' && count <= 3)
        {
            count++;
        }

        return count;
    }

    private sealed record Heading(int LineNumber, int Level);
}
