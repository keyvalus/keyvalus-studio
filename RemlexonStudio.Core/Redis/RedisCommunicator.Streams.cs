using RemlexonStudio.Core.Models;
using StackExchange.Redis;

namespace RemlexonStudio.Core.Redis;

/// <summary>Streams: entries, trimming, consumer groups and pending entries.</summary>
public partial class RedisCommunicator
{
    /// <summary>The newest entries first (XREVRANGE), up to the same limit as the other collection types.</summary>
    public Task<IReadOnlyList<(string Id, IReadOnlyList<(string Field, string Value)> Fields)>> GetStreamEntries(
        string connectionId, int databaseId, string keyName, CancellationToken ct = default)
    {
        long total = 0;

        return Logged(connectionId, databaseId, "XREVRANGE", keyName, async () =>
        {
            var db = GetDatabase(connectionId, databaseId);

            total = await db.StreamLengthAsync(keyName);

            var entries = await db.StreamRangeAsync(keyName, "-", "+", Constants.LoadValuesLimit, Order.Descending);

            ct.ThrowIfCancellationRequested();

            IReadOnlyList<(string, IReadOnlyList<(string, string)>)> result =
            [
                .. entries
                    .Select(e => ((string)e.Id,
                        (IReadOnlyList<(string, string)>)[.. e.Values.Select(v => ((string)v.Name, (string)v.Value))]))
            ];

            return result;
        }, entries => entries.Count < total
            ? $"OK, newest {entries.Count:N0} of {Count(total, "entry", "entries")} (limit {Constants.LoadValuesLimit:N0})"
            : $"OK, {Count(entries.Count, "entry", "entries")}");
    }

    /// <summary>
    /// XADD. <paramref name="id"/> is "*" (or empty) for a server-generated ID, otherwise an explicit
    /// "ms-seq" (or "ms-*"). Returns the ID the entry got. Also creates the stream when it is new,
    /// which is how the New Key dialog uses it, with an optional TTL.
    /// </summary>
    public async Task<string> AddStreamEntry(string connectionId, int databaseId, string keyName, string id,
        IReadOnlyList<(string Field, string Value)> fields, TimeSpan? ttl = null)
    {
        EnsureWritable(connectionId, "XADD", databaseId, keyName);

        RedisValue? messageId = null;

        if (!string.IsNullOrWhiteSpace(id) && id.Trim() != "*")
        {
            messageId = id.Trim();
        }

        var newId = await Logged(connectionId, databaseId, "XADD", keyName, async () =>
                (string)await GetDatabase(connectionId, databaseId).StreamAddAsync(keyName,
                    [.. fields.Select(f => new NameValueEntry(f.Field, f.Value))], messageId),
            added => $"OK, id {added}");

        if (ttl is not null)
        {
            await SetTtl(connectionId, databaseId, keyName, ttl.Value);
        }

        return newId;
    }

    public Task<bool> DeleteStreamEntry(string connectionId, int databaseId, string keyName, string id)
    {
        EnsureWritable(connectionId, "XDEL", databaseId, keyName);

        return Logged(connectionId, databaseId, "XDEL", $"{keyName} {id}",
            async () => await GetDatabase(connectionId, databaseId).StreamDeleteAsync(keyName, [id]) > 0,
            removed => removed ? "OK" : "Nothing removed: no such entry");
    }

    /// <summary>XINFO STREAM, GROUPS and CONSUMERS: the stream's summary, its groups and their consumers.</summary>
    public async Task<StreamInfoModel> GetStreamInfo(string connectionId, int databaseId, string keyName)
    {
        var db = GetDatabase(connectionId, databaseId);

        var info = await db.StreamInfoAsync(keyName);
        var groups = await db.StreamGroupInfoAsync(keyName);

        var groupModels = new List<StreamGroupModel>(groups.Length);

        foreach (var group in groups)
        {
            var consumers = await db.StreamConsumerInfoAsync(keyName, group.Name);

            groupModels.Add(new StreamGroupModel
            {
                Name = group.Name,
                Consumers = group.ConsumerCount,
                Pending = group.PendingMessageCount,
                LastDeliveredId = group.LastDeliveredId,
                Lag = group.Lag,
                ConsumerList =
                [
                    .. consumers.Select(c => new StreamConsumerModel
                    {
                        Name = c.Name,
                        Pending = c.PendingMessageCount,
                        Idle = TimeSpan.FromMilliseconds(c.IdleTimeInMilliseconds)
                    })
                ]
            });
        }

        return new StreamInfoModel
        {
            Length = info.Length,
            FirstEntryId = info.FirstEntry.IsNull ? null : (string)info.FirstEntry.Id,
            LastEntryId = info.LastEntry.IsNull ? null : (string)info.LastEntry.Id,
            LastGeneratedId = info.LastGeneratedId,
            Groups = groupModels
        };
    }

