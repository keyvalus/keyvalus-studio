using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KeyvalusStudio.App.Services;
using KeyvalusStudio.App.ViewModels.Dialogs;
using KeyvalusStudio.Core.Configuration;
using KeyvalusStudio.Core.Redis;
using System.Collections.ObjectModel;

namespace KeyvalusStudio.App.ViewModels;

/// <summary>
/// The connection tree: connections → databases → namespace folders → keys. Opening a node loads
/// its children.
/// </summary>
/// <remarks>
/// Every command takes an optional node: context menus pass the node they were opened on, the main
/// menu and tool bars pass null, which means <see cref="SelectedNode"/>.
/// CanExecute follows the selected node and whether its connection is read-only.
/// </remarks>
public partial class ServerExplorerViewModel : ViewModelBase
{
    /// <summary>The tree is not virtualized, so a level shows at most this many nodes.</summary>
    private const int MaxNodesPerLevel = 5000;

    private readonly IRedisService _redis;
    private readonly MainWindowViewModel _shell;

    [ObservableProperty] private ExplorerNode _selectedNode;

    public ObservableCollection<ExplorerNode> Nodes { get; } = [];

    private IDialogService Dialogs => _shell.Dialogs;

    public ServerExplorerViewModel(IRedisService redis, MainWindowViewModel shell)
    {
        _redis = redis;
        _shell = shell;

        Nodes.CollectionChanged += (_, _) => RefreshCommands();
    }

    /// <param name="connection"></param>
    /// <param name="index">Where to put it; the end of the list when null.</param>
    public ExplorerNode AddServer(ConnectionModel connection, int? index = null)
    {
        var node = new ExplorerNode(NodeKind.Server, connection.Name, this)
        {
            Connection = connection,
            ConnectionId = connection.Id,
            ReadOnly = connection.ReadOnly,
            IsConnected = connection.IsConnected
        };

        ApplyCategory(node);
        node.ResetChildren();

        if (index is { } i and >= 0 && i <= Nodes.Count)
        {
            Nodes.Insert(i, node);
        }
        else
        {
            Nodes.Add(node);
        }

        return node;
    }

    /// <summary>Options changed the categories: redraw every connection's marker.</summary>
    public void ApplyCategories()
    {
        foreach (var server in Nodes)
        {
            ApplyCategory(server);
        }
    }

    /// <summary>The connection's category shape and color (none for a category deleted in Options).</summary>
    private static void ApplyCategory(ExplorerNode server)
    {
        var category = Config.Settings?.Category?.Categories?.FirstOrDefault(c => c.Id == server.Connection?.CategoryId);

        server.CategoryShape = category is null ? null : Icons.CategoryShape((Core.Enums.CategoryShape)category.Shape);
        server.CategoryBrush = category is null ? null : new SolidColorBrush(Color.FromArgb(category.Color.A, category.Color.R, category.Color.G, category.Color.B));
    }

    /// <summary>A key's name in its folder: the part after the folder, or the whole key (the connection's Key Name Style).</summary>
    private string KeyCaption(string connectionId, string shortName, string key)
    {
        return _redis.GetConnection(connectionId).KeyNameStyle == (int)Core.Enums.KeyNameStyle.FullName
            ? key
            : shortName;
    }

    #region Loading

    internal async Task OnExpandedAsync(ExplorerNode node)
    {
        if (node.IsLoaded || node.IsLoading)
        {
            return;
        }

        switch (node.Kind)
        {
            case NodeKind.Server:
                await LoadDatabasesAsync(node);
                break;
            case NodeKind.Database:
                await LoadKeysAsync(node);
                break;
            case NodeKind.Folder when node.Folder is { } folder:
                FillChildren(node, folder);
                break;
        }
    }

    /// <summary>The loaded node of a key, or null when its folder was never opened.</summary>
    public ExplorerNode FindKeyNode(string connectionId, int databaseId, string keyName)
    {
        var database = Nodes.FirstOrDefault(s => s.ConnectionId == connectionId)?.Children
            .FirstOrDefault(d => d.IsDatabase && d.DatabaseId == databaseId);

        return database?.Descendants().FirstOrDefault(n => n.IsKey && n.KeyName == keyName);
    }

    /// <summary>
    /// Takes a deleted key out of the tree: one less key in every folder above it, and a folder left
    /// empty goes too.
    /// </summary>
    public void RemoveKeyNode(ExplorerNode key)
    {
        var child = key;

        for (var node = key.Parent; node is not null && !node.IsServer; node = node.Parent)
        {
            if (child == key || child.Count == 0)
            {
                node.Children.Remove(child);
            }

            if (node.Count > 0)
            {
                node.Count--;
            }

            child = node;
        }

        if (SelectedNode == key)
        {
            SelectedNode = key.Parent;
        }
    }

