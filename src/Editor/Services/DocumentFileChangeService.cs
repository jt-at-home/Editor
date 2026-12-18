using System.Diagnostics;
using Avalonia.Threading;
using Editor.Core.Documents;

namespace Editor.Services;

/// <summary>
/// Single polling service for all open file-backed documents. One timer scans the
/// tracked files through a shared <see cref="FileChangeTracker"/> and reports when
/// any file's on-disk content diverges from its acknowledged version.
/// </summary>
internal sealed class DocumentFileChangeService : IDisposable
{
    private static readonly StringComparer PathComparer =
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private readonly FileChangeTracker _tracker = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly SemaphoreSlim _operationGate = new(1, 1);
    private Dictionary<string, FileChangeState> _states = new(PathComparer);
    private bool _polling;
    private bool _disposed;

    public DocumentFileChangeService()
    {
        _timer.Tick += OnTimerTick;
    }

    public event EventHandler? StateChanged;

    public void Start()
    {
        if (!_disposed)
        {
            _timer.Start();
        }
    }

    public async Task TrackAsync(string filePath, CancellationToken cancellationToken = default)
    {
        var key = GetKey(filePath);

        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(true);
        try
        {
            if (_disposed)
            {
                return;
            }

            var state = await _tracker.TrackAsync(key, cancellationToken).ConfigureAwait(true);
            _states[key] = state;
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
        finally
        {
            _operationGate.Release();
        }
    }

    public async Task AcknowledgeAsync(string filePath, CancellationToken cancellationToken = default)
    {
        var key = GetKey(filePath);

        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(true);
        try
        {
            if (_disposed)
            {
                return;
            }

            var state = await _tracker.AcknowledgeAsync(key, cancellationToken).ConfigureAwait(true);
            if (state is not null)
            {
                _states[key] = state.Value;
                StateChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        finally
        {
            _operationGate.Release();
        }
    }

    public async Task UntrackAsync(string filePath, CancellationToken cancellationToken = default)
    {
        var key = GetKey(filePath);

        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(true);
        try
        {
            if (_disposed)
            {
                return;
            }

            await _tracker.UntrackAsync(key, cancellationToken).ConfigureAwait(true);
            if (_states.Remove(key))
            {
                StateChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        finally
        {
            _operationGate.Release();
        }
    }

    public FileChangeState? GetState(string filePath)
    {
        if (_disposed)
        {
            return null;
        }

        return _states.TryGetValue(GetKey(filePath), out var state) ? state : null;
    }

    public async Task PollNowAsync(CancellationToken cancellationToken = default)
    {
        if (_disposed)
        {
            return;
        }

        await PollAndRaiseAsync(cancellationToken).ConfigureAwait(true);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _timer.Stop();
        _timer.Tick -= OnTimerTick;
        StateChanged = null;
    }

    private async void OnTimerTick(object? sender, EventArgs e)
    {
        if (_disposed || _polling)
        {
            return;
        }

        _polling = true;
        try
        {
            await PollAndRaiseAsync(CancellationToken.None).ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            Trace.TraceError($"Could not check open files for changes: {exception}");
        }
        finally
        {
            _polling = false;
        }
    }

    private async Task PollAndRaiseAsync(CancellationToken cancellationToken)
    {
        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(true);
        try
        {
            if (_disposed)
            {
                return;
            }

            var states = await _tracker.PollAsync(cancellationToken).ConfigureAwait(true);
            if (_disposed || SameStates(states))
            {
                return;
            }

            _states = new Dictionary<string, FileChangeState>(states, PathComparer);
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
        finally
        {
            _operationGate.Release();
        }
    }

    private bool SameStates(IReadOnlyDictionary<string, FileChangeState> states)
    {
        if (_states.Count != states.Count)
        {
            return false;
        }

        foreach (var (path, state) in states)
        {
            if (!_states.TryGetValue(path, out var current) || current != state)
            {
                return false;
            }
        }

        return true;
    }

    private static string GetKey(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        return Path.GetFullPath(filePath);
    }
}
