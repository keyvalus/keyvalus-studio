using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Styling;
using Avalonia.VisualTree;

namespace KeyvalusStudio.App.Utils;

/// <summary>
/// Linux: windows that extend into the title bar get Avalonia's drawn decorations (Program:
/// X11PlatformOptions.EnableDrawnDecorations): a frame around the window and the title bar inside it.
/// The content still starts at the window's corner, so the menu row sat above the drawn caption
/// buttons. This pads the content by the frame Avalonia reports (none when maximized), so the app's own
/// title row lines up with the drawn title bar, as on Windows. It also turns off the drawn
/// shadow (an opaque window painted its 8 px as a wide band), and the 1 px frame takes the app's
/// WindowBorder color here.
/// </summary>
public static class DrawnDecorations
{
    private const string FrameName = "KeyvalusFrame";

    /// <summary>The part of the window's top margin that the app's own title row fills.</summary>
    private static readonly AttachedProperty<double> TitleBarHeightProperty =
        AvaloniaProperty.RegisterAttached<Window, double>("TitleBarHeight", typeof(DrawnDecorations));

    /// <summary>
    /// Fluent's decorations without the drawn shadow: the window is opaque, so its 8 px showed as a
    /// wide band around every window. Only the 1 px frame stays. (App styles don't reach the
    /// decorations: they live above the window, in its TopLevelHost.)
    /// </summary>
    private static ControlTheme NoShadowTheme => field ??= new ControlTheme(typeof(WindowDrawnDecorations))
    {
        BasedOn = Application.Current?.FindResource(typeof(WindowDrawnDecorations)) as ControlTheme,
        Setters = { new Setter(WindowDrawnDecorations.DefaultShadowThicknessProperty, new Thickness(0)) },
    };

    /// <param name="window"></param>
    /// <param name="titleBarHeight">The window's ExtendClientAreaTitleBarHeightHint: the part of the
    /// top margin that the app's own title row fills.</param>
    public static void FitContent(Window window, double titleBarHeight)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        window.SetValue(TitleBarHeightProperty, titleBarHeight);
        window.PropertyChanged += OnWindowPropertyChanged;
        window.WindowDecorationsTheme = NoShadowTheme;
        window.Opened += OnWindowOpened;
        UpdatePadding(window);
    }

    private static void OnWindowPropertyChanged(object sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Window.WindowDecorationMarginProperty)
        {
            UpdatePadding((Window)sender);
        }
    }

    private static void OnWindowOpened(object sender, EventArgs e)
    {
        ColorFrame((Window)sender);
    }

    private static void UpdatePadding(Window window)
    {
        var m = window.WindowDecorationMargin;
        window.Padding = new Thickness(m.Left, Math.Max(0, m.Top - window.GetValue(TitleBarHeightProperty)), m.Right, m.Bottom);
    }

    /// <summary>
    /// Fluent draws the frame in the layer under the window, where the window's opaque background
    /// covers it. This draws it again in the layer above (with the caption buttons), on the window's
    /// padding, in the app's WindowBorder color; it follows the frame's thickness (none when maximized).
    /// </summary>
    private static void ColorFrame(Window window)
    {
        Visual root = window;
        while (root.GetVisualParent() is { } parent)
        {
            root = parent;
        }

        var overlay = root.GetVisualDescendants().OfType<Panel>().FirstOrDefault(p => p.Name == "PART_OverlayWrapper");
        if (overlay?.TemplatedParent is not WindowDrawnDecorations decorations || overlay.Children.Any(c => c.Name == FrameName))
        {
            return;
        }

        var frame = new Border { Name = FrameName, IsHitTestVisible = false };
        frame.Bind(Border.BorderBrushProperty, window.GetResourceObservable("WindowBorder"));
        frame.Bind(Border.BorderThicknessProperty, decorations.GetObservable(WindowDrawnDecorations.FrameThicknessProperty));
        overlay.Children.Insert(0, frame);
    }
}
