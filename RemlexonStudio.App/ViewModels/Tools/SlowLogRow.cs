namespace RemlexonStudio.App.ViewModels.Tools;

/// <summary>A slow log entry as shown: the time formatted, the duration with three decimals, and on a cluster its node.</summary>
public sealed record SlowLogRow(long Id, string Time, double DurationMs, string Command, string Client, string ClientName, string Node = null)
{
    public string Duration => DurationMs.ToString("N3");
}
