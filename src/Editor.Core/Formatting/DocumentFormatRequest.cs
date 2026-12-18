namespace Editor.Core.Formatting;

/// <summary>
/// Immutable input for a whole-document format operation.
/// </summary>
public sealed record DocumentFormatRequest(
    string LanguageId,
    string Text,
    string? FilePath,
    string NewLine)
{
    public static DocumentFormatRequest Create(string languageId, string text, string? filePath)
    {
        ArgumentNullException.ThrowIfNull(languageId);
        ArgumentNullException.ThrowIfNull(text);

        return new DocumentFormatRequest(languageId, text, filePath, LineEndings.Detect(text));
    }
}
