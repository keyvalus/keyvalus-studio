using System.Collections.Specialized;
using Avalonia.Controls;
using Avalonia.Threading;
using KeyvalusStudio.App.ViewModels;

namespace KeyvalusStudio.App.Views;

/// <summary>
/// Shows the Output lines as one read-only text, so the user can select any part of it and copy it.
/// </summary>
/// <remarks>
/// The text is rebuilt once per batch of changes. A selection stays on the same characters while new
/// lines arrive and old ones drop off the top, and the view follows the newest line only while the
/// caret is at the end (so reading or selecting older lines isn't interrupted).
/// </remarks>
public partial class OutputView : UserControl
{
    private OutputViewModel _viewModel;

    // Characters removed from the top since the last rebuild: a selection moves up by this much.
    private int _removedChars;
    private bool _rebuildQueued;

    public OutputView()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_viewModel is not null)
        {
            _viewModel.Lines.CollectionChanged -= OnLinesChanged;
        }

        _viewModel = DataContext as OutputViewModel;

        if (_viewModel is not null)
        {
            _viewModel.Lines.CollectionChanged += OnLinesChanged;
        }

        Rebuild();
    }

    private void OnLinesChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Remove when e.OldStartingIndex == 0 && e.OldItems is { } removed:
                foreach (string line in removed)
                {
                    _removedChars += line.Length + Environment.NewLine.Length;
                }
                break;

            case NotifyCollectionChangedAction.Reset:
                _removedChars = int.MaxValue;
                break;
        }

        if (!_rebuildQueued)
        {
            _rebuildQueued = true;
            Dispatcher.UIThread.Post(Rebuild, DispatcherPriority.Background);
        }
    }

    private void Rebuild()
    {
        _rebuildQueued = false;

        var box = LinesBox;
        var oldLength = box.Text?.Length ?? 0;
        var start = box.SelectionStart;
        var end = box.SelectionEnd;
        var followEnd = start == end && box.CaretIndex >= oldLength;
        var shift = _removedChars;
        _removedChars = 0;

        var text = _viewModel is null ? "" : string.Join(Environment.NewLine, _viewModel.Lines);
        box.Text = text;

        if (followEnd || shift == int.MaxValue)
        {
            box.CaretIndex = text.Length;
            return;
        }

        // The same characters as before, moved up by what dropped off the top (none left: no selection).
        var newStart = Math.Clamp(start - shift, 0, text.Length);
        var newEnd = Math.Clamp(end - shift, 0, text.Length);

        // Caret first: moving it can collapse the selection, which is then set again.
        box.CaretIndex = newEnd;
        box.SelectionStart = newStart;
        box.SelectionEnd = newEnd;
    }
}
