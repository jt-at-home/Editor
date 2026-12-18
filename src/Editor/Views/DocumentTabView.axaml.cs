using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.Folding;
using AvaloniaEdit.Search;
using AvaloniaEdit.TextMate;
using Editor.Core.Documents;
using Editor.Core.Folding;
using Editor.Core.Languages;
using TextMateSharp.Grammars;

namespace Editor.Views;

public partial class DocumentTabView : UserControl, IDisposable
{
    private const string DefaultEditorFontFamily =
        "JetBrains Mono, DejaVu Sans Mono, Liberation Mono, monospace";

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
    private MarkdownPreviewHost? _markdownPreview;
    private bool _activated;
    private bool _previewInitialized;
    private bool _previewVisible;
    private bool _disposed;

    public DocumentTabView()
    {
        DeferredThemeLoader.EnsureStyle("avares://AvaloniaEdit/Themes/Fluent/AvaloniaEdit.xaml");
        InitializeComponent();
        _foldingTimer.Tick += OnFoldingTimerTick;
        _previewTimer.Tick += OnPreviewTimerTick;
    }

    public event EventHandler? CursorChanged;

    public event EventHandler? PreviewVisibilityChanged;

    public event EventHandler<string>? FileLinkRequested;

    public bool IsPreviewVisible => _previewVisible;

    public bool CanPreview => _session?.Language.IsMarkdown == true;

    public bool IsWordWrapEnabled => Editor.WordWrap;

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

        Editor.Document.TextChanged += OnDocumentTextChanged;
        Editor.TextArea.Caret.PositionChanged += OnCursorChanged;
        Editor.TextArea.SelectionChanged += OnCursorChanged;
        session.LanguageChanged += OnSessionLanguageChanged;