    /// <summary>
    /// The next page back: up to <paramref name="count"/> entries older than <paramref name="beforeId"/>,
    /// newest first. The range includes <paramref name="beforeId"/> and that entry is dropped, rather
    /// than using an exclusive "(" bound, which servers before Redis 6.2 do not understand.
    /// </summary>
    public Task<IReadOnlyList<(string Id, IReadOnlyList<(string Field, string Value)> Fields)>> GetOlderStreamEntries(
        string connectionId, int databaseId, string keyName, string beforeId, int count = Constants.LoadValuesLimit)
    {
        return Logged(connectionId, databaseId, "XREVRANGE", $"{keyName} {beforeId} -", async () =>
        {
            var entries = await GetDatabase(connectionId, databaseId).StreamRangeAsync(keyName, "-", beforeId, count + 1, Order.Descending);

            IReadOnlyList<(string, IReadOnlyList<(string, string)>)> result =
            [
                .. entries
                    .Where(e => (string)e.Id != beforeId)
                    .Take(count)
                    .Select(e => ((string)e.Id,
                        (IReadOnlyList<(string, string)>)[.. e.Values.Select(v => ((string)v.Name, (string)v.Value))]))
            ];

            return result;
        }, entries => $"OK, {Count(entries.Count, "older entry", "older entries")}");
    }

    public async Task<long> GetStreamLength(string connectionId, int databaseId, string keyName)
    {
        return await GetDatabase(connectionId, databaseId).StreamLengthAsync(keyName);
    }

    /// <summary>
    /// XTRIM: keeps the newest <paramref name="maxLength"/> entries, or (with <paramref name="minId"/>)
    /// drops every entry older than that ID. Approximate ("~") lets Redis trim only whole internal
    /// nodes, which is much cheaper and may leave a few more entries. Returns how many were removed.
    /// </summary>
    public Task<long> TrimStream(string connectionId, int databaseId, string keyName, long? maxLength, string minId, bool approximate)
    {
        if (maxLength is null == string.IsNullOrWhiteSpace(minId))
        {
            throw new ArgumentException("Give either a maximum length or a minimum ID.");
        }

        var strategy = maxLength is not null ? "MAXLEN" : "MINID";
        var threshold = maxLength?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? minId.Trim();

        // Exact is the default, so no "=": that token only exists from Redis 6.2, and servers before
        // it rejected an exact MAXLEN trim as a syntax error. "~" works on every version.
        object[] args = approximate ? [keyName, strategy, "~", threshold] : [keyName, strategy, threshold];

        EnsureWritable(connectionId, "XTRIM", databaseId, keyName);

        return Logged(connectionId, databaseId, "XTRIM", string.Join(" ", args),
            async () => (long)await GetDatabase(connectionId, databaseId).ExecuteAsync("XTRIM", args),
            removed => $"OK, {Count(removed, "entry", "entries")} removed");
    }

    /// <summary>
    /// XGROUP CREATE. <paramref name="startId"/> is where the group starts reading: "$" for only new
    /// entries, "0" for the whole stream, or an entry ID.
    /// </summary>
    public Task<bool> CreateStreamGroup(string connectionId, int databaseId, string keyName, string groupName, string startId)
    {
        EnsureWritable(connectionId, "XGROUP CREATE", databaseId, keyName);

        return Logged(connectionId, databaseId, "XGROUP CREATE", $"{keyName} {groupName} {startId}",
            () => GetDatabase(connectionId, databaseId).StreamCreateConsumerGroupAsync(keyName, groupName, startId, createStream: false),
            created => created ? "OK" : "Not created");
    }

    /// <summary>XGROUP DESTROY: removes the group with its consumers and their pending entries.</summary>
    public Task<bool> DeleteStreamGroup(string connectionId, int databaseId, string keyName, string groupName)
    {
        EnsureWritable(connectionId, "XGROUP DESTROY", databaseId, keyName);

        return Logged(connectionId, databaseId, "XGROUP DESTROY", $"{keyName} {groupName}",
            () => GetDatabase(connectionId, databaseId).StreamDeleteConsumerGroupAsync(keyName, groupName),
            deleted => deleted ? "OK" : "Nothing removed: no such group");
    }

