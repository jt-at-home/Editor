namespace Editor.Core.Formatting;

internal static class LineEndings
{
    public static string Detect(string text)
    {
        return text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
    }

    public static string Normalize(string? requested, string text)
    {
        return requested switch
        {
            "\r\n" => "\r\n",
            "\n" => "\n",
            _ => Detect(text)
        };
    }
}
