using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KeyvalusStudio.App.Services;
using KeyvalusStudio.App.Utils;
using KeyvalusStudio.App.ViewModels.Dialogs;
using KeyvalusStudio.Core.Configuration;
using KeyvalusStudio.Core.Enums;
using KeyvalusStudio.Core.Redis;
using KeyvalusStudio.Core;

namespace KeyvalusStudio.App.ViewModels;

/// <summary>
/// The main window: menu and toolbars, Server Explorer on the left (or the right),
/// document tabs, the Output window below them (or above, left or right) and a status bar.
/// </summary>
/// <remarks>
/// It reads the settings and connections and, on exit, writes them
/// (<see cref="Config.Save"/>, %AppData%\Keyvalus Studio).
/// </remarks>
public partial class MainWindowViewModel : ViewModelBase
{
    private readonly IRedisService _redis;
    private int _busyCount;

    [ObservableProperty] private PanelViewModel _selectedPanel;

    /// <summary>The tab in front in the main window.</summary>
    [ObservableProperty] private DocumentViewModel _selectedDocument;

    /// <summary>
    /// The document being worked in: the tab in front, or a floating document while its window is the
    /// active one. The Key tool bar, F5, Ctrl+F4 and Window > Float / Dock act on it.
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ReloadDocumentCommand), nameof(DeleteActiveKeyCommand),
        nameof(SetActiveKeyTtlCommand), nameof(RenameActiveKeyCommand), nameof(FloatDocumentCommand),
        nameof(DockDocumentCommand), nameof(CloseDocumentCommand))]
    private DocumentViewModel _activeDocument;

    /// <summary>True while a floating document's window is the active window.</summary>
    private bool _isFloatingWindowActive;

    /// <summary>
    /// The floating document used last. Window > Dock is a main window menu, so opening it makes the main
    /// window active; Dock then takes this one.
    /// </summary>
    private DocumentViewModel _lastFloatingDocument;

    [ObservableProperty] private bool _isExplorerVisible = true;
    [ObservableProperty] private bool _isOutputVisible = true;

    /// <summary>Server Explorer docks on the right of the documents (else on the left). Saved in the settings.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsExplorerDockedLeft), nameof(IsExplorerDockedRight))]
    private bool _isExplorerOnRight;

    /// <summary>The side of the documents the bottom panel (Output, Consoles) docks on. Saved in the settings.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOutputDockedBottom), nameof(IsOutputDockedTop), nameof(IsOutputDockedLeft), nameof(IsOutputDockedRight))]
    private DockSide _outputSide = DockSide.Bottom;

    /// <summary>Set by the window; switches the Full Screen icon.</summary>
    [ObservableProperty] private bool _isFullScreen;

    [ObservableProperty] private string _status = "Ready";
    [ObservableProperty] private bool _isBusy;

    /// <summary>Dialogs, message boxes, file pickers and the clipboard, for this and the child view models.</summary>
    public IDialogService Dialogs { get; }

    public ServerExplorerViewModel Explorer { get; }

    public OutputViewModel Output { get; }

    public StartPageViewModel StartPage { get; }

    /// <summary>
    /// Every open document, docked or floating: what closing a connection, deleting keys and the like
    /// search, so they reach floating documents too.
    /// </summary>
    public ObservableCollection<DocumentViewModel> Documents { get; } = [];

    /// <summary>The documents shown as tabs (not floating), in the order of <see cref="Documents"/>.</summary>
    public ObservableCollection<DocumentViewModel> DockedDocuments { get; } = [];

    /// <summary>A document was floated: the window opens a window for it.</summary>
    public event Action<DocumentViewModel> DocumentFloated;

    /// <summary>A floating document is wanted in front (opened again from the explorer, ...).</summary>
    public event Action<DocumentViewModel> FloatingDocumentActivated;

    /// <summary>The bottom panel's tabs: Output, and each connection's Console docked next to it.</summary>
    public ObservableCollection<PanelViewModel> Panels { get; } = [];

    /// <summary>The check marks of Position > Left / Right in the menus.</summary>
    public bool IsExplorerDockedLeft => !IsExplorerOnRight;

    public bool IsExplorerDockedRight => IsExplorerOnRight;

    /// <summary>Server Explorer's docked width, kept up to date by the window; saved on exit.</summary>
    public double ExplorerWidth { get; set; } = Core.Configuration.Options.MainWindowOptions.DefaultExplorerWidth;

    /// <summary>The check marks of the bottom panel's Position > Top / Bottom / Left / Right.</summary>
    public bool IsOutputDockedBottom => OutputSide == DockSide.Bottom;

    public bool IsOutputDockedTop => OutputSide == DockSide.Top;

    public bool IsOutputDockedLeft => OutputSide == DockSide.Left;

    public bool IsOutputDockedRight => OutputSide == DockSide.Right;

    /// <summary>The bottom panel's docked height (top or bottom) and width (left or right), kept up to date by the window; saved on exit.</summary>
    public double OutputHeight { get; set; } = Core.Configuration.Options.MainWindowOptions.DefaultOutputHeight;
    public double OutputWidth { get; set; } = Core.Configuration.Options.MainWindowOptions.DefaultOutputWidth;

    /// <summary>Tools > Theme: which item is checked.</summary>
    public Theme Theme
    {
        get => AppTheme.Current;
        set => ApplyTheme(value);
    }

    public bool IsLightTheme => Theme == Theme.Light;

    public bool IsDarkTheme => Theme == Theme.Dark;

    public bool IsSystemTheme => Theme == Theme.System;

    // Set by the window: things a view model cannot do itself.
    public Action ToggleFullScreenAction { get; set; }
    public Action CloseWindowAction { get; set; }
    public Action<EditAction> EditActionHandler { get; set; }

    /// <summary>
    /// The settings and connections were read: only then are they written back on exit, so a file
    /// that could not be loaded is never replaced by an empty one.
    /// </summary>
    public bool SettingsLoaded { get; private set; }

    /// <summary>The key document in front, the target of the Key toolbar.</summary>
    private KeyDocumentViewModel ActiveKey => ActiveDocument as KeyDocumentViewModel;

    public MainWindowViewModel(IRedisService redis, IDialogService dialogs)
    {
        _redis = redis;
        Dialogs = dialogs;

        Explorer = new ServerExplorerViewModel(redis, this);
        Output = new OutputViewModel();
        StartPage = new StartPageViewModel(this);

        _redis.LogEvent += (_, log) => Output.Add(log);

        // A tab or panel that goes, whichever way, stops its timers, scans and subscriptions.
        Documents.CollectionChanged += (_, e) =>
        {
            // A tab dragged to another place (MoveTab): nothing opened or closed
            if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Move)
            {
                return;
            }

            foreach (var document in e.OldItems?.OfType<DocumentViewModel>() ?? [])
            {
                DockedDocuments.Remove(document);

                if (ActiveDocument == document)
                {
                    ActiveDocument = SelectedDocument;
                }

                document.OnClosed();
            }

            foreach (var document in e.NewItems?.OfType<DocumentViewModel>() ?? [])
            {
                if (!document.IsFloating)
                {
                    InsertDocked(document);
                }
            }

            FloatDocumentCommand.NotifyCanExecuteChanged();
            DockDocumentCommand.NotifyCanExecuteChanged();
            CloseAllButThisCommand.NotifyCanExecuteChanged();
        };

        Panels.CollectionChanged += (_, e) =>
        {
            foreach (var panel in e.OldItems?.OfType<PanelViewModel>() ?? [])
            {
                panel.OnClosed();
            }

            // Shown when a panel is added; hidden when the last one goes. Hide (the caption's menu)
            // hides it with its panels still there.
            if (Panels.Count == 0 || e.NewItems is { Count: > 0 })
            {
                IsOutputVisible = Panels.Count > 0;
            }
        };

        Panels.Add(Output);
        SelectedPanel = Output;

        LoadSavedConnections();

        // Options > At startup: "Show Start Window" or "Show Empty Environment".
        if (Config.Settings?.General.StartWindowOption != (int)StartWindowOption.Hide)
        {
            Documents.Add(StartPage);
            SelectedDocument = StartPage;
        }
    }

    /// <summary>The main window became active: the tab in front is the active document again.</summary>
    public void OnMainWindowActivated()
    {
        _isFloatingWindowActive = false;
        ActiveDocument = SelectedDocument;
    }

    /// <summary>A floating document's window became active.</summary>
    public void OnFloatingWindowActivated(DocumentViewModel document)
    {
        _isFloatingWindowActive = true;
        _lastFloatingDocument = document;
        ActiveDocument = document;
    }

    /// <summary>
    /// Saves settings and connections (Config.Save), with the window's normal size and position.
    /// Called when the main window closes.
    /// </summary>
    public void SaveOnExit(int? x, int? y, int width, int height)
    {
        if (!SettingsLoaded || Config.Settings is not { } settings)
        {
            return;
        }

        foreach (var options in Documents.OfType<Tools.OptionsViewModel>().ToList())
        {
            // An Options tab still open is applied, as closing it would.
            options.Apply();
        }

        if (width > 0 && height > 0)
        {
            settings.MainWindow.X = x;
            settings.MainWindow.Y = y;
            settings.MainWindow.Width = width;
            settings.MainWindow.Height = height;
        }

        settings.MainWindow.ExplorerOnRight = IsExplorerOnRight;
        settings.MainWindow.ExplorerWidth = (int)Math.Round(ExplorerWidth);
        settings.MainWindow.OutputSide = OutputSide;
        settings.MainWindow.OutputHeight = (int)Math.Round(OutputHeight);
        settings.MainWindow.OutputWidth = (int)Math.Round(OutputWidth);

        try
        {
            Config.Save();
        }
        catch (Exception ex)
        {
            // Nothing to show it in anymore; at least leave a trace for a debugger.
            Debug.WriteLine($"Settings could not be saved: {ex}");
        }
    }

    /// <summary>Problems met while reading the settings, one message box each. Called once the window is up.</summary>
    public async Task ShowLoadWarningsAsync()
    {
        foreach (var warning in Config.LoadWarnings)
        {
            await Dialogs.MessageAsync(warning, MessageBoxKind.Warning);
        }
    }

    /// <summary>
    /// Runs <paramref name="action"/> with the busy indicator on and puts any error in the status
    /// bar (Core has already logged it to Output); with <paramref name="reportErrors"/> also in a
    /// message box, for user-started writes. Returns false when it failed or was canceled.
    /// </summary>
    public async Task<bool> RunBusy(string message, Func<Task> action, bool reportErrors = false)
    {
        _busyCount++;
        IsBusy = true;
        Status = message;

        try
        {
            await action();
            Status = "Ready";
            return true;
        }
        catch (OperationCanceledException)
        {
            Status = "Ready";
            return false;
        }
        catch (Exception ex)
        {
            var error = RedisCommunicator.ErrorText(ex);
            Status = $"Error: {error}";

            if (reportErrors)
            {
                await Dialogs.MessageAsync(error, MessageBoxKind.Error);
            }

            return false;
        }
        finally
        {
            IsBusy = --_busyCount > 0;
        }
    }

    public Task CopyToClipboard(string text)
    {
        return Dialogs.SetClipboardTextAsync(text);
    }

    partial void OnSelectedDocumentChanged(DocumentViewModel value)
    {
        if (!_isFloatingWindowActive)
        {
            ActiveDocument = value;
        }

        if (value == StartPage)
        {
            StartPage.OnShown();
        }
    }

    /// <summary>What Window > Dock acts on: the active document when floating, else the floating one used last.</summary>
    private DocumentViewModel DockTarget(DocumentViewModel document)
    {
        return document ?? (ActiveDocument is { IsFloating: true } ? ActiveDocument
            : _lastFloatingDocument is { IsFloating: true } last && Documents.Contains(last) ? last
            : Documents.LastOrDefault(d => d.IsFloating));
    }

    private void LoadSavedConnections()
    {
        try
        {
            // Also loads the settings: SCAN reads its page size from them, categories their colors.
            Config.Load();
            SettingsLoaded = Config.Settings is not null;
        }
        catch (Exception ex)
        {
            Status = $"Saved connections could not be read: {ex.Message}";
            return;
        }
        finally
        {
            AppTheme.ApplyFromSettings();
            AppFonts.Apply();
            OnPropertyChanged(nameof(Theme));
            Output.MaxLines = Config.Settings?.General.OutputLinesLength ?? 0;

            if (Config.Settings?.MainWindow is { } window)
            {
                IsExplorerOnRight = window.ExplorerOnRight;
                ExplorerWidth = window.ExplorerWidth > 0 ? window.ExplorerWidth : ExplorerWidth;
                OutputSide = Enum.IsDefined(window.OutputSide) ? window.OutputSide : DockSide.Bottom;
                OutputHeight = window.OutputHeight > 0 ? window.OutputHeight : OutputHeight;
                OutputWidth = window.OutputWidth > 0 ? window.OutputWidth : OutputWidth;
            }
        }

        AddServers(_redis.GetConnections().OrderBy(c => c.Index));

        // Start with the first connection selected, so the tool bars and menus act on it straight away.
        // Selecting doesn't connect.
        Explorer.SelectedNode ??= Explorer.Nodes.FirstOrDefault();
    }

    private void AddServers(IEnumerable<ConnectionModel> connections)
    {
        foreach (var connection in connections)
        {
            Explorer.AddServer(connection);
        }
    }

    #region Documents

    public void OpenKey(ExplorerNode node)
    {
        if (node.KeyName is { } keyName)
        {
            OpenKeyByName(node.ConnectionId, node.DatabaseId, keyName);
        }
    }

    /// <summary>Opens a key's document, or brings it to the front (also from Memory Analyzer's Biggest Keys).</summary>
    public void OpenKeyByName(string connectionId, int databaseId, string keyName)
    {
        var open = FindKeyDocument(connectionId, databaseId, keyName);

        if (open is not null)
        {
            Activate(open);
            return;
        }

        var document = new KeyDocumentViewModel(_redis, this, _redis.GetConnection(connectionId), databaseId, keyName);

        Documents.Add(document);
        SelectedDocument = document;

        _ = document.Reload();
    }

    /// <summary>
    /// Brings a connection's tool tab to the front, creating it first when it is not open (one per
    /// connection and tool key). <paramref name="opened"/> runs once, for a new tab.
    /// </summary>
    public T OpenTool<T>(string connectionId, string toolKey, Func<T> create, Func<T, Task> opened = null) where T : ToolDocumentViewModel
    {
        if (Documents.OfType<T>().FirstOrDefault(d => d.ConnectionId == connectionId && d.ToolKey == toolKey) is { } open)
        {
            Activate(open);
            return open;
        }

        var tool = create();

        Documents.Add(tool);
        SelectedDocument = tool;

        if (opened is not null)
        {
            _ = opened(tool);
        }

        return tool;
    }

    /// <summary>A connection's Console, docked as a tab next to Output.</summary>
    public void OpenConsole(string connectionId)
    {
        var console = Panels.OfType<Tools.ConsoleViewModel>().FirstOrDefault(c => c.ConnectionId == connectionId);

        if (console is null)
        {
            console = new Tools.ConsoleViewModel(_redis.GetConnection(connectionId));
            Panels.Add(console);
        }

        SelectedPanel = console;
        IsOutputVisible = true;
    }

    /// <summary>Closes the key's document, if open (the key was deleted).</summary>
    public void CloseKeyDocument(string connectionId, int databaseId, string keyName)
    {
        if (FindKeyDocument(connectionId, databaseId, keyName) is { } document)
        {
            Documents.Remove(document);
        }
    }

    /// <summary>Closes the open keys a Delete Keys removed.</summary>
    public void CloseKeyDocuments(string connectionId, int databaseId, Func<string, bool> matches)
    {
        foreach (var document in KeyDocuments(connectionId, databaseId, matches))
        {
            Documents.Remove(document);
        }
    }

    /// <summary>Re-reads the TTL of the open keys a Set TTL changed.</summary>
    public void RefreshKeyTtls(string connectionId, int databaseId, Func<string, bool> matches)
    {
        foreach (var document in KeyDocuments(connectionId, databaseId, matches))
        {
            document.RefreshTtlCommand.Execute(null);
        }
    }

    /// <summary>The key's open document takes its new name.</summary>
    public void OnKeyRenamed(string connectionId, int databaseId, string oldName, string newName)
    {
        FindKeyDocument(connectionId, databaseId, oldName)?.ApplyRename(newName);
    }

    /// <summary>
    /// Closes every tab and console of a connection (Close Connection, Delete Connection, Modify
    /// Connection): keys, Server Info, Monitor, Memory Analyzer, Pub/Sub and its Console.
    /// </summary>
    public void CloseDocumentsOf(string connectionId)
    {
        foreach (var document in Documents.Where(d => d is IConnectionDocument c && c.ConnectionId == connectionId).ToList())
        {
            Documents.Remove(document);
        }

        foreach (var panel in Panels.Where(p => p is IConnectionDocument c && c.ConnectionId == connectionId).ToList())
        {
            Panels.Remove(panel);
        }

        SelectedPanel ??= Panels.FirstOrDefault();
    }

    /// <summary>Brings a document to the front: its tab, or its window when it is floating.</summary>
    public void Activate(DocumentViewModel document)
    {
        if (document.IsFloating)
        {
            FloatingDocumentActivated?.Invoke(document);
        }
        else
        {
            SelectedDocument = document;
        }
    }

    /// <summary>
    /// A tab dragged sideways onto another one takes its place; the other moves aside. Both lists move,
    /// so a document floated and docked again comes back to its new place.
    /// </summary>
    public void MoveTab(DocumentViewModel document, DocumentViewModel onto)
    {
        var from = DockedDocuments.IndexOf(document);
        var to = DockedDocuments.IndexOf(onto);

        if (from < 0 || to < 0 || from == to)
        {
            return;
        }

        DockedDocuments.Move(from, to);
        Documents.Move(Documents.IndexOf(document), Documents.IndexOf(onto));
        SelectedDocument = document;
    }

    /// <summary>
    /// The bottom panel's Position menus: docks Output and the Consoles on that side of the documents
    /// ("Bottom", "Top", "Left" or "Right"), shown.
    /// </summary>
    [RelayCommand]
    private void DockOutput(string side)
    {
        if (Enum.TryParse<DockSide>(side, true, out var dockSide))
        {
            OutputSide = dockSide;
        }

        if (Panels.Count == 0)
        {
            ShowOutput();
        }

        IsOutputVisible = true;
    }

    /// <summary>
    /// The bottom panel's caption menu > Hide: the panel goes, its tabs (and the Consoles' sessions) stay.
    /// View > Output, or opening a console, shows it again.
    /// </summary>
    [RelayCommand]
    private void HideOutput()
    {
        IsOutputVisible = false;
    }

    /// <summary>The close button of a bottom-panel tab. Output comes back with View > Output.</summary>
    [RelayCommand]
    private void ClosePanel(PanelViewModel panel)
    {
        if (panel is not null)
        {
            Panels.Remove(panel);
            SelectedPanel ??= Panels.FirstOrDefault();
        }
    }

    private KeyDocumentViewModel FindKeyDocument(string connectionId, int databaseId, string keyName)
    {
        return Documents.OfType<KeyDocumentViewModel>().FirstOrDefault(d =>
            d.ConnectionId == connectionId && d.DatabaseId == databaseId && d.KeyName == keyName);
    }

    private IEnumerable<KeyDocumentViewModel> KeyDocuments(string connectionId, int databaseId, Func<string, bool> matches)
    {
        return
        [
            .. Documents.OfType<KeyDocumentViewModel>()
                .Where(d => d.ConnectionId == connectionId && d.DatabaseId == databaseId && matches(d.KeyName))
        ];
    }

    [RelayCommand]
    private void ShowStartWindow()
    {
        if (!Documents.Contains(StartPage))
        {
            Documents.Insert(0, StartPage);
        }

        Activate(StartPage);
    }

    [RelayCommand]
    private void CloseDocument(DocumentViewModel document)
    {
        document ??= ActiveDocument;

        if (document is not null)
        {
            Documents.Remove(document);
        }
    }

    [RelayCommand]
    private void CloseAllDocuments()
    {
        // One by one rather than Clear(), whose Reset event does not say which tabs went (OnClosed).
        while (Documents.Count > 0)
        {
            Documents.RemoveAt(Documents.Count - 1);
        }
    }

    private bool CanCloseAllButThis(DocumentViewModel document)
    {
        return Documents.Count > 1;
    }

    /// <summary>A tab's context menu: closes every other document, docked or floating.</summary>
    [RelayCommand(CanExecute = nameof(CanCloseAllButThis))]
    private void CloseAllButThis(DocumentViewModel document)
    {
        document ??= ActiveDocument;

        for (var i = Documents.Count - 1; i >= 0; i--)
        {
            if (Documents[i] != document)
            {
                Documents.RemoveAt(i);
            }
        }

        if (document is not null)
        {
            Activate(document);
        }
    }

    /// <summary>Adds a tab where the document is in <see cref="Documents"/>, among the other tabs.</summary>
    private void InsertDocked(DocumentViewModel document)
    {
        var index = Documents.TakeWhile(d => d != document).Count(d => !d.IsFloating);
        DockedDocuments.Insert(Math.Min(index, DockedDocuments.Count), document);
    }

    private bool CanFloatDocument(DocumentViewModel document)
    {
        return (document ?? ActiveDocument) is { IsFloating: false };
    }

    /// <summary>Window > Float: the document leaves its tab for a window of its own.</summary>
    [RelayCommand(CanExecute = nameof(CanFloatDocument))]
    private void FloatDocument(DocumentViewModel document)
    {
        document ??= ActiveDocument;

        if (document is not { IsFloating: false } || !Documents.Contains(document))
        {
            return;
        }

        // The tab next to it comes to the front, as when a tab is closed.
        var index = DockedDocuments.IndexOf(document);

        document.IsFloating = true;
        DockedDocuments.Remove(document);
        SelectedDocument = DockedDocuments.Count == 0 ? null : DockedDocuments[Math.Min(index, DockedDocuments.Count - 1)];

        DocumentFloated?.Invoke(document);
        FloatDocumentCommand.NotifyCanExecuteChanged();
        DockDocumentCommand.NotifyCanExecuteChanged();
    }

    private bool CanDockDocument(DocumentViewModel document)
    {
        return DockTarget(document) is { IsFloating: true };
    }

    /// <summary>Window > Dock: a floating document goes back to its tab; its window closes.</summary>
    [RelayCommand(CanExecute = nameof(CanDockDocument))]
    private void DockDocument(DocumentViewModel document)
    {
        document = DockTarget(document);

        if (document is not { IsFloating: true } || !Documents.Contains(document))
        {
            return;
        }

        document.IsFloating = false;
        InsertDocked(document);

        _isFloatingWindowActive = false;
        SelectedDocument = document;
        ActiveDocument = document;

        FloatDocumentCommand.NotifyCanExecuteChanged();
        DockDocumentCommand.NotifyCanExecuteChanged();
    }

    #endregion

    #region File

    [RelayCommand]
    private async Task NewConnection()
    {
        // The dialog adds the connection to Core itself.
        if (await Dialogs.ShowAsync(new ConnectionDialogViewModel(Dialogs)) is not { } connection)
        {
            return;
        }

        var node = Explorer.AddServer(connection);

        Explorer.SelectedNode = node;
        node.IsExpanded = true;
    }

    [RelayCommand]
    private async Task ExportConnections()
    {
        var path = await Dialogs.SaveFileAsync("Export Connections", "connections.json", "json",
            ("Configuration File", ["*.json"]));

        if (path is null)
        {
            return;
        }

        if (!string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase))
        {
            path = Path.ChangeExtension(path, "json");
        }

        try
        {
            Config.ExportConnections(path);
            Status = $"Connections exported to {path}";
        }
        catch (Exception ex)
        {
            await Dialogs.MessageAsync(ex.Message, MessageBoxKind.Error);
        }
    }

    /// <summary>File > Import Connections > Keyvalus Studio (.json).</summary>
    [RelayCommand]
    private async Task ImportConnections()
    {
        var files = await Dialogs.OpenFilesAsync("Import Connections", false, ("Configuration File", ["*.json"]));

        if (files.Count == 0)
        {
            return;
        }

        try
        {
            AddServers(Config.ImportConnections(files[0], ImportFrom.Keyvalus));
        }
        catch (Exception ex)
        {
            await Dialogs.MessageAsync($"The connections could not be imported: {ex.Message}", MessageBoxKind.Error);
        }
    }

    [RelayCommand]
    private void Exit()
    {
        CloseWindowAction?.Invoke();
    }

    #endregion

    #region Edit and View

    [RelayCommand]
    private void Edit(EditAction action)
    {
        EditActionHandler?.Invoke(action);
    }

    [RelayCommand]
    private void ShowExplorer()
    {
        IsExplorerVisible = true;
    }

    /// <summary>
    /// Window > Server Explorer > Left / Right and its caption's Position menu: docks it on that side
    /// ("Left" or "Right"), shown.
    /// </summary>
    [RelayCommand]
    private void DockExplorer(string side)
    {
        IsExplorerOnRight = string.Equals(side, "Right", StringComparison.OrdinalIgnoreCase);
        IsExplorerVisible = true;
    }

    [RelayCommand]
    private void ShowOutput()
    {
        if (!Panels.Contains(Output))
        {
            Panels.Insert(0, Output);
        }

        SelectedPanel = Output;
        IsOutputVisible = true;
    }

    /// <summary>The close button of Server Explorer.</summary>
    [RelayCommand]
    private void ToggleExplorer()
    {
        IsExplorerVisible = !IsExplorerVisible;
    }

    [RelayCommand]
    private void ToggleFullScreen()
    {
        ToggleFullScreenAction?.Invoke();
    }

    #endregion

    #region Key tool bar (acts on the key document in front)

    private bool HasActiveKey()
    {
        return ActiveKey is not null;
    }

    [RelayCommand(CanExecute = nameof(HasActiveKey))]
    private void ReloadDocument()
    {
        if (ActiveKey is { } key)
        {
            _ = key.Reload();
        }
    }

    private bool CanWriteActiveKey()
    {
        return ActiveKey is { } key && !_redis.IsReadOnly(key.ConnectionId);
    }

    [RelayCommand(CanExecute = nameof(CanWriteActiveKey))]
    private Task SetActiveKeyTtl()
    {
        return ActiveKey is { } key
            ? Explorer.SetKeyTtlAsync(key.ConnectionId, key.DatabaseId, key.KeyName)
            : Task.CompletedTask;
    }

    [RelayCommand(CanExecute = nameof(CanWriteActiveKey))]
    private Task RenameActiveKey()
    {
        return ActiveKey is { } key
            ? Explorer.RenameKeyAsync(key.ConnectionId, key.DatabaseId, key.KeyName)
            : Task.CompletedTask;
    }

    [RelayCommand(CanExecute = nameof(CanWriteActiveKey))]
    private async Task DeleteActiveKey()
    {
        if (ActiveKey is not { } key ||
            await Dialogs.MessageAsync("Are you sure you want to delete this key?", MessageBoxKind.Question, MessageBoxButtons.YesNo) != MessageBoxResult.Yes)
        {
            return;
        }

        if (!await RunBusy($"Deleting {key.KeyName}...", () => _redis.DeleteKey(key.ConnectionId, key.DatabaseId, key.KeyName), reportErrors: true))
        {
            return;
        }

        Documents.Remove(key);

        if (Explorer.FindKeyNode(key.ConnectionId, key.DatabaseId, key.KeyName) is { } node)
        {
            Explorer.RemoveKeyNode(node);
        }
    }

    #endregion

    #region Tools and Help

    /// <summary>At startup, when Options > Product Update asks for it: only an available update is shown (Program.CheckForUpdates).</summary>
    public async Task CheckForUpdatesOnStartupAsync()
    {
        if (Config.Settings?.ProductUpdate.CheckUpdateOnStartup != true)
        {
            return;
        }

        try
        {
            var (status, info) = await UpdateChecker.CheckAsync();

            if (status == NewVersionStatus.Available && info is not null)
            {
                await OfferUpdate(info);
            }
        }
        catch
        {
            // Non-critical: a network error must not disturb the start.
        }
    }

    [RelayCommand]
    private void SetTheme(Theme theme)
    {
        Theme = theme;
    }

    private void ApplyTheme(Theme theme)
    {
        AppTheme.Set(theme);
        OnPropertyChanged(nameof(Theme));
        OnPropertyChanged(nameof(IsLightTheme));
        OnPropertyChanged(nameof(IsDarkTheme));
        OnPropertyChanged(nameof(IsSystemTheme));
    }

    /// <summary>Import and Export Settings: settings that were imported or reset apply straight away.</summary>
    [RelayCommand]
    private async Task ImportExportSettings()
    {
        var dialog = new ImportExportSettingsDialogViewModel(Dialogs);

        await Dialogs.ShowAsync(dialog);

        if (dialog.SettingsChanged)
        {
            ApplySettings();
        }
    }

    /// <summary>Everything the open windows show from the settings (after an import or reset).</summary>
    private void ApplySettings()
    {
        // The tool bars' hidden buttons and order live in the settings too.
        Utils.ToolbarLayout.Reload();

        AppTheme.ApplyFromSettings();
        OnPropertyChanged(nameof(Theme));
        OnPropertyChanged(nameof(IsLightTheme));
        OnPropertyChanged(nameof(IsDarkTheme));
        OnPropertyChanged(nameof(IsSystemTheme));
        AppFonts.Apply();
        Output.MaxLines = Config.Settings?.General.OutputLinesLength ?? 0;
        Explorer.ApplyCategories();
    }

    /// <summary>Options: a document tab; it applies its settings when it closes.</summary>
    [RelayCommand]
    private void Options()
    {
        if (Config.Settings is null)
        {
            return;
        }

        var options = Documents.OfType<Tools.OptionsViewModel>().FirstOrDefault();

        if (options is null)
        {
            options = new Tools.OptionsViewModel(this);
            Documents.Add(options);
        }

        Activate(options);
    }

    /// <summary>Help > Check for Updates: says when there is nothing new, or why it could not check.</summary>
    [RelayCommand]
    private async Task CheckForUpdates()
    {
        (NewVersionStatus Status, Velopack.UpdateInfo Info) result = default;

        await RunBusy("Checking for updates...", async () => result = await UpdateChecker.CheckAsync());

        switch (result.Status)
        {
            case NewVersionStatus.Available when result.Info is { } info:
                await OfferUpdate(info);
                break;
            case NewVersionStatus.AlreadyInstalled:
                await Dialogs.MessageAsync("No update is required, you have the last version!");
                break;
            case NewVersionStatus.CantReachService:
                await Dialogs.MessageAsync("Keyvalus Studio update service is not available!", MessageBoxKind.Error);
                break;
            case NewVersionStatus.NotInstalled:
                await Dialogs.MessageAsync("This copy runs from a build folder, so it cannot update itself. Install Keyvalus Studio from the GitHub releases to get updates.");
                break;
        }
    }

    /// <summary>The updater dialog; once the update is set to install, the app closes (and saves) so it can run.</summary>
    private async Task OfferUpdate(Velopack.UpdateInfo info)
    {
        if (await Dialogs.ShowAsync(new UpdaterDialogViewModel(info, Dialogs)))
        {
            CloseWindowAction?.Invoke();
        }
    }

    [RelayCommand]
    private Task About()
    {
        return Dialogs.ShowAsync(new AboutDialogViewModel(Dialogs));
    }

    /// <summary>Help > View Help: the documentation on GitHub.</summary>
    [RelayCommand]
    private void ViewHelp()
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = Constants.HelpURL, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Status = $"The help could not be opened: {ex.Message}";
        }
    }

    #endregion
}
