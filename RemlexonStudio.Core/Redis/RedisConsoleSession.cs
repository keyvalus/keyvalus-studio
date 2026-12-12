using RemlexonStudio.Core.Configuration;
using StackExchange.Redis;
using System.Text;

namespace RemlexonStudio.Core.Redis;

/// <summary>
/// Runs console commands through StackExchange.Redis, replacing the bundled redis-cli.exe.
/// </summary>
/// <remarks>
/// <para>
/// Commands go over the connection the rest of the app uses, so SSH tunnels, TLS and the saved
/// password all apply, and the password never appears on a command line.
/// </para>
/// <para>
/// That connection is shared, which shapes a few commands:
/// <list type="bullet">
/// <item>SELECT is handled here: the session keeps its own database number.</item>
/// <item>Blocking commands (BLPOP, XREAD ... BLOCK, WAIT, ...) would stall every other request,
/// so each runs on its own short-lived connection that is dropped when it finishes or is
/// interrupted.</item>
/// <item>SUBSCRIBE/PSUBSCRIBE use the library's pub/sub; messages arrive through
/// <see cref="MessageReceived"/> until <see cref="StopListeningAsync"/>.</item>
/// <item>MONITOR, transactions (MULTI/EXEC/WATCH) and connection-state commands (AUTH, HELLO,
/// QUIT, RESET) cannot work on a shared connection and are refused with an explanation.</item>
/// </list>
/// </para>
/// </remarks>
public sealed class RedisConsoleSession(string connectionId, int database) : IDisposable
{
    /// <summary>Longest a blocking command with no timeout ("BLPOP key 0") is allowed to wait.</summary>
    private static readonly TimeSpan MaxBlockingWait = TimeSpan.FromHours(1);

    private static readonly HashSet<string> BlockingCommands = new(StringComparer.OrdinalIgnoreCase)
    {
        "BLPOP", "BRPOP", "BRPOPLPUSH", "BLMOVE", "BLMPOP", "BZPOPMIN", "BZPOPMAX", "BZMPOP", "WAIT", "WAITAOF"
    };

    private static readonly Dictionary<string, string> RefusedCommands = new(StringComparer.OrdinalIgnoreCase)
    {
        ["MULTI"] = "Transactions (MULTI/EXEC/WATCH) are not supported in this console.",
        ["EXEC"] = "Transactions (MULTI/EXEC/WATCH) are not supported in this console.",
        ["DISCARD"] = "Transactions (MULTI/EXEC/WATCH) are not supported in this console.",
        ["WATCH"] = "Transactions (MULTI/EXEC/WATCH) are not supported in this console.",
        ["UNWATCH"] = "Transactions (MULTI/EXEC/WATCH) are not supported in this console.",
        ["MONITOR"] = "MONITOR is not supported in this console.",
        ["AUTH"] = "The console uses the connection's saved credentials; edit the connection to change them.",
        ["HELLO"] = "The console uses the connection's protocol settings.",
        ["QUIT"] = "Close the console panel instead.",
        ["RESET"] = "RESET is not supported on the shared connection.",
        ["SYNC"] = "Replication commands are not supported in this console.",
        ["PSYNC"] = "Replication commands are not supported in this console.",
        ["REPLCONF"] = "Replication commands are not supported in this console.",
    };

