using System.Collections.ObjectModel;
using System.Diagnostics;
using Avalonia.Threading;
using KeyvalusStudio.App.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KeyvalusStudio.Core.Models;
using KeyvalusStudio.Core.Redis;

namespace KeyvalusStudio.App.ViewModels.Tools;

/// <summary>
/// Memory Analyzer, one tab per connection: SCANs a database's keys (by
/// pattern, optionally only the first N), measures each with MEMORY USAGE, and shows totals per
/// prefix (a tree, biggest first), per type, and the biggest keys (double-click opens one).
/// </summary>
public sealed partial class MemoryAnalyzerViewModel : ToolDocumentViewModel
{
    /// <summary>How many of the biggest keys are kept and listed.</summary>
    private const int TopKeyCount = 200;

    private readonly string _separator;
    private readonly DispatcherTimer _refreshTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly Stopwatch _elapsed = new();

    /// <summary>Written by the scan on the thread pool, read by the refresh timer; guarded by itself.</summary>
    private MemoryReport _report;

    private CancellationTokenSource _cts;
    private int _scannedDatabase;

    // The last scan ran to the end (not stopped or failed), so its results stand for that database.
    private bool _scanFinished;
    private bool _closed;

    [ObservableProperty] private DatabaseChoice _database;
    [ObservableProperty] private string _pattern = "*";
    [ObservableProperty] private decimal? _maxKeys = 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StartText), nameof(IsIdle))]
    private bool _isRunning;

    [ObservableProperty] private string _status = "";
    [ObservableProperty] private string _summary = "";
    [ObservableProperty] private IReadOnlyList<TopKeyRow> _topKeys = [];
    [ObservableProperty] private IReadOnlyList<TypeRow> _types = [];
    [ObservableProperty] private TopKeyRow _selectedTopKey;

    public override string Title => $"Memory Analyzer - {ConnectionName}";

    public override string Icon => Icons.Get("MemoryAnalyzer");

    public ObservableCollection<DatabaseChoice> Databases { get; } = [];

    public ObservableCollection<PrefixRow> Prefixes { get; } = [];

    public string StartText => IsRunning ? "Stop" : "Analyze";

    public bool IsIdle => !IsRunning;

    public MemoryAnalyzerViewModel(IRedisService redis, MainWindowViewModel shell, string connectionId, int databaseId)
        : base(redis, shell, connectionId)
    {
        _separator = redis.GetConnection(connectionId).NamespaceSeparator;

        Databases.Add(new DatabaseChoice(databaseId));
        Database = Databases[0];

        _refreshTimer.Tick += (_, _) => RefreshResults(final: false);

        _ = LoadDatabases(databaseId);
    }

    /// <summary>Points the analyzer at another database (opened again from a database node), unless a scan is running.</summary>
    public void SelectDatabase(int databaseId)
    {
        if (!IsRunning && Databases.FirstOrDefault(d => d.Id == databaseId) is { } choice)
        {
            Database = choice;
        }
    }

    /// <summary>
    /// Opened from a database's Analyze Memory: shows that database analyzed. A scan starts at once,
    /// unless one is running or a finished scan of this database is already shown (a stopped or
    /// failed one is scanned again).
    /// </summary>
    public void AnalyzeDatabase(int databaseId)
    {
        if (IsRunning || (_scanFinished && _scannedDatabase == databaseId))
        {
            return;
        }

        SelectDatabase(databaseId);

        if (Database?.Id == databaseId)
        {
            _ = Analyze();
        }
    }

    /// <summary>Biggest first, without a "keys at this level" bucket that would only repeat its parent.</summary>
    internal static List<PrefixNode> VisibleChildren(PrefixNode node)
    {
        var children = node.Children.OrderByDescending(c => c.Bytes).ToList();

        return children.Count == 1 && children[0].IsKeysBucket && !children[0].IsLeafGroup ? [] : children;
    }

    internal static int Share(long part, long total)
    {
        return total > 0 ? (int)Math.Round(part * 100.0 / total) : 0;
    }

    public override void OnClosed()
    {
        _closed = true;
        _refreshTimer.Stop();
        _cts?.Cancel();
    }

    private async Task LoadDatabases(int selected)
    {
        try
        {
            var databases = await Redis.GetDatabases(ConnectionId);

            if (_closed)
            {
                return;
            }

            // Keep the database chosen meanwhile (a scan may already be running on it): clearing the
            // list clears the selection, so it is put back by id.
            var keep = Database?.Id ?? selected;

            Databases.Clear();

            foreach (var db in databases.Keys.Append(keep).Distinct().Order())
            {
                Databases.Add(new DatabaseChoice(db, databases.GetValueOrDefault(db)));
            }

            Database = Databases.FirstOrDefault(d => d.Id == keep) ?? Databases.FirstOrDefault();
        }
        catch (Exception ex)
        {
            // The selected database is still listed, so the analyzer stays usable.
            Debug.WriteLine(ex);
        }
    }

    /// <summary>Analyze, or Stop while a scan runs.</summary>
    [RelayCommand]
    private async Task Start()
    {
        if (_cts is not null)
        {
            await _cts.CancelAsync();
            return;
        }

        await Analyze();
    }

    private async Task Analyze()
    {
        if (Database is not { } database)
        {
            return;
        }

        var pattern = string.IsNullOrWhiteSpace(Pattern) ? "*" : Pattern.Trim();
        var maxKeys = (long)(MaxKeys ?? 0);

        _scannedDatabase = database.Id;
        _scanFinished = false;
        var report = _report = new MemoryReport(_separator, TopKeyCount);
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        IsRunning = true;
        Prefixes.Clear();
        TopKeys = [];
        Types = [];
        Summary = "";
        Status = "Scanning...";

        _elapsed.Restart();
        _refreshTimer.Start();

        string outcome;

        try
        {
            await Task.Run(() => Redis.AnalyzeMemory(ConnectionId, database.Id, pattern, maxKeys, batch =>
            {
                lock (report)
                {
                    foreach (var key in batch)
                    {
                        report.Add(key);
                    }
                }
            }, ct), ct);

            outcome = "Finished";
        }
        catch (OperationCanceledException)
        {
            outcome = "Stopped";
        }
        catch (Exception ex)
        {
            outcome = "Failed";

            if (!_closed)
            {
                await Shell.Dialogs.MessageAsync(RedisCommunicator.ErrorText(ex), MessageBoxKind.Error);
            }
        }

        _refreshTimer.Stop();
        _elapsed.Stop();

        if (_closed)
        {
            return;
        }

        // Element counts only for the keys listed: one cheap command each.
        List<KeyMemoryInfo> top;

        lock (report)
        {
            top = report.TopKeys();
        }

        try
        {
            await Redis.FillLengths(ConnectionId, database.Id, top);
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
        }

        _cts.Dispose();
        _cts = null;

        RefreshResults(final: true, top);
        IsRunning = false;
        _scanFinished = outcome == "Finished";

        Status = $"{outcome} in {FormatElapsed(_elapsed.Elapsed)}: db{database.Id}, pattern {pattern}" +
                 (maxKeys > 0 && report.Keys >= maxKeys ? $", first {maxKeys:N0} keys" : "");
    }

    private void RefreshResults(bool final, List<KeyMemoryInfo> top = null)
    {
        if (_report is not { } report || _closed)
        {
            return;
        }

        List<TypeUsage> types;
        long keys, bytes, noTtlKeys, noTtlBytes;

        lock (report)
        {
            top ??= report.TopKeys();
            types = report.Types();
            keys = report.Keys;
            bytes = report.Bytes;
            noTtlKeys = report.NoTtlKeys;
            noTtlBytes = report.NoTtlBytes;
        }

        if (!final)
        {
            Status = $"Scanning... {keys:N0} keys measured in {FormatElapsed(_elapsed.Elapsed)}";
        }

        Summary = keys == 0
            ? (final ? "No keys found" : "")
            : $"{keys:N0} keys    {MemoryReport.FormatBytes(bytes)}    average {MemoryReport.FormatBytes(bytes / keys)}    " +
              $"without TTL: {noTtlKeys:N0} keys ({MemoryReport.FormatBytes(noTtlBytes)}, {Share(noTtlBytes, bytes)}%)";

        var focused = SelectedTopKey?.Key;
        TopKeys = [.. top.Select(k => new TopKeyRow(k))];
        SelectedTopKey = TopKeys.FirstOrDefault(k => k.Key == focused);

        Types =
        [
            .. types.Select(t => new TypeRow(t.Type.ToString(), t.Bytes, Share(t.Bytes, bytes), t.Keys,
                t.Keys > 0 ? t.Bytes / t.Keys : 0, t.NoTtlKeys))
        ];

        // The prefix tree is built once at the end: rebuilding it every half second would collapse
        // whatever the user had opened.
        if (final)
        {
            Prefixes.Clear();

            foreach (var child in VisibleChildren(report.Root))
            {
                Prefixes.Add(new PrefixRow(child, report.Bytes));
            }

            // Open the biggest prefix's first level, the usual place to start looking.
            if (Prefixes.FirstOrDefault() is { Children.Count: > 0 } first)
            {
                first.IsExpanded = true;
            }
        }
    }

    private static string FormatElapsed(TimeSpan elapsed)
    {
        return elapsed.TotalMinutes >= 1
            ? $"{(int)elapsed.TotalMinutes} min {elapsed.Seconds} s"
            : $"{elapsed.TotalSeconds:0.0} s";
    }

    /// <summary>Right-click on a prefix: analyze just its keys.</summary>
    [RelayCommand]
    private async Task AnalyzePrefix(PrefixRow row)
    {
        if (row?.Pattern is not { Length: > 0 } pattern || IsRunning)
        {
            return;
        }

        Pattern = pattern;
        await Analyze();
    }

    [RelayCommand]
    private Task CopyPattern(PrefixRow row)
    {
        return row?.Pattern is { } pattern ? Shell.CopyToClipboard(pattern) : Task.CompletedTask;
    }

    [RelayCommand]
    private void OpenKey(TopKeyRow row)
    {
        if ((row ?? SelectedTopKey) is { } key)
        {
            Shell.OpenKeyByName(ConnectionId, _scannedDatabase, key.Key);
        }
    }

    [RelayCommand]
    private Task CopyKeyName(TopKeyRow row)
    {
        return (row ?? SelectedTopKey) is { } key ? Shell.CopyToClipboard(key.Key) : Task.CompletedTask;
    }
}
