using System.Buffers.Binary;
using System.Text;
using System.Text.Json.Nodes;

namespace KeyvalusStudio.Core.Decoding;

/// <summary>
/// Reads Protocol Buffers bytes without a .proto schema, as protoc --decode_raw does: field numbers instead of
/// names, a field seen more than once as an array.
/// </summary>
/// <remarks>
/// The wire format doesn't say what a length-delimited field holds, so it is shown as text when it is
/// readable UTF-8, else as a nested message when it parses as one, else as Base64. Fixed 32/64-bit fields are
/// shown as floating point when that gives a sensible number, else as integers.
/// </remarks>
public static class ProtobufDecoder
{
    private const int MaxDepth = 32;
    private const int MaxField = (1 << 29) - 1;

    private static readonly UTF8Encoding StrictUtf8 = new(false, throwOnInvalidBytes: true);

    public static bool TryDecode(byte[] bytes, out JsonObject message)
    {
        message = null;

        return bytes is { Length: > 0 } && TryMessage(bytes, 0, out message);
    }

    private static bool TryMessage(ReadOnlySpan<byte> data, int depth, out JsonObject message)
    {
        message = null;

        if (depth > MaxDepth || data.IsEmpty)
        {
            return false;
        }

        var result = new JsonObject();
        var position = 0;

        while (position < data.Length)
        {
            if (!TryVarint(data, ref position, out var tag))
            {
                return false;
            }

            var field = tag >> 3;
            var wireType = (int)(tag & 7);

            if (field is 0 or > MaxField)
            {
                return false;
            }

            JsonNode value;

            switch (wireType)
            {
                case 0:
                    if (!TryVarint(data, ref position, out var varint))
                    {
                        return false;
                    }

                    value = Integer(varint);
                    break;

                case 1:
                    if (position + 8 > data.Length)
                    {
                        return false;
                    }

                    value = Fixed64(BinaryPrimitives.ReadUInt64LittleEndian(data[position..]));
                    position += 8;
                    break;

                case 5:
                    if (position + 4 > data.Length)
                    {
                        return false;
                    }

                    value = Fixed32(BinaryPrimitives.ReadUInt32LittleEndian(data[position..]));
                    position += 4;
                    break;

                case 2:
                    if (!TryVarint(data, ref position, out var length) || length > (ulong)(data.Length - position))
                    {
                        return false;
                    }

                    value = LengthDelimited(data.Slice(position, (int)length), depth);
                    position += (int)length;
                    break;

                default:
                    // 3 and 4 are the long-deprecated groups; 6 and 7 don't exist.
                    return false;
            }

            Add(result, field.ToString(), value);
        }

        message = result;
        return true;
    }

    private static JsonNode LengthDelimited(ReadOnlySpan<byte> data, int depth)
    {
        if (data.IsEmpty)
        {
            return "";
        }

        if (TryText(data, out var text))
        {
            return text;
        }

        if (TryMessage(data, depth + 1, out var nested))
        {
            return nested;
        }

        return "base64:" + Convert.ToBase64String(data);
    }

    private static bool TryText(ReadOnlySpan<byte> data, out string text)
    {
        try
        {
            text = StrictUtf8.GetString(data);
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

    /// <summary>Varints above 2^53 lose precision as JSON numbers, so they are written as strings.</summary>
    private static JsonNode Integer(ulong value) => value <= 1UL << 53 ? JsonValue.Create(value) : JsonValue.Create(value.ToString());

    private static JsonNode Fixed64(ulong bits)
    {
        var d = BitConverter.UInt64BitsToDouble(bits);

        return Plausible(d) ? JsonValue.Create(d) : Integer(bits);
    }

    private static JsonNode Fixed32(uint bits)
    {
        var f = BitConverter.UInt32BitsToSingle(bits);

        return Plausible(f) ? JsonValue.Create((double)f) : JsonValue.Create(bits);
    }

    /// <summary>A float that reads like a real number rather than reinterpreted integer bits.</summary>
    private static bool Plausible(double d) => d == 0 || (double.IsFinite(d) && Math.Abs(d) is >= 1e-6 and <= 1e15);

    private static void Add(JsonObject message, string field, JsonNode value)
    {
        if (!message.TryGetPropertyValue(field, out var existing))
        {
            message[field] = value;
        }
        else if (existing is JsonArray array)
        {
            array.Add(value);
        }
        else
        {
            message.Remove(field);
            message[field] = new JsonArray(existing, value);
        }
    }

    private static bool TryVarint(ReadOnlySpan<byte> data, ref int position, out ulong value)
    {
        value = 0;

        for (var shift = 0; shift < 64; shift += 7)
        {
            if (position >= data.Length)
            {
                return false;
            }

            var b = data[position++];
            value |= (ulong)(b & 0x7f) << shift;

            if ((b & 0x80) == 0)
            {
                return true;
            }
        }

        return false;
    }
}
