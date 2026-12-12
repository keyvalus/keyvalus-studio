using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SvgIcon = Avalonia.Svg.Skia.Svg;

namespace RemlexonStudio.App.Utils;

/// <summary>
/// Centers what a button actually draws. A button's [icon][caption] content is centered as a box,
/// but most icons leave blank columns inside their 16 px square (Execute's triangle starts 5 px in)
/// and letters leave a little room after them, so the drawing sat right of center: Publish had 23 px
/// on its left and 19 on its right. Once such a button is laid out, its content is drawn off-screen,
/// the first and last drawn columns are found, and the content moves by half the difference.
/// </summary>
public static class ButtonContentCentering
{
    private static bool _attached;

    public static void Attach()
    {
        if (_attached)
        {
            return;
        }

        _attached = true;
        Control.LoadedEvent.AddClassHandler<SvgIcon>(OnIconLoaded);
    }

    private static void OnIconLoaded(SvgIcon icon, RoutedEventArgs e)
    {
        // Only an icon that leads a horizontal [icon][caption] row which is a button's content.
        if (icon.GetVisualParent() is not StackPanel { Orientation: Avalonia.Layout.Orientation.Horizontal } row ||
            row.Children.Count < 2 || !ReferenceEquals(row.Children[0], icon) ||
            (row.FindAncestorOfType<Button>() is null && row.FindAncestorOfType<ToggleButton>() is null))
        {
            return;
        }

        // After layout and the first render, once the sizes are final.
        Dispatcher.UIThread.Post(() => Center(row), DispatcherPriority.Background);
    }

    private static void Center(StackPanel row)
    {
        var size = row.Bounds.Size;
        if (!row.IsEffectivelyVisible || size.Width < 1 || size.Height < 1)
        {
            return;
        }

        if (((Control)row.FindAncestorOfType<Button>() ?? row.FindAncestorOfType<ToggleButton>()) is not { } button)
        {
            return;
        }

        var (left, right, offset) = InkColumns(row, size, button);
        if (left < 0)
        {
            return;
        }

        // The gaps between the button's edges and the drawing: the content box itself can sit a pixel
        // off when the spare width is odd, so both are measured from the button.
        var blankLeft = offset + left;
        var blankRight = button.Bounds.Width - 1 - (offset + right);
        var shift = Math.Round((blankLeft - blankRight) / 2.0, MidpointRounding.AwayFromZero);

        row.RenderTransform = shift != 0 ? new TranslateTransform(-shift, 0) : null;
    }

    /// <summary>
    /// The first and last columns the row draws anything in (-1 when it draws nothing), and the row's
    /// left edge within the button, all without the shift a previous pass gave it.
    /// </summary>
    private static (int Left, int Right, double Offset) InkColumns(Visual row, Size size, Visual button)
    {
        var pixelSize = new PixelSize((int)Math.Ceiling(size.Width), (int)Math.Ceiling(size.Height));

        var transform = row.RenderTransform;
        row.RenderTransform = null;

        try
        {
            var offset = row.TranslatePoint(new Point(0, 0), button)?.X ?? 0;

            using var bitmap = new RenderTargetBitmap(pixelSize, new Vector(96, 96));
            bitmap.Render(row);

            var stride = pixelSize.Width * 4;
            var buffer = Marshal.AllocHGlobal(stride * pixelSize.Height);
            try
            {
                bitmap.CopyPixels(new PixelRect(pixelSize), buffer, stride * pixelSize.Height, stride);
                var pixels = new byte[stride * pixelSize.Height];
                Marshal.Copy(buffer, pixels, 0, pixels.Length);

                int left = -1, right = -1;
                
                for (var x = 0; x < pixelSize.Width; x++)
                {
                    for (var y = 0; y < pixelSize.Height; y++)
                    {
                        if (pixels[y * stride + x * 4 + 3] > 60)
                        {
                            if (left < 0)
                            {
                                left = x;
                            }

                            right = x;
                            break;
                        }
                    }
                }

                return (left, right, offset);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        finally
        {
            row.RenderTransform = transform;
        }
    }
}
