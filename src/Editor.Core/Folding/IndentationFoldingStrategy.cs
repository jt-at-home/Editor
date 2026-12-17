using AvaloniaEdit.Document;
using AvaloniaEdit.Folding;

namespace Editor.Core.Folding;

/// <summary>
/// Folds indentation-based blocks. A fold runs from the end of a header line
/// through the end of the last more-indented significant line before the next
/// line at the same or lower indentation. Blank and comment-only lines are
/// ignored when locating block boundaries.
/// </summary>
public sealed class IndentationFoldingStrategy : IFoldingStrategy
{
    private static readonly string[] CommentPrefixes = ["#", "//"];

    public FoldingResult CreateFoldings(TextDocument document)
    {
        var lines = new List<LineInfo>();

        for (var lineNumber = 1; lineNumber <= document.LineCount; lineNumber++)
        {
            var line = document.GetLineByNumber(lineNumber);
            var lineText = document.GetText(line.Offset, line.Length);
            if (IsIgnoredLine(lineText))
            {
                continue;
            }

            lines.Add(new LineInfo(line, GetIndent(lineText)));
        }

        if (lines.Count < 2)
        {
            return new FoldingResult([]);
        }

        var count = lines.Count;
        var nextLessOrEqual = new int[count];
        Array.Fill(nextLessOrEqual, count);
        var stack = new Stack<int>();

        for (var i = 0; i < count; i++)
        {
            while (stack.Count > 0 && lines[stack.Peek()].Indent >= lines[i].Indent)
            {
                nextLessOrEqual[stack.Pop()] = i;
            }

            stack.Push(i);
        }

        var foldings = new List<NewFolding>();
        for (var i = 0; i + 1 < count; i++)
        {
            if (lines[i + 1].Indent <= lines[i].Indent)
            {
                continue;
            }

            var lastBodyIndex = Math.Min(nextLessOrEqual[i] - 1, count - 1);
            if (lastBodyIndex <= i)
            {
                continue;
            }

            var startOffset = lines[i].Line.EndOffset;
            var endOffset = lines[lastBodyIndex].Line.EndOffset;
            if (startOffset < endOffset)
            {
                foldings.Add(new NewFolding(startOffset, endOffset));
            }
        }

        foldings.Sort(static (left, right) => left.StartOffset.CompareTo(right.StartOffset));
        return new FoldingResult(foldings);
    }

    private static bool IsIgnoredLine(string lineText)
    {
        var trimmed = lineText.TrimStart();
        if (trimmed.Length == 0)
        {
            return true;
        }

        foreach (var prefix in CommentPrefixes)
        {
            if (trimmed.StartsWith(prefix, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static int GetIndent(string lineText)
    {
        var indent = 0;
        foreach (var character in lineText)
        {
            if (character == ' ')
            {
                indent++;
            }
            else if (character == '\t')
            {
                indent += 4;
            }
            else
            {
                break;
            }
        }

        return indent;
    }

    private sealed record LineInfo(DocumentLine Line, int Indent);
}
