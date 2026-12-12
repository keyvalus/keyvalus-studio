using Avalonia.Media;

namespace RemlexonStudio.App.ViewModels.Tools;

/// <summary>A bar in the Monitor's Top commands: calls per second over the last minute.</summary>
public sealed class CommandRateRow(string name, double rate, double ratio, string latency, IBrush brush)
{
    public string Name { get; } = name;

    /// <summary>"70.2/s".</summary>
    public string Rate { get; } = rate.ToString(rate >= 100 ? "N0" : "0.0", System.Globalization.CultureInfo.CurrentCulture) + "/s";

    /// <summary>0–1: this command's rate against the busiest one's (the bar's length).</summary>
    public double Ratio { get; } = ratio;

    /// <summary>"0.95 µs/call", the server's average.</summary>
    public string Latency { get; } = latency;

    public IBrush Brush { get; } = brush;
}