        if (Application.Current is { } application)
        {
            application.ActualThemeVariantChanged += OnApplicationThemeVariantChanged;
        }
    }

    /// <summary>
    /// Installs TextMate and folding state when the tab is first shown. Background
    /// tabs stay cheap until the user actually selects them.
    /// </summary>
    public void Activate()
    {
        if (_disposed || _activated || _session is null || _registryOptions is null)
        {
            return;
        }

        _activated = true;
        _textMateInstallation = Editor.InstallTextMate(_registryOptions);
        _textMateInstallation.SetTheme(_registryOptions.LoadTheme(GetPreferredThemeName()));
        _foldingManager = FoldingManager.Install(Editor.TextArea);

        ApplyLanguage(_session.Language);
        if (_previewVisible)
        {
            ShowPreviewPane(resetScroll: !_previewInitialized);
        }
    }

    public void SetEditorContextMenu(ContextMenu menu)
    {
        ArgumentNullException.ThrowIfNull(menu);
        Editor.ContextMenu = menu;
    }

    public void ToggleWordWrap()
    {
        Editor.WordWrap = !Editor.WordWrap;
    }

    public void SetEditorFont(string? fontFamily, double fontSize)
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            Editor.FontFamily = string.IsNullOrWhiteSpace(fontFamily)
                ? FontFamily.Parse(DefaultEditorFontFamily)
                : new FontFamily(fontFamily);
        }
        catch (Exception)
        {
            Editor.FontFamily = FontFamily.Parse(DefaultEditorFontFamily);
        }

        Editor.FontSize = Math.Clamp(fontSize, 4, 72);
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
        var searchPanel = EnsureSearchPanel();
        searchPanel.IsReplaceMode = false;
        searchPanel.Open();
        Dispatcher.UIThread.Post(searchPanel.Reactivate, DispatcherPriority.Input);
    }

    public void ShowReplace()
    {
        var searchPanel = EnsureSearchPanel();
        searchPanel.IsReplaceMode = true;
        searchPanel.Open();
        Dispatcher.UIThread.Post(searchPanel.Reactivate, DispatcherPriority.Input);
    }

    public void FindNext() => _searchPanel?.FindNext();

    public void FindPrevious() => _searchPanel?.FindPrevious();

    public bool HasFoldings => _foldingManager?.AllFoldings.Any() == true;

    public bool HasUnfoldedFoldings =>
        _foldingManager?.AllFoldings.Any(folding => !folding.IsFolded) == true;

    public bool HasFoldedFoldings =>
        _foldingManager?.AllFoldings.Any(folding => folding.IsFolded) == true;

    public void CollapseAllFoldings()
    {
        if (_foldingManager is null)
        {
            return;
        }

        foreach (var folding in _foldingManager.AllFoldings)
        {
            folding.IsFolded = true;
        }
    }

    public void ExpandAllFoldings()
    {
        if (_foldingManager is null)
        {
            return;
        }

        foreach (var folding in _foldingManager.AllFoldings)
        {
            folding.IsFolded = false;
        }
    }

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

        if (_previewVisible == visible)
        {
            return;
        }

        _previewVisible = visible;
        if (visible)
        {
            if (_activated)
            {
                ShowPreviewPane(resetScroll: true);
            }
        }
        else
        {
            _previewTimer.Stop();
            HidePreviewPane();
        }

        PreviewVisibilityChanged?.Invoke(this, EventArgs.Empty);
    }

    public void RefreshMarkdownBasePath()
    {
        _markdownPreview?.SetImageBasePath(GetImageBasePath());
        _markdownPreview?.SetFilePath(_session?.FilePath);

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

    public bool TryApplyFormattedText(string expectedText, string formattedText)
    {
        ArgumentNullException.ThrowIfNull(expectedText);
        ArgumentNullException.ThrowIfNull(formattedText);

        if (_disposed)
        {
            return false;
        }

        var document = Editor.Document;
        if (document is null
            || !string.Equals(document.Text, expectedText, StringComparison.Ordinal))
        {
            return false;
        }

        if (string.Equals(document.Text, formattedText, StringComparison.Ordinal))
        {
            return true;
        }

        var caretOffset = Editor.TextArea.Caret.Offset;
        var selectionStart = Editor.SelectionStart;
        var selectionLength = Editor.SelectionLength;

        document.UndoStack.StartUndoGroup("Format Document");
        try
        {
            using (document.RunUpdate())
            {
                document.Replace(0, document.TextLength, formattedText);
            }
        }
        finally
        {
            document.UndoStack.EndUndoGroup();
        }

        var newLength = document.TextLength;
        if (selectionLength > 0)
        {
            var start = Math.Clamp(selectionStart, 0, newLength);
            var length = Math.Clamp(selectionLength, 0, newLength - start);
            Editor.Select(start, length);
            Editor.TextArea.Caret.Offset = Math.Clamp(caretOffset, 0, newLength);
        }
        else
        {
            Editor.Select(Math.Clamp(caretOffset, 0, newLength), 0);
        }

        return true;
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
        if (_markdownPreview is not null)
        {
            _markdownPreview.FileLinkRequested -= OnPreviewFileLinkRequested;
            _markdownPreview.Dispose();
            _markdownPreview = null;
        }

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
        if (_session is not null && _activated)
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

        if (_previewVisible && _activated)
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

    private SearchPanel EnsureSearchPanel()
    {
        return _searchPanel ??= SearchPanel.Install(Editor);
    }

    private void EnsurePreviewInitialized()
    {
        if (_previewInitialized)
        {
            return;
        }

        _markdownPreview = new MarkdownPreviewHost(GetImageBasePath(), _session?.FilePath);
        _markdownPreview.FileLinkRequested += OnPreviewFileLinkRequested;
        PreviewHost.Content = _markdownPreview.View;
        _previewInitialized = true;
    }

    private void ShowPreviewPane(bool resetScroll)
    {
        if (_disposed || !_activated || !_previewVisible)
        {
            return;
        }

        EnsurePreviewInitialized();
        PreviewPane.IsVisible = true;
        PreviewSplitter.IsVisible = true;
        RootGrid.ColumnDefinitions[1].Width = new GridLength(5);
        RootGrid.ColumnDefinitions[2].Width = new GridLength(1, GridUnitType.Star);
        UpdateMarkdownPreview();

        if (resetScroll)
        {
            PreviewScrollViewer.Offset = new Vector(0, 0);
        }
    }

    private void HidePreviewPane()
    {
        PreviewPane.IsVisible = false;
        PreviewSplitter.IsVisible = false;
        RootGrid.ColumnDefinitions[1].Width = new GridLength(0);
        RootGrid.ColumnDefinitions[2].Width = new GridLength(0);
    }

    private void UpdateMarkdownPreview()
    {
        if (!_previewVisible || _markdownPreview is null || _session is null)
        {
            return;
        }

        _markdownPreview.SetMarkdown(_session.Document.Text);
    }

    private string? GetImageBasePath()
    {
        return _session?.FilePath is { Length: > 0 } path
            ? Path.GetDirectoryName(path)
            : null;
    }

    private void OnPreviewFileLinkRequested(object? sender, string path)
    {
        FileLinkRequested?.Invoke(this, path);
    }

    private void OnCursorChanged(object? sender, EventArgs e)
    {
        CursorChanged?.Invoke(this, EventArgs.Empty);
    }
}
