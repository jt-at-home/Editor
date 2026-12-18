using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Editor.Core.Documents;
using Editor.Core.Formatting;
using Editor.Core.Languages;
using Editor.Core.Settings;
using Editor.Models;
using Editor.Services;
using TextMateSharp.Grammars;

namespace Editor.Views;

public partial class MainWindow : Window
{
    private readonly IDraftStore _draftStore;
    private readonly FileEditorSettingsStore _settingsStore;
    private readonly DocumentFileChangeService _fileChanges;
    private readonly WindowIcon _lightThemeWindowIcon;
    private readonly WindowIcon _darkThemeWindowIcon;
    private readonly IReadOnlyList<string> _startupFiles;
    private readonly List<DocumentTab> _tabs = [];
    private readonly Dictionary<DocumentTab, CancellationTokenSource> _formatOperations = [];
    private readonly HashSet<DocumentTab> _reloadOperations = [];
    private bool _saveAllInProgress;
    private readonly StringComparer _pathComparer =
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private DocumentFormatter? _documentFormatter;
    private LanguageRuntime? _languageRuntime;
    private EditorSettings _settings = EditorSettings.Default;
    private int _nextUntitledNumber = 1;
    private bool _suppressLanguageSelection;
    private bool _allowClose;
    private bool _closeRequestInProgress;
    private bool _isClosed;
    private bool _settingsChanged;
    private bool _settingsSaveFailureNotified;

    public MainWindow()
        : this(Array.Empty<string>())
    {
    }