    /// <summary>
    /// Commands a read-only connection refuses although the server does not flag them "write":
    /// admin commands that change the server, and scripts, which can write whatever they like.
    /// A null set refuses every form of the command; otherwise only the listed subcommands.
    /// </summary>
    private static readonly Dictionary<string, HashSet<string>> ReadOnlyRefused = new(StringComparer.OrdinalIgnoreCase)
    {
        ["SHUTDOWN"] = null, ["DEBUG"] = null, ["SAVE"] = null, ["REPLICAOF"] = null, ["SLAVEOF"] = null,
        ["FAILOVER"] = null, ["EVAL"] = null, ["EVALSHA"] = null, ["FCALL"] = null,
        ["CONFIG"] = new(StringComparer.OrdinalIgnoreCase) { "SET", "REWRITE", "RESETSTAT" },
        ["CLIENT"] = new(StringComparer.OrdinalIgnoreCase) { "KILL", "PAUSE", "UNPAUSE", "NO-EVICT", "NO-TOUCH" },
        ["SLOWLOG"] = new(StringComparer.OrdinalIgnoreCase) { "RESET" },
        ["LATENCY"] = new(StringComparer.OrdinalIgnoreCase) { "RESET" },
        ["SCRIPT"] = new(StringComparer.OrdinalIgnoreCase) { "FLUSH", "KILL", "LOAD" },
        ["FUNCTION"] = new(StringComparer.OrdinalIgnoreCase) { "DELETE", "FLUSH", "KILL", "LOAD", "RESTORE" },
        ["ACL"] = new(StringComparer.OrdinalIgnoreCase) { "SETUSER", "DELUSER", "LOAD", "SAVE" },
        ["MODULE"] = new(StringComparer.OrdinalIgnoreCase) { "LOAD", "LOADEX", "UNLOAD" },
        ["CLUSTER"] = new(StringComparer.OrdinalIgnoreCase)
        {
            "ADDSLOTS", "ADDSLOTSRANGE", "DELSLOTS", "DELSLOTSRANGE", "FAILOVER", "FORGET", "MEET", "REPLICATE",
            "RESET", "SETSLOT", "FLUSHSLOTS", "SET-CONFIG-EPOCH", "BUMPEPOCH", "SAVECONFIG"
        },
        ["MEMORY"] = new(StringComparer.OrdinalIgnoreCase) { "PURGE" },
    };

    /// <summary>Whether the server flags a command "write", from COMMAND INFO; asked once per command.</summary>
    private readonly Dictionary<string, bool> _writeCommands = new(StringComparer.OrdinalIgnoreCase);

    private readonly List<(RedisChannel Channel, Action<RedisChannel, RedisValue> Handler)> _subscriptions = [];
    private readonly Lock _subscriptionsLock = new();

    /// <summary>Container commands, whose first argument is a subcommand worth showing (CONFIG GET, CLIENT LIST).</summary>
    private static readonly HashSet<string> ContainerCommands = new(StringComparer.OrdinalIgnoreCase)
    {
        "ACL", "CLIENT", "CLUSTER", "COMMAND", "CONFIG", "FUNCTION", "LATENCY", "MEMORY", "MODULE", "OBJECT",
        "PUBSUB", "SCRIPT", "SLOWLOG", "XGROUP", "XINFO"
    };

    /// <summary>Raised on a library thread for every pub/sub message while listening.</summary>
    public event Action<string> MessageReceived;

    public int Database { get; private set; } = Math.Max(0, database);

    public bool IsListening => HasSubscriptions();

    /// <summary>
    /// On a Redis Cluster the node (host:port) keyless commands go to: the first primary until NODE picks
    /// another. Null on a server that isn't a cluster, and until the first command has run.
    /// </summary>
    public string ClusterNode { get; private set; }

    /// <summary>The node NODE picked; null for the first primary.</summary>
    private string _node;

    /// <summary>Whether a command (or "container|subcommand") takes no key, from COMMAND INFO; asked once each.</summary>
    private readonly Dictionary<string, bool> _keyless = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Looked up on every command, so an edited connection (which is a new model) is picked up and
    /// the console never reconnects a model that was replaced.
    /// </summary>
    private ConnectionModel Connection => RedisCommunicator.Instance.GetConnection(connectionId);

