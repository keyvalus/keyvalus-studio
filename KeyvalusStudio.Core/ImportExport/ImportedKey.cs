namespace KeyvalusStudio.Core.ImportExport;

/// <summary>One key read from an import file, with its rows in the shape the key type needs.</summary>
public sealed class ImportedKey
{
    public string Name { get; set; }

    /// <summary>The file the key came from.</summary>
    public string Source { get; init; }

    /// <summary>
    /// The key's rows: one field for String, List and Set; score and member for SortedSet; field
    /// and value for Hash; entry ID and fields JSON for Stream.
    /// </summary>
    public List<string[]> Rows { get; } = [];

    /// <summary>Why the key cannot be imported, or null when it can.</summary>
    public string Error { get; set; }
}
