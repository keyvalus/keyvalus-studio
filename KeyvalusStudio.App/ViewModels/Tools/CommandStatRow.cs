namespace KeyvalusStudio.App.ViewModels.Tools;

/// <summary>A row of the Command Stats page (INFO commandstats).</summary>
public sealed record CommandStatRow(string Command, long Calls, long UsedSeconds, decimal UsedSecondsPerCall);
