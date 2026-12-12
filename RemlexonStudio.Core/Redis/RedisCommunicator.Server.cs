using RemlexonStudio.Core.Configuration;
using RemlexonStudio.Core.Models;
using StackExchange.Redis;

namespace RemlexonStudio.Core.Redis;

/// <summary>Server: databases, INFO, the slow log, CONFIG, clients and saving.</summary>
public partial class RedisCommunicator
{
    public IDatabase GetDatabase(string connectionId, int databaseId)
    {
        var conn = _connections[connectionId].GetConnection();

        return conn.GetDatabase(databaseId);
    }

    /// <summary>
    /// The server's commands for the console's suggestions and syntax hint: COMMAND DOCS on Redis 7+, else
    /// COMMAND (names and key positions only).
    /// </summary>
    public Task<Dictionary<string, CommandDoc>> GetCommandDocs(string connectionId)
    {
        return Logged(connectionId, null, "COMMAND DOCS", null, async () =>
        {
            var db = _connections[connectionId].GetConnection().GetDatabase();

            try
            {
                return CommandDocsReader.FromDocs(await db.ExecuteAsync("COMMAND", "DOCS"));
            }
            catch (RedisServerException)
            {
                // Before Redis 7: no DOCS subcommand.
                return CommandDocsReader.FromCommand(await db.ExecuteAsync("COMMAND"));
            }
        }, docs => $"OK, {Count(docs.Count, "command")}");
    }

    /// <summary>
    /// Lists the databases shown under a connection. A connection is first opened here, so a server
    /// that cannot be reached shows up as this entry failing.
    /// </summary>
    public Task<Dictionary<int, int>> GetDatabases(string connectionId, CancellationToken ct = default)
    {
        return Logged(connectionId, null, "INFO", "keyspace",
            () => LoadDatabases(connectionId, ct),
            databases => $"OK, {Count(databases.Count, "database")}");
    }

    /// <summary>DBSIZE; on a cluster the sum over the primaries.</summary>
    public async Task<long> GetDatabaseSize(string connectionId, int databaseId)
    {
        long size = 0;

        foreach (var server in _connections[connectionId].GetPrimaries())
        {
            size += await server.DatabaseSizeAsync(databaseId);
        }

        return size;
    }

    /// <summary>How many databases the server has; a cluster has only database 0.</summary>
    public int GetDatabasesCount(string connectionId)
    {
        var connection = _connections[connectionId];

        return connection.IsCluster ? 1 : connection.GetServer().DatabaseCount;
    }

    /// <summary>FLUSHDB; on a cluster on every primary.</summary>
    public Task FlushDatabase(string connectionId, int databaseId)
    {
        EnsureWritable(connectionId, "FLUSHDB", databaseId);

        return Logged(connectionId, databaseId, "FLUSHDB", null,
            () => Task.WhenAll(_connections[connectionId].GetPrimaries().Select(s => s.FlushDatabaseAsync(databaseId))));
    }

    /// <summary>FLUSHALL; on a cluster on every primary.</summary>
    public Task FlushAllDatabases(string connectionId)
    {
        EnsureWritable(connectionId, "FLUSHALL");

        return Logged(connectionId, null, "FLUSHALL", null,
            () => Task.WhenAll(_connections[connectionId].GetPrimaries().Select(s => s.FlushAllDatabasesAsync())));
    }

    /// <summary>
    /// INFO of the server, or of one node of a cluster. For the whole cluster (<paramref name="node"/> null) the
    /// primaries' counters are summed and the rest is the first primary's.
    /// </summary>
    public async Task<Dictionary<string, IGrouping<string, KeyValuePair<string, string>>>> GetInfo(string connectionId, string node = null)
    {
        var infos = await Task.WhenAll(PrimariesOrNode(connectionId, node).Select(s => s.InfoAsync()));

        return MergeInfo(infos);
    }

