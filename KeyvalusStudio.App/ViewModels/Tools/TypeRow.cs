using KeyvalusStudio.Core.Models;

namespace KeyvalusStudio.App.ViewModels.Tools;

/// <summary>A row of By Type.</summary>
public sealed record TypeRow(string Type, long Bytes, int Share, long Keys, long AverageBytes, long NoTtlKeys)
{
    public string Memory => MemoryReport.FormatBytes(Bytes);

    public string Average => MemoryReport.FormatBytes(AverageBytes);
}
