using MessagePack;
using System.Text;

namespace RemlexonStudio.Core.Redis;

/// <summary>Turns a stored value's bytes into something readable: a hex dump, decoded Base64 or MessagePack.</summary>
public static class ValueFormatter
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, throwOnInvalidBytes: true);

    /// <summary>Hex dumps longer than this are cut, so a multi-megabyte value cannot freeze the editor.</summary>
    public const int MaxDumpBytes = 64 * 1024;

    /// <summary>
    /// Classic 16-bytes-per-line dump: offset, hex bytes, then the printable ASCII.
    /// <code>00000000  7b 22 69 64 22 3a 31 7d  0a                       {"id":1}.</code>
    /// </summary>
    public static string HexDump(byte[] bytes)
    {
        if (bytes is null || bytes.Length == 0)
        {
            return "(empty)";
        }

        var length = Math.Min(bytes.Length, MaxDumpBytes);
        var dump = new StringBuilder(length * 4 + 64);

        for (var offset = 0; offset < length; offset += 16)
        {
            dump.Append(offset.ToString("x8")).Append("  ");

            for (var i = 0; i < 16; i++)
            {
                dump.Append(offset + i < length ? bytes[offset + i].ToString("x2") + " " : "   ");

                if (i == 7)
                {
                    dump.Append(' ');
                }
            }

            dump.Append(' ');

            for (var i = 0; i < 16 && offset + i < length; i++)
            {
                var b = bytes[offset + i];
                dump.Append(b is >= 0x20 and < 0x7f ? (char)b : '.');
            }

            dump.AppendLine();
        }

        if (bytes.Length > length)
        {
            dump.AppendLine($"... {bytes.Length - length:N0} more bytes not shown");
        }

        return dump.ToString();
    }

    /// <summary>The bytes as text when they are valid UTF-8 without control characters (line breaks and tabs allowed).</summary>
    public static bool TryGetText(byte[] bytes, out string text)
    {
        try
        {
            text = StrictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            text = null;
            return false;
        }

        foreach (var c in text)
        {
            if (char.IsControl(c) && c is not ('\r' or '\n' or '\t'))
            {
                text = null;
                return false;
            }
        }

        return true;
    }

    /// <summary>Decodes standard or URL-safe Base64, with or without padding; surrounding whitespace is ignored.</summary>
    public static bool TryDecodeBase64(string value, out byte[] bytes)
    {
        bytes = null;

        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var text = new string(value.Where(c => !char.IsWhiteSpace(c)).ToArray())
            .Replace('-', '+')
            .Replace('_', '/');

        if (text.Length % 4 == 1)
        {
            return false;
        }

        text = text.PadRight(text.Length + (4 - text.Length % 4) % 4, '=');

        var buffer = new byte[text.Length * 3 / 4];

        if (!Convert.TryFromBase64String(text, buffer, out var written))
        {
            return false;
        }

        bytes = buffer[..written];
        return true;
    }

    /// <summary>Reads the bytes as one MessagePack value and writes it as JSON.</summary>
    public static bool TryMessagePackToJson(byte[] bytes, out string json, out string error)
    {
        json = null;
        error = null;

        if (bytes is null || bytes.Length == 0)
        {
            error = "The value is empty.";
            return false;
        }

        try
        {
            var reader = new MessagePackReader(bytes);
            reader.Skip();

            // ConvertToJson happily reads a prefix; trailing bytes mean this was not one MessagePack value.
            if (reader.Consumed != bytes.Length)
            {
                error = $"Only the first {reader.Consumed:N0} of {bytes.Length:N0} bytes form a MessagePack value.";
                return false;
            }

            json = MessagePackSerializer.ConvertToJson(bytes);
            return true;
        }
        catch (Exception ex) when (ex is MessagePackSerializationException or EndOfStreamException or InvalidOperationException)
        {
            error = "The value is not valid MessagePack.";
            return false;
        }
    }
}
