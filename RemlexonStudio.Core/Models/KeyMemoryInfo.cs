using StackExchange.Redis;

namespace RemlexonStudio.Core.Models;

/// <summary>One key as the memory analyzer measured it.</summary>
public sealed class KeyMemoryInfo
{
    public string Key { get; init; }

    public RedisType Type { get; init; }

    /// <summary>MEMORY USAGE: the key, its value and Redis' own overhead, in bytes.</summary>
    public long Bytes { get; init; }

    /// <summary>Null when the key never expires.</summary>
    public TimeSpan? Ttl { get; init; }

    /// <summary>Elements in the value (list items, hash fields, string length); filled in for the biggest keys only.</summary>
    public long? Length { get; set; }
}
