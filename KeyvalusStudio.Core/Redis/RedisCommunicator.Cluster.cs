using System.Globalization;
using System.Runtime.CompilerServices;
using KeyvalusStudio.Core.Configuration;
using KeyvalusStudio.Core.Models;
using StackExchange.Redis;

namespace KeyvalusStudio.Core.Redis;

/// <summary>
/// Redis Cluster: the nodes, SCAN over every primary, and INFO / command stats summed over the primaries.
/// Keyed commands need nothing here: StackExchange.Redis sends them to the node that owns the key's slot.
/// </summary>
/// <remarks>
/// Server tools take a node: null (or <see cref="AllNodes"/>) means the whole server, which on a cluster
/// is every node (Clients, Slow Log) or the sum over the primaries (INFO counters, command stats); a
/// host:port picks one node. On a server that isn't a cluster every choice means that one server.
/// </remarks>
public partial class RedisCommunicator
{
    /// <summary>The node choice meaning every node of a cluster.</summary>
    public const string AllNodes = "";

    /// <summary>INFO fields that aren't counters, so summing them over the primaries makes no sense: the first primary's are kept.</summary>
    private static readonly HashSet<string> UnsummedInfoFields = new(StringComparer.Ordinal)
    {
        "uptime_in_seconds", "uptime_in_days", "lru_clock", "hz", "configured_hz", "process_id", "tcp_port",
        "arch_bits", "server_time_usec", "rdb_last_save_time", "rdb_last_bgsave_time_sec", "rdb_saves",
        "aof_last_rewrite_time_sec", "master_repl_offset", "second_repl_offset", "repl_backlog_size",
        "repl_backlog_first_byte_offset", "repl_backlog_histlen", "repl_backlog_active", "connected_slaves",
        "maxclients", "io_threads_active", "cluster_connections", "client_recent_max_input_buffer",
        "client_recent_max_output_buffer", "latest_fork_usec", "lazyfree_pending_objects",
    };

    /// <summary>Whether the connection's server runs in cluster mode.</summary>
    public bool IsCluster(string connectionId) => _connections[connectionId].IsCluster;

    /// <summary>The cluster's nodes as host:port, primaries first; empty for a server that isn't a cluster.</summary>
    public IReadOnlyList<ClusterNodeModel> GetClusterNodes(string connectionId)
    {
        var connection = _connections[connectionId];

        if (!connection.IsCluster)
        {
            return [];
        }

        return connection.GetNodes()
            .Select(s => new ClusterNodeModel(ConnectionModel.NodeName(s.EndPoint), s.IsReplica))
            .ToList();
    }

    /// <summary>
    /// SCAN over every primary of a cluster in turn (else the one server). During resharding a key can show up
    /// on two nodes; callers that need each key once use Distinct.
    /// </summary>
    private async IAsyncEnumerable<RedisKey> ScanKeys(string connectionId, int databaseId, string pattern,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        var pageSize = Config.Settings.General.LoadKeysPageSize;

        foreach (var server in _connections[connectionId].GetPrimaries())
        {
            await foreach (var key in server.KeysAsync(databaseId, pattern, pageSize).WithCancellation(ct))
            {
                yield return key;
            }
        }
    }

    /// <summary>The servers a node choice covers: one node, else every primary.</summary>
    private IReadOnlyList<IServer> PrimariesOrNode(string connectionId, string node) =>
        string.IsNullOrEmpty(node) ? _connections[connectionId].GetPrimaries() : [_connections[connectionId].GetNode(node)];

    /// <summary>The servers a node choice covers: one node, else every node (replicas too).</summary>
    private IReadOnlyList<IServer> NodesOrNode(string connectionId, string node) =>
        string.IsNullOrEmpty(node) ? _connections[connectionId].GetNodes() : [_connections[connectionId].GetNode(node)];

