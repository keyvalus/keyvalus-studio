using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using KeyvalusStudio.App.ViewModels;

namespace KeyvalusStudio.App.Views;

public partial class ServerExplorerView : UserControl
{
    public ServerExplorerView()
    {
        InitializeComponent();
    }

    /// <summary>The node under the pointer (or the focused one, for the menu key / Shift+F10).</summary>
    private static ExplorerNode NodeOf(object source) =>
        (source as Control)?.FindLogicalAncestorOfType<TreeViewItem>(includeSelf: true)?.DataContext as ExplorerNode;

    /// <summary>
    /// Right-click selects the node and opens the menu for its kind with the
    /// node as DataContext.
    /// </summary>
    private void OnTreeContextRequested(object sender, ContextRequestedEventArgs e)
    {
        var node = NodeOf(e.Source) ?? (DataContext as ServerExplorerViewModel)?.SelectedNode;

        var key = node?.Kind switch
        {
            NodeKind.Server => "ServerMenu",
            NodeKind.Database => "DatabaseMenu",
            NodeKind.Folder => "FolderMenu",
            NodeKind.Key => "KeyMenu",
            _ => null
        };

        if (node is null || key is null || !Resources.TryGetValue(key, out var resource) || resource is not ContextMenu menu)
        {
            return;
        }

        if (DataContext is ServerExplorerViewModel vm)
        {
            vm.SelectedNode = node;
        }

        menu.DataContext = node;
        menu.Open(e.Source as Control ?? Tree);
        e.Handled = true;
    }

    /// <summary>Double-click opens a key (a folder or database just expands, which the tree does itself).</summary>
    private void OnTreeDoubleTapped(object sender, TappedEventArgs e)
    {
        if (NodeOf(e.Source) is { IsKey: true } node && DataContext is ServerExplorerViewModel vm)
        {
            vm.OpenKeyCommand.Execute(node);
        }
    }
}
