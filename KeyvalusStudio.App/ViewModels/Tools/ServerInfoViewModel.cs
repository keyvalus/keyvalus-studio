using KeyvalusStudio.App.Services;
using KeyvalusStudio.App.ViewModels.Dialogs;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KeyvalusStudio.Core.Enums;
using KeyvalusStudio.Core.Models;
using KeyvalusStudio.Core.Models.Rows;
using KeyvalusStudio.Core.Redis;
using StackExchange.Redis;

namespace KeyvalusStudio.App.ViewModels.Tools;

/// <summary>
/// Server Info, one tab per connection and mode: Info (INFO sections on pages, plus command
/// stats), Configuration (CONFIG GET, edited with Config Property), Clients (CLIENT LIST, with
/// Disconnect Client), Statistics (the server's counters and per-command calls, time and latency) and Slow Log (with Reset).
/// </summary>
public sealed partial class ServerInfoViewModel(
    IRedisService redis,
    MainWindowViewModel shell,
    string connectionId,
    ServerInfoOpenMode mode)
    : ToolDocumentViewModel(redis, shell, connectionId)
{
    /// <summary>INFO sections in the order of the Info pages.</summary>
    private static readonly string[] InfoSections = ["Server", "Clients", "Memory", "Persistence", "Stats", "Replication", "CPU", "Cluster", "Keyspace"];

    private readonly bool _readOnly = redis.IsReadOnly(connectionId);

    [ObservableProperty] private IReadOnlyList<InfoPage> _infoPages = [];
    /// <summary>Info's Command Stats and Statistics' command table, busiest first.</summary>
    [ObservableProperty] private IReadOnlyList<CommandStatisticsRow> _commandStats = [];

    /// <summary>Statistics: the counters at the top.</summary>
    [ObservableProperty] private IReadOnlyList<StatCard> _statCards = [];

    /// <summary>Statistics: the server reports latency percentiles (Redis 7+), so their columns show.</summary>
    [ObservableProperty] private bool _hasLatency;

    /// <summary>Statistics: the server reports rejected and failed calls (Redis 6.2+).</summary>
    [ObservableProperty] private bool _hasCallErrors;
    [ObservableProperty] private IReadOnlyList<InfoItem> _configRows = [];
    [ObservableProperty] private IReadOnlyList<ClientInfoRow> _clientRows = [];
    [ObservableProperty] private IReadOnlyList<SlowLogRow> _slowLogRows = [];
    [ObservableProperty] private string _footer = "";
    [ObservableProperty] private string _error;

    public ServerInfoOpenMode Mode { get; } = mode;

    public override string ToolKey => $"{nameof(ServerInfoViewModel)}-{Mode}";

    public override string Title => Mode switch
    {
        ServerInfoOpenMode.Config => $"Server Configuration Settings - {Redis.GetConnection(ConnectionId).Host}",
        ServerInfoOpenMode.Log => $"Slow Log - {ConnectionName}",
        _ => $"Server {Mode} - {ConnectionName}"
    };

    public override string Icon => Icons.Get(Mode switch
    {
        ServerInfoOpenMode.Config => "Config",
        ServerInfoOpenMode.Clients => "Clients",
        ServerInfoOpenMode.Statistics => "Statistics",
        ServerInfoOpenMode.Log => "Log",
        _ => "Info"
    });

    public bool IsInfo => Mode == ServerInfoOpenMode.Info;

    public bool IsConfig => Mode == ServerInfoOpenMode.Config;

    public bool IsClients => Mode == ServerInfoOpenMode.Clients;

    public bool IsStatistics => Mode == ServerInfoOpenMode.Statistics;

    public bool IsSlowLog => Mode == ServerInfoOpenMode.Log;

    public bool CanWrite => !_readOnly;

    private IDialogService Dialogs => Shell.Dialogs;

    [RelayCommand]
    public async Task Refresh()
    {
        Error = null;

        var ok = await Shell.RunBusy($"Loading {Title}...", async () =>
        {
            await LoadNodeChoicesAsync();

            switch (Mode)
            {
                case ServerInfoOpenMode.Info:
                    await LoadInfo();
                    break;
                case ServerInfoOpenMode.Config:
                    ConfigRows =
                    [
                        .. (await RedisCommunicator.Instance.GetConfig(ConnectionId, SelectedNode)).Select(c =>
                            new InfoItem(c.Key, c.Value))
                    ];
                    // On a whole cluster the first primary's values are shown and a change goes to every node.
                    Footer = $"{ConfigRows.Count:N0} parameters. Double-click one (or right-click > Edit) to change it" +
                             (HasNodeChoices && SelectedNode is null ? " on every node of the cluster." : ".");
                    break;
                case ServerInfoOpenMode.Clients:
                    await LoadClients();
                    break;
                case ServerInfoOpenMode.Statistics:
                    await LoadStatistics();
                    break;
                case ServerInfoOpenMode.Log:
                    await LoadSlowLog();
                    break;
            }
        });

        if (!ok)
        {
            Error = Shell.Status;
        }
    }

    protected override void OnSelectedNodeChanged()
    {
        _ = Refresh();
    }

    private async Task LoadInfo()
    {
        var info = await RedisCommunicator.Instance.GetInfo(ConnectionId, SelectedNode);

        InfoPages =
        [
            .. InfoSections.Select(section => new InfoPage(section,
                info.TryGetValue(section, out var values)
                    ? values.Select(v => new InfoItem(v.Key, v.Value)).ToList()
                    : []))
        ];

        await LoadCommandStats(withLatency: false);
    }

    /// <summary>
    /// INFO commandstats (and latencystats when asked and the server has it), busiest first. Info shows
    /// the plain table; Statistics adds the share bar, rejected / failed calls and the percentiles.
    /// </summary>
    private async Task LoadCommandStats(bool withLatency)
    {
        var stats = await RedisCommunicator.Instance.GetCommandStats(ConnectionId, SelectedNode);
        var latency = new Dictionary<string, LatencyPercentiles>();

        if (withLatency)
        {
            try
            {
                latency = await RedisCommunicator.Instance.GetLatencyStats(ConnectionId, SelectedNode);
            }
            catch
            {
                // An older server or a renamed INFO: no percentile columns.
            }
        }

        var total = Math.Max(1, stats.Values.Sum(s => s.Calls));

        CommandStats =
        [
            .. stats
                .OrderByDescending(s => s.Value.Calls)
                .Select(s =>
                {
                    var percentiles = latency.GetValueOrDefault(s.Key);

                    return new CommandStatisticsRow(s.Key.ToUpperInvariant(), s.Value.Calls,
                        s.Value.Calls * 100.0 / total,
                        s.Value.Microseconds / 1000.0, (double)s.Value.MicrosecondsPerCall, s.Value.RejectedCalls,
                        s.Value.FailedCalls,
                        percentiles?.P50, percentiles?.P99, percentiles?.P999);
                })
        ];

        HasLatency = latency.Count > 0;
        HasCallErrors = stats.Values.Any(s => s.RejectedCalls is not null || s.FailedCalls is not null);
    }

    /// <summary>
    /// Server Statistics: the server's counters from INFO as cards, the command table, and this app's own
    /// connection (the client library's counters) in the footer.
    /// </summary>
    private async Task LoadStatistics()
    {
        var info = await RedisCommunicator.Instance.GetInfo(ConnectionId, SelectedNode);
        var v = info.Values.SelectMany(g => g).GroupBy(p => p.Key).ToDictionary(g => g.Key, g => g.First().Value);

        var hits = Num(v, "keyspace_hits");
        var misses = Num(v, "keyspace_misses");
        var ratio = hits + misses == 0 ? "–" : $"{hits / (hits + misses) * 100:0.0}%";

        var cards = new List<StatCard>
        {
            new("Commands processed", Count(v, "total_commands_processed"), $"{Count(v, "instantaneous_ops_per_sec")} per second now", MonitorViewModel.Blue),
            new("Keyspace hit ratio", ratio, $"{hits:N0} hits, {misses:N0} misses", MonitorViewModel.Green),
            new("Connections received", Count(v, "total_connections_received"),
                $"{Count(v, "rejected_connections")} rejected, {Count(v, "connected_clients")} connected now", MonitorViewModel.Purple),
            new("Expired keys", Count(v, "expired_keys"),
                Get(v, "expired_stale_perc") is { } stale ? $"{stale}% of keys with a TTL are stale" : "deleted when their TTL ran out", MonitorViewModel.Teal),
            new("Evicted keys", Count(v, "evicted_keys"), $"maxmemory-policy {Get(v, "maxmemory_policy") ?? "–"}", MonitorViewModel.Red),
            new("Network", $"{Bytes(Num(v, "total_net_input_bytes"))} in", $"{Bytes(Num(v, "total_net_output_bytes"))} out", MonitorViewModel.Amber),
            new("Pub/Sub", Plural(Num(v, "pubsub_channels"), "channel"), Plural(Num(v, "pubsub_patterns"), "pattern subscription"), "#D9668C"),
        };

        // Keyspace: "db0" → "keys=251,expires=12,avg_ttl=0"
        long keys = 0, expires = 0;

        foreach (var db in info.GetValueOrDefault("Keyspace") ?? Enumerable.Empty<KeyValuePair<string, string>>())
        {
            foreach (var part in db.Value.Split(','))
            {
                var pair = part.Split('=');

                if (pair.Length == 2 && long.TryParse(pair[1], out var n))
                {
                    switch (pair[0])
                    {
                        case "keys":
                            keys += n;
                            break;
                        case "expires":
                            expires += n;
                            break;
                    }
                }
            }
        }

        cards.Add(new("Keys", keys.ToString("N0"), $"{expires:N0} with a TTL", "#5F6FD6"));

        // Redis 6.2+: error replies sent; otherwise the last fork, which every version has.
        if (Get(v, "total_error_replies") is not null)
        {
            cards.Add(new("Error replies", Count(v, "total_error_replies"),
                $"{Count(v, "unexpected_error_replies")} unexpected", "#7C8A99"));
        }

        cards.Add(new("Last fork", Get(v, "latest_fork_usec") is null ? "–" : $"{Num(v, "latest_fork_usec") / 1000:N1} ms",
            "the latest save or rewrite's pause", "#7C8A99"));

        StatCards = cards;

        await LoadCommandStats(withLatency: true);

        // This app's own connection: what the client library counts (the old Statistics table).
        var counters = RedisCommunicator.Instance.GetStatistics(ConnectionId);
        Footer = $"{CommandStats.Count:N0} commands used.    This app's connection: {counters.Interactive.OperationCount:N0} commands sent, " +
                 $"{counters.TotalOutstanding:N0} waiting, {counters.Interactive.FailedAsynchronously + counters.Subscription.FailedAsynchronously:N0} failed.";
    }

    private static string Get(Dictionary<string, string> info, string key)
    {
        return info.GetValueOrDefault(key);
    }

    private static double Num(Dictionary<string, string> info, string key)
    {
        return double.TryParse(Get(info, key), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var d)
            ? d
            : 0;
    }

    /// <summary>A counter with thousands separators, or "–" when the server doesn't report it.</summary>
    private static string Count(Dictionary<string, string> info, string key)
    {
        return Get(info, key) is null ? "–" : Num(info, key).ToString("N0");
    }

    private static string Plural(double count, string noun)
    {
        return $"{count:N0} {noun}{(count == 1 ? "" : "s")}";
    }

    private static string Bytes(double bytes)
    {
        return bytes >= 1L << 30 ? $"{bytes / (1L << 30):0.0} GB"
            : bytes >= 1L << 20 ? $"{bytes / (1L << 20):0.0} MB"
            : $"{bytes / 1024:0.0} KB";
    }

    private async Task LoadClients()
    {
        ClientRows =
        [
            .. (await RedisCommunicator.Instance.GetClients(ConnectionId, SelectedNode)).Select(c => new ClientInfoRow(c.Client, c.Node))
            .OrderBy(c => c.Node, StringComparer.Ordinal).ThenBy(c => c.Id)
        ];

        // The Clients footer: count of clients and the sums of the subscription columns.
        Footer = $"{ClientRows.Count:N0} clients    subscriptions: {ClientRows.Sum(c => c.SubscriptionCount):N0}    " +
                 $"pattern subscriptions: {ClientRows.Sum(c => c.PatternSubscriptionCount):N0}. Right-click a client to disconnect it.";
    }

    private async Task LoadSlowLog()
    {
        var settings = await RedisCommunicator.Instance.GetSlowLogSettings(ConnectionId, SelectedNode);

        // Everything the server keeps, within reason.
        var count = (int)Math.Clamp(settings.MaxLength ?? 128, 1, 10_000);
        var entries = await RedisCommunicator.Instance.GetSlowLog(ConnectionId, count, SelectedNode);

        SlowLogRows =
        [
            .. entries.OrderByDescending(e => e.Time)
                .Select(e => new SlowLogRow(e.Id, e.Time.ToString("yyyy-MM-dd HH:mm:ss"), e.DurationMs, e.Command,
                    e.Client, e.ClientName, e.Node))
        ];

        Footer = DescribeSlowLog(settings, entries.Count, eachNode: HasNodeChoices && SelectedNode is null);
    }

    private static string DescribeSlowLog(SlowLogSettings settings, int shown, bool eachNode)
    {
        // The length is read first; a busy log may have grown since.
        var text = $"{shown:N0} of {Math.Max(settings.Length, shown):N0} entries";

        text += settings.SlowerThanMicroseconds switch
        {
            null => "",
            < 0 => "    The slow log is off (slowlog-log-slower-than is negative)",
            0 => "    Every command is logged (slowlog-log-slower-than 0)",
            { } us => $"    Logs commands slower than {us / 1000.0:0.###} ms",
        };

        if (settings.MaxLength is { } max)
        {
            text += eachNode ? $", each node keeps its last {max:N0}" : $", keeps the last {max:N0}";
        }

        return text;
    }

    /// <summary>Configuration: Edit (or double-click) opens Config Property for CONFIG SET.</summary>
    [RelayCommand]
    private async Task EditConfig(InfoItem item)
    {
        if (item is null || _readOnly)
        {
            return;
        }

        var property = new ConfigProperty { Name = item.Name, Value = item.Value, ConnectionId = ConnectionId, Node = SelectedNode };

        if (await Dialogs.ShowAsync(new ConfigPropertyDialogViewModel(property)))
        {
            await Refresh();
        }
    }

    [RelayCommand]
    private async Task DisconnectClient(ClientInfoRow client)
    {
        if (client is null || _readOnly ||
            await Dialogs.MessageAsync("Are you sure you want to Disconnect this Client?", MessageBoxKind.Question, MessageBoxButtons.YesNo) != MessageBoxResult.Yes)
        {
            return;
        }

        if (await Shell.RunBusy("Disconnecting the client...", () => RedisCommunicator.Instance.KillClient(ConnectionId, client.Id, client.Node), reportErrors: true))
        {
            await Refresh();
        }
    }

    [RelayCommand]
    private Task CopySlowLogCommand(SlowLogRow row)
    {
        return row is null ? Task.CompletedTask : Shell.CopyToClipboard(row.Command);
    }

    [RelayCommand]
    private async Task ResetSlowLog()
    {
        if (_readOnly ||
            await Dialogs.MessageAsync("Clear the server's slow log? This removes every entry for all clients.", MessageBoxKind.Question, MessageBoxButtons.YesNo) != MessageBoxResult.Yes)
        {
            return;
        }

        if (await Shell.RunBusy("Resetting the slow log...", () => RedisCommunicator.Instance.ResetSlowLog(ConnectionId, SelectedNode), reportErrors: true))
        {
            await Refresh();
        }
    }
}
