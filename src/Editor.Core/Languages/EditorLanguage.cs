using Editor.Core.Folding;

namespace Editor.Core.Languages;

/// <summary>
/// A language made available by the editor: TextMate grammar, recognized file
/// extensions and the folding strategy used for that language.
/// </summary>
public sealed class EditorLanguage
{
    public EditorLanguage(
        string id,
        string name,
        IReadOnlyList<string> extensions,
        string? textMateScope,
        IFoldingStrategy? foldingStrategy)
    {
        Id = id;
        Name = name;
        Extensions = extensions;
        TextMateScope = textMateScope;
        FoldingStrategy = foldingStrategy;
    }

    public string Id { get; }

    public string Name { get; }

    public IReadOnlyList<string> Extensions { get; }

    public string? TextMateScope { get; }

    public IFoldingStrategy? FoldingStrategy { get; }

    public bool IsMarkdown => string.Equals(Id, "markdown", StringComparison.OrdinalIgnoreCase);

    public override string ToString() => Name;
}
