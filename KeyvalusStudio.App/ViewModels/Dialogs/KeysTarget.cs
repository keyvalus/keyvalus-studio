namespace KeyvalusStudio.App.ViewModels.Dialogs;

/// <summary>What a Set TTL / Delete Keys dialog works on, taken from the Server Explorer node.</summary>
public sealed record KeysTarget(string ConnectionId, int DatabaseId, NodeKind Kind, string KeyName = null,
    string FolderPath = null, string FilterPattern = null)
{
    public static KeysTarget From(ExplorerNode node)
    {
        return new KeysTarget(node.ConnectionId, node.DatabaseId, node.Kind,
            node.KeyName, node.FolderPath, node.Database?.Filter?.Pattern);
    }
}
