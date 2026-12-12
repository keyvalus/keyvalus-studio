using System.Net;
using StackExchange.Redis.Configuration;

namespace RemlexonStudio.Core.Configuration;

/// <summary>
/// Where the library's socket really connects for each server address it knows. A Redis Cluster tells clients its
/// nodes' addresses as the nodes see them (a Docker network's 172.18.0.x, a private 10.x behind NAT, or addresses
/// only the SSH host can reach), so each one is mapped: first through the connection's address map, then, with an
/// SSH tunnel, through a forward of its own. The library keeps the announced addresses as the nodes' names.
/// </summary>
public sealed class NodeAddressTunnel(Func<EndPoint, EndPoint> map) : Tunnel
{
    public override ValueTask<EndPoint> GetSocketConnectEndpointAsync(EndPoint endpoint, CancellationToken cancellationToken)
    {
        return new ValueTask<EndPoint>(map(endpoint) ?? endpoint);
    }

    public override string ToString() => "node address map";

    /// <summary>
    /// Reads an address map: entries "announced=reachable" separated by commas, semicolons or new lines, each side
    /// host:port, or a host alone to map every port of that host ("172.18.0.2=127.0.0.1").
    /// </summary>
    /// <exception cref="FormatException">An entry isn't announced=reachable.</exception>
    public static IReadOnlyList<(string FromHost, int? FromPort, string ToHost, int? ToPort)> ParseMap(string text)
    {
        var entries = new List<(string, int?, string, int?)>();

        foreach (var raw in (text ?? "").Split([',', ';', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var sides = raw.Split('=', StringSplitOptions.TrimEntries);

            if (sides.Length != 2 || !TryParseAddress(sides[0], out var fromHost, out var fromPort) ||
                !TryParseAddress(sides[1], out var toHost, out var toPort) || (fromPort is null && toPort is not null))
            {
                throw new FormatException($"\"{raw}\" isn't an address map entry: write announced=reachable, as host:port=host:port or host=host.");
            }

            entries.Add((fromHost, fromPort, toHost, toPort));
        }

        return entries;
    }

    /// <summary>Applies a parsed map to an address; null when no entry matches.</summary>
    public static (string Host, int Port)? Apply(IReadOnlyList<(string FromHost, int? FromPort, string ToHost, int? ToPort)> map, string host, int port)
    {
        // An entry with a port wins over one for the whole host.
        foreach (var entry in map.OrderBy(e => e.FromPort is null))
        {
            if (string.Equals(entry.FromHost, host, StringComparison.OrdinalIgnoreCase) && (entry.FromPort is null || entry.FromPort == port))
            {
                return (entry.ToHost, entry.ToPort ?? port);
            }
        }

        return null;
    }

    /// <summary>host:port, [ipv6]:port or a host alone.</summary>
    private static bool TryParseAddress(string text, out string host, out int? port)
    {
        host = null;
        port = null;

        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var colon = text.LastIndexOf(':');

        // A bare IPv6 address has colons but no port.
        if (colon > 0 && text.IndexOf(':') == colon || (text.StartsWith('[') && colon > text.IndexOf(']')))
        {
            if (!int.TryParse(text[(colon + 1)..], out var p) || p is < 1 or > 65535)
            {
                return false;
            }

            host = text[..colon].Trim('[', ']');
            port = p;
        }
        else
        {
            host = text.Trim('[', ']');
        }

        return host.Length > 0;
    }

    /// <summary>An endpoint's host and port.</summary>
    public static (string Host, int Port) Split(EndPoint endPoint) => endPoint switch
    {
        DnsEndPoint dns => (dns.Host, dns.Port),
        IPEndPoint ip => (ip.Address.ToString(), ip.Port),
        _ => throw new NotSupportedException($"Unsupported endpoint: {endPoint}")
    };
}