    public ExplorerNode FindDatabaseNode(string connectionId, int databaseId)
    {
        return Nodes.FirstOrDefault(s => s.ConnectionId == connectionId)?.Children
            .FirstOrDefault(d => d.IsDatabase && d.DatabaseId == databaseId);
    }

    /// <summary>
    /// Files a new key (renamed, or added with New Key) into the tree: one more key in each folder on
    /// its path, a folder created where none exists, and the key node in the last open folder. A
    /// folder that was never opened gets the key in its snapshot, so opening it shows the key.
    /// </summary>
    public ExplorerNode AddKeyNode(ExplorerNode database, string keyName)
    {
        database.Count = Math.Max(0, database.Count) + 1;

        if (!database.IsLoaded)
        {
            // Opening the database loads its keys from the server, the new one included.
            return null;
        }

        var separators = KeyFolder.ToChars(_redis.GetConnection(database.ConnectionId).NamespaceSeparator);
        var parent = database;
        var start = 0;

        if (separators is not null)
        {
            int index;

            while ((index = keyName.IndexOfAny(separators, start)) >= 0)
            {
                var segment = keyName[start..index];
                var folder = parent.Children.FirstOrDefault(n => n.IsFolder && n.Name == segment);

                if (folder is null)
                {
                    folder = new ExplorerNode(NodeKind.Folder, segment, this, parent)
                    {
                        ConnectionId = database.ConnectionId,
                        DatabaseId = database.DatabaseId,
                        Count = 0,
                        FolderPath = keyName[..index],
                        Children = [],
                        IsLoaded = true
                    };

                    parent.Children.Add(folder);
                }

                folder.Count = Math.Max(0, folder.Count) + 1;
                start = index + 1;

                if (!folder.IsLoaded)
                {
                    folder.Folder?.Add(keyName, start, separators);
                    return null;
                }

                parent = folder;
            }
        }

        var node = new ExplorerNode(NodeKind.Key, KeyCaption(database.ConnectionId, start < keyName.Length ? keyName[start..] : keyName, keyName), this, parent)
        {
            ConnectionId = database.ConnectionId,
            DatabaseId = database.DatabaseId,
            KeyName = keyName
        };

        parent.Children.Add(node);

        return node;
    }

    /// <summary>Marks a cluster's server with the Cluster badge, its nodes in the tooltip.</summary>
    private async Task ShowClusterBadge(ExplorerNode server)
    {
        var nodes = await Task.Run(() => _redis.GetClusterNodes(server.ConnectionId));

        server.IsCluster = nodes.Count > 0;

        if (server.IsCluster)
        {
            var primaries = nodes.Count(n => !n.IsReplica);
            var replicas = nodes.Count - primaries;

            server.ClusterSummary = $"Redis Cluster: {primaries} {(primaries == 1 ? "primary" : "primaries")}, " +
                                    $"{replicas} {(replicas == 1 ? "replica" : "replicas")}\n" +
                                    string.Join("\n", nodes.Select(n => $"{n.Name}{(n.IsReplica ? " (replica)" : "")}"));
        }
    }

    private async Task LoadDatabasesAsync(ExplorerNode server)
    {
        server.IsLoading = true;

        var ok = await _shell.RunBusy($"Connecting to {server.Name}...", async () =>
        {
            // Opening the connection blocks (multiplexer, SSH tunnel), so keep it off the UI thread.
            var databases = await Task.Run(() => _redis.GetDatabases(server.ConnectionId));
            var prefix = Config.Settings?.ServerExplorerGeneral?.DatabaseName is { Length: > 0 } name ? name : "db";

            server.Children =
            [
                .. databases.Select(db =>
                {
                    var node = new ExplorerNode(NodeKind.Database, $"{prefix}{db.Key}", this, server)
                    {
                        ConnectionId = server.ConnectionId,
                        DatabaseId = db.Key,
                        Count = db.Value
                    };

                    if (db.Value != 0)
                    {
                        node.ResetChildren();
                    }

                    return node;
                })
            ];

            server.IsLoaded = true;
        });

        server.IsLoading = false;
        // Before IsConnected changes, so the Start Window's row reads the new time.
        if (server.Connection?.IsConnected == true)
        {
            server.Connection.LastUsed = DateTime.Now;
        }

        server.IsConnected = server.Connection?.IsConnected == true;

        if (ok && server.IsConnected)
        {
            await ShowClusterBadge(server);
        }

        if (!ok)
        {
            server.IsExpanded = false;
            server.ResetChildren();
        }

        RefreshCommands();
    }

