namespace KeyvalusStudio.Core.Models;

/// <summary>An entry delivered to a consumer and not acknowledged yet (XPENDING).</summary>
public sealed class StreamPendingModel
{
    public string Id { get; init; }

    public string Consumer { get; init; }

    /// <summary>Time since the entry was last delivered.</summary>
    public TimeSpan Idle { get; init; }

    /// <summary>How many times the entry has been delivered.</summary>
    public long Deliveries { get; init; }
}
