namespace RemlexonStudio.Core.Models;

public sealed class StreamConsumerModel
{
    public string Name { get; init; }

    public long Pending { get; init; }

    /// <summary>Time since the consumer last read or claimed an entry.</summary>
    public TimeSpan Idle { get; init; }
}
