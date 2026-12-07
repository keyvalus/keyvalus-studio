using KeyvalusStudio.Core.Models;

namespace KeyvalusStudio.App.ViewModels.Tools;

/// <summary>A row of Biggest Keys; the byte count stays a number for sorting.</summary>
public sealed record TopKeyRow(KeyMemoryInfo Info)
{
    public string Key => Info.Key;

    public string Type => Info.Type.ToString();

    public long Bytes => Info.Bytes;

    public string Memory => MemoryReport.FormatBytes(Info.Bytes);

    public long? Length => Info.Length;

    public long TtlSeconds => Info.Ttl is { } t ? (long)t.TotalSeconds : long.MaxValue;

    public string Ttl => Info.Ttl switch
    {
        { TotalDays: >= 1 } t => $"{(int)t.TotalDays}d {t:hh\\:mm\\:ss}",
        { } t => t.ToString(@"hh\:mm\:ss"),
        _ => "No TTL"
    };
}
