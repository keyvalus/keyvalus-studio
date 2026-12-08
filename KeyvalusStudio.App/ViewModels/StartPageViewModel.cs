using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KeyvalusStudio.Core;
using KeyvalusStudio.Core.Configuration;
using KeyvalusStudio.Core.Enums;
using KeyvalusStudio.Core.Redis;

namespace KeyvalusStudio.App.ViewModels;

/// <summary>
/// The Start Window: the saved connections (pinned first, then the ones used last), and the tasks in
/// three groups: connections, the database and the server selected in Server Explorer. With no
/// connections it invites to add one, and offers a Redis found on localhost:6379.
/// </summary>
public sealed partial class StartPageViewModel : DocumentViewModel
{
    private const int LocalPort = 6379;

    private bool _localProbed;
    private int _infoRequest;

    public MainWindowViewModel Shell { get; }

    public ServerExplorerViewModel Explorer => Shell.Explorer;

    public string Version { get; } = $"Version {typeof(RedisCommunicator).Assembly.GetName().Version?.ToString(3)}";

    public override string Title => "Start Window";

    public override string Icon => Icons.StartWindow;

    public StartPageViewModel(MainWindowViewModel shell)
    {
        Shell = shell;

        Explorer.Nodes.CollectionChanged += (_, _) => Refresh();
        Explorer.PropertyChanged += OnExplorerChanged;
    }

    #region Connections

    [ObservableProperty] private string _searchText = "";

    /// <summary>Only the pinned connections.</summary>
    [ObservableProperty] private bool _showPinnedOnly;

    public ObservableCollection<StartConnectionRow> Rows { get; } = [];

    public bool HasConnections => Explorer.Nodes.Count > 0;

    public bool IsEmpty => !HasConnections;

    public bool HasRows => Rows.Count > 0;

    /// <summary>Shown in place of the list when the search or the Pinned filter leaves nothing.</summary>
    public string NoRowsText =>
        ShowPinnedOnly && string.IsNullOrWhiteSpace(SearchText)
            ? "No pinned connections. Right-click a connection to pin it."
            : "No connections match your search.";

    /// <summary>Rebuilds the list: pinned first, then by when last used, then in Server Explorer's order.</summary>
    public void Refresh()
    {
        foreach (var row in Rows)
        {
            row.Detach();
        }

        Rows.Clear();

        var search = SearchText?.Trim() ?? "";

        var nodes = Explorer.Nodes
            .Where(n => !ShowPinnedOnly || n.Connection?.Pinned == true)
            .Where(n => search.Length == 0 ||
                n.Name.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                (n.Connection?.Host?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (n.Connection?.ServiceName?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false))
            .Select((n, i) => (Node: n, Order: i))
            .OrderByDescending(x => x.Node.Connection?.Pinned == true)
            .ThenByDescending(x => x.Node.Connection?.LastUsed ?? DateTime.MinValue)
            .ThenBy(x => x.Order);

        foreach (var (node, _) in nodes)
        {
            Rows.Add(new StartConnectionRow(node, this));
        }

        OnPropertyChanged(nameof(HasConnections));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(HasRows));
        OnPropertyChanged(nameof(NoRowsText));

        if (IsEmpty)
        {
            _ = ProbeLocalAsync();
        }
        else
        {
            ShowLocalOffer = false;
        }
    }

    partial void OnSearchTextChanged(string value)
    {
        Refresh();
    }

    partial void OnShowPinnedOnlyChanged(bool value)
    {
        Refresh();
    }

    #endregion

    #region Redis on this computer

    /// <summary>A Redis answered on localhost:6379 and nothing is saved yet.</summary>
    [ObservableProperty] private bool _showLocalOffer;

    /// <summary>
    /// Once per session: does a Redis without a password answer PING on localhost:6379? A short timeout,
    /// and nothing is shown or logged when it doesn't.
    /// </summary>
    private async Task ProbeLocalAsync()
    {
        if (_localProbed)
        {
            return;
        }

        _localProbed = true;

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(700));
            using var client = new TcpClient();

            await client.ConnectAsync("127.0.0.1", LocalPort, cts.Token);

            var stream = client.GetStream();
            await stream.WriteAsync("PING\r\n"u8.ToArray(), cts.Token);

            var buffer = new byte[16];
            var read = await stream.ReadAsync(buffer, cts.Token);

