using Avalonia.Media;

namespace KeyvalusStudio.App.ViewModels.Tools;

/// <summary>A card at the top of Server Statistics: a counter large, a line of detail, an accent color.</summary>
public sealed class StatCard(string title, string value, string note, string color)
{
    public string Title { get; } = title;

    public string Value { get; } = value;

    public string Note { get; } = note;

    public IBrush Brush { get; } = new SolidColorBrush(Color.Parse(color));
}
