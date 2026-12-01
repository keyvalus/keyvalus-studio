namespace KeyvalusStudio.Core.Models;

/// <summary>A channel that has subscribers on the server (PUBSUB CHANNELS / NUMSUB).</summary>
public sealed class PubSubChannelModel
{
    public string Name { get; init; }

    public long Subscribers { get; init; }
}
