namespace RemlexonStudio.Core.Models;

/// <summary>One entry of SLOWLOG GET.</summary>
public sealed class SlowLogEntry
{
    public long Id { get; init; }

    /// <summary>When the command ran, in local time.</summary>
    public DateTime Time { get; init; }

    /// <summary>Execution time in milliseconds (the server records microseconds).</summary>
    public double DurationMs { get; init; }

    /// <summary>The command and its arguments as the server recorded them (long ones are cut by the server).</summary>
    public string Command { get; init; }

    /// <summary>ip:port of the client that sent it; Redis 4.0 and later.</summary>
    public string Client { get; init; }

    /// <summary>The name the client set with CLIENT SETNAME; Redis 4.0 and later.</summary>
    public string ClientName { get; init; }

    /// <summary>The cluster node that logged it (host:port); null on a server that isn't a cluster.</summary>
    public string Node { get; init; }
}
