using KeyvalusStudio.Core.Configuration;
using KeyvalusStudio.Core.Enums;
using KeyvalusStudio.Core.Models;
using StackExchange.Redis;

namespace KeyvalusStudio.Core.Redis;

public interface IRedisService
{
    event EventHandler<Log> LogEvent;

    void LogOperation(string connectionId, int? databaseId, string command, string target, string result,
        TimeSpan? duration = null, bool failed = false);

    // Connection
    void InitConnections(Dictionary<string, ConnectionModel> connections);
    IReadOnlyList<ConnectionModel> GetConnections();
    ConnectionModel GetConnection(string connectionId);
    bool AddConnection(ConnectionModel connectionModel);
    bool EditConnection(ConnectionModel connectionModel);
    void RemoveConnection(string connectionId);
    DisconnectResult CloseConnection(string connectionId);
    IEnumerable<ConnectionModel> ImportConnections(List<ConnectionModel> connections);
    void ReorderConnections(string connectionId, int newIndex);

    /// <summary>True when the connection is marked read-only and must not change data.</summary>
    bool IsReadOnly(string connectionId);
    /// <summary>Throws <see cref="ReadOnlyConnectionException"/> (and logs it) when the connection is read-only.</summary>
    void EnsureWritable(string connectionId, string command, int? databaseId = null, string target = null);

    // Server
    /// <summary>Whether the connection's server runs in cluster mode (connects first if needed).</summary>
    bool IsCluster(string connectionId);
    /// <summary>A cluster's nodes, primaries first; empty for a server that isn't a cluster.</summary>
    IReadOnlyList<ClusterNodeModel> GetClusterNodes(string connectionId);
    Task<Dictionary<int, int>> GetDatabases(string connectionId, CancellationToken ct = default);
    Task<long> GetDatabaseSize(string connectionId, int databaseId);
    Task FlushDatabase(string connectionId, int databaseId);
    Task FlushAllDatabases(string connectionId);

    // Keys
    Task<List<string>> FindKeys(string connectionId, int databaseId, string keyName, CancellationToken ct = default);
    Task<RedisType> GetKeyType(string connectionId, int databaseId, string keyName, CancellationToken ct = default);
    Task<bool> DeleteKey(string connectionId, int databaseId, string keyName);
    Task<TimeSpan?> KeyTimeToLive(string connectionId, int databaseId, string keyName);
    Task SetTtl(string connectionId, int databaseId, string key, TimeSpan? ttl);
    /// <summary>Renames a key without overwriting: returns false when a key named <paramref name="newName"/> already exists.</summary>
    Task<bool> RenameKey(string connectionId, int databaseId, string oldName, string newName);

    // String values
    Task<RedisValue> StringGet(string connectionId, int databaseId, string keyName);
    Task<bool> StringSet(string connectionId, int databaseId, string keyName, string keyValue, TimeSpan? ttl);
    /// <summary>Replaces an existing string key's value keeping its TTL; returns false if the key no longer exists.</summary>
    Task<bool> UpdateStringValue(string connectionId, int databaseId, string keyName, string keyValue);

    // Collection values - reads stop at Constants.LoadValuesLimit and log when they do
    Task<IReadOnlyList<RedisValue>> GetListValues(string connectionId, int databaseId, string keyName, CancellationToken ct = default);
    Task<IReadOnlyList<RedisValue>> GetSetValues(string connectionId, int databaseId, string keyName, CancellationToken ct = default);
    Task<IReadOnlyList<(RedisValue Value, double Score)>> GetSortedSetValues(string connectionId, int databaseId, string keyName, CancellationToken ct = default);
    Task<IReadOnlyList<(RedisValue Field, RedisValue Value)>> GetHashValues(string connectionId, int databaseId, string keyName, CancellationToken ct = default);

    /// <summary>Sets the element at <paramref name="index"/> only if it still equals <paramref name="expectedValue"/>; returns false otherwise.</summary>
    Task<bool> SetListValue(string connectionId, int databaseId, string keyName, long index, string expectedValue, string value);
    /// <summary>Removes the single element at <paramref name="index"/> only if it still equals <paramref name="expectedValue"/>; returns false otherwise.</summary>
    Task<bool> RemoveListValue(string connectionId, int databaseId, string keyName, long index, string expectedValue);
    Task<bool> RemoveSetValue(string connectionId, int databaseId, string keyName, string value);
    Task AddSortedSetValue(string connectionId, int databaseId, string keyName, string value, double score);
    Task<bool> RemoveSortedSetValue(string connectionId, int databaseId, string keyName, string value);
    Task SetHashValue(string connectionId, int databaseId, string keyName, string field, string value);
    Task<bool> RemoveHashValue(string connectionId, int databaseId, string keyName, string field);
    Task<bool> RenameHashField(string connectionId, int databaseId, string keyName, string oldField, string newField, string value);
    Task<bool> RenameSortedSetMember(string connectionId, int databaseId, string keyName, string oldMember, string newMember, double score);
    Task<bool> RenameSetMember(string connectionId, int databaseId, string keyName, string oldMember, string newMember);

