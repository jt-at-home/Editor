using System.Text.Json;

namespace Editor.Core.Documents;

/// <summary>
/// Stores one JSON file per untitled draft and replaces files atomically.
/// Malformed or unreadable draft files are ignored on load rather than
/// preventing the rest of the workspace from being restored.
/// </summary>
public sealed class FileDraftStore : IDraftStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = false
    };

    private readonly SemaphoreSlim _gate = new(1, 1);

    public FileDraftStore(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        DirectoryPath = Path.GetFullPath(directory);
    }

    public string DirectoryPath { get; }

    public async Task<IReadOnlyList<DraftRecord>> LoadAllAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!Directory.Exists(DirectoryPath))
            {
                return [];
            }

            var drafts = new List<DraftRecord>();
            foreach (var file in Directory.EnumerateFiles(DirectoryPath, "*.json"))
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    var bytes = await File.ReadAllBytesAsync(file, cancellationToken).ConfigureAwait(false);
                    var draft = JsonSerializer.Deserialize<DraftRecord>(bytes, SerializerOptions);
                    if (draft is null || string.IsNullOrWhiteSpace(draft.Id))
                    {
                        continue;
                    }

                    drafts.Add(draft);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
                {
                    // A damaged draft must not stop the other drafts from loading.
                }
            }

            return drafts
                .OrderBy(draft => draft.UntitledNumber)
                .ThenBy(draft => draft.Id, StringComparer.Ordinal)
                .ToArray();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAsync(DraftRecord draft, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ValidateId(draft.Id);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Directory.CreateDirectory(DirectoryPath);
            var bytes = JsonSerializer.SerializeToUtf8Bytes(draft, SerializerOptions);
            var targetPath = GetDraftPath(draft.Id);
            var temporaryPath = $"{targetPath}.{Guid.NewGuid():N}.tmp";

            try
            {
                await using (var stream = new FileStream(
                                 temporaryPath,
                                 FileMode.CreateNew,
                                 FileAccess.Write,
                                 FileShare.None,
                                 bufferSize: 4096,
                                 FileOptions.Asynchronous | FileOptions.WriteThrough))
                {
                    await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
                    await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                }

                File.Move(temporaryPath, targetPath, overwrite: true);
            }
            finally
            {
                if (File.Exists(temporaryPath))
                {
                    try
                    {
                        File.Delete(temporaryPath);
                    }
                    catch (IOException)
                    {
                    }
                    catch (UnauthorizedAccessException)
                    {
                    }
                }
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task DeleteAsync(string id, CancellationToken cancellationToken = default)
    {
        ValidateId(id);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var path = GetDraftPath(id);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private string GetDraftPath(string id)
    {
        return Path.Combine(DirectoryPath, id + ".json");
    }

    private static void ValidateId(string id)
    {
        if (string.IsNullOrWhiteSpace(id)
            || id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || !string.Equals(Path.GetFileName(id), id, StringComparison.Ordinal))
        {
            throw new ArgumentException("The draft id is not a valid file name.", nameof(id));
        }
    }
}
