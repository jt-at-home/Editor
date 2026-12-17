using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Editor.Core.Documents;
using Editor.Core.Languages;
using Editor.Models;
using Editor.Services;
using TextMateSharp.Grammars;

namespace Editor.Views;

public partial class MainWindow : Window
{
    private readonly RegistryOptions _registryOptions;
    private readonly EditorLanguageCatalog _languageCatalog;
    private readonly IDraftStore _draftStore;
    private readonly IReadOnlyList<string> _startupFiles;
    private readonly List<DocumentTab> _tabs = [];
    private readonly StringComparer _pathComparer =
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private int _nextUntitledNumber = 1;
    private bool _suppressLanguageSelection;
    private bool _allowClose;
    private bool _closeRequestInProgress;

    public MainWindow()
        : this(Array.Empty<string>())
    {
    }

    public MainWindow(IReadOnlyList<string> startupFiles)
    {
        _startupFiles = startupFiles;
        InitializeComponent();

        _registryOptions = new RegistryOptions(GetPreferredThemeName());
        _languageCatalog = new EditorLanguageCatalog(_registryOptions);
        _draftStore = new FileDraftStore(EditorStatePaths.GetDraftDirectory());

        _suppressLanguageSelection = true;
        LanguageSelector.ItemsSource = _languageCatalog.All;
        LanguageSelector.SelectedItem = null;
        _suppressLanguageSelection = false;

        Opened += OnWindowOpened;

        UpdateWorkspaceVisibility();
        UpdateActiveDocumentUi();
    }

    private DocumentTab? ActiveTab
    {
        get
        {
            if (DocumentTabs.SelectedItem is not TabItem selected)
            {
                return null;
            }

            return _tabs.FirstOrDefault(tab => ReferenceEquals(tab.TabItem, selected));
        }
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (_allowClose)
        {
            base.OnClosing(e);
            return;
        }

        var dirtyFileTabs = _tabs
            .Where(tab => !tab.Session.IsUntitled && tab.Session.IsDirty)
            .ToList();
        var hasUntitledTabs = _tabs.Any(tab => tab.Session.IsUntitled);

        if (dirtyFileTabs.Count == 0 && !hasUntitledTabs)
        {
            base.OnClosing(e);
            return;
        }

        e.Cancel = true;
        if (!_closeRequestInProgress)
        {
            _closeRequestInProgress = true;
            _ = FinishCloseAsync(dirtyFileTabs);
        }

        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        foreach (var tab in _tabs.ToArray())
        {
            tab.CloseRequested -= OnTabCloseRequested;
            tab.StateChanged -= OnTabStateChanged;
            tab.CursorChanged -= OnTabCursorChanged;
            tab.Dispose();
        }

        _tabs.Clear();
        DocumentTabs.Items.Clear();
        base.OnClosed(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (!e.Handled && TryHandleShortcut(e))
        {
            e.Handled = true;
            return;
        }

        base.OnKeyDown(e);
    }

    private static ThemeName GetPreferredThemeName()
    {
        return Application.Current?.ActualThemeVariant == ThemeVariant.Light
            ? ThemeName.LightPlus
            : ThemeName.DarkPlus;
    }

    private static bool IsFileException(Exception exception)
    {
        return exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or NotSupportedException
            or InvalidDataException;
    }

    private async void OnWindowOpened(object? sender, EventArgs e)
    {
        Opened -= OnWindowOpened;

        try
        {
            await RestoreDraftsAsync();
        }
        catch (Exception exception)
        {
            await ShowMessageAsync(
                $"The cached untitled documents could not be loaded.\n\n{exception.Message}",
                "Draft cache");
        }

        if (_startupFiles.Count > 0)
        {
            await OpenFilesAsync(_startupFiles, selectFirst: true);
        }

        if (ActiveTab is null && _tabs.Count > 0)
        {
            SelectTab(_tabs[0]);
        }

        UpdateActiveDocumentUi();
    }

    private async void OnNewClick(object? sender, RoutedEventArgs e)
    {
        await CreateNewDocumentAsync();
    }

    private async void OnOpenClick(object? sender, RoutedEventArgs e)
    {
        await OpenFromPickerAsync();
    }

    private async void OnSaveClick(object? sender, RoutedEventArgs e)
    {
        await SaveActiveDocumentAsync(saveAs: false);
    }

    private async void OnSaveAsClick(object? sender, RoutedEventArgs e)
    {
        await SaveActiveDocumentAsync(saveAs: true);
    }

    private async void OnCloseTabClick(object? sender, RoutedEventArgs e)
    {
        await CloseActiveTabAsync();
    }

    private void OnExitClick(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    private void OnUndoClick(object? sender, RoutedEventArgs e) => ActiveTab?.View.Undo();

    private void OnRedoClick(object? sender, RoutedEventArgs e) => ActiveTab?.View.Redo();

    private void OnCutClick(object? sender, RoutedEventArgs e) => ActiveTab?.View.Cut();

    private void OnCopyClick(object? sender, RoutedEventArgs e) => ActiveTab?.View.Copy();

    private void OnPasteClick(object? sender, RoutedEventArgs e) => ActiveTab?.View.Paste();

    private void OnSelectAllClick(object? sender, RoutedEventArgs e) => ActiveTab?.View.SelectAll();

    private void OnFindClick(object? sender, RoutedEventArgs e) => ShowFindForActive();

    private void OnFindNextClick(object? sender, RoutedEventArgs e)
    {
        ActiveTab?.View.FindNext();
    }

    private void OnFindPreviousClick(object? sender, RoutedEventArgs e)
    {
        ActiveTab?.View.FindPrevious();
    }

    private void OnReplaceClick(object? sender, RoutedEventArgs e) => ShowReplaceForActive();

    private void OnTogglePreviewClick(object? sender, RoutedEventArgs e)
    {
        ActiveTab?.View.TogglePreview();
    }

    private async void OnTabCloseRequested(object? sender, EventArgs e)
    {
        if (sender is DocumentTab tab)
        {
            await CloseTabAsync(tab);
        }
    }

    private void OnTabSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        UpdateActiveDocumentUi();
        FocusActiveEditorAfterLayout();
    }

    private void OnTabStateChanged(object? sender, EventArgs e)
    {
        if (sender is DocumentTab tab && ReferenceEquals(tab, ActiveTab))
        {
            UpdateActiveDocumentUi();
        }
    }

    private void OnTabCursorChanged(object? sender, EventArgs e)
    {
        if (sender is DocumentTab tab && ReferenceEquals(tab, ActiveTab))
        {
            UpdateCaretUi();
        }
    }

    private void OnLanguageSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_suppressLanguageSelection)
        {
            return;
        }

