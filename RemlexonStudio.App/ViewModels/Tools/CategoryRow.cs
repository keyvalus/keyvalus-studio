using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace RemlexonStudio.App.ViewModels.Tools;

/// <summary>A category row: name, shape, color (as #RRGGBB).</summary>
public sealed partial class CategoryRow : ObservableObject
{
    [ObservableProperty] private string _name = "Default";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Brush))]
    private string _color = "#00FFFF";

    /// <summary>
    /// The CategoryShape index. A combo writes -1 while it has no selection (as the grid's cells are
    /// built); that is not a choice, so it's ignored rather than saved.
    /// </summary>
    public int Shape
    {
        get;
        set => SetProperty(ref field, value >= 0 ? value : field);
    }

    public Guid Id { get; init; } = Guid.NewGuid();

    public IBrush Brush => Avalonia.Media.Color.TryParse(Color, out var c) ? new SolidColorBrush(c) : Brushes.Transparent;

    /// <summary>A stored shape outside CategoryShape (older settings saved -1) reads as the first, Rectangle.</summary>
    public static int ValidShape(int shape)
    {
        return shape is >= 0 and <= 3 ? shape : 0;
    }
}
