using System.ComponentModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace KeyvalusStudio.App.ViewModels;

/// <summary>A saved connection in the Start Window's list; follows its Server Explorer node.</summary>
public sealed partial class StartConnectionRow : ObservableObject
{
    private readonly StartPageViewModel _page;

    public StartConnectionRow(ExplorerNode node, StartPageViewModel page)
    {
        Node = node;
        _page = page;
        node.PropertyChanged += OnNodeChanged;
    }

    public ExplorerNode Node { get; }

    private ServerExplorerViewModel Explorer => Node.Owner;

    public string Name => Node.Name;

    /// <summary>host:port, or the Sentinel service name.</summary>
    public string Address => Node.Connection is { ServiceName: { Length: > 0 } service } ? $"Sentinel: {service}" : Node.Connection?.ConnectionString;

    public IBrush CategoryBrush => Node.CategoryBrush;

    public Geometry CategoryShape => Node.CategoryShape;

    public bool HasCategory => Node.HasCategory;

    public bool IsConnected => Node.IsConnected;

    public bool ReadOnly => Node.ReadOnly;

    public bool IsPinned => Node.Connection?.Pinned == true;

    public string PinHeader => IsPinned ? "Unpin" : "Pin";

    /// <summary>"Today, 14:05", "Yesterday", "3 days ago", or "Never used".</summary>
    public string LastUsedText
    {
        get
        {
            if (Node.Connection?.LastUsed is not { } last)
            {
                return "Never used";
            }

            var days = (DateTime.Today - last.Date).Days;

            return days switch
            {
                <= 0 => $"Today, {last:HH:mm}",
                1 => "Yesterday",
                < 30 => $"{days} days ago",
                _ => last.ToString("d")
            };
        }
    }

    private void OnNodeChanged(object sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ExplorerNode.IsConnected):
                OnPropertyChanged(nameof(IsConnected));
                OnPropertyChanged(nameof(LastUsedText));
                break;
            case nameof(ExplorerNode.CategoryBrush):
            case nameof(ExplorerNode.CategoryShape):
                OnPropertyChanged(nameof(CategoryBrush));
                OnPropertyChanged(nameof(CategoryShape));
                OnPropertyChanged(nameof(HasCategory));
                break;
        }
    }

    /// <summary>The list is rebuilt: stop following the node.</summary>
    public void Detach() => Node.PropertyChanged -= OnNodeChanged;

    /// <summary>A click: selects the connection in Server Explorer and connects it.</summary>
    [RelayCommand]
    private void Open()
    {
        Explorer.SelectedNode = Node;

        if (!Node.IsConnected)
        {
            Explorer.ConnectCommand.Execute(Node);
        }
    }

    [RelayCommand]
    private Task Edit() => Explorer.ModifyConnectionCommand.ExecuteAsync(Node);

    [RelayCommand]
    private Task Duplicate() => Explorer.CreateConnectionLikeCommand.ExecuteAsync(Node);

    [RelayCommand]
    private Task Delete() => Explorer.DeleteConnectionCommand.ExecuteAsync(Node);

    [RelayCommand]
    private void TogglePin()
    {
        if (Node.Connection is { } connection)
        {
            connection.Pinned = !connection.Pinned;
            _page.Refresh();
        }
    }
}
