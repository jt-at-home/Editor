using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Threading;
using Editor.Core.Documents;
using Editor.Views;
using TextMateSharp.Grammars;

namespace Editor.Models;

/// <summary>
/// Controller for one open tab. It owns the tab header, editor/preview view and
/// the draft persistence lifecycle of an untitled document.
/// </summary>
public sealed class DocumentTab : IDisposable
{
    private static readonly TimeSpan DraftSaveDelay = TimeSpan.FromMilliseconds(250);

    private readonly IDraftStore _draftStore;
    private readonly DispatcherTimer _draftTimer;
    private string? _draftId;
    private bool _draftSaveSuspended;
    private bool _disposed;

    public DocumentTab(
        DocumentSession session,
        RegistryOptions registryOptions,
        IDraftStore draftStore,
        string? draftId)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(registryOptions);
        ArgumentNullException.ThrowIfNull(draftStore);

        Session = session;
        _draftStore = draftStore;
        _draftId = draftId;

        Header = new DocumentTabHeader();
        View = new DocumentTabView();
        View.Attach(session, registryOptions);
        TabItem = new TabItem
        {
            Header = Header,
            Content = View
        };

        _draftTimer = new DispatcherTimer { Interval = DraftSaveDelay };
        _draftTimer.Tick += OnDraftTimerTick;

        Header.CloseRequested += OnHeaderCloseRequested;
        Header.PreviewRequested += OnHeaderPreviewRequested;
        Header.ReloadRequested += OnHeaderReloadRequested;
        Session.StateChanged += OnSessionStateChanged;
        Session.Document.TextChanged += OnDocumentTextChanged;
        View.CursorChanged += OnViewCursorChanged;
        View.PreviewVisibilityChanged += OnPreviewVisibilityChanged;

        UpdateHeader();
    }

    public DocumentSession Session { get; }

    public DocumentTabHeader Header { get; }

    public DocumentTabView View { get; }

    public TabItem TabItem { get; }

    public string? DraftId => _draftId;

    public event EventHandler? CloseRequested;

    public event EventHandler? PreviewToggleRequested;

    public event EventHandler? ReloadRequested;

    public event EventHandler? StateChanged;

    public event EventHandler? CursorChanged;

    public async Task SaveDraftNowAsync(CancellationToken cancellationToken = default)
    {
        if (_draftId is null || _draftSaveSuspended || !Session.IsUntitled)
        {
            return;
        }

        _draftTimer.Stop();
        await _draftStore.SaveAsync(CreateDraftRecord(_draftId), cancellationToken);
    }

    public async Task DeleteDraftAsync()
    {
        var id = _draftId;
        if (id is null)
        {
            return;
        }

        _draftTimer.Stop();
        _draftSaveSuspended = true;
        try
        {
            await _draftStore.DeleteAsync(id);
            _draftId = null;
        }
        finally
        {
            _draftSaveSuspended = false;
        }
    }

    public DraftRecord CreateDraftRecord(string id)
    {
        return new DraftRecord
        {
            Id = id,
            UntitledNumber = Session.UntitledNumber ?? 0,
            Title = Session.Title,
            Text = Session.Document.Text,
            LanguageId = Session.Language.Id,
            LanguageIsManual = Session.LanguageMode == LanguageSelectionMode.Manual,
            IsDirty = Session.IsDirty,
            CaretOffset = View.CaretOffset,
            SelectionStart = View.SelectionStart,
            SelectionLength = View.SelectionLength,
            IsPreviewVisible = View.IsPreviewVisible
        };
    }

    public void RestoreDraftViewState(DraftRecord draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        View.RestoreEditorState(draft.CaretOffset, draft.SelectionStart, draft.SelectionLength, draft.IsPreviewVisible);
        UpdateHeader();
    }

    public void RefreshMarkdownBasePath()
    {
        View.RefreshMarkdownBasePath();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _draftTimer.Stop();
        _draftTimer.Tick -= OnDraftTimerTick;

        Header.CloseRequested -= OnHeaderCloseRequested;
        Header.PreviewRequested -= OnHeaderPreviewRequested;
        Header.ReloadRequested -= OnHeaderReloadRequested;
        Session.StateChanged -= OnSessionStateChanged;
        Session.Document.TextChanged -= OnDocumentTextChanged;
        View.CursorChanged -= OnViewCursorChanged;
        View.PreviewVisibilityChanged -= OnPreviewVisibilityChanged;

        View.Dispose();
    }

    private void OnSessionStateChanged(object? sender, EventArgs e)
    {
        UpdateHeader();
        ScheduleDraftSave();
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnDocumentTextChanged(object? sender, EventArgs e)
    {
        ScheduleDraftSave();
    }

    private void OnViewCursorChanged(object? sender, EventArgs e)
    {
        ScheduleDraftSave();
        CursorChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnPreviewVisibilityChanged(object? sender, EventArgs e)
    {
        UpdateHeader();
        ScheduleDraftSave();
    }

    private void OnHeaderCloseRequested(object? sender, EventArgs e)
    {
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OnHeaderPreviewRequested(object? sender, EventArgs e)
    {
        PreviewToggleRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OnHeaderReloadRequested(object? sender, EventArgs e)
    {
        ReloadRequested?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateHeader()
    {
        Header.Title = Session.Title;
        Header.IsDirty = Session.IsDirty;
        Header.IsPreviewAvailable = Session.Language.IsMarkdown;
        Header.IsPreviewVisible = View.IsPreviewVisible;
        Header.SetPathToolTip(Session.FilePath ?? Session.Title);
    }

    private void ScheduleDraftSave()
    {
        if (_draftId is null || _draftSaveSuspended || _disposed)
        {
            return;
        }

        if (!_draftTimer.IsEnabled)
        {
            _draftTimer.Start();
        }
    }

    private async void OnDraftTimerTick(object? sender, EventArgs e)
    {
        _draftTimer.Stop();
        if (_draftId is null)
        {
            return;
        }

        try
        {
            await SaveDraftNowAsync();
        }
        catch (Exception exception)
        {
            Trace.TraceError($"Could not cache untitled document '{Session.Title}': {exception}");
        }
    }
}
