using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using RemlexonStudio.App.ViewModels.Dialogs;

namespace RemlexonStudio.App.Controls;

/// <summary>
/// Base window of every dialog: centered on its owner, not in the task bar, fixed size, 446 wide
/// unless the dialog sets its own Width. Closes when its
/// <see cref="DialogViewModel"/> asks, Escape means Cancel, the wait cursor shows while it is busy,
/// and the first text box gets the focus.
/// </summary>
public class DialogWindow : Window
{
    private DialogViewModel _viewModel;
    private bool _closeRequested;

    private DockPanel _frame;

    private bool _fitting;
    private bool? _fitHeight;
    private double _designMinHeight;

    /// <summary>Height of the title row.</summary>
    public const double TitleBarHeight = 30;

    /// <summary>False for About / Updater, whose caption is empty (the big title is under it).</summary>
    public static readonly StyledProperty<bool> ShowCaptionTextProperty =
        AvaloniaProperty.Register<DialogWindow, bool>(nameof(ShowCaptionText), true);

    // Use Window's theme and styles, not a (non-existent) DialogWindow one.
    protected override Type StyleKeyOverride => typeof(Window);

    public bool ShowCaptionText
    {
        get => GetValue(ShowCaptionTextProperty);
        set => SetValue(ShowCaptionTextProperty, value);
    }

    public DialogWindow()
    {
        Width = 446;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        // The dialog's own title bar: the caption drawn in the window's own color,
        // only the close button (the other caption buttons are squeezed away by Window.dialog).
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaTitleBarHeightHint = TitleBarHeight;
        Classes.Add("dialog");
        Utils.DrawnDecorations.FitContent(this, TitleBarHeight);

        // DynamicResource in code: follows a theme switch.
        Bind(BackgroundProperty, this.GetResourceObservable("ShellBackground"));
    }

