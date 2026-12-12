using RemlexonStudio.Core.Models;
using StackExchange.Redis;

namespace RemlexonStudio.Core.Redis;

/// <summary>Pub/Sub: subscribing, publishing and listing channels.</summary>
public partial class RedisCommunicator
{
    public Task<PubSubSubscription> Subscribe(string connectionId, string channel, bool isPattern, Action<PubSubMessage> onMessage)
    {
        ArgumentException.ThrowIfNullOrEmpty(channel);

        return Logged(connectionId, null, isPattern ? "PSUBSCRIBE" : "SUBSCRIBE", channel, async () =>
        {
            var subscriber = _connections[connectionId].GetConnection().GetSubscriber();
            var redisChannel = isPattern ? RedisChannel.Pattern(channel) : RedisChannel.Literal(channel);

            // A queue rather than a handler: its messages are delivered one at a time, in order.
            var queue = await subscriber.SubscribeAsync(redisChannel);

            return new PubSubSubscription(channel, isPattern, queue, onMessage);
        });
    }

    public Task Unsubscribe(string connectionId, PubSubSubscription subscription)
    {
        return Logged(connectionId, null, subscription.IsPattern ? "PUNSUBSCRIBE" : "UNSUBSCRIBE", subscription.Name,
            subscription.UnsubscribeAsync);
    }

    /// <summary>
    /// Blocked on read-only connections like any other change: a message can make the services
    /// listening on the channel act on it.
    /// </summary>
    public Task<long> Publish(string connectionId, string channel, string message)
    {
        ArgumentException.ThrowIfNullOrEmpty(channel);

        EnsureWritable(connectionId, "PUBLISH", target: channel);

        return Logged(connectionId, null, "PUBLISH", channel,
            () => _connections[connectionId].GetConnection().GetSubscriber().PublishAsync(RedisChannel.Literal(channel), message ?? ""),
            received => $"Received by {Count(received, "client")}");
    }

    /// <summary>
    /// The channels with subscribers and their subscriber counts. On a cluster a client subscribes on one node,
    /// so every node is asked and the counts added up.
    /// </summary>
    public async Task<IReadOnlyList<PubSubChannelModel>> GetPubSubChannels(string connectionId, string pattern = null)
    {
        var subscribers = new Dictionary<string, long>(StringComparer.Ordinal);

        foreach (var server in _connections[connectionId].GetNodes())
        {
            var reply = string.IsNullOrEmpty(pattern)
                ? await server.ExecuteAsync("PUBSUB", "CHANNELS")
                : await server.ExecuteAsync("PUBSUB", "CHANNELS", pattern);

            var names = ((RedisResult[])reply ?? []).Select(r => (string)r).ToList();

            foreach (var chunk in names.Chunk(500))
            {
                object[] args = ["NUMSUB", .. chunk];

                var counts = (RedisResult[])await server.ExecuteAsync("PUBSUB", args) ?? [];

                // A flat list of name, count pairs, in the order asked.
                for (var i = 0; i + 1 < counts.Length; i += 2)
                {
                    var name = (string)counts[i];
                    subscribers[name] = subscribers.GetValueOrDefault(name) + (long)counts[i + 1];
                }
            }
        }

        return subscribers
            .OrderBy(c => c.Key, StringComparer.Ordinal)
            .Select(c => new PubSubChannelModel { Name = c.Key, Subscribers = c.Value })
            .ToList();
    }

    /// <summary>PUBSUB NUMPAT; on a cluster added up over the nodes.</summary>
    public async Task<long> GetPubSubPatternCount(string connectionId)
    {
        long count = 0;

        foreach (var server in _connections[connectionId].GetNodes())
        {
            count += (long)await server.ExecuteAsync("PUBSUB", "NUMPAT");
        }

        return count;
    }
}
