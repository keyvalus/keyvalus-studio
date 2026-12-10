using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using KeyvalusStudio.Core.Configuration;
using KeyvalusStudio.Core.Models;

namespace KeyvalusStudio.App.ViewModels;

/// <summary>One row of Server Explorer: a connection, database, namespace folder or key.</summary>
public partial class ExplorerNode(NodeKind kind, string name, ServerExplorerViewModel owner, ExplorerNode parent = null)
    : ViewModelBase
{
    /// <summary>Connection nodes: the category's shape and color; set again when Options changes the categories.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCategory))]
    private Geometry _categoryShape;

    [ObservableProperty] private IBrush _categoryBrush;

    [ObservableProperty] private ObservableCollection<ExplorerNode> _children = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Caption))]
    private long _count = -1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Icon))]
    private bool _isExpanded;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Icon))]
    private bool _isConnected;

    /// <summary>Server nodes: the server runs in cluster mode (known once connected), shown as a badge.</summary>
    [ObservableProperty]
    private bool _isCluster;

    /// <summary>Server nodes: the cluster's primaries and replicas, e.g. "3 primaries, 3 replicas", for the badge's tooltip.</summary>
    [ObservableProperty] private string _clusterSummary;

    /// <summary>Database nodes: the filter set with Filter Database, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Caption))]
    [NotifyPropertyChangedFor(nameof(IsFiltered))]
    private FilterModel _filter;

    public NodeKind Kind { get; } = kind;

    public string Name { get; } = name;

    /// <summary>For the node's context menu, which binds to the explorer's commands.</summary>
    public ServerExplorerViewModel Owner { get; } = owner;

    public ExplorerNode Parent { get; } = parent;

    public string ConnectionId { get; init; } = "";

    public int DatabaseId { get; init; }

    /// <summary>Server nodes only.</summary>
    public ConnectionModel Connection { get; init; }

    /// <summary>Key nodes only: the full key name (the node shows the part after its folder).</summary>
    public string KeyName { get; init; }

    /// <summary>Connection nodes only; other nodes ask <see cref="IsWritable"/>.</summary>
    public bool ReadOnly { get; init; }

    public bool HasCategory => CategoryShape is not null;

    internal KeyFolder Folder { get; set; }

    /// <summary>Folder nodes: the key prefix up to the folder ("user:1001"), for its key pattern.</summary>
    public string FolderPath { get; init; }

    public bool IsFiltered => Filter is not null;

    internal CancellationTokenSource LoadCts { get; set; }

    /// <summary>True once the real children replaced the "Loading…" placeholder.</summary>
    internal bool IsLoaded { get; set; }

    internal bool IsLoading { get; set; }

    public bool IsServer => Kind == NodeKind.Server;

    public bool IsDatabase => Kind == NodeKind.Database;

    public bool IsFolder => Kind == NodeKind.Folder;

    public bool IsKey => Kind == NodeKind.Key;

    /// <summary>The connection node this node belongs to (itself for a connection).</summary>
    public ExplorerNode Server => AncestorOrSelf(NodeKind.Server);

    /// <summary>The database node this node belongs to; null for a connection.</summary>
    public ExplorerNode Database => AncestorOrSelf(NodeKind.Database);

    /// <summary>False on a read-only connection: writes are refused there, so their menu items are disabled.</summary>
    public bool IsWritable => Server is { ReadOnly: false };

    public bool HasIcon => Kind != NodeKind.Message;

    public string Caption => Kind switch
    {
        NodeKind.Server => ReadOnly ? $"{Name} [read-only]" : Name,
        // The count only when there is one, without a thousands separator.
        NodeKind.Database when Filter is not null => $"{Name}{CountText} [Filtered by: {Filter.Pattern}]",
        _ => $"{Name}{CountText}"
    };

    public string Icon => Kind switch
    {
        NodeKind.Server => IsConnected ? Icons.ConnOpened : Icons.ConnClosed,
        NodeKind.Database => Icons.Database,
        NodeKind.Folder => IsExpanded ? Icons.FolderOpened : Icons.FolderClosed,
        _ => Icons.Key
    };

    private string CountText => Count > 0 ? $" ({Count})" : "";

    /// <summary>Shows "Loading…" so the node gets an expander; opening it loads the real children.</summary>
    internal void ResetChildren()
    {
        LoadCts?.Cancel();
        IsLoaded = false;
        Folder = null;
        Children = [new ExplorerNode(NodeKind.Message, "Loading…", Owner, this)];
    }

    public IEnumerable<ExplorerNode> Descendants()
    {
        foreach (var child in Children)
        {
            yield return child;

            foreach (var grandChild in child.Descendants())
            {
                yield return grandChild;
            }
        }
    }

    /// <summary>
    /// An empty database has nothing to expand (no expander until a node has children); once it gets
    /// keys, it can be expanded again.
    /// </summary>
    partial void OnCountChanged(long oldValue, long newValue)
    {
        if (Kind == NodeKind.Database && !IsLoaded && oldValue <= 0 && newValue > 0 && Children.Count == 0)
        {
            ResetChildren();
        }
    }

    partial void OnIsExpandedChanged(bool value)
    {
        if (value)
        {
            _ = Owner.OnExpandedAsync(this);
        }
    }

    /// <summary>This node or the nearest one above it of the given kind; null if there is none.</summary>
    private ExplorerNode AncestorOrSelf(NodeKind kind)
    {
        var node = this;

        while (node is not null && node.Kind != kind)
        {
            node = node.Parent;
        }

        return node;
    }
}
