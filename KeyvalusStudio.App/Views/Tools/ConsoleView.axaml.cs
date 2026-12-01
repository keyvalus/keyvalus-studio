using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using KeyvalusStudio.App.ViewModels.Tools;

namespace KeyvalusStudio.App.Views.Tools;

/// <summary>
/// The console's text: lines as colored runs in one selectable block (so a whole session can be
/// copied), the newest at the bottom; the input line handles Enter, Esc, Up, Down and Right.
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
            case Key.Enter:
                vm.SubmitCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Escape:
                vm.InterruptCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Up:
                vm.HistoryPrevious();
                InputBox.CaretIndex = vm.Input.Length;
                e.Handled = true;
                break;
            case Key.Down:
                vm.HistoryNext();
                InputBox.CaretIndex = vm.Input.Length;
                e.Handled = true;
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
}
