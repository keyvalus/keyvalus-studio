using StackExchange.Redis;

namespace RemlexonStudio.Core.Models.Rows;

/// <param name="client">A client from CLIENT LIST.</param>
/// <param name="node">The cluster node it is connected to (host:port); null on a server that isn't a cluster.</param>
public class ClientInfoRow(ClientInfo client, string node = null)
{
    public long Id { get; set; } = client.Id;

    /// <summary>The cluster node the client is connected to; the Node column shows only on a cluster.</summary>
    public string Node { get; set; } = node;

    public string Name { get; set; } = client.Name;

    public string Host { get; set; } = client.Host;

    public int Port { get; set; } = client.Port;

    public int Database { get; set; } = client.Database;

    public ClientType ClientType { get; set; } = client.ClientType;

    public int AgeSeconds { get; set; } = client.AgeSeconds;

    public ClientFlags Flags { get; set; } = client.Flags;

    public string FlagsRaw { get; set; } = client.FlagsRaw;

    public int IdleSeconds { get; set; } = client.IdleSeconds;

    public string LastCommand { get; set; } = client.LastCommand;

    public int PatternSubscriptionCount { get; set; } = client.PatternSubscriptionCount;

    public int SubscriptionCount { get; set; } = client.SubscriptionCount;

    public int TransactionCommandLength { get; set; } = client.TransactionCommandLength;
}