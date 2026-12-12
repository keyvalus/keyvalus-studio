using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace RemlexonStudio.App.Utils;

/// <summary>
/// Clips a bordered control's content to the inside of its rounded border. <c>ClipToBounds</c> clips
/// to the outer edge, so the content (a caption, a tree, a grid's header) still paints over the line
/// where the corners curve, and they look open. With this set, the content is clipped to the border's
/// inner edge (each corner's radius less the border's thickness).
/// On a <see cref="Border"/> it clips the border's child; on a templated control (TreeView, ListBox,
/// DataGrid), the child of the Border at the root of its template, which draws the control's border.
/// </summary>
public static class InnerClip
{
    /// <summary>The frames already followed, so each is hooked once.</summary>
    private static readonly ConditionalWeakTable<Border, Follower> Hooked = new();

    public static readonly AttachedProperty<bool> IsEnabledProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("IsEnabled", typeof(InnerClip));

    static InnerClip()
    {
        IsEnabledProperty.Changed.AddClassHandler<Control>(OnIsEnabledChanged);
    }

    public static bool GetIsEnabled(Control control)
    {
        return control.GetValue(IsEnabledProperty);
    }

    public static void SetIsEnabled(Control control, bool value)
    {
        control.SetValue(IsEnabledProperty, value);
    }

    private static void OnIsEnabledChanged(Control control, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.NewValue is not true)
        {
            return;
        }

        switch (control)
        {
            case Border border:
                Follow(border);
                break;
            case TemplatedControl templated:
                templated.TemplateApplied += OnTemplateApplied;
                FollowTemplateRoot(templated);
                break;
        }
    }

    private static void OnTemplateApplied(object sender, TemplateAppliedEventArgs e)
    {
        FollowTemplateRoot((TemplatedControl)sender);
    }

    private static void FollowTemplateRoot(TemplatedControl control)
    {
        if (control.GetVisualChildren().OfType<Border>().FirstOrDefault() is { } frame)
        {
            Follow(frame);
        }
    }

    /// <summary>Clips the frame's child now and whenever the frame or its child moves, resizes or changes.</summary>
    private static void Follow(Border frame)
    {
        if (!Hooked.TryGetValue(frame, out _))
        {
            Hooked.Add(frame, new Follower(frame));
        }

        Update(frame);
    }

    private static void Update(Border frame)
    {
        if (frame.Child is not { } child)
        {
            return;
        }

        var thickness = frame.BorderThickness;
        var radius = frame.CornerRadius;

        // The border's inside, in the child's coordinates
        var inner = new Rect(frame.Bounds.Size).Deflate(thickness).Translate(-(Vector)child.Bounds.Position);

        if (inner.Width <= 0 || inner.Height <= 0)
        {
            child.Clip = null;
            return;
        }

        var max = Math.Min(inner.Width, inner.Height) / 2;

        child.Clip = RoundedRect(inner, new CornerRadius(
            Inner(radius.TopLeft, thickness.Left, thickness.Top, max),
            Inner(radius.TopRight, thickness.Right, thickness.Top, max),
            Inner(radius.BottomRight, thickness.Right, thickness.Bottom, max),
            Inner(radius.BottomLeft, thickness.Left, thickness.Bottom, max)));
    }

    private static double Inner(double outer, double side1, double side2, double max)
    {
        return Math.Clamp(outer - Math.Max(side1, side2), 0, max);
    }

    private static Geometry RoundedRect(Rect r, CornerRadius c)
    {
        var geometry = new StreamGeometry();

        using var context = geometry.Open();

        context.BeginFigure(new Point(r.Left + c.TopLeft, r.Top), true);
        context.LineTo(new Point(r.Right - c.TopRight, r.Top));
        Corner(context, new Point(r.Right, r.Top + c.TopRight), c.TopRight);
        context.LineTo(new Point(r.Right, r.Bottom - c.BottomRight));
        Corner(context, new Point(r.Right - c.BottomRight, r.Bottom), c.BottomRight);
        context.LineTo(new Point(r.Left + c.BottomLeft, r.Bottom));
        Corner(context, new Point(r.Left, r.Bottom - c.BottomLeft), c.BottomLeft);
        context.LineTo(new Point(r.Left, r.Top + c.TopLeft));
        Corner(context, new Point(r.Left + c.TopLeft, r.Top), c.TopLeft);
        context.EndFigure(true);

        return geometry;
    }

    private static void Corner(StreamGeometryContext context, Point to, double radius)
    {
        if (radius > 0)
        {
            context.ArcTo(to, new Size(radius, radius), 0, false, SweepDirection.Clockwise);
        }
    }

    /// <summary>Follows one frame and its current child, and clips the child again when either changes.</summary>
    private sealed class Follower
    {
        private readonly Border _frame;
        private Control _child;

        public Follower(Border frame)
        {
            _frame = frame;
            frame.PropertyChanged += OnFrameChanged;
            FollowChild();
        }

        private void OnFrameChanged(object sender, AvaloniaPropertyChangedEventArgs e)
        {
            if (e.Property == Decorator.ChildProperty)
            {
                FollowChild();
            }

            if (e.Property == Visual.BoundsProperty || e.Property == Border.CornerRadiusProperty ||
                e.Property == Border.BorderThicknessProperty || e.Property == Decorator.ChildProperty)
            {
                Update(_frame);
            }
        }

        private void OnChildChanged(object sender, AvaloniaPropertyChangedEventArgs e)
        {
            if (e.Property == Visual.BoundsProperty)
            {
                Update(_frame);
            }
        }

        private void FollowChild()
        {
            if (_child == _frame.Child)
            {
                return;
            }

            if (_child is not null)
            {
                _child.PropertyChanged -= OnChildChanged;
            }

            _child = _frame.Child;

            if (_child is not null)
            {
                _child.PropertyChanged += OnChildChanged;
            }
        }
    }
}
