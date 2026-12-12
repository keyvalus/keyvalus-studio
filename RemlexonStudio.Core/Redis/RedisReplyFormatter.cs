using StackExchange.Redis;
using System.Globalization;
using System.Text;

namespace RemlexonStudio.Core.Redis;

/// <summary>
/// Renders a reply the way redis-cli shows it in a terminal: <c>"text"</c>, <c>(integer) 5</c>,
/// <c>(nil)</c>, <c>(error) ...</c>, and numbered, indented lists for arrays.
/// </summary>
public static class RedisReplyFormatter
{
    private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, throwOnInvalidBytes: true);

    public static string Format(RedisResult result)
    {
        return string.Join(Environment.NewLine, FormatLines(result));
    }

    /// <summary>Whether the reply (not a nested element) is an error.</summary>
    public static bool IsError(RedisResult result)
    {
        return result is not null && GetType(result) is ResultType.Error or ResultType.BlobError;
    }

    /// <summary>
    /// Quotes a bulk string. Valid UTF-8 is shown as text with only control characters, quotes and
    /// backslashes escaped; anything else is shown byte by byte as \xHH, as redis-cli does.
    /// </summary>
    public static string Quote(byte[] bytes)
    {
        if (bytes is null)
        {
            return "(nil)";
        }

        var sb = new StringBuilder(bytes.Length + 2).Append('"');

        string text;

        try
        {
            text = StrictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            text = null;
        }

        if (text is not null)
        {
            foreach (var c in text)
            {
                AppendEscaped(sb, c);
            }
        }
        else
        {
            foreach (var b in bytes)
            {
                if (b is >= 0x20 and < 0x7F)
                {
                    AppendEscaped(sb, (char)b);
                }
                else
                {
                    AppendEscaped(sb, b);
                }
            }
        }

        return sb.Append('"').ToString();
    }

    private static ResultType GetType(RedisResult result)
    {
        var type = result.Resp3Type;

        return type == ResultType.None ? result.Resp2Type : type;
    }

    private static List<string> FormatLines(RedisResult result)
    {
        if (result is null)
        {
            return ["(nil)"];
        }

        var type = GetType(result);

        switch (type)
        {
            case ResultType.Array or ResultType.Set or ResultType.Push or ResultType.Map or ResultType.Attribute:
                return result.IsNull ? ["(nil)"] : FormatArray(result);

            case ResultType.Null:
            case ResultType.None:
                return ["(nil)"];
        }

        if (result.IsNull)
        {
            return ["(nil)"];
        }

        return type switch
        {
            ResultType.Error or ResultType.BlobError => [$"(error) {result}"],
            ResultType.Integer => [$"(integer) {FormatInteger(result)}"],
            ResultType.Double => [$"(double) {((double)result).ToString("R", CultureInfo.InvariantCulture)}"],
            ResultType.Boolean => [(bool)result ? "(true)" : "(false)"],
            ResultType.BigInteger => [$"(big number) {result}"],
            ResultType.SimpleString => [result.ToString()],
            ResultType.VerbatimString => [result.ToString()],
            _ => [Quote((byte[])result)]
        };
    }

    private static string FormatInteger(RedisResult result)
    {
        try
        {
            return ((long)result).ToString(CultureInfo.InvariantCulture);
        }
        catch (Exception ex) when (ex is InvalidCastException or OverflowException or FormatException)
        {
            return result.ToString();
        }
    }

    /// <summary>
    /// Numbered list; nested lists are indented under their number, like redis-cli:
    /// <code>
    /// 1) "a"
    /// 2) 1) "x"
    ///    2) "y"
    /// </code>
    /// </summary>
    private static List<string> FormatArray(RedisResult result)
    {
        var count = result.Length;

        if (count == 0)
        {
            return ["(empty array)"];
        }

        var width = count.ToString(CultureInfo.InvariantCulture).Length;
        var lines = new List<string>();

        for (var i = 0; i < count; i++)
        {
            var label = $"{(i + 1).ToString(CultureInfo.InvariantCulture).PadLeft(width)}) ";
            var padding = new string(' ', label.Length);

            var itemLines = FormatLines(result[i]);

            for (var j = 0; j < itemLines.Count; j++)
            {
                lines.Add((j == 0 ? label : padding) + itemLines[j]);
            }
        }

        return lines;
    }

    private static void AppendEscaped(StringBuilder sb, char c)
    {
        switch (c)
        {
            case '\\': sb.Append("\\\\"); break;
            case '"': sb.Append("\\\""); break;
            case '\n': sb.Append("\\n"); break;
            case '\r': sb.Append("\\r"); break;
            case '\t': sb.Append("\\t"); break;
            case '\a': sb.Append("\\a"); break;
            case '\b': sb.Append("\\b"); break;
            default:
                if (char.IsControl(c))
                {
                    sb.Append("\\x").Append(((int)c).ToString("x2", CultureInfo.InvariantCulture));
                }
                else
                {
                    sb.Append(c);
                }

                break;
        }
    }

    private static void AppendEscaped(StringBuilder sb, byte b)
    {
        switch (b)
        {
            case (byte)'\n': sb.Append("\\n"); break;
            case (byte)'\r': sb.Append("\\r"); break;
            case (byte)'\t': sb.Append("\\t"); break;
            case (byte)'\a': sb.Append("\\a"); break;
            case (byte)'\b': sb.Append("\\b"); break;
            default: sb.Append("\\x").Append(b.ToString("x2", CultureInfo.InvariantCulture)); break;
        }
    }
}