    private async Task LoadKeysAsync(ExplorerNode database)
    {
        if (database.LoadCts is not null)
        {
            await database.LoadCts.CancelAsync();
        }

        var cts = database.LoadCts = new CancellationTokenSource();

        database.IsLoading = true;

        var connection = _redis.GetConnection(database.ConnectionId);
        // A filtered database (Filter Database) loads only its filter's keys, on a refresh too.
        var pattern = database.Filter?.Pattern is { Length: > 0 } filter ? filter
            : string.IsNullOrEmpty(connection.FilterPattern) ? "*"
            : connection.FilterPattern;

        var ok = await _shell.RunBusy($"Loading keys of {database.Name}...", async () =>
        {
            var keys = await Task.Run(() => _redis.FindKeys(database.ConnectionId, database.DatabaseId, pattern, cts.Token), cts.Token);
            var root = await Task.Run(() => KeyFolder.Build(keys, connection.NamespaceSeparator, cts.Token), cts.Token);

            cts.Token.ThrowIfCancellationRequested();

            database.Count = keys.Count;
            database.Folder = root;
            FillChildren(database, root);
        });

        database.IsLoading = false;

        if (!ok && !cts.IsCancellationRequested)
        {
            database.IsExpanded = false;
            database.ResetChildren();
        }
    }

    private void FillChildren(ExplorerNode parent, KeyFolder folder)
    {
        var entries = folder.Entries;
        var shown = Math.Min(entries.Count, MaxNodesPerLevel);
        var nodes = new List<ExplorerNode>(shown + 1);

        for (var i = 0; i < shown; i++)
        {
            var entry = entries[i];

            if (entry.Folder is { } sub)
            {
                var node = new ExplorerNode(NodeKind.Folder, entry.Name, this, parent)
                {
                    ConnectionId = parent.ConnectionId,
                    DatabaseId = parent.DatabaseId,
                    Count = sub.KeyCount,
                    FolderPath = sub.Path
                };

                node.ResetChildren();
                node.Folder = sub;
                nodes.Add(node);
            }
            else
            {
                nodes.Add(new ExplorerNode(NodeKind.Key, KeyCaption(parent.ConnectionId, entry.Name, entry.Key), this, parent)
                {
                    ConnectionId = parent.ConnectionId,
                    DatabaseId = parent.DatabaseId,
                    KeyName = entry.Key
                });
            }
        }

        if (entries.Count > shown)
        {
            nodes.Add(new ExplorerNode(NodeKind.Message, $"… {entries.Count - shown:N0} more, use a filter pattern to narrow the list", this, parent));
        }

        parent.Children = [.. nodes];
        parent.IsLoaded = true;
    }

    /// <summary>Takes a folder whose keys were deleted out of the tree, and its keys out of the counts above it.</summary>
    private void RemoveFolderNode(ExplorerNode folder)
    {
        var removed = folder.Count;
        var child = folder;

        for (var node = folder.Parent; node is not null && !node.IsServer; node = node.Parent)
        {
            if (child == folder || child.Count == 0)
            {
                node.Children.Remove(child);
            }

            node.Count = Math.Max(0, node.Count - removed);
            child = node;
        }

        if (SelectedNode == folder)
        {
            SelectedNode = folder.Parent;
        }
    }

    #endregion

    #region Command plumbing

    /// <summary>Re-evaluates every command's CanExecute (the selection, a connection's state or the list changed).</summary>
    public void RefreshCommands()
    {
        foreach (var property in GetType().GetProperties())
        {
            if (typeof(IRelayCommand).IsAssignableFrom(property.PropertyType) && property.GetValue(this) is IRelayCommand command)
            {
                command.NotifyCanExecuteChanged();
            }
        }
    }

    /// <summary>The node a command acts on: the one it was given, else the selected one.</summary>
    private ExplorerNode Target(ExplorerNode node)
    {
        return node ?? SelectedNode;
    }

    private ExplorerNode ServerOf(ExplorerNode node)
    {
        return Target(node)?.Server;
    }

    partial void OnSelectedNodeChanged(ExplorerNode value)
    {
        RefreshCommands();
    }

    private async Task<bool> Confirm(string question)
    {
        return await Dialogs.MessageAsync(question, MessageBoxKind.Question, MessageBoxButtons.YesNo) ==
               MessageBoxResult.Yes;
    }

    #endregion

    #region Connection commands

    [RelayCommand]
    private Task NewConnection()
    {
        return _shell.NewConnectionCommand.ExecuteAsync(null);
    }

    private bool IsServerNode(ExplorerNode node)
    {
        return Target(node) is { IsServer: true };
    }

    /// <summary>
    /// Modify Connection. Core swaps in a new connection model and
    /// closes the old one, so the node is replaced in place and the connection's documents close.
    /// </summary>
    [RelayCommand(CanExecute = nameof(IsServerNode))]
    private async Task ModifyConnection(ExplorerNode node)
    {
        if (Target(node) is not { IsServer: true } server)
        {
            return;
        }

        var dialog = new ConnectionDialogViewModel(Dialogs, Core.Enums.OpenMode.Edit, _redis.GetConnection(server.ConnectionId));

        if (await Dialogs.ShowAsync(dialog) is not { } connection)
        {
            return;
        }

        _shell.CloseDocumentsOf(server.ConnectionId);

        var index = Nodes.IndexOf(server);
        Nodes.Remove(server);

        SelectedNode = AddServer(connection, index);
    }