    /// <summary>Runs one console line.</summary>
    /// <param name="line"></param>
    /// <param name="ct">Cancels a blocking command (dropping its connection) or abandons waiting
    /// for any other command.</param>
    public async Task<ConsoleReply> ExecuteAsync(string line, CancellationToken ct)
    {
        if (!RedisCommandLine.TryParse(line, out var args, out var parseError))
        {
            return new ConsoleReply(parseError, true);
        }

        if (args.Count == 0)
        {
            return new ConsoleReply(string.Empty, false);
        }

        var command = Encoding.UTF8.GetString(args[0]);
        var rest = args.Skip(1).ToList();

        // Every command that got past parsing gets one Output line, like the rest of the app's work.
        var database = Database;
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        try
        {
            var (reply, result) = await RunAsync(command, rest, ct);

            LogCommand(command, rest, database, reply, result, stopwatch.Elapsed);

            return reply;
        }
        catch (OperationCanceledException)
        {
            RedisCommunicator.Instance.LogOperation(connectionId, database, command.ToUpperInvariant(), DescribeArguments(command, rest),
                "Interrupted", stopwatch.Elapsed);
            throw;
        }
    }

    /// <summary>Unsubscribes everything this console subscribed to.</summary>
    public async Task StopListeningAsync()
    {
        List<(RedisChannel Channel, Action<RedisChannel, RedisValue> Handler)> subscriptions;

        lock (_subscriptionsLock)
        {
            subscriptions = [.. _subscriptions];
            _subscriptions.Clear();
        }

        if (subscriptions.Count == 0)
        {
            return;
        }

        var subscriber = Connection.GetConnection().GetSubscriber();

        foreach (var (channel, handler) in subscriptions)
        {
            try
            {
                await subscriber.UnsubscribeAsync(channel, handler);
            }
            catch (RedisException)
            {
                // The connection may be gone; nothing is left to unsubscribe from then.
            }
        }
    }

    public void Dispose()
    {
        // Best effort: drop this console's subscriptions with it.
        _ = StopListeningAsync().ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
    }