        if (LanguageSelector.SelectedItem is EditorLanguage language
            && ActiveTab is { } tab)
        {
            tab.Session.SetLanguage(language);
        }
    }

    private void UpdateActiveDocumentUi()
    {
        var active = ActiveTab;

        if (active is null)
        {
            Title = "Editor";
            FileStatusText.Text = "No document";
            ToolTip.SetTip(FileStatusText, null);
            PositionText.Text = string.Empty;
            SelectionText.Text = string.Empty;
            UpdateLanguageSelector(null);
            UpdateMenuState(null);
            return;
        }

        var session = active.Session;
        Title = session.IsDirty
            ? $"{session.Title} * — Editor"
            : $"{session.Title} — Editor";
        FileStatusText.Text = session.FilePath ?? $"{session.Title} (unsaved)";
        ToolTip.SetTip(
            FileStatusText,
            session.FilePath ?? "This untitled document is cached automatically until it is saved or discarded.");

        UpdateLanguageSelector(session.Language);
        UpdateCaretUi();
        UpdateMenuState(active);
    }

    private void UpdateCaretUi()
    {
        var active = ActiveTab;
        if (active is null)
        {
            PositionText.Text = string.Empty;
            SelectionText.Text = string.Empty;
            return;
        }

        PositionText.Text = $"Ln {active.View.CaretLine}, Col {active.View.CaretColumn}";
        var selectionLength = active.View.SelectionLength;
        SelectionText.Text = selectionLength > 0
            ? $"{selectionLength} selected"
            : string.Empty;
    }

    private void UpdateLanguageSelector(EditorLanguage? language)
    {
        _suppressLanguageSelection = true;
        try
        {
            LanguageSelector.IsEnabled = language is not null;
            LanguageSelector.SelectedItem = language;
        }
        finally
        {
            _suppressLanguageSelection = false;
        }
    }

    private void UpdateMenuState(DocumentTab? active)
    {
        var hasDocument = active is not null;
        var session = active?.Session;

        SaveMenuItem.IsEnabled = hasDocument && (session!.IsDirty || session.IsUntitled);
        SaveAsMenuItem.IsEnabled = hasDocument;
        CloseTabMenuItem.IsEnabled = hasDocument;

        UndoMenuItem.IsEnabled = hasDocument;
        RedoMenuItem.IsEnabled = hasDocument;
        CutMenuItem.IsEnabled = hasDocument;
        CopyMenuItem.IsEnabled = hasDocument;
        PasteMenuItem.IsEnabled = hasDocument;
        SelectAllMenuItem.IsEnabled = hasDocument;
        FindMenuItem.IsEnabled = hasDocument;
        FindNextMenuItem.IsEnabled = hasDocument;
        FindPreviousMenuItem.IsEnabled = hasDocument;
        ReplaceMenuItem.IsEnabled = hasDocument;

        TogglePreviewMenuItem.IsEnabled = session?.Language.IsMarkdown == true;
    }

    private void UpdateWorkspaceVisibility()
    {
        var hasTabs = _tabs.Count > 0;
        DocumentTabs.IsVisible = hasTabs;
        WelcomePanel.IsVisible = !hasTabs;
    }

    private DocumentTab AddDocumentTab(DocumentSession session, string? draftId, bool select)
    {
        var tab = new DocumentTab(session, _registryOptions, _draftStore, draftId);

        tab.CloseRequested += OnTabCloseRequested;
        tab.StateChanged += OnTabStateChanged;
        tab.CursorChanged += OnTabCursorChanged;

        _tabs.Add(tab);
        DocumentTabs.Items.Add(tab.TabItem);
        UpdateWorkspaceVisibility();

        if (select)
        {
            SelectTab(tab);
        }

        UpdateActiveDocumentUi();
        return tab;
    }

    private void RemoveDocumentTab(DocumentTab tab)
    {
        var index = _tabs.IndexOf(tab);
        if (index < 0)
        {
            return;
        }

        var wasSelected = ReferenceEquals(DocumentTabs.SelectedItem, tab.TabItem);

        tab.CloseRequested -= OnTabCloseRequested;
        tab.StateChanged -= OnTabStateChanged;
        tab.CursorChanged -= OnTabCursorChanged;

        _tabs.RemoveAt(index);
        DocumentTabs.Items.Remove(tab.TabItem);
        tab.Dispose();

        if (_tabs.Count == 0)
        {
            DocumentTabs.SelectedItem = null;
        }
        else if (wasSelected)
        {
            DocumentTabs.SelectedIndex = Math.Min(index, _tabs.Count - 1);
        }

        UpdateWorkspaceVisibility();
        UpdateActiveDocumentUi();
    }

    private void SelectTab(DocumentTab tab)
    {
        DocumentTabs.SelectedItem = tab.TabItem;
        FocusActiveEditorAfterLayout();
    }

    private void FocusActiveEditorAfterLayout()
    {
        Dispatcher.UIThread.Post(
            () => ActiveTab?.View.FocusEditor(),
            DispatcherPriority.Input);
    }

    private async Task CreateNewDocumentAsync()
    {
        var number = _nextUntitledNumber++;
        var session = new DocumentSession(_languageCatalog, number);
        var draftId = Guid.NewGuid().ToString("N");
        var tab = AddDocumentTab(session, draftId, select: true);

        try
        {
            await tab.SaveDraftNowAsync();
        }
        catch (Exception exception)
        {
            await ShowMessageAsync(
                $"The new untitled document could not be cached yet.\n\n{exception.Message}",
                "Draft cache failed");
        }
    }

    private async Task RestoreDraftsAsync()
    {
        var drafts = await _draftStore.LoadAllAsync();

        foreach (var draft in drafts)
        {
            var title = string.IsNullOrWhiteSpace(draft.Title)
                ? $"Untitled {draft.UntitledNumber}"
                : draft.Title;

            var session = new DocumentSession(_languageCatalog);
            session.RestoreDraft(
                title,
                draft.UntitledNumber,
                draft.Text ?? string.Empty,
                draft.LanguageId,
                draft.LanguageIsManual,
                draft.IsDirty);

            var tab = AddDocumentTab(session, draft.Id, select: false);
            tab.RestoreDraftViewState(draft);
            _nextUntitledNumber = Math.Max(_nextUntitledNumber, draft.UntitledNumber + 1);
        }
    }

    private async Task OpenFilesAsync(IEnumerable<string> paths, bool selectFirst)
    {
        var errors = new List<string>();
        DocumentTab? firstOpened = null;

        foreach (var rawPath in paths)
        {
            string normalizedPath;
            try
            {
                normalizedPath = Path.GetFullPath(rawPath);
            }
            catch (Exception exception) when (IsFileException(exception))
            {
                errors.Add($"{rawPath}: {exception.Message}");
                continue;
            }

            var existing = FindOpenTab(normalizedPath);
            if (existing is not null)
            {
                firstOpened ??= existing;
                continue;
            }

            try
            {
                var session = new DocumentSession(_languageCatalog);
                await using var stream = new FileStream(
                    normalizedPath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite,
                    4096,
                    FileOptions.Asynchronous);
                await session.LoadFileAsync(stream, normalizedPath);

                var tab = AddDocumentTab(session, draftId: null, select: false);
                firstOpened ??= tab;
            }
            catch (Exception exception) when (IsFileException(exception))
            {
                errors.Add($"{normalizedPath}: {exception.Message}");
            }
        }

        if (selectFirst && firstOpened is not null)
        {
            SelectTab(firstOpened);
        }

        if (errors.Count > 0)
        {
            await ShowMessageAsync(string.Join("\n\n", errors), "Open failed");
        }
    }

    private DocumentTab? FindOpenTab(string normalizedPath)
    {
        return _tabs.FirstOrDefault(tab =>
            tab.Session.FilePath is { } path
            && _pathComparer.Equals(path, normalizedPath));
    }

    private async Task OpenFromPickerAsync()
    {
        IReadOnlyList<IStorageFile> files;
        try
        {
            files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Open File",
                AllowMultiple = true,
                FileTypeFilter = [FilePickerFileTypes.All]
            });
        }
        catch (Exception exception)
        {
            await ShowMessageAsync(
                $"The file picker could not be opened.\n\n{exception.Message}",
                "Open failed");
            return;
        }

        if (files.Count == 0)
        {
            return;
        }

        await OpenFilesAsync(files.Select(file => file.Path.LocalPath), selectFirst: true);
    }

    private async Task<bool> SaveActiveDocumentAsync(bool saveAs)
    {
        return ActiveTab is { } tab && await SaveDocumentAsync(tab, saveAs);
    }

    private async Task<bool> SaveDocumentAsync(DocumentTab tab, bool saveAs)
    {
        var session = tab.Session;
        var wasUntitled = session.IsUntitled;
        string targetPath;

        if (saveAs || session.FilePath is null)
        {
            IStorageFile? file;
            try
            {
                file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = "Save As",
                    SuggestedFileName = GetSuggestedFileName(session)
                });
            }
            catch (Exception exception)
            {
                await ShowMessageAsync(
                    $"The save file picker could not be opened.\n\n{exception.Message}",
                    "Save failed");
                return false;
            }

            if (file is null)
            {
                return false;
            }

            var localPath = file.Path.LocalPath;
            if (string.IsNullOrWhiteSpace(localPath))
            {
                await ShowMessageAsync(
                    "The selected location is not a local file.",
                    "Save failed");
                return false;
            }

            targetPath = Path.GetFullPath(localPath);
            var otherTab = FindOpenTab(targetPath);
            if (otherTab is not null && !ReferenceEquals(otherTab, tab))
            {
                await ShowMessageAsync(
                    "That file is already open in another tab.",
                    "Save failed");
                return false;
            }
        }
        else
        {
            targetPath = session.FilePath;
        }

        try
        {
            await using var stream = new FileStream(
                targetPath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                4096,
                FileOptions.Asynchronous);
            await session.SaveAsync(stream);
        }
        catch (Exception exception) when (IsFileException(exception))
        {
            await ShowMessageAsync(
                $"The document could not be saved to \"{targetPath}\".\n\n{exception.Message}",
                "Save failed");
            return false;
        }

        if (saveAs || wasUntitled)
        {
            session.ApplySavedFilePath(targetPath);
        }

        if (tab.DraftId is not null)
        {
            try
            {
                await tab.DeleteDraftAsync();
            }
            catch (Exception exception)
            {
                await ShowMessageAsync(
                    $"The file was saved, but its cached draft could not be removed.\n\n{exception.Message}",
                    "Draft cache");
            }
        }

        tab.RefreshMarkdownBasePath();
        UpdateActiveDocumentUi();
        return true;
    }

    private static string GetSuggestedFileName(DocumentSession session)
    {
        if (!session.IsUntitled)
        {
            return session.Title;
        }

        var extension = session.Language.Extensions.FirstOrDefault(extension =>
            extension.Length > 1
            && extension[0] == '.'
            && !extension.Contains('*')
            && !extension.Contains('?'));

        return extension is null ? session.Title : session.Title + extension;
    }

    private async Task CloseActiveTabAsync()
    {
        if (ActiveTab is { } tab)
        {
            await CloseTabAsync(tab);
        }
    }

    private async Task CloseTabAsync(DocumentTab tab)
    {
        var session = tab.Session;
        var hasUnsavedContent = session.IsDirty
            || (session.IsUntitled && session.Document.TextLength > 0);

        if (hasUnsavedContent)
        {
            var message = session.IsUntitled
                ? $"Save changes to \"{session.Title}\"? Closing this tab discards its cached draft."
                : $"Save changes to \"{session.Title}\"?";
            var choice = await PromptSaveChangesAsync(
                message,
                session.IsUntitled ? "Discard" : "Don't Save");

            if (choice == SaveChangesChoice.Cancel)
            {
                return;
            }

            if (choice == SaveChangesChoice.Save && !await SaveDocumentAsync(tab, saveAs: false))
            {
                return;
            }
        }

        if (tab.DraftId is not null)
        {
            try
            {
                await tab.DeleteDraftAsync();
            }
            catch (Exception exception)
            {
                await ShowMessageAsync(
                    $"The cached draft could not be discarded, so the tab was left open.\n\n{exception.Message}",
                    "Draft cache");
                return;
            }
        }

        RemoveDocumentTab(tab);
    }

    private async Task<SaveChangesChoice> PromptSaveChangesAsync(string message, string discardLabel)
    {
        var dialog = new SaveChangesDialog
        {
            Message = message,
            DiscardLabel = discardLabel
        };

        return await dialog.ShowDialog<SaveChangesChoice>(this);
    }

    private async Task ShowMessageAsync(string message, string title)
    {
        var dialog = new MessageDialog
        {
            Title = title,
            Message = message
        };

        await dialog.ShowDialog(this);
    }

    private async Task FinishCloseAsync(IReadOnlyList<DocumentTab> dirtyFileTabs)
    {
        try
        {
            foreach (var tab in dirtyFileTabs)
            {
                if (!tab.Session.IsDirty)
                {
                    continue;
                }

                var choice = await PromptSaveChangesAsync(
                    $"Save changes to \"{tab.Session.Title}\" before closing?",
                    "Don't Save");

                if (choice == SaveChangesChoice.Cancel)
                {
                    return;
                }

                if (choice == SaveChangesChoice.Save && !await SaveDocumentAsync(tab, saveAs: false))
                {
                    return;
                }
            }

            foreach (var tab in _tabs.Where(tab => tab.Session.IsUntitled).ToArray())
            {
                try
                {
                    await tab.SaveDraftNowAsync();
                }
                catch (Exception exception)
                {
                    await ShowMessageAsync(
                        $"The untitled document \"{tab.Session.Title}\" could not be cached, so the window was left open.\n\n{exception.Message}",
                        "Draft cache failed");
                    return;
                }
            }

            _allowClose = true;
            Close();
        }
        finally
        {
            _closeRequestInProgress = false;
        }
    }

    private bool TryHandleShortcut(KeyEventArgs e)
    {
        var hasControl = (e.KeyModifiers & KeyModifiers.Control) != 0;
        var hasShift = (e.KeyModifiers & KeyModifiers.Shift) != 0;

        if (hasControl && !hasShift)
        {
            switch (e.Key)
            {
                case Key.N:
                    _ = CreateNewDocumentAsync();
                    return true;
                case Key.O:
                    _ = OpenFromPickerAsync();
                    return true;
                case Key.S:
                    _ = SaveActiveDocumentAsync(saveAs: false);
                    return true;
                case Key.W:
                    _ = CloseActiveTabAsync();
                    return true;
                case Key.Q:
                    Close();
                    return true;
                case Key.F:
                    ShowFindForActive();
                    return true;
                case Key.H:
                    ShowReplaceForActive();
                    return true;
            }
        }

        if (hasControl && hasShift && e.Key == Key.S)
        {
            _ = SaveActiveDocumentAsync(saveAs: true);
            return true;
        }

        if (!hasControl && e.Key == Key.F3)
        {
            if (hasShift)
            {
                ActiveTab?.View.FindPrevious();
            }
            else
            {
                ActiveTab?.View.FindNext();
            }

            return true;
        }

        return false;
    }

    private void ShowFindForActive()
    {
        ActiveTab?.View.ShowFind();
    }

    private void ShowReplaceForActive()
    {
        ActiveTab?.View.ShowReplace();
    }
}
