using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using OmniPad.Core.Ai;
using OmniPad.Core.Export;
using OmniPad.Core.Model;
using OmniPad.Core.Serialization;
using OmniPad.Editor;
using OmniPad.Interop;
using OmniPad.Services;

namespace OmniPad.Views;

public sealed record QuickSwitchItem(
    string Icon,
    string Title,
    string Subtitle,
    string Badge,
    DocumentSession? Session,
    string? FilePath);

public partial class MainWindow : Window
{
    private const string OpenSaveFilter = "OmniPad dokument (*.opad)|*.opad|Markdown (*.md)|*.md|Textový soubor (*.txt)|*.txt|Všechny soubory (*.*)|*.*";

    private readonly SettingsService _settingsService;
    private readonly AppSettings _settings;
    private readonly AutosaveService _autosave;
    private readonly FileWatchService _fileWatcher = new();
    private readonly ObservableCollection<DocumentSession> _sessions = [];

    private readonly FormattingController _formatting;
    private readonly SmartPasteService _smartPaste;

    private readonly DispatcherTimer _autosaveTimer;
    private readonly DispatcherTimer _statsTimer;
    private readonly DispatcherTimer _toastTimer;

    private DocumentSession? _activeSession;
    private bool _isLoadingDocument;
    private bool _isReadOnlyMode;
    private bool _isSourceMode;
    private bool _suppressSourceChanged;

    private Action? _currentToastAction;
    private List<TextRange> _findMatches = [];
    private int _currentFindIndex = -1;

