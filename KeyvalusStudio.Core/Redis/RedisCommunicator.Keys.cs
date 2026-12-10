using KeyvalusStudio.Core.Configuration;
using StackExchange.Redis;

namespace KeyvalusStudio.Core.Redis;

/// <summary>Keys: TTL, adding and setting values, deleting, renaming, finding keys and their type.</summary>
public partial class RedisCommunicator
{
    public async Task<TimeSpan?> KeyTimeToLive(string connectionId, int databaseId, string keyName)
    {
        var db = GetDatabase(connectionId, databaseId);

        return await db.KeyTimeToLiveAsync(keyName);
    }

    public async Task<bool> SortedSetAdd(string connectionId, int databaseId, string key, string field, double score, TimeSpan? ttl = null)
    {
        EnsureWritable(connectionId, "ZADD", databaseId, key);

        var success = await Logged(connectionId, databaseId, "ZADD", key,
            () => GetDatabase(connectionId, databaseId).SortedSetAddAsync(key, field, score),
            added => added ? "OK" : "OK, score of existing member updated");

        if (ttl is not null)
        {
            await SetTtl(connectionId, databaseId, key, ttl.Value);
        }

        return success;
    }

    public async Task<bool> SetAdd(string connectionId, int databaseId, string key, string field, TimeSpan? ttl = null)
    {
        EnsureWritable(connectionId, "SADD", databaseId, key);

        var success = await Logged(connectionId, databaseId, "SADD", key,
            () => GetDatabase(connectionId, databaseId).SetAddAsync(key, field),
            added => added ? "OK" : "Not added: already a member");

        if (ttl is not null)
        {
            await SetTtl(connectionId, databaseId, key, ttl.Value);
        }

        return success;
    }

    public async Task<bool> ListRightPush(string connectionId, int databaseId, string key, string field, TimeSpan? ttl = null)
    {
        EnsureWritable(connectionId, "RPUSH", databaseId, key);

        await Logged(connectionId, databaseId, "RPUSH", key,
            () => GetDatabase(connectionId, databaseId).ListRightPushAsync(key, field),
            length => $"OK, {Count(length, "item")}");

        if (ttl is not null)
        {
            await SetTtl(connectionId, databaseId, key, ttl.Value);
        }

        return true;
    }

    public async Task<bool> HashSet(string connectionId, int databaseId, string key, string field, string value, TimeSpan? ttl = null)
    {
        EnsureWritable(connectionId, "HSET", databaseId, key);

        var success = await Logged(connectionId, databaseId, "HSET", key,
            () => GetDatabase(connectionId, databaseId).HashSetAsync(key, field, value),
            added => added ? "OK" : "OK, existing field updated");

        if (ttl is not null)
        {
            await SetTtl(connectionId, databaseId, key, ttl.Value);
        }

        return success;
    }

    public async Task<RedisValue> StringGet(string connectionId, int databaseId, string keyName)
    {
        var db = GetDatabase(connectionId, databaseId);

        return await db.StringGetAsync(keyName);
    }

    public Task<bool> StringSet(string connectionId, int databaseId, string keyName, string keyValue, TimeSpan? ttl)
    {
        EnsureWritable(connectionId, "SET", databaseId, keyName);

        return Logged(connectionId, databaseId, "SET", keyName,
            () => GetDatabase(connectionId, databaseId).StringSetAsync(keyName, keyValue, ttl, false),
            saved => saved ? "OK" : "Not saved");
    }

    /// <summary>
    /// Replaces the value of an existing string key and leaves its expiry alone.
    /// </summary>
    /// <remarks>
    /// Saving used to rebuild the TTL from the number shown when the key was loaded, which pushed
    /// the expiry back by however long the window had been open, and recreated a key that had
    /// expired in the meantime. This uses SET ... KEEPTTL XX (Redis 6.0+), falling back to the
    /// key's current TTL on older servers.
    /// </remarks>
    /// <returns>False when the key no longer exists, in which case nothing is written.</returns>
    public Task<bool> UpdateStringValue(string connectionId, int databaseId, string keyName, string keyValue)
    {
        EnsureWritable(connectionId, "SET", databaseId, keyName);

        return Logged(connectionId, databaseId, "SET", keyName, async () =>
        {
            var db = GetDatabase(connectionId, databaseId);

            try
            {
                return await db.StringSetAsync(keyName, keyValue, null, keepTtl: true, When.Exists);
            }
            catch (RedisServerException)
            {
                // KEEPTTL is not understood before Redis 6.0.
                var ttl = await db.KeyTimeToLiveAsync(keyName);

                return await db.StringSetAsync(keyName, keyValue, ttl, keepTtl: false, When.Exists);
            }
        }, saved => saved ? "OK" : "Not saved: the key no longer exists");
    }

