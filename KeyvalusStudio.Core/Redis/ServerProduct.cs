namespace KeyvalusStudio.Core.Redis;

/// <summary>
/// Which server a connection talks to, from its INFO fields: Redis or Valkey, and the real version.
/// </summary>
/// <remarks>
/// Valkey reports <c>redis_version:7.2.4</c> to clients that check for Redis features, and its own version
/// in <c>valkey_version</c> with <c>server_name:valkey</c>. Reading <c>redis_version</c> alone would show every
/// Valkey server as Redis 7.2.4.
/// </remarks>
public sealed record ServerProduct(string Name, string Version)
{
    public static ServerProduct FromInfo(IReadOnlyDictionary<string, string> info)
    {
        if (info.GetValueOrDefault("valkey_version") is { } valkey ||
            string.Equals(info.GetValueOrDefault("server_name"), "valkey", StringComparison.OrdinalIgnoreCase) &&
            (valkey = info.GetValueOrDefault("redis_version")) is not null)
        {
            return new ServerProduct("Valkey", valkey);
        }

        return info.GetValueOrDefault("redis_version") is { } redis ? new ServerProduct("Redis", redis) : null;
    }

    public bool IsValkey => Name == "Valkey";

    /// <summary>"Valkey 9.0.6", "Redis 8.0.5".</summary>
    public override string ToString() => $"{Name} {Version}";
}
