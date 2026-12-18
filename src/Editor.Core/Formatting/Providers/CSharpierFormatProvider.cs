using CSharpier.Core;
using CSharpier.Core.CSharp;
using CSharpier.Core.Xml;

namespace Editor.Core.Formatting.Providers;

internal sealed class CSharpierFormatProvider : IDocumentFormatProvider
{
    public string Name => "CSharpier";

    public bool CanFormat(string languageId)
    {
        return languageId is "csharp" or "xml" or "xsl";
    }

    public async Task<DocumentFormatResult> FormatAsync(
        DocumentFormatRequest request,
        CancellationToken cancellationToken)
    {
        var options = new CodeFormatterOptions
        {
            Width = 100,
            IndentStyle = IndentStyle.Spaces,
            IndentSize = 4,
            EndOfLine = request.NewLine == "\r\n" ? EndOfLine.CRLF : EndOfLine.LF,
            XmlWhitespaceSensitivity = XmlWhitespaceSensitivity.Ignore
        };

        if (request.LanguageId == "csharp")
        {
            var result = await CSharpFormatter
                .FormatAsync(request.Text, options, cancellationToken)
                .ConfigureAwait(false);
            return ToDocumentResult(result, request.Text);
        }

        var xmlResult = await Task.Run(
                () => XmlFormatter.Format(request.Text, options),
                cancellationToken)
            .ConfigureAwait(false);
        return ToDocumentResult(xmlResult, request.Text);
    }

    private DocumentFormatResult ToDocumentResult(CodeFormatterResult result, string originalText)
    {
        var diagnostics = result.ErrorDiagnostics.Take(5).Select(diagnostic => diagnostic.ToString()).ToArray();
        if (diagnostics.Length > 0)
        {
            return DocumentFormatResult.InvalidContent(
                Name,
                "The document contains syntax errors and was not formatted." + Environment.NewLine + Environment.NewLine
                + string.Join(Environment.NewLine, diagnostics));
        }

        if (result.Code.Length == 0 && !string.IsNullOrWhiteSpace(originalText))
        {
            return DocumentFormatResult.Failed(
                Name,
                "CSharpier could not produce formatted output for this document.");
        }

        return DocumentFormatResult.Success(result.Code, Name);
    }
}
