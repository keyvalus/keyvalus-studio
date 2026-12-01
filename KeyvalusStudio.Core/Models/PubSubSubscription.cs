using StackExchange.Redis;

namespace KeyvalusStudio.Core.Models;

/// <summary>
/// One SUBSCRIBE or PSUBSCRIBE made by the Pub/Sub window. Messages are delivered in order, one at a
/// time, on a background thread.
/// </summary>
public sealed class PubSubSubscription
{
    private readonly ChannelMessageQueue _queue;
    private long _received;
    private int _closed;

    internal PubSubSubscription(string name, bool isPattern, ChannelMessageQueue queue, Action<PubSubMessage> onMessage)
    {
        Name = name;
        IsPattern = isPattern;
        _queue = queue;

        queue.OnMessage(m =>
        {
            Interlocked.Increment(ref _received);

            onMessage(new PubSubMessage(DateTime.Now, m.Channel.ToString(), isPattern ? name : null, m.Message));
        });
    }

    public string Name { get; }

    public bool IsPattern { get; }

    public string Kind => IsPattern ? "Pattern" : "Channel";

    /// <summary>How many messages arrived on this subscription.</summary>
    public long Received => Interlocked.Read(ref _received);

    public bool IsClosed => Volatile.Read(ref _closed) == 1;

    /// <summary>Stops the subscription; other subscribers of the same channel keep theirs.</summary>
    public async Task UnsubscribeAsync()
    {
        if (Interlocked.Exchange(ref _closed, 1) == 1)
        {
            return;
        }

        try
        {
            await _queue.UnsubscribeAsync();
        }
        catch (RedisException)
        {
            // The connection is gone, and the subscription with it.
        }
    }
}
