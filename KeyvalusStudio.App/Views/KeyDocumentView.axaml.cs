using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using KeyvalusStudio.App.ViewModels;

namespace KeyvalusStudio.App.Views;

/// <summary>
/// Layout that bindings cannot reach (grid column headers, collapsing the grid for strings and the
/// field pane for lists and sets), double-click to edit, and Find in the value (Ctrl+F).
/// </summary>
public partial class KeyDocumentView : UserControl
{
    private KeyDocumentViewModel _viewModel;

    public KeyDocumentView()
    {
        InitializeComponent();

        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        }

        _viewModel = DataContext as KeyDocumentViewModel;

        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        }

        ApplyLayout();
    }

    private void OnViewModelPropertyChanged(object sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(KeyDocumentViewModel.IsCollection) or nameof(KeyDocumentViewModel.ShowColumn1)
                or nameof(KeyDocumentViewModel.Column1Header) or nameof(KeyDocumentViewModel.Column2Header):
                ApplyLayout();
                break;
            case nameof(KeyDocumentViewModel.IsEditingValue) when _viewModel?.IsEditingValue == true:
                ValueBox.Focus();
                break;
            case nameof(KeyDocumentViewModel.IsEditingKey) when _viewModel?.IsEditingKey == true:
                KeyBox.Focus();
                break;
        }
    }

    private void ApplyLayout()
    {
        if (_viewModel is not { } vm)
        {
            return;
        }

        var isCollection = vm.IsCollection;

        ValuesGrid.IsVisible = isCollection;
        RowActions.IsVisible = isCollection;
        BodySplitter.IsVisible = isCollection;
        BodyGrid.RowDefinitions[0].Height = isCollection ? new GridLength(1, GridUnitType.Star) : new GridLength(0);

        ValuesGrid.Columns[1].Header = vm.Column1Header;
        ValuesGrid.Columns[1].IsVisible = vm.ShowColumn1;
        ValuesGrid.Columns[2].Header = vm.Column2Header;

        // A string has no field to show; lists and sets show their index there.
        DetailKeyPane.IsVisible = isCollection;
        DetailSplitter.IsVisible = isCollection;
        DetailGrid.ColumnDefinitions[0].Width = isCollection ? new GridLength(270) : new GridLength(0);
    }

    private void OnValueDoubleTapped(object sender, TappedEventArgs e)
    {
        _viewModel?.BeginEditValueCommand.Execute(null);
    }

    private void OnKeyDoubleTapped(object sender, TappedEventArgs e)
    {
        _viewModel?.BeginEditKeyCommand.Execute(null);
    }

    #region Find

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.F when e.KeyModifiers.HasFlag(KeyModifiers.Control):
                OpenSearch();
                e.Handled = true;
                break;

            case Key.Escape when SearchBar.IsVisible:
                CloseSearch();
                e.Handled = true;
                break;
        }
    }

    private void OnFindClick(object sender, RoutedEventArgs e)
    {
        OpenSearch();
    }

    private void OnCloseSearchClick(object sender, RoutedEventArgs e)
    {
        CloseSearch();
    }

    private void OnFindNextClick(object sender, RoutedEventArgs e)
    {
        FindNext();
    }

    private void OnSearchKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            FindNext();
            e.Handled = true;
        }
    }

    private void OpenSearch()
    {
        SearchBar.IsVisible = true;
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    private void CloseSearch()
    {
        SearchBar.IsVisible = false;
        ValueBox.Focus();
    }

    /// <summary>Selects the next match after the selection, wrapping to the start; case insensitive.</summary>
    private void FindNext()
    {
        var find = SearchBox.Text;
        var text = ValueBox.Text ?? "";

        if (string.IsNullOrEmpty(find))
        {
            return;
        }

        var start = Math.Clamp(Math.Max(ValueBox.SelectionStart, ValueBox.SelectionEnd), 0, text.Length);
        var index = text.IndexOf(find, start, StringComparison.OrdinalIgnoreCase);

        if (index < 0)
        {
            index = text.IndexOf(find, 0, StringComparison.OrdinalIgnoreCase);
        }

        if (index < 0)
        {
            return;
        }

        ValueBox.Focus();
        ValueBox.SelectionStart = index;
        ValueBox.SelectionEnd = index + find.Length;
        ValueBox.CaretIndex = index + find.Length;
    }

    #endregion
}
