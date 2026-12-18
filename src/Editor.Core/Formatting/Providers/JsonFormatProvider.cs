using System.Text;
using System.Text.Json;

namespace Editor.Core.Formatting.Providers;

internal sealed class JsonFormatProvider : IDocumentFormatProvider
{
    public string Name => "System.Text.Json";

    public bool CanFormat(string languageId)
    {
        return languageId == "json";
    }

    public Task<DocumentFormatResult> FormatAsync(
        DocumentFormatRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            using var document = JsonDocument.Parse(request.Text);
            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions
                   {
                       Indented = true,
                       IndentSize = 2,
                       NewLine = request.NewLine
                   }))
            {
                document.WriteTo(writer);
            }

            var formatted = Encoding.UTF8.GetString(stream.ToArray());
            if (request.Text.EndsWith('\n'))
            {
                formatted += request.NewLine;
            }

            return Task.FromResult(DocumentFormatResult.Success(formatted, Name));
        }
        catch (JsonException exception)
        {
            return Task.FromResult(DocumentFormatResult.InvalidContent(
                Name,
                "The document is not valid JSON: " + exception.Message));
        }
    }
}
