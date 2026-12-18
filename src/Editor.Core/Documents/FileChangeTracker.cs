using System.Security.Cryptography;

namespace Editor.Core.Documents;

/// <summary>Describes the current on-disk state of a tracked file.</summary>
public readonly record struct FileChangeState(bool HasExternalChanges, bool IsMissing);

/// <summary>
/// Tracks a set of files and reports when their contents differ from the last
/// version acknowledged by the editor. The caller drives polling; a single
/// tracker can service every open file-backed tab.
/// </summary>
public sealed class FileChangeTracker
{
    private static readonly StringComparer PathComparer =
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private readonly Dictionary<string, TrackedFile> _files = new(PathComparer);
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<FileChangeState> TrackAsync(
        string filePath,
        CancellationToken cancellationToken = default)
    {
        var path = Normalize(filePath);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var snapshot = await CaptureAsync(path, cancellationToken).ConfigureAwait(false);
            var tracked = new TrackedFile(snapshot, snapshot);
            _files[path] = tracked;
            return tracked.State;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<FileChangeState?> AcknowledgeAsync(
        string filePath,
        CancellationToken cancellationToken = default)
    {
        var path = Normalize(filePath);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!_files.TryGetValue(path, out var tracked))
            {
                return null;
            }

            var snapshot = await CaptureAsync(path, cancellationToken).ConfigureAwait(false);
            tracked.Baseline = snapshot;
            tracked.Observed = snapshot;
            return tracked.State;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task UntrackAsync(string filePath, CancellationToken cancellationToken = default)
    {
        var path = Normalize(filePath);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _files.Remove(path);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IReadOnlyDictionary<string, FileChangeState>> PollAsync(
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var states = new Dictionary<string, FileChangeState>(_files.Count, PathComparer);
            foreach (var (path, tracked) in _files)
            {
                await RefreshAsync(path, tracked, cancellationToken).ConfigureAwait(false);
                states[path] = tracked.State;
            }

            return states;
        }
        finally
        {
            _gate.Release();
        }
    }

    private static async Task RefreshAsync(
        string path,
        TrackedFile tracked,
        CancellationToken cancellationToken)
    {
        var info = new FileInfo(path);
        info.Refresh();
        if (!info.Exists)
        {
            if (tracked.Observed is not { Exists: false })
            {
                tracked.Observed = FileSnapshot.Missing;
            }

            return;
        }

        // Reading and hashing every unchanged file on every tick would be
        // needlessly expensive. Metadata differences trigger a content check.
        if (tracked.Observed is { Exists: true } observed
            && observed.Length == info.Length
            && observed.LastWriteTimeUtc == info.LastWriteTimeUtc)
        {
            return;
        }

        var snapshot = await CaptureAsync(path, cancellationToken).ConfigureAwait(false);
        if (snapshot is null)
        {
            return;
        }

        tracked.Baseline ??= snapshot;
        tracked.Observed = snapshot;
    }

    private static async Task<FileSnapshot?> CaptureAsync(
        string path,
        CancellationToken cancellationToken)
    {
        try
        {
            var info = new FileInfo(path);
            info.Refresh();
            if (!info.Exists)
            {
                return FileSnapshot.Missing;
            }

            await using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete,
                4096,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            var hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
            info.Refresh();
            return new FileSnapshot(
                true,
                info.Length,
                info.LastWriteTimeUtc,
                Convert.ToHexString(hash));
        }
        catch (FileNotFoundException)
        {
            return FileSnapshot.Missing;
        }
        catch (DirectoryNotFoundException)
        {
            return FileSnapshot.Missing;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string Normalize(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        return Path.GetFullPath(filePath);
    }

    private sealed class TrackedFile(FileSnapshot? baseline, FileSnapshot? observed)
    {
        public FileSnapshot? Baseline { get; set; } = baseline;

        public FileSnapshot? Observed { get; set; } = observed;

        public FileChangeState State
        {
            get
            {
                var missing = Observed is { Exists: false };
                var changed = Baseline is not null
                    && Observed is not null
                    && (Baseline.Exists != Observed.Exists
                        || (Observed.Exists
                            && !string.Equals(
                                Baseline.ContentHash,
                                Observed.ContentHash,
                                StringComparison.Ordinal)));
                return new FileChangeState(changed, missing);
            }
        }
    }

    private sealed record FileSnapshot(
        bool Exists,
        long Length,
        DateTime LastWriteTimeUtc,
        string? ContentHash)
    {
        public static FileSnapshot Missing { get; } = new(false, 0, default, null);
    }
}