    /// <summary>
    /// INFO of each primary, merged: counters (commands, clients, memory, network, keys, CPU...) are summed,
    /// keyspace lines added up, and everything else (version, role, uptime, ratios) is the first primary's.
    /// </summary>
    private static Dictionary<string, IGrouping<string, KeyValuePair<string, string>>> MergeInfo(
        IReadOnlyList<IGrouping<string, KeyValuePair<string, string>>[]> infos)
    {
        if (infos.Count == 1)
        {
            return infos[0].ToDictionary(s => s.Key, s => s);
        }

        var merged = new List<(string Section, string Key, string Value)>();

        foreach (var section in infos[0])
        {
            foreach (var (key, value) in section)
            {
                var values = infos
                    .Select(info => info.FirstOrDefault(s => s.Key == section.Key)?.FirstOrDefault(p => p.Key == key).Value)
                    .ToList();

                merged.Add((section.Key, key, section.Key == "Keyspace" ? SumKeyspace(values) : SumField(key, values)));
            }
        }

        // A database only some primaries have keys in.
        foreach (var info in infos.Skip(1))
        {
            foreach (var (key, value) in info.FirstOrDefault(s => s.Key == "Keyspace") ?? Enumerable.Empty<KeyValuePair<string, string>>())
            {
                if (!merged.Any(m => m.Section == "Keyspace" && m.Key == key))
                {
                    merged.Add(("Keyspace", key, SumKeyspace(infos.Select(i =>
                        i.FirstOrDefault(s => s.Key == "Keyspace")?.FirstOrDefault(p => p.Key == key).Value).ToList())));
                }
            }
        }

        return merged
            .GroupBy(m => m.Section, m => new KeyValuePair<string, string>(m.Key, m.Value))
            .ToDictionary(g => g.Key, g => g);
    }

    /// <summary>A counter summed over the primaries, written back the way INFO writes it; other fields stay the first primary's.</summary>
    private static string SumField(string key, IReadOnlyList<string> values)
    {
        var first = values[0];

        if (UnsummedInfoFields.Contains(key) || key.EndsWith("_human", StringComparison.Ordinal) ||
            key.EndsWith("_ratio", StringComparison.Ordinal) || key.EndsWith("_perc", StringComparison.Ordinal) ||
            key.EndsWith("_policy", StringComparison.Ordinal) || key.EndsWith("_status", StringComparison.Ordinal))
        {
            return first;
        }

        if (values.All(v => long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)))
        {
            return values.Sum(v => long.Parse(v, CultureInfo.InvariantCulture)).ToString(CultureInfo.InvariantCulture);
        }

        if (values.All(v => double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out _)) && first.Contains('.'))
        {
            return values.Sum(v => double.Parse(v, CultureInfo.InvariantCulture)).ToString("0.######", CultureInfo.InvariantCulture);
        }

        return first;
    }

    /// <summary>"keys=10,expires=2,avg_ttl=0" lines added up (avg_ttl is the first non-zero one).</summary>
    private static string SumKeyspace(IEnumerable<string> values)
    {
        long keys = 0, expires = 0, avgTtl = 0;

        foreach (var value in values.Where(v => v is not null))
        {
            foreach (var part in value.Split(','))
            {
                var pair = part.Split('=');

                if (pair.Length != 2 || !long.TryParse(pair[1], out var number))
                {
                    continue;
                }

                switch (pair[0])
                {
                    case "keys": keys += number; break;
                    case "expires": expires += number; break;
                    case "avg_ttl" when avgTtl == 0: avgTtl = number; break;
                }
            }
        }

        return $"keys={keys},expires={expires},avg_ttl={avgTtl}";
    }

    /// <summary>Each node's command stats added up: calls, time, rejected and failed calls; the time per call recomputed.</summary>
    private static Dictionary<string, CommandStatModel> SumCommandStats(IReadOnlyList<Dictionary<string, CommandStatModel>> perNode)
    {
        if (perNode.Count == 1)
        {
            return perNode[0];
        }

        var sum = new Dictionary<string, CommandStatModel>();

        foreach (var (name, stat) in perNode.SelectMany(n => n))
        {
            if (!sum.TryGetValue(name, out var total))
            {
                sum[name] = total = new CommandStatModel("");
            }

            total.Calls += stat.Calls;
            total.Microseconds += stat.Microseconds;

            if (stat.RejectedCalls is { } rejected)
            {
                total.RejectedCalls = (total.RejectedCalls ?? 0) + rejected;
            }

            if (stat.FailedCalls is { } failed)
            {
                total.FailedCalls = (total.FailedCalls ?? 0) + failed;
            }
        }

        foreach (var total in sum.Values)
        {
            total.MicrosecondsPerCall = total.Calls == 0 ? 0 : Math.Round((decimal)total.Microseconds / total.Calls, 2);
        }

        return sum;
    }
}
