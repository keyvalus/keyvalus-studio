using System.Globalization;

namespace KeyvalusStudio.Core.Models;

/// <summary>
/// A command's latency percentiles in microseconds, from INFO latencystats (Redis 7+):
/// "p50=1.003,p99=3.007,p99.9=10.015".
/// </summary>
public class LatencyPercentiles
{
    public double? P50 { get; }

    public double? P99 { get; }

    public double? P999 { get; }

    public LatencyPercentiles(string value)
    {
        foreach (var part in value.Split(','))
        {
            var pair = part.Split('=');

            if (pair.Length != 2 || !double.TryParse(pair[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var us))
            {
                continue;
            }

            switch (pair[0])
            {
                case "p50": P50 = us; break;
                case "p99": P99 = us; break;
                case "p99.9": P999 = us; break;
            }
        }
    }
}
