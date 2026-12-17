using System.Text;

namespace Editor.Core.Documents;

/// <summary>Text plus the encoding details needed to write it back unchanged.</summary>
public sealed record TextFileContent(string Text, Encoding Encoding, bool HasBom);

/// <summary>
/// Reads and writes text files while preserving BOMs and the detected encoding.
/// Files without a BOM are treated as UTF-8.
/// </summary>
public static class TextFileCodec
{
    public static async Task<TextFileContent> ReadAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);

        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
        var bytes = buffer.ToArray();
        var (encoding, bomLength, hasBom) = DetectEncoding(bytes);
        var text = encoding.GetString(bytes, bomLength, bytes.Length - bomLength);

        if (text.Contains('\0', StringComparison.Ordinal))
        {
            throw new InvalidDataException("The file is not a text document.");
        }

        return new TextFileContent(text, encoding, hasBom);
    }

    public static async Task WriteAsync(
        Stream stream,
        string text,
        Encoding encoding,
        bool includeBom,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(encoding);

        var preamble = includeBom ? encoding.GetPreamble() : [];
        if (preamble.Length > 0)
        {
            await stream.WriteAsync(preamble, cancellationToken).ConfigureAwait(false);
        }

        var bytes = encoding.GetBytes(text);
        await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    private static (Encoding Encoding, int BomLength, bool HasBom) DetectEncoding(byte[] bytes)
    {
        if (bytes.Length >= 4)
        {
            if (bytes[0] == 0x00 && bytes[1] == 0x00 && bytes[2] == 0xFE && bytes[3] == 0xFF)
            {
                return (new UTF32Encoding(bigEndian: true, byteOrderMark: true), 4, true);
            }

            if (bytes[0] == 0xFF && bytes[1] == 0xFE && bytes[2] == 0x00 && bytes[3] == 0x00)
            {
                return (new UTF32Encoding(bigEndian: false, byteOrderMark: true), 4, true);
            }
        }

        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            return (new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), 3, true);
        }

        if (bytes.Length >= 2)
        {
            if (bytes[0] == 0xFF && bytes[1] == 0xFE)
            {
                return (new UnicodeEncoding(bigEndian: false, byteOrderMark: true), 2, true);
            }

            if (bytes[0] == 0xFE && bytes[1] == 0xFF)
            {
                return (new UnicodeEncoding(bigEndian: true, byteOrderMark: true), 2, true);
            }
        }

        return (new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), 0, false);
    }
}