    /// <summary>Create Connection Like...: a new connection starting from this one's settings.</summary>
    [RelayCommand(CanExecute = nameof(IsServerNode))]
    private async Task CreateConnectionLike(ExplorerNode node)
    {
        if (Target(node) is not { IsServer: true } server)
        {
            return;
        }

        var dialog = new ConnectionDialogViewModel(Dialogs, Core.Enums.OpenMode.AddLike, _redis.GetConnection(server.ConnectionId));

        if (await Dialogs.ShowAsync(dialog) is { } connection)
        {
            SelectedNode = AddServer(connection);
        }
    }

    private bool CanConnect(ExplorerNode node)
    {
        return ServerOf(node) is { IsConnected: false };
    }

    [RelayCommand(CanExecute = nameof(CanConnect))]
    private void Connect(ExplorerNode node)
    {
        if (ServerOf(node) is { } server)
        {
            server.IsExpanded = true;
        }
    }

    private bool CanDisconnect(ExplorerNode node)
    {
        return ServerOf(node) is { IsConnected: true };
    }

    /// <summary>Close Connection: disconnects and closes the connection's documents.</summary>
    [RelayCommand(CanExecute = nameof(CanDisconnect))]
    private void Disconnect(ExplorerNode node)
    {
        if (ServerOf(node) is not { } server)
        {
            return;
        }

        _redis.CloseConnection(server.ConnectionId);
        _shell.CloseDocumentsOf(server.ConnectionId);

        server.IsExpanded = false;
        server.IsConnected = false;
        server.IsCluster = false;
        server.ResetChildren();

        SelectedNode = server;
        RefreshCommands();
    }

    [RelayCommand(CanExecute = nameof(IsServerNode))]
    private async Task DeleteConnection(ExplorerNode node)
    {
        if (Target(node) is not { IsServer: true } server ||
            !await Confirm("Are you sure you want to delete this Connection?"))
        {
            return;
        }

        if (server.IsConnected)
        {
            Disconnect(server);
        }

        _redis.RemoveConnection(server.ConnectionId);
        Nodes.Remove(server);

        SelectedNode = Nodes.FirstOrDefault();
    }

    private bool CanMoveUp(ExplorerNode node)
    {
        return Target(node) is { IsServer: true } server && Nodes.IndexOf(server) > 0;
    }

    private bool CanMoveDown(ExplorerNode node)
    {
        return Target(node) is { IsServer: true } server && Nodes.IndexOf(server) < Nodes.Count - 1;
    }

    [RelayCommand(CanExecute = nameof(CanMoveUp))]
    private void MoveUp(ExplorerNode node)
    {
        MoveConnection(Target(node), -1);
    }

    [RelayCommand(CanExecute = nameof(CanMoveDown))]
    private void MoveDown(ExplorerNode node)
    {
        MoveConnection(Target(node), +1);
    }

    private void MoveConnection(ExplorerNode server, int offset)
    {
        if (server is not { IsServer: true })
        {
            return;
        }

        var index = Nodes.IndexOf(server) + offset;

        if (index < 0 || index >= Nodes.Count)
        {
            return;
        }

        Nodes.Move(index - offset, index);
        _redis.ReorderConnections(server.ConnectionId, index);

        SelectedNode = server;
    }

    private bool CanRefresh(ExplorerNode node)
    {
        return Target(node) is { IsKey: false } target && target.Kind != NodeKind.Message;
    }

    /// <summary>
    /// Reloads a connection's databases, or the keys of the database the node is in. A database's open
    /// folders are opened again and the refreshed folder stays selected (or its nearest folder that still
    /// exists), so refreshing deep in the tree doesn't send you back to the database.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private async Task Refresh(ExplorerNode node)
    {
        node = Target(node);

        if (node is null)
        {
            return;
        }

        var target = node.IsServer ? node : node.Database;

        if (target is null or { IsServer: true, IsConnected: false })
        {
            return;
        }

        var openFolders = target.IsServer
            ? []
            : target.Descendants().Where(n => n.Kind == NodeKind.Folder && n.IsExpanded).Select(n => n.FolderPath).ToHashSet();

        target.ResetChildren();

        if (target.IsExpanded)
        {
            await OnExpandedAsync(target);
        }
        else
        {
            target.IsExpanded = true;
        }

        SelectedNode = target.IsServer || !target.IsLoaded ? target : RestoreFolders(target, openFolders, node);
    }

