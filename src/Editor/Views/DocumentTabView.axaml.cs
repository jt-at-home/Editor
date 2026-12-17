using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.Folding;
using AvaloniaEdit.Search;
using AvaloniaEdit.TextMate;
using Editor.Core.Documents;
using Editor.Core.Folding;
using Editor.Core.Languages;
using LiveMarkdown.Avalonia;
using TextMateSharp.Grammars;

namespace Editor.Views;

public partial class DocumentTabView : UserControl, IDisposable
{
    private static readonly TimeSpan FoldingDelay = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan PreviewDelay = TimeSpan.FromMilliseconds(180);

    private readonly DispatcherTimer _foldingTimer = new() { Interval = FoldingDelay };
    private readonly DispatcherTimer _previewTimer = new() { Interval = PreviewDelay };

    private DocumentSession? _session;
    private RegistryOptions? _registryOptions;
    private TextMate.Installation? _textMateInstallation;
    private SearchPanel? _searchPanel;
    private FoldingManager? _foldingManager;
    private IFoldingStrategy? _foldingStrategy;
    private MarkdownRenderer? _markdownRenderer;
    private ObservableStringBuilder? _markdownBuilder;
    private bool _previewInitialized;
    private bool _previewVisible;
    private bool _disposed;

    public DocumentTabView()
    {
        InitializeComponent();
        _foldingTimer.Tick += OnFoldingTimerTick;
        _previewTimer.Tick += OnPreviewTimerTick;
    }

    public event EventHandler? CursorChanged;

    public event EventHandler? PreviewVisibilityChanged;

    public bool IsPreviewVisible => _previewVisible;

    public bool CanPreview => _session?.Language.IsMarkdown == true;

    public int CaretOffset => Editor.TextArea.Caret.Offset;

    public int CaretLine => Editor.TextArea.Caret.Line;

    public int CaretColumn => Editor.TextArea.Caret.Column;

    public int SelectionStart => Editor.SelectionStart;

    public int SelectionLength => Editor.SelectionLength;

    public void Attach(DocumentSession session, RegistryOptions registryOptions)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(registryOptions);

        if (_session is not null)
        {
            throw new InvalidOperationException("The document view is already attached.");
        }

        _session = session;
        _registryOptions = registryOptions;

        Editor.Document = session.Document;
        _textMateInstallation = Editor.InstallTextMate(registryOptions);
        _textMateInstallation.SetTheme(registryOptions.LoadTheme(GetPreferredThemeName()));
        _searchPanel = SearchPanel.Install(Editor);
        _foldingManager = FoldingManager.Install(Editor.TextArea);

        Editor.Document.TextChanged += OnDocumentTextChanged;
        Editor.TextArea.Caret.PositionChanged += OnCursorChanged;
        Editor.TextArea.SelectionChanged += OnCursorChanged;
        session.LanguageChanged += OnSessionLanguageChanged;

        if (Application.Current is { } application)
        {
            application.ActualThemeVariantChanged += OnApplicationThemeVariantChanged;
        }

