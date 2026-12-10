using System.Net;
using KeyvalusStudio.App.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using KeyvalusStudio.Core.Enums;
using KeyvalusStudio.Core.Redis;
using StackExchange.Redis;

namespace KeyvalusStudio.App.ViewModels.Dialogs;

/// <summary>
/// Copy Keys to another Database: the keys of a database (by pattern), a folder
/// or a key go to another database of the same connection (MOVE, which skips keys the target
/// already has) or to another connection (MIGRATE, copying or moving and replacing).
/// </summary>
public sealed partial class CopyDatabaseDialogViewModel : BulkKeysDialogViewModel
{
    [ObservableProperty] private ConnectionChoice _connection;
    [ObservableProperty] private IReadOnlyList<ComboItem> _databases = [];
    [ObservableProperty] private ComboItem _database;
    [ObservableProperty] private IReadOnlyList<ComboItem> _actions = [];
    [ObservableProperty] private ComboItem _action;
    [ObservableProperty] private string _actionHint;

    public IReadOnlyList<ConnectionChoice> Connections { get; }

    private bool SameServer => Connection?.Id == Target.ConnectionId;

    public CopyDatabaseDialogViewModel(KeysTarget target, IDialogService dialogs) : base(target, dialogs)
    {
        Title = "Copy Keys to another Database";

        // A key's name is taken literally here (it is a SCAN pattern).
        if (target.Kind == NodeKind.Key && target.KeyName is { } keyName)
        {
            KeyPattern = RedisPattern.Escape(keyName);
        }

        Connections = ConnectionChoice.All();
        Connection = Connections.FirstOrDefault(c => c.Id == target.ConnectionId);
    }

    protected override async Task<bool> OnConfirmAsync()
    {
        if (!CheckPattern())
        {
            return false;
        }

        if (Connection is not { } connection || Database is not { } database || Action is not { } action)
        {
            Error = "Choose the connection and database to copy to.";
            return false;
        }

        var sameServer = SameServer;
        var options = (MigrateOptions)action.Id;
        var copies = !sameServer && options.HasFlag(MigrateOptions.Copy);
        var command = sameServer ? "MOVE" : "MIGRATE";
        var destination = sameServer ? $"db{database.Id}" : $"{connection.Name} db{database.Id}";

        IsEditable = false;

        try
        {
            // Every variant writes the target; MOVE and a plain MIGRATE also take the keys out of the source.
            RedisCommunicator.Instance.EnsureWritable(connection.Id, command, database.Id, KeyPattern);

            if (sameServer)
            {
                await RunOnPatternAsync(command,
                    // MOVE does nothing when the key already exists in the target database.
                    (db, key) => db.KeyMoveAsync(key, database.Id),
                    (moved, total) => moved == total
                        ? $"OK, {moved:N0} keys moved"
                        : $"OK, {moved:N0} keys moved, {total - moved:N0} skipped (already in {destination})",
                    $"{KeyPattern} → {destination}");
            }
            else
            {
                var target = RedisCommunicator.Instance.GetConnection(connection.Id);

                if (target.ServiceName is not null)
                {
                    throw new InvalidOperationException("Key Migration on Sentinel cluster is not possible!");
                }

                // MIGRATE runs on the source server, which would be sent this machine's end of the
                // tunnel (127.0.0.1:<local port>) and connect to its own localhost instead.
                if (target.UseSshTunnel)
                {
                    throw new InvalidOperationException("Keys cannot be migrated to a connection that uses an SSH tunnel: the source server cannot reach it through this computer's tunnel.");
                }

                // A cluster target: each key goes to the node that owns its hash slot, as the cluster announces it.
                var (server, cluster) = await Task.Run(() =>
                {
                    var s = target.GetServer();
                    return (s, target.IsCluster ? s.ClusterConfiguration : null);
                });

                await RunOnPatternAsync(command, async (db, key) =>
                {
                    var endPoint = cluster?.GetBySlot(key)?.EndPoint ?? server.EndPoint;
                    var (host, port) = endPoint switch
                    {
                        DnsEndPoint dns => (dns.Host, dns.Port),
                        IPEndPoint ip => (ip.Address.ToString(), ip.Port),
                        _ => throw new NotSupportedException($"Unsupported target endpoint: {endPoint}")
                    };

                    if (string.IsNullOrEmpty(target.Password))
                    {
                        await db.KeyMigrateAsync(key, endPoint, database.Id, target.ExecutionTimeOut * 1000, options);
                    }
                    else
                    {
                        // KeyMigrateAsync cannot pass credentials; MIGRATE ... AUTH needs Redis 4.0.7+.
                        // MIGRATE's timeout is in milliseconds; the connection's is in seconds.
                        // The key as a RedisKey, so on a cluster source MIGRATE goes to the node that holds it.
                        var args = new List<object> { host, port, key, database.Id, target.ExecutionTimeOut * 1000 };

                        if (options.HasFlag(MigrateOptions.Copy))
                        {
                            args.Add("COPY");
                        }

                        if (options.HasFlag(MigrateOptions.Replace))
                        {
                            args.Add("REPLACE");
                        }

                        args.Add("AUTH");
                        args.Add(target.Password);

                        await db.ExecuteAsync("MIGRATE", [.. args]);
                    }

                    return true;
                },
                (done, _) => $"OK, {done:N0} keys {(copies ? "copied" : "moved")}",
                $"{KeyPattern} → {destination}",
                sourceWritable: !copies,
                // MIGRATE blocks the source server while it transfers a key: one at a time
                batchSize: 1);
            }
        }
        catch
        {
            IsEditable = true;
            throw;
        }

        return Finish();
    }

    /// <summary>The target connection's databases (the source's own one left out) and the actions it allows.</summary>
    async partial void OnConnectionChanged(ConnectionChoice value)
    {
        Databases = [];
        Database = null;

        if (value is null)
        {
            return;
        }

        if (SameServer)
        {
            Actions = [new((int)MigrateType.Copy, "Move")];
            ActionHint = "On the same connection copy works like move, and a key that exists in the destination database is left alone.";
        }
        else
        {
            Actions = [new((int)MigrateType.Copy, "Copy"), new((int)MigrateType.MoveAndReplace, "Move And Replace")];
            ActionHint = null;
        }

        Action = Actions[0];

        try
        {
            // Reading the count can open the connection, which blocks.
            var count = await Task.Run(() => RedisCommunicator.Instance.GetDatabasesCount(value.Id));

            if (Connection != value)
            {
                return;
            }

            Databases =
            [
                .. Enumerable.Range(0, count)
                    .Where(i => !(value.Id == Target.ConnectionId && i == Target.DatabaseId))
                    .Select(i => new ComboItem(i, $"db{i}"))
            ];

            Database = Databases.FirstOrDefault();

            if (Databases.Count == 0)
            {
                // A cluster (database 0 only) copied to itself.
                Error = $"{value.Name} has no other database to copy to: a Redis Cluster has database 0 only.";
            }
            else if (Error?.EndsWith("database 0 only.") == true)
            {
                Error = null;
            }
        }
        catch (Exception ex)
        {
            Error = $"The databases of {value.Name} could not be read: {RedisCommunicator.ErrorText(ex)}";
        }
    }
}
