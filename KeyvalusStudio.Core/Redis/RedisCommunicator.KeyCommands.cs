using StackExchange.Redis;

namespace KeyvalusStudio.Core.Redis;

/// <summary>Copy as command: the redis-cli commands that recreate a key.</summary>
public partial class RedisCommunicator
{
    /// <summary>Bigger keys are refused: the clipboard text would run to many megabytes.</summary>
    private const long MaxCommandElements = 100_000;

    /// <summary>Elements per command line, so a big hash does not end up as one enormous line.</summary>
    private const int ElementsPerLine = 100;

    /// <summary>
    /// redis-cli commands that recreate the key as it is now: SET / HSET / RPUSH / SADD / ZADD /
    /// XADD, then PEXPIRE when it has a TTL. Values are read as bytes and quoted so binary data
    /// survives a paste into this app's console or redis-cli.
    /// </summary>
    public async Task<string> GetKeyAsCommands(string connectionId, int databaseId, string keyName)
    {
        var db = GetDatabase(connectionId, databaseId);
        var key = RedisCommandLine.Quote(keyName);

        var type = await db.KeyTypeAsync(keyName);

        var length = type switch
        {
            RedisType.Hash => await db.HashLengthAsync(keyName),
            RedisType.List => await db.ListLengthAsync(keyName),
            RedisType.Set => await db.SetLengthAsync(keyName),
            RedisType.SortedSet => await db.SortedSetLengthAsync(keyName),
            RedisType.Stream => await db.StreamLengthAsync(keyName),
            _ => 1
        };

        if (length > MaxCommandElements)
        {
            throw new InvalidOperationException(
                $"The key has {length:N0} elements; copying more than {MaxCommandElements:N0} as commands is not supported.");
        }

        var lines = new List<string>();

        switch (type)
        {
            case RedisType.None:
                throw new InvalidOperationException("The key does not exist anymore.");

            case RedisType.String:
                lines.Add($"SET {key} {QuoteValue(await db.StringGetAsync(keyName))}");
                break;

            case RedisType.Hash:
                // Pairs stay on one line: a chunk boundary must not split a field from its value.
                foreach (var chunk in (await db.HashGetAllAsync(keyName)).Chunk(ElementsPerLine / 2))
                {
                    lines.Add($"HSET {key} {string.Join(" ", chunk.Select(e => $"{QuoteValue(e.Name)} {QuoteValue(e.Value)}"))}");
                }
                break;

            case RedisType.List:
                AddChunked(lines, key, "RPUSH", (await db.ListRangeAsync(keyName)).Select(QuoteValue));
                break;

            case RedisType.Set:
                AddChunked(lines, key, "SADD", (await db.SetMembersAsync(keyName)).Select(QuoteValue));
                break;

            case RedisType.SortedSet:
                foreach (var chunk in (await db.SortedSetRangeByRankWithScoresAsync(keyName)).Chunk(ElementsPerLine / 2))
                {
                    lines.Add($"ZADD {key} {string.Join(" ", chunk.Select(e => $"{FormatScore(e.Score)} {QuoteValue(e.Element)}"))}");
                }
                break;

            case RedisType.Stream:
                foreach (var entry in await db.StreamRangeAsync(keyName))
                {
                    lines.Add($"XADD {key} {entry.Id} {string.Join(" ", entry.Values.Select(v => $"{QuoteValue(v.Name)} {QuoteValue(v.Value)}"))}");
                }
                break;

            default:
                throw new NotSupportedException($"Copying a {type} key as commands is not supported.");
        }

        if (await db.KeyTimeToLiveAsync(keyName) is { } ttl)
        {
            lines.Add($"PEXPIRE {key} {(long)ttl.TotalMilliseconds}");
        }

        return string.Join(Environment.NewLine, lines);
    }

    private static string QuoteValue(RedisValue value)
    {
        return RedisCommandLine.Quote((byte[])value);
    }

    /// <summary>One command line per <see cref="ElementsPerLine"/> arguments.</summary>
    private static void AddChunked(List<string> lines, string key, string command, IEnumerable<string> arguments)
    {
        foreach (var chunk in arguments.Chunk(ElementsPerLine))
        {
            lines.Add($"{command} {key} {string.Join(" ", chunk)}");
        }
    }

    private static string FormatScore(double score)
    {
        return double.IsPositiveInfinity(score) ? "+inf"
            : double.IsNegativeInfinity(score) ? "-inf"
            : score.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
    }
}
