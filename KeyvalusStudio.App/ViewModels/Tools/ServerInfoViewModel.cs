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
/// Disconnect Client), Statistics (the library's connection counters) and Slow Log (with Reset).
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
    [ObservableProperty] private IReadOnlyList<CommandStatRow> _commandStats = [];
    [ObservableProperty] private IReadOnlyList<InfoItem> _configRows = [];
    [ObservableProperty] private IReadOnlyList<ClientInfoRow> _clientRows = [];
    [ObservableProperty] private IReadOnlyList<ConnectionCounters> _statisticsRows = [];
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
            switch (Mode)
            {
                case ServerInfoOpenMode.Info:
                    await LoadInfo();
                    break;
                case ServerInfoOpenMode.Config:
                    ConfigRows = (await RedisCommunicator.Instance.GetConfig(ConnectionId)).Select(c => new InfoItem(c.Key, c.Value)).ToList();
                    Footer = $"{ConfigRows.Count:N0} parameters. Double-click one (or right-click > Edit) to change it.";
                    break;
                case ServerInfoOpenMode.Clients:
                    await LoadClients();
                    break;
                case ServerInfoOpenMode.Statistics:
                    var statistics = RedisCommunicator.Instance.GetStatistics(ConnectionId);
                    StatisticsRows = [statistics.Interactive, statistics.Other, statistics.Subscription];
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

    private async Task LoadInfo()
    {
        var info = await RedisCommunicator.Instance.GetInfo(ConnectionId);

        InfoPages = InfoSections.Select(section => new InfoPage(section,
            info.TryGetValue(section, out var values) ? values.Select(v => new InfoItem(v.Key, v.Value)).ToList() : [])).ToList();

        CommandStats = (await RedisCommunicator.Instance.GetCommandStats(ConnectionId))
            .Select(s => new CommandStatRow(s.Key, s.Value.Calls, s.Value.UsedSeconds, s.Value.UsedSecondsPerCall))
            .ToList();
    }

    private async Task LoadClients()
    {
        ClientRows = (await RedisCommunicator.Instance.GetClients(ConnectionId)).Select(c => new ClientInfoRow(c)).OrderBy(c => c.Id).ToList();

        // The Clients footer: count of clients and the sums of the subscription columns.
        Footer = $"{ClientRows.Count:N0} clients    subscriptions: {ClientRows.Sum(c => c.SubscriptionCount):N0}    " +
                 $"pattern subscriptions: {ClientRows.Sum(c => c.PatternSubscriptionCount):N0}. Right-click a client to disconnect it.";
    }

    private async Task LoadSlowLog()
    {
        var settings = await RedisCommunicator.Instance.GetSlowLogSettings(ConnectionId);

        // Everything the server keeps, within reason.
        var count = (int)Math.Clamp(settings.MaxLength ?? 128, 1, 10_000);
        var entries = await RedisCommunicator.Instance.GetSlowLog(ConnectionId, count);

        SlowLogRows = entries.OrderByDescending(e => e.Time)
            .Select(e => new SlowLogRow(e.Id, e.Time.ToString("yyyy-MM-dd HH:mm:ss"), e.DurationMs, e.Command, e.Client, e.ClientName))
            .ToList();

        Footer = DescribeSlowLog(settings, entries.Count);
    }

    private static string DescribeSlowLog(SlowLogSettings settings, int shown)
    {
        var text = $"{shown:N0} of {settings.Length:N0} entries";

        text += settings.SlowerThanMicroseconds switch
        {
            null => "",
            < 0 => "    The slow log is off (slowlog-log-slower-than is negative)",
            0 => "    Every command is logged (slowlog-log-slower-than 0)",
            { } us => $"    Logs commands slower than {us / 1000.0:0.###} ms",
        };

        if (settings.MaxLength is { } max)
        {
            text += $", keeps the last {max:N0}";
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

        var property = new ConfigProperty { Name = item.Name, Value = item.Value, ConnectionId = ConnectionId };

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

        if (await Shell.RunBusy("Disconnecting the client...", () => RedisCommunicator.Instance.KillClient(ConnectionId, client.Id), reportErrors: true))
        {
            await Refresh();
        }
    }

    [RelayCommand]
    private Task CopySlowLogCommand(SlowLogRow row) => row is null ? Task.CompletedTask : Shell.CopyToClipboard(row.Command);

    [RelayCommand]
    private async Task ResetSlowLog()
    {
        if (_readOnly ||
            await Dialogs.MessageAsync("Clear the server's slow log? This removes every entry for all clients.", MessageBoxKind.Question, MessageBoxButtons.YesNo) != MessageBoxResult.Yes)
        {
            return;
        }

        if (await Shell.RunBusy("Resetting the slow log...", () => RedisCommunicator.Instance.ResetSlowLog(ConnectionId), reportErrors: true))
        {
            await Refresh();
        }
    }
}
