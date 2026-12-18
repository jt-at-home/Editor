using Editor.Core.Documents;
using Xunit;

namespace Editor.Core.Tests;

public sealed class FileChangeTrackerTests
{
    [Fact]
    public async Task Poll_detects_changes_and_acknowledge_clears_them()
    {
        var directory = CreateTempDirectory();
        try
        {
            var path = Path.Combine(directory, "notes.md");
            await File.WriteAllTextAsync(path, "first version");
            var tracker = new FileChangeTracker();

            var initial = await tracker.TrackAsync(path);
            Assert.False(initial.HasExternalChanges);
            Assert.False(initial.IsMissing);

            var states = await tracker.PollAsync();
            Assert.False(states[path].HasExternalChanges);

            await File.WriteAllTextAsync(path, "second version");
            ChangeTimestamp(path);

            states = await tracker.PollAsync();
            Assert.True(states[path].HasExternalChanges);
            Assert.False(states[path].IsMissing);

            var acknowledged = await tracker.AcknowledgeAsync(path);
            Assert.NotNull(acknowledged);
            Assert.False(acknowledged.Value.HasExternalChanges);
            Assert.False(acknowledged.Value.IsMissing);

            states = await tracker.PollAsync();
            Assert.False(states[path].HasExternalChanges);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Single_poll_checks_every_tracked_file()
    {
        var directory = CreateTempDirectory();
        try
        {
            var first = Path.Combine(directory, "first.txt");
            var second = Path.Combine(directory, "second.txt");
            await File.WriteAllTextAsync(first, "first");
            await File.WriteAllTextAsync(second, "second");
            var tracker = new FileChangeTracker();
            await tracker.TrackAsync(first);
            await tracker.TrackAsync(second);

            await File.WriteAllTextAsync(first, "changed");
            ChangeTimestamp(first);

            var states = await tracker.PollAsync();

            Assert.True(states[first].HasExternalChanges);
            Assert.False(states[second].HasExternalChanges);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Poll_detects_a_deleted_file()
    {
        var directory = CreateTempDirectory();
        try
        {
            var path = Path.Combine(directory, "notes.md");
            await File.WriteAllTextAsync(path, "content");
            var tracker = new FileChangeTracker();
            await tracker.TrackAsync(path);

            File.Delete(path);
            var states = await tracker.PollAsync();

            Assert.True(states[path].HasExternalChanges);
            Assert.True(states[path].IsMissing);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Metadata_only_change_does_not_mark_the_file_changed()
    {
        var directory = CreateTempDirectory();
        try
        {
            var path = Path.Combine(directory, "notes.md");
            await File.WriteAllTextAsync(path, "content");
            var tracker = new FileChangeTracker();
            await tracker.TrackAsync(path);

            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(5));
            var states = await tracker.PollAsync();

            Assert.False(states[path].HasExternalChanges);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Untrack_removes_a_file_from_future_polls()
    {
        var directory = CreateTempDirectory();
        try
        {
            var path = Path.Combine(directory, "notes.md");
            await File.WriteAllTextAsync(path, "content");
            var tracker = new FileChangeTracker();
            await tracker.TrackAsync(path);

            await tracker.UntrackAsync(path);
            var states = await tracker.PollAsync();

            Assert.False(states.ContainsKey(path));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static void ChangeTimestamp(string path)
    {
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(1));
    }

    private static string CreateTempDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "editor-file-change-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }
}
