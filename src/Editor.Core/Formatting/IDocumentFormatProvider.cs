namespace Editor.Core.Formatting;

internal interface IDocumentFormatProvider
{
    string Name { get; }

    bool CanFormat(string languageId);

    Task<DocumentFormatResult> FormatAsync(
        DocumentFormatRequest request,
        CancellationToken cancellationToken);
}
