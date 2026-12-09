using KeyvalusStudio.Core.Models;
using StackExchange.Redis;

namespace KeyvalusStudio.Core.Redis;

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

    public async Task<long> GetDatabaseSize(string connectionId, int databaseId)
    {
        var server = _connections[connectionId].GetServer();

        return await server.DatabaseSizeAsync(databaseId);
    }

    public int GetDatabasesCount(string connectionId)
    {
        var server = _connections[connectionId].GetServer();

        return server.DatabaseCount;
    }

    public Task FlushDatabase(string connectionId, int databaseId)
    {
        EnsureWritable(connectionId, "FLUSHDB", databaseId);

        return Logged(connectionId, databaseId, "FLUSHDB", null,
            () => _connections[connectionId].GetServer().FlushDatabaseAsync(databaseId));
    }

    public Task FlushAllDatabases(string connectionId)
    {
        EnsureWritable(connectionId, "FLUSHALL");

        return Logged(connectionId, null, "FLUSHALL", null,
            () => _connections[connectionId].GetServer().FlushAllDatabasesAsync());
    }

    public async Task<Dictionary<string, IGrouping<string, KeyValuePair<string, string>>>> GetInfo(string connectionId)
    {
        var server = _connections[connectionId].GetServer();

        return (await server.InfoAsync()).ToDictionary(s => s.Key, s => s);
    }

    /// <summary>
    /// The newest <paramref name="count"/> slow log entries. Read as a raw reply because
    /// SlowlogGetAsync drops the client address and name that Redis 4.0+ records.
    /// </summary>
    public async Task<List<SlowLogEntry>> GetSlowLog(string connectionId, int count)
    {
        var server = _connections[connectionId].GetServer();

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
                ClientName = fields.Length > 5 ? (string)fields[5] : null
            });
        }

        return entries;
    }

    /// <summary>
    /// The slow log thresholds and current length. The settings come from CONFIG GET, which some
    /// hosted services block; they are then left null.
    /// </summary>
    public async Task<SlowLogSettings> GetSlowLogSettings(string connectionId)
    {
        var server = _connections[connectionId].GetServer();

        var length = (long)await server.ExecuteAsync("SLOWLOG", "LEN");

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

    public Task ResetSlowLog(string connectionId)
    {
        EnsureWritable(connectionId, "SLOWLOG RESET");

        return Logged(connectionId, null, "SLOWLOG", "RESET",
            () => _connections[connectionId].GetServer().ExecuteAsync("SLOWLOG", "RESET"));
    }

    public async Task<Dictionary<string, CommandStatModel>> GetCommandStats(string connectionId)
    {
        var server = _connections[connectionId].GetServer();

        return (await server.InfoAsync("commandstats")).FirstOrDefault()?.ToDictionary(s => s.Key.Remove(0, 8), s => new CommandStatModel(s.Value))
            ?? [];
    }

    /// <summary>
    /// INFO latencystats: each command's p50 / p99 / p99.9 in microseconds. Redis 7+; older servers
    /// and servers that don't track it return nothing.
    /// </summary>
    public async Task<Dictionary<string, LatencyPercentiles>> GetLatencyStats(string connectionId)
    {
        const string prefix = "latency_percentiles_usec_";
        var server = _connections[connectionId].GetServer();

        return (await server.InfoAsync("latencystats")).FirstOrDefault()?
            .Where(s => s.Key.StartsWith(prefix, StringComparison.Ordinal))
            .ToDictionary(s => s.Key[prefix.Length..], s => new LatencyPercentiles(s.Value))
            ?? [];
    }

    public async Task<Dictionary<string, string>> GetConfig(string connectionId)
    {
        var server = _connections[connectionId].GetServer();

        return (await server.ConfigGetAsync()).ToDictionary(s => s.Key, s => s.Value);
    }

    public Task ChangeConfigValue(string name, string value, string connectionId)
    {
        EnsureWritable(connectionId, "CONFIG SET", target: name);

        // Only the name is logged: the value may be a secret such as requirepass or masterauth.
        return Logged(connectionId, null, "CONFIG SET", name,
            () => _connections[connectionId].GetServer().ConfigSetAsync(name, value));
    }

    public ServerCounters GetStatistics(string connectionId)
    {
        var server = _connections[connectionId].GetServer();

        return server.GetCounters();
    }

    public async Task<List<ClientInfo>> GetClients(string connectionId)
    {
        var server = _connections[connectionId].GetServer();

        return [.. await server.ClientListAsync()];
    }

    public Task<long> KillClient(string connectionId, long id)
    {
        EnsureWritable(connectionId, "CLIENT KILL", target: $"id {id}");

        return Logged(connectionId, null, "CLIENT KILL", $"id {id}",
            () => _connections[connectionId].GetServer().ClientKillAsync(id),
            killed => killed > 0 ? "OK" : "No such client");
    }

    public async Task<(IServer Server, DateTime LastSave)> Save(string connectionId, SaveType saveType)
    {
        var server = _connections[connectionId].GetServer();

        var lastSave = await server.LastSaveAsync();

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

        await Logged(connectionId, null, command, null, () => server.SaveAsync(saveType));

        return (server, lastSave);
    }

    private async Task<Dictionary<int, int>> LoadDatabases(string connectionId, CancellationToken ct)
    {
        var databases = new Dictionary<int, int>();

        var conModel = _connections[connectionId];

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
