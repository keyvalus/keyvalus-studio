using CommunityToolkit.Mvvm.ComponentModel;
using RemlexonStudio.Core.Redis;

namespace RemlexonStudio.App.ViewModels;

/// <summary>
/// Base of the connection tools that open as document tabs (Server Info, Pub/Sub, Memory Analyzer,
/// Monitor), one per connection (and per mode for Server Info).
/// </summary>
/// <remarks>
/// On a Redis Cluster the server tools show the whole cluster or one node: <see cref="NodeChoices"/> lists
/// "All nodes" and each node, and <see cref="SelectedNode"/> is what the Redis calls take (null for all).
/// </remarks>
public abstract partial class ToolDocumentViewModel(IRedisService redis, MainWindowViewModel shell, string connectionId)
    : DocumentViewModel, IConnectionDocument
{
    /// <summary>The node choice meaning the whole cluster.</summary>
    public const string AllNodesChoice = "All nodes";

    private const string ReplicaSuffix = " (replica)";

    /// <summary>Set while the choices are filled, so picking the first one doesn't reload.</summary>
    private bool _loadingChoices;

    /// <summary>"All nodes" and each node of the cluster; empty when the server isn't a cluster.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNodeChoices))]
    private IReadOnlyList<string> _nodeChoices = [];

    [ObservableProperty] private string _selectedNodeChoice;

    protected IRedisService Redis { get; } = redis;

    public MainWindowViewModel Shell { get; } = shell;

    public string ConnectionId { get; } = connectionId;

    public string ConnectionName { get; } = redis.GetConnection(connectionId).Name;

    /// <summary>What makes two tools the same tab: the type, plus the mode for Server Info.</summary>
    public virtual string ToolKey => GetType().Name;

    public override string CategoryConnectionId => ConnectionId;

    /// <summary>The server is a cluster, so the tool shows its node picker.</summary>
    public bool HasNodeChoices => NodeChoices.Count > 0;

    /// <summary>The picked node (host:port), or null for the whole server.</summary>
    protected string SelectedNode =>
        SelectedNodeChoice is null or AllNodesChoice ? null : SelectedNodeChoice.Replace(ReplicaSuffix, "");

    /// <summary>
    /// Fills <see cref="NodeChoices"/> once, from the connected cluster's nodes; nothing for another server.
    /// Connects if needed, so call it off the UI thread's critical path (it is cheap once connected).
    /// </summary>
    protected async Task LoadNodeChoicesAsync()
    {
        if (NodeChoices.Count > 0)
        {
            return;
        }

        var nodes = await Task.Run(() => Redis.GetClusterNodes(ConnectionId));

        if (nodes.Count == 0)
        {
            return;
        }

        _loadingChoices = true;
        NodeChoices = [AllNodesChoice, .. nodes.Select(n => n.IsReplica ? n.Name + ReplicaSuffix : n.Name)];
        SelectedNodeChoice = AllNodesChoice;
        _loadingChoices = false;
    }

    partial void OnSelectedNodeChoiceChanged(string value)
    {
        if (!_loadingChoices && value is not null)
        {
            OnSelectedNodeChanged();
        }
    }

    /// <summary>The user picked another node: reload.</summary>
    protected virtual void OnSelectedNodeChanged()
    {
    }
}
