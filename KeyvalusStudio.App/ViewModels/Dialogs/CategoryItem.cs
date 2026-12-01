using Avalonia.Media;

namespace KeyvalusStudio.App.ViewModels.Dialogs;

/// <summary>A category in the Category combo, with its shape and color; the first entry (Guid.Empty) is "none".</summary>
public sealed record CategoryItem(Guid Id, string Name, Geometry Shape, IBrush Brush)
{
    public bool HasShape => Shape is not null;
}