    /// <summary>
    /// After a database reload: opens the folders that were open (by their key prefix) and returns the
    /// new node for the one that was selected, or for its nearest folder that still exists.
    /// </summary>
    private static ExplorerNode RestoreFolders(ExplorerNode database, HashSet<string> openFolders, ExplorerNode selected)
    {
        if (openFolders.Count > 0)
        {
            OpenFolders(database, openFolders);
        }

        var nodes = database.Descendants().Where(n => n.Kind == NodeKind.Folder).ToList();

        for (var old = selected; old is not null && old.Kind == NodeKind.Folder; old = old.Parent)
        {
            if (nodes.FirstOrDefault(n => n.FolderPath == old.FolderPath) is { } match)
            {
                return match;
            }
        }

        return database;
    }

    /// <summary>Opening a folder fills its children at once (its keys are already loaded).</summary>
    private static void OpenFolders(ExplorerNode parent, HashSet<string> openFolders)
    {
        foreach (var child in parent.Children.Where(c => c.Kind == NodeKind.Folder && openFolders.Contains(c.FolderPath)).ToList())
        {
            child.IsExpanded = true;
            OpenFolders(child, openFolders);
        }
    }

    [RelayCommand]
    private void CollapseAll()
    {
        foreach (var server in Nodes)
        {
            foreach (var node in server.Descendants())
            {
                node.IsExpanded = false;
            }

            server.IsExpanded = false;
        }
    }

    private bool CanFilter(ExplorerNode node)
    {
        return Target(node) is { IsDatabase: true };
    }

    /// <summary>
    /// Filter Database: the database shows only the keys matching the filter until it is
    /// cleared; Refresh keeps the filter. Clear in the dialog removes it.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanFilter))]
    private async Task Filter(ExplorerNode node)
    {
        if (Target(node) is not { IsDatabase: true } database ||
            await Dialogs.ShowAsync(new FilterDialogViewModel(database.ConnectionId, database.DatabaseId, database.Filter, Dialogs)) is not { } result)
        {
            return;
        }

        if (result.Filter is null)
        {
            await ClearFilter(database);
            return;
        }

        // Supersede a load still running, so its keys cannot mix with the filter's.
        database.LoadCts?.Cancel();
        database.IsLoading = false;
        database.Filter = result.Filter;

        var keys = result.Keys.Order(StringComparer.Ordinal).ToList();
        var root = KeyFolder.Build(keys, _redis.GetConnection(database.ConnectionId).NamespaceSeparator, CancellationToken.None);

        database.Count = keys.Count;
        database.Folder = root;
        FillChildren(database, root);
        database.IsExpanded = true;
        SelectedNode = database;
    }

    private bool CanClearFilter(ExplorerNode node)
    {
        return Target(node) is { IsDatabase: true, IsFiltered: true };
    }

    /// <summary>Clear Filter: the database shows all its keys again.</summary>
    [RelayCommand(CanExecute = nameof(CanClearFilter))]
    private async Task ClearFilter(ExplorerNode node)
    {
        if (Target(node) is not { IsDatabase: true } database)
        {
            return;
        }

        database.Filter = null;

        if (database.IsExpanded)
        {
            await Refresh(database);
            return;
        }

        database.ResetChildren();

        await _shell.RunBusy($"Counting keys of {database.Name}...", async () =>
            database.Count = await _redis.GetDatabaseSize(database.ConnectionId, database.DatabaseId));
    }

    #endregion

    #region Server commands

    private bool HasServer(ExplorerNode node)
    {
        return ServerOf(node) is not null;
    }

    /// <summary>
    /// Opens a connection's tool: its tab when it is open, a new one otherwise. A connection that
    /// is not open yet is expanded too, which connects it and lists its databases.
    /// </summary>
    private void OpenTool(ExplorerNode node, Action<ExplorerNode> open)
    {
        if (ServerOf(node) is not { } server)
        {
            return;
        }

        open(server);

        if (!server.IsConnected)
        {
            server.IsExpanded = true;
        }
    }

    private void OpenServerInfo(ExplorerNode node, Core.Enums.ServerInfoOpenMode mode)
    {
        OpenTool(node, server => _shell.OpenTool(server.ConnectionId, $"{nameof(Tools.ServerInfoViewModel)}-{mode}",
            () => new Tools.ServerInfoViewModel(_redis, _shell, server.ConnectionId, mode),
            info => info.Refresh()));
    }

    /// <summary>Server Info (Info mode): INFO on pages, and command stats.</summary>
    [RelayCommand(CanExecute = nameof(HasServer))]
    private void ServerInfo(ExplorerNode node)
    {
        OpenServerInfo(node, Core.Enums.ServerInfoOpenMode.Info);
    }

    [RelayCommand(CanExecute = nameof(HasServer))]
    private void ServerConfiguration(ExplorerNode node)
    {
        OpenServerInfo(node, Core.Enums.ServerInfoOpenMode.Config);
    }

    [RelayCommand(CanExecute = nameof(HasServer))]
    private void ServerClients(ExplorerNode node)
    {
        OpenServerInfo(node, Core.Enums.ServerInfoOpenMode.Clients);
    }

