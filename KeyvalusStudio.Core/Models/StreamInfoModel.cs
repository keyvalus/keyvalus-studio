namespace KeyvalusStudio.Core.Models;

/// <summary>A stream's summary and consumer groups, from XINFO STREAM / GROUPS / CONSUMERS.</summary>
public sealed class StreamInfoModel
{
    public long Length { get; init; }

    public string FirstEntryId { get; init; }

    public string LastEntryId { get; init; }

    /// <summary>The last ID the stream generated, which can be past <see cref="LastEntryId"/> after deletes.</summary>
    public string LastGeneratedId { get; init; }

    public List<StreamGroupModel> Groups { get; init; } = [];
}