    /// <summary>
    /// The newest <paramref name="count"/> slow log entries of one node, or (on a cluster) of each node merged, newest
    /// first. Read as a raw reply because SlowlogGetAsync drops the client address and name that Redis 4.0+ records.
    /// </summary>
    public async Task<List<SlowLogEntry>> GetSlowLog(string connectionId, int count, string node = null)
    {
        var connection = _connections[connectionId];
        var servers = NodesOrNode(connectionId, node);
        var named = connection.IsCluster;

        var perNode = await Task.WhenAll(servers.Select(s => ReadSlowLog(s, count, named ? ConnectionModel.NodeName(s.EndPoint) : null)));

        return perNode.SelectMany(e => e).OrderByDescending(e => e.Time).ThenByDescending(e => e.Id).ToList();
    }

    private static async Task<List<SlowLogEntry>> ReadSlowLog(IServer server, int count, string node)
    {
        var reply = await server.ExecuteAsync("SLOWLOG", "GET", count);

        var entries = new List<SlowLogEntry>();

        if (reply.IsNull || reply.Resp2Type != ResultType.Array)
        {
            return entries;
        }

        foreach (var item in ((RedisResult[])reply))
        {
            var fields = (RedisResult[])item;

            if (fields is null || fields.Length < 4)
            {
                continue;
            }

            var arguments = ((RedisResult[])fields[3] ?? []).Select(a => QuoteArgument((string)a));

            entries.Add(new SlowLogEntry
            {
                Id = (long)fields[0],
                Time = DateTimeOffset.FromUnixTimeSeconds((long)fields[1]).LocalDateTime,
                DurationMs = (long)fields[2] / 1000.0,
                Command = string.Join(" ", arguments),
                Client = fields.Length > 4 ? (string)fields[4] : null,
                ClientName = fields.Length > 5 ? (string)fields[5] : null,
                Node = node
            });
        }

        return entries;
    }

    /// <summary>
    /// The slow log thresholds and current length (on a whole cluster, the nodes' lengths added up and the
    /// first primary's thresholds). The settings come from CONFIG GET, which some hosted services block;
    /// they are then left null.
    /// </summary>
    public async Task<SlowLogSettings> GetSlowLogSettings(string connectionId, string node = null)
    {
        var servers = NodesOrNode(connectionId, node);
        var server = servers[0];

        long length = 0;

        foreach (var each in servers)
        {
            length += (long)await each.ExecuteAsync("SLOWLOG", "LEN");
        }

        long? slowerThan = null, maxLength = null;

        try
        {
            var config = await server.ConfigGetAsync("slowlog-*");

            foreach (var (name, value) in config)
            {
                if (!long.TryParse(value, out var number))
                {
                    continue;
                }

                switch (name)
                {
                    case "slowlog-log-slower-than":
                        slowerThan = number;
                        break;
                    case "slowlog-max-len":
                        maxLength = number;
                        break;
                }
            }
        }
        catch (RedisServerException)
        {
            // CONFIG is disabled or renamed; the window says the thresholds are unknown.
        }

        return new SlowLogSettings { SlowerThanMicroseconds = slowerThan, MaxLength = maxLength, Length = length };
    }

    /// <summary>SLOWLOG RESET on one node, or (on a cluster) on every node.</summary>
    public Task ResetSlowLog(string connectionId, string node = null)
    {
        EnsureWritable(connectionId, "SLOWLOG RESET", target: NullIfEmpty(node));

        return Logged(connectionId, null, "SLOWLOG", string.IsNullOrEmpty(node) ? "RESET" : $"RESET on {node}",
            () => Task.WhenAll(NodesOrNode(connectionId, node).Select(s => s.ExecuteAsync("SLOWLOG", "RESET"))));
    }

    /// <summary>INFO commandstats of one node, or summed over a cluster's primaries.</summary>
    public async Task<Dictionary<string, CommandStatModel>> GetCommandStats(string connectionId, string node = null)
    {
        var perNode = await Task.WhenAll(PrimariesOrNode(connectionId, node).Select(ReadCommandStats));

        return SumCommandStats(perNode);
    }

