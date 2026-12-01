namespace KeyvalusStudio.App.ViewModels.Dialogs;

/// <summary>Checks stream entry IDs: "milliseconds" or "milliseconds-sequence".</summary>
public static class StreamIds
{
    public static bool IsValid(string id)
    {
        var dash = id.IndexOf('-');

        return dash < 0
            ? ulong.TryParse(id, out _)
            : dash > 0 && ulong.TryParse(id[..dash], out _) && ulong.TryParse(id[(dash + 1)..], out _);
    }
}
