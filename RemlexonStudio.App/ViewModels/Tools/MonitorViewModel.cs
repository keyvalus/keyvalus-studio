using System.Globalization;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using RemlexonStudio.Core.Configuration;
using RemlexonStudio.Core.Redis;

namespace RemlexonStudio.App.ViewModels.Tools;

/// <summary>
/// Monitor, one tab per connection: INFO every Options > Monitor Refresh Interval seconds. Tiles for
/// commands/sec, hit ratio, clients, memory and network in/out (each in its own color, with min / avg /
/// max over the last minute), a strip of server facts, charts of memory, CPU and the keys of each
/// database over the last minute, and the busiest commands (INFO commandstats). The tiles already chart
/// commands/sec and network, so the big charts don't repeat them. A failed refresh leaves a gap and shows the error until
/// one works again; closing the tab stops the timer.
/// </summary>
public sealed partial class MonitorViewModel(IRedisService redis, MainWindowViewModel shell, string connectionId)
    : ToolDocumentViewModel(redis, shell, connectionId)
{
    private DispatcherTimer _timer;
    private bool _loading;
    private bool _closed;

    [ObservableProperty] private string _error;

    /// <summary>The databases' colors, in the order they appear (db0, db1, ...).</summary>
    private static readonly string[] DatabaseColors = [Blue, Amber, Green, Red, Purple, Teal, "#D9668C", "#7C8A99"];

    private (double User, double System, long Ticks)? _lastCpu;

    /// <summary>Shown in place of Top commands until two samples give a rate, or when the server hides commandstats.</summary>
    [ObservableProperty] private string _topCommandsNote = "Collecting…";

    /// <summary>INFO commandstats calls per command, with when they were read; the oldest gives the minute's rates.</summary>
    private readonly Queue<(long Ticks, Dictionary<string, (long Calls, decimal UsecPerCall)> Calls)> _commandStats = new();

    private const int TopCommandsCount = 8;

    // The facts strip under the tiles.
    [ObservableProperty] private string _version = "–";
    [ObservableProperty] private string _role = "–";
    [ObservableProperty] private string _uptime = "–";
    [ObservableProperty] private string _totalKeys = "–";
    [ObservableProperty] private string _expiredKeys = "–";
    [ObservableProperty] private string _evictedKeys = "–";
    [ObservableProperty] private string _fragmentation = "–";
    [ObservableProperty] private string _blockedClients = "–";

    /// <summary>Top commands' bar colors, busiest first.</summary>
    private static readonly Avalonia.Media.IBrush[] CommandBrushes =
    [
        .. new[] { Blue, Teal, Green, Amber, Purple, Red, "#D9668C", "#7C8A99" }.Select(c =>
            (Avalonia.Media.IBrush)new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse(c)))
    ];

    /// <summary>61 samples (a minute at the default interval) are kept for the charts.</summary>
    public const int HistoryLength = 61;

    // One color per metric, shared by its tile and its chart line.
    public const string Blue = "#3B8EEA";
    public const string Green = "#3DBE5C";
    public const string Purple = "#9B6BDF";
    public const string Red = "#E5484D";
    public const string Teal = "#14A3A3";
    public const string Amber = "#E5A00D";

    public override string Title => $"Monitor - {ConnectionName}";

    public override string Icon => Icons.Get("Monitor");

    /// <summary>Seconds between samples.</summary>
    public int Interval { get; } = Math.Max(1, Config.Settings?.General.MonitorRefreshInterval ?? 1);

    /// <summary>MB: used_memory, used_memory_rss, used_memory_peak, used_memory_lua.</summary>
    public Dictionary<string, List<double>> Memory { get; } = new()
    {
        ["Used Memory"] = [],
        ["Used Memory RSS"] = [],
        ["Used Memory Peak"] = [],
        ["Used Memory Lua"] = []
    };

    public IReadOnlyList<LegendItem> MemoryLegend { get; } =
        [new("Used", Red), new("RSS", Blue), new("Peak", Amber), new("Lua", Green)];

    public IReadOnlyList<LegendItem> CpuLegend { get; } = [new("User", Purple), new("System", Red)];

    /// <summary>CPU, % of one core: used_cpu_user and used_cpu_sys per second between samples.</summary>
    public Dictionary<string, List<double>> Cpu { get; } = new() { ["User"] = [], ["System"] = [] };

    /// <summary>The busiest commands over the last minute, busiest first.</summary>
    public System.Collections.ObjectModel.ObservableCollection<CommandRateRow> TopCommands { get; } = [];

    /// <summary>One chip per database seen, in the color of its line.</summary>
    public System.Collections.ObjectModel.ObservableCollection<LegendItem> KeysLegend { get; } = [];

    /// <summary>Keys per database ("db0" → counts), from INFO keyspace.</summary>
    public SortedDictionary<string, List<double>> Keys { get; } = new(Comparer<string>.Create((a, b) =>
        int.TryParse(a.AsSpan(2), out var x) && int.TryParse(b.AsSpan(2), out var y) ? x.CompareTo(y) : string.CompareOrdinal(a, b)));

    public MetricSeries CommandsPerSecond { get; } = new("Commands/sec", "N0", Blue);
    public MetricSeries HitRatio { get; } = new("Hit ratio, %", "0.0", Green);
    public MetricSeries Connections { get; } = new("Clients", "N0", Purple);
    public MetricSeries UsedMemory { get; } = new("Used memory, MB", "N1", Red);
    public MetricSeries NetworkInput { get; } = new("Network in, KB/sec", "0.00", Teal);
    public MetricSeries NetworkOutput { get; } = new("Network out, KB/sec", "0.00", Amber);

    /// <summary>The tiles, left to right.</summary>
    public IReadOnlyList<MetricSeries> Metrics => [CommandsPerSecond, HitRatio, Connections, UsedMemory, NetworkInput, NetworkOutput];

    /// <summary>A sample was added: the view redraws its charts.</summary>
    public event Action Updated;

    /// <summary>Starts sampling (when the tab opens).</summary>
    public async Task StartAsync()
    {
        try
        {
            await LoadNodeChoicesAsync();
        }
        catch (Exception ex)
        {
            Error = $"Refresh failed: {RedisCommunicator.ErrorText(ex)}";
        }

        await Sample();

        if (_closed)
        {
            return;
        }

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Interval) };
        _timer.Tick += async (_, _) => await Sample();
        _timer.Start();
    }

    /// <summary>Another cluster node (or all of them): the charts start over, since the numbers are another server's.</summary>
    protected override void OnSelectedNodeChanged()
    {
        foreach (var series in Memory.Values.Concat(Cpu.Values).Concat(Metrics.Select(m => m.Values)))
        {
            series.Clear();
        }

        foreach (var metric in Metrics)
        {
            metric.Current = "–";
            metric.Summary = "";
            metric.Note = "";
        }

        Keys.Clear();
        KeysLegend.Clear();
        TopCommands.Clear();
        TopCommandsNote = "Collecting…";
        _commandStats.Clear();
        _lastCpu = null;

        Updated?.Invoke();
        _ = Sample();
    }

    public override void OnClosed()
    {
        _closed = true;
        _timer?.Stop();
        _timer = null;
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
            var node = SelectedNode;
            var info = await RedisCommunicator.Instance.GetInfo(ConnectionId, node);

            // Closed, or another node picked while INFO was on its way: not this chart's numbers.
            if (_closed || node != SelectedNode)
            {
                return;
            }

            Add(info);
            await AddCommandStats();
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
        AddMemory("Used Memory Peak", values, "used_memory_peak");
        AddMemory("Used Memory Lua", values, "used_memory_lua");

        // Every database seen so far gets a value each time (0 once it is empty), so the lines stay aligned.
        var keyspace = info.TryGetValue("Keyspace", out var dbs) ? dbs.ToDictionary(kv => kv.Key, kv => kv.Value) : [];

        var added = false;

        foreach (var db in keyspace.Keys.Where(db => !Keys.ContainsKey(db)))
        {
            Keys[db] = [];
            added = true;
        }

        if (added)
        {
            KeysLegend.Clear();

            foreach (var (db, i) in Keys.Keys.Select((db, i) => (db, i)))
            {
                KeysLegend.Add(new LegendItem(db, DatabaseColors[i % DatabaseColors.Length]));
            }
        }

        double total = 0;

        foreach (var (db, series) in Keys)
        {
            // "keys=12,expires=0,avg_ttl=0"
            var count = keyspace.TryGetValue(db, out var text) && text.Split(',')[0] is { Length: > 5 } keys ? ParseDouble(keys[5..]) : 0;
            total += count;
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
        HitRatio.Note = $"{hits:N0} hits, {misses:N0} misses";

        if (values.TryGetValue("used_memory", out var used))
        {
            UsedMemory.Add(Math.Round(ParseDouble(used) / 1024 / 1024, 2), values.GetValueOrDefault("used_memory_human"));

            // With a memory limit, how full it is; otherwise the peak.
            var max = ParseDouble(values.GetValueOrDefault("maxmemory"));
            UsedMemory.Note = max > 0
                ? $"{ParseDouble(used) / max * 100:0.#}% of {values.GetValueOrDefault("maxmemory_human")} limit"
                : $"peak {values.GetValueOrDefault("used_memory_peak_human") ?? "–"}, no limit";
        }

        Connections.Note = $"{values.GetValueOrDefault("blocked_clients") ?? "0"} blocked";
        NetworkInput.Note = $"{ParseDouble(values.GetValueOrDefault("total_net_input_bytes")) / 1024 / 1024:N1} MB in total";
        NetworkOutput.Note = $"{ParseDouble(values.GetValueOrDefault("total_net_output_bytes")) / 1024 / 1024:N1} MB in total";
        CommandsPerSecond.Note = $"{ParseDouble(values.GetValueOrDefault("total_commands_processed")):N0} in total";

        AddCpu(values);

        Version = ServerProduct.FromInfo(values)?.ToString() ?? "–";
        Role = values.GetValueOrDefault("role") ?? "–";
        Uptime = long.TryParse(values.GetValueOrDefault("uptime_in_seconds"), out var seconds) ? FormatUptime(TimeSpan.FromSeconds(seconds)) : "–";
        TotalKeys = total.ToString("N0", CultureInfo.CurrentCulture);
        ExpiredKeys = ParseDouble(values.GetValueOrDefault("expired_keys")).ToString("N0", CultureInfo.CurrentCulture);
        EvictedKeys = ParseDouble(values.GetValueOrDefault("evicted_keys")).ToString("N0", CultureInfo.CurrentCulture);
        Fragmentation = values.GetValueOrDefault("mem_fragmentation_ratio") ?? "–";
        BlockedClients = values.GetValueOrDefault("blocked_clients") ?? "–";
    }

    /// <summary>
    /// CPU seconds the server used since the last sample, per second of wall time, as a % of one core.
    /// The first sample only sets the baseline; a restart (counters going down) starts over.
    /// </summary>
    private void AddCpu(Dictionary<string, string> values)
    {
        if (!values.TryGetValue("used_cpu_user", out var userText) || !values.TryGetValue("used_cpu_sys", out var systemText))
        {
            return;
        }

        var now = (User: ParseDouble(userText), System: ParseDouble(systemText), Ticks: System.Diagnostics.Stopwatch.GetTimestamp());

        if (_lastCpu is { } last && now.User >= last.User && now.System >= last.System)
        {
            var seconds = System.Diagnostics.Stopwatch.GetElapsedTime(last.Ticks, now.Ticks).TotalSeconds;

            if (seconds > 0)
            {
                Push(Cpu["User"], Math.Round((now.User - last.User) / seconds * 100, 1), HistoryLength);
                Push(Cpu["System"], Math.Round((now.System - last.System) / seconds * 100, 1), HistoryLength);
            }
        }

        _lastCpu = now;
    }

    /// <summary>
    /// Top commands: INFO commandstats each sample, and calls per second between the oldest reading kept
    /// (up to a minute back) and this one. A server that refuses commandstats leaves a note instead.
    /// </summary>
    private async Task AddCommandStats()
    {
        Dictionary<string, Core.Models.CommandStatModel> stats;

        try
        {
            stats = await RedisCommunicator.Instance.GetCommandStats(ConnectionId, SelectedNode);
        }
        catch
        {
            TopCommandsNote = "This server doesn't report command statistics.";
            TopCommands.Clear();
            return;
        }

        if (_closed)
        {
            return;
        }

        var now = System.Diagnostics.Stopwatch.GetTimestamp();
        _commandStats.Enqueue((now, stats.ToDictionary(s => s.Key, s => (s.Value.Calls, s.Value.MicrosecondsPerCall))));

        while (_commandStats.Count > HistoryLength)
        {
            _commandStats.Dequeue();
        }

        var (oldTicks, old) = _commandStats.Peek();
        var seconds = System.Diagnostics.Stopwatch.GetElapsedTime(oldTicks, now).TotalSeconds;

        if (_commandStats.Count < 2 || seconds <= 0)
        {
            return;
        }

        var rates = stats
            .Select(s => (Name: s.Key.ToUpperInvariant(), Rate: (s.Value.Calls - (old.TryGetValue(s.Key, out var o) && o.Calls <= s.Value.Calls ? o.Calls : s.Value.Calls)) / seconds,
                Latency: s.Value.MicrosecondsPerCall))
            .Where(r => r.Rate > 0)
            .OrderByDescending(r => r.Rate)
            .Take(TopCommandsCount)
            .ToList();

        TopCommands.Clear();

        if (rates.Count == 0)
        {
            TopCommandsNote = "No commands in the last minute.";
            return;
        }

        TopCommandsNote = null;

        var max = rates[0].Rate;

        foreach (var (rate, i) in rates.Select((r, i) => (r, i)))
        {
            TopCommands.Add(new CommandRateRow(rate.Name, rate.Rate, rate.Rate / max,
                $"{rate.Latency.ToString("0.##", CultureInfo.CurrentCulture)} µs/call", CommandBrushes[i % CommandBrushes.Length]));
        }
    }

    private static string FormatUptime(TimeSpan uptime)
    {
        return uptime.TotalDays >= 1 ? $"{(int)uptime.TotalDays} d {uptime.Hours} h"
            : uptime.TotalHours >= 1 ? $"{uptime.Hours} h {uptime.Minutes} min"
            : $"{uptime.Minutes} min";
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
    private static double ParseDouble(string value)
    {
        return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0;
    }
}
