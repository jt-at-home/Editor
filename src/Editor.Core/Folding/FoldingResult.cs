using AvaloniaEdit.Folding;

namespace Editor.Core.Folding;

/// <summary>
/// Folding sections produced for a document. <see cref="FirstErrorOffset"/> follows
/// the AvaloniaEdit convention: -1 when the document is structurally valid.
/// </summary>
public sealed record FoldingResult(IReadOnlyList<NewFolding> Foldings, int FirstErrorOffset = -1);
