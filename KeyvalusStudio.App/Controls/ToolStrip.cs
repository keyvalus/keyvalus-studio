using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using KeyvalusStudio.App.Utils;
using SvgControl = Avalonia.Svg.Skia.Svg;
using Path = Avalonia.Controls.Shapes.Path;

namespace KeyvalusStudio.App.Controls;

/// <summary>
/// One tool bar of the main window, as in Visual Studio: a grip on the left to drag it to another place
/// among the tool bars, its buttons (<c>Button.tb</c>, separated by <c>Rectangle.sep</c>) and a "..."
/// button on the right whose menu has Add or Remove Buttons (each button with a check mark, then
/// Reset Toolbar and Customize...).
/// </summary>
/// <remarks>
/// A button's name and shortcut come from its tool tip ("Cut (Ctrl+X)"), its icon from the first
/// SVG inside it. What the user hides is kept by <see cref="ToolbarLayout"/>. Separators show only
/// between visible buttons.
/// </remarks>
public class ToolStrip : Border
{
    private const double DragThreshold = 4;

    // What the buttons' icon paths (/Assets/Icons/X.svg) resolve against: any URI inside this assembly.
    private static readonly Uri IconBase = new(Icons.StartWindow);

    // The rounded panel (this Border, styled in Controls.axaml) holds the grip, buttons and "..." in a row.
    private readonly StackPanel _row = new() { Orientation = Orientation.Horizontal };

    private Control _grip;
    private Button _overflow;
    private Point? _dragStart;
    private bool _dragging;

    public static readonly StyledProperty<string> TitleProperty =
        AvaloniaProperty.Register<ToolStrip, string>(nameof(Title));

    /// <summary>The grip, the buttons and separators written in XAML, and the "..." button.</summary>
    [Avalonia.Metadata.Content]
    public Avalonia.Controls.Controls Children => _row.Children;

    /// <summary>The tool bar's name in menus and in the saved layout (Standard, Server, Database).</summary>
    public string Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>The tool bar's own buttons, without the "..." button.</summary>
    public IEnumerable<Button> CommandButtons => Children.OfType<Button>().Where(b => b != _overflow);

    public ToolbarDefinition Definition =>
        new(Title, [.. CommandButtons.Select(b => new ToolbarButtonDefinition(NameOf(b), IconOf(b), GestureOf(b)))]);

    public ToolStrip()
    {
        Child = _row;
    }

    /// <summary>Shows the tool bar and its buttons as <see cref="ToolbarLayout"/> says.</summary>
    public void ApplyLayout()
    {
        if (Title is null)
        {
            return;
        }

        IsVisible = ToolbarLayout.IsToolbarVisible(Title);

        foreach (var button in CommandButtons)
        {
            button.IsVisible = ToolbarLayout.IsButtonVisible(Title, NameOf(button));
        }

        // A separator shows only when visible buttons are on both sides of it, once per gap.
        Rectangle pending = null;
        var buttonBefore = false;
        foreach (var child in Children)
        {
            switch (child)
            {
                case Rectangle sep when sep.Classes.Contains("sep"):
                    sep.IsVisible = false;
                    if (buttonBefore)
                    {
                        pending ??= sep;
                    }
                    break;

                case Button button when button != _overflow && button.IsVisible:
                    if (pending is not null)
                    {
                        pending.IsVisible = true;
                        pending = null;
                    }

                    buttonBefore = true;
                    break;
            }
        }
    }

    // ---- What a button is called, its shortcut and icon ----

    /// <summary>"Cut (Ctrl+X)" gives "Cut".</summary>
    public static string NameOf(Button button)
    {
        var tip = ToolTip.GetTip(button) as string ?? "";
        var paren = tip.IndexOf(" (", StringComparison.Ordinal);
        return paren < 0 ? tip : tip[..paren];
    }

    /// <summary>"Cut (Ctrl+X)" gives "Ctrl+X"; null without a shortcut.</summary>
    public static string GestureOf(Button button)
    {
        var tip = ToolTip.GetTip(button) as string ?? "";
        var paren = tip.IndexOf(" (", StringComparison.Ordinal);
        return paren < 0 || !tip.EndsWith(')') ? null : tip[(paren + 2)..^1];
    }

    public static string IconOf(Button button)
    {
        return (button.Content as SvgControl ??
                (button.Content as Panel)?.Children.OfType<SvgControl>().FirstOrDefault())?.Path;
    }

    protected override void OnInitialized()
    {
        base.OnInitialized();

        _grip = CreateGrip();
        Children.Insert(0, _grip);

        _overflow = new Button
        {
            Classes = { "tb", "overflow" },
            Content = new Path { Classes = { "overflow" }, Data = Geometry.Parse("M2,7h2v2H2z M7,7h2v2H7z M12,7h2v2h-2z"), Width = 16, Height = 16 }
        };
        ToolTip.SetTip(_overflow, $"{Title} Toolbar Options");
        _overflow.Click += (_, _) => OpenOptionsMenu();
        Children.Add(_overflow);

        ApplyLayout();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ToolbarLayout.Changed += ApplyLayout;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        ToolbarLayout.Changed -= ApplyLayout;
    }