    public MainWindow(IReadOnlyList<string> startupFiles)
    {
        _startupFiles = startupFiles;
        InitializeComponent();
        _lightThemeWindowIcon = LoadWindowIcon("avares://Editor/Assets/editor-light.png");
        _darkThemeWindowIcon = LoadWindowIcon("avares://Editor/Assets/editor-dark.png");
        UpdateWindowIcon();
        if (Application.Current?.PlatformSettings is { } platformSettings)
        {
            platformSettings.ColorValuesChanged += OnPlatformColorValuesChanged;
        }

        _draftStore = new FileDraftStore(EditorStatePaths.GetDraftDirectory());
        _settingsStore = new FileEditorSettingsStore(EditorStatePaths.GetSettingsFilePath());
        _fileChanges = new DocumentFileChangeService();
        _fileChanges.StateChanged += OnFileChangeStateChanged;
        _fileChanges.Start();

        AddHandler(
            PointerWheelChangedEvent,
            OnPointerWheelChanged,
            RoutingStrategies.Tunnel);
        Opened += OnWindowOpened;

        UpdateWorkspaceVisibility();
        UpdateActiveDocumentUi();
        UpdateSettingsUi();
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
        _isClosed = true;
        if (_settingsChanged)
        {
            try
            {
                _settingsStore.Save(_settings);
            }
            catch (Exception exception)
            {
                Trace.TraceError($"Could not save Editor settings: {exception}");
            }
        }

        if (Application.Current?.PlatformSettings is { } platformSettings)
        {
            platformSettings.ColorValuesChanged -= OnPlatformColorValuesChanged;
        }

        _fileChanges.StateChanged -= OnFileChangeStateChanged;
        _fileChanges.Dispose();
        CancelAllFormatting();

        foreach (var tab in _tabs.ToArray())
        {
            tab.CloseRequested -= OnTabCloseRequested;
            tab.PreviewToggleRequested -= OnTabPreviewToggleRequested;
            tab.ReloadRequested -= OnTabReloadRequested;
            tab.View.FileLinkRequested -= OnDocumentFileLinkRequested;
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

    private void OnPointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        if ((e.KeyModifiers & KeyModifiers.Control) == 0 || e.Delta.Y == 0)
        {
            return;
        }

        if (e.Delta.Y > 0)
        {
            ChangeZoom(_settings.ZoomIn());
        }
        else
        {
            ChangeZoom(_settings.ZoomOut());
        }

        e.Handled = true;
    }

    private static WindowIcon LoadWindowIcon(string assetUri)
    {
        using var stream = AssetLoader.Open(new Uri(assetUri));
        return new WindowIcon(stream);
    }

    private void UpdateWindowIcon()
    {
        if (_isClosed)
        {
            return;
        }

        Icon = Application.Current?.PlatformSettings?.GetColorValues().ThemeVariant == PlatformThemeVariant.Dark
            ? _darkThemeWindowIcon
            : _lightThemeWindowIcon;
    }

    private void OnPlatformColorValuesChanged(object? sender, PlatformColorValues e)
    {
        Dispatcher.UIThread.Post(UpdateWindowIcon);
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

        // Let the shell paint before any workspace restoration or language
        // catalog work runs.
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

        try
        {
            _settings = (await _settingsStore.LoadAsync()).Normalize();
        }
        catch (Exception exception)
        {
            Trace.TraceError($"Could not load Editor settings: {exception}");
            _settings = EditorSettings.Default;
        }

        ApplySettingsToWindow();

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

    private async void OnSaveAllClick(object? sender, RoutedEventArgs e)
    {
        await SaveAllAsync();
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

    private void OnSystemThemeClick(object? sender, RoutedEventArgs e) => SetTheme(EditorTheme.System);

    private void OnLightThemeClick(object? sender, RoutedEventArgs e) => SetTheme(EditorTheme.Light);

    private void OnDarkThemeClick(object? sender, RoutedEventArgs e) => SetTheme(EditorTheme.Dark);

    private void SetTheme(EditorTheme theme)
    {
        var next = (_settings with { Theme = theme }).Normalize();
        if (next.Theme == _settings.Theme)
        {
            return;
        }

        _settings = next;
        ApplySettingsToWindow();
        SaveSettingsBestEffort();
    }

    private async void OnFontsClick(object? sender, RoutedEventArgs e)
    {
        if (_isClosed)
        {
            return;
        }

        var dialog = new FontSettingsDialog(_settings);
        var result = await dialog.ShowDialog<EditorSettings?>(this);
        if (_isClosed || result is null || result == _settings)
        {
            return;
        }

        _settings = result.Normalize();
        ApplySettingsToWindow();
        SaveSettingsBestEffort();
    }

    private async void OnAboutClick(object? sender, RoutedEventArgs e)
    {
        if (_isClosed)
        {
            return;
        }

        var dialog = new AboutDialog { Icon = Icon };
        await dialog.ShowDialog(this);
    }

    private void OnZoomInClick(object? sender, RoutedEventArgs e)
    {
        ChangeZoom(_settings.ZoomIn());
    }

    private void OnZoomOutClick(object? sender, RoutedEventArgs e)
    {
        ChangeZoom(_settings.ZoomOut());
    }

    private void OnResetZoomClick(object? sender, RoutedEventArgs e)
    {
        ChangeZoom(_settings.ResetZoom());
    }

    private void ChangeZoom(EditorSettings next)
    {
        next = next.Normalize();
        if (Math.Abs(next.Zoom - _settings.Zoom) < 0.0001)
        {
            return;
        }

        _settings = next;
        ApplySettingsToWindow();
        SaveSettingsBestEffort();
    }

    private void ApplySettingsToWindow()
    {
        ApplyTheme(_settings.Theme);
        MarkdownPreviewRuntime.SetPreviewTypography(_settings);

        foreach (var tab in _tabs)
        {
            ApplySettingsToTab(tab);
        }

        UpdateSettingsUi();
    }

    private static void ApplyTheme(EditorTheme theme)
    {
        if (Application.Current is not { } application)
        {
            return;
        }

        application.RequestedThemeVariant = theme switch
        {
            EditorTheme.Light => ThemeVariant.Light,
            EditorTheme.Dark => ThemeVariant.Dark,
            _ => ThemeVariant.Default
        };
    }

    private void ApplySettingsToTab(DocumentTab tab)
    {
        tab.View.SetEditorFont(
            _settings.EditorFontFamily,
            _settings.EditorFontSize * _settings.Zoom);
    }

    private void UpdateSettingsUi()
    {
        SystemThemeMenuItem.IsChecked = _settings.Theme == EditorTheme.System;
        LightThemeMenuItem.IsChecked = _settings.Theme == EditorTheme.Light;
        DarkThemeMenuItem.IsChecked = _settings.Theme == EditorTheme.Dark;
        ZoomStatusText.Text = $"Zoom: {Math.Round(_settings.Zoom * 100):0}%";
        ZoomInMenuItem.IsEnabled = _settings.Zoom < EditorSettings.MaxZoom - 0.0001;
        ZoomOutMenuItem.IsEnabled = _settings.Zoom > EditorSettings.MinZoom + 0.0001;
        ResetZoomMenuItem.IsEnabled = Math.Abs(_settings.Zoom - EditorSettings.DefaultZoom) > 0.0001;
    }

    private void SaveSettingsBestEffort()
    {
        _settingsChanged = true;
        try
        {
            _settingsStore.Save(_settings);
        }
        catch (Exception exception)
        {
            Trace.TraceError($"Could not save Editor settings: {exception}");
            if (!_settingsSaveFailureNotified && !_isClosed)
            {
                _settingsSaveFailureNotified = true;
                _ = ShowMessageAsync(
                    $"The font settings could not be saved.\n\n{exception.Message}",
                    "Settings");
            }
        }
    }

    private async void OnTabCloseRequested(object? sender, EventArgs e)
    {
        if (sender is DocumentTab tab)
        {
            await CloseTabAsync(tab);
        }
    }

    private async void OnTabReloadRequested(object? sender, EventArgs e)
    {
        if (sender is DocumentTab tab)
        {
            await ReloadDocumentAsync(tab);
        }
    }

    private void OnFileChangeStateChanged(object? sender, EventArgs e)
    {
        if (!_isClosed)
        {
            UpdateFileChangeIndicators();
        }
    }

    private void UpdateFileChangeIndicators()
    {
        foreach (var tab in _tabs)
        {
            if (tab.Session.FilePath is { } path && _fileChanges.GetState(path) is { } state)
            {
                tab.Header.SetFileChange(state.HasExternalChanges, state.IsMissing);
            }
            else
            {
                tab.Header.SetFileChange(false, false);
            }
        }
    }

    private async Task ReloadDocumentAsync(DocumentTab tab)
    {
        if (_isClosed || !_tabs.Contains(tab) || !_reloadOperations.Add(tab))
        {
            return;
        }

        try
        {
            var session = tab.Session;
            if (session.FilePath is not { } path)
            {
                return;
            }

            if (session.IsDirty)
            {
                var discard = await ConfirmReloadAsync(session);
                if (!discard || _isClosed || !_tabs.Contains(tab))
                {
                    return;
                }
            }

            CancelFormattingForTab(tab);

            var caretOffset = tab.View.CaretOffset;
            var selectionStart = tab.View.SelectionStart;
            var selectionLength = tab.View.SelectionLength;
            var previewVisible = tab.View.IsPreviewVisible;

            try
            {
                await using var stream = new FileStream(
                    path,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite,
                    4096,
                    FileOptions.Asynchronous);
                await session.ReloadFileAsync(stream);
            }
            catch (Exception exception) when (IsFileException(exception))
            {
                await ShowMessageAsync(
                    $"The document could not be reloaded from \"{path}\".\n\n{exception.Message}",
                    "Reload failed");
                return;
            }

            if (_isClosed || !_tabs.Contains(tab))
            {
                return;
            }

            tab.View.RestoreEditorState(caretOffset, selectionStart, selectionLength, previewVisible);
            await TryTrackFileAsync(path);
            tab.RefreshMarkdownBasePath();
            UpdateFileChangeIndicators();
            UpdateActiveDocumentUi();

            if (ReferenceEquals(tab, ActiveTab))
            {
                FocusActiveEditorAfterLayout();
            }
        }
        finally
        {
            _reloadOperations.Remove(tab);
        }
    }

    private async Task<bool> ConfirmReloadAsync(DocumentSession session)
    {
        var dialog = new ConfirmationDialog
        {
            Title = "Reload from disk",
            Message =
                $"\"{session.Title}\" has unsaved changes. Reloading will discard them and load the saved file from disk.",
            ConfirmLabel = "Discard and Reload"
        };

        return await dialog.ShowDialog<bool>(this);
    }

    private async Task TryTrackFileAsync(string filePath)
    {
        try
        {
            await _fileChanges.TrackAsync(filePath);
        }
        catch (Exception exception)
        {
            Trace.TraceError($"Could not track open file '{filePath}': {exception}");
        }
    }

    private async Task TryAcknowledgeFileAsync(string filePath)
    {
        try
        {
            await _fileChanges.AcknowledgeAsync(filePath);
        }
        catch (Exception exception)
        {
            Trace.TraceError($"Could not acknowledge open file '{filePath}': {exception}");
        }
    }

    private async Task TryUntrackFileAsync(string filePath)
    {
        try
        {
            await _fileChanges.UntrackAsync(filePath);
        }
        catch (Exception exception)
        {
            Trace.TraceError($"Could not stop tracking open file '{filePath}': {exception}");
        }
    }

    private void OnTabSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        ActiveTab?.View.Activate();
        UpdateActiveDocumentUi();
        FocusActiveEditorAfterLayout();
    }

    private async void OnDocumentFileLinkRequested(object? sender, string path)
    {
        if (_isClosed)
        {
            return;
        }

        await OpenFilesAsync([path], selectFirst: true);
    }

    private void OnTabPreviewToggleRequested(object? sender, EventArgs e)
    {
        if (sender is not DocumentTab tab)
        {
            return;
        }

        if (!ReferenceEquals(ActiveTab, tab))
        {
            SelectTab(tab);
        }

        tab.View.TogglePreview();
    }

    private void OnTabStateChanged(object? sender, EventArgs e)
    {
        if (sender is not DocumentTab tab)
        {
            return;
        }

        if (ReferenceEquals(tab, ActiveTab))
        {
            UpdateActiveDocumentUi();
        }
        else
        {
            UpdateSaveAllMenuState();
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
            EncodingText.Text = string.Empty;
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

        EncodingText.Text = $"Encoding: {GetEncodingDisplayName(session)}";
        UpdateLanguageSelector(session.Language);
        UpdateCaretUi();
        UpdateMenuState(active);
    }

    private static string GetEncodingDisplayName(DocumentSession session)
    {
        var name = session.Encoding.CodePage switch
        {
            65001 => "UTF-8",
            1200 => "UTF-16 LE",
            1201 => "UTF-16 BE",
            12000 => "UTF-32 LE",
            12001 => "UTF-32 BE",
            _ => session.Encoding.WebName.ToUpperInvariant()
        };

        return session.HasBom ? $"{name} with BOM" : name;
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
            LanguageSelector.IsEnabled = language is not null && _languageRuntime is not null;
            LanguageSelector.SelectedItem = _languageRuntime is null ? null : language;
        }
        finally
        {
            _suppressLanguageSelection = false;
        }
    }

    private LanguageRuntime EnsureLanguageRuntime()
    {
        if (_languageRuntime is { } existing)
        {
            return existing;
        }

        var registryOptions = new RegistryOptions(GetPreferredThemeName());
        var catalog = new EditorLanguageCatalog(registryOptions);
        var runtime = new LanguageRuntime(registryOptions, catalog);
        _languageRuntime = runtime;

        _suppressLanguageSelection = true;
        try
        {
            LanguageSelector.ItemsSource = catalog.All;
        }
        finally
        {
            _suppressLanguageSelection = false;
        }

        UpdateLanguageSelector(ActiveTab?.Session.Language);
        return runtime;
    }

    private void UpdateMenuState(DocumentTab? active)
    {
        var hasDocument = active is not null;
        var session = active?.Session;

        SaveMenuItem.IsEnabled = hasDocument && (session!.IsDirty || session.IsUntitled);
        SaveAsMenuItem.IsEnabled = hasDocument;
        UpdateSaveAllMenuState();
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
        var runtime = EnsureLanguageRuntime();
        var tab = new DocumentTab(session, runtime.Options, _draftStore, draftId);
        tab.Header.ContextMenu = CreateTabHeaderContextMenu(tab);
        tab.View.SetEditorContextMenu(CreateEditorContextMenu(tab));
        ApplySettingsToTab(tab);

        tab.CloseRequested += OnTabCloseRequested;
        tab.PreviewToggleRequested += OnTabPreviewToggleRequested;
        tab.ReloadRequested += OnTabReloadRequested;
        tab.View.FileLinkRequested += OnDocumentFileLinkRequested;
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

    private async Task RemoveDocumentTabAsync(DocumentTab tab)
    {
        var index = _tabs.IndexOf(tab);
        if (index < 0)
        {
            return;
        }

        var wasSelected = ReferenceEquals(DocumentTabs.SelectedItem, tab.TabItem);
        CancelFormattingForTab(tab);

        tab.CloseRequested -= OnTabCloseRequested;
        tab.PreviewToggleRequested -= OnTabPreviewToggleRequested;
        tab.ReloadRequested -= OnTabReloadRequested;
        tab.View.FileLinkRequested -= OnDocumentFileLinkRequested;
        tab.StateChanged -= OnTabStateChanged;
        tab.CursorChanged -= OnTabCursorChanged;

        _tabs.RemoveAt(index);
        DocumentTabs.Items.Remove(tab.TabItem);
        if (tab.Session.FilePath is { } path)
        {
            await TryUntrackFileAsync(path);
        }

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

    private ContextMenu CreateEditorContextMenu(DocumentTab tab)
    {
        var state = new EditorContextMenuState();

        state.Menu.Opening += (_, _) =>
        {
            EnsureEditorContextMenuItems(tab, state);
            UpdateEditorContextMenuState(tab, state);
        };

        state.Menu.Closed += (_, _) =>
        {
            if (!_isClosed && ReferenceEquals(ActiveTab, tab))
            {
                FocusActiveEditorAfterLayout();
            }
        };

        return state.Menu;
    }

    private void EnsureEditorContextMenuItems(DocumentTab tab, EditorContextMenuState state)
    {
        if (state.Cut is not null)
        {
            return;
        }

        var cut = new MenuItem
        {
            Header = "Cut",
            InputGesture = new KeyGesture(Key.X, KeyModifiers.Control)
        };
        cut.Click += (_, _) => tab.View.Cut();

        var copy = new MenuItem
        {
            Header = "Copy",
            InputGesture = new KeyGesture(Key.C, KeyModifiers.Control)
        };
        copy.Click += (_, _) => tab.View.Copy();

        var paste = new MenuItem
        {
            Header = "Paste",
            InputGesture = new KeyGesture(Key.V, KeyModifiers.Control)
        };
        paste.Click += (_, _) => tab.View.Paste();

        var collapse = new MenuItem { Header = "Collapse All" };
        collapse.Click += (_, _) => tab.View.CollapseAllFoldings();

        var expand = new MenuItem { Header = "Expand All" };
        expand.Click += (_, _) => tab.View.ExpandAllFoldings();

        var wordWrap = new MenuItem
        {
            Header = "Word Wrap",
            ToggleType = MenuItemToggleType.CheckBox
        };
        wordWrap.Click += (_, _) =>
        {
            tab.View.ToggleWordWrap();
            wordWrap.IsChecked = tab.View.IsWordWrapEnabled;
        };

        var format = new MenuItem { Header = "Format Document" };
        format.Click += async (_, _) => await FormatDocumentAsync(tab);

        state.Cut = cut;
        state.Copy = copy;
        state.Paste = paste;
        state.CollapseAll = collapse;
        state.ExpandAll = expand;
        state.WordWrap = wordWrap;
        state.Format = format;

        state.Menu.Items.Add(cut);
        state.Menu.Items.Add(copy);
        state.Menu.Items.Add(paste);
        state.Menu.Items.Add(new Separator());
        state.Menu.Items.Add(collapse);
        state.Menu.Items.Add(expand);
        state.Menu.Items.Add(wordWrap);
        state.Menu.Items.Add(new Separator());
        state.Menu.Items.Add(format);
    }

    private void UpdateEditorContextMenuState(DocumentTab tab, EditorContextMenuState state)
    {
        var hasSelection = tab.View.SelectionLength > 0;

        state.Cut!.IsEnabled = hasSelection;
        state.Copy!.IsEnabled = hasSelection;
        state.Paste!.IsEnabled = true;
        state.CollapseAll!.IsEnabled = tab.View.HasUnfoldedFoldings;
        state.ExpandAll!.IsEnabled = tab.View.HasFoldedFoldings;
        state.WordWrap!.IsChecked = tab.View.IsWordWrapEnabled;
        state.Format!.IsEnabled = !_formatOperations.ContainsKey(tab);
    }

    private ContextMenu CreateTabHeaderContextMenu(DocumentTab tab)
    {
        var state = new TabHeaderContextMenuState();

        state.Menu.Opening += (_, _) =>
        {
            EnsureTabHeaderContextMenuItems(tab, state);
            UpdateTabHeaderContextMenuState(tab, state);
        };

        state.Menu.Closed += (_, _) =>
        {
            if (!_isClosed)
            {
                FocusActiveEditorAfterLayout();
            }
        };

        return state.Menu;
    }

    private void EnsureTabHeaderContextMenuItems(DocumentTab tab, TabHeaderContextMenuState state)
    {
        if (state.Close is not null)
        {
            return;
        }

        var copyFileName = new MenuItem { Header = "Copy File Name" };
        copyFileName.Click += async (_, _) =>
        {
            if (tab.Session.FilePath is { } path)
            {
                await CopyTextAsync(Path.GetFileName(path));
            }
        };

        var copyFilePath = new MenuItem { Header = "Copy File Path" };
        copyFilePath.Click += async (_, _) =>
        {
            if (tab.Session.FilePath is { } path)
            {
                await CopyTextAsync(path);
            }
        };

        var reload = new MenuItem { Header = "Reload from Disk" };
        reload.Click += async (_, _) => await ReloadDocumentAsync(tab);

        var close = new MenuItem { Header = "Close" };
        close.Click += async (_, _) => await CloseTabAsync(tab);

        var closeOthers = new MenuItem { Header = "Close Others" };
        closeOthers.Click += async (_, _) =>
        {
            if (_tabs.Contains(tab))
            {
                await CloseTabsAsync(_tabs.Where(candidate => !ReferenceEquals(candidate, tab)).ToArray());
            }
        };

        var closeLeft = new MenuItem { Header = "Close Tabs to the Left" };
        closeLeft.Click += async (_, _) =>
        {
            var index = _tabs.IndexOf(tab);
            if (index > 0)
            {
                await CloseTabsAsync(_tabs.Take(index).ToArray());
            }
        };

        var closeRight = new MenuItem { Header = "Close Tabs to the Right" };
        closeRight.Click += async (_, _) =>
        {
            var index = _tabs.IndexOf(tab);
            if (index >= 0 && index < _tabs.Count - 1)
            {
                await CloseTabsAsync(_tabs.Skip(index + 1).ToArray());
            }
        };

        var closeAll = new MenuItem { Header = "Close All" };
        closeAll.Click += async (_, _) => await CloseTabsAsync(_tabs.ToArray());

        state.CopyFileName = copyFileName;
        state.CopyFilePath = copyFilePath;
        state.Reload = reload;
        state.Close = close;
        state.CloseOthers = closeOthers;
        state.CloseLeft = closeLeft;
        state.CloseRight = closeRight;
        state.CloseAll = closeAll;

        state.Menu.Items.Add(copyFileName);
        state.Menu.Items.Add(copyFilePath);
        state.Menu.Items.Add(new Separator());
        state.Menu.Items.Add(reload);
        state.Menu.Items.Add(new Separator());
        state.Menu.Items.Add(close);
        state.Menu.Items.Add(closeOthers);
        state.Menu.Items.Add(new Separator());
        state.Menu.Items.Add(closeLeft);
        state.Menu.Items.Add(closeRight);
        state.Menu.Items.Add(new Separator());
        state.Menu.Items.Add(closeAll);
    }

    private void UpdateTabHeaderContextMenuState(DocumentTab tab, TabHeaderContextMenuState state)
    {
        var index = _tabs.IndexOf(tab);
        var hasFilePath = tab.Session.FilePath is not null;

        state.CopyFileName!.IsEnabled = hasFilePath;
        state.CopyFilePath!.IsEnabled = hasFilePath;
        state.Reload!.IsEnabled = hasFilePath;
        state.Close!.IsEnabled = index >= 0;
        state.CloseOthers!.IsEnabled = _tabs.Count > 1;
        state.CloseLeft!.IsEnabled = index > 0;
        state.CloseRight!.IsEnabled = index >= 0 && index < _tabs.Count - 1;
        state.CloseAll!.IsEnabled = _tabs.Count > 0;
    }

    private async Task CopyTextAsync(string text)
    {
        try
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
            {
                await clipboard.SetTextAsync(text);
            }
        }
        catch (Exception)
        {
            // Clipboard access is best effort; a platform clipboard failure must not crash the editor.
        }
    }

    private async Task FormatDocumentAsync(DocumentTab tab)
    {
        if (_isClosed || !_tabs.Contains(tab) || _formatOperations.ContainsKey(tab))
        {
            return;
        }

        var session = tab.Session;
        var request = DocumentFormatRequest.Create(
            session.Language.Id,
            session.Document.Text,
            session.FilePath);
        var cancellation = new CancellationTokenSource();
        _formatOperations[tab] = cancellation;

        try
        {
            var formatter = _documentFormatter ??= new DocumentFormatter();
            var result = await Task.Run(
                () => formatter.FormatAsync(request, cancellation.Token),
                cancellation.Token).ConfigureAwait(true);

            if (_isClosed
                || !_tabs.Contains(tab)
                || !string.Equals(session.Language.Id, request.LanguageId, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (!result.IsSuccess)
            {
                await ShowMessageAsync(
                    result.Message ?? $"Could not format \"{session.Title}\".",
                    "Format Document");
                return;
            }

            if (result.Text is not null)
            {
                tab.View.TryApplyFormattedText(request.Text, result.Text);
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            if (!_isClosed && _tabs.Contains(tab))
            {
                await ShowMessageAsync(exception.Message, "Format Document");
            }
        }
        finally
        {
            _formatOperations.Remove(tab);
            cancellation.Dispose();
        }
    }

    private void CancelFormattingForTab(DocumentTab tab)
    {
        if (_formatOperations.TryGetValue(tab, out var cancellation))
        {
            cancellation.Cancel();
        }
    }

    private void CancelAllFormatting()
    {
        foreach (var cancellation in _formatOperations.Values.ToArray())
        {
            cancellation.Cancel();
        }
    }

    private async Task CreateNewDocumentAsync()
    {
        var runtime = EnsureLanguageRuntime();
        var number = _nextUntitledNumber++;
        var session = new DocumentSession(runtime.Catalog, number);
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
        if (drafts.Count == 0)
        {
            return;
        }

        var runtime = EnsureLanguageRuntime();

        foreach (var draft in drafts)
        {
            var title = string.IsNullOrWhiteSpace(draft.Title)
                ? $"Untitled {draft.UntitledNumber}"
                : draft.Title;

            var session = new DocumentSession(runtime.Catalog);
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
        var runtime = EnsureLanguageRuntime();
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
                if (firstOpened is null)
                {
                    firstOpened = existing;
                    if (selectFirst)
                    {
                        SelectTab(existing);
                    }
                }

                continue;
            }

            try
            {
                var session = new DocumentSession(runtime.Catalog);
                await using var stream = new FileStream(
                    normalizedPath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite,
                    4096,
                    FileOptions.Asynchronous);
                await session.LoadFileAsync(stream, normalizedPath);

                var tab = AddDocumentTab(session, draftId: null, select: false);
                await TryTrackFileAsync(normalizedPath);
                if (firstOpened is null)
                {
                    firstOpened = tab;
                    if (selectFirst)
                    {
                        SelectTab(tab);
                    }
                }
            }
            catch (Exception exception) when (IsFileException(exception))
            {
                errors.Add($"{normalizedPath}: {exception.Message}");
            }
        }

        if (selectFirst
            && firstOpened is not null
            && !ReferenceEquals(ActiveTab, firstOpened))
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

    private async Task SaveAllAsync()
    {
        if (_isClosed || _saveAllInProgress)
        {
            return;
        }

        var candidates = _tabs
            .Where(tab => HasUnsavedContent(tab.Session))
            .ToArray();
        if (candidates.Length == 0)
        {
            return;
        }

        _saveAllInProgress = true;
        try
        {
            await _fileChanges.PollNowAsync();
            var externallyChanged = candidates
                .Select(tab => tab.Session)
                .Where(session => session.FilePath is { } path
                    && _fileChanges.GetState(path) is FileChangeState { HasExternalChanges: true })
                .ToArray();

            if (externallyChanged.Length > 0
                && !await ConfirmOverwriteExternalChangesAsync(externallyChanged, saveAll: true))
            {
                return;
            }

            foreach (var tab in candidates)
            {
                if (_isClosed || !_tabs.Contains(tab))
                {
                    continue;
                }

                if (!await SaveDocumentAsync(tab, saveAs: false, promptOnExternalChanges: false))
                {
                    break;
                }
            }
        }
        finally
        {
            _saveAllInProgress = false;
            UpdateSaveAllMenuState();
        }
    }

    private async Task<bool> SaveDocumentAsync(
        DocumentTab tab,
        bool saveAs,
        bool promptOnExternalChanges = true)
    {
        var session = tab.Session;
        var previousPath = session.FilePath;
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

        if (promptOnExternalChanges
            && previousPath is not null
            && _pathComparer.Equals(previousPath, targetPath))
        {
            await _fileChanges.PollNowAsync();
            if (_fileChanges.GetState(targetPath) is FileChangeState { HasExternalChanges: true }
                && !await ConfirmOverwriteExternalChangesAsync([session]))
            {
                return false;
            }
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

        if (previousPath is null || !_pathComparer.Equals(previousPath, targetPath))
        {
            if (previousPath is not null)
            {
                await TryUntrackFileAsync(previousPath);
            }

            await TryTrackFileAsync(targetPath);
        }
        else
        {
            await TryAcknowledgeFileAsync(targetPath);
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

    private async Task<bool> ConfirmOverwriteExternalChangesAsync(
        IReadOnlyList<DocumentSession> sessions,
        bool saveAll = false)
    {
        string message;
        if (sessions.Count == 1)
        {
            message =
                $"\"{sessions[0].Title}\" has changed or was removed from disk since it was opened. "
                + "Saving will overwrite or recreate it.";
        }
        else
        {
            var names = string.Join("\n", sessions.Select(session => $"• {session.Title}"));
            message =
                "The following files have changed or were removed from disk since they were opened:\n\n"
                + names
                + "\n\nSaving will overwrite or recreate them.";
        }

        var dialog = new ConfirmationDialog
        {
            Title = "Overwrite changes on disk?",
            Message = message,
            ConfirmLabel = saveAll ? "Overwrite and Save All" : "Overwrite and Save"
        };

        return await dialog.ShowDialog<bool>(this);
    }

    private static bool HasUnsavedContent(DocumentSession session)
    {
        return session.IsDirty || (session.IsUntitled && session.Document.TextLength > 0);
    }

    private void UpdateSaveAllMenuState()
    {
        SaveAllMenuItem.IsEnabled = _tabs.Any(tab => HasUnsavedContent(tab.Session));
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

    private async Task<bool> CloseTabAsync(DocumentTab tab)
    {
        if (!_tabs.Contains(tab))
        {
            return false;
        }

        CancelFormattingForTab(tab);
        var session = tab.Session;

        if (HasUnsavedContent(session))
        {
            var message = session.IsUntitled
                ? $"Save changes to \"{session.Title}\"? Closing this tab discards its cached draft."
                : $"Save changes to \"{session.Title}\"?";
            var choice = await PromptSaveChangesAsync(
                message,
                session.IsUntitled ? "Discard" : "Don't Save");

            if (choice == SaveChangesChoice.Cancel)
            {
                return false;
            }

            if (choice == SaveChangesChoice.Save && !await SaveDocumentAsync(tab, saveAs: false))
            {
                return false;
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
                return false;
            }
        }

        await RemoveDocumentTabAsync(tab);
        return true;
    }

    private async Task CloseTabsAsync(IReadOnlyList<DocumentTab> tabs)
    {
        foreach (var tab in tabs)
        {
            if (!_tabs.Contains(tab))
            {
                continue;
            }

            if (!await CloseTabAsync(tab))
            {
                return;
            }
        }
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
        CancelAllFormatting();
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
        var hasAlt = (e.KeyModifiers & KeyModifiers.Alt) != 0;

        if (hasControl && hasAlt && !hasShift && e.Key == Key.S)
        {
            _ = SaveAllAsync();
            return true;
        }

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
                case Key.OemPlus:
                case Key.Add:
                    ChangeZoom(_settings.ZoomIn());
                    return true;
                case Key.OemMinus:
                case Key.Subtract:
                    ChangeZoom(_settings.ZoomOut());
                    return true;
                case Key.D0:
                case Key.NumPad0:
                    ChangeZoom(_settings.ResetZoom());
                    return true;
            }
        }

        if (hasControl && hasShift && e.Key == Key.S)
        {
            _ = SaveActiveDocumentAsync(saveAs: true);
            return true;
        }

        if (hasControl && hasShift && e.Key == Key.OemPlus)
        {
            ChangeZoom(_settings.ZoomIn());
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

    private sealed record LanguageRuntime(RegistryOptions Options, EditorLanguageCatalog Catalog);

    private sealed class EditorContextMenuState
    {
        public ContextMenu Menu { get; } = new();

        public MenuItem? Cut { get; set; }

        public MenuItem? Copy { get; set; }

        public MenuItem? Paste { get; set; }

        public MenuItem? CollapseAll { get; set; }

        public MenuItem? ExpandAll { get; set; }

        public MenuItem? WordWrap { get; set; }

        public MenuItem? Format { get; set; }
    }

    private sealed class TabHeaderContextMenuState
    {
        public ContextMenu Menu { get; } = new();

        public MenuItem? CopyFileName { get; set; }

        public MenuItem? CopyFilePath { get; set; }

        public MenuItem? Reload { get; set; }

        public MenuItem? Close { get; set; }

        public MenuItem? CloseOthers { get; set; }

        public MenuItem? CloseLeft { get; set; }

        public MenuItem? CloseRight { get; set; }

        public MenuItem? CloseAll { get; set; }
    }
}