    private static async Task<Dictionary<string, CommandStatModel>> ReadCommandStats(IServer server) =>
        (await server.InfoAsync("commandstats")).FirstOrDefault()?.ToDictionary(s => s.Key.Remove(0, 8), s => new CommandStatModel(s.Value))
        ?? [];

    /// <summary>
    /// INFO latencystats: each command's p50 / p99 / p99.9 in microseconds. Redis 7+; older servers
    /// and servers that don't track it return nothing. Percentiles can't be added up, so for a whole
    /// cluster each command shows the primary that ran it most.
    /// </summary>
    public async Task<Dictionary<string, LatencyPercentiles>> GetLatencyStats(string connectionId, string node = null)
    {
        var servers = PrimariesOrNode(connectionId, node);
        var latency = await Task.WhenAll(servers.Select(ReadLatencyStats));

        if (servers.Count == 1)
        {
            return latency[0];
        }

        var calls = await Task.WhenAll(servers.Select(ReadCommandStats));
        var result = new Dictionary<string, LatencyPercentiles>();

        foreach (var command in latency.SelectMany(l => l.Keys).Distinct())
        {
            var busiest = Enumerable.Range(0, servers.Count)
                .Where(i => latency[i].ContainsKey(command))
                .MaxBy(i => calls[i].GetValueOrDefault(command)?.Calls ?? 0);

            result[command] = latency[busiest][command];
        }

        return result;
    }

    private static async Task<Dictionary<string, LatencyPercentiles>> ReadLatencyStats(IServer server)
    {
        const string prefix = "latency_percentiles_usec_";

        return (await server.InfoAsync("latencystats")).FirstOrDefault()?
            .Where(s => s.Key.StartsWith(prefix, StringComparison.Ordinal))
            .ToDictionary(s => s.Key[prefix.Length..], s => new LatencyPercentiles(s.Value))
            ?? [];
    }

    /// <summary>CONFIG GET of one node; for a whole cluster the first primary's (the nodes are normally set alike).</summary>
    public async Task<Dictionary<string, string>> GetConfig(string connectionId, string node = null)
    {
        var server = _connections[connectionId].GetNode(node);

        return (await server.ConfigGetAsync()).ToDictionary(s => s.Key, s => s.Value);
    }

    /// <summary>CONFIG SET on one node, or (on a cluster) on every node so they stay alike.</summary>
    public Task ChangeConfigValue(string name, string value, string connectionId, string node = null)
    {
        EnsureWritable(connectionId, "CONFIG SET", target: name);

        // Only the name is logged: the value may be a secret such as requirepass or masterauth.
        return Logged(connectionId, null, "CONFIG SET", string.IsNullOrEmpty(node) ? name : $"{name} on {node}",
            () => Task.WhenAll(NodesOrNode(connectionId, node).Select(s => s.ConfigSetAsync(name, value))));
    }

    public ServerCounters GetStatistics(string connectionId)
    {
        var server = _connections[connectionId].GetServer();

        return server.GetCounters();
    }

    /// <summary>CLIENT LIST of one node, or (on a cluster) of every node, each client with its node (null when not a cluster).</summary>
    public async Task<List<(string Node, ClientInfo Client)>> GetClients(string connectionId, string node = null)
    {
        var named = _connections[connectionId].IsCluster;
        var result = new List<(string, ClientInfo)>();

        foreach (var server in NodesOrNode(connectionId, node))
        {
            var name = named ? ConnectionModel.NodeName(server.EndPoint) : null;

            result.AddRange((await server.ClientListAsync()).Select(c => ((string)name, c)));
        }

        return result;
    }

    /// <summary>CLIENT KILL ID on the node the client is connected to (null: the server).</summary>
    public Task<long> KillClient(string connectionId, long id, string node = null)
    {
        EnsureWritable(connectionId, "CLIENT KILL", target: $"id {id}");

        return Logged(connectionId, null, "CLIENT KILL", string.IsNullOrEmpty(node) ? $"id {id}" : $"id {id} on {node}",
            () => _connections[connectionId].GetNode(node).ClientKillAsync(id),
            killed => killed > 0 ? "OK" : "No such client");
    }

