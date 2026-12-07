using KeyvalusStudio.Core.Configuration;
using KeyvalusStudio.Core.Models;
using StackExchange.Redis;
using System.Diagnostics;

namespace KeyvalusStudio.Core.Redis;

/// <summary>Memory analysis: SCAN with MEMORY USAGE, TYPE and TTL per key.</summary>
public partial class RedisCommunicator
{
    /// <summary>Keys measured per round trip. Each key costs three pipelined commands.</summary>
    private const int MemoryBatchSize = 500;

    /// <summary>
    /// Walks the keys matching <paramref name="pattern"/> with SCAN and measures each one with
    /// MEMORY USAGE, TYPE and TTL, handing every measured batch to <paramref name="onBatch"/>.
    /// Stops after <paramref name="maxKeys"/> keys when it is above zero. Logs one summary line,
    /// including when the user stops it.
    /// </summary>
    public async Task<long> AnalyzeMemory(string connectionId, int databaseId, string pattern, long maxKeys,
        Action<IReadOnlyList<KeyMemoryInfo>> onBatch, CancellationToken ct)
    {
        var stopwatch = Stopwatch.StartNew();
        var target = string.IsNullOrEmpty(pattern) ? "*" : pattern;

        long keysDone = 0;
        long bytesDone = 0;

        try
        {
            var conn = _connections[connectionId];
            var server = conn.GetServer();
            var db = conn.GetConnection().GetDatabase(databaseId);

            var batch = new List<RedisKey>(MemoryBatchSize);

            await foreach (var key in server.KeysAsync(databaseId, target, Config.Settings.General.LoadKeysPageSize)
                               .WithCancellation(ct))
            {
                batch.Add(key);

                if (maxKeys > 0 && keysDone + batch.Count >= maxKeys)
                {
                    break;
                }

                if (batch.Count == MemoryBatchSize)
                {
                    var (keys, bytes) = await MeasureBatch(db, batch, onBatch);
                    keysDone += keys;
                    bytesDone += bytes;
                }
            }

            if (batch.Count > 0)
            {
                ct.ThrowIfCancellationRequested();
                var (keys, bytes) = await MeasureBatch(db, batch, onBatch);
                keysDone += keys;
                bytesDone += bytes;
            }

            LogOperation(connectionId, databaseId, "MEMORY", $"USAGE {target}", $"OK, {MemorySummary(keysDone, bytesDone)}", stopwatch.Elapsed);

            return keysDone;
        }
        catch (OperationCanceledException)
        {
            LogOperation(connectionId, databaseId, "MEMORY", $"USAGE {target}", $"Stopped after {MemorySummary(keysDone, bytesDone)}", stopwatch.Elapsed);
            throw;
        }
        catch (Exception ex)
        {
            LogOperation(connectionId, databaseId, "MEMORY", $"USAGE {target}",
                keysDone > 0 ? $"after {MemorySummary(keysDone, bytesDone)}: {ErrorText(ex)}" : ErrorText(ex), stopwatch.Elapsed, failed: true);
            throw;
        }
    }

    /// <summary>Fills <see cref="KeyMemoryInfo.Length"/>: string length, or the number of items, fields or members.</summary>
    public async Task FillLengths(string connectionId, int databaseId, IReadOnlyList<KeyMemoryInfo> keys)
    {
        var db = GetDatabase(connectionId, databaseId);

        var tasks = keys.Select(k => k.Type switch
        {
            RedisType.String => db.StringLengthAsync(k.Key),
            RedisType.List => db.ListLengthAsync(k.Key),
            RedisType.Set => db.SetLengthAsync(k.Key),
            RedisType.SortedSet => db.SortedSetLengthAsync(k.Key),
            RedisType.Hash => db.HashLengthAsync(k.Key),
            RedisType.Stream => db.StreamLengthAsync(k.Key),
            _ => Task.FromResult(-1L)
        }).ToArray();

        for (var i = 0; i < keys.Count; i++)
        {
            try
            {
                var length = await tasks[i];
                keys[i].Length = length >= 0 ? length : null;
            }
            catch (RedisServerException)
            {
                // WRONGTYPE: the key was replaced by another type since the scan.
                keys[i].Length = null;
            }
        }
    }

    private static string MemorySummary(long keys, long bytes)
    {
        return $"{Count(keys, "key")}, {MemoryReport.FormatBytes(bytes)}";
    }

    /// <summary>Measures the batch, hands it on and empties it; returns how many keys and bytes it measured.</summary>
    private static async Task<(long Keys, long Bytes)> MeasureBatch(IDatabase db, List<RedisKey> batch,
        Action<IReadOnlyList<KeyMemoryInfo>> onBatch)
    {
        var measured = await MeasureKeys(db, batch);

        batch.Clear();
        onBatch(measured);

        return (measured.Count, measured.Sum(k => k.Bytes));
    }

    private static async Task<List<KeyMemoryInfo>> MeasureKeys(IDatabase db, List<RedisKey> keys)
    {
        // Issued together without awaiting in between, so the multiplexer pipelines them.
        var usage = new Task<RedisResult>[keys.Count];
        var types = new Task<RedisType>[keys.Count];
        var ttls = new Task<TimeSpan?>[keys.Count];

        for (var i = 0; i < keys.Count; i++)
        {
            usage[i] = db.ExecuteAsync("MEMORY", "USAGE", keys[i]);
            types[i] = db.KeyTypeAsync(keys[i]);
            ttls[i] = db.KeyTimeToLiveAsync(keys[i]);
        }

        try
        {
            await Task.WhenAll(Task.WhenAll(usage), Task.WhenAll(types), Task.WhenAll(ttls));
        }
        catch (RedisServerException ex) when (ex.Message.Contains("unknown command", StringComparison.OrdinalIgnoreCase) ||
                                              ex.Message.Contains("unknown subcommand", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "This server does not support MEMORY USAGE. It needs Redis 4.0 or later, and some hosted services disable the command.", ex);
        }

        var result = new List<KeyMemoryInfo>(keys.Count);

        for (var i = 0; i < keys.Count; i++)
        {
            var bytes = usage[i].Result;

            // Null: the key expired or was deleted between SCAN and MEMORY USAGE.
            if (bytes.IsNull || types[i].Result == RedisType.None)
            {
                continue;
            }

            result.Add(new KeyMemoryInfo
            {
                Key = keys[i],
                Bytes = (long)bytes,
                Type = types[i].Result,
                Ttl = ttls[i].Result
            });
        }

        return result;
    }
}