    public Task<bool> DeleteKey(string connectionId, int databaseId, string keyName)
    {
        EnsureWritable(connectionId, "DEL", databaseId, keyName);

        return Logged(connectionId, databaseId, "DEL", keyName,
            () => GetDatabase(connectionId, databaseId).KeyDeleteAsync(keyName),
            removed => removed ? "OK" : "Nothing deleted: the key did not exist");
    }

    public Task SetTtl(string connectionId, int databaseId, string key, TimeSpan? ttl)
    {
        EnsureWritable(connectionId, ttl is null ? "PERSIST" : "EXPIRE", databaseId, key);

        // EXPIRE with no time is sent as PERSIST.
        var command = ttl is null ? "PERSIST" : "EXPIRE";

        return Logged(connectionId, databaseId, command, key,
            () => GetDatabase(connectionId, databaseId).KeyExpireAsync(key, ttl),
            changed => !changed
                ? ttl is null ? "OK, the key had no expiry" : "Not set: the key does not exist"
                : ttl is null ? "OK, expiry removed" : $"OK, expires in {FormatTtl(ttl.Value)}");
    }

    public Task<bool> RenameKey(string connectionId, int databaseId, string oldName, string newName)
    {
        if (IsCrossSlotRename(connectionId, oldName, newName))
        {
            return RenameAcrossSlots(connectionId, databaseId, oldName, newName);
        }

        EnsureWritable(connectionId, "RENAMENX", databaseId, oldName);

        // RENAMENX: a plain RENAME onto an existing name would silently destroy that key.
        return Logged(connectionId, databaseId, "RENAMENX", $"{oldName} → {newName}",
            () => GetDatabase(connectionId, databaseId).KeyRenameAsync(oldName, newName, When.NotExists),
            renamed => renamed ? "OK" : "Not renamed: the new name is already taken");
    }

    /// <summary>
    /// Whether renaming on a cluster moves the key to another hash slot, which RENAME can't do (CROSSSLOT):
    /// it is then copied and the old key deleted, which isn't atomic, so the UI asks first.
    /// </summary>
    public bool IsCrossSlotRename(string connectionId, string oldName, string newName)
    {
        var connection = _connections[connectionId];

        if (!connection.IsCluster)
        {
            return false;
        }

        var multiplexer = connection.GetConnection();

        return multiplexer.HashSlot(oldName) != multiplexer.HashSlot(newName);
    }

    /// <summary>
    /// A rename into another hash slot: DUMP, RESTORE under the new name with the remaining TTL (RESTORE without
    /// REPLACE refuses an existing name, like RENAMENX), then DEL. Between the two steps both names exist.
    /// </summary>
    private Task<bool> RenameAcrossSlots(string connectionId, int databaseId, string oldName, string newName)
    {
        EnsureWritable(connectionId, "RESTORE", databaseId, oldName);

        return Logged(connectionId, databaseId, "DUMP/RESTORE/DEL", $"{oldName} → {newName}", async () =>
        {
            var db = GetDatabase(connectionId, databaseId);
            var dump = await db.KeyDumpAsync(oldName);

            if (dump is null)
            {
                throw new InvalidOperationException($"The key {oldName} no longer exists.");
            }

            if (await db.KeyExistsAsync(newName))
            {
                return false;
            }

            var ttl = await db.KeyTimeToLiveAsync(oldName);

            try
            {
                await db.ExecuteAsync("RESTORE", [(RedisKey)newName, (long)(ttl?.TotalMilliseconds ?? 0), dump]);
            }
            catch (RedisServerException ex) when (ex.Message.StartsWith("BUSYKEY", StringComparison.Ordinal))
            {
                // Taken between the check and the restore.
                return false;
            }

            await db.KeyDeleteAsync(oldName);

            return true;
        }, renamed => renamed ? "OK, copied to the new slot and the old key deleted" : "Not renamed: the new name is already taken");
    }

