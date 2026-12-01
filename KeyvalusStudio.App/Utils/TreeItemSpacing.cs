using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;

namespace KeyvalusStudio.App.Utils;

/// <summary>
/// Trees (Server Explorer, Memory Analyzer, Options): the expand arrow sits 12 px in (clear of the selection bar) and 8 px before the
/// node's icon. Fluent puts 12 px on both sides of the arrow and reads that
/// margin as a static resource from its own theme, so neither an app resource nor a style (template
/// values outrank styles) can change it; the margin is set on each item's arrow once its template is
/// applied. The 20 px per level is the TreeViewItemIndent resource in Themes/Colors.axaml.
/// </summary>
public static class TreeItemSpacing
{
    private static readonly Thickness ArrowMargin = new(12, 0, 6, 0);
    private static bool _attached;

    public static void Attach()
    {
        if (_attached)
        {
            return;
        }

        _attached = true;
        TemplatedControl.TemplateAppliedEvent.AddClassHandler<TreeViewItem>((item, e) =>
        {
            if (e.NameScope.Find<Control>("PART_ExpandCollapseChevronContainer") is { } arrow)
            {
                arrow.Margin = ArrowMargin;
            }

            AddSelectionPill(item, e.NameScope.Find<Border>("PART_LayoutRoot"));
        });
    }

    /// <summary>
    /// The selected row shows a short accent bar at its left edge, at every depth (as the combo drop-down
    /// rows do). Fluent's template has no place for it, so the row's content is wrapped in a panel with the bar.
    /// </summary>
    private static void AddSelectionPill(TreeViewItem item, Border row)
    {
        if (row?.Child is not { } content || content.Name == "SelectionPillHost")
        {
            return;
        }

        var pill = new Border
        {
            Name = "SelectionPill",
            Width = 3,
            Height = 14,
            CornerRadius = new CornerRadius(1.5),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(1, 0, 0, 0),
            IsHitTestVisible = false,
        };
        pill.Bind(Border.BackgroundProperty, pill.GetResourceObservable("AccentBrush"));
        pill.Bind(Visual.IsVisibleProperty, item.GetObservable(TreeViewItem.IsSelectedProperty));

        row.Child = null;
        var host = new Panel { Name = "SelectionPillHost" };
        host.Children.Add(content);
        host.Children.Add(pill);
        row.Child = host;
    }
}
