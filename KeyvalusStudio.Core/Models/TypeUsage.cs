using StackExchange.Redis;

namespace KeyvalusStudio.Core.Models;

/// <summary>Keys and memory for one key type.</summary>
public sealed class TypeUsage
{
    public RedisType Type { get; init; }

    public long Keys { get; set; }

    public long Bytes { get; set; }

    public long NoTtlKeys { get; set; }
}
