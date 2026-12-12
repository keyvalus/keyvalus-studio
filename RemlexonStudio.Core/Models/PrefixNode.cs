namespace RemlexonStudio.Core.Models;

/// <summary>
/// One prefix ("folder") in the analyzer's tree. Totals include every key below it; keys themselves
/// are not kept, so a scan of millions of keys stays small.
/// </summary>
public sealed class PrefixNode
{
    internal Dictionary<string, PrefixNode> ChildMap;

    public string Name { get; init; }

    /// <summary>
    /// SCAN pattern for the keys below this node, e.g. "user:*:profile:*" (ID segments become *).
    /// Null where no pattern singles the keys out: the overflow bucket and keys without a prefix.
    /// </summary>
    public string Pattern { get; init; }

    /// <summary>True for the bucket that collects folders past <see cref="MemoryReport.MaxChildrenPerPrefix"/>.</summary>
    public bool IsOverflow { get; init; }

    /// <summary>True for the bucket of keys that end at this level (no further separator).</summary>
    public bool IsKeysBucket { get; init; }

    /// <summary>A bucket of keys with the same final name below an ID, e.g. the "profile" of "user:{id}:profile".</summary>
    public bool IsLeafGroup { get; init; }

    public long Keys { get; internal set; }

    public long Bytes { get; internal set; }

    public long NoTtlKeys { get; internal set; }

    public IEnumerable<PrefixNode> Children => ChildMap?.Values ?? Enumerable.Empty<PrefixNode>();
}
