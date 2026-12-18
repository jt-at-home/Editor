namespace Editor.Core.Formatting;

public enum DocumentFormatStatus
{
    Success,
    Unsupported,
    InvalidContent,
    Failed
}

/// <summary>
/// Result of formatting a whole document. On Success, <see cref="Text"/> is the
/// formatted buffer. On every other status it is null and <see cref="Message"/>
/// describes the problem.
/// </summary>
public sealed record DocumentFormatResult(
    DocumentFormatStatus Status,
    string? Text = null,
    string? FormatterName = null,
    string? Message = null)
{
    public bool IsSuccess => Status == DocumentFormatStatus.Success;

    public static DocumentFormatResult Success(string text, string formatterName)
    {
        return new DocumentFormatResult(DocumentFormatStatus.Success, text, formatterName);
    }

    public static DocumentFormatResult Unsupported(string message)
    {
        return new DocumentFormatResult(DocumentFormatStatus.Unsupported, Message: message);
    }

    public static DocumentFormatResult InvalidContent(string formatterName, string message)
    {
        return new DocumentFormatResult(
            DocumentFormatStatus.InvalidContent,
            FormatterName: formatterName,
            Message: message);
    }

    public static DocumentFormatResult Failed(string formatterName, string message)
    {
        return new DocumentFormatResult(
            DocumentFormatStatus.Failed,
            FormatterName: formatterName,
            Message: message);
    }
}
