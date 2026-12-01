using Avalonia;
using Avalonia.Controls;

namespace KeyvalusStudio.App.Views;

/// <summary>The dock target shown over the document area while a floating document is dragged.</summary>
public partial class DockGuideWindow : Window
{
    public DockGuideWindow()
    {
        InitializeComponent();
    }

    /// <summary>Covers <paramref name="area"/>: its top-left in screen pixels and its size in device-independent pixels.</summary>
    public void Cover(PixelPoint topLeft, Size size)
    {
        Position = topLeft;
        Width = size.Width;
        Height = size.Height;
    }

    /// <summary>
    /// The cursor (screen pixels) is on the center target. The target is measured in screen pixels too,
    /// with a few pixels of slack so a drop on its edge still counts.
    /// </summary>
    public bool IsOverTarget(PixelPoint cursor)
    {
        if (!IsVisible || Target.Bounds.Width <= 0)
        {
            return false;
        }

        const double slack = 6;
        var topLeft = Target.PointToScreen(new Point(-slack, -slack));
        var bottomRight = Target.PointToScreen(new Point(Target.Bounds.Width + slack, Target.Bounds.Height + slack));

        return cursor.X >= topLeft.X && cursor.X <= bottomRight.X && cursor.Y >= topLeft.Y && cursor.Y <= bottomRight.Y;
    }

    /// <summary>Highlights the target and tints the area while a drop would dock the document.</summary>
    public void SetHot(bool hot)
    {
        Preview.IsVisible = hot;
        Target.Classes.Set("hot", hot);
    }
}
