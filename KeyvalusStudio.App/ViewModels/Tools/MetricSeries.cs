using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace KeyvalusStudio.App.ViewModels.Tools;

/// <summary>One of the small charts on the right: the latest value large, a short history below.</summary>
public sealed partial class MetricSeries(string title, string format) : ObservableObject
{
    /// <summary>The last 10 values are kept for these charts.</summary>
    public const int Length = 10;

    public string Title { get; } = title;

    public List<double> Values { get; } = [];

    [ObservableProperty] private string _current = "-";

    public void Add(double value)
    {
        Values.Add(value);

        if (Values.Count > Length)
        {
            Values.RemoveAt(0);
        }

        Current = value.ToString(format, CultureInfo.CurrentCulture);
    }
}
