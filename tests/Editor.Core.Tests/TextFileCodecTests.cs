using System.Text;
using Editor.Core.Documents;
using Xunit;

namespace Editor.Core.Tests;

public sealed class TextFileCodecTests
{
    [Fact]
    public async Task Utf8_without_bom_roundtrips_exactly()
    {
        var original = Encoding.UTF8.GetBytes("line one\r\nline two\n");

        var read = await TextFileCodec.ReadAsync(new MemoryStream(original));
        Assert.Equal("line one\r\nline two\n", read.Text);
        Assert.False(read.HasBom);
        Assert.Equal(Encoding.UTF8.WebName, read.Encoding.WebName);

        await using var output = new MemoryStream();
        await TextFileCodec.WriteAsync(output, read.Text, read.Encoding, read.HasBom);
        Assert.Equal(original, output.ToArray());
    }

    [Fact]
    public async Task Utf8_bom_is_detected_and_preserved()
    {
        var original = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes("héllo")).ToArray();

        var read = await TextFileCodec.ReadAsync(new MemoryStream(original));
        Assert.Equal("héllo", read.Text);
        Assert.True(read.HasBom);

        await using var output = new MemoryStream();
        await TextFileCodec.WriteAsync(output, read.Text, read.Encoding, read.HasBom);
        Assert.Equal(original, output.ToArray());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Utf16_with_bom_is_detected_and_preserved(bool bigEndian)
    {
        var encoding = new UnicodeEncoding(bigEndian, byteOrderMark: true);
        var original = encoding.GetPreamble().Concat(encoding.GetBytes("some text")).ToArray();

        var read = await TextFileCodec.ReadAsync(new MemoryStream(original));
        Assert.Equal("some text", read.Text);
        Assert.True(read.HasBom);
        Assert.Equal(encoding.CodePage, read.Encoding.CodePage);

        await using var output = new MemoryStream();
        await TextFileCodec.WriteAsync(output, read.Text, read.Encoding, read.HasBom);
        Assert.Equal(original, output.ToArray());
    }

    [Fact]
    public async Task Null_character_is_rejected_as_non_text()
    {
        var bytes = new byte[] { (byte)'a', 0x00, (byte)'b' };
        await Assert.ThrowsAsync<InvalidDataException>(() => TextFileCodec.ReadAsync(new MemoryStream(bytes)));
    }
}