    /// <summary>XGROUP SETID: moves the group's last delivered ID, to re-read ("0") or skip ("$") entries.</summary>
    public Task SetStreamGroupId(string connectionId, int databaseId, string keyName, string groupName, string id)
    {
        EnsureWritable(connectionId, "XGROUP SETID", databaseId, keyName);

        return Logged(connectionId, databaseId, "XGROUP SETID", $"{keyName} {groupName} {id}",
            () => GetDatabase(connectionId, databaseId).ExecuteAsync("XGROUP", "SETID", keyName, groupName, id));
    }

    /// <summary>XGROUP DELCONSUMER. Its pending entries go with it; returns how many.</summary>
    public Task<long> DeleteStreamConsumer(string connectionId, int databaseId, string keyName, string groupName, string consumerName)
    {
        EnsureWritable(connectionId, "XGROUP DELCONSUMER", databaseId, keyName);

        return Logged(connectionId, databaseId, "XGROUP DELCONSUMER", $"{keyName} {groupName} {consumerName}",
            () => GetDatabase(connectionId, databaseId).StreamDeleteConsumerAsync(keyName, groupName, consumerName),
            pending => pending == 0 ? "OK" : $"OK, {Count(pending, "pending entry", "pending entries")} dropped");
    }

    /// <summary>XPENDING with details: the group's unacknowledged entries, oldest first, optionally for one consumer.</summary>
    public Task<IReadOnlyList<StreamPendingModel>> GetStreamPending(string connectionId, int databaseId, string keyName,
        string groupName, string consumerName = null, int count = 1000)
    {
        return Logged(connectionId, databaseId, "XPENDING", $"{keyName} {groupName}", async () =>
        {
            var pending = await GetDatabase(connectionId, databaseId)
                .StreamPendingMessagesAsync(keyName, groupName, count, consumerName ?? RedisValue.Null);

            IReadOnlyList<StreamPendingModel> result =
            [
                .. pending.Select(p => new StreamPendingModel
                {
                    Id = p.MessageId,
                    Consumer = p.ConsumerName,
                    Idle = TimeSpan.FromMilliseconds(p.IdleTimeInMilliseconds),
                    Deliveries = p.DeliveryCount
                })
            ];

            return result;
        }, pending => pending.Count < count
            ? $"OK, {Count(pending.Count, "pending entry", "pending entries")}"
            : $"OK, first {pending.Count:N0} pending entries (limit {count:N0})");
    }

    /// <summary>XACK: marks entries as processed for the group. Returns how many were pending.</summary>
    public Task<long> AckStreamEntries(string connectionId, int databaseId, string keyName, string groupName, IReadOnlyList<string> ids)
    {
        EnsureWritable(connectionId, "XACK", databaseId, keyName);

        return Logged(connectionId, databaseId, "XACK", $"{keyName} {groupName} ({Count(ids.Count, "entry", "entries")})",
            () => GetDatabase(connectionId, databaseId).StreamAcknowledgeAsync(keyName, groupName,
                [.. ids.Select(i => (RedisValue)i)]),
            acked => $"OK, {Count(acked, "entry", "entries")} acknowledged");
    }

    /// <summary>
    /// XCLAIM (IDs only): hands pending entries to <paramref name="consumerName"/>, for example
    /// from a consumer that died. Entries idle for less than <paramref name="minIdle"/> are left
    /// alone. Returns the IDs that moved.
    /// </summary>
    public Task<IReadOnlyList<string>> ClaimStreamEntries(string connectionId, int databaseId, string keyName, string groupName,
        string consumerName, TimeSpan minIdle, IReadOnlyList<string> ids)
    {
        EnsureWritable(connectionId, "XCLAIM", databaseId, keyName);

        return Logged(connectionId, databaseId, "XCLAIM", $"{keyName} {groupName} → {consumerName} ({Count(ids.Count, "entry", "entries")})", async () =>
        {
            var claimed = await GetDatabase(connectionId, databaseId).StreamClaimIdsOnlyAsync(keyName, groupName, consumerName,
                (long)minIdle.TotalMilliseconds, [.. ids.Select(i => (RedisValue)i)]);

            IReadOnlyList<string> result = [.. claimed.Select(c => (string)c)];
            return result;
        }, claimed => $"OK, {Count(claimed.Count, "entry", "entries")} claimed");
    }
}
