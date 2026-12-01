using KeyvalusStudio.Core.Redis;
using StackExchange.Redis;
using System.Text;

namespace KeyvalusStudio.Core.Models;

/// <summary>
/// Running totals of a memory scan: per prefix, per type, and the biggest keys. Not thread-safe;
/// the caller adds from one thread and takes snapshots under its own lock.
/// </summary>
public sealed class MemoryReport
{
    /// <summary>
    /// Past this many folders a prefix lumps the rest into one "other prefixes" bucket, so a key
    /// scheme the ID detection misses cannot grow the tree without limit.
    /// </summary>
    public const int MaxChildrenPerPrefix = 500;

    /// <summary>Folders deeper than this are folded into their parent.</summary>
    public const int MaxDepth = 6;

    public const string KeysBucketName = "(keys at this level)";

    public const string RootKeysBucketName = "(keys without a prefix)";

    public const string OverflowName = "(other prefixes)";

    /// <summary>Shown for a segment that looks like an ID; see <see cref="LooksLikeId"/>.</summary>
    public const string IdName = "{id}";

    // Map keys for the two buckets; the leading NUL keeps them apart from any real folder name.
    private const string KeysMapKey = "\0keys";
    private const string OverflowMapKey = "\0overflow";

    private readonly char[] _separators;
    private readonly int _topCount;
    private readonly PriorityQueue<KeyMemoryInfo, long> _top = new();
    private readonly Dictionary<RedisType, TypeUsage> _types = new();

    public MemoryReport(string namespaceSeparator, int topCount = 100)
    {
        _separators = string.IsNullOrEmpty(namespaceSeparator) ? [] : namespaceSeparator.ToCharArray();
        _topCount = topCount;
        Root = new PrefixNode { Name = "" };
    }

    public PrefixNode Root { get; }

    public long Keys => Root.Keys;

    public long Bytes => Root.Bytes;

    public long NoTtlKeys => Root.NoTtlKeys;

    public long NoTtlBytes { get; private set; }

    public void Add(KeyMemoryInfo key)
    {
        var noTtl = key.Ttl is null;

        if (noTtl)
        {
            NoTtlBytes += key.Bytes;
        }

        AddToPrefixes(key, noTtl);

        if (!_types.TryGetValue(key.Type, out var type))
        {
            _types[key.Type] = type = new TypeUsage { Type = key.Type };
        }

        type.Keys++;
        type.Bytes += key.Bytes;

        if (noTtl)
        {
            type.NoTtlKeys++;
        }

        // Min-heap of the N biggest: the smallest of them is dropped when a bigger key arrives.
        if (_top.Count < _topCount)
        {
            _top.Enqueue(key, key.Bytes);
        }
        else if (_top.TryPeek(out _, out var smallest) && key.Bytes > smallest)
        {
            _top.DequeueEnqueue(key, key.Bytes);
        }
    }

    private void AddToPrefixes(KeyMemoryInfo key, bool noTtl)
    {
        var node = Root;
        Count(node, key.Bytes, noTtl);

        // Glob for the path so far: each segment escaped (or * for an ID), followed by the separator
        // that actually ended it, since the separator setting may list several characters.
        var glob = new StringBuilder();
        var start = 0;
        var depth = 0;

        for (var i = 0; i < key.Key.Length && depth < MaxDepth; i++)
        {
            if (Array.IndexOf(_separators, key.Key[i]) < 0)
            {
                continue;
            }

            var segment = key.Key[start..i];
            var isId = LooksLikeId(segment);

            glob.Append(isId ? "*" : RedisPattern.Escape(segment)).Append(RedisPattern.Escape(key.Key[i].ToString()));

            node = Folder(node, isId ? IdName : segment, glob.ToString());
            Count(node, key.Bytes, noTtl);

            // The overflow bucket has no structure below it.
            if (node.IsOverflow)
            {
                return;
            }

            start = i + 1;
            depth++;
        }

        // Keys that end at this level. Below an ID they are told apart by their own name, so
        // "user:{id}:profile" and "user:{id}:cart" get a line each; elsewhere they share one bucket,
        // which the window hides when it is a level's only child.
        var leaf = key.Key[start..];

        node = node.Name == IdName && depth > 0 && leaf.Length > 0 && !LooksLikeId(leaf)
            ? LeafGroup(node, leaf, glob + RedisPattern.Escape(leaf))
            : KeysBucket(node);

        Count(node, key.Bytes, noTtl);
    }

