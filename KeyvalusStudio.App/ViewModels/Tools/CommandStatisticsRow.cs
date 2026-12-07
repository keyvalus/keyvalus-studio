namespace KeyvalusStudio.App.ViewModels.Tools;

/// <summary>
/// A command in Server Statistics (and Info's Command Stats): INFO commandstats, with INFO latencystats'
/// percentiles on Redis 7+. Numbers stay numbers so the grid sorts them; the columns format them.
/// </summary>
/// <param name="Share">% of all calls, 0–100.</param>
/// <param name="TotalMs">Total time spent running it, ms (INFO gives µs).</param>
/// <param name="PerCallUs">Average time per call, µs.</param>
/// <param name="Rejected">Redis 6.2+, else null; likewise <paramref name="Failed"/>.</param>
/// <param name="P50">µs, Redis 7+, else null; likewise the other percentiles.</param>
public sealed record CommandStatisticsRow(
    string Command,
    long Calls,
    double Share,
    double TotalMs,
    double PerCallUs,
    long? Rejected,
    long? Failed,
    double? P50,
    double? P99,
    double? P999);