    [RelayCommand(CanExecute = nameof(HasServer))]
    private void ServerStatistics(ExplorerNode node)
    {
        OpenServerInfo(node, Core.Enums.ServerInfoOpenMode.Statistics);
    }

    [RelayCommand(CanExecute = nameof(HasServer))]
    private void SlowLog(ExplorerNode node)
    {
        OpenServerInfo(node, Core.Enums.ServerInfoOpenMode.Log);
    }

    [RelayCommand(CanExecute = nameof(HasServer))]
    private void Monitor(ExplorerNode node)
    {
        OpenTool(node, server => _shell.OpenTool(server.ConnectionId, nameof(Tools.MonitorViewModel),
            () => new Tools.MonitorViewModel(_redis, _shell, server.ConnectionId),
            monitor => monitor.StartAsync()));
    }

    /// <summary>
    /// Memory Analyzer, on the database the node is in (the connection's own database from a connection
    /// node). From a database's own Analyze Memory it opens with that database analyzed; the toolbar
    /// and menu only preselect the selected node's database.
    /// </summary>
    [RelayCommand(CanExecute = nameof(HasServer))]
    private void MemoryAnalyzer(ExplorerNode node)
    {
        var target = Target(node);

        OpenTool(node, server =>
        {
            var databaseId = target?.Database is { } database
                ? database.DatabaseId
                : Math.Max(0, _redis.GetConnection(server.ConnectionId).Database);

            var analyzer = _shell.OpenTool(server.ConnectionId, nameof(Tools.MemoryAnalyzerViewModel),
                () => new Tools.MemoryAnalyzerViewModel(_redis, _shell, server.ConnectionId, databaseId));

            if (node is { Kind: NodeKind.Database })
            {
                analyzer.AnalyzeDatabase(databaseId);
            }
            else if (target?.Database is not null)
            {
                analyzer.SelectDatabase(databaseId);
            }
        });
    }

    [RelayCommand(CanExecute = nameof(HasServer))]
    private void PubSub(ExplorerNode node)
    {
        OpenTool(node, server => _shell.OpenTool(server.ConnectionId, nameof(Tools.PubSubViewModel),
            () => new Tools.PubSubViewModel(_redis, _shell, server.ConnectionId)));
    }

    /// <summary>Console (Ctrl+T): docked next to Output.</summary>
    [RelayCommand(CanExecute = nameof(HasServer))]
    private void Console(ExplorerNode node)
    {
        OpenTool(node, server => _shell.OpenConsole(server.ConnectionId));
    }

    /// <summary>Backup: BGSAVE and wait for it.</summary>
    [RelayCommand(CanExecute = nameof(HasServer))]
    private async Task Backup(ExplorerNode node)
    {
        if (ServerOf(node) is { } server)
        {
            await Dialogs.ShowAsync(new BackupDialogViewModel(server.ConnectionId, Dialogs));
        }
    }

    private bool CanFlushAllDatabases(ExplorerNode node)
    {
        return ServerOf(node) is { IsWritable: true };
    }

    [RelayCommand(CanExecute = nameof(CanFlushAllDatabases))]
    private async Task FlushAllDatabases(ExplorerNode node)
    {
        if (ServerOf(node) is not { } server ||
            !await Confirm("Are you sure you want to Flush all Databases on this Server?"))
        {
            return;
        }

        var flushed = await _shell.RunBusy($"Flushing all databases of {server.Name}...",
            () => _redis.FlushAllDatabases(server.ConnectionId), reportErrors: true);

        if (flushed)
        {
            await Refresh(server);
        }
    }

    #endregion

    #region Database commands

    private static bool IsDatabaseOrFolder(ExplorerNode node)
    {
        return node is { IsDatabase: true } or { IsFolder: true };
    }

    private bool CanWriteKeys(ExplorerNode node)
    {
        return IsDatabaseOrFolder(Target(node)) && Target(node).IsWritable;
    }

    /// <summary>
    /// New Key in a database or folder. The key goes into the tree, opened and selected,
    /// unless the database is filtered and the new name does not match the filter.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanWriteKeys))]
    private async Task NewKey(ExplorerNode node)
    {
        if (Target(node) is not { } target || !IsDatabaseOrFolder(target) || target.Database is not { } database)
        {
            return;
        }

        var dialog = new AddKeyDialogViewModel(target.ConnectionId, target.DatabaseId, target.IsFolder ? target.FolderPath : null);

        if (await Dialogs.ShowAsync(dialog) is not { } keyName)
        {
            return;
        }

        if (database.Filter is { } filter && !RedisPattern.IsMatch(filter.Pattern, keyName))
        {
            return;
        }

        if (AddKeyNode(database, keyName) is { } added)
        {
            for (var parent = added.Parent; parent is not null; parent = parent.Parent)
            {
                parent.IsExpanded = true;
            }

            SelectedNode = added;
        }
        else if (!database.IsExpanded)
        {
            database.IsExpanded = true;
        }
    }