    public MainWindow(SettingsService settingsService, string[] startupFileArgs, string? stdinContent)
    {
        InitializeComponent();

        _settingsService = settingsService;
        _settings = settingsService.Current;
        _autosave = new AutosaveService(settingsService.DraftsDirectory);

        TabsItemsControl.ItemsSource = _sessions;

        _formatting = new FormattingController(
            MainEditor,
            () => _settings.ResolveBaseFontSize(),
            OnProgrammaticMutation,
            OpenExternalLink);

        _smartPaste = new SmartPasteService(
            MainEditor,
            () => _settings.ResolveBaseFontSize(),
            OnProgrammaticMutation,
            OpenExternalLink);

        MainEditor.Formatting = _formatting;
        MainEditor.SmartPaste = _smartPaste;
        MainEditor.LinkActivated = OpenExternalLink;
        MainEditor.AutoFormatOnType = _settings.AutoFormatOnType;
        MainEditor.BaseFontSize = _settings.ResolveBaseFontSize();
        MainEditor.SmartPastePerformed += OnSmartPastePerformed;
        MainEditor.ZoomChanged += OnEditorZoomChanged;
        MainEditor.DocumentMutated += OnProgrammaticMutation;

        _autosaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
        _autosaveTimer.Tick += (_, _) =>
        {
            _autosaveTimer.Stop();
            PersistActiveDraft();
        };

        _statsTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _statsTimer.Tick += (_, _) =>
        {
            _statsTimer.Stop();
            RefreshDocumentStatsAndOutline();
        };

        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4.2) };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            ToastPanel.Visibility = Visibility.Collapsed;
            _currentToastAction = null;
        };

        _fileWatcher.ExternalFileChanged += OnExternalFileChanged;

        RestoreWindowBounds();
        ApplyPreferencesToUi();
        InitializeTabs(startupFileArgs, stdinContent);

        Loaded += (_, _) =>
        {
            MainEditor.Focus();
            RefreshRecentFilesMenu();
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ThemeService.ApplyWindowChrome(this);
    }

    // ==================== Initialization & Session Lifecycle ====================

    private void RestoreWindowBounds()
    {
        Width = Math.Clamp(_settings.WindowWidth, 520, SystemParameters.VirtualScreenWidth);
        Height = Math.Clamp(_settings.WindowHeight, 380, SystemParameters.VirtualScreenHeight);

        if (_settings.WindowLeft.HasValue && _settings.WindowTop.HasValue &&
            _settings.WindowLeft.Value >= SystemParameters.VirtualScreenLeft - 100 &&
            _settings.WindowTop.Value >= SystemParameters.VirtualScreenTop - 50 &&
            _settings.WindowLeft.Value < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 100 &&
            _settings.WindowTop.Value < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 100)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = _settings.WindowLeft.Value;
            Top = _settings.WindowTop.Value;
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        if (_settings.WindowMaximized)
            WindowState = WindowState.Maximized;
    }

    private void ApplyPreferencesToUi()
    {
        MainEditor.AutoFormatOnType = _settings.AutoFormatOnType;
        MainEditor.BaseFontSize = _settings.ResolveBaseFontSize();

        DocumentColumnContainer.MaxWidth = _settings.WideMode ? 1140 : 780;
        WideModeMenuItem.IsChecked = _settings.WideMode;

        SetOutlineVisible(_settings.ShowOutline, saveSetting: false);
        UpdateLastHighlightSwatch();
        UpdateThemeIcon();
    }

    private void InitializeTabs(string[] startupFileArgs, string? stdinContent)
    {
        // 1. Restore previously open / pinned tabs silently
        foreach (var saved in _settings.OpenTabs)
        {
            if (!string.IsNullOrWhiteSpace(saved.FilePath) && File.Exists(saved.FilePath))
            {
                var session = LoadSessionFromFile(saved.FilePath, saved.Id, saved.IsPinned);
                if (session is not null)
                    _sessions.Add(session);
            }
            else
            {
                string? draftContent = _autosave.TryLoadDraft(saved.Id);
                if (draftContent is not null)
                {
                    var doc = OpadParser.Parse(draftContent);
                    var session = CreateSessionFromOpad(doc, saved.Title, filePath: null, id: saved.Id, isPinned: saved.IsPinned, isDirty: false);
                    session.SaveStatusLabel = "Koncept zálohován";
                    _sessions.Add(session);
                }
            }
        }

        // 2. Open CLI files if passed
        DocumentSession? cliTarget = null;
        foreach (var file in startupFileArgs)
        {
            if (File.Exists(file))
                cliTarget = OpenOrActivateFile(file);
            else if (!string.IsNullOrWhiteSpace(file))
            {
                // New file path passed on CLI
                var s = CreateSessionFromOpad(OpadDocument.CreateEmpty(), Path.GetFileNameWithoutExtension(file), filePath: file);
                s.IsDirty = true;
                _sessions.Add(s);
                cliTarget = s;
            }
        }

        // 3. Stdin piped document (e.g. from AI CLI)
        if (!string.IsNullOrWhiteSpace(stdinContent))
        {
            var doc = OpadParser.Parse(stdinContent);
            string title = doc.InferTitle() ?? $"AI Dokument {DateTime.Now:HH:mm}";
            var s = CreateSessionFromOpad(doc, title, filePath: null, isDirty: true);
            _sessions.Add(s);
            cliTarget = s;
        }

        // 4. First launch ever -> open helpful pinned HR cheat-sheet welcome tab
        if (_sessions.Count == 0)
        {
            var welcomeDoc = OpadParser.Parse(AiPromptTemplates.WelcomeDemoDocument);
            var welcomeSession = CreateSessionFromOpad(welcomeDoc, "HR Tahák (Ukázka)", filePath: null, isPinned: true, isDirty: false);
            welcomeSession.SaveStatusLabel = "Ukázkový tahák";
            _sessions.Add(welcomeSession);
            _autosave.SaveDraft(welcomeSession.Id, AiPromptTemplates.WelcomeDemoDocument);
        }

        SortTabsPinnedFirst();

        if (cliTarget is not null)
        {
            ActivateSession(cliTarget);
        }
        else
        {
            int idx = Math.Clamp(_settings.ActiveTabIndex, 0, _sessions.Count - 1);
            ActivateSession(_sessions[idx]);
        }
    }

    public void HandleExternalActivation(string[] args)
    {
        WindowNative.BringToForeground(this);
        foreach (var path in args)
        {
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                OpenOrActivateFile(path);
        }
    }

    private DocumentSession CreateSessionFromOpad(
        OpadDocument doc,
        string fallbackTitle,
        string? filePath = null,
        string? id = null,
        bool isPinned = false,
        bool isDirty = false)
    {
        var flow = FlowDocumentMapper.ToFlowDocument(
            doc,
            _settings.ResolveBaseFontSize(),
            OnProgrammaticMutation,
            OpenExternalLink);

        string title = !string.IsNullOrWhiteSpace(filePath)
            ? Path.GetFileNameWithoutExtension(filePath)
            : (doc.InferTitle() ?? fallbackTitle);

        return new DocumentSession
        {
            Id = id ?? Guid.NewGuid().ToString("N"),
            Title = title,
            FilePath = filePath,
            IsPinned = isPinned,
            IsDirty = isDirty,
            Document = flow,
            Metadata = doc.Metadata,
            LastSavedHash = AutosaveService.ComputeHash(OpadSerializer.Serialize(doc)),
            SaveStatusLabel = filePath is null ? "Koncept zálohován" : "Uloženo"
        };
    }

    private DocumentSession? LoadSessionFromFile(string filePath, string? id = null, bool isPinned = false)
    {
        try
        {
            string full = Path.GetFullPath(filePath);
            string raw = AutosaveService.ReadUtf8WithRetry(full);
            var doc = OpadParser.Parse(raw);
            var session = CreateSessionFromOpad(doc, Path.GetFileNameWithoutExtension(full), full, id, isPinned, isDirty: false);
            session.LastSavedHash = AutosaveService.ComputeHash(raw);
            _fileWatcher.WatchFile(full);
            _settingsService.AddRecentFile(full);
            return session;
        }
        catch (Exception ex)
        {
            ShowToast($"Nepodařilo se otevřít soubor: {ex.Message}");
            return null;
        }
    }

    private DocumentSession? OpenOrActivateFile(string filePath)
    {
        string full = Path.GetFullPath(filePath);
        var existing = _sessions.FirstOrDefault(s =>
            !string.IsNullOrWhiteSpace(s.FilePath) &&
            string.Equals(Path.GetFullPath(s.FilePath), full, StringComparison.OrdinalIgnoreCase));

        if (existing is not null)
        {
            ActivateSession(existing);
            return existing;
        }

        var loaded = LoadSessionFromFile(full);
        if (loaded is null) return null;

        _sessions.Add(loaded);
        SortTabsPinnedFirst();
        ActivateSession(loaded);
        RefreshRecentFilesMenu();
        return loaded;
    }

    private void ActivateSession(DocumentSession session)
    {
        if (_activeSession == session) return;

        // If switching away from source mode, commit edits into current session first
        if (_isSourceMode && _activeSession is not null)
            SyncSourceBoxToActiveFlowDocument();

        if (_activeSession is not null)
        {
            _activeSession.ScrollOffset = EditorScrollViewer.VerticalOffset;
            _activeSession.IsActive = false;
        }

        _activeSession = session;
        _activeSession.IsActive = true;

        _isLoadingDocument = true;
        try
        {
            MainEditor.Document = session.Document;
            FormattingController.RebindSemanticBrushes(session.Document);
            FlowDocumentMapper.RefreshFontScale(session.Document, _settings.ResolveBaseFontSize());

            if (_isSourceMode)
            {
                _suppressSourceChanged = true;
                SourceTextBox.Text = SerializeSession(session);
                _suppressSourceChanged = false;
            }
        }
        finally
        {
            _isLoadingDocument = false;
        }

        ExternalChangeBanner.Visibility = session.HasExternalConflict ? Visibility.Visible : Visibility.Collapsed;
        EditorScrollViewer.ScrollToVerticalOffset(session.ScrollOffset);

        UpdateWindowTitle();
        UpdateStatusBar();
        RefreshDocumentStatsAndOutline();
        SyncToolbarSelectionState();

        if (FindBarPanel.Visibility == Visibility.Visible)
            ExecuteFind(FindTextBox.Text, jumpToFirst: false);

        if (!_isSourceMode)
            MainEditor.Focus();
    }

    private void SortTabsPinnedFirst()
    {
        var ordered = _sessions.OrderByDescending(s => s.IsPinned).ToList();
        for (int i = 0; i < ordered.Count; i++)
        {
            int curIdx = _sessions.IndexOf(ordered[i]);
            if (curIdx != i)
                _sessions.Move(curIdx, i);
        }
    }

    private void CreateNewTab(OpadDocument? initialDoc = null, string? customTitle = null)
    {
        string defaultTitle = customTitle ?? $"Poznámka {DateTime.Now:dd.MM. HH:mm}";
        var doc = initialDoc ?? OpadDocument.CreateEmpty();
        var session = CreateSessionFromOpad(doc, defaultTitle, filePath: null, isDirty: false);
        session.SaveStatusLabel = "Koncept zálohován";
        _sessions.Add(session);
        SortTabsPinnedFirst();
        ActivateSession(session);
        MainEditor.CaretPosition = session.Document.ContentStart;
        MainEditor.Focus();
    }

    private void CloseSession(DocumentSession session, bool force = false)
    {
        if (session.IsPinned && !force)
        {
            ShowToast("Připnutou záložku nelze omylem zavřít – nejprve ji odepni pravým klikem.");
            return;
        }

        if (session.IsDirty && !string.IsNullOrWhiteSpace(session.FilePath))
        {
            var res = MessageBox.Show(
                this,
                $"Dokument „{session.Title}“ má neuložené změny. Chceš jej před zavřením uložit?",
                "OmniPad",
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Question);

            if (res == MessageBoxResult.Cancel) return;
            if (res == MessageBoxResult.Yes && !SaveSession(session, saveAs: false)) return;
        }

        int idx = _sessions.IndexOf(session);
        _fileWatcher.UnwatchFile(session.FilePath);
        if (string.IsNullOrWhiteSpace(session.FilePath))
            _autosave.DeleteDraft(session.Id);

        _sessions.Remove(session);

        if (_sessions.Count == 0)
        {
            _activeSession = null;
            CreateNewTab();
        }
        else if (_activeSession == session)
        {
            _activeSession = null;
            int nextIdx = Math.Clamp(idx, 0, _sessions.Count - 1);
            ActivateSession(_sessions[nextIdx]);
        }
    }

    // ==================== Saving, Loading & Auto-Reload ====================

    private string SerializeSession(DocumentSession session)
    {
        var ast = FlowDocumentMapper.FromFlowDocument(session.Document, session.Metadata);
        return OpadSerializer.Serialize(ast);
    }

    private bool SaveSession(DocumentSession session, bool saveAs)
    {
        if (_isSourceMode && session == _activeSession)
            SyncSourceBoxToActiveFlowDocument();

        string? targetPath = session.FilePath;
        if (saveAs || string.IsNullOrWhiteSpace(targetPath))
        {
            var dlg = new SaveFileDialog
            {
                Title = "Uložit dokument OmniPad",
                Filter = OpenSaveFilter,
                DefaultExt = ".opad",
                FileName = SanitizeFileName(session.Title)
            };
            if (dlg.ShowDialog(this) != true)
                return false;

            targetPath = dlg.FileName;
        }

        try
        {
            string content = SerializeSession(session);
            _fileWatcher.SuppressBriefly(targetPath, 1000);
            AutosaveService.WriteAtomicUtf8(targetPath, content);

            if (!string.IsNullOrWhiteSpace(session.FilePath) &&
                !string.Equals(session.FilePath, targetPath, StringComparison.OrdinalIgnoreCase))
            {
                _fileWatcher.UnwatchFile(session.FilePath);
            }

            session.FilePath = targetPath;
            session.Title = Path.GetFileNameWithoutExtension(targetPath);
            session.LastSavedHash = AutosaveService.ComputeHash(content);
            session.IsDirty = false;
            session.HasExternalConflict = false;
            session.SaveStatusLabel = $"Uloženo ({DateTime.Now:HH:mm})";
            _autosave.DeleteDraft(session.Id);

            _fileWatcher.WatchFile(targetPath);
            _settingsService.AddRecentFile(targetPath);
            RefreshRecentFilesMenu();

            ExternalChangeBanner.Visibility = Visibility.Collapsed;
            UpdateWindowTitle();
            UpdateStatusBar();
            ShowToast($"Uloženo: {Path.GetFileName(targetPath)}");
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Nepodařilo se uložit soubor:\n{ex.Message}", "OmniPad", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
    }

    private void PersistActiveDraft()
    {
        if (_activeSession is null) return;
        if (_isSourceMode)
            SyncSourceBoxToActiveFlowDocument();

        string content = SerializeSession(_activeSession);

        // Auto-update untitled tab title from first heading/line
        if (string.IsNullOrWhiteSpace(_activeSession.FilePath))
        {
            var parsedTitle = OpadParser.Parse(content).InferTitle();
            if (!string.IsNullOrWhiteSpace(parsedTitle))
                _activeSession.Title = parsedTitle;

            _autosave.SaveDraft(_activeSession.Id, content);
            _activeSession.SaveStatusLabel = $"Koncept zálohován ({DateTime.Now:HH:mm})";
        }
        else
        {
            // Keep crash recovery copy for dirty saved files too
            if (_activeSession.IsDirty)
                _autosave.SaveDraft(_activeSession.Id, content);
        }

        UpdateStatusBar();
    }

    private void OnExternalFileChanged(string fullPath)
    {
        Dispatcher.Invoke(() =>
        {
            if (!_settings.AutoReloadExternalChanges) return;

            var session = _sessions.FirstOrDefault(s =>
                !string.IsNullOrWhiteSpace(s.FilePath) &&
                string.Equals(Path.GetFullPath(s.FilePath), fullPath, StringComparison.OrdinalIgnoreCase));

            if (session is null || !File.Exists(fullPath)) return;

            try
            {
                string diskContent = AutosaveService.ReadUtf8WithRetry(fullPath);
                string newHash = AutosaveService.ComputeHash(diskContent);
                if (string.Equals(newHash, session.LastSavedHash, StringComparison.Ordinal))
                    return;

                if (!session.IsDirty)
                {
                    ReloadSessionFromDisk(session, diskContent, newHash);
                    ShowToast($"Aktualizováno z disku: {session.FileName}");
                }
                else
                {
                    session.HasExternalConflict = true;
                    if (session == _activeSession)
                        ExternalChangeBanner.Visibility = Visibility.Visible;
                }
            }
            catch { }
        });
    }

    private void ReloadSessionFromDisk(DocumentSession session, string rawContent, string hash)
    {
        double savedScroll = session == _activeSession ? EditorScrollViewer.VerticalOffset : session.ScrollOffset;
        var doc = OpadParser.Parse(rawContent);
        session.Metadata = doc.Metadata;
        session.Document = FlowDocumentMapper.ToFlowDocument(doc, _settings.ResolveBaseFontSize(), OnProgrammaticMutation, OpenExternalLink);
        session.LastSavedHash = hash;
        session.IsDirty = false;
        session.HasExternalConflict = false;
        session.SaveStatusLabel = $"Načteno z disku ({DateTime.Now:HH:mm})";

        if (session == _activeSession)
        {
            _isLoadingDocument = true;
            MainEditor.Document = session.Document;
            if (_isSourceMode)
            {
                _suppressSourceChanged = true;
                SourceTextBox.Text = rawContent;
                _suppressSourceChanged = false;
            }
            _isLoadingDocument = false;
            ExternalChangeBanner.Visibility = Visibility.Collapsed;
            EditorScrollViewer.ScrollToVerticalOffset(savedScroll);
            RefreshDocumentStatsAndOutline();
            UpdateStatusBar();
        }
    }

    // ==================== Editor Events, Stats & Outline ====================

    private void OnEditorTextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isLoadingDocument || _activeSession is null) return;
        MarkActiveSessionModified();
    }

    private void OnProgrammaticMutation()
    {
        if (_isLoadingDocument || _activeSession is null) return;
        MarkActiveSessionModified();
        SyncToolbarSelectionState();
    }

    private void MarkActiveSessionModified()
    {
        if (_activeSession is null) return;
        if (!string.IsNullOrWhiteSpace(_activeSession.FilePath))
        {
            _activeSession.IsDirty = true;
            _activeSession.SaveStatusLabel = "Neuložené změny";
        }
        else
        {
            _activeSession.SaveStatusLabel = "Ukládání konceptu…";
        }

        UpdateWindowTitle();
        UpdateStatusBar();

        _autosaveTimer.Stop();
        _autosaveTimer.Start();

        _statsTimer.Stop();
        _statsTimer.Start();
    }

    private void OnEditorSelectionChanged(object sender, RoutedEventArgs e)
    {
        if (_isLoadingDocument) return;
        SyncToolbarSelectionState();
    }

    private void SyncToolbarSelectionState()
    {
        if (_activeSession is null) return;
        var state = _formatting.GetSelectionState();

        BlockStyleLabel.Text = state.BlockKind switch
        {
            OmniBlockKind.H1 => "Nadpis 1",
            OmniBlockKind.H2 => "Nadpis 2",
            OmniBlockKind.H3 => "Nadpis 3",
            OmniBlockKind.H4 => "Nadpis 4",
            _ => "Normální text"
        };

        BoldBtn.IsChecked = state.IsBold;
        ItalicBtn.IsChecked = state.IsItalic;
        UnderlineBtn.IsChecked = state.IsUnderline;
        StrikeBtn.IsChecked = state.IsStrikethrough;
        InlineCodeBtn.IsChecked = state.IsInlineCode;
        BulletListBtn.IsChecked = state.IsInBulletList;
        OrderedListBtn.IsChecked = state.IsInOrderedList;
        TaskListBtn.IsChecked = state.IsInTaskItem;
    }

    private void RefreshDocumentStatsAndOutline()
    {
        if (_activeSession is null) return;

        int words = FlowDocumentMapper.CountWords(_activeSession.Document);
        int readMins = Math.Max(1, (int)Math.Ceiling(words / 200.0));
        WordCountText.Text = words == 0 ? "0 slov" : $"{words} slov · ~{readMins} min čtení";

        var outline = FlowDocumentMapper.ExtractOutline(_activeSession.Document);
        OutlineItemsControl.ItemsSource = outline;
        EmptyOutlineHint.Visibility = outline.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateWindowTitle()
    {
        if (_activeSession is null)
        {
            Title = "OmniPad";
            return;
        }
        string dirtyMark = _activeSession.IsDirty ? "• " : "";
        Title = $"{dirtyMark}{_activeSession.Title} — OmniPad";
    }

    private void UpdateStatusBar()
    {
        if (_activeSession is null) return;
        SaveStatusText.Text = _activeSession.SaveStatusLabel;
        FormatBadgeText.Text = _activeSession.FileExtensionLabel;

        string dotResource = _activeSession.IsDirty ? "WarningBrush" : "SuccessBrush";
        if (Application.Current.TryFindResource(dotResource) is Brush b)
            StatusDot.Fill = b;
    }

    // ==================== Global Keyboard Shortcuts ====================

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var mods = Keyboard.Modifiers;

        // Escape closes overlays in priority order
        if (e.Key == Key.Escape)
        {
            if (QuickSwitcherBackdrop.Visibility == Visibility.Visible)
            {
                CloseQuickSwitcher();
                e.Handled = true;
                return;
            }
            if (FindBarPanel.Visibility == Visibility.Visible)
            {
                CloseFindBar();
                e.Handled = true;
                return;
            }
        }

        if (mods == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.N: CreateNewTab(); e.Handled = true; return;
                case Key.O: OpenFileWithDialog(); e.Handled = true; return;
                case Key.S: if (_activeSession is not null) SaveSession(_activeSession, saveAs: false); e.Handled = true; return;
                case Key.W: if (_activeSession is not null) CloseSession(_activeSession); e.Handled = true; return;
                case Key.P: OpenQuickSwitcher(); e.Handled = true; return;
                case Key.F: OpenFindBar(); e.Handled = true; return;
                case Key.K: OpenLinkDialog(); e.Handled = true; return;
                case Key.E: _formatting.ToggleInlineCode(); e.Handled = true; return;
                case Key.Oem5: _formatting.ClearFormatting(); e.Handled = true; return; // Ctrl+\
                case Key.D0 or Key.NumPad0: MainEditor.SetZoom(1.0); e.Handled = true; return;
                case Key.OemPlus or Key.Add: MainEditor.SetZoom(MainEditor.ZoomFactor + 0.1); e.Handled = true; return;
                case Key.OemMinus or Key.Subtract: MainEditor.SetZoom(MainEditor.ZoomFactor - 0.1); e.Handled = true; return;
                case Key.Tab: CycleTabs(+1); e.Handled = true; return;
                case >= Key.D1 and <= Key.D9:
                    int tabIdx = e.Key - Key.D1;
                    if (tabIdx < _sessions.Count) ActivateSession(_sessions[tabIdx]);
                    e.Handled = true;
                    return;
            }
        }
        else if (mods == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            switch (e.Key)
            {
                case Key.S: if (_activeSession is not null) SaveSession(_activeSession, saveAs: true); e.Handled = true; return;
                case Key.R: ToggleReadMode(); e.Handled = true; return;
                case Key.T: ToggleTopMost(); e.Handled = true; return;
                case Key.O: SetOutlineVisible(OutlinePanel.Visibility != Visibility.Visible); e.Handled = true; return;
                case Key.H: ApplyHighlightAndRemember(_settings.LastHighlightColor); e.Handled = true; return;
                case Key.X: _formatting.ToggleStrikethrough(); e.Handled = true; return;
                case Key.D8: _formatting.ToggleBulletList(); e.Handled = true; return;
                case Key.D7: _formatting.ToggleOrderedList(); e.Handled = true; return;
                case Key.D9: _formatting.ToggleTaskItem(); e.Handled = true; return;
                case Key.C: CopyCleanMarkdownToClipboard(); e.Handled = true; return;
                case Key.M: ToggleSourceMode(); e.Handled = true; return;
                case Key.Tab: CycleTabs(-1); e.Handled = true; return;
            }
        }
        else if (mods == (ModifierKeys.Control | ModifierKeys.Alt))
        {
            switch (e.Key)
            {
                case Key.D0: _formatting.SetBlockStyle(OmniBlockKind.Normal); e.Handled = true; return;
                case Key.D1: _formatting.SetBlockStyle(OmniBlockKind.H1); e.Handled = true; return;
                case Key.D2: _formatting.SetBlockStyle(OmniBlockKind.H2); e.Handled = true; return;
                case Key.D3: _formatting.SetBlockStyle(OmniBlockKind.H3); e.Handled = true; return;
            }
        }
    }

    private void CycleTabs(int delta)
    {
        if (_sessions.Count <= 1 || _activeSession is null) return;
        int cur = _sessions.IndexOf(_activeSession);
        int next = (cur + delta + _sessions.Count) % _sessions.Count;
        ActivateSession(_sessions[next]);
    }

    // ==================== Toolbar & Formatting Click Handlers ====================

    private void OnBlockStyleDropdownClick(object sender, RoutedEventArgs e) => OpenButtonContextMenu(BlockStyleButton);
    private void OnHighlightDropdownClick(object sender, RoutedEventArgs e) => OpenButtonContextMenu(HighlightDropdownBtn);
    private void OnInsertBlockDropdownClick(object sender, RoutedEventArgs e) => OpenButtonContextMenu(InsertBlockBtn);
    private void OnAiDropdownClick(object sender, RoutedEventArgs e) => OpenButtonContextMenu(AiMenuBtn);
    private void OnMoreMenuClick(object sender, RoutedEventArgs e)
    {
        RefreshRecentFilesMenu();
        SourceViewMenuItem.IsChecked = _isSourceMode;
        WideModeMenuItem.IsChecked = _settings.WideMode;
        OpenButtonContextMenu(MoreMenuBtn);
    }

    private static void OpenButtonContextMenu(Button btn)
    {
        if (btn.ContextMenu is null) return;
        btn.ContextMenu.PlacementTarget = btn;
        btn.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        btn.ContextMenu.IsOpen = true;
    }

    private void OnSetStyleNormal(object sender, RoutedEventArgs e) => _formatting.SetBlockStyle(OmniBlockKind.Normal);
    private void OnSetStyleH1(object sender, RoutedEventArgs e) => _formatting.SetBlockStyle(OmniBlockKind.H1);
    private void OnSetStyleH2(object sender, RoutedEventArgs e) => _formatting.SetBlockStyle(OmniBlockKind.H2);
    private void OnSetStyleH3(object sender, RoutedEventArgs e) => _formatting.SetBlockStyle(OmniBlockKind.H3);

    private void OnBoldClick(object sender, RoutedEventArgs e) => _formatting.ToggleBold();
    private void OnItalicClick(object sender, RoutedEventArgs e) => _formatting.ToggleItalic();
    private void OnUnderlineClick(object sender, RoutedEventArgs e) => _formatting.ToggleUnderline();
    private void OnStrikeClick(object sender, RoutedEventArgs e) => _formatting.ToggleStrikethrough();
    private void OnInlineCodeClick(object sender, RoutedEventArgs e) => _formatting.ToggleInlineCode();

    private void OnApplyLastHighlightClick(object sender, RoutedEventArgs e) => ApplyHighlightAndRemember(_settings.LastHighlightColor);
    private void OnHighlightYellow(object sender, RoutedEventArgs e) => ApplyHighlightAndRemember(SemanticColor.Yellow);
    private void OnHighlightGreen(object sender, RoutedEventArgs e) => ApplyHighlightAndRemember(SemanticColor.Green);
    private void OnHighlightBlue(object sender, RoutedEventArgs e) => ApplyHighlightAndRemember(SemanticColor.Blue);
    private void OnHighlightRed(object sender, RoutedEventArgs e) => ApplyHighlightAndRemember(SemanticColor.Red);
    private void OnHighlightPurple(object sender, RoutedEventArgs e) => ApplyHighlightAndRemember(SemanticColor.Purple);
    private void OnHighlightClear(object sender, RoutedEventArgs e) => _formatting.ApplyHighlight(null);

    private void OnTextColorGreen(object sender, RoutedEventArgs e) => _formatting.ApplyTextColor(SemanticColor.Green);
    private void OnTextColorBlue(object sender, RoutedEventArgs e) => _formatting.ApplyTextColor(SemanticColor.Blue);
    private void OnTextColorRed(object sender, RoutedEventArgs e) => _formatting.ApplyTextColor(SemanticColor.Red);
    private void OnTextColorYellow(object sender, RoutedEventArgs e) => _formatting.ApplyTextColor(SemanticColor.Yellow);
    private void OnTextColorClear(object sender, RoutedEventArgs e) => _formatting.ApplyTextColor(null);

    private void ApplyHighlightAndRemember(SemanticColor color)
    {
        _settings.LastHighlightColor = color;
        UpdateLastHighlightSwatch();
        _formatting.ApplyHighlight(color);
    }

    private void UpdateLastHighlightSwatch()
    {
        string key = $"Swatch_{_settings.LastHighlightColor}";
        if (Application.Current.TryFindResource(key) is Brush b)
            LastHighlightBar.Background = b;
    }

    private void OnBulletListClick(object sender, RoutedEventArgs e) => _formatting.ToggleBulletList();
    private void OnOrderedListClick(object sender, RoutedEventArgs e) => _formatting.ToggleOrderedList();
    private void OnTaskListClick(object sender, RoutedEventArgs e) => _formatting.ToggleTaskItem();

    private void OnInsertCalloutNote(object sender, RoutedEventArgs e) => _formatting.InsertCallout(CalloutKind.Note);
    private void OnInsertCalloutTip(object sender, RoutedEventArgs e) => _formatting.InsertCallout(CalloutKind.Tip);
    private void OnInsertCalloutWarning(object sender, RoutedEventArgs e) => _formatting.InsertCallout(CalloutKind.Warning);
    private void OnInsertCalloutCaution(object sender, RoutedEventArgs e) => _formatting.InsertCallout(CalloutKind.Caution);
    private void OnInsertQuote(object sender, RoutedEventArgs e) => _formatting.InsertQuote();
    private void OnInsertCodeBlock(object sender, RoutedEventArgs e) => _formatting.InsertCodeBlock();
    private void OnInsertTable(object sender, RoutedEventArgs e) => _formatting.InsertTable(3, 3);
    private void OnInsertDivider(object sender, RoutedEventArgs e) => _formatting.InsertDivider();
    private void OnInsertLink(object sender, RoutedEventArgs e) => OpenLinkDialog();
    private void OnClearFormattingClick(object sender, RoutedEventArgs e) => _formatting.ClearFormatting();

    private void OpenLinkDialog()
    {
        if (_isReadOnlyMode) return;
        var state = _formatting.GetSelectionState();
        string selectedText = MainEditor.Selection.IsEmpty ? "" : MainEditor.Selection.Text.Trim();
        var dlg = new LinkDialog(state.ExistingLinkUrl, selectedText) { Owner = this };
        if (dlg.ShowDialog() == true)
            _formatting.InsertOrUpdateLink(dlg.Url, dlg.DisplayText);
    }

    // ==================== AI Actions & Smart Paste ====================

    private void OnCopyAiInstructions(object sender, RoutedEventArgs e)
    {
        ClipboardHelper.SetPlainText(AiPromptTemplates.FormatInstructionPrompt);
        ShowToast("Instrukce pro AI zkopírovány – vlož je do ChatGPT, Claude nebo Gemini.");
    }

    private void OnCopyDocForAiEdit(object sender, RoutedEventArgs e)
    {
        if (_activeSession is null) return;
        string source = SerializeSession(_activeSession);
        ClipboardHelper.SetPlainText(AiPromptTemplates.BuildEditDocumentPrompt(source));
        ShowToast("Dokument včetně instrukcí pro AI zkopírován do schránky.");
    }

    private void OnCopyCleanMarkdown(object sender, RoutedEventArgs e) => CopyCleanMarkdownToClipboard();

    private void CopyCleanMarkdownToClipboard()
    {
        if (_activeSession is null) return;
        var doc = FlowDocumentMapper.FromFlowDocument(_activeSession.Document, _activeSession.Metadata);
        ClipboardHelper.SetPlainText(PlainTextExporter.ExportCleanMarkdown(doc));
        ShowToast("Dokument zkopírován jako čistý Markdown.");
    }

    private void OnOpenAiDialog(object sender, RoutedEventArgs e)
    {
        var dlg = new AiPromptDialog(
            () => _activeSession is not null ? SerializeSession(_activeSession) : "",
            InsertDemoDocumentInNewTab)
        { Owner = this };
        dlg.ShowDialog();
    }

    private void OnInsertDemoDocument(object sender, RoutedEventArgs e) => InsertDemoDocumentInNewTab();

    private void InsertDemoDocumentInNewTab()
    {
        var doc = OpadParser.Parse(AiPromptTemplates.WelcomeDemoDocument);
        CreateNewTab(doc, "HR Tahák (Ukázka)");
        ShowToast("Otevřen ukázkový tahák v nové záložce.");
    }

    private void OnSmartPastePerformed(SmartPasteResult result)
    {
        if (!result.AppliedFormatting) return;

        string label = result.Kind == SmartPasteKind.Markdown
            ? "Vloženo s čistým formátováním z Markdownu"
            : "Vloženo s čistým formátováním z HTML";

        ShowToast(label, "Vložit jako prostý text", () =>
        {
            _smartPaste.ReplaceLastPasteWithPlainText(result.RawPlainText);
            ShowToast("Nahrazeno prostým textem.");
        });
    }

    // ==================== View Modes: Read Mode, TopMost, Outline, Theme, Source Mode ====================

    private void OnToggleReadModeClick(object sender, RoutedEventArgs e) => ToggleReadMode();

    private void ToggleReadMode()
    {
        if (_isSourceMode) ToggleSourceMode();
        _isReadOnlyMode = !_isReadOnlyMode;
        MainEditor.IsReadOnly = _isReadOnlyMode;
        ReadModeToggleBtn.IsChecked = _isReadOnlyMode;
        FormattingToolbarBorder.Visibility = _isReadOnlyMode ? Visibility.Collapsed : Visibility.Visible;
        ReadModeBanner.Visibility = _isReadOnlyMode ? Visibility.Visible : Visibility.Collapsed;
        ModeStatusBtn.Content = _isReadOnlyMode ? "Čtecí režim" : "Editační režim";
    }

    private void OnToggleTopMostClick(object sender, RoutedEventArgs e) => ToggleTopMost();

    public void ToggleTopMost()
    {
        bool next = !Topmost;
        WindowNative.SetAlwaysOnTop(this, next);
        TopMostToggleBtn.IsChecked = next;
        ReadModeTopMostBtn.IsChecked = next;
        TopMostIndicatorStrip.Visibility = next ? Visibility.Visible : Visibility.Collapsed;
        ShowToast(next ? "Okno připnuto vždy navrch (Always-on-Top)" : "Připnutí okna navrch vypnuto");
    }

    private void OnToggleOutlineClick(object sender, RoutedEventArgs e) =>
        SetOutlineVisible(OutlinePanel.Visibility != Visibility.Visible);

    private void SetOutlineVisible(bool visible, bool saveSetting = true)
    {
        OutlinePanel.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        OutlineColumn.Width = visible ? new GridLength(220) : new GridLength(0);
        OutlineToggleBtn.IsChecked = visible;
        if (saveSetting) _settings.ShowOutline = visible;
        if (visible) RefreshDocumentStatsAndOutline();
    }

    private void OnOutlineItemClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is OutlineItem item)
        {
            item.TargetParagraph.BringIntoView();
            MainEditor.CaretPosition = item.TargetParagraph.ContentStart;
            MainEditor.Focus();
        }
    }

    private void OnToggleThemeClick(object sender, RoutedEventArgs e)
    {
        _settings.IsDarkTheme = !_settings.IsDarkTheme;
        ThemeService.ApplyTheme(_settings.IsDarkTheme);
        foreach (var s in _sessions)
            FormattingController.RebindSemanticBrushes(s.Document);
        UpdateThemeIcon();
        UpdateLastHighlightSwatch();
    }

    private void UpdateThemeIcon()
    {
        ThemeIconText.Text = _settings.IsDarkTheme ? "☀" : "☾";
    }

    private void OnToggleWideModeClick(object sender, RoutedEventArgs e)
    {
        _settings.WideMode = !_settings.WideMode;
        DocumentColumnContainer.MaxWidth = _settings.WideMode ? 1140 : 780;
        WideModeMenuItem.IsChecked = _settings.WideMode;
    }

    private void OnToggleSourceModeClick(object sender, RoutedEventArgs e) => ToggleSourceMode();

    private void ToggleSourceMode()
    {
        if (_activeSession is null) return;

        if (!_isSourceMode)
        {
            _isSourceMode = true;
            _suppressSourceChanged = true;
            SourceTextBox.Text = SerializeSession(_activeSession);
            _suppressSourceChanged = false;
            EditorScrollViewer.Visibility = Visibility.Collapsed;
            SourceEditorContainer.Visibility = Visibility.Visible;
            SourceTextBox.Focus();
        }
        else
        {
            SyncSourceBoxToActiveFlowDocument();
            _isSourceMode = false;
            SourceEditorContainer.Visibility = Visibility.Collapsed;
            EditorScrollViewer.Visibility = Visibility.Visible;
            MainEditor.Focus();
        }
        SourceViewMenuItem.IsChecked = _isSourceMode;
    }

    private void OnSourceTextBoxChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressSourceChanged || _activeSession is null) return;
        MarkActiveSessionModified();
    }

    private void SyncSourceBoxToActiveFlowDocument()
    {
        if (_activeSession is null) return;
        string raw = SourceTextBox.Text;
        var parsed = OpadParser.Parse(raw);
        _activeSession.Metadata = parsed.Metadata;
        _activeSession.Document = FlowDocumentMapper.ToFlowDocument(
            parsed,
            _settings.ResolveBaseFontSize(),
            OnProgrammaticMutation,
            OpenExternalLink);

        _isLoadingDocument = true;
        MainEditor.Document = _activeSession.Document;
        _isLoadingDocument = false;
        RefreshDocumentStatsAndOutline();
    }

    private void OnEditorZoomChanged(double zoom)
    {
        EditorZoomTransform.ScaleX = zoom;
        EditorZoomTransform.ScaleY = zoom;
        ZoomStatusBtn.Content = $"{Math.Round(zoom * 100)} %";
    }

    private void OnResetZoomClick(object sender, RoutedEventArgs e) => MainEditor.SetZoom(1.0);

    // ==================== Tab Bar Interactions ====================

    private void OnNewTabClick(object sender, RoutedEventArgs e) => CreateNewTab();

    private void OnTabMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is DocumentSession session)
        {
            if (e.ChangedButton == MouseButton.Middle)
            {
                CloseSession(session);
                e.Handled = true;
                return;
            }
            ActivateSession(session);
        }
    }

    private void OnPinTabButtonClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is Button btn && btn.Tag is DocumentSession session)
            TogglePinSession(session);
    }

    public void TogglePinSession(DocumentSession session)
    {
        session.IsPinned = !session.IsPinned;
        SortTabsPinnedFirst();
        SaveOpenTabsSnapshot();
        ShowToast(session.IsPinned
            ? $"Záložka „{session.DisplayTitle}“ připnuta (chráněna před zavřením)"
            : $"Záložka „{session.DisplayTitle}“ odepnuta");
    }

    private void SaveOpenTabsSnapshot()
    {
        _settings.OpenTabs = _sessions.Select(s => new SavedTabEntry
        {
            Id = s.Id,
            FilePath = s.FilePath,
            Title = s.Title,
            IsPinned = s.IsPinned
        }).ToList();
        _settings.ActiveTabIndex = _activeSession is not null ? Math.Max(0, _sessions.IndexOf(_activeSession)) : 0;
        _settingsService.Save();
    }

    public IReadOnlyList<DocumentSession> OpenSessions => _sessions;

    private void OnCloseTabButtonClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is Button btn && btn.Tag is DocumentSession session)
            CloseSession(session);
    }

    private void OnTabContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.DataContext is not DocumentSession session || fe.ContextMenu is null)
            return;

        var menu = fe.ContextMenu;
        menu.Items.Clear();

        var pinItem = new MenuItem
        {
            Header = session.IsPinned ? "Odepnout záložku" : "Připnout záložku (chrání před zavřením)"
        };
        pinItem.Click += (_, _) => TogglePinSession(session);
        menu.Items.Add(pinItem);

        var saveItem = new MenuItem { Header = "Uložit", InputGestureText = "Ctrl+S" };
        saveItem.Click += (_, _) => SaveSession(session, saveAs: false);
        menu.Items.Add(saveItem);

        var saveAsItem = new MenuItem { Header = "Uložit jako…" };
        saveAsItem.Click += (_, _) => SaveSession(session, saveAs: true);
        menu.Items.Add(saveAsItem);

        if (!string.IsNullOrWhiteSpace(session.FilePath))
        {
            var copyPathItem = new MenuItem { Header = "Zkopírovat cestu k souboru" };
            copyPathItem.Click += (_, _) =>
            {
                ClipboardHelper.SetPlainText(session.FilePath);
                ShowToast("Cesta k souboru zkopírována.");
            };
            menu.Items.Add(copyPathItem);
        }

        menu.Items.Add(new Separator());

        var closeItem = new MenuItem { Header = "Zavřít záložku", IsEnabled = !session.IsPinned };
        closeItem.Click += (_, _) => CloseSession(session);
        menu.Items.Add(closeItem);

        var closeOthers = new MenuItem { Header = "Zavřít ostatní nepřipnuté" };
        closeOthers.Click += (_, _) =>
        {
            foreach (var other in _sessions.Where(s => s != session && !s.IsPinned).ToList())
                CloseSession(other);
        };
        menu.Items.Add(closeOthers);
    }

    private void OnTabsMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is ScrollViewer sv)
        {
            sv.ScrollToHorizontalOffset(sv.HorizontalOffset - e.Delta * 0.5);
            e.Handled = true;
        }
    }

    // ==================== Find in Document (Ctrl+F) ====================

    private void OnFindClick(object sender, RoutedEventArgs e) => OpenFindBar();

    private void OpenFindBar()
    {
        FindBarPanel.Visibility = Visibility.Visible;
        if (!MainEditor.Selection.IsEmpty)
        {
            string sel = MainEditor.Selection.Text.Trim();
            if (sel.Length is > 0 and < 80 && !sel.Contains('\n'))
                FindTextBox.Text = sel;
        }
        FindTextBox.Focus();
        FindTextBox.SelectAll();
        ExecuteFind(FindTextBox.Text, jumpToFirst: true);
    }

    private void CloseFindBar()
    {
        FindBarPanel.Visibility = Visibility.Collapsed;
        _findMatches.Clear();
        _currentFindIndex = -1;
        MainEditor.Focus();
    }

    private void OnFindTextChanged(object sender, TextChangedEventArgs e) =>
        ExecuteFind(FindTextBox.Text, jumpToFirst: true);

    private void OnFindTextBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) JumpFindMatch(-1);
            else JumpFindMatch(+1);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            CloseFindBar();
            e.Handled = true;
        }
    }

    private void OnFindNextClick(object sender, RoutedEventArgs e) => JumpFindMatch(+1);
    private void OnFindPrevClick(object sender, RoutedEventArgs e) => JumpFindMatch(-1);
    private void OnCloseFindClick(object sender, RoutedEventArgs e) => CloseFindBar();

    private void ExecuteFind(string query, bool jumpToFirst)
    {
        _findMatches.Clear();
        _currentFindIndex = -1;

        if (string.IsNullOrEmpty(query) || _activeSession is null)
        {
            FindCountLabel.Text = "0 / 0";
            return;
        }

        var doc = _activeSession.Document;
        TextPointer? pos = doc.ContentStart;
        while (pos is not null && pos.CompareTo(doc.ContentEnd) < 0)
        {
            if (pos.GetPointerContext(LogicalDirection.Forward) == TextPointerContext.Text)
            {
                string runText = pos.GetTextInRun(LogicalDirection.Forward);
                int idx = 0;
                while ((idx = runText.IndexOf(query, idx, StringComparison.CurrentCultureIgnoreCase)) >= 0)
                {
                    var start = pos.GetPositionAtOffset(idx);
                    var end = pos.GetPositionAtOffset(idx + query.Length);
                    if (start is not null && end is not null)
                        _findMatches.Add(new TextRange(start, end));
                    idx += query.Length;
                }
            }
            pos = pos.GetNextContextPosition(LogicalDirection.Forward);
        }

        if (_findMatches.Count == 0)
        {
            FindCountLabel.Text = "0 / 0";
            return;
        }

        if (jumpToFirst)
        {
            _currentFindIndex = 0;
            HighlightCurrentMatch();
        }
        else
        {
            FindCountLabel.Text = $"0 / {_findMatches.Count}";
        }
    }

    private void JumpFindMatch(int delta)
    {
        if (_findMatches.Count == 0) return;
        _currentFindIndex = (_currentFindIndex + delta + _findMatches.Count) % _findMatches.Count;
        HighlightCurrentMatch();
    }

    private void HighlightCurrentMatch()
    {
        if (_currentFindIndex < 0 || _currentFindIndex >= _findMatches.Count) return;
        var match = _findMatches[_currentFindIndex];
        FindCountLabel.Text = $"{_currentFindIndex + 1} / {_findMatches.Count}";
        MainEditor.Selection.Select(match.Start, match.End);
        if (match.Start.Paragraph is Paragraph p)
            p.BringIntoView();
    }

    // ==================== Quick Switcher (Ctrl+P) ====================

    private void OnOpenQuickSwitcherClick(object sender, RoutedEventArgs e) => OpenQuickSwitcher();

    private void OpenQuickSwitcher()
    {
        QuickSwitcherBackdrop.Visibility = Visibility.Visible;
        QuickSwitcherInput.Text = "";
        RefreshQuickSwitcherList("");
        QuickSwitcherInput.Focus();
    }

    private void CloseQuickSwitcher()
    {
        QuickSwitcherBackdrop.Visibility = Visibility.Collapsed;
        MainEditor.Focus();
    }

    private void OnQuickSwitcherBackdropMouseDown(object sender, MouseButtonEventArgs e) => CloseQuickSwitcher();
    private void OnQuickSwitcherInnerMouseDown(object sender, MouseButtonEventArgs e) => e.Handled = true;

    private void OnQuickSwitcherTextChanged(object sender, TextChangedEventArgs e) =>
        RefreshQuickSwitcherList(QuickSwitcherInput.Text.Trim());

    private void RefreshQuickSwitcherList(string filter)
    {
        var items = new List<QuickSwitchItem>();

        foreach (var s in _sessions)
        {
            string headings = string.Join(" · ", FlowDocumentMapper.ExtractOutline(s.Document).Take(3).Select(h => h.Text));
            string subtitle = !string.IsNullOrEmpty(headings)
                ? headings
                : (s.FilePath ?? "Otevřený koncept");

            if (string.IsNullOrEmpty(filter) ||
                s.Title.Contains(filter, StringComparison.CurrentCultureIgnoreCase) ||
                subtitle.Contains(filter, StringComparison.CurrentCultureIgnoreCase))
            {
                items.Add(new QuickSwitchItem(
                    s.IsPinned ? "📌" : "📄",
                    s.Title,
                    subtitle,
                    s.IsPinned ? "Připnuto" : "Otevřeno",
                    s,
                    s.FilePath));
            }
        }

        foreach (var path in _settings.RecentFiles)
        {
            if (!File.Exists(path)) continue;
            if (_sessions.Any(s => string.Equals(s.FilePath, path, StringComparison.OrdinalIgnoreCase)))
                continue;

            string name = Path.GetFileNameWithoutExtension(path);
            if (string.IsNullOrEmpty(filter) ||
                name.Contains(filter, StringComparison.CurrentCultureIgnoreCase) ||
                path.Contains(filter, StringComparison.CurrentCultureIgnoreCase))
            {
                items.Add(new QuickSwitchItem("🕘", name, path, "Nedávný", null, path));
            }
        }

        QuickSwitcherList.ItemsSource = items;
        if (items.Count > 0) QuickSwitcherList.SelectedIndex = 0;
    }

    private void OnQuickSwitcherKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Down && QuickSwitcherList.Items.Count > 0)
        {
            QuickSwitcherList.SelectedIndex = Math.Min(QuickSwitcherList.Items.Count - 1, QuickSwitcherList.SelectedIndex + 1);
            QuickSwitcherList.ScrollIntoView(QuickSwitcherList.SelectedItem);
            e.Handled = true;
        }
        else if (e.Key == Key.Up && QuickSwitcherList.Items.Count > 0)
        {
            QuickSwitcherList.SelectedIndex = Math.Max(0, QuickSwitcherList.SelectedIndex - 1);
            QuickSwitcherList.ScrollIntoView(QuickSwitcherList.SelectedItem);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            ActivateSelectedQuickSwitchItem();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            CloseQuickSwitcher();
            e.Handled = true;
        }
    }

    private void OnQuickSwitcherItemActivate(object sender, MouseButtonEventArgs e) => ActivateSelectedQuickSwitchItem();

    private void ActivateSelectedQuickSwitchItem()
    {
        if (QuickSwitcherList.SelectedItem is QuickSwitchItem item)
        {
            CloseQuickSwitcher();
            if (item.Session is not null)
                ActivateSession(item.Session);
            else if (!string.IsNullOrWhiteSpace(item.FilePath))
                OpenOrActivateFile(item.FilePath);
        }
    }

    // ==================== File Menu, Exports, Print & Settings ====================

    private void OnOpenFileClick(object sender, RoutedEventArgs e) => OpenFileWithDialog();

    private void OpenFileWithDialog()
    {
        var dlg = new OpenFileDialog
        {
            Title = "Otevřít dokument",
            Filter = OpenSaveFilter,
            Multiselect = true
        };
        if (dlg.ShowDialog(this) == true)
        {
            foreach (var file in dlg.FileNames)
                OpenOrActivateFile(file);
        }
    }

    private void OnSaveFileClick(object sender, RoutedEventArgs e)
    {
        if (_activeSession is not null) SaveSession(_activeSession, saveAs: false);
    }

    private void OnSaveAsFileClick(object sender, RoutedEventArgs e)
    {
        if (_activeSession is not null) SaveSession(_activeSession, saveAs: true);
    }

    private void OnExportHtmlClick(object sender, RoutedEventArgs e)
    {
        if (_activeSession is null) return;
        var dlg = new SaveFileDialog
        {
            Title = "Exportovat do samostatného HTML",
            Filter = "HTML dokument (*.html)|*.html",
            DefaultExt = ".html",
            FileName = SanitizeFileName(_activeSession.Title) + ".html"
        };
        if (dlg.ShowDialog(this) != true) return;

        var ast = FlowDocumentMapper.FromFlowDocument(_activeSession.Document, _activeSession.Metadata);
        string html = StandaloneHtmlExporter.ExportDocument(ast, _activeSession.Title, _settings.IsDarkTheme);
        AutosaveService.WriteAtomicUtf8(dlg.FileName, html);
        ShowToast($"Exportováno do HTML: {Path.GetFileName(dlg.FileName)}");
    }

    private void OnExportMarkdownClick(object sender, RoutedEventArgs e)
    {
        if (_activeSession is null) return;
        var dlg = new SaveFileDialog
        {
            Title = "Exportovat čistý Markdown",
            Filter = "Markdown (*.md)|*.md",
            DefaultExt = ".md",
            FileName = SanitizeFileName(_activeSession.Title) + ".md"
        };
        if (dlg.ShowDialog(this) != true) return;

        var ast = FlowDocumentMapper.FromFlowDocument(_activeSession.Document, _activeSession.Metadata);
        string md = PlainTextExporter.ExportCleanMarkdown(ast);
        AutosaveService.WriteAtomicUtf8(dlg.FileName, md);
        ShowToast($"Exportováno do Markdownu: {Path.GetFileName(dlg.FileName)}");
    }

    private void OnPrintDocumentClick(object sender, RoutedEventArgs e)
    {
        if (_activeSession is null) return;
        var pd = new PrintDialog();
        if (pd.ShowDialog() != true) return;

        // Build clean black-on-white print copy
        var ast = FlowDocumentMapper.FromFlowDocument(_activeSession.Document, _activeSession.Metadata);
        var printDoc = FlowDocumentMapper.ToFlowDocument(ast, 14.0);
        printDoc.Foreground = Brushes.Black;
        printDoc.Background = Brushes.White;
        printDoc.PageWidth = pd.PrintableAreaWidth;
        printDoc.PagePadding = new Thickness(56);
        printDoc.ColumnWidth = pd.PrintableAreaWidth - 112;

        IDocumentPaginatorSource idp = printDoc;
        pd.PrintDocument(idp.DocumentPaginator, _activeSession.Title);
    }

    private void OnOpenSettingsClick(object sender, RoutedEventArgs e)
    {
        bool prevDark = _settings.IsDarkTheme;
        var dlg = new SettingsDialog(_settings) { Owner = this };
        if (dlg.ShowDialog() != true) return;

        if (_settings.IsDarkTheme != prevDark)
            ThemeService.ApplyTheme(_settings.IsDarkTheme);

        ApplyPreferencesToUi();
        foreach (var s in _sessions)
        {
            FormattingController.RebindSemanticBrushes(s.Document);
            FlowDocumentMapper.RefreshFontScale(s.Document, _settings.ResolveBaseFontSize());
        }
        _settingsService.Save();
        ShowToast("Nastavení uloženo.");
    }

    private void RefreshRecentFilesMenu()
    {
        RecentFilesMenuItem.Items.Clear();
        var existing = _settings.RecentFiles.Where(File.Exists).Take(10).ToList();
        if (existing.Count == 0)
        {
            RecentFilesMenuItem.Items.Add(new MenuItem { Header = "(Žádné nedávné soubory)", IsEnabled = false });
            return;
        }

        foreach (var path in existing)
        {
            var mi = new MenuItem { Header = Path.GetFileName(path), ToolTip = path };
            string captured = path;
            mi.Click += (_, _) => OpenOrActivateFile(captured);
            RecentFilesMenuItem.Items.Add(mi);
        }
    }

    private void OnReloadExternalClick(object sender, RoutedEventArgs e)
    {
        if (_activeSession?.FilePath is null || !File.Exists(_activeSession.FilePath)) return;
        string raw = AutosaveService.ReadUtf8WithRetry(_activeSession.FilePath);
        ReloadSessionFromDisk(_activeSession, raw, AutosaveService.ComputeHash(raw));
        ShowToast("Načtena nejnovější verze z disku.");
    }

    private void OnDismissExternalClick(object sender, RoutedEventArgs e)
    {
        if (_activeSession is null) return;
        _activeSession.HasExternalConflict = false;
        ExternalChangeBanner.Visibility = Visibility.Collapsed;
    }

    // ==================== Drag & Drop, Links, Toast, Window Close ====================

    private void OnWindowPreviewDragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
            e.Handled = true;
        }
    }

    private void OnWindowDrop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            foreach (var f in files)
            {
                string ext = Path.GetExtension(f).ToLowerInvariant();
                if (File.Exists(f) && ext is ".opad" or ".md" or ".markdown" or ".txt")
                    OpenOrActivateFile(f);
            }
        }
    }

    private void OnCanvasBackgroundMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource == EditorScrollViewer || e.OriginalSource == DocumentColumnContainer)
            MainEditor.Focus();
    }

    private void OpenExternalLink(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowToast($"Nelze otevřít odkaz: {ex.Message}");
        }
    }

    private void ShowToast(string message, string? actionLabel = null, Action? action = null)
    {
        ToastMessageText.Text = message;
        _currentToastAction = action;

        if (!string.IsNullOrEmpty(actionLabel) && action is not null)
        {
            ToastActionBtn.Content = actionLabel;
            ToastActionBtn.Visibility = Visibility.Visible;
        }
        else
        {
            ToastActionBtn.Visibility = Visibility.Collapsed;
        }

        ToastPanel.Visibility = Visibility.Visible;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void OnToastActionClick(object sender, RoutedEventArgs e)
    {
        var act = _currentToastAction;
        _toastTimer.Stop();
        ToastPanel.Visibility = Visibility.Collapsed;
        _currentToastAction = null;
        act?.Invoke();
    }

    private void OnWindowClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_isSourceMode && _activeSession is not null)
            SyncSourceBoxToActiveFlowDocument();

        // Save all untitled drafts silently (zero blocking popups for quick notes!)
        // Only ask for real on-disk files with unsaved changes.
        foreach (var s in _sessions)
        {
            if (string.IsNullOrWhiteSpace(s.FilePath))
            {
                _autosave.SaveDraft(s.Id, SerializeSession(s));
            }
            else if (s.IsDirty)
            {
                ActivateSession(s);
                var res = MessageBox.Show(
                    this,
                    $"Soubor „{s.FileName}“ má neuložené změny. Chceš jej před ukončením uložit?",
                    "OmniPad",
                    MessageBoxButton.YesNoCancel,
                    MessageBoxImage.Question);

                if (res == MessageBoxResult.Cancel)
                {
                    e.Cancel = true;
                    return;
                }
                if (res == MessageBoxResult.Yes && !SaveSession(s, saveAs: false))
                {
                    e.Cancel = true;
                    return;
                }
            }
        }

        // Persist window geometry and open tabs for instant restore next launch
        _settings.WindowMaximized = WindowState == WindowState.Maximized;
        var bounds = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        _settings.WindowWidth = bounds.Width;
        _settings.WindowHeight = bounds.Height;
        _settings.WindowLeft = bounds.Left;
        _settings.WindowTop = bounds.Top;

        _settings.OpenTabs = _sessions.Select(s => new SavedTabEntry
        {
            Id = s.Id,
            FilePath = s.FilePath,
            Title = s.Title,
            IsPinned = s.IsPinned
        }).ToList();

        _settings.ActiveTabIndex = _activeSession is not null ? Math.Max(0, _sessions.IndexOf(_activeSession)) : 0;
        _settingsService.Save();
        _fileWatcher.Dispose();
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        return string.IsNullOrWhiteSpace(cleaned) ? "Poznamka" : cleaned;
    }
}
