using System.Globalization;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using KeyvalusStudio.Core.Configuration;
using KeyvalusStudio.Core.Redis;

namespace KeyvalusStudio.App.ViewModels.Tools;

/// <summary>
/// Monitor, one tab per connection: INFO every Options > Monitor Refresh Interval
/// seconds, charting memory (used, RSS, Lua, peak) and the keys of each database over the last
/// minute, plus commands/sec, hit ratio, connections and network in/out. A failed refresh leaves a
/// gap and shows the error until one works again; closing the tab stops the timer.
/// </summary>
public sealed partial class MonitorViewModel(IRedisService redis, MainWindowViewModel shell, string connectionId)
    : ToolDocumentViewModel(redis, shell, connectionId)
{
    /// <summary>61 samples are kept for the memory and keys charts.</summary>
    public const int HistoryLength = 61;

    private DispatcherTimer _timer;
    private bool _loading;
    private bool _closed;

    [ObservableProperty] private string _error;

    public override string Title => $"Monitor - {ConnectionName}";

    public override string Icon => Icons.Get("Monitor");

    /// <summary>Seconds between samples.</summary>
    public int Interval { get; } = Math.Max(1, Config.Settings?.General.MonitorRefreshInterval ?? 1);

    /// <summary>MB: used_memory, used_memory_rss, used_memory_lua, used_memory_peak.</summary>
    public Dictionary<string, List<double>> Memory { get; } = new()
    {
        ["Used Memory"] = [],
        ["Used Memory RSS"] = [],
        ["Used Memory Lua"] = [],
        ["Used Memory Peak"] = []
    };

    /// <summary>Keys per database ("db0" → counts), from INFO keyspace.</summary>
    public SortedDictionary<string, List<double>> Keys { get; } = new(Comparer<string>.Create((a, b) =>
        int.TryParse(a.AsSpan(2), out var x) && int.TryParse(b.AsSpan(2), out var y) ? x.CompareTo(y) : string.CompareOrdinal(a, b)));

    public MetricSeries CommandsPerSecond { get; } = new("Commands/sec", "N0");
    public MetricSeries HitRatio { get; } = new("Hit Ratio, %", "0.00");
    public MetricSeries Connections { get; } = new("Connections", "N0");
    public MetricSeries NetworkInput { get; } = new("Network Input, KB/sec", "0.00");
    public MetricSeries NetworkOutput { get; } = new("Network Output, KB/sec", "0.00");

    public IReadOnlyList<MetricSeries> Metrics => [CommandsPerSecond, HitRatio, Connections, NetworkInput, NetworkOutput];

    /// <summary>A sample was added: the view redraws its charts.</summary>
    public event Action Updated;

    /// <summary>Starts sampling (when the tab opens).</summary>
    public async Task StartAsync()
    {
        await Sample();

        if (_closed)
        {
            return;
        }

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Interval) };
        _timer.Tick += async (_, _) => await Sample();
        _timer.Start();
    }

    /// <summary>
    /// One refresh, skipped while the previous one is still waiting on the server. A failure leaves a
    /// gap in the charts and shows the error until a refresh works.
    /// </summary>
    private async Task Sample()
    {
        if (_loading || _closed)
        {
            return;
        }

        _loading = true;

        try
        {
            var info = await RedisCommunicator.Instance.GetInfo(ConnectionId);

            if (_closed)
            {
                return;
            }

            Add(info);
            Error = null;
            Updated?.Invoke();
        }
        catch (Exception ex)
        {
            if (!_closed)
            {
                Error = $"Refresh failed: {RedisCommunicator.ErrorText(ex)}";
            }
        }
        finally
        {
            _loading = false;
        }
    }

    private void Add(Dictionary<string, IGrouping<string, KeyValuePair<string, string>>> info)
    {
        var values = info.Where(s => s.Key != "Keyspace").SelectMany(s => s.Value).GroupBy(kv => kv.Key).ToDictionary(g => g.Key, g => g.First().Value);

        AddMemory("Used Memory", values, "used_memory");
        AddMemory("Used Memory RSS", values, "used_memory_rss");
        AddMemory("Used Memory Lua", values, "used_memory_lua");
        AddMemory("Used Memory Peak", values, "used_memory_peak");

        // Every database seen so far gets a value each time (0 once it is empty), so the lines stay aligned.
        var keyspace = info.TryGetValue("Keyspace", out var dbs) ? dbs.ToDictionary(kv => kv.Key, kv => kv.Value) : [];

        foreach (var db in keyspace.Keys.Where(db => !Keys.ContainsKey(db)))
        {
            Keys[db] = [];
        }

        foreach (var (db, series) in Keys)
        {
            // "keys=12,expires=0,avg_ttl=0"
            var count = keyspace.TryGetValue(db, out var text) && text.Split(',')[0] is { Length: > 5 } keys ? ParseDouble(keys[5..]) : 0;
            Push(series, count, HistoryLength);
        }

        if (values.TryGetValue("instantaneous_ops_per_sec", out var ops)) CommandsPerSecond.Add(ParseDouble(ops));
        if (values.TryGetValue("connected_clients", out var clients)) Connections.Add(ParseDouble(clients));
        if (values.TryGetValue("instantaneous_input_kbps", out var input)) NetworkInput.Add(ParseDouble(input));
        if (values.TryGetValue("instantaneous_output_kbps", out var output)) NetworkOutput.Add(ParseDouble(output));

        // A fresh or idle server has no hits and no misses: a 0% hit ratio.
        var hits = values.TryGetValue("keyspace_hits", out var h) ? ParseDouble(h) : 0;
        var misses = values.TryGetValue("keyspace_misses", out var m) ? ParseDouble(m) : 0;
        HitRatio.Add(hits + misses == 0 ? 0 : hits / (hits + misses) * 100);
    }

    private void AddMemory(string series, Dictionary<string, string> values, string key)
    {
        if (values.TryGetValue(key, out var text))
        {
            Push(Memory[series], Math.Round(ParseDouble(text) / 1024 / 1024, 2), HistoryLength);
        }
    }

    private static void Push(List<double> series, double value, int length)
    {
        series.Add(value);

        if (series.Count > length)
        {
            series.RemoveAt(0);
        }
    }

    // INFO always uses '.' as the decimal point.
    private static double ParseDouble(string value) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0;

    public override void OnClosed()
    {
        _closed = true;
        _timer?.Stop();
        _timer = null;
    }
}
