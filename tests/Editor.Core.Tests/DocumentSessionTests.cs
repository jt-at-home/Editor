using System.Text;
using Editor.Core.Documents;
using Editor.Core.Languages;
using TextMateSharp.Grammars;
using Xunit;

namespace Editor.Core.Tests;

public sealed class DocumentSessionTests
{
    private static readonly EditorLanguageCatalog Catalog = new(new RegistryOptions(ThemeName.DarkPlus));

    [Fact]
    public void New_session_starts_untitled_and_clean()
    {
        var session = new DocumentSession(Catalog, untitledNumber: 3);

        Assert.True(session.IsUntitled);
        Assert.Equal(3, session.UntitledNumber);
        Assert.Equal("Untitled 3", session.Title);
        Assert.False(session.IsDirty);
        Assert.Equal("plaintext", session.Language.Id);
        Assert.Equal(LanguageSelectionMode.Automatic, session.LanguageMode);
    }

    [Fact]
    public async Task Editing_marks_dirty_and_successful_save_clears_it()
    {
        var session = new DocumentSession(Catalog, untitledNumber: 1);
        var dirtyEvents = 0;
        session.DirtyChanged += (_, _) => dirtyEvents++;

        session.Document.Text = "hello";
        Assert.True(session.IsDirty);
        Assert.Equal(1, dirtyEvents);

        await using var output = new MemoryStream();
        await session.SaveAsync(output);
        Assert.False(session.IsDirty);
        Assert.Equal(2, dirtyEvents);
        Assert.Equal("hello", Encoding.UTF8.GetString(output.ToArray()));
    }

    [Fact]
    public async Task LoadFile_sets_path_title_language_encoding_and_clean_state()
    {
        var session = new DocumentSession(Catalog);
        var bytes = Encoding.UTF8.GetBytes("{\"name\":\"Editor\"}");

        await session.LoadFileAsync(new MemoryStream(bytes), "/tmp/sample.json");

        Assert.False(session.IsUntitled);
        Assert.Equal("/tmp/sample.json", session.FilePath);
        Assert.Equal("sample.json", session.Title);
        Assert.Equal("json", session.Language.Id);
        Assert.False(session.IsDirty);
        Assert.False(session.HasBom);
        Assert.Equal("{\"name\":\"Editor\"}", session.Document.Text);
    }

    [Fact]
    public async Task Manual_language_override_survives_save_as_while_automatic_language_is_redetected()
    {
        var manual = new DocumentSession(Catalog);
        await manual.LoadFileAsync(new MemoryStream(Encoding.UTF8.GetBytes("x")), "/tmp/script.py");
        Assert.Equal("python", manual.Language.Id);
        manual.SetLanguage(Catalog.FindById("csharp")!);

        manual.ApplySavedFilePath("/tmp/renamed.json");
        Assert.Equal("csharp", manual.Language.Id);
        Assert.Equal(LanguageSelectionMode.Manual, manual.LanguageMode);
        Assert.Equal("renamed.json", manual.Title);

        var automatic = new DocumentSession(Catalog);
        await automatic.LoadFileAsync(new MemoryStream(Encoding.UTF8.GetBytes("x")), "/tmp/script.py");
        automatic.ApplySavedFilePath("/tmp/renamed.json");
        Assert.Equal("json", automatic.Language.Id);
        Assert.Equal(LanguageSelectionMode.Automatic, automatic.LanguageMode);
    }

    [Fact]
    public void RestoreDraft_restores_title_content_language_and_state()
    {
        var session = new DocumentSession(Catalog);

        session.RestoreDraft("Untitled 7", 7, "print('hi')", "python", languageManual: true, isDirty: true);

        Assert.True(session.IsUntitled);
        Assert.Equal(7, session.UntitledNumber);
        Assert.Equal("Untitled 7", session.Title);
        Assert.Equal("python", session.Language.Id);
        Assert.Equal(LanguageSelectionMode.Manual, session.LanguageMode);
        Assert.True(session.IsDirty);
        Assert.Equal("print('hi')", session.Document.Text);
    }

    [Fact]
    public async Task Save_does_not_clear_newer_edits_made_while_write_is_in_progress()
    {
        var session = new DocumentSession(Catalog, untitledNumber: 1);
        session.Document.Text = "first";
        var stream = new SlowWriteStream();

        var saveTask = session.SaveAsync(stream);
        session.Document.Text = "second";
        await saveTask;

        Assert.True(session.IsDirty);
        Assert.Equal("first", Encoding.UTF8.GetString(stream.ToArray()));
    }

    private sealed class SlowWriteStream : MemoryStream
    {
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            await base.WriteAsync(buffer, cancellationToken);
        }
    }
}
