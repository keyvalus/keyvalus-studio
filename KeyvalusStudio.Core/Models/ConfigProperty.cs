namespace KeyvalusStudio.Core.Models;

public class ConfigProperty
{
    public string Name { get; set; }

    public string Value { get; set; }

    public string ConnectionId { get; set; }

    /// <summary>The cluster node to set it on (host:port); null for the server, or every node of a cluster.</summary>
    public string Node { get; set; }
}
