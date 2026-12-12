using System.Text;

namespace RemlexonStudio.Core.ImportExport;

/// <summary>
/// CSV formatting and file naming for the keys export.
/// </summary>
public static class CsvExport
{
    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    /// <summary>
    /// First cell of the row, right after "sep=", that says the file is a keys export and which key
    /// type it holds: "#RemlexonStudio,Hash" (one file), or "#RemlexonStudio,Hash,user:1" (one file
    /// per key, with the exact key name, which the file name can only approximate).
    /// </summary>
    public const string Marker = "#RemlexonStudio";

    /// <summary>The marker version 1.0.0 wrote, when the app was Keyvalus Studio. Still read, never written.</summary>
    public const string OldMarker = "#KeyvalusStudio";

    /// <summary>
    /// Quotes a field when it contains the separator, a quote, a line break, or leading/trailing
    /// spaces, doubling any quotes inside (RFC 4180). Values used to be written raw, so a comma or
    /// newline in a key or value split it across columns or rows.
    /// </summary>
    public static string EscapeField(string value, char separator = Constants.CsvSeparator)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var needsQuotes = value.IndexOfAny([separator, '"', '\r', '\n']) >= 0 ||
                          char.IsWhiteSpace(value[0]) || char.IsWhiteSpace(value[^1]);

        return needsQuotes
            ? $"\"{value.Replace("\"", "\"\"")}\""
            : value;
    }

    public static void AppendMarker(StringBuilder csv, StackExchange.Redis.RedisType type, string keyName = null)
    {
        if (keyName is null)
        {
            AppendRow(csv, Marker, type.ToString());
        }
        else
        {
            AppendRow(csv, Marker, type.ToString(), keyName);
        }
    }

    /// <summary>
    /// The row that starts a key in a one-file export. Its shape differs from the key's own rows so
    /// the two cannot be mixed up: one column for types whose rows have two (Hash, SortedSet,
    /// Stream), two columns with the second empty for types whose rows have one (List, Set).
    /// A Hash used to get "name:," too, which a field ending in ":" with an empty value matched.
    /// </summary>
    public static void AppendKeyHeader(StringBuilder csv, StackExchange.Redis.RedisType type, string keyName)
    {
        if (type is StackExchange.Redis.RedisType.List or StackExchange.Redis.RedisType.Set)
        {
            AppendRow(csv, $"{keyName}:", string.Empty);
        }
        else
        {
            AppendRow(csv, $"{keyName}:");
        }
    }

    /// <summary>Appends one CSV row made of <paramref name="fields"/>, each escaped.</summary>
    public static void AppendRow(StringBuilder csv, params string[] fields)
    {
        // A row of one empty field would be a blank line, which readers skip: an empty list item
        // or set member was lost on the way back. Quoted, it stays a row.
        if (fields.Length == 1 && string.IsNullOrEmpty(fields[0]))
        {
            csv.Append("\"\"\r\n");
            return;
        }

        for (var i = 0; i < fields.Length; i++)
        {
            if (i > 0)
            {
                csv.Append(Constants.CsvSeparator);
            }

            csv.Append(EscapeField(fields[i]));
        }

        csv.Append("\r\n");
    }

    /// <summary>
    /// Turns a key name into a file name that Windows accepts and that is unique within one export.
    /// </summary>
    /// <remarks>
    /// The key used to be used as the file name as is. A namespaced key such as "user:1" then named
    /// an NTFS alternate data stream (stream "1" of a file "user"), and keys with "/", "?", "*" etc.
    /// failed outright; it also had no extension unless a timestamp was added. Here every character
    /// Windows rejects becomes "_", device names get a "_" prefix, trailing dots and spaces go,
    /// long names are shortened, and a name already used in this export gets " (2)", " (3)", ...
    /// </remarks>
    /// <param name="extension"></param>
    /// <param name="usedNames">Names already produced in this export; the result is added to it.</param>
    /// <param name="key"></param>
    /// <param name="suffix"></param>
    public static string ToFileName(string key, string suffix, string extension, ISet<string> usedNames)
    {
        var invalid = Path.GetInvalidFileNameChars();

        var sb = new StringBuilder(key?.Length ?? 0);

        foreach (var c in key ?? string.Empty)
        {
            sb.Append(Array.IndexOf(invalid, c) >= 0 ? '_' : c);
        }

        var name = sb.ToString().TrimEnd('.', ' ');

        if (name.Length == 0)
        {
            name = "_";
        }

        // Windows treats "NUL", "NUL.txt" etc. as devices whatever the extension.
        var stem = name.Split('.')[0];

        if (ReservedNames.Contains(stem))
        {
            name = "_" + name;
        }

        // Keep the whole name comfortably under the 255-character component limit.
        const int maxStemLength = 180;

        if (name.Length > maxStemLength)
        {
            name = name[..maxStemLength];
        }

        name += suffix;

        var candidate = name + extension;

        for (var n = 2; !usedNames.Add(candidate); n++)
        {
            candidate = $"{name} ({n}){extension}";
        }

        return candidate;
    }

    /// <summary>
    /// Adds a timestamp before the extension of <paramref name="path"/>. The old code cut the last
    /// four characters assuming ".csv", which mangled any other name and threw on short ones.
    /// </summary>
    public static string AddTimestamp(string path, DateTime now, string defaultExtension)
    {
        var directory = Path.GetDirectoryName(path) ?? string.Empty;
        var extension = Path.GetExtension(path);

        if (string.IsNullOrEmpty(extension))
        {
            extension = defaultExtension;
        }

        var name = $"{Path.GetFileNameWithoutExtension(path)}_{now:yyyyMMddHHmmssffff}{extension}";

        return Path.Combine(directory, name);
    }
}
