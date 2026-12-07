using Avalonia.Media;

namespace KeyvalusStudio.App.ViewModels.Tools;

/// <summary>A chip in a Monitor chart's header: a series name in its line's color.</summary>
public sealed class LegendItem(string name, string color)
{
    public string Name { get; } = name;

    public string Color { get; } = color;

    public IBrush Brush { get; } = new SolidColorBrush(Avalonia.Media.Color.Parse(color));
}
