using AvaloniaEdit.Document;

namespace Editor.Core.Folding;

public interface IFoldingStrategy
{
    FoldingResult CreateFoldings(TextDocument document);
}
