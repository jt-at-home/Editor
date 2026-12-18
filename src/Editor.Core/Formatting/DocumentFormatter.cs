using Editor.Core.Formatting.Providers;

namespace Editor.Core.Formatting;

/// <summary>
/// Formats a whole document by selecting the first provider that understands
/// the requested language. The default provider set contains in-process
/// CSharpier and JSON formatters plus optional PATH-based formatter tools.
/// </summary>
public sealed class DocumentFormatter
{
    private const string UnsupportedMessage =
        "No formatter is available for this language. Built-in formatting supports C#, XML/XSL and JSON. " +
        "Optional tools include Prettier, clang-format, Black/Ruff/YAPF, gofmt and rustfmt.";

    private readonly IReadOnlyList<IDocumentFormatProvider> _providers;

    public DocumentFormatter()
        : this(CreateDefaultProviders())
    {
    }

    internal DocumentFormatter(IEnumerable<IDocumentFormatProvider> providers)
    {
        ArgumentNullException.ThrowIfNull(providers);
        _providers = providers.ToArray();
    }

    public async Task<DocumentFormatResult> FormatAsync(
        DocumentFormatRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var normalized = request with
        {
            LanguageId = request.LanguageId.Trim().ToLowerInvariant(),
            NewLine = LineEndings.Normalize(request.NewLine, request.Text)
        };

        var provider = _providers.FirstOrDefault(candidate => candidate.CanFormat(normalized.LanguageId));
        if (provider is null)
        {
            return DocumentFormatResult.Unsupported(UnsupportedMessage);
        }

        DocumentFormatResult result;
        try
        {
            result = await provider.FormatAsync(normalized, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            return DocumentFormatResult.Failed(provider.Name, exception.Message);
        }

        if (result.Status == DocumentFormatStatus.Success)
        {
            // A formatter must not be able to silently empty a non-empty
            // document. This also catches tools whose stdio invocation is wrong.
            if (result.Text is null
                || (result.Text.Length == 0 && !string.IsNullOrWhiteSpace(normalized.Text)))
            {
                return DocumentFormatResult.Failed(
                    provider.Name,
                    "The formatter produced no output, so the document was left unchanged.");
            }
        }

        return result;
    }

    private static IReadOnlyList<IDocumentFormatProvider> CreateDefaultProviders()
    {
        return
        [
            new CSharpierFormatProvider(),
            new JsonFormatProvider(),
            new ExternalToolFormatProvider()
        ];
    }
}
