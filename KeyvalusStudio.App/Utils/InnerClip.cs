using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace KeyvalusStudio.App.Utils;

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
    public static readonly AttachedProperty<bool> IsEnabledProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("IsEnabled", typeof(InnerClip));

    /// <summary>The frames already followed, so each is hooked once.</summary>
    private static readonly ConditionalWeakTable<Border, object> Hooked = new();

    static InnerClip()
    {
        IsEnabledProperty.Changed.AddClassHandler<Control>((control, e) =>
        {
            if (e.NewValue is not true)
            {
                return;
            }

            if (control is Border border)
            {
                Follow(border);
            }
            else if (control is TemplatedControl templated)
            {
                templated.TemplateApplied += (_, _) => FollowTemplateRoot(templated);
                FollowTemplateRoot(templated);
            }
        });
    }

    public static bool GetIsEnabled(Control control) => control.GetValue(IsEnabledProperty);

    public static void SetIsEnabled(Control control, bool value) => control.SetValue(IsEnabledProperty, value);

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
        if (Hooked.TryGetValue(frame, out _))
        {
            Update(frame);
            return;
        }

        Hooked.Add(frame, null);
        Control followedChild = null;

        void OnChildChanged(object sender, AvaloniaPropertyChangedEventArgs e)
        {
            if (e.Property == Visual.BoundsProperty)
            {
                Update(frame);
            }
        }

        void FollowChild()
        {
            if (followedChild == frame.Child)
            {
                return;
            }

            if (followedChild is not null)
            {
                followedChild.PropertyChanged -= OnChildChanged;
            }

            followedChild = frame.Child;

            if (followedChild is not null)
            {
                followedChild.PropertyChanged += OnChildChanged;
            }
        }

        frame.PropertyChanged += (_, e) =>
        {
            if (e.Property == Decorator.ChildProperty)
            {
                FollowChild();
            }

            if (e.Property == Visual.BoundsProperty || e.Property == Border.CornerRadiusProperty ||
                e.Property == Border.BorderThicknessProperty || e.Property == Decorator.ChildProperty)
            {
                Update(frame);
            }
        };

        FollowChild();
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
        double Inner(double outer, double side1, double side2) => Math.Clamp(outer - Math.Max(side1, side2), 0, max);

        child.Clip = RoundedRect(inner, new CornerRadius(
            Inner(radius.TopLeft, thickness.Left, thickness.Top),
            Inner(radius.TopRight, thickness.Right, thickness.Top),
            Inner(radius.BottomRight, thickness.Right, thickness.Bottom),
            Inner(radius.BottomLeft, thickness.Left, thickness.Bottom)));
    }

    private static Geometry RoundedRect(Rect r, CornerRadius c)
    {
        var geometry = new StreamGeometry();

        using (var context = geometry.Open())
        {
            void Corner(Point to, double radius)
            {
                if (radius > 0)
                {
                    context.ArcTo(to, new Size(radius, radius), 0, false, SweepDirection.Clockwise);
                }
            }

            context.BeginFigure(new Point(r.Left + c.TopLeft, r.Top), true);
            context.LineTo(new Point(r.Right - c.TopRight, r.Top));
            Corner(new Point(r.Right, r.Top + c.TopRight), c.TopRight);
            context.LineTo(new Point(r.Right, r.Bottom - c.BottomRight));
            Corner(new Point(r.Right - c.BottomRight, r.Bottom), c.BottomRight);
            context.LineTo(new Point(r.Left + c.BottomLeft, r.Bottom));
            Corner(new Point(r.Left, r.Bottom - c.BottomLeft), c.BottomLeft);
            context.LineTo(new Point(r.Left, r.Top + c.TopLeft));
            Corner(new Point(r.Left + c.TopLeft, r.Top), c.TopLeft);
            context.EndFigure(true);
        }

        return geometry;
    }
}
