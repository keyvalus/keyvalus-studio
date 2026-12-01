using KeyvalusStudio.Core.Configuration;
using StackExchange.Redis;

namespace KeyvalusStudio.Core.Redis;

/// <summary>Collection values: reading and editing list, set, sorted set and hash members.</summary>
public partial class RedisCommunicator
{
    public Task<IReadOnlyList<string>> GetListValues(string connectionId, int databaseId, string keyName, CancellationToken ct = default)
    {
        long total = 0;

        return Logged(connectionId, databaseId, "LRANGE", keyName, async () =>
        {
            var db = GetDatabase(connectionId, databaseId);

            total = await db.ListLengthAsync(keyName);

            IReadOnlyList<string> values =
            [
                .. (await db.ListRangeAsync(keyName, 0, Constants.LoadValuesLimit - 1))
                .Select(s => s.ToString())
            ];

            return values;
        }, values => ValuesLoaded(values.Count, total));
    }

    public Task<IReadOnlyList<string>> GetSetValues(string connectionId, int databaseId, string keyName, CancellationToken ct = default)
    {
        long total = 0;

        return Logged(connectionId, databaseId, "SSCAN", keyName, async () =>
        {
            var db = GetDatabase(connectionId, databaseId);

            total = await db.SetLengthAsync(keyName);

            IReadOnlyList<string> values = await db.SetScanAsync(keyName, pageSize: Config.Settings.General.LoadKeysPageSize)
                .Take(Constants.LoadValuesLimit)
                .Select(s => s.ToString())
                .ToListAsync(ct);

            return values;
        }, values => ValuesLoaded(values.Count, total));
    }

    public Task<IReadOnlyList<(string Value, double Score)>> GetSortedSetValues(string connectionId, int databaseId, string keyName, CancellationToken ct = default)
    {
        long total = 0;

        return Logged(connectionId, databaseId, "ZSCAN", keyName, async () =>
        {
            var db = GetDatabase(connectionId, databaseId);

            total = await db.SortedSetLengthAsync(keyName);

            IReadOnlyList<(string Value, double Score)> values = await db.SortedSetScanAsync(keyName, pageSize: Config.Settings.General.LoadKeysPageSize)
                .Take(Constants.LoadValuesLimit)
                .Select(s => (s.Element.ToString(), s.Score))
                .ToListAsync(ct);

            return values;
        }, values => ValuesLoaded(values.Count, total));
    }

    public Task<IReadOnlyList<(string Field, string Value)>> GetHashValues(string connectionId, int databaseId, string keyName, CancellationToken ct = default)
    {
        long total = 0;

        return Logged(connectionId, databaseId, "HSCAN", keyName, async () =>
        {
            var db = GetDatabase(connectionId, databaseId);

            total = await db.HashLengthAsync(keyName);

            IReadOnlyList<(string Field, string Value)> values = await db.HashScanAsync(keyName, pageSize: Config.Settings.General.LoadKeysPageSize)
                .Take(Constants.LoadValuesLimit)
                .Select(s => (s.Name.ToString(), s.Value.ToString()))
                .ToListAsync(ct);

            return values;
        }, values => ValuesLoaded(values.Count, total));
    }

    private static string ValuesLoaded(int loaded, long total)
    {
        return loaded < total
            ? $"OK, {loaded:N0} of {Count(total, "value")} (limit {Constants.LoadValuesLimit:N0})"
            : $"OK, {Count(loaded, "value")}";
    }

    /// <remarks>
    /// The write only happens if the element at <paramref name="index"/> is still
    /// <paramref name="expectedValue"/>, so a list that changed since it was loaded is not
    /// overwritten at a position that now holds something else.
    /// </remarks>
    public Task<bool> SetListValue(string connectionId, int databaseId, string keyName, long index, string expectedValue, string value)
    {
        EnsureWritable(connectionId, "LSET", databaseId, keyName);

        return Logged(connectionId, databaseId, "LSET", $"{keyName} [{index}]", () =>
        {
            var tran = GetDatabase(connectionId, databaseId).CreateTransaction();

            tran.AddCondition(Condition.ListIndexEqual(keyName, index, expectedValue));

            _ = tran.ListSetByIndexAsync(keyName, index, value);

            return tran.ExecuteAsync();
        }, saved => saved ? "OK" : "Not saved: the list changed since it was loaded");
    }

    /// <remarks>
    /// LREM removes by value, and with count 0 it removed every copy of a value when only one row
    /// was deleted. Instead the element at <paramref name="index"/> is swapped for a unique
    /// placeholder that LREM then removes once, all in one transaction that only runs if that
    /// element is still <paramref name="expectedValue"/>.
    /// </remarks>
    public Task<bool> RemoveListValue(string connectionId, int databaseId, string keyName, long index, string expectedValue)
    {
        EnsureWritable(connectionId, "LREM", databaseId, keyName);

        return Logged(connectionId, databaseId, "LREM", $"{keyName} [{index}]", () =>
        {
            var placeholder = $"__ks_removed_{Guid.NewGuid():N}";

            var tran = GetDatabase(connectionId, databaseId).CreateTransaction();

            tran.AddCondition(Condition.ListIndexEqual(keyName, index, expectedValue));

            _ = tran.ListSetByIndexAsync(keyName, index, placeholder);
            _ = tran.ListRemoveAsync(keyName, placeholder, 1);

            return tran.ExecuteAsync();
        }, removed => removed ? "OK" : "Not removed: the list changed since it was loaded");
    }

