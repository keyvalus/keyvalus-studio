using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using KeyvalusStudio.App.ViewModels;

namespace KeyvalusStudio.App;

public partial class MainWindow : Window
{
    private MainWindowViewModel _viewModel;

    // Sizes to restore when a hidden panel comes back (the user may have dragged a splitter).
    private GridLength _explorerWidth = new(300);
    private GridLength _outputHeight = new(230);

    private WindowState _stateBeforeFullScreen = WindowState.Normal;

    /// <summary>
    /// The text box the Edit menu and the Cut / Copy / Paste / Undo / Redo buttons work on. Opening a
    /// menu moves the focus, so the last focused one is remembered instead of asking for the focus.
    /// </summary>
    private TextBox _lastTextBox;

    /// <summary>The size and position while not maximized or full screen: what is saved on exit.</summary>
    private Size _normalSize;
    private PixelPoint _normalPosition;

    public MainWindow()
    {
        InitializeComponent();

        // Linux: the menu row onto Avalonia's drawn title bar (inside its resize border)
        Utils.DrawnDecorations.FitContent(this, ExtendClientAreaTitleBarHeightHint);

        // Tab tear-off. handledEventsToo: the tab handles the press itself (to select it).
        DocumentTabs.AddHandler(PointerPressedEvent, OnTabPointerPressed, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, true);
        DocumentTabs.AddHandler(PointerMovedEvent, OnTabPointerMoved, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, true);
        DocumentTabs.AddHandler(PointerReleasedEvent, OnTabPointerReleased, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, true);

        AddHandler(GotFocusEvent, OnGotFocus, RoutingStrategies.Bubble);

        // Back from a floating document's window: the tab in front is the active document again.
        Activated += (_, _) => _viewModel?.OnMainWindowActivated();

        PositionChanged += (_, _) => RememberNormalBounds();
        Resized += (_, _) => RememberNormalBounds();
    }

    private void RememberNormalBounds()
    {
        if (WindowState == WindowState.Normal)
        {
            _normalSize = ClientSize;
            _normalPosition = Position;
        }
    }

    /// <summary>
    /// Opens where and as big as it was closed (Settings.MainWindow, written by <see cref="OnClosing"/>).
    /// The place comes back as well as the size. Called before the window
    /// is shown, once the settings are loaded. The saved place is used only while it is on a screen
    /// that still exists (a monitor may have been unplugged); the size is kept within that screen.
    /// </summary>
    public void RestoreSavedBounds()
    {
        if (Core.Configuration.Config.Settings?.MainWindow is not { Width: > 0, Height: > 0 } saved)
        {
            return;
        }

        var place = saved is { X: { } x, Y: { } y } ? new PixelPoint(x, y) : (PixelPoint?)null;

        // The screen holding the saved top-left corner (a few pixels in, so a window hugging the edge
        // still counts); otherwise the primary screen and the default centering.
        var screen = place is { } p
            ? Screens.All.FirstOrDefault(s => s.WorkingArea.Contains(new PixelPoint(p.X + 8, p.Y + 8)))
            : null;
        if (screen is null)
        {
            place = null;
            screen = Screens.Primary;
        }

        if (screen is not null)
        {
            var area = screen.WorkingArea.Size.ToSize(screen.Scaling);
            Width = Math.Min(saved.Width, area.Width);
            Height = Math.Min(saved.Height, area.Height);
        }
        else
        {
            Width = saved.Width;
            Height = saved.Height;
        }

        if (place is { } topLeft && screen is not null)
        {
            // Keep it wholly on that screen.
            var area = screen.WorkingArea;
            var size = PixelSize.FromSize(new Size(Width, Height), screen.Scaling);
            var left = Math.Clamp(topLeft.X, area.X, Math.Max(area.X, area.Right - size.Width));
            var top = Math.Clamp(topLeft.Y, area.Y, Math.Max(area.Y, area.Bottom - size.Height));

            WindowStartupLocation = WindowStartupLocation.Manual;
            Position = new PixelPoint(left, top);
        }
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        RememberNormalBounds();
    }

