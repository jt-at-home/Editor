using AvaloniaEdit.Document;
using AvaloniaEdit.Folding;

namespace Editor.Core.Folding;

/// <summary>
/// Adapts AvaloniaEdit's XML-aware folding strategy to <see cref="IFoldingStrategy"/>.
/// </summary>
public sealed class XmlFoldingStrategyAdapter : IFoldingStrategy
{
    private readonly XmlFoldingStrategy _inner = new();

    public FoldingResult CreateFoldings(TextDocument document)
    {
        var foldings = _inner.CreateNewFoldings(document, out var firstErrorOffset).ToList();
        foldings.Sort(static (left, right) => left.StartOffset.CompareTo(right.StartOffset));
        return new FoldingResult(foldings, firstErrorOffset);
    }
}
