using Editor.Core.Documents;
using Xunit;

namespace Editor.Core.Tests;

public sealed class FileDraftStoreTests
{
    [Fact]
    public async Task Drafts_are_saved_loaded_sorted_updated_and_deleted()
    {
        var directory = CreateTempDirectory();
        try
        {
            var store = new FileDraftStore(directory);
            var later = CreateDraft("b", untitledNumber: 2, text: "second");
            var earlier = CreateDraft("a", untitledNumber: 1, text: "first");

            await store.SaveAsync(later);
            await store.SaveAsync(earlier);

            var loaded = await store.LoadAllAsync();
            Assert.Equal(new[] { "a", "b" }, loaded.Select(draft => draft.Id).ToArray());
            Assert.Equal("first", loaded[0].Text);
            Assert.Equal(5, loaded[0].CaretOffset);
            Assert.Equal(2, loaded[0].SelectionStart);
            Assert.Equal(3, loaded[0].SelectionLength);
            Assert.True(loaded[0].IsPreviewVisible);

            var updated = earlier with { Text = "changed" };
            await store.SaveAsync(updated);
            loaded = await store.LoadAllAsync();
            Assert.Equal("changed", loaded[0].Text);
            Assert.Empty(Directory.EnumerateFiles(directory, "*.tmp"));

            await store.DeleteAsync("a");
            loaded = await store.LoadAllAsync();
            Assert.Equal("b", Assert.Single(loaded).Id);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Missing_directory_returns_an_empty_workspace()
    {
        var directory = Path.Combine(CreateTempDirectory(), "not-created");
        try
        {
            var store = new FileDraftStore(directory);
            Assert.Empty(await store.LoadAllAsync());
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(directory)!, recursive: true);
        }
    }

    [Fact]
    public async Task Malformed_draft_files_are_ignored()
    {
        var directory = CreateTempDirectory();
        try
        {
            var store = new FileDraftStore(directory);
            await store.SaveAsync(CreateDraft("valid", untitledNumber: 1, text: "ok"));
            await File.WriteAllTextAsync(Path.Combine(directory, "broken.json"), "{ not valid json");

            var loaded = await store.LoadAllAsync();
            Assert.Equal("valid", Assert.Single(loaded).Id);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static DraftRecord CreateDraft(string id, int untitledNumber, string text)
    {
        return new DraftRecord
        {
            Id = id,
            UntitledNumber = untitledNumber,
            Title = $"Untitled {untitledNumber}",
            Text = text,
            LanguageId = "plaintext",
            CaretOffset = 5,
            SelectionStart = 2,
            SelectionLength = 3,
            IsPreviewVisible = true
        };
    }

    private static string CreateTempDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "editor-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }
}