    /// <summary>Settings and connections are written as the window closes.</summary>
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);

        if (!e.Cancel)
        {
            _viewModel?.SaveOnExit(_normalPosition.X, _normalPosition.Y, (int)_normalSize.Width, (int)_normalSize.Height);
        }
    }


    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_viewModel is not null)
        {
            // All of the previous view model's handlers, so a replaced one stops acting on this window.
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _viewModel.DocumentFloated -= OpenFloatingWindow;
            _viewModel.FloatingDocumentActivated -= ActivateFloatingWindow;
            _viewModel.Documents.CollectionChanged -= OnDocumentsChanged;
        }

        _viewModel = DataContext as MainWindowViewModel;

        if (_viewModel is null)
        {
            return;
        }

        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        _viewModel.DocumentFloated += OpenFloatingWindow;
        _viewModel.FloatingDocumentActivated += ActivateFloatingWindow;
        _viewModel.Documents.CollectionChanged += OnDocumentsChanged;
        _viewModel.ToggleFullScreenAction = ToggleFullScreen;
        _viewModel.CloseWindowAction = Close;
        _viewModel.EditActionHandler = DoEdit;

        // The settings are loaded now: the tool bars take their saved order and buttons.
        RestoreToolbarLayout();
    }

    #region Tool bars (View > Toolbars, right-click on the tool bars, Customize...)

    private IEnumerable<Controls.ToolStrip> ToolStrips => ToolTray.Children.OfType<Controls.ToolStrip>();

    /// <summary>The order the tool bars have in MainWindow.axaml: used when the settings hold none (after a reset).</summary>
    private List<string> _defaultToolbarOrder;

    private void RestoreToolbarLayout()
    {
        _defaultToolbarOrder ??= ToolStrips.Select(s => s.Title).ToList();

        var saved = Utils.ToolbarLayout.Order.ToList();
        var order = saved.Count > 0 ? saved : _defaultToolbarOrder;

        // Saved titles first, in their order; a tool bar the file doesn't know keeps its place after them.
        var sorted = ToolStrips.OrderBy(s => order.IndexOf(s.Title) is var i and >= 0 ? i : int.MaxValue).ToList();
        if (!sorted.SequenceEqual(ToolStrips))
        {
            ToolTray.Children.Clear();
            ToolTray.Children.AddRange(sorted);
        }

        foreach (var strip in ToolStrips)
        {
            strip.ApplyLayout();
        }

        Utils.ToolbarLayout.CustomizeRequested -= OpenCustomizeToolbars;
        Utils.ToolbarLayout.CustomizeRequested += OpenCustomizeToolbars;
        Utils.ToolbarLayout.Reloaded -= RestoreToolbarLayout;
        Utils.ToolbarLayout.Reloaded += RestoreToolbarLayout;
    }

    /// <summary>Each tool bar with a check mark (click to hide or show it), then Customize...</summary>
    private List<object> ToolbarMenuItems()
    {
        var items = new List<object>();
        foreach (var title in ToolStrips.Select(s => s.Title).OrderBy(t => t, StringComparer.Ordinal))
        {
            var visible = Utils.ToolbarLayout.IsToolbarVisible(title);
            var item = new MenuItem { Header = title, ToggleType = MenuItemToggleType.CheckBox, IsChecked = visible };
            item.Click += (_, _) => Utils.ToolbarLayout.SetToolbarVisible(title, !visible);
            items.Add(item);
        }

        items.Add(new Separator());
        var customize = new MenuItem { Header = "_Customize..." };
        customize.Click += (_, _) => OpenCustomizeToolbars();
        items.Add(customize);
        return items;
    }

    private void OnToolbarsMenuOpened(object sender, RoutedEventArgs e)
    {
        if (e.Source == ToolbarsMenu)
        {
            // Built when it opens, so the check marks are current. The XAML placeholder only gives it the arrow.
            ToolbarsMenu.Items.Clear();
            foreach (var item in ToolbarMenuItems())
            {
                ToolbarsMenu.Items.Add(item);
            }
        }
    }

    private void OnToolbarTrayContextRequested(object sender, ContextRequestedEventArgs e)
    {
        var menu = new ContextMenu { ItemsSource = ToolbarMenuItems() };
        menu.Open((Control)sender);
        e.Handled = true;
    }

    private async void OpenCustomizeToolbars()
    {
        if (_viewModel is null)
        {
            return;
        }

        await _viewModel.Dialogs.ShowAsync(new ViewModels.Dialogs.CustomizeToolbarsDialogViewModel(ToolStrips.Select(s => s.Definition).ToList()));
    }

    #endregion

    #region Floating documents (Window > Float / Dock)

    private readonly Dictionary<DocumentViewModel, Views.DocumentWindow> _floatingWindows = [];

    private void OpenFloatingWindow(DocumentViewModel document)
    {
        var window = new Views.DocumentWindow(_viewModel, document, DataTemplates);

        // About the size of the document area, so the view keeps its layout
        if (DocumentsArea.Bounds is { Width: > 0, Height: > 0 } area)
        {
            window.Width = Math.Max(window.MinWidth, area.Width);
            window.Height = Math.Max(window.MinHeight, area.Height);
        }

        // Torn off a tab: the window opens with its title bar under the cursor, and the drag goes on
        // as a drag of that title bar (Windows' move loop, which also drives the dock guide).
        var tearOff = _tearOffCursor;
        _tearOffCursor = null;

        if (tearOff is { } cursor)
        {
            var scale = RenderScaling;
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Position = new PixelPoint(cursor.X - (int)(80 * scale), cursor.Y - (int)(14 * scale));
            window.Opened += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (Utils.NativeMouse.IsPrimaryButtonDown && window.TryGetPlatformHandle()?.Handle is { } handle)
                {
                    Utils.NativeMouse.BeginTitleBarDrag(handle);
                }
            });
        }

        window.Closed += (_, _) =>
        {
            _floatingWindows.Remove(document);

            if (_dragged == window)
            {
                EndDrag();
            }
        };
        window.PositionChanged += (_, _) => OnFloatingWindowMoved(window);
        _floatingWindows[document] = window;
        window.Show(this);
    }

    #region Tear-off (drag a tab out of the tab row to float it, as in Visual Studio)

    /// <summary>How far (device-independent pixels) up or down a tab is dragged before it tears off.</summary>
    private const double TearOffDistance = 24;

    private DocumentViewModel _pressedTab;
    private Point _pressedAt;

    /// <summary>Set while a tab is torn off: where the floating window's title bar goes.</summary>
    private PixelPoint? _tearOffCursor;

    private void OnTabPointerPressed(object sender, PointerPressedEventArgs e)
    {
        _pressedTab = null;

        // The middle button (the wheel) closes the tab, as in Visual Studio and browsers
        if (e.GetCurrentPoint(this).Properties.IsMiddleButtonPressed &&
            (e.Source as Visual)?.FindAncestorOfType<TabItem>(includeSelf: true) is { DataContext: DocumentViewModel closing })
        {
            _viewModel?.CloseDocumentCommand.Execute(closing);
            e.Handled = true;
            return;
        }

        // The left button on a tab, not on its close button
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || e.Source is not Visual source ||
            source.FindAncestorOfType<Button>(includeSelf: true) is not null ||
            source.FindAncestorOfType<TabItem>(includeSelf: true) is not { DataContext: DocumentViewModel document })
        {
            return;
        }

        _pressedTab = document;
        _pressedAt = e.GetPosition(this);
        _lastTabX = _pressedAt.X;
    }

    /// <summary>The pointer's last x while a tab is held: which way it is going.</summary>
    private double _lastTabX;

    private void OnTabPointerMoved(object sender, PointerEventArgs e)
    {
        if (_pressedTab is not { } document || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _pressedTab = null;
            return;
        }

        var position = e.GetPosition(this);

        if (Math.Abs(position.Y - _pressedAt.Y) < TearOffDistance)
        {
            ReorderTab(document, e, position.X);
            return;
        }

        _pressedTab = null;
        e.Pointer.Capture(null);

        _tearOffCursor = this.PointToScreen(position);
        _viewModel?.FloatDocumentCommand.Execute(document);
        _tearOffCursor = null;
    }

    /// <summary>
    /// Dragged sideways along the tab row: on reaching another tab, the held tab takes its place. Only in
    /// the direction the pointer goes, so a wide neighbor that has just moved aside, and is still under
    /// the pointer, does not swap straight back.
    /// </summary>
    private void ReorderTab(DocumentViewModel document, PointerEventArgs e, double x)
    {
        var movingRight = x > _lastTabX;
        var movingLeft = x < _lastTabX;
        _lastTabX = x;

        if ((!movingRight && !movingLeft) || _viewModel is not { } vm ||
            DocumentTabs.InputHitTest(e.GetPosition(DocumentTabs)) is not Visual hit ||
            hit.FindAncestorOfType<TabItem>(includeSelf: true) is not { DataContext: DocumentViewModel other } ||
            other == document)
        {
            return;
        }

        var from = vm.DockedDocuments.IndexOf(document);
        var to = vm.DockedDocuments.IndexOf(other);

        if ((movingRight && to > from) || (movingLeft && to < from))
        {
            vm.MoveTab(document, other);
        }
    }

    private void OnTabPointerReleased(object sender, PointerReleasedEventArgs e) => _pressedTab = null;

    #endregion

    #region Dock guide (drag a floating window onto the document area to dock it)

    private Views.DockGuideWindow _dockGuide;
    private Avalonia.Threading.DispatcherTimer _dragTimer;
    private Views.DocumentWindow _dragged;
    private Size _draggedSize;

    /// <summary>
    /// A floating window moved. While the mouse button is down that is the user dragging it by its title
    /// bar (Windows' move loop, which sends no pointer events): the dock guide follows the cursor, and a
    /// timer watches for the button's release, which ends the drag.
    /// </summary>
    private void OnFloatingWindowMoved(Views.DocumentWindow window)
    {
        if (!Utils.NativeMouse.IsPrimaryButtonDown)
        {
            return;
        }

        if (_dragged != window)
        {
            _dragged = window;
            _draggedSize = window.Bounds.Size;
            _dragTimer ??= new Avalonia.Threading.DispatcherTimer(TimeSpan.FromMilliseconds(30), Avalonia.Threading.DispatcherPriority.Input, OnDragTick);
            _dragTimer.Start();
        }

        UpdateDockGuide();
    }

    private void OnDragTick(object sender, EventArgs e)
    {
        if (_dragged is null)
        {
            EndDrag();
            return;
        }

        if (Utils.NativeMouse.IsPrimaryButtonDown)
        {
            UpdateDockGuide();
            return;
        }

        // Released: dropped on the target docks the document
        var document = _dragged.Document;
        var dock = _dockGuide is { IsVisible: true } guide && guide.IsOverTarget(Utils.NativeMouse.CursorPosition);

        EndDrag();

        if (dock)
        {
            _viewModel?.DockDocumentCommand.Execute(document);
        }
    }

    /// <summary>Shows the guide while the cursor is over the main window; highlights it while on the target.</summary>
    private void UpdateDockGuide()
    {
        // A drag on a border resizes the window instead of moving it: no guide then
        if (_dragged is null || _dragged.Bounds.Size != _draggedSize || WindowState == WindowState.Minimized ||
            DocumentsArea.Bounds is not { Width: > 0, Height: > 0 } area)
        {
            HideDockGuide();
            return;
        }

        var cursor = Utils.NativeMouse.CursorPosition;
        var mainTopLeft = this.PointToScreen(new Point(0, 0));
        var mainBottomRight = this.PointToScreen(new Point(Bounds.Width, Bounds.Height));

        if (cursor.X < mainTopLeft.X || cursor.X > mainBottomRight.X || cursor.Y < mainTopLeft.Y || cursor.Y > mainBottomRight.Y)
        {
            HideDockGuide();
            return;
        }

        if (_dockGuide is null)
        {
            _dockGuide = new Views.DockGuideWindow();
            _dockGuide.Closed += (_, _) => _dockGuide = null;
        }

        _dockGuide.Cover(DocumentsArea.PointToScreen(new Point(0, 0)), area.Size);

        if (!_dockGuide.IsVisible)
        {
            _dockGuide.Show();
        }

        _dockGuide.SetHot(_dockGuide.IsOverTarget(cursor));
    }

    private void HideDockGuide()
    {
        if (_dockGuide is { IsVisible: true })
        {
            _dockGuide.SetHot(false);
            _dockGuide.Hide();
        }
    }

    private void EndDrag()
    {
        _dragTimer?.Stop();
        _dragged = null;
        HideDockGuide();
    }

    /// <summary>The guide is a window of its own; it goes with the main window.</summary>
    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        _dragTimer?.Stop();
        _dockGuide?.Close();
    }

    #endregion

    private void ActivateFloatingWindow(DocumentViewModel document)
    {
        if (_floatingWindows.TryGetValue(document, out var window))
        {
            if (window.WindowState == WindowState.Minimized)
            {
                window.WindowState = WindowState.Normal;
            }

            window.Activate();
        }
    }

    /// <summary>A floating document closed another way (its connection closed, its key was deleted): its window goes.</summary>
    private void OnDocumentsChanged(object sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        foreach (var document in e.OldItems?.OfType<DocumentViewModel>() ?? [])
        {
            if (_floatingWindows.TryGetValue(document, out var window))
            {
                window.Close();
            }
        }
    }

    #endregion

    private void OnGotFocus(object sender, FocusChangedEventArgs e)
    {
        if (e.Source is TextBox textBox)
        {
            _lastTextBox = textBox;
        }
    }

    private void DoEdit(EditAction action)
    {
        // A text box that has since been closed (its document or dialog is gone) is ignored.
        if (_lastTextBox is not { } box || !box.IsEffectivelyVisible || GetTopLevel(box) != this)
        {
            return;
        }

        box.Focus();

        switch (action)
        {
            case EditAction.Cut when !box.IsReadOnly:
                box.Cut();
                break;
            case EditAction.Copy:
                box.Copy();
                break;
            case EditAction.Paste when !box.IsReadOnly:
                box.Paste();
                break;
            case EditAction.Undo when !box.IsReadOnly && box.CanUndo:
                box.Undo();
                break;
            case EditAction.Redo when !box.IsReadOnly && box.CanRedo:
                box.Redo();
                break;
        }
    }

    private void ToggleFullScreen()
    {
        if (WindowState == WindowState.FullScreen)
        {
            WindowState = _stateBeforeFullScreen;
        }
        else
        {
            _stateBeforeFullScreen = WindowState;
            WindowState = WindowState.FullScreen;
        }

        if (_viewModel is not null)
        {
            _viewModel.IsFullScreen = WindowState == WindowState.FullScreen;
        }
    }

    /// <summary>Escape leaves full screen.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (e is { Handled: false, Key: Key.Escape } && WindowState == WindowState.FullScreen)
        {
            ToggleFullScreen();
            e.Handled = true;
        }
    }

    /// <summary>A hidden panel gives its column or row back to the documents.</summary>
    private void OnViewModelPropertyChanged(object sender, PropertyChangedEventArgs e)
    {
        if (_viewModel is not { } vm)
        {
            return;
        }

        if (e.PropertyName == nameof(MainWindowViewModel.IsExplorerVisible))
        {
            var column = ShellGrid.ColumnDefinitions[0];

            if (!vm.IsExplorerVisible)
            {
                _explorerWidth = column.Width;
            }

            column.Width = vm.IsExplorerVisible ? _explorerWidth : new GridLength(0);
            ExplorerPanel.IsVisible = vm.IsExplorerVisible;
            ExplorerSplitter.IsVisible = vm.IsExplorerVisible;
        }
        else if (e.PropertyName == nameof(MainWindowViewModel.IsOutputVisible))
        {
            var row = RightGrid.RowDefinitions[2];

            if (!vm.IsOutputVisible)
            {
                _outputHeight = row.Height;
            }

            row.Height = vm.IsOutputVisible ? _outputHeight : new GridLength(0);
            OutputPanel.IsVisible = vm.IsOutputVisible;
            OutputSplitter.IsVisible = vm.IsOutputVisible;
        }
    }
}