    /// <summary>
    /// The Database tool bar's Set TTL also takes a selected key: the key's own Set TTL then opens.
    /// </summary>
    private bool CanSetTtlMany(ExplorerNode node)
    {
        return CanWriteKeys(node) || CanWriteKey(node);
    }

    /// <summary>Set TTL on every key of a database (by pattern) or folder, or on the selected key.</summary>
    [RelayCommand(CanExecute = nameof(CanSetTtlMany))]
    private async Task SetTtlMany(ExplorerNode node)
    {
        if (Target(node) is { IsKey: true, KeyName: { } keyName } key)
        {
            await SetKeyTtlAsync(key.ConnectionId, key.DatabaseId, keyName);
            return;
        }

        if (Target(node) is not { } target || !IsDatabaseOrFolder(target))
        {
            return;
        }

        var dialog = new SetTtlDialogViewModel(KeysTarget.From(target), Dialogs);

        if (await Dialogs.ShowAsync(dialog))
        {
            _shell.RefreshKeyTtls(target.ConnectionId, target.DatabaseId, MatcherFor(dialog.KeyPattern));
        }
    }

    /// <summary>
    /// Delete Keys of a database (by pattern) or folder. A database is reloaded
    /// afterwards; a folder leaves the tree and its keys' documents close.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanWriteKeys))]
    private async Task DeleteKeys(ExplorerNode node)
    {
        if (Target(node) is not { } target || !IsDatabaseOrFolder(target))
        {
            return;
        }

        var dialog = new DeleteKeysDialogViewModel(KeysTarget.From(target), Dialogs);

        if (!await Dialogs.ShowAsync(dialog))
        {
            return;
        }

        _shell.CloseKeyDocuments(target.ConnectionId, target.DatabaseId, MatcherFor(dialog.KeyPattern));

        if (target.IsDatabase)
        {
            await Refresh(target);
        }
        else
        {
            RemoveFolderNode(target);
        }
    }

    /// <summary>Which open keys an action on a database or folder touched: those matching its pattern.</summary>
    private static Func<string, bool> MatcherFor(string pattern)
    {
        return key => RedisPattern.IsMatch(pattern, key);
    }

    private bool CanImportKeys(ExplorerNode node)
    {
        return Target(node) is { IsDatabase: true, IsWritable: true };
    }

    /// <summary>Import Keys into a database; it is reloaded when keys were written.</summary>
    [RelayCommand(CanExecute = nameof(CanImportKeys))]
    private async Task ImportKeys(ExplorerNode node)
    {
        if (Target(node) is not { IsDatabase: true } database)
        {
            return;
        }

        var wizard = new KeysImportWizardViewModel(_redis, Dialogs, database.ConnectionId, database.DatabaseId);

        await Dialogs.ShowAsync(wizard);

        if (wizard.ImportedCount > 0)
        {
            await Refresh(database);
        }
    }

    private bool CanExportKeys(ExplorerNode node)
    {
        return Target(node) is { IsDatabase: true } or { IsFolder: true } or { IsKey: true };
    }

    /// <summary>Export Keys of a database (by pattern), folder or key.</summary>
    [RelayCommand(CanExecute = nameof(CanExportKeys))]
    private Task ExportKeys(ExplorerNode node)
    {
        return Target(node) is { } target && CanExportKeys(target)
            ? Dialogs.ShowAsync(new KeysExportWizardViewModel(KeysTarget.From(target), Dialogs))
            : Task.CompletedTask;
    }

    /// <summary>
    /// Copy Database, or Copy... on a folder or key. Allowed on a read-only
    /// connection: copying out is fine, and the dialog refuses a move. The source is reloaded after
    /// a move, as its keys are gone.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanExportKeys))]
    private async Task CopyKeys(ExplorerNode node)
    {
        if (Target(node) is not { } target || !CanExportKeys(target))
        {
            return;
        }

        var dialog = new CopyDatabaseDialogViewModel(KeysTarget.From(target), Dialogs);

        if (await Dialogs.ShowAsync(dialog) && target.Database is { IsLoaded: true } database &&
            (dialog.Connection?.Id == target.ConnectionId || dialog.Action?.Id == (int)Core.Enums.MigrateType.MoveAndReplace))
        {
            await Refresh(database);
        }
    }

    private bool CanFlushDatabase(ExplorerNode node)
    {
        return Target(node) is { IsDatabase: true, IsWritable: true };
    }

    [RelayCommand(CanExecute = nameof(CanFlushDatabase))]
    private async Task FlushDatabase(ExplorerNode node)
    {
        if (Target(node) is not { IsDatabase: true } database ||
            !await Confirm("Are you sure you want to Flush this Database?"))
        {
            return;
        }

        var flushed = await _shell.RunBusy($"Flushing {database.Name}...",
            () => _redis.FlushDatabase(database.ConnectionId, database.DatabaseId), reportErrors: true);

        if (!flushed)
        {
            return;
        }

        foreach (var key in database.Descendants().Where(n => n.IsKey).ToList())
        {
            _shell.CloseKeyDocument(key.ConnectionId, key.DatabaseId, key.KeyName);
        }

        database.LoadCts?.Cancel();
        database.Folder = null;
        database.Children = [];
        database.IsLoaded = true;
        database.Count = 0;
    }