    private void OpenOptionsMenu()
    {
        var addRemove = new MenuItem { Header = "_Add or Remove Buttons" };

        foreach (var button in CommandButtons)
        {
            var name = NameOf(button);
            var item = new MenuItem { StaysOpenOnClick = true };
            SetCheckedHeader(item, name, IconOf(button), ToolbarLayout.IsButtonVisible(Title, name));
            if (GestureOf(button) is { } gesture)
            {
                item.InputGesture = KeyGesture.Parse(gesture);
            }

            item.Click += (_, _) =>
            {
                var visible = !ToolbarLayout.IsButtonVisible(Title, name);
                ToolbarLayout.SetButtonVisible(Title, name, visible);
                SetCheckedHeader(item, name, IconOf(button), visible);
            };
            addRemove.Items.Add(item);
        }

        // The headers draw their own check and icon columns (SetCheckedHeader), so the line starts
        // under the icons: the text's 8 px, the 16 px check and its 8 px gap. Set here, it outranks
        // the menu separators' style.
        addRemove.Items.Add(new Separator { Margin = new Thickness(32, 4, 7, 4) });

        var reset = new MenuItem();
        SetCheckedHeader(reset, "Reset Toolbar", null, false);
        reset.Click += (_, _) => ToolbarLayout.ResetToolbar(Title);
        addRemove.Items.Add(reset);

        var customize = new MenuItem();
        SetCheckedHeader(customize, "Customize...", null, false);
        customize.Click += (_, _) => ToolbarLayout.RequestCustomize();
        addRemove.Items.Add(customize);

        var menu = new ContextMenu
        {
            Placement = PlacementMode.BottomEdgeAlignedLeft,
            ItemsSource = new object[] { addRemove }
        };
        menu.Closed += (_, _) => _overflow.ContextMenu = null;
        _overflow.ContextMenu = menu;
        menu.Open(_overflow);
    }

    /// <summary>
    /// The item's header with a check column and an icon column in front of the text, as Visual
    /// Studio's Add or Remove Buttons list shows them. Items without a check or icon keep the columns
    /// empty, so every text starts at the same place.
    /// </summary>
    private static void SetCheckedHeader(MenuItem item, string text, string icon, bool isChecked)
    {
        var check = new Path
        {
            Classes = { "check" },
            Data = Geometry.Parse("M2.5,8.5 L6,12 L13.5,4.5"),
            Width = 16,
            Height = 16,
            StrokeThickness = 1.5,
            IsVisible = isChecked
        };

        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        panel.Children.Add(new Panel { Width = 16, Height = 16, Children = { check } });
        panel.Children.Add(icon is null
            ? new Panel { Width = 16, Height = 16 }
            : new SvgControl(IconBase) { Path = icon, Width = 16, Height = 16 });
        panel.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        item.Header = panel;
    }

    // ---- Dragging by the grip: the tool bar moves before or after the tool bar under the pointer. ----

    /// <summary>The strip along the left edge, inside the outline, rounded like the tool bar's corners.</summary>
    private Control CreateGrip()
    {
        var grip = new Border
        {
            Classes = { "grip" },
            Width = 3,
            Margin = new Thickness(0, 0, 4, 0),
            CornerRadius = new CornerRadius(3, 0, 0, 3),
            Cursor = new Cursor(StandardCursorType.SizeAll)
        };
        ToolTip.SetTip(grip, Title);
        grip.PointerPressed += OnGripPressed;
        grip.PointerMoved += OnGripMoved;
        grip.PointerReleased += OnGripReleased;
        grip.PointerCaptureLost += (_, _) => EndDrag();
        return grip;
    }

    private void OnGripPressed(object sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(_grip).Properties.IsLeftButtonPressed || Parent is not Panel)
        {
            return;
        }

        _dragStart = e.GetPosition(this);
        e.Pointer.Capture(_grip);
        e.Handled = true;
    }

    private void OnGripMoved(object sender, PointerEventArgs e)
    {
        if (_dragStart is not { } start || Parent is not Panel tray)
        {
            return;
        }

        var here = e.GetPosition(this);
        if (!_dragging && Math.Abs(here.X - start.X) < DragThreshold && Math.Abs(here.Y - start.Y) < DragThreshold)
        {
            return;
        }

        _dragging = true;

        // The visible tool bar under the pointer (or the last one on its row): this one goes before it
        // when the pointer is on its left half, after it otherwise.
        var point = e.GetPosition(tray);
        var strips = tray.Children.OfType<ToolStrip>().Where(s => s.IsVisible).ToList();
        var target = strips.FirstOrDefault(s => s.Bounds.Contains(point))
            ?? strips.Where(s => point.Y >= s.Bounds.Top && point.Y < s.Bounds.Bottom && point.X >= s.Bounds.Right).LastOrDefault();
        if (target is null || target == this)
        {
            return;
        }

        var children = tray.Children;
        var from = children.IndexOf(this);
        var to = children.IndexOf(target);
        var before = point.X < target.Bounds.Left + target.Bounds.Width / 2 && target.Bounds.Contains(point);
        if (to > from && before)
        {
            to--;
        }
        else if (to < from && !before)
        {
            to++;
        }

        MoveTo(tray, to);
    }

    /// <summary>
    /// Puts this tool bar at <paramref name="index"/> by moving the others around it: moving this one
    /// would take it out of the visual tree and end the drag.
    /// </summary>
    private void MoveTo(Panel tray, int index)
    {
        var children = tray.Children;
        var from = children.IndexOf(this);
        if (index == from || index < 0 || index >= children.Count)
        {
            return;
        }

        for (; from > index; from--)
        {
            children.Move(index, from);
        }

        for (; from < index; from++)
        {
            children.Move(from + 1, from);
        }

        ToolbarLayout.SetOrder(children.OfType<ToolStrip>().Select(s => s.Title));
    }

    private void OnGripReleased(object sender, PointerReleasedEventArgs e)
    {
        e.Pointer.Capture(null);
        EndDrag();
    }

    private void EndDrag()
    {
        _dragStart = null;
        _dragging = false;
    }
}
