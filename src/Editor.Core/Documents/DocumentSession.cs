using System.Text;
using AvaloniaEdit.Document;
using Editor.Core.Languages;

namespace Editor.Core.Documents;

public enum LanguageSelectionMode
{
    Automatic,
    Manual
}

/// <summary>
/// Non-UI state for one open editor tab: its text model, file identity,
/// encoding, language and dirty flag.
/// </summary>
public sealed class DocumentSession
{
    private readonly EditorLanguageCatalog _catalog;
    private bool _suppressDirty;
    private long _editVersion;
    private bool _isDirty;

    public DocumentSession(EditorLanguageCatalog catalog, int? untitledNumber = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);

        _catalog = catalog;
        Document = new TextDocument();
        Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        Language = catalog.PlainText;
        LanguageMode = LanguageSelectionMode.Automatic;
        FilePath = null;
        UntitledNumber = untitledNumber;
        Title = untitledNumber is int number ? $"Untitled {number}" : "Untitled";

        Document.TextChanged += OnDocumentTextChanged;
    }

    public TextDocument Document { get; }

    public string? FilePath { get; private set; }

    public bool IsUntitled => FilePath is null;

    public int? UntitledNumber { get; private set; }

    public string Title { get; private set; }

    public EditorLanguage Language { get; private set; }

    public LanguageSelectionMode LanguageMode { get; private set; }

    public Encoding Encoding { get; private set; }

    public bool HasBom { get; private set; }

    public bool IsDirty => _isDirty;

    public event EventHandler? StateChanged;

    public event EventHandler? LanguageChanged;

    public event EventHandler? DirtyChanged;

    public async Task LoadFileAsync(
        Stream stream,
        string filePath,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        var content = await TextFileCodec.ReadAsync(stream, cancellationToken);

        var normalizedPath = Path.GetFullPath(filePath);
        FilePath = normalizedPath;
        Title = Path.GetFileName(normalizedPath);
        UntitledNumber = null;
        Encoding = content.Encoding;
        HasBom = content.HasBom;
        LanguageMode = LanguageSelectionMode.Automatic;
        Language = _catalog.FindByFileName(Title);

        _suppressDirty = true;
        try
        {
            Document.Text = content.Text;
        }
        finally
        {
            _suppressDirty = false;
        }

        Document.UndoStack.ClearAll();
        _editVersion++;
        _isDirty = false;

        LanguageChanged?.Invoke(this, EventArgs.Empty);
        DirtyChanged?.Invoke(this, EventArgs.Empty);
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Replaces the document contents from disk while keeping the current file
    /// identity and language selection. Undo history is discarded.
    /// </summary>
    public async Task ReloadFileAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (FilePath is null)
        {
            throw new InvalidOperationException("Only file-backed documents can be reloaded.");
        }

        var content = await TextFileCodec.ReadAsync(stream, cancellationToken);
        Encoding = content.Encoding;
        HasBom = content.HasBom;

        _suppressDirty = true;
        try
        {
            Document.Text = content.Text;
        }
        finally
        {
            _suppressDirty = false;
        }

        Document.UndoStack.ClearAll();
        _editVersion++;
        var wasDirty = _isDirty;
        _isDirty = false;

        if (wasDirty)
        {
            DirtyChanged?.Invoke(this, EventArgs.Empty);
        }

        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task SaveAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);

        var version = _editVersion;
        var snapshot = Document.Text;
        await TextFileCodec.WriteAsync(stream, snapshot, Encoding, HasBom, cancellationToken);

        // If the document was edited while the write was in progress, those
        // newer changes are still unsaved.
        if (version == _editVersion)
        {
            SetDirty(false);
        }
    }

    /// <summary>
    /// Updates file identity after a successful Save As. Automatic language
    /// selection is re-run; a manual language choice is preserved.
    /// </summary>
    public void ApplySavedFilePath(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        var normalizedPath = Path.GetFullPath(filePath);
        var previousLanguage = Language;
        FilePath = normalizedPath;
        Title = Path.GetFileName(normalizedPath);
        UntitledNumber = null;

        if (LanguageMode == LanguageSelectionMode.Automatic)
        {
            Language = _catalog.FindByFileName(Title);
        }

        if (!ReferenceEquals(previousLanguage, Language))
        {
            LanguageChanged?.Invoke(this, EventArgs.Empty);
        }

        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SetLanguage(EditorLanguage language)
    {
        ArgumentNullException.ThrowIfNull(language);

        var changed = !ReferenceEquals(Language, language)
                      || LanguageMode != LanguageSelectionMode.Manual;
        Language = language;
        LanguageMode = LanguageSelectionMode.Manual;

        if (changed)
        {
            LanguageChanged?.Invoke(this, EventArgs.Empty);
        }

        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public void RestoreDraft(
        string title,
        int untitledNumber,
        string text,
        string? languageId,
        bool languageManual,
        bool isDirty)
    {
        ArgumentNullException.ThrowIfNull(text);

        FilePath = null;
        Title = title;
        UntitledNumber = untitledNumber;
        Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        HasBom = false;
        LanguageMode = languageManual ? LanguageSelectionMode.Manual : LanguageSelectionMode.Automatic;
        Language = languageId is not null
            ? _catalog.FindById(languageId) ?? _catalog.PlainText
            : _catalog.PlainText;

        _suppressDirty = true;
        try
        {
            Document.Text = text;
        }
        finally
        {
            _suppressDirty = false;
        }

        Document.UndoStack.ClearAll();
        _editVersion++;
        _isDirty = isDirty;

        LanguageChanged?.Invoke(this, EventArgs.Empty);
        DirtyChanged?.Invoke(this, EventArgs.Empty);
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnDocumentTextChanged(object? sender, EventArgs e)
    {
        if (_suppressDirty)
        {
            return;
        }

        _editVersion++;
        SetDirty(true);
    }

    private void SetDirty(bool value)
    {
        if (_isDirty == value)
        {
            return;
        }

        _isDirty = value;
        DirtyChanged?.Invoke(this, EventArgs.Empty);
        StateChanged?.Invoke(this, EventArgs.Empty);
    }
}