    private static string NullIfEmpty(string value) => string.IsNullOrEmpty(value) ? null : value;

    /// <summary>
    /// SAVE, BGSAVE or BGREWRITEAOF on the server, or on every primary of a cluster (each holds its own share of
    /// the keys). Returns each server with its LASTSAVE from before, to wait on.
    /// </summary>
    public async Task<IReadOnlyList<(IServer Server, DateTime LastSave)>> Save(string connectionId, SaveType saveType)
    {
        var servers = _connections[connectionId].GetPrimaries();
        var result = new List<(IServer, DateTime)>();

        foreach (var server in servers)
        {
            result.Add((server, await server.LastSaveAsync()));
        }

        var command = saveType switch
        {
            SaveType.BackgroundSave => "BGSAVE",
            SaveType.BackgroundRewriteAppendOnlyFile => "BGREWRITEAOF",
            _ => "SAVE"
        };

        // A foreground SAVE stops the server until the dump is written; background saves (what a
        // backup uses) change no data and stay allowed.
        if (command == "SAVE")
        {
            EnsureWritable(connectionId, command);
        }

        await Logged(connectionId, null, command, servers.Count > 1 ? $"on {servers.Count} primaries" : null,
            () => Task.WhenAll(servers.Select(s => s.SaveAsync(saveType))));

        return result;
    }

    private async Task<Dictionary<int, int>> LoadDatabases(string connectionId, CancellationToken ct)
    {
        var databases = new Dictionary<int, int>();

        var conModel = _connections[connectionId];

        // A cluster has database 0 only; its keys are spread over the primaries.
        if (conModel.IsCluster)
        {
            var size = await GetDatabaseSize(connectionId, 0);
            ct.ThrowIfCancellationRequested();

            return new Dictionary<int, int> { [0] = (int)Math.Min(int.MaxValue, size) };
        }

        if (conModel.Database >= 0)
        {
            databases.Add(conModel.Database, 0);
        }

        var server = conModel.GetServer();

        var info = await server.InfoAsync("Keyspace");

        // INFO itself cannot be canceled, so at least stop before the caller builds nodes from it.
        ct.ThrowIfCancellationRequested();

        if (info.Length != 0)
        {
            var dbs = info[0];

            foreach (var (key, value) in dbs)
            {
                if (!int.TryParse(key[2..], out var db))
                {
                    continue;
                }

                if (!int.TryParse(value.Split(',')[0][5..], out var dbKeysSize))
                {
                    dbKeysSize = 0;
                }

                switch (conModel.Database)
                {
                    case < 0:
                        databases.Add(db, dbKeysSize);

                        if (databases.Count == conModel.DatabasesDiscoveryLimit)
                        {
                            return databases;
                        }
                        break;

                    case var selected when selected == db:
                        databases[db] = dbKeysSize;

                        return databases;
                }
            }
        }

        if (conModel.Database == Constants.AllDatabases)
        {
            for (var i = 0; i < server.DatabaseCount; i++)
            {
                if (!databases.TryAdd(i, 0))
                {
                    continue;
                }

                if (databases.Count == conModel.DatabasesDiscoveryLimit)
                {
                    break;
                }
            }

            databases = databases.OrderBy(s => s.Key).ToDictionary(s => s.Key, s => s.Value);
        }

        return databases;
    }

    /// <summary>Quotes an argument the way redis-cli would need it, so a logged command can be pasted back.</summary>
    private static string QuoteArgument(string argument)
    {
        if (argument is null)
        {
            return "\"\"";
        }

        if (argument.Length > 0 && !argument.Any(c => char.IsWhiteSpace(c) || c is '"' or '\'' || char.IsControl(c)))
        {
            return argument;
        }

        var escaped = argument
            .Replace("\\", "\\\\")
            .Replace("\"", "\\\"")
            .Replace("\r", "\\r")
            .Replace("\n", "\\n")
            .Replace("\t", "\\t");

        return $"\"{escaped}\"";
    }
}
