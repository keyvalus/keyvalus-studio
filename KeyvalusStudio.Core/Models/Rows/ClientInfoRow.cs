using StackExchange.Redis;

namespace KeyvalusStudio.Core.Models.Rows;

public class ClientInfoRow(ClientInfo client)
{
    public long Id { get; set; } = client.Id;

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