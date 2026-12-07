using KeyvalusStudio.Core.Configuration;
using KeyvalusStudio.Core.Enums;
using KeyvalusStudio.Core.Models;
using StackExchange.Redis;
using System.Diagnostics;

namespace KeyvalusStudio.Core.Redis;

public partial class RedisCommunicator : IRedisService
{
    private Dictionary<string, ConnectionModel> _connections;

    private static RedisCommunicator _instance;

    public static RedisCommunicator Instance => _instance ??= new RedisCommunicator();

    public event EventHandler<Log> LogEvent;

    private RedisCommunicator()
    {
        _connections = [];
    }

    private void RiseLogEvent(Log e)
    {
        var handler = LogEvent;
        handler?.Invoke(this, e);
    }

    /// <summary>
    /// Writes one entry to the Output window. Public for dialogs that run bulk work on the database
    /// directly (delete, move, migrate, set TTL by pattern) and report a single summary line.
    /// </summary>
    public void LogOperation(string connectionId, int? databaseId, string command, string target, string result,
        TimeSpan? duration = null, bool failed = false)
    {
        ConnectionModel conn = null;
        _connections?.TryGetValue(connectionId ?? "", out conn);

        RiseLogEvent(new Log
        {
            Connection = conn?.Name,
            Endpoint = conn?.ConnectionString,
            Database = databaseId,
            Command = command,
            Target = target,
            Result = result,
            Duration = duration,
            Failed = failed
        });
    }

    /// <summary>
    /// Runs a command and logs it once its result is known: <paramref name="describe"/> turns the
    /// result into the entry's text ("OK" when null), and an exception is logged as a failure and
    /// rethrown. Cancellation is not logged; the user asked for it.
    /// </summary>
    private async Task<T> Logged<T>(string connectionId, int? databaseId, string command, string target,
        Func<Task<T>> action, Func<T, string> describe = null)
    {
        var stopwatch = Stopwatch.StartNew();

        T result;

        try
        {
            result = await action();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            LogOperation(connectionId, databaseId, command, target, ErrorText(ex), stopwatch.Elapsed, failed: true);
            throw;
        }

        LogOperation(connectionId, databaseId, command, target, describe?.Invoke(result) ?? "OK", stopwatch.Elapsed);

        return result;
    }

    private Task Logged(string connectionId, int? databaseId, string command, string target, Func<Task> action)
    {
        return Logged(connectionId, databaseId, command, target, async () =>
        {
            await action();
            return true;
        });
    }

    /// <summary>
    /// The part of an error worth a log line. StackExchange.Redis appends a long block of client
    /// diagnostics (queue sizes, thread-pool counters, ...) to connection and timeout errors; the
    /// dialog that reports the error still shows all of it.
    /// </summary>
    public static string ErrorText(Exception ex)
    {
        switch (ex)
        {
            case RedisConnectionException connection:
                return connection.FailureType == ConnectionFailureType.UnableToConnect
                    ? "Could not connect to the server"
                    : $"Connection error ({connection.FailureType})";

            case RedisTimeoutException timeout:
            {
                // "Timeout performing SET (5000ms), next: ..., inst: ..." -> "Timeout performing SET (5000ms)"
                var end = timeout.Message.IndexOf(", ", StringComparison.Ordinal);
                return end > 0 ? timeout.Message[..end] : timeout.Message;
            }

            default:
                return ex.Message;
        }
    }

    private static string Count(long count, string singular, string plural = null)
    {
        return $"{count:N0} {(count == 1 ? singular : plural ?? singular + "s")}";
    }

    public void InitConnections(Dictionary<string, ConnectionModel> connections)
    {
        _connections = connections;
    }

    public IEnumerable<ConnectionModel> ImportConnections(List<ConnectionModel> connections)
    {
        var loadedConnections = new List<ConnectionModel>();

        // Callers pass the connections already in file order. Each one is appended after the
        // existing list, like AddConnection does. Keeping the file's Index produced duplicates (RDM
        // imports were all 0), which scrambled the order and could make ReorderConnections look up
        // a missing entry and throw.
        foreach (var item in connections)
        {
            item.Id = Guid.NewGuid().ToString();
            item.Index = _connections.Count;

            // An older export may lack timeouts; 0 would fail every connection immediately.
            if (item.ConnectionTimeOut <= 0)
            {
                item.ConnectionTimeOut = 10;
            }

            if (item.ExecutionTimeOut <= 0)
            {
                item.ExecutionTimeOut = 60;
            }

            if (_connections.TryAdd(item.Id, item))
            {
                loadedConnections.Add(item);
            }
        }

        return loadedConnections;
    }

    public bool AddConnection(ConnectionModel connectionModel)
    {
        if (_connections.ContainsKey(connectionModel.Id))
        {
            return false;
        }

        connectionModel.Index = _connections.Count;

        _connections.Add(connectionModel.Id, connectionModel);

        return true;
    }

    public bool EditConnection(ConnectionModel connectionModel)
    {
        if (!_connections.Remove(connectionModel.Id, out var oldValue))
        {
            return false;
        }

        connectionModel.Index = oldValue.Index;
        connectionModel.LastUsed = oldValue.LastUsed;
        connectionModel.Pinned = oldValue.Pinned;

        _connections.Add(connectionModel.Id, connectionModel);

        // The edited settings live in a new model; close the old one's multiplexer, SSH tunnel and
        // client certificate, which nothing can reach any more.
        if (!ReferenceEquals(oldValue, connectionModel))
        {
            oldValue.Disconnect();
        }

        return true;
    }

    public void RemoveConnection(string connectionName)
    {
        var conn = _connections[connectionName];

        var collection = _connections.Where(s => s.Value.Index > conn.Index);

        foreach (var item in collection)
        {
            item.Value.Index--;
        }

        _connections.Remove(connectionName);

        conn.Disconnect();
    }

    public bool IsReadOnly(string connectionId)
    {
        return connectionId is not null && _connections.TryGetValue(connectionId, out var conn) && conn.ReadOnly;
    }

    /// <summary>
    /// Refuses a change on a read-only connection before anything reaches the server, and logs
    /// the refusal so it shows up in the Output window next to everything else.
    /// </summary>
    public void EnsureWritable(string connectionId, string command, int? databaseId = null, string target = null)
    {
        if (!IsReadOnly(connectionId))
        {
            return;
        }

        var name = _connections[connectionId].Name;

        LogOperation(connectionId, databaseId, command, target, "Blocked: read-only connection", failed: true);

        throw new ReadOnlyConnectionException(name, command);
    }

    public ConnectionModel GetConnection(string connectionId)
    {
        return _connections[connectionId];
    }

    public IReadOnlyList<ConnectionModel> GetConnections()
    {
        return [.. _connections.Values];
    }

    public void ReorderConnections(string connectionName, int newIndex)
    {
        var conn = _connections[connectionName];

        var connInNewIndex = _connections.FirstOrDefault(s => s.Value.Index == newIndex);

        // FirstOrDefault on a dictionary yields a default pair (null key) when no connection holds
        // that index, and TryGetValue(null) throws.
        if (connInNewIndex.Key is not null && _connections.TryGetValue(connInNewIndex.Key, out var connection))
        {
            connection.Index = conn.Index;
        }

        conn.Index = newIndex;
    }

    public DisconnectResult CloseConnection(string connectionName)
    {
        var conn = GetConnection(connectionName);

        var wasConnected = conn.IsConnected;

        // Dispose even when not connected: a multiplexer that lost its server keeps retrying in the
        // background until it is disposed.
        conn.Disconnect();

        LogOperation(connectionName, null, "DISCONNECT", null, wasConnected ? "OK" : "Was not connected");

        return wasConnected ? DisconnectResult.Disconnected : DisconnectResult.AlreadyDisconnected;
    }
}