    /// <summary>
    /// Linux (X11): sizes and places the dialog before it is shown (DialogService). X11 maps the window
    /// before its first layout pass, and Avalonia's CenterOwner puts it at the screen's center, so the
    /// dialog opened screen-tall or off its owner and was then resized or moved. (WSLg ignores where a
    /// new window asks to go and puts it near the screen's top-left corner.)
    /// </summary>
    public void PrepareShow(Window owner)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        FitHeight();
        if (!double.IsNaN(Width) && !double.IsNaN(Height))
        {
            var ownerSize = owner.FrameSize ?? owner.ClientSize;
            var scaling = owner.DesktopScaling;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Position = new PixelPoint(
                (int)Math.Round(owner.Position.X + (ownerSize.Width - Width) * scaling / 2),
                (int)Math.Round(owner.Position.Y + (ownerSize.Height - Height) * scaling / 2));
        }
    }

    /// <summary>Puts each dialog's content under the title row.</summary>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property != ContentProperty || change.NewValue is null || ReferenceEquals(change.NewValue, _frame))
        {
            return;
        }

        var content = change.NewValue;

        // Detach it from the window first: a control has one parent.
        Content = null;

        var title = new TextBlock { Margin = new Thickness(12, 0, 0, 4), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
        title.Bind(TextBlock.TextProperty, this.GetObservable(TitleProperty));
        title.Bind(IsVisibleProperty, this.GetObservable(ShowCaptionTextProperty));
        var bar = new Border { Height = TitleBarHeight, Background = Avalonia.Media.Brushes.Transparent, Child = title };
        Avalonia.Controls.Chrome.WindowDecorationProperties.SetElementRole(bar, WindowDecorationsElementRole.TitleBar);
        DockPanel.SetDock(bar, Dock.Top);

        _frame = new DockPanel();
        _frame.Children.Add(bar);
        if (content is Control control)
        {
            _frame.Children.Add(control);
        }
        else
        {
            _frame.Children.Add(new ContentControl { Content = content });
        }

        Content = _frame;
    }

    /// <summary>
    /// Fits the height to the content, never below the dialog's MinHeight (its designed height).
    /// The MinHeight is kept here and taken off the window: Windows applies a window's minimum to the
    /// whole window, title bar included, so with the title row drawn into the client area a
    /// MinHeight of 187 gave a 218 px client area, ~31 px taller than designed. Dialogs with
    /// a Height of their own (About, License, the wizards) keep it. Re-measured on each layout pass,
    /// so a dialog still grows when its progress panel or an error shows.
    /// </summary>
    protected override Size MeasureOverride(Size availableSize)
    {
        FitHeight();
        return base.MeasureOverride(availableSize);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_viewModel is not null)
        {
            _viewModel.CloseRequested -= OnCloseRequested;
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        }

        _viewModel = DataContext as DialogViewModel;

        if (_viewModel is not null)
        {
            _viewModel.CloseRequested += OnCloseRequested;
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            Title = _viewModel.Title;
        }
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        // Linux places the dialog before showing it (PrepareShow).
        if (OperatingSystem.IsWindows())
        {
            CenterOnOwner();
            // Again once the first layout has settled the fitted height.
            Avalonia.Threading.Dispatcher.UIThread.Post(CenterOnOwner, Avalonia.Threading.DispatcherPriority.Loaded);
        }

        var first = this.GetVisualDescendants().OfType<TextBox>()
            .FirstOrDefault(t => t.IsEffectivelyVisible && t.IsEffectivelyEnabled && !t.IsReadOnly);

        if (first is not null)
        {
            first.Focus();
            first.SelectAll();
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (e is { Handled: false, Key: Key.Escape } && _viewModel is not null)
        {
            _viewModel.CancelCommand.Execute(null);
            e.Handled = true;
        }
    }

    /// <summary>The title bar's close button acts like Cancel: while busy it cancels the work instead of closing.</summary>
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);

        if (!_closeRequested && _viewModel is { IsBusy: true })
        {
            e.Cancel = true;
            _viewModel.CancelCommand.Execute(null);
        }
    }

    protected override void OnUnloaded(RoutedEventArgs e)
    {
        base.OnUnloaded(e);

        if (_viewModel is not null)
        {
            _viewModel.CloseRequested -= OnCloseRequested;
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        }
    }

    private void FitHeight()
    {
        if (_fitHeight is null)
        {
            _fitHeight = double.IsNaN(Height);
            if (_fitHeight == true)
            {
                _designMinHeight = MinHeight;
                MinHeight = 0;
            }
        }

        if (_fitHeight == true && _frame is not null && !double.IsNaN(Width) && !_fitting)
        {
            _frame.Measure(new Size(Width, double.PositiveInfinity));
            var height = Math.Max(_designMinHeight, Math.Ceiling(_frame.DesiredSize.Height));
            if (double.IsNaN(Height) || Math.Abs(Height - height) > 0.5)
            {
                _fitting = true;
                try
                {
                    Height = height;
                }
                finally
                {
                    _fitting = false;
                }
            }
        }
    }

    /// <summary>
    /// Centers the dialog on the window that opened it.
    /// CenterOwner alone is not enough: Windows places the window before its height is fitted to
    /// the content, so Rename Key opened ~400 px above the center. Called once the dialog has
    /// opened at its final size; later growth (an error, a progress panel) keeps the top in place.
    /// </summary>
    private void CenterOnOwner()
    {
        if (Owner is not Window owner)
        {
            return;
        }

        var ownerSize = owner.FrameSize ?? owner.ClientSize;
        var size = FrameSize ?? ClientSize;
        var x = owner.Position.X + (ownerSize.Width * owner.DesktopScaling - size.Width * DesktopScaling) / 2;
        var y = owner.Position.Y + (ownerSize.Height * owner.DesktopScaling - size.Height * DesktopScaling) / 2;
        var position = new PixelPoint((int)Math.Round(x), (int)Math.Round(y));

        if (Math.Abs(position.X - Position.X) > 1 || Math.Abs(position.Y - Position.Y) > 1)
        {
            Position = position;
        }
    }

    private void OnCloseRequested(object sender, bool result)
    {
        _closeRequested = true;
        Close(result);
    }

    private void OnViewModelPropertyChanged(object sender, PropertyChangedEventArgs e)
    {
        if (_viewModel is null)
        {
            return;
        }

        switch (e.PropertyName)
        {
            case nameof(DialogViewModel.IsBusy):
                Cursor = _viewModel.IsBusy ? new Cursor(StandardCursorType.Wait) : Cursor.Default;
                break;
            case nameof(DialogViewModel.Title):
                Title = _viewModel.Title;
                break;
        }
    }
}