    private PrefixNode LeafGroup(PrefixNode parent, string leaf, string pattern)
    {
        parent.ChildMap ??= new Dictionary<string, PrefixNode>(StringComparer.Ordinal);

        var mapKey = "\0leaf:" + leaf;

        if (parent.ChildMap.TryGetValue(mapKey, out var group))
        {
            return group;
        }

        if (parent.ChildMap.Count >= MaxChildrenPerPrefix)
        {
            return KeysBucket(parent);
        }

        return parent.ChildMap[mapKey] = new PrefixNode { Name = leaf, Pattern = pattern, IsKeysBucket = true, IsLeafGroup = true };
    }

    /// <summary>
    /// Numbers, GUIDs and long tokens. Grouping them as one "{id}" folder turns 100,000 folders of
    /// one "user:1234:profile" key each into a single "user:{id}:profile" line.
    /// </summary>
    public static bool LooksLikeId(string segment)
    {
        if (segment.Length == 0)
        {
            return false;
        }

        if (segment.All(char.IsAsciiDigit))
        {
            return true;
        }

        if (segment.Length >= 16 && segment.All(c => char.IsAsciiHexDigit(c) || c == '-'))
        {
            return true;
        }

        return segment.Length >= 20 &&
               segment.Any(char.IsAsciiDigit) &&
               segment.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '=' or '+' or '/');
    }

    private static void Count(PrefixNode node, long bytes, bool noTtl)
    {
        node.Keys++;
        node.Bytes += bytes;

        if (noTtl)
        {
            node.NoTtlKeys++;
        }
    }

    private static PrefixNode Folder(PrefixNode parent, string name, string glob)
    {
        parent.ChildMap ??= new Dictionary<string, PrefixNode>(StringComparer.Ordinal);

        if (parent.ChildMap.TryGetValue(name, out var child))
        {
            return child;
        }

        if (parent.ChildMap.Count >= MaxChildrenPerPrefix)
        {
            if (!parent.ChildMap.TryGetValue(OverflowMapKey, out var overflow))
            {
                parent.ChildMap[OverflowMapKey] = overflow = new PrefixNode { Name = OverflowName, IsOverflow = true };
            }

            return overflow;
        }

        return parent.ChildMap[name] = new PrefixNode { Name = name, Pattern = glob + "*" };
    }

    private PrefixNode KeysBucket(PrefixNode parent)
    {
        parent.ChildMap ??= new Dictionary<string, PrefixNode>(StringComparer.Ordinal);

        if (!parent.ChildMap.TryGetValue(KeysMapKey, out var bucket))
        {
            parent.ChildMap[KeysMapKey] = bucket = new PrefixNode
            {
                Name = parent == Root ? RootKeysBucketName : KeysBucketName,
                Pattern = parent.Pattern,
                IsKeysBucket = true
            };
        }

        return bucket;
    }

    /// <summary>The biggest keys found so far, biggest first.</summary>
    public List<KeyMemoryInfo> TopKeys()
    {
        return [.. _top.UnorderedItems.Select(i => i.Element).OrderByDescending(k => k.Bytes)];
    }

    /// <summary>Copies of the per-type totals, biggest first.</summary>
    public List<TypeUsage> Types()
    {
        return
        [
            .. _types.Values
                .Select(t => new TypeUsage { Type = t.Type, Keys = t.Keys, Bytes = t.Bytes, NoTtlKeys = t.NoTtlKeys })
                .OrderByDescending(t => t.Bytes)
        ];
    }

    /// <summary>"1.2 GB", "340 KB", "96 B".</summary>
    public static string FormatBytes(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];

        double value = bytes;
        var unit = 0;

        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return unit == 0 ? $"{bytes:N0} B" : $"{value:0.#} {units[unit]}";
    }
}
