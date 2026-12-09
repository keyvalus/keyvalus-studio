using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Interactivity;
using Avalonia.Threading;
using KeyvalusStudio.App.ViewModels.Tools;

namespace KeyvalusStudio.App.Views.Tools;

/// <summary>
/// The console's text: lines as colored runs in one selectable block (so a whole session can be
/// copied), the newest at the bottom; the input line handles Enter, Esc, Up, Down, Right, Tab and Ctrl+Space and shows the suggestion list.
/// </summary>
public partial class ConsoleView : UserControl
{
    /// <summary>Older lines are dropped beyond this, so a chatty SUBSCRIBE cannot grow the text forever.</summary>
    private const int MaxLines = 5000;

    private ConsoleViewModel _viewModel;

    public ConsoleView()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_viewModel is not null)
        {
            _viewModel.LineWritten -= OnLineWritten;
            _viewModel.Cleared -= OnCleared;
        }

        _viewModel = DataContext as ConsoleViewModel;
        OnCleared();

        if (_viewModel is not null)
        {
            _viewModel.LineWritten += OnLineWritten;
            _viewModel.Cleared += OnCleared;
        }
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        InputBox.Focus();
    }

    private void OnLineWritten(string text, ConsoleLineKind kind)
    {
        var inlines = OutputText.Inlines ??= [];

        // Line breaks go in front of each line (not after it), so the prompt follows the last line
        // with no empty row between them.
        var line = text.TrimEnd('\r', '\n');
        var run = new Run(inlines.Count > 0 ? Environment.NewLine + line : line);
        // DynamicResource in code: the color follows a theme switch.
        run.Bind(TextElement.ForegroundProperty, this.GetResourceObservable(kind switch
        {
            ConsoleLineKind.Command => "ConsoleCommandForeground",
            ConsoleLineKind.Error => "ConsoleErrorForeground",
            _ => "ConsoleOutputForeground"
        }));

        inlines.Add(run);

        while (inlines.Count > MaxLines)
        {
            inlines.RemoveAt(0);

            if (inlines[0] is Run { Text: { } first } head && first.StartsWith(Environment.NewLine))
            {
                head.Text = first[Environment.NewLine.Length..];
            }
        }

        OutputText.IsVisible = true;
        Dispatcher.UIThread.Post(Scroller.ScrollToEnd, DispatcherPriority.Background);
    }

    private void OnCleared()
    {
        OutputText.Inlines?.Clear();
        OutputText.IsVisible = false;
    }

    private void OnInputKeyDown(object sender, KeyEventArgs e)
    {
        if (_viewModel is not { } vm)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Enter when vm.EnterAccepts:
            case Key.Tab when vm.ShowSuggestions:
                Accept();
                e.Handled = true;
                break;
            case Key.Tab when e.KeyModifiers == KeyModifiers.None:
                // Nothing listed yet: list for the word at the caret; a single match is taken at once.
                _ = SuggestThenAccept();
                e.Handled = true;
                break;
            case Key.Space when e.KeyModifiers.HasFlag(KeyModifiers.Control):
                _ = Suggest(explicitRequest: true);
                e.Handled = true;
                break;
            case Key.Enter:
                vm.SubmitCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Escape when vm.ShowSuggestions:
                vm.CloseSuggestions();
                e.Handled = true;
                break;
            case Key.Escape:
                vm.InterruptCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Up when vm.ShowSuggestions:
                vm.MoveSuggestion(-1);
                ScrollToSelected();
                e.Handled = true;
                break;
            case Key.Down when vm.ShowSuggestions:
                vm.MoveSuggestion(1);
                ScrollToSelected();
                e.Handled = true;
                break;
            case Key.PageUp when vm.ShowSuggestions:
                vm.MoveSuggestion(-8);
                ScrollToSelected();
                e.Handled = true;
                break;
            case Key.PageDown when vm.ShowSuggestions:
                vm.MoveSuggestion(8);
                ScrollToSelected();
                e.Handled = true;
                break;
            case Key.Up:
                _fromHistory = true;
                vm.HistoryPrevious();
                InputBox.CaretIndex = vm.Input.Length;
                e.Handled = true;
                break;
            case Key.Down:
                _fromHistory = true;
                vm.HistoryNext();
                InputBox.CaretIndex = vm.Input.Length;
                e.Handled = true;
                break;
            case Key.Left or Key.Home or Key.End:
                vm.CloseSuggestions();
                break;
            case Key.Right when InputBox.CaretIndex == vm.Input.Length:
                if (vm.CompleteFromLast())
                {
                    InputBox.CaretIndex = vm.Input.Length;
                    e.Handled = true;
                }

                break;
        }
    }

    #region Suggestions

    /// <summary>The text changed because of Up / Down in the history: update the hint, but don't open the list.</summary>
    private bool _fromHistory;

    /// <summary>The text changed because a suggestion was taken: the caret is placed after it, then the next word is looked at.</summary>
    private bool _accepting;

    private void OnInputTextChanged(object sender, TextChangedEventArgs e)
    {
        if (_viewModel is null || _accepting)
        {
            return;
        }

        var list = !_fromHistory;
        _fromHistory = false;

        // The caret moves after the text; read it once the change is done.
        Dispatcher.UIThread.Post(() => _ = Suggest(list: list), DispatcherPriority.Input);
    }

    private async Task Suggest(bool list = true, bool explicitRequest = false)
    {
        if (_viewModel is not { } vm)
        {
            return;
        }

        await vm.UpdateSuggestions(InputBox.CaretIndex, list, explicitRequest);
        PlaceSuggestions();
    }

    private async Task SuggestThenAccept()
    {
        await Suggest(explicitRequest: true);

        if (_viewModel is { ShowSuggestions: true, Suggestions.Count: 1 })
        {
            Accept();
        }
    }

    private void Accept(ConsoleSuggestion suggestion = null)
    {
        if (_viewModel is not { } vm)
        {
            return;
        }

        _accepting = true;

        try
        {
            InputBox.CaretIndex = vm.AcceptSuggestion(suggestion);
        }
        finally
        {
            _accepting = false;
        }

        // The hint for the command just completed; a new key word is empty, so no list opens yet.
        _ = Suggest();
        InputBox.Focus();
    }

    private void OnSuggestionClicked(object sender, PointerReleasedEventArgs e)
    {
        if ((e.Source as Control)?.DataContext is ConsoleSuggestion suggestion)
        {
            Accept(suggestion);
            e.Handled = true;
        }
    }

    /// <summary>The list opens under the word being completed, not under the start of the line.</summary>
    private void PlaceSuggestions()
    {
        if (_viewModel is not { } vm)
        {
            return;
        }

        var text = vm.Input ?? "";
        var before = text[..Math.Min(vm.CompletionColumn, text.Length)];
        var layout = new TextLayout(before, new Typeface(InputBox.FontFamily), InputBox.FontSize, null);

        // The list hangs off the input area (input and hint), which starts with the prompt.
        SuggestionPopup.HorizontalOffset = PromptText.Bounds.Width + layout.WidthIncludingTrailingWhitespace;
    }

    private void ScrollToSelected()
    {
        if (_viewModel?.SelectedSuggestion is { } selected)
        {
            SuggestionList.ScrollIntoView(selected);
        }
    }

    #endregion
}