    /// <summary>The keys matching <paramref name="pattern"/>, sorted; on a cluster from every primary.</summary>
    public Task<List<string>> FindKeys(string connectionId, int databaseId, string pattern, CancellationToken ct = default)
    {
        return Logged(connectionId, databaseId, "SCAN", pattern,
            () => ScanKeys(connectionId, databaseId, pattern, ct)
                .Select(key => key.ToString())
                .Distinct()
                .OrderBy(s => s)
                .ToListAsync(ct).AsTask(),
            keys => $"OK, {Count(keys.Count, "key")}");
    }

    public Task<List<string>> FindKeys(string connectionId, int databaseId, string keyName, RedisType keyType)
    {
        return Logged(connectionId, databaseId, "SCAN", $"{keyName} TYPE {keyType.ToString().ToLowerInvariant()}", async () =>
        {
            var db = _connections[connectionId].GetConnection().GetDatabase(databaseId);

            // On a cluster a batch's TYPE commands still each go to their key's node.
            var batch = db.CreateBatch();
            var tasks = new Dictionary<RedisKey, Task<RedisType>>();

            var result = new List<string>();

            await foreach (var key in ScanKeys(connectionId, databaseId, keyName))
            {
                tasks[key] = batch.KeyTypeAsync(key);
            }

            batch.Execute();

            foreach (var kv in tasks)
            {
                if (await kv.Value == keyType)
                {
                    result.Add(kv.Key);
                }
            }

            // Sorted the same way as the pattern-only overload (OrderBy with the default comparer).
            result.Sort();
            return result;
        }, keys => $"OK, {Count(keys.Count, "key")}");
    }

    public async Task<RedisType> GetKeyType(string connectionId, int databaseId, string keyName, CancellationToken ct = default)
    {
        var db = GetDatabase(connectionId, databaseId);

        var type = await db.KeyTypeAsync(keyName);

        // TYPE itself cannot be canceled; this stops the caller opening a document nobody wants.
        ct.ThrowIfCancellationRequested();

        return type;
    }

    /// <summary>
    /// Key names starting with <paramref name="prefix"/>, for the console's suggestions as the user types.
    /// </summary>
    /// <remarks>
    /// A few SCAN rounds at most, so a huge database with no match answers quickly instead of being walked
    /// to the end; the suggestions are a convenience, not a complete list. Not logged: it runs on every
    /// keystroke and would bury the Output window.
    /// </remarks>
    public async Task<List<string>> SuggestKeys(string connectionId, int databaseId, string prefix, int max, CancellationToken ct)
    {
        const int Rounds = 4;

        var connection = _connections[connectionId];
        var db = GetDatabase(connectionId, databaseId);
        var pattern = RedisPattern.Escape(prefix) + "*";
        var keys = new SortedSet<string>(StringComparer.Ordinal);

        // On a cluster each primary is scanned (its database is always 0); elsewhere through the database, which
        // selects the right one.
        Func<object[], Task<RedisResult>>[] scanners = connection.IsCluster
            ? [.. connection.GetPrimaries().Select(s => (Func<object[], Task<RedisResult>>)(args => s.ExecuteAsync("SCAN", args)))]
            : [args => db.ExecuteAsync("SCAN", args)];

        foreach (var scan in scanners)
        {
            var cursor = "0";

            for (var round = 0; round < Rounds && keys.Count < max; round++)
            {
                ct.ThrowIfCancellationRequested();

                var reply = (RedisResult[])await scan([cursor, "MATCH", pattern, "COUNT", 1000]);

                cursor = (string)reply![0];

                foreach (var key in (RedisResult[])reply[1]!)
                {
                    keys.Add((string)key);
                }

                if (cursor == "0")
                {
                    break;
                }
            }
        }

        return keys.Take(max).ToList();
    }

    private static string FormatTtl(TimeSpan ttl)
    {
        return ttl.TotalDays >= 1 ? $"{(int)ttl.TotalDays}d {ttl:hh\\:mm\\:ss}" : ttl.ToString(@"hh\:mm\:ss");
    }
}
