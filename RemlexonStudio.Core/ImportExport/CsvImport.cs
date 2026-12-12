using StackExchange.Redis;
using System.Globalization;
using System.Text;
using RemlexonStudio.Core.Redis;

namespace RemlexonStudio.Core.ImportExport;

/// <summary>
/// Reads the CSV files the keys export writes, so they can be imported again.
/// </summary>
/// <remarks>
/// The export writes one of two layouts:
/// <list type="bullet">
/// <item>A single file. For String keys every row is "key,value". For the other types each key
/// starts with a header row: "key:" alone for Hash, SortedSet and Stream (whose rows have two
/// columns), "key:," for List and Set (whose rows have one).</item>
/// <item>One file per key, holding only the rows.</item>
/// </list>
/// Files written since the format got a "#RemlexonStudio,Type[,key]" row (see
/// <see cref="CsvExport.Marker"/>) say which type they hold and, one file per key, the exact key
/// name. Older files do not: the type is then the caller's, the key name comes from the file name,
/// and every type used the "key:," header - which for a Hash is the same as a field ending in ":"
/// with an empty value, so old Hash files keep that ambiguity.
/// </remarks>
public static class CsvImport
{
    /// <summary>
    /// Splits CSV text into rows of fields (RFC 4180: quoted fields may hold the separator, doubled
    /// quotes and line breaks). A leading "sep=x" line, which the export writes for Excel, sets the
    /// separator and is skipped. Blank lines are skipped.
    /// </summary>
    public static List<(int Line, string[] Fields)> ReadRows(string text)
    {
        var rows = new List<(int, string[])>();

        if (string.IsNullOrEmpty(text))
        {
            return rows;
        }

        var position = 0;
        var line = 1;
        var separator = Constants.CsvSeparator;

        if (text[0] == '﻿')
        {
            position = 1;
        }

        if (text.AsSpan(position).StartsWith("sep=", StringComparison.OrdinalIgnoreCase) && text.Length > position + 4)
        {
            separator = text[position + 4];
            position += 5;

            while (position < text.Length && text[position] is '\r' or '\n')
            {
                if (text[position] == '\n')
                {
                    line++;
                }

                position++;
            }
        }

        var fields = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        var rowLine = line;
        var rowHasContent = false;

        for (; position < text.Length; position++)
        {
            var c = text[position];

            if (quoted)
            {
                if (c == '"')
                {
                    if (position + 1 < text.Length && text[position + 1] == '"')
                    {
                        field.Append('"');
                        position++;
                    }
                    else
                    {
                        quoted = false;
                    }
                }
                else
                {
                    if (c == '\n')
                    {
                        line++;
                    }

                    field.Append(c);
                }

                continue;
            }

            switch (c)
            {
                case '"' when field.Length == 0:
                    quoted = true;
                    rowHasContent = true;
                    break;

                case var s when s == separator:
                    EndField(fields, field);
                    break;

                case '\r' or '\n':
                    if (c == '\r' && position + 1 < text.Length && text[position + 1] == '\n')
                    {
                        position++;
                    }

                    EndRow(rows, fields, field, rowLine, ref rowHasContent);
                    line++;
                    rowLine = line;
                    break;

                default:
                    field.Append(c);
                    break;
            }
        }

        if (field.Length > 0 || fields.Count > 0 || rowHasContent)
        {
            EndRow(rows, fields, field, rowLine, ref rowHasContent);
        }

        return rows;
    }

    /// <summary>The type (and, one file per key, the key name) the file records, or null for an older file.</summary>
    public static ExportMarker ReadMarker(string text)
    {
        return ReadMarker(ReadRows(text));
    }