    /// <summary>SCANs the keys matching the pattern and measures each with MEMORY USAGE, TYPE and TTL; returns the number measured.</summary>
    Task<long> AnalyzeMemory(string connectionId, int databaseId, string pattern, long maxKeys,
        Action<IReadOnlyList<KeyMemoryInfo>> onBatch, CancellationToken ct);
    /// <summary>Fills in each key's element count (string length, items, fields or members).</summary>
    Task FillLengths(string connectionId, int databaseId, IReadOnlyList<KeyMemoryInfo> keys);

    /// <summary>redis-cli commands that recreate the key, values quoted byte-for-byte; ends with PEXPIRE when it has a TTL.</summary>
    Task<string> GetKeyAsCommands(string connectionId, int databaseId, string keyName);

    // Streams
    Task<IReadOnlyList<(string Id, IReadOnlyList<(string Field, string Value)> Fields)>> GetStreamEntries(string connectionId, int databaseId, string keyName, CancellationToken ct = default);
    Task<string> AddStreamEntry(string connectionId, int databaseId, string keyName, string id, IReadOnlyList<(string Field, string Value)> fields, TimeSpan? ttl = null);
    Task<bool> DeleteStreamEntry(string connectionId, int databaseId, string keyName, string id);
    Task<StreamInfoModel> GetStreamInfo(string connectionId, int databaseId, string keyName);
    Task<IReadOnlyList<(string Id, IReadOnlyList<(string Field, string Value)> Fields)>> GetOlderStreamEntries(string connectionId, int databaseId, string keyName, string beforeId, int count = Constants.LoadValuesLimit);
    Task<long> GetStreamLength(string connectionId, int databaseId, string keyName);
    Task<long> TrimStream(string connectionId, int databaseId, string keyName, long? maxLength, string minId, bool approximate);
    Task<bool> CreateStreamGroup(string connectionId, int databaseId, string keyName, string groupName, string startId);
    Task<bool> DeleteStreamGroup(string connectionId, int databaseId, string keyName, string groupName);
    Task SetStreamGroupId(string connectionId, int databaseId, string keyName, string groupName, string id);
    Task<long> DeleteStreamConsumer(string connectionId, int databaseId, string keyName, string groupName, string consumerName);
    Task<IReadOnlyList<StreamPendingModel>> GetStreamPending(string connectionId, int databaseId, string keyName, string groupName, string consumerName = null, int count = 1000);
    Task<long> AckStreamEntries(string connectionId, int databaseId, string keyName, string groupName, IReadOnlyList<string> ids);
    Task<IReadOnlyList<string>> ClaimStreamEntries(string connectionId, int databaseId, string keyName, string groupName, string consumerName, TimeSpan minIdle, IReadOnlyList<string> ids);

    // Import
    /// <summary>The types of many keys at once; RedisType.None for a key that does not exist.</summary>
    Task<IReadOnlyList<RedisType>> GetKeyTypes(string connectionId, int databaseId, IReadOnlyList<string> keyNames);
    /// <summary>Writes one imported key. Returns false when it was skipped because it already exists.</summary>
    Task<bool> ImportKey(string connectionId, int databaseId, string keyName, RedisType type, IReadOnlyList<string[]> rows, ImportKeyMode mode);

    // Slow log: of one cluster node (host:port), or of the whole server when node is null
    Task<List<SlowLogEntry>> GetSlowLog(string connectionId, int count, string node = null);
    Task<SlowLogSettings> GetSlowLogSettings(string connectionId, string node = null);
    Task ResetSlowLog(string connectionId, string node = null);

    // Pub/Sub
    /// <summary>SUBSCRIBE, or PSUBSCRIBE when <paramref name="isPattern"/>; messages go to <paramref name="onMessage"/> on a background thread.</summary>
    Task<PubSubSubscription> Subscribe(string connectionId, string channel, bool isPattern, Action<PubSubMessage> onMessage);
    Task Unsubscribe(string connectionId, PubSubSubscription subscription);
    /// <summary>PUBLISH; returns how many clients received the message.</summary>
    Task<long> Publish(string connectionId, string channel, string message);
    /// <summary>The channels that have subscribers, with their subscriber counts.</summary>
    Task<IReadOnlyList<PubSubChannelModel>> GetPubSubChannels(string connectionId, string pattern = null);
    /// <summary>PUBSUB NUMPAT: how many pattern subscriptions the server has.</summary>
    Task<long> GetPubSubPatternCount(string connectionId);
}
