using System.Globalization;

namespace KeyvalusStudio.Core.Models;

/// <summary>One line of the Output window: a command that ran against a server, and how it went.</summary>
/// <remarks>
/// Entries are written once the result is known, so a line never claims a write that then failed.
/// The format is fixed-column, like a terminal log, so a column of OKs is easy to scan and a failure
/// stands out:
/// <code>
/// 14:32:05  Production (10.0.0.5:6379)  db0  SET       user:1   OK  3 ms
/// 14:32:09  Local (127.0.0.1:6379)      db2  HSET      cart:42  Failed: READONLY You can't write against a read only replica.
/// </code>
/// </remarks>
public class Log
{
    /// <summary>Keys longer than this are shortened, so one huge key cannot swamp the window.</summary>
    private const int MaxTargetLength = 200;

    /// <summary>Fits the common commands (RENAMENX, FLUSHALL); longer ones just push the line along.</summary>
    private const int CommandWidth = 8;

    public DateTime Time { get; init; } = DateTime.Now;

    /// <summary>The connection's name, as shown in Server Explorer.</summary>
    public string Connection { get; init; }

    /// <summary>host:port of the server.</summary>
    public string Endpoint { get; init; }

    /// <summary>Database the command ran in; null for server-wide commands such as FLUSHALL.</summary>
    public int? Database { get; init; }

    /// <summary>The Redis command, e.g. SET, HSET, SCAN, FLUSHDB.</summary>
    public string Command { get; init; }

    /// <summary>What the command acted on: a key, a pattern, "old → new" for a rename.</summary>
    public string Target { get; init; }

    /// <summary>"OK", a count such as "1,204 keys", or why nothing changed.</summary>
    public string Result { get; init; }

    public bool Failed { get; init; }

    public TimeSpan? Duration { get; init; }

    public override string ToString()
    {
        var parts = new List<string>(7)
        {
            Time.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
            FormatConnection(),
            Database is { } db ? $"db{db}" : "   ",
            (Command ?? "").PadRight(CommandWidth)
        };

        if (!string.IsNullOrEmpty(Target))
        {
            parts.Add(OneLine(Target, MaxTargetLength));
        }

        // Error messages are kept whole: the end of a connection error is usually the useful part.
        parts.Add(Failed ? $"Failed: {OneLine(Result, int.MaxValue)}" : Result ?? "OK");

        if (!Failed && Duration is { } duration)
        {
            parts.Add(FormatDuration(duration));
        }

        return string.Join("  ", parts);
    }

    private string FormatConnection()
    {
        // A connection named after its host ("127.0.0.1") would otherwise read "127.0.0.1 (127.0.0.1:6379)".
        var host = Endpoint?.Split(':')[0];

        if (string.IsNullOrWhiteSpace(Connection) ||
            string.Equals(Connection, Endpoint, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(Connection, host, StringComparison.OrdinalIgnoreCase))
        {
            return Endpoint ?? Connection ?? "";
        }

        return string.IsNullOrEmpty(Endpoint) ? Connection : $"{Connection} ({Endpoint})";
    }

    /// <summary>
    /// Keys and error messages may hold line breaks; shown raw they would split the entry over
    /// several lines and throw off the line limit.
    /// </summary>
    private static string OneLine(string value, int maxLength)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        var text = value.Replace("\r", "\\r").Replace("\n", "\\n");

        return text.Length <= maxLength ? text : $"{text[..maxLength]}…";
    }

    private static string FormatDuration(TimeSpan duration)
    {
        return duration.TotalSeconds >= 1
            ? $"{duration.TotalSeconds:0.0} s"
            : $"{Math.Max(0, (int)Math.Round(duration.TotalMilliseconds))} ms";
    }
}
