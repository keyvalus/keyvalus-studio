using System.ComponentModel;
using Avalonia.Controls;
using KeyvalusStudio.App.ViewModels;
using KeyvalusStudio.Core.Enums;

namespace KeyvalusStudio.App;

/// <summary>
/// The tool panels: Server Explorer (docked left or right of everything below the tool bars) and the
/// bottom panel, Output and the Consoles (docked below, above, left or right of the documents). They
/// move with Position in their captions' right-click menus and in the Window menu.
/// </summary>
public partial class MainWindow
{
    /// <summary>Narrower or lower than this, a saved or dragged size is not kept (the panel would all but vanish).</summary>
    private const double MinExplorerWidth = 120;
    private const double MinOutputSize = 80;

    // Docked sizes, kept while a panel is hidden or on another side (the user may have dragged a splitter).
    private GridLength _explorerWidth = new(Core.Configuration.Options.MainWindowOptions.DefaultExplorerWidth);
    private GridLength _outputHeight = new(Core.Configuration.Options.MainWindowOptions.DefaultOutputHeight);
    private GridLength _outputWidth = new(Core.Configuration.Options.MainWindowOptions.DefaultOutputWidth);

    /// <summary>The side the bottom panel's grid is laid out for, once it is: which row or column holds the panel.</summary>
    private DockSide? _outputLaidOutSide;

    /// <summary>The saved sizes are in place: from now on the splitters' sizes are read back.</summary>
    private bool _toolPanelsRestored;

    /// <summary>The saved sides and sizes (Settings.MainWindow, through the view model), once it is set.</summary>
    private void RestoreToolPanels()
    {
        if (_viewModel is not { } vm)
        {
            return;
        }

        _toolPanelsRestored = false;
        _explorerWidth = new GridLength(Math.Max(MinExplorerWidth, vm.ExplorerWidth));
        _outputHeight = new GridLength(Math.Max(MinOutputSize, vm.OutputHeight));
        _outputWidth = new GridLength(Math.Max(MinOutputSize, vm.OutputWidth));

        ApplyExplorerLayout();
        ApplyOutputLayout();
        _toolPanelsRestored = true;
    }

    /// <summary>A panel moved, showed or hid.</summary>
    private void OnViewModelPropertyChanged(object sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MainWindowViewModel.IsExplorerVisible) or nameof(MainWindowViewModel.IsExplorerOnRight):
                ApplyExplorerLayout();
                break;
            case nameof(MainWindowViewModel.IsOutputVisible) or nameof(MainWindowViewModel.OutputSide):
                ApplyOutputLayout();
                break;
        }
    }

    /// <summary>The docked sizes the user left with the splitters, for the view model to save on exit.</summary>
    private void RememberToolPanelSizes()
    {
        if (_toolPanelsRestored && ExplorerPanel.IsVisible &&
            ShellGrid.ColumnDefinitions[Grid.GetColumn(ExplorerPanel)].Width is { IsAbsolute: true, Value: >= MinExplorerWidth } width)
        {
            _explorerWidth = width;
        }

        if (_toolPanelsRestored && OutputPanel.IsVisible && _outputLaidOutSide is { } side)
        {
            var index = side is DockSide.Top or DockSide.Left ? 0 : 2;

            switch (side)
            {
                case DockSide.Left or DockSide.Right:
                    if (RightGrid.ColumnDefinitions.Count > index &&
                        RightGrid.ColumnDefinitions[index].Width is { IsAbsolute: true, Value: >= MinOutputSize } outputWidth)
                    {
                        _outputWidth = outputWidth;
                    }
                    break;

                default:
                    if (RightGrid.RowDefinitions.Count > index &&
                        RightGrid.RowDefinitions[index].Height is { IsAbsolute: true, Value: >= MinOutputSize } outputHeight)
                    {
                        _outputHeight = outputHeight;
                    }
                    break;
            }
        }

        if (_viewModel is { } vm)
        {
            vm.ExplorerWidth = _explorerWidth.Value;
            vm.OutputHeight = _outputHeight.Value;
            vm.OutputWidth = _outputWidth.Value;
        }
    }

    /// <summary>
    /// Puts Server Explorer where the view model says: its column on the left or the right of the
    /// documents (the splitter between them), none while hidden.
    /// </summary>
    private void ApplyExplorerLayout()
    {
        if (_viewModel is not { } vm)
        {
            return;
        }

        RememberToolPanelSizes();

        var shown = vm.IsExplorerVisible;
        var explorerColumn = vm.IsExplorerOnRight ? 2 : 0;
        var documentsColumn = 2 - explorerColumn;

        Grid.SetColumn(ExplorerPanel, explorerColumn);
        Grid.SetColumn(RightGrid, documentsColumn);
        ShellGrid.ColumnDefinitions[explorerColumn].Width = shown ? _explorerWidth : new GridLength(0);
        ShellGrid.ColumnDefinitions[documentsColumn].Width = GridLength.Star;
        ExplorerPanel.IsVisible = shown;
        ExplorerSplitter.IsVisible = shown;
    }

    /// <summary>
    /// Puts the bottom panel where the view model says: the documents' grid gets a row (top, bottom) or a
    /// column (left, right) for it, with the splitter between; none while hidden.
    /// </summary>
    private void ApplyOutputLayout()
    {
        if (_viewModel is not { } vm)
        {
            return;
        }

        RememberToolPanelSizes();

        var shown = vm.IsOutputVisible;
        var side = vm.OutputSide;
        var beside = side is DockSide.Left or DockSide.Right;
        var panelIndex = side is DockSide.Top or DockSide.Left ? 0 : 2;
        var documentsIndex = 2 - panelIndex;
        var panelSize = shown ? (beside ? _outputWidth : _outputHeight) : new GridLength(0);

        GridLength[] sizes = panelIndex == 0
            ? [panelSize, new GridLength(4), GridLength.Star]
            : [GridLength.Star, new GridLength(4), panelSize];

        RightGrid.RowDefinitions.Clear();
        RightGrid.ColumnDefinitions.Clear();

        foreach (var size in sizes)
        {
            if (beside)
            {
                RightGrid.ColumnDefinitions.Add(new ColumnDefinition(size));
            }
            else
            {
                RightGrid.RowDefinitions.Add(new RowDefinition(size));
            }
        }

        foreach (var (control, index) in new (Control, int)[] { (DocumentsArea, documentsIndex), (OutputSplitter, 1), (OutputPanel, panelIndex) })
        {
            Grid.SetRow(control, beside ? 0 : index);
            Grid.SetColumn(control, beside ? index : 0);
        }

        OutputSplitter.ResizeDirection = beside ? GridResizeDirection.Columns : GridResizeDirection.Rows;
        OutputPanel.IsVisible = shown;
        OutputSplitter.IsVisible = shown;
        _outputLaidOutSide = side;
    }
}