    public Task<bool> AddSetValue(string connectionId, int databaseId, string keyName, string value)
    {
        EnsureWritable(connectionId, "SADD", databaseId, keyName);

        return Logged(connectionId, databaseId, "SADD", keyName,
            () => GetDatabase(connectionId, databaseId).SetAddAsync(keyName, value),
            added => added ? "OK" : "Not added: already a member");
    }

    public Task<bool> RemoveSetValue(string connectionId, int databaseId, string keyName, string value)
    {
        EnsureWritable(connectionId, "SREM", databaseId, keyName);

        return Logged(connectionId, databaseId, "SREM", keyName,
            () => GetDatabase(connectionId, databaseId).SetRemoveAsync(keyName, value),
            removed => removed ? "OK" : "Nothing removed: not a member");
    }

    public Task AddSortedSetValue(string connectionId, int databaseId, string keyName, string value, double score)
    {
        EnsureWritable(connectionId, "ZADD", databaseId, keyName);

        return Logged(connectionId, databaseId, "ZADD", keyName,
            () => GetDatabase(connectionId, databaseId).SortedSetAddAsync(keyName, value, score),
            added => added ? "OK" : "OK, score of existing member updated");
    }

    public Task<bool> RemoveSortedSetValue(string connectionId, int databaseId, string keyName, string value)
    {
        EnsureWritable(connectionId, "ZREM", databaseId, keyName);

        return Logged(connectionId, databaseId, "ZREM", keyName,
            () => GetDatabase(connectionId, databaseId).SortedSetRemoveAsync(keyName, value),
            removed => removed ? "OK" : "Nothing removed: not a member");
    }

    public Task SetHashValue(string connectionId, int databaseId, string keyName, string field, string value)
    {
        EnsureWritable(connectionId, "HSET", databaseId, keyName);

        return Logged(connectionId, databaseId, "HSET", $"{keyName} {field}",
            () => GetDatabase(connectionId, databaseId).HashSetAsync(keyName, field, value),
            added => added ? "OK" : "OK, existing field updated");
    }

    /// <summary>
    /// Renames a hash field (and sets its value) in one transaction that only runs while
    /// <paramref name="newField"/> does not exist: renaming onto an existing field used to overwrite
    /// it, and a failed HSET after the HDEL lost the original.
    /// </summary>
    /// <returns>False when <paramref name="newField"/> already exists; nothing is changed then.</returns>
    public Task<bool> RenameHashField(string connectionId, int databaseId, string keyName, string oldField, string newField, string value)
    {
        EnsureWritable(connectionId, "HSET", databaseId, keyName);

        return Logged(connectionId, databaseId, "HDEL+HSET", $"{keyName} {oldField} → {newField}", () =>
        {
            var tran = GetDatabase(connectionId, databaseId).CreateTransaction();

            tran.AddCondition(Condition.HashNotExists(keyName, newField));

            _ = tran.HashDeleteAsync(keyName, oldField);
            _ = tran.HashSetAsync(keyName, newField, value);

            return tran.ExecuteAsync();
        }, renamed => renamed ? "OK" : "Not renamed: a field with that name already exists");
    }

    /// <summary>
    /// Replaces a sorted set member with another (at <paramref name="score"/>) in one transaction that
    /// only runs while <paramref name="newMember"/> is not in the set, so an existing member is never
    /// merged into silently.
    /// </summary>
    /// <returns>False when <paramref name="newMember"/> is already a member; nothing is changed then.</returns>
    public Task<bool> RenameSortedSetMember(string connectionId, int databaseId, string keyName, string oldMember, string newMember, double score)
    {
        EnsureWritable(connectionId, "ZADD", databaseId, keyName);

        return Logged(connectionId, databaseId, "ZREM+ZADD", keyName, () =>
        {
            var tran = GetDatabase(connectionId, databaseId).CreateTransaction();

            tran.AddCondition(Condition.SortedSetNotContains(keyName, newMember));

            _ = tran.SortedSetRemoveAsync(keyName, oldMember);
            _ = tran.SortedSetAddAsync(keyName, newMember, score);

            return tran.ExecuteAsync();
        }, renamed => renamed ? "OK" : "Not changed: that member already exists");
    }

    /// <summary>
    /// Replaces a set member with another in one transaction that only runs while
    /// <paramref name="newMember"/> is not in the set: otherwise the old member would just disappear.
    /// </summary>
    /// <returns>False when <paramref name="newMember"/> is already a member; nothing is changed then.</returns>
    public Task<bool> RenameSetMember(string connectionId, int databaseId, string keyName, string oldMember, string newMember)
    {
        EnsureWritable(connectionId, "SADD", databaseId, keyName);

        return Logged(connectionId, databaseId, "SREM+SADD", keyName, () =>
        {
            var tran = GetDatabase(connectionId, databaseId).CreateTransaction();

            tran.AddCondition(Condition.SetNotContains(keyName, newMember));

            _ = tran.SetRemoveAsync(keyName, oldMember);
            _ = tran.SetAddAsync(keyName, newMember);

            return tran.ExecuteAsync();
        }, renamed => renamed ? "OK" : "Not changed: that member already exists");
    }

    public Task<bool> RemoveHashValue(string connectionId, int databaseId, string keyName, string field)
    {
        EnsureWritable(connectionId, "HDEL", databaseId, keyName);

        return Logged(connectionId, databaseId, "HDEL", $"{keyName} {field}",
            () => GetDatabase(connectionId, databaseId).HashDeleteAsync(keyName, field),
            removed => removed ? "OK" : "Nothing removed: no such field");
    }
}
