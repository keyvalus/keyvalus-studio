using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;

namespace KeyvalusStudio.Core.Decoding;

/// <summary>
/// Reads PHP's <c>serialize()</c> format (Laravel, Symfony and WordPress caches and sessions) into JSON:
/// arrays with keys 0…n-1 become JSON arrays, other arrays objects, and objects an object with their class
/// in <c>"__class"</c>. References (r:, R:) are shown as <c>"&amp;n"</c>.
/// </summary>
public static class PhpUnserializer
{
    private const int MaxDepth = 64;

    public static bool TryDecode(byte[] bytes, out JsonNode value)
    {
        value = null;

        // Every serialized value starts with a type letter and a colon (or is N;).
        if (bytes is not { Length: >= 2 } || !(bytes[1] == ':' || (bytes[0] == 'N' && bytes[1] == ';')))
        {
            return false;
        }

        try
        {
            var position = 0;
            value = Read(bytes, ref position, 0);

            // Trailing bytes mean this was something else that happens to start like a serialized value.
            return position == bytes.Length;
        }
        catch (Exception ex) when (ex is FormatException or OverflowException)
        {
            value = null;
            return false;
        }
    }

    /// <summary>The bytes start like a serialized array or object: <c>a:3:{</c>, <c>O:8:"…</c>.</summary>
    public static bool LooksSerialized(byte[] bytes) =>
        bytes is { Length: >= 6 } && bytes[1] == ':' && bytes[0] is (byte)'a' or (byte)'O' && bytes[^1] == '}';

    private static JsonNode Read(byte[] b, ref int p, int depth)
    {
        if (depth > MaxDepth || p >= b.Length)
        {
            throw new FormatException();
        }

        var type = (char)b[p++];

        switch (type)
        {
            case 'N':
                Expect(b, ref p, ';');
                return null;

            case 'b':
                Expect(b, ref p, ':');
                var flag = ReadUntil(b, ref p, ';');
                return flag switch { "1" => true, "0" => false, _ => throw new FormatException() };

            case 'i':
                Expect(b, ref p, ':');
                return long.TryParse(ReadUntil(b, ref p, ';'), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var i)
                    ? i : throw new FormatException();

            case 'd':
                Expect(b, ref p, ':');
                var d = ReadUntil(b, ref p, ';');
                return d switch
                {
                    "INF" or "-INF" or "NAN" => (JsonNode)d,
                    _ => double.TryParse(d, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? (JsonNode)number : throw new FormatException()
                };

            case 's':
                Expect(b, ref p, ':');
                var text = ReadString(b, ref p);
                Expect(b, ref p, ';');
                return text;

            case 'r' or 'R':
                Expect(b, ref p, ':');
                return "&" + ReadUntil(b, ref p, ';');

            case 'E':
                // PHP 8.1 enum case: E:11:"Suit:Hearts";
                Expect(b, ref p, ':');
                var enumCase = ReadString(b, ref p);
                Expect(b, ref p, ';');
                return enumCase;

            case 'a':
                Expect(b, ref p, ':');
                return ReadArray(b, ref p, depth);

            case 'O':
                Expect(b, ref p, ':');
                var className = ReadString(b, ref p);
                Expect(b, ref p, ':');
                var properties = ReadArray(b, ref p, depth) switch
                {
                    JsonObject o => o,
                    JsonArray { Count: 0 } => new JsonObject(),
                    _ => throw new FormatException()
                };

                var result = new JsonObject { ["__class"] = className };

                foreach (var (name, value) in properties.ToList())
                {
                    properties.Remove(name);
                    result[PropertyName(name)] = value;
                }

                return result;

            case 'C':
                // Custom serialization (Serializable::serialize): the class and its own string.
                Expect(b, ref p, ':');
                var customClass = ReadString(b, ref p);
                Expect(b, ref p, ':');
                var length = int.Parse(ReadUntil(b, ref p, ':'), CultureInfo.InvariantCulture);
                Expect(b, ref p, '{');
                var data = Encoding.UTF8.GetString(Take(b, ref p, length));
                Expect(b, ref p, '}');
                return new JsonObject { ["__class"] = customClass, ["__data"] = data };

            default:
                throw new FormatException();
        }
    }

    private static JsonNode ReadArray(byte[] b, ref int p, int depth)
    {
        var count = int.Parse(ReadUntil(b, ref p, ':'), CultureInfo.InvariantCulture);
        Expect(b, ref p, '{');

        var entries = new List<(JsonNode Key, JsonNode Value)>(Math.Min(count, 1024));

        for (var n = 0; n < count; n++)
        {
            var key = Read(b, ref p, depth + 1);

            if (key is not JsonValue)
            {
                throw new FormatException();
            }

            entries.Add((key, Read(b, ref p, depth + 1)));
        }

        Expect(b, ref p, '}');

        // A list: keys 0, 1, 2, … in order.
        var isList = entries.Select((e, index) => e.Key.GetValueKind() == System.Text.Json.JsonValueKind.Number && e.Key.GetValue<long>() == index).All(x => x);

        if (isList)
        {
            return new JsonArray(entries.Select(e => e.Value).ToArray());
        }

        var map = new JsonObject();

        foreach (var (key, value) in entries)
        {
            map[key.ToString()] = value;
        }

        return map;
    }

    /// <summary>Protected properties are serialized as "\0*\0name", private ones as "\0Class\0name".</summary>
    private static string PropertyName(string name)
    {
        if (name.Length > 0 && name[0] == '\0')
        {
            var end = name.IndexOf('\0', 1);
            return end > 0 ? name[(end + 1)..] : name;
        }

        return name;
    }

    /// <summary><c>5:"hello"</c>: the length counts bytes, not characters.</summary>
    private static string ReadString(byte[] b, ref int p)
    {
        var length = int.Parse(ReadUntil(b, ref p, ':'), CultureInfo.InvariantCulture);
        Expect(b, ref p, '"');
        var text = Encoding.UTF8.GetString(Take(b, ref p, length));
        Expect(b, ref p, '"');
        return text;
    }

    private static ReadOnlySpan<byte> Take(byte[] b, ref int p, int length)
    {
        if (length < 0 || p + length > b.Length)
        {
            throw new FormatException();
        }

        var span = b.AsSpan(p, length);
        p += length;
        return span;
    }

    private static string ReadUntil(byte[] b, ref int p, char end)
    {
        var start = p;

        while (p < b.Length && b[p] != end)
        {
            if (p - start > 32)
            {
                throw new FormatException();
            }

            p++;
        }

        if (p >= b.Length)
        {
            throw new FormatException();
        }

        return Encoding.ASCII.GetString(b, start, p++ - start);
    }

    private static void Expect(byte[] b, ref int p, char c)
    {
        if (p >= b.Length || b[p] != c)
        {
            throw new FormatException();
        }

        p++;
    }
}
