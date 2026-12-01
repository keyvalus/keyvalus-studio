namespace KeyvalusStudio.Core.Models;

public sealed class StreamGroupModel
{
    public string Name { get; init; }

    public long Consumers { get; init; }

    /// <summary>Entries delivered to the group's consumers and not yet acknowledged (XACK).</summary>
    public long Pending { get; init; }

    public string LastDeliveredId { get; init; }

    /// <summary>Entries the group has not been delivered yet; null when the server cannot tell (before Redis 7).</summary>
    public long? Lag { get; init; }

    public List<StreamConsumerModel> ConsumerList { get; init; } = [];
}
