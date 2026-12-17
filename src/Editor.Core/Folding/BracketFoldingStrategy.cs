using AvaloniaEdit.Document;
using AvaloniaEdit.Folding;

namespace Editor.Core.Folding;

/// <summary>
/// Lexical features needed while scanning for matching brackets. The defaults
/// describe C-style comments and quoted strings; profiles enable extra forms.
/// </summary>
public enum BracketLexicalProfile
{
    CLike,
    CSharp,
    Java,
    JavaScript,
    Go,
    Css,
    Scss,
    Json,
    JsonWithComments,
    Php,
    PowerShell,
    R,
    Swift,
    Dart,
    Groovy
}

/// <summary>
/// Finds foldable multi-line brace and bracket blocks. Comments, quoted strings
/// and character/rune literals are skipped according to the supplied lexical
/// profile so brackets inside them do not affect the fold stack.
/// </summary>
public sealed class BracketFoldingStrategy : IFoldingStrategy
{
    private readonly BracketLexicalProfile _profile;

    public BracketFoldingStrategy(BracketLexicalProfile profile)
    {
        _profile = profile;
    }

    public FoldingResult CreateFoldings(TextDocument document)
    {
        var text = document.Text;
        var foldings = new List<NewFolding>();
        var openBrackets = new Stack<(char Opening, int Offset)>();

        var slashLine = _profile is BracketLexicalProfile.CLike or BracketLexicalProfile.CSharp
            or BracketLexicalProfile.Java or BracketLexicalProfile.JavaScript or BracketLexicalProfile.Go
            or BracketLexicalProfile.Scss or BracketLexicalProfile.JsonWithComments or BracketLexicalProfile.Php
            or BracketLexicalProfile.Swift or BracketLexicalProfile.Dart or BracketLexicalProfile.Groovy;

        var slashBlock = _profile is BracketLexicalProfile.CLike or BracketLexicalProfile.CSharp
            or BracketLexicalProfile.Java or BracketLexicalProfile.JavaScript or BracketLexicalProfile.Go
            or BracketLexicalProfile.Css or BracketLexicalProfile.Scss or BracketLexicalProfile.JsonWithComments
            or BracketLexicalProfile.Php or BracketLexicalProfile.Swift or BracketLexicalProfile.Dart
            or BracketLexicalProfile.Groovy;

        var hashLine = _profile is BracketLexicalProfile.Php or BracketLexicalProfile.PowerShell
            or BracketLexicalProfile.R;

        var powerShellBlock = _profile == BracketLexicalProfile.PowerShell;
        var backtickStrings = _profile is BracketLexicalProfile.JavaScript or BracketLexicalProfile.Go;
        var verbatimAt = _profile == BracketLexicalProfile.CSharp;
        var tripleDoubleQuotes = _profile is BracketLexicalProfile.CSharp or BracketLexicalProfile.Java
            or BracketLexicalProfile.Swift or BracketLexicalProfile.Dart or BracketLexicalProfile.Groovy;

        for (var i = 0; i < text.Length; i++)
        {
            var current = text[i];

            if (slashLine && current == '/' && i + 1 < text.Length && text[i + 1] == '/')
            {
                i = SkipLineComment(text, i);
                continue;
            }

            if (hashLine && current == '#')
            {
                i = SkipLineComment(text, i);
                continue;
            }

            if (powerShellBlock && current == '<' && i + 1 < text.Length && text[i + 1] == '#')
            {
                i = SkipUntil(text, i + 2, "#>");
                continue;
            }

            if (slashBlock && current == '/' && i + 1 < text.Length && text[i + 1] == '*')
            {
                i = SkipUntil(text, i + 2, "*/");
                continue;
            }

            if (verbatimAt && current == '@' && i + 1 < text.Length && text[i + 1] == '"')
            {
                i = SkipVerbatimString(text, i + 1);
                continue;
            }

            if (verbatimAt && current == '@' && i + 2 < text.Length && text[i + 1] == '$' && text[i + 2] == '"')
            {
                i = SkipVerbatimString(text, i + 2);
                continue;
            }

            if (backtickStrings && current == '`')
            {
                i = SkipBacktickString(text, i);
                continue;
            }

            if (current == '"')
            {
                i = tripleDoubleQuotes
                    ? SkipTripleOrRegularString(text, i)
                    : SkipRegularString(text, i);
                continue;
            }

            if (current == '\'')
            {
                i = SkipCharacterLiteral(text, i);
                continue;
            }

            if (current is '{' or '[')
            {
                openBrackets.Push((current, i));
            }
            else if (current is '}' or ']')
            {
                var expectedOpening = current == '}' ? '{' : '[';
                if (openBrackets.Count > 0 && openBrackets.Peek().Opening == expectedOpening)
                {
                    var (opening, startOffset) = openBrackets.Pop();
                    var startLine = document.GetLineByOffset(startOffset).LineNumber;
                    var endLine = document.GetLineByOffset(i).LineNumber;
                    if (startLine < endLine)
                    {
                        var title = opening == '{' ? "{...}" : "[...]";
                        foldings.Add(new NewFolding(startOffset, i + 1) { Name = title });
                    }
                }
            }
        }

        foldings.Sort(static (left, right) => left.StartOffset.CompareTo(right.StartOffset));
        return new FoldingResult(foldings);
    }

