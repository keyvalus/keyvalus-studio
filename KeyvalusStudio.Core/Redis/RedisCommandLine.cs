using System.Text;

namespace KeyvalusStudio.Core.Redis;

/// <summary>
/// Splits a console line into command arguments the way redis-cli does.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Arguments are separated by whitespace.</item>
/// <item>"Double quotes" allow spaces and the escapes \n \r \t \b \a \\ \" and \xHH (any byte).</item>
/// <item>'Single quotes' allow spaces; only \' is an escape inside them.</item>
/// <item>A closing quote must be followed by whitespace or the end of the line.</item>
/// </list>
/// Arguments are returned as bytes because \xHH can produce values that are not valid text.
/// </remarks>
public static class RedisCommandLine
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, throwOnInvalidBytes: true);

    /// <returns>False with an error message when quotes are unbalanced or misplaced.</returns>
    public static bool TryParse(string line, out List<byte[]> arguments, out string error)
    {
        arguments = [];
        error = null;

        var i = 0;

        while (true)
        {
            while (i < line.Length && char.IsWhiteSpace(line[i]))
            {
                i++;
            }

            if (i >= line.Length)
            {
                return true;
            }

            var current = new List<byte>();
            var inDouble = false;
            var inSingle = false;
            var done = false;

            while (!done)
            {
                if (inDouble)
                {
                    if (i >= line.Length)
                    {
                        error = "Invalid argument(s): unbalanced double quote";
                        return false;
                    }

                    var c = line[i];

                    if (c == '\\' && i + 3 < line.Length && line[i + 1] == 'x' && IsHex(line[i + 2]) && IsHex(line[i + 3]))
                    {
                        current.Add((byte)Convert.ToInt32(line.Substring(i + 2, 2), 16));
                        i += 4;
                        continue;
                    }

                    if (c == '\\' && i + 1 < line.Length)
                    {
                        var escaped = line[i + 1] switch
                        {
                            'n' => '\n',
                            'r' => '\r',
                            't' => '\t',
                            'b' => '\b',
                            'a' => '\a',
                            var other => other
                        };

                        AppendChar(current, escaped);
                        i += 2;
                        continue;
                    }

                    if (c == '"')
                    {
                        if (i + 1 < line.Length && !char.IsWhiteSpace(line[i + 1]))
                        {
                            error = "Invalid argument(s): closing quote must be followed by a space";
                            return false;
                        }

                        i++;
                        done = true;
                        continue;
                    }

                    AppendChar(current, line, ref i);
                }
                else if (inSingle)
                {
                    if (i >= line.Length)
                    {
                        error = "Invalid argument(s): unbalanced single quote";
                        return false;
                    }

                    var c = line[i];

                    if (c == '\\' && i + 1 < line.Length && line[i + 1] == '\'')
                    {
                        current.Add((byte)'\'');
                        i += 2;
                        continue;
                    }

                    if (c == '\'')
                    {
                        if (i + 1 < line.Length && !char.IsWhiteSpace(line[i + 1]))
                        {
                            error = "Invalid argument(s): closing quote must be followed by a space";
                            return false;
                        }

                        i++;
                        done = true;
                        continue;
                    }

                    AppendChar(current, line, ref i);
                }
                else
                {
                    if (i >= line.Length || char.IsWhiteSpace(line[i]))
                    {
                        done = true;
                        continue;
                    }

                    switch (line[i])
                    {
                        case '"':
                            inDouble = true;
                            i++;
                            break;
                        case '\'':
                            inSingle = true;
                            i++;
                            break;
                        default:
                            AppendChar(current, line, ref i);
                            break;
                    }
                }
            }

            arguments.Add([.. current]);
        }
    }

    /// <summary>
    /// Writes one argument so <see cref="TryParse"/> (and redis-cli) read back exactly these bytes:
    /// bare when that is safe, otherwise in double quotes with \xHH for bytes that are not
    /// printable text.
    /// </summary>
    public static string Quote(byte[] value)
    {
        if (value is null || value.Length == 0)
        {
            return "\"\"";
        }

        string text;

        try
        {
            text = StrictUtf8.GetString(value);
        }
        catch (DecoderFallbackException)
        {
            text = null;
        }

        if (text is not null && !text.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c is '"' or '\'' or '\\'))
        {
            return text;
        }

        var quoted = new StringBuilder("\"");

        if (text is not null)
        {
            foreach (var c in text)
            {
                switch (c)
                {
                    case '"': quoted.Append("\\\""); break;
                    case '\\': quoted.Append("\\\\"); break;
                    case '\n': quoted.Append("\\n"); break;
                    case '\r': quoted.Append("\\r"); break;
                    case '\t': quoted.Append("\\t"); break;
                    default:
                        if (char.IsControl(c))
                        {
                            quoted.Append($"\\x{(int)c:x2}");
                        }
                        else
                        {
                            quoted.Append(c);
                        }

                        break;
                }
            }
        }
        else
        {
            // Not text: keep printable ASCII readable and escape every other byte.
            foreach (var b in value)
            {
                quoted.Append(b switch
                {
                    (byte)'"' => "\\\"",
                    (byte)'\\' => "\\\\",
                    >= 0x20 and < 0x7f => ((char)b).ToString(),
                    _ => $"\\x{b:x2}"
                });
            }
        }

        return quoted.Append('"').ToString();
    }

    public static string Quote(string value)
    {
        return Quote(value is null ? null : Encoding.UTF8.GetBytes(value));
    }

    private static bool IsHex(char c)
    {
        return Uri.IsHexDigit(c);
    }

    private static void AppendChar(List<byte> buffer, char c)
    {
        Span<byte> bytes = stackalloc byte[4];
        var count = Encoding.UTF8.GetBytes([c], bytes);

        for (var k = 0; k < count; k++)
        {
            buffer.Add(bytes[k]);
        }
    }

    /// <summary>Appends the character at <paramref name="i"/> as UTF-8, keeping surrogate pairs together.</summary>
    private static void AppendChar(List<byte> buffer, string line, ref int i)
    {
        var length = char.IsHighSurrogate(line[i]) && i + 1 < line.Length && char.IsLowSurrogate(line[i + 1]) ? 2 : 1;

        buffer.AddRange(Encoding.UTF8.GetBytes(line.Substring(i, length)));

        i += length;
    }
}