        ApplyLanguage(session.Language);
    }

    public void FocusEditor()
    {
        Editor.TextArea.Focus();
    }

    public void Undo() => Editor.Undo();

    public void Redo() => Editor.Redo();

    public void Cut() => Editor.Cut();

    public void Copy() => Editor.Copy();

    public void Paste() => Editor.Paste();

    public void SelectAll() => Editor.SelectAll();

    public void ShowFind()
    {
        if (_searchPanel is null)
        {
            return;
        }

        _searchPanel.IsReplaceMode = false;
        _searchPanel.Open();
        Dispatcher.UIThread.Post(_searchPanel.Reactivate, DispatcherPriority.Input);
    }

    public void ShowReplace()
    {
        if (_searchPanel is null)
        {
            return;
        }

        _searchPanel.IsReplaceMode = true;
        _searchPanel.Open();
        Dispatcher.UIThread.Post(_searchPanel.Reactivate, DispatcherPriority.Input);
    }

    public void FindNext() => _searchPanel?.FindNext();

    public void FindPrevious() => _searchPanel?.FindPrevious();

    public void TogglePreview()
    {
        SetPreviewVisible(!_previewVisible);
    }

    public void SetPreviewVisible(bool visible)
    {
        if (_disposed || !CanPreview)
        {
            visible = false;
        }

        if (!visible)
        {
            if (_previewVisible)
            {
                _previewVisible = false;
                _previewTimer.Stop();
                PreviewPane.IsVisible = false;
                PreviewSplitter.IsVisible = false;
                RootGrid.ColumnDefinitions[1].Width = new GridLength(0);
                RootGrid.ColumnDefinitions[2].Width = new GridLength(0);
                PreviewVisibilityChanged?.Invoke(this, EventArgs.Empty);
            }

            return;
        }

        if (_previewVisible)
        {
            return;
        }

        EnsurePreviewInitialized();
        _previewVisible = true;
        PreviewPane.IsVisible = true;
        PreviewSplitter.IsVisible = true;
        RootGrid.ColumnDefinitions[1].Width = new GridLength(5);
        RootGrid.ColumnDefinitions[2].Width = new GridLength(1, GridUnitType.Star);
        UpdateMarkdownPreview();
        PreviewScrollViewer.Offset = new Vector(0, 0);
        PreviewVisibilityChanged?.Invoke(this, EventArgs.Empty);
    }

    public void RefreshMarkdownBasePath()
    {
        if (_markdownRenderer is not null)
        {
            _markdownRenderer.ImageBasePath = GetImageBasePath();
        }

        if (_previewVisible)
        {
            UpdateMarkdownPreview();
        }
    }

    public void RestoreEditorState(
        int caretOffset,
        int selectionStart,
        int selectionLength,
        bool previewVisible)
    {
        if (_session is null)
        {
            return;
        }

        var length = _session.Document.TextLength;
        var start = Math.Clamp(selectionStart, 0, length);
        var selection = Math.Clamp(selectionLength, 0, length - start);
        var caret = Math.Clamp(caretOffset, 0, length);

        if (selection > 0)
        {
            Editor.Select(start, selection);
            Editor.TextArea.Caret.Offset = caret;
        }
        else
        {
            Editor.Select(caret, 0);
        }

        if (previewVisible)
        {
            SetPreviewVisible(true);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _foldingTimer.Stop();
        _previewTimer.Stop();
        _foldingTimer.Tick -= OnFoldingTimerTick;
        _previewTimer.Tick -= OnPreviewTimerTick;

        if (Application.Current is { } application)
        {
            application.ActualThemeVariantChanged -= OnApplicationThemeVariantChanged;
        }

        if (_session is not null)
        {
            _session.LanguageChanged -= OnSessionLanguageChanged;
        }

        if (Editor.Document is not null)
        {
            Editor.Document.TextChanged -= OnDocumentTextChanged;
        }

        Editor.TextArea.Caret.PositionChanged -= OnCursorChanged;
        Editor.TextArea.SelectionChanged -= OnCursorChanged;

        _searchPanel?.Uninstall();
        if (_foldingManager is not null)
        {
            FoldingManager.Uninstall(_foldingManager);
        }

        _textMateInstallation?.Dispose();
        PreviewHost.Content = null;
    }

    private static ThemeName GetPreferredThemeName()
    {
        return Application.Current?.ActualThemeVariant == ThemeVariant.Light
            ? ThemeName.LightPlus
            : ThemeName.DarkPlus;
    }

    private void OnApplicationThemeVariantChanged(object? sender, EventArgs e)
    {
        if (_registryOptions is not null && _textMateInstallation is not null)
        {
            _textMateInstallation.SetTheme(_registryOptions.LoadTheme(GetPreferredThemeName()));
        }
    }

    private void OnSessionLanguageChanged(object? sender, EventArgs e)
    {
        if (_session is not null)
        {
            ApplyLanguage(_session.Language);
        }
    }

    private void ApplyLanguage(EditorLanguage language)
    {
        if (_textMateInstallation is null || _foldingManager is null)
        {
            return;
        }

        _textMateInstallation.SetGrammar(language.TextMateScope);
        _foldingStrategy = language.FoldingStrategy;

        _foldingTimer.Stop();
        _foldingManager.Clear();
        if (_foldingStrategy is not null)
        {
            UpdateFoldings();
        }

        if (!language.IsMarkdown)
        {
            SetPreviewVisible(false);
        }
    }

    private void OnDocumentTextChanged(object? sender, EventArgs e)
    {
        if (_foldingStrategy is not null)
        {
            _foldingTimer.Stop();
            _foldingTimer.Start();
        }

        if (_previewVisible)
        {
            _previewTimer.Stop();
            _previewTimer.Start();
        }
    }

    private void OnFoldingTimerTick(object? sender, EventArgs e)
    {
        _foldingTimer.Stop();
        UpdateFoldings();
    }

    private void OnPreviewTimerTick(object? sender, EventArgs e)
    {
        _previewTimer.Stop();
        UpdateMarkdownPreview();
    }

    private void UpdateFoldings()
    {
        if (_session is null || _foldingStrategy is null || _foldingManager is null)
        {
            return;
        }

        try
        {
            var result = _foldingStrategy.CreateFoldings(_session.Document);
            _foldingManager.UpdateFoldings(result.Foldings, result.FirstErrorOffset);
        }
        catch (Exception exception)
        {
            Trace.TraceError($"Could not update folding: {exception}");
            _foldingManager.UpdateFoldings([], -1);
        }
    }

    private void EnsurePreviewInitialized()
    {
        if (_previewInitialized)
        {
            return;
        }

        _markdownBuilder = new ObservableStringBuilder();
        _markdownRenderer = new MarkdownRenderer
        {
            MarkdownBuilder = _markdownBuilder,
            ImageBasePath = GetImageBasePath()
        };

        PreviewHost.Content = _markdownRenderer;
        _previewInitialized = true;
    }

    private void UpdateMarkdownPreview()
    {
        if (!_previewVisible || _markdownBuilder is null || _session is null)
        {
            return;
        }

        _markdownBuilder.Clear();
        _markdownBuilder.Append(_session.Document.Text);
    }

    private string? GetImageBasePath()
    {
        return _session?.FilePath is { Length: > 0 } path
            ? Path.GetDirectoryName(path)
            : null;
    }

    private void OnCursorChanged(object? sender, EventArgs e)
    {
        CursorChanged?.Invoke(this, EventArgs.Empty);
    }
}
