namespace KeyvalusStudio.App.ViewModels;

/// <summary>
/// The keys of a database split into namespace folders, as Server Explorer shows them:
/// "user:1001:cart" with separator ":" sits in folder user → 1001. Built once off the UI thread;
/// tree nodes are only created for the folders the user opens.
/// </summary>
internal sealed class KeyFolder
{
    private readonly Dictionary<string, KeyFolder> _folders = new(StringComparer.Ordinal);

    /// <summary>Folders and keys in key order, so a folder sits where its first key would.</summary>
    public List<Entry> Entries { get; } = [];

    /// <summary>All keys under this folder, including sub-folders.</summary>
    public int KeyCount { get; private set; }

    /// <summary>
    /// The key prefix up to this folder, as it appears in the keys ("user:1001"); empty for the root.
    /// Used for the folder's SCAN pattern (RedisPattern.ForFolder).
    /// </summary>
    public string Path { get; private init; } = "";

    /// <param name="keys">Sorted key names.</param>
    /// <param name="separators">Every character is a separator; null or empty for a flat list.</param>
    /// <param name="ct"></param>
    public static KeyFolder Build(IReadOnlyList<string> keys, string separators, CancellationToken ct)
    {
        var root = new KeyFolder();
        var separatorChars = ToChars(separators);

        foreach (var key in keys)
        {
            ct.ThrowIfCancellationRequested();

            root.Add(key, 0, separatorChars);
        }

        return root;
    }

    public static char[] ToChars(string separators)
    {
        return string.IsNullOrEmpty(separators) ? null : separators.ToCharArray();
    }

    /// <summary>
    /// Files <paramref name="key"/> under this folder, reading its segments from <paramref name="start"/>
    /// (the position after this folder's path in the key). Also used for a key added to a folder that
    /// is not open yet in the tree.
    /// </summary>
    public void Add(string key, int start, char[] separatorChars)
    {
        var folder = this;
        folder.KeyCount++;

        if (separatorChars is not null)
        {
            int index;

            while ((index = key.IndexOfAny(separatorChars, start)) >= 0)
            {
                var segment = key[start..index];

                if (!folder._folders.TryGetValue(segment, out var child))
                {
                    child = new KeyFolder { Path = key[..index] };
                    folder._folders[segment] = child;
                    folder.Entries.Add(new Entry(segment, child, null));
                }

                folder = child;
                folder.KeyCount++;
                start = index + 1;
            }
        }

        // A key ending in a separator has no short name of its own.
        var shortName = start < key.Length ? key[start..] : key;

        folder.Entries.Add(new Entry(shortName, null, key));
    }

    public readonly record struct Entry(string Name, KeyFolder Folder, string Key);
}