            ShowLocalOffer = IsEmpty && Encoding.ASCII.GetString(buffer, 0, read).StartsWith("+PONG");
        }
        catch
        {
            // Nothing there, or it wants a password: no offer.
        }
    }

    /// <summary>Saves localhost:6379 as "localhost" and connects.</summary>
    [RelayCommand]
    private void ConnectLocal()
    {
        var settings = Config.Settings;
        var connection = new ConnectionModel
        {
            Id = Guid.NewGuid().ToString(),
            Name = "localhost",
            Host = "localhost",
            Port = LocalPort,
            SavePassword = true,
            ConnectionTimeOut = settings?.ConnectionGeneral.ConnectionTimeOut is > 0 and var ct ? ct : 10,
            ExecutionTimeOut = settings?.ConnectionGeneral.ExecutionTimeOut is > 0 and var et ? et : 60,
            NamespaceSeparator = settings?.ConnectionGeneral.NamespaceSeparator ?? ":",
            FilterPattern = settings?.ConnectionGeneral.FilterPattern ?? "*",
            KeyNameStyle = settings?.ServerExplorerGeneral.KeyNameStyle ?? 1,
            DatabasesDiscoveryLimit = settings?.ServerExplorerGeneral.DatabaseDiscoveryLimit ?? 20
        };

        if (!RedisCommunicator.Instance.AddConnection(connection))
        {
            return;
        }

        var node = Explorer.AddServer(connection);

        Explorer.SelectedNode = node;
        node.IsExpanded = true;
    }

    #endregion

    #region Selected server and database

    /// <summary>
    /// The Server group's heading after "Server": the connection's name and, once connected, its version,
    /// memory, clients and uptime.
    /// </summary>
    [ObservableProperty] private string _serverTarget = NoServerText;

    private const string NoServerText = "Select a connection";

    /// <summary>The connection of the node selected in Server Explorer.</summary>
    public ExplorerNode SelectedServer { get; private set; }

    /// <summary>The database of the node selected in Server Explorer (a database, folder or key).</summary>
    public ExplorerNode SelectedDatabase { get; private set; }

    public bool HasSelectedServer => SelectedServer is not null;

    public bool HasSelectedDatabase => SelectedDatabase is not null;

    /// <summary>The Database group's heading after "Database".</summary>
    public string DatabaseTarget => SelectedDatabase is { } db
        ? $"{db.Server?.Name}, {db.Name}"
        : "Select a database in Server Explorer";

    /// <summary>The tab came to the front: newer times in the list, fresh numbers for the server.</summary>
    public void OnShown()
    {
        Refresh();
        UpdateServerInfo();
    }

    private void OnExplorerChanged(object sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ServerExplorerViewModel.SelectedNode))
        {
            return;
        }

        var database = Explorer.SelectedNode?.Database;

        if (database != SelectedDatabase)
        {
            SelectedDatabase = database;
            OnPropertyChanged(nameof(SelectedDatabase));
            OnPropertyChanged(nameof(HasSelectedDatabase));
            OnPropertyChanged(nameof(DatabaseTarget));
        }

        var server = Explorer.SelectedNode?.Server;

        if (server == SelectedServer)
        {
            return;
        }

        if (SelectedServer is not null)
        {
            SelectedServer.PropertyChanged -= OnSelectedServerChanged;
        }

        SelectedServer = server;

        if (server is not null)
        {
            server.PropertyChanged += OnSelectedServerChanged;
        }

        OnPropertyChanged(nameof(SelectedServer));
        OnPropertyChanged(nameof(HasSelectedServer));
        UpdateServerInfo();
    }

    private void OnSelectedServerChanged(object sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ExplorerNode.IsConnected))
        {
            UpdateServerInfo();
        }
    }

    /// <summary>Reads INFO for the selected server when it is connected (never connects by itself).</summary>
    private async void UpdateServerInfo()
    {
        var request = ++_infoRequest;

        switch (SelectedServer)
        {
            case null:
                ServerTarget = NoServerText;
                return;
            case { IsConnected: false } notConnected:
                ServerTarget = $"{notConnected.Name}, not connected";
                return;
        }

        var server = SelectedServer;
        ServerTarget = server.Name;

        try
        {
            var info = await RedisCommunicator.Instance.GetInfo(server.ConnectionId);

            if (request != _infoRequest)
            {
                return;
            }

            var values = info.Values.SelectMany(g => g).GroupBy(p => p.Key).ToDictionary(g => g.Key, g => g.First().Value);

            var parts = new List<string> { server.Name };

            if ((values.GetValueOrDefault("redis_version") ?? values.GetValueOrDefault("valkey_version")) is { } version)
            {
                parts.Add($"Redis {version}");
            }

            if (values.GetValueOrDefault("used_memory_human") is { } memory)
            {
                parts.Add(memory);
            }

            if (values.GetValueOrDefault("connected_clients") is { } clients)
            {
                parts.Add(clients == "1" ? "1 client" : $"{clients} clients");
            }

            if (long.TryParse(values.GetValueOrDefault("uptime_in_seconds"), out var seconds))
            {
                parts.Add($"up {FormatUptime(TimeSpan.FromSeconds(seconds))}");
            }

            ServerTarget = string.Join(", ", parts);
        }
        catch
        {
            // Only the name stays; Server Explorer reports connection problems.
        }
    }

    private static string FormatUptime(TimeSpan uptime)
    {
        return uptime.TotalDays >= 1 ? $"{(int)uptime.TotalDays} d {uptime.Hours} h"
            : uptime.TotalHours >= 1 ? $"{uptime.Hours} h {uptime.Minutes} min"
            : $"{uptime.Minutes} min";
    }

    #endregion

    #region Get started and Learn

    /// <summary>Options > At startup, as a check box on the page.</summary>
    public bool ShowAtStartup
    {
        get => Config.Settings?.General.StartWindowOption != (int)StartWindowOption.Hide;
        set => SetShowAtStartup(value);
    }

    [RelayCommand]
    private static void OpenReleaseNotes()
    {
        OpenUrl(Constants.RepositoryURL + "/releases");
    }

    private void SetShowAtStartup(bool value)
    {
        if (Config.Settings is { } settings)
        {
            settings.General.StartWindowOption = (int)(value ? StartWindowOption.Show : StartWindowOption.Hide);
            OnPropertyChanged(nameof(ShowAtStartup));
        }
    }

    private static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
        }
        catch
        {
            // No browser: nothing to do.
        }
    }

    #endregion
}
