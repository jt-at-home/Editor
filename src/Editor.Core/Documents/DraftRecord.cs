namespace Editor.Core.Documents;

/// <summary>
/// Snapshot of an untitled document. Drafts are written independently of the
/// user's explicit Save operation so a new document survives application exits
/// and crashes.
/// </summary>
public sealed record DraftRecord
{
    public int Version { get; init; } = 1;

    public string Id { get; init; } = string.Empty;

    public int UntitledNumber { get; init; }

    public string Title { get; init; } = string.Empty;

    public string Text { get; init; } = string.Empty;

    public string? LanguageId { get; init; }

    public bool LanguageIsManual { get; init; }

    public bool IsDirty { get; init; }

    public int CaretOffset { get; init; }

    public int SelectionStart { get; init; }

    public int SelectionLength { get; init; }

    public bool IsPreviewVisible { get; init; }
}