    /// <returns>The reply to show, and the server's raw result when the command went to the server.</returns>
    private async Task<(ConsoleReply Reply, RedisResult Result)> RunAsync(string command, List<byte[]> rest, CancellationToken ct)
    {
        try
        {
            if (RefusedCommands.TryGetValue(command, out var reason))
            {
                return (ConsoleReply.Error(reason), null);
            }

            if (Connection.ReadOnly && await ReadOnlyRefusalAsync(command, rest) is { } refusal)
            {
                return (ConsoleReply.Error(refusal), null);
            }

            var cluster = Connection.IsCluster;
            ClusterNode = cluster ? (_node ?? ConnectionModel.NodeName(Connection.GetServer().EndPoint)) : null;

            if (cluster)
            {
                // Even when the connection names another database: a cluster has only 0.
                Database = 0;
            }

            switch (command.ToUpperInvariant())
            {
                case "SELECT":
                    return (Select(rest), null);
                case "NODE":
                    return (SelectNode(rest), null);
                case "SUBSCRIBE":
                    return (await SubscribeAsync(rest, isPattern: false), null);
                case "PSUBSCRIBE":
                    return (await SubscribeAsync(rest, isPattern: true), null);
                case "UNSUBSCRIBE":
                case "PUNSUBSCRIBE":
                    await StopListeningAsync();
                    return (new ConsoleReply("(unsubscribed)", false), null);
            }

            // A cluster: keyed commands go to the node owning the key's slot (the library routes them),
            // keyless ones (INFO, DBSIZE, CONFIG GET, ...) to the console's target node.
            var result = IsBlocking(command, rest)
                ? await ExecuteBlockingAsync(command, rest, ct)
                : cluster && await IsKeylessAsync(command, rest)
                    ? await WithCancellation(Connection.GetNode(ClusterNode).ExecuteAsync(command, ToArgs(rest)), ct)
                    : await WithCancellation(Connection.GetConnection().GetDatabase(Database).ExecuteAsync(command, ToArgs(rest)), ct);

            return (new ConsoleReply(RedisReplyFormatter.Format(result), RedisReplyFormatter.IsError(result)), result);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (RedisServerException ex)
        {
            // The server's own error text, e.g. "ERR unknown command 'FOO'" or "WRONGTYPE ...".
            return (ConsoleReply.Error(ex.Message), null);
        }
        catch (Exception ex) when (ex is RedisException or InvalidOperationException or ArgumentException)
        {
            return (ConsoleReply.Error(RedisCommunicator.ErrorText(ex)), null);
        }
    }

    /// <summary>
    /// What the Output line shows as the target: the key (first argument), or for a container
    /// command its subcommand and first argument. Values are left out on purpose: "CONFIG SET
    /// requirepass ..." or "SET token ..." would otherwise write secrets to the log.
    /// </summary>
    private static string DescribeArguments(string command, List<byte[]> args)
    {
        var take = ContainerCommands.Contains(command) ? 2 : 1;

        return args.Count == 0
            ? null
            : string.Join(" ", args.Take(take).Select(RedisCommandLine.Quote));
    }

    private void LogCommand(string command, List<byte[]> args, int database, ConsoleReply reply, RedisResult result, TimeSpan duration)
    {
        string text;

        if (reply.IsError)
        {
            text = reply.Text.StartsWith("(error) ", StringComparison.Ordinal) ? reply.Text[8..] : reply.Text;
        }
        else if (result is null)
        {
            // Handled here rather than by the server (SELECT, SUBSCRIBE): the reply says it all.
            text = reply.Text.Split('\n')[0].Trim();
        }
        else
        {
            text = DescribeResult(result);
        }

        RedisCommunicator.Instance.LogOperation(connectionId, database, command.ToUpperInvariant(), DescribeArguments(command, args),
            text, duration, failed: reply.IsError);
    }

    /// <summary>A short summary of a reply: "OK", "(integer) 5", "OK, 120 bytes", "OK, 12 items", "(nil)".</summary>
    private static string DescribeResult(RedisResult result)
    {
        if (result.IsNull)
        {
            return "(nil)";
        }

        return result.Resp2Type switch
        {
            ResultType.Integer => $"(integer) {(long)result}",
            ResultType.SimpleString => (string)result is { Length: <= 60 } simple ? simple : "OK",
            ResultType.BulkString => $"OK, {((byte[])result)?.Length ?? 0:N0} bytes",
            ResultType.Array => $"OK, {result.Length:N0} {(result.Length == 1 ? "item" : "items")}",
            _ => "OK"
        };
    }

    /// <summary>
    /// Why a command may not run on a read-only connection, or null when it may. Uses the server's
    /// own "write" flag (COMMAND INFO), so new or module commands are judged correctly too.
    /// </summary>
    private async Task<string> ReadOnlyRefusalAsync(string command, List<byte[]> args)
    {
        var name = command.ToUpperInvariant();
        var refusal = $"\"{Connection.Name}\" is a read-only connection, so {name} was not run.";

        if (ReadOnlyRefused.TryGetValue(name, out var subcommands))
        {
            var subcommand = args.Count > 0 ? Encoding.UTF8.GetString(args[0]) : null;

            if (subcommands is null || (subcommand is not null && subcommands.Contains(subcommand)))
            {
                return subcommands is null ? refusal : $"\"{Connection.Name}\" is a read-only connection, so {name} {subcommand.ToUpperInvariant()} was not run.";
            }

            return null;
        }

        if (!_writeCommands.TryGetValue(name, out var isWrite))
        {
            try
            {
                var info = await Connection.GetConnection().GetDatabase(Database).ExecuteAsync("COMMAND", "INFO", name);

                // [[name, arity, [flags...], ...]]; a null entry means the server does not know the
                // command, which it will report itself.
                var entry = info.Resp2Type == ResultType.Array && info.Length > 0 ? info[0] : null;
                var flags = entry is { IsNull: false, Length: > 2 } ? (RedisResult[])entry[2] : [];

                if (flags != null)
                {
                    isWrite = flags.Any(f => string.Equals((string)f, "write", StringComparison.OrdinalIgnoreCase));
                }
            }
            catch (RedisServerException)
            {
                return $"{refusal} The server would not say whether it changes data (COMMAND INFO failed).";
            }

            _writeCommands[name] = isWrite;
        }

        return isWrite ? refusal : null;
    }

    /// <summary>
    /// NODE: lists the cluster's nodes, the target marked; NODE host:port makes that node the target of keyless
    /// commands. Not a Redis command: the console's own, like SELECT.
    /// </summary>
    private ConsoleReply SelectNode(List<byte[]> args)
    {
        if (ClusterNode is null)
        {
            return ConsoleReply.Error("NODE picks a node of a Redis Cluster; this server isn't one.");
        }

        var nodes = Connection.GetNodes();

        if (args.Count == 0)
        {
            var lines = nodes.Select((s, i) =>
            {
                var name = ConnectionModel.NodeName(s.EndPoint);
                return $"{i + 1}) {name}{(s.IsReplica ? " (replica)" : "")}{(name == ClusterNode ? "  <- keyless commands go here" : "")}";
            });

            return new ConsoleReply(string.Join(Environment.NewLine, lines), false);
        }

        var wanted = Encoding.UTF8.GetString(args[0]);

        // By address, or by its number in the list.
        var node = int.TryParse(wanted, out var number) && number >= 1 && number <= nodes.Count
            ? nodes[number - 1]
            : nodes.FirstOrDefault(s => string.Equals(ConnectionModel.NodeName(s.EndPoint), wanted, StringComparison.OrdinalIgnoreCase));

        if (args.Count > 1 || node is null)
        {
            return ConsoleReply.Error($"ERR unknown node '{wanted}'. NODE lists the cluster's nodes.");
        }

        _node = ConnectionModel.NodeName(node.EndPoint);
        ClusterNode = _node;

        return new ConsoleReply("OK", false);
    }

    /// <summary>
    /// Whether a command takes no key, from COMMAND INFO (asked once per command or subcommand): no first key and
    /// no "movablekeys" flag (EVAL, XREAD, ZUNION find their keys elsewhere, so they count as keyed).
    /// </summary>
    private async Task<bool> IsKeylessAsync(string command, List<byte[]> args)
    {
        var name = ContainerCommands.Contains(command) && args.Count > 0
            ? $"{command}|{Encoding.UTF8.GetString(args[0])}".ToLowerInvariant()
            : command.ToLowerInvariant();

        if (_keyless.TryGetValue(name, out var keyless))
        {
            return keyless;
        }

        try
        {
            var info = await Connection.GetServer().ExecuteAsync("COMMAND", "INFO", name);
            var entry = info.Resp2Type == ResultType.Array && info.Length > 0 ? info[0] : null;

            if (entry is not { IsNull: false, Length: > 3 } && name.Contains('|'))
            {
                // Before Redis 7 subcommands have no entry of their own: the container's says it.
                info = await Connection.GetServer().ExecuteAsync("COMMAND", "INFO", command.ToLowerInvariant());
                entry = info.Resp2Type == ResultType.Array && info.Length > 0 ? info[0] : null;
            }

            if (entry is not { IsNull: false, Length: > 3 })
            {
                // Unknown to the server: let the library send it; the server will say so.
                return false;
            }

            var flags = (RedisResult[])entry[2] ?? [];
            keyless = (int)entry[3] == 0 &&
                      !flags.Any(f => string.Equals((string)f, "movablekeys", StringComparison.OrdinalIgnoreCase));
        }
        catch (RedisServerException)
        {
            keyless = false;
        }

        _keyless[name] = keyless;

        return keyless;
    }

    private ConsoleReply Select(List<byte[]> args)
    {
        if (args.Count != 1 || !int.TryParse(Encoding.UTF8.GetString(args[0]), out var index))
        {
            return ConsoleReply.Error("ERR value is not an integer or out of range");
        }

        // A cluster has database 0 only.
        var count = ClusterNode is null ? Connection.GetServer().DatabaseCount : 1;

        if (index < 0 || index >= count)
        {
            return ConsoleReply.Error("ERR DB index is out of range");
        }

        Database = index;

        return new ConsoleReply("OK", false);
    }

    private static bool IsBlocking(string command, List<byte[]> args)
    {
        if (BlockingCommands.Contains(command))
        {
            return true;
        }

        // XREAD / XREADGROUP only block when given BLOCK.
        return (command.Equals("XREAD", StringComparison.OrdinalIgnoreCase) ||
                command.Equals("XREADGROUP", StringComparison.OrdinalIgnoreCase)) &&
               args.Any(a => Encoding.UTF8.GetString(a).Equals("BLOCK", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Runs a blocking command on a connection of its own, so it holds up nothing else, and drops
    /// that connection when done; interrupting drops it early, which also ends the wait on the
    /// server.
    /// </summary>
    private async Task<RedisResult> ExecuteBlockingAsync(string command, List<byte[]> args, CancellationToken ct)
    {
        var connection = await Connection.ConnectDedicatedAsync(MaxBlockingWait);

        try
        {
            // Disposing the connection ends the server-side wait at once.
            await using var _ = ct.Register(connection.Dispose);

            var task = connection.GetDatabase(Database).ExecuteAsync(command, ToArgs(args));

            try
            {
                return await task;
            }
            catch (Exception) when (ct.IsCancellationRequested)
            {
                throw new OperationCanceledException(ct);
            }
        }
        finally
        {
            await connection.DisposeAsync();
        }
    }

    /// <summary>
    /// Stops waiting when <paramref name="ct"/> fires. The command itself cannot be recalled from
    /// the shared connection; it finishes (or times out) on its own and its result is dropped.
    /// </summary>
    private static async Task<RedisResult> WithCancellation(Task<RedisResult> task, CancellationToken ct)
    {
        if (!ct.CanBeCanceled)
        {
            return await task;
        }

        var canceled = Task.Delay(Timeout.Infinite, ct);

        if (await Task.WhenAny(task, canceled) == task)
        {
            return await task;
        }

        // Observe the abandoned command so its eventual failure is not reported as unobserved.
        _ = task.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);

        throw new OperationCanceledException(ct);
    }

    private async Task<ConsoleReply> SubscribeAsync(List<byte[]> args, bool isPattern)
    {
        if (args.Count == 0)
        {
            return ConsoleReply.Error($"ERR wrong number of arguments for '{(isPattern ? "psubscribe" : "subscribe")}' command");
        }

        var subscriber = Connection.GetConnection().GetSubscriber();
        var sb = new StringBuilder();
        var kind = isPattern ? "psubscribe" : "subscribe";

        foreach (var arg in args)
        {
            var name = Encoding.UTF8.GetString(arg);
            var channel = isPattern ? RedisChannel.Pattern(name) : RedisChannel.Literal(name);

            Action<RedisChannel, RedisValue> handler = isPattern
                ? (actual, message) => OnMessage(FormatList("pmessage", Quote(name), Quote(actual.ToString()), RedisReplyFormatter.Quote(message)))
                : (_, message) => OnMessage(FormatList("message", Quote(name), RedisReplyFormatter.Quote(message)));

            await subscriber.SubscribeAsync(channel, handler);

            int count;

            lock (_subscriptionsLock)
            {
                _subscriptions.Add((channel, handler));
                count = _subscriptions.Count;
            }

            if (sb.Length > 0)
            {
                sb.AppendLine();
            }

            sb.Append(FormatList(kind, Quote(name), $"(integer) {count}"));
        }

        sb.Insert(0, "Reading messages... (press Esc to stop)" + Environment.NewLine);

        return new ConsoleReply(sb.ToString(), false, StartedListening: true);
    }

    private void OnMessage(string text)
    {
        MessageReceived?.Invoke(text);
    }

    private bool HasSubscriptions()
    {
        lock (_subscriptionsLock)
        {
            return _subscriptions.Count > 0;
        }
    }

    private static string Quote(string value)
    {
        return RedisReplyFormatter.Quote(Encoding.UTF8.GetBytes(value));
    }

    private static string FormatList(params string[] items)
    {
        return string.Join(Environment.NewLine, items.Select((item, i) => $"{i + 1}) {item}"));
    }

    private static object[] ToArgs(List<byte[]> args)
    {
        return [.. args];
    }
}