    #endregion

    #region Key commands

    /// <summary>Set TTL of one key, from the tree or the key's document; its open document shows the new TTL.</summary>
    public async Task SetKeyTtlAsync(string connectionId, int databaseId, string keyName)
    {
        var target = new KeysTarget(connectionId, databaseId, NodeKind.Key, keyName);

        if (await Dialogs.ShowAsync(new SetTtlDialogViewModel(target, Dialogs)))
        {
            _shell.RefreshKeyTtls(connectionId, databaseId, k => k == keyName);
        }
    }

    /// <summary>
    /// Rename Key, from the tree or the key's document: the key moves to its new
    /// place in the tree and its open document takes the new name.
    /// </summary>
    public async Task RenameKeyAsync(string connectionId, int databaseId, string keyName)
    {
        if (await Dialogs.ShowAsync(new RenameKeyDialogViewModel(connectionId, databaseId, keyName)) is not { } newName)
        {
            return;
        }

        _shell.OnKeyRenamed(connectionId, databaseId, keyName, newName);

        if (FindDatabaseNode(connectionId, databaseId) is not { } database)
        {
            return;
        }

        if (FindKeyNode(connectionId, databaseId, keyName) is { } oldNode)
        {
            RemoveKeyNode(oldNode);

            if (AddKeyNode(database, newName) is { } newNode)
            {
                SelectedNode = newNode;
            }
        }
        else if (database.IsLoaded)
        {
            // The old key sits in a folder that was never opened: its snapshot is out of date, so reload.
            await Refresh(database);
        }
    }

    private bool CanOpenKey(ExplorerNode node)
    {
        return Target(node)?.IsKey == true;
    }

    [RelayCommand(CanExecute = nameof(CanOpenKey))]
    private void OpenKey(ExplorerNode node)
    {
        if (Target(node) is { IsKey: true } key)
        {
            _shell.OpenKey(key);
        }
    }

    private bool CanWriteKey(ExplorerNode node)
    {
        return Target(node) is { IsKey: true, IsWritable: true };
    }

    [RelayCommand(CanExecute = nameof(CanWriteKey))]
    private Task SetKeyTtl(ExplorerNode node)
    {
        return Target(node) is { IsKey: true, KeyName: { } keyName } key
            ? SetKeyTtlAsync(key.ConnectionId, key.DatabaseId, keyName)
            : Task.CompletedTask;
    }

    [RelayCommand(CanExecute = nameof(CanWriteKey))]
    private Task RenameKey(ExplorerNode node)
    {
        return Target(node) is { IsKey: true, KeyName: { } keyName } key
            ? RenameKeyAsync(key.ConnectionId, key.DatabaseId, keyName)
            : Task.CompletedTask;
    }

    [RelayCommand(CanExecute = nameof(CanWriteKey))]
    private async Task DeleteKey(ExplorerNode node)
    {
        if (Target(node) is not { IsKey: true, KeyName: { } keyName } key ||
            !await Confirm("Are you sure you want to delete this key?"))
        {
            return;
        }

        var deleted = await _shell.RunBusy($"Deleting {keyName}...",
            () => _redis.DeleteKey(key.ConnectionId, key.DatabaseId, keyName), reportErrors: true);

        if (deleted)
        {
            _shell.CloseKeyDocument(key.ConnectionId, key.DatabaseId, keyName);
            RemoveKeyNode(key);
        }
    }

    /// <summary>Copy as Command: the commands that recreate the key, on the clipboard.</summary>
    [RelayCommand(CanExecute = nameof(CanOpenKey))]
    private async Task CopyKeyAsCommand(ExplorerNode node)
    {
        if (Target(node) is not { IsKey: true, KeyName: { } keyName } key)
        {
            return;
        }

        string commands = null;

        if (await _shell.RunBusy($"Reading {keyName}...", async () =>
                commands = await _redis.GetKeyAsCommands(key.ConnectionId, key.DatabaseId, keyName)) &&
            commands is not null)
        {
            await Dialogs.SetClipboardTextAsync(commands);
            _shell.Status = "Copied the commands that recreate the key";
        }
    }

    /// <summary>Delete in the tree (the Del key): a connection or a key.</summary>
    [RelayCommand]
    private Task DeleteNode(ExplorerNode node)
    {
        return Target(node) switch
        {
            { IsServer: true } server => DeleteConnection(server),
            { IsKey: true, IsWritable: true } key => DeleteKey(key),
            _ => Task.CompletedTask
        };
    }

    #endregion
}