    /// <summary>
    /// Reads one export file holding keys of <paramref name="type"/>.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="fileKeyName">
    /// The key name for a one-key-per-file export from before the marker row (usually the file
    /// name); a marker row naming the key takes its place.
    /// </param>
    /// <param name="text"></param>
    /// <param name="source"></param>
    public static List<ImportedKey> Parse(string text, RedisType type, string fileKeyName, string source = null)
    {
        var rows = ReadRows(text);
        var keys = new List<ImportedKey>();

        var marker = ReadMarker(rows);

        if (marker is not null)
        {
            rows.RemoveAt(0);

            if (marker.KeyName is not null)
            {
                fileKeyName = marker.KeyName;
            }
        }

        if (type == RedisType.String)
        {
            foreach (var (line, fields) in rows)
            {
                switch (fields)
                {
                    // A file holding just a value.
                    case [var value] when rows.Count == 1 && !string.IsNullOrEmpty(fileKeyName):
                        keys.Add(NewKey(fileKeyName, source, [value]));
                        break;

                    case [{ Length: > 0 } name, var value]:
                        keys.Add(NewKey(name, source, [value]));
                        break;

                    default:
                        keys.Add(new ImportedKey
                        {
                            Name = fields is [{ Length: > 0 } first, ..] ? first : $"(line {line})",
                            Source = source,
                            Error = $"Line {line}: a String row has to be \"key,value\"."
                        });
                        break;
                }
            }

            return keys;
        }

        // A file that names its key holds only that key's rows: nothing in it is a header.
        var allowHeaders = marker?.KeyName is null;
        var legacy = marker is null;

        ImportedKey current = null;

        foreach (var (line, fields) in rows)
        {
            if (allowHeaders && IsKeyHeader(type, fields, legacy))
            {
                current = new ImportedKey { Name = fields[0][..^1], Source = source };
                keys.Add(current);
                continue;
            }

            if (current is null)
            {
                // No header before the first value: a file exported one key per file.
                current = new ImportedKey { Name = fileKeyName, Source = source };
                keys.Add(current);

                if (string.IsNullOrEmpty(fileKeyName))
                {
                    current.Name = "(no key name)";
                    current.Error = $"Line {line}: the file has no \"key:\" row naming the key.";
                }
            }

            if (current.Error is not null)
            {
                continue;
            }

            if (ToRow(type, fields, out var row, out var error))
            {
                current.Rows.Add(row);
            }
            else
            {
                current.Error = $"Line {line}: {error}";
            }
        }

        foreach (var key in keys.Where(k => k.Error is null && k.Rows.Count == 0))
        {
            key.Error = "No rows: Redis cannot store an empty key.";
        }

        return keys;
    }

    /// <summary>
    /// The key type an export file holds: the one its marker row records, or else a guess from its
    /// first rows. List and Set files look the same, so a one-column file is taken as a List.
    /// </summary>
    public static RedisType GuessType(string text, bool severalFiles = false)
    {
        var rows = ReadRows(text);

        if (ReadMarker(rows) is { } marker)
        {
            return marker.Type;
        }

        rows = [.. rows.Take(200)];

        if (rows.Count == 0)
        {
            return RedisType.String;
        }

        var hasHeaders = rows.Any(r => LegacyHeader(r.Fields));
        var data = rows.Where(r => !LegacyHeader(r.Fields)).Select(r => r.Fields).ToList();

        if (data.Count == 0)
        {
            return RedisType.Hash;
        }

        if (data.All(f => f.Length == 1))
        {
            return RedisType.List;
        }

        if (data.All(f => f.Length == 2 && IsStreamId(f[0]) && f[1].TrimStart().StartsWith('{')))
        {
            return RedisType.Stream;
        }

        if (data.All(f => f.Length == 2 && TryParseScore(f[0], out _)))
        {
            return RedisType.SortedSet;
        }

        // "key,value" rows without any "key:" row: a String export, unless the files are one per
        // key (several were picked), which is how a Hash is exported to separate files.
        return hasHeaders || severalFiles ? RedisType.Hash : RedisType.String;
    }