    private static int SkipLineComment(string text, int start)
    {
        var i = start;
        while (i + 1 < text.Length && text[i + 1] != '\n' && text[i + 1] != '\r')
        {
            i++;
        }

        return i;
    }

    private static int SkipUntil(string text, int start, string terminator)
    {
        var end = text.IndexOf(terminator, start, StringComparison.Ordinal);
        return end < 0 ? text.Length - 1 : end + terminator.Length - 1;
    }

    private static int SkipTripleOrRegularString(string text, int quoteOffset)
    {
        var quoteCount = 0;
        while (quoteOffset + quoteCount < text.Length && text[quoteOffset + quoteCount] == '"')
        {
            quoteCount++;
        }

        if (quoteCount >= 3)
        {
            var delimiter = new string('"', quoteCount);
            var end = text.IndexOf(delimiter, quoteOffset + quoteCount, StringComparison.Ordinal);
            return end < 0 ? text.Length - 1 : end + quoteCount - 1;
        }

        return SkipRegularString(text, quoteOffset);
    }

    private static int SkipRegularString(string text, int quoteOffset)
    {
        for (var i = quoteOffset + 1; i < text.Length; i++)
        {
            if (text[i] == '\\')
            {
                i++;
                continue;
            }

            if (text[i] == '"')
            {
                return i;
            }

            if (text[i] == '\n' || text[i] == '\r')
            {
                // Unterminated quoted string: stop at end of line.
                return i - 1;
            }
        }

        return text.Length - 1;
    }

    private static int SkipBacktickString(string text, int quoteOffset)
    {
        for (var i = quoteOffset + 1; i < text.Length; i++)
        {
            if (text[i] == '\\')
            {
                i++;
                continue;
            }

            if (text[i] == '`')
            {
                return i;
            }
        }

        return text.Length - 1;
    }

    private static int SkipVerbatimString(string text, int quoteOffset)
    {
        for (var i = quoteOffset + 1; i < text.Length; i++)
        {
            if (text[i] != '"')
            {
                continue;
            }

            if (i + 1 < text.Length && text[i + 1] == '"')
            {
                i++;
                continue;
            }

            return i;
        }

        return text.Length - 1;
    }

    private static int SkipCharacterLiteral(string text, int quoteOffset)
    {
        for (var i = quoteOffset + 1; i < text.Length; i++)
        {
            if (text[i] == '\\')
            {
                i++;
                continue;
            }

            if (text[i] == '\'')
            {
                return i;
            }

            if (text[i] == '\n' || text[i] == '\r')
            {
                return i - 1;
            }
        }

        return text.Length - 1;
    }
}
