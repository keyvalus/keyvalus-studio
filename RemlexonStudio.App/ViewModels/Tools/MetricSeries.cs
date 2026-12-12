using System.Globalization;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace RemlexonStudio.App.ViewModels.Tools;

/// <summary>
/// One of the Monitor's tiles: the latest value large, min / avg / max over the last minute, and a
/// short bar history in the metric's own color. The full minute also feeds the big charts.
/// </summary>
public sealed partial class MetricSeries(string title, string format, string color) : ObservableObject
{
    [ObservableProperty] private string _current = "–";

    /// <summary>"12–80, avg 30": min, max and average over the values kept.</summary>
    [ObservableProperty] private string _summary = "";

    /// <summary>A line under the summary, set by the view model (e.g. the memory peak).</summary>
    [ObservableProperty] private string _note = "";

    /// <summary>How many of the newest values the tile's bars show.</summary>
    public const int Length = 30;

    public string Title { get; } = title;

    /// <summary>The metric's color (hex), shared by its tile and its line in the charts.</summary>
    public string Color { get; } = color;

    public IBrush Brush { get; } = new SolidColorBrush(Avalonia.Media.Color.Parse(color));

    /// <summary>The last minute (<see cref="MonitorViewModel.HistoryLength"/> samples).</summary>
    public List<double> Values { get; } = [];

    /// <summary>Overrides the formatted value (e.g. "1.2G" for memory); null formats the number.</summary>
    public void Add(double value, string text = null)
    {
        Values.Add(value);

        if (Values.Count > MonitorViewModel.HistoryLength)
        {
            Values.RemoveAt(0);
        }

        Current = text ?? Format(value);
        Summary = $"{Format(Values.Min())}–{Format(Values.Max())}, avg {Format(Values.Average())}";
    }

    private string Format(double value)
    {
        return value.ToString(format, CultureInfo.CurrentCulture);
    }
}