    /// <summary>Reads a score the way the export writes it (invariant culture, "R"), plus inf/-inf.</summary>
    public static bool TryParseScore(string text, out double score)
    {
        switch (text?.Trim().ToLowerInvariant())
        {
            case "inf" or "+inf" or "∞":
                score = double.PositiveInfinity;
                return true;
            case "-inf" or "-∞":
                score = double.NegativeInfinity;
                return true;
        }

        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out score) && !double.IsNaN(score);
    }

    /// <summary>
    /// The key name for a one-key-per-file export: the file name without its extension and without
    /// the "_yyyyMMddHHmmssffff" timestamp the export can add.
    /// </summary>
    public static string KeyNameFromFile(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);

        var underscore = name.LastIndexOf('_');

        if (underscore > 0 && name.Length - underscore - 1 == 18 && name[(underscore + 1)..].All(char.IsAsciiDigit))
        {
            name = name[..underscore];
        }

        return name;
    }

    private static void EndField(List<string> fields, StringBuilder field)
    {
        fields.Add(field.ToString());
        field.Clear();
    }

    /// <summary>Ends the row; a blank line (one empty field, nothing quoted) adds no row.</summary>
    private static void EndRow(List<(int, string[])> rows, List<string> fields, StringBuilder field, int rowLine, ref bool rowHasContent)
    {
        EndField(fields, field);

        if (rowHasContent || fields.Count > 1 || fields[0].Length > 0)
        {
            rows.Add((rowLine, [.. fields]));
        }

        fields.Clear();
        rowHasContent = false;
    }

    /// <summary>An older export's "key:" row, which starts the rows of the next key.</summary>
    private static bool LegacyHeader(string[] f)
    {
        return f.Length == 2 && f[1].Length == 0 && f[0].Length > 1 && f[0][^1] == ':';
    }

    private static ExportMarker ReadMarker(List<(int Line, string[] Fields)> rows)
    {
        if (rows.Count == 0 || rows[0].Fields.Length < 2 || rows[0].Fields[0] is not (CsvExport.Marker or CsvExport.OldMarker) ||
            !Enum.TryParse<RedisType>(rows[0].Fields[1], ignoreCase: true, out var type))
        {
            return null;
        }

        return new ExportMarker(type, rows[0].Fields.Length > 2 && rows[0].Fields[2].Length > 0 ? rows[0].Fields[2] : null);
    }

    /// <summary>
    /// Whether a row starts a new key. Current files: "name:" alone where the rows have two columns
    /// (Hash, SortedSet, Stream), "name:," where they have one (List, Set). Older files used
    /// "name:," for every type; for SortedSet and Stream that cannot be a row (a score or an ID never
    /// ends in ":"), for a Hash it can, and an old Hash file is read the old way.
    /// </summary>
    private static bool IsKeyHeader(RedisType type, string[] fields, bool legacy)
    {
        var named = fields.Length > 0 && fields[0].Length > 1 && fields[0][^1] == ':';

        if (!named)
        {
            return false;
        }

        var twoColumnHeader = fields.Length == 2 && fields[1].Length == 0;

        return type switch
        {
            RedisType.List or RedisType.Set => twoColumnHeader,
            RedisType.SortedSet or RedisType.Stream => fields.Length == 1 || twoColumnHeader,
            RedisType.Hash => fields.Length == 1 || (legacy && twoColumnHeader),
            _ => false
        };
    }

    private static ImportedKey NewKey(string name, string source, string[] row)
    {
        var key = new ImportedKey { Name = name, Source = source };
        key.Rows.Add(row);
        return key;
    }

    private static bool ToRow(RedisType type, string[] fields, out string[] row, out string error)
    {
        row = null;
        error = null;

        switch (type)
        {
            case RedisType.List:
            case RedisType.Set:
                if (fields.Length != 1)
                {
                    error = $"a {type} row has one column, this one has {fields.Length}.";
                    return false;
                }

                row = [fields[0]];
                return true;

            case RedisType.SortedSet:
                if (fields.Length != 2)
                {
                    error = "a SortedSet row has to be \"score,member\".";
                    return false;
                }

                if (!TryParseScore(fields[0], out _))
                {
                    error = $"\"{fields[0]}\" is not a score.";
                    return false;
                }

                row = [fields[0], fields[1]];
                return true;

            case RedisType.Hash:
                if (fields.Length != 2)
                {
                    error = "a Hash row has to be \"field,value\".";
                    return false;
                }

                row = [fields[0], fields[1]];
                return true;

            case RedisType.Stream:
                if (fields.Length != 2)
                {
                    error = "a Stream row has to be \"id,{fields json}\".";
                    return false;
                }

                if (!IsStreamId(fields[0]))
                {
                    error = $"\"{fields[0]}\" is not a stream entry ID (ms-seq).";
                    return false;
                }

                if (!StreamFields.TryParse(fields[1], out _, out var fieldsError))
                {
                    error = fieldsError;
                    return false;
                }

                row = [fields[0], fields[1]];
                return true;

            default:
                error = $"{type} keys cannot be imported.";
                return false;
        }
    }

    private static bool IsStreamId(string text)
    {
        var dash = text.IndexOf('-');

        return dash > 0 && dash < text.Length - 1 &&
               ulong.TryParse(text.AsSpan(0, dash), NumberStyles.None, CultureInfo.InvariantCulture, out _) &&
               ulong.TryParse(text.AsSpan(dash + 1), NumberStyles.None, CultureInfo.InvariantCulture, out _);
    }
}
