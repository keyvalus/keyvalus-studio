using System.Buffers.Binary;
using System.IO.Compression;
using K4os.Compression.LZ4;
using K4os.Compression.LZ4.Streams;
using Snappier;
using ZstdSharp;

namespace RemlexonStudio.Core.Decoding;

/// <summary>
/// Undoes the compression applications put on cached values: gzip, zlib, raw Deflate, Brotli, Zstandard,
/// LZ4 (frame, or a block after a 4-byte length) and Snappy (framed or raw).
/// </summary>
/// <remarks>
/// Formats with a signature (gzip, zlib, Zstandard, LZ4 frame, framed Snappy) are recognized by it. The
/// others have none, so they are only tried when <c>tryUnmarked</c> is set (the user picked the
/// Decompressed view), and a result counts only when the whole input was used.
/// </remarks>
public static class Decompressor
{
    /// <summary>Output is cut here: a small value can expand enormously (a "zip bomb").</summary>
    public const int MaxOutputBytes = 32 * 1024 * 1024;

    /// <summary>Decompresses <paramref name="input"/>, naming the format in <paramref name="format"/>.</summary>
    public static bool TryDecompress(byte[] input, bool tryUnmarked, out byte[] output, out string format)
    {
        output = null;
        format = null;

        if (input is null || input.Length < 2)
        {
            return false;
        }

        foreach (var (name, signed, decode) in Formats)
        {
            // A format with a signature is only tried when the value has it.
            var unmarked = Unmarked.Contains(name);

            if (unmarked ? !tryUnmarked : !signed(input))
            {
                continue;
            }

            try
            {
                if (decode(input) is { Length: > 0 } result && (!unmarked || Plausible(input, result)))
                {
                    output = result;
                    format = name;
                    return true;
                }
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or ArgumentException or InvalidOperationException
                                           or IndexOutOfRangeException or ZstdException or NotSupportedException)
            {
                // Not this format; try the next.
            }
        }

        return false;
    }

    /// <summary>Whether the bytes start with a compression format's signature.</summary>
    public static bool HasSignature(byte[] input) =>
        input is { Length: >= 2 } && Formats.Any(f => f.Signed(input));

    private static readonly (string Name, Func<byte[], bool> Signed, Func<byte[], byte[]> Decode)[] Formats =
    [
        ("gzip", b => b.Length > 10 && b[0] == 0x1f && b[1] == 0x8b, b => ReadAll(new GZipStream(new MemoryStream(b), CompressionMode.Decompress))),
        ("Zstandard", b => b.Length > 4 && BinaryPrimitives.ReadUInt32LittleEndian(b) == 0xFD2FB528, DecodeZstd),
        ("LZ4 frame", b => b.Length > 7 && BinaryPrimitives.ReadUInt32LittleEndian(b) == 0x184D2204, b => ReadAll(LZ4Stream.Decode(new MemoryStream(b)))),
        ("Snappy (framed)", b => b.Length > 10 && b[0] == 0xff && b[1] == 0x06 && b[4] == (byte)'s' && b[5] == (byte)'N',
            b => ReadAll(new SnappyStream(new MemoryStream(b), CompressionMode.Decompress))),
        ("zlib", IsZlib, b => ReadAll(new ZLibStream(new MemoryStream(b), CompressionMode.Decompress))),
        ("LZ4 block", _ => false, DecodeLz4Block),
        ("Snappy", _ => false, DecodeSnappy),
        ("Deflate", _ => false, b => ReadAll(new DeflateStream(new MemoryStream(b), CompressionMode.Decompress), requireAllInput: b.Length)),
        ("Brotli", _ => false, DecodeBrotli),
    ];

    private static readonly HashSet<string> Unmarked = ["LZ4 block", "Snappy", "Deflate", "Brotli"];

    /// <summary>
    /// Formats without a signature or checksum sometimes "decode" random bytes into a few bytes of noise. A real
    /// result is larger than its input, or is text.
    /// </summary>
    private static bool Plausible(byte[] input, byte[] output)
    {
        if (output.Length >= input.Length)
        {
            return true;
        }

        try
        {
            var text = new System.Text.UTF8Encoding(false, true).GetString(output);
            return !text.Any(c => char.IsControl(c) && c is not ('\r' or '\n' or '\t'));
        }
        catch (System.Text.DecoderFallbackException)
        {
            return false;
        }
    }

    /// <summary>Brotli, accepted only when the stream ends exactly at the end of the value.</summary>
    private static byte[] DecodeBrotli(byte[] input)
    {
        using var decoder = new BrotliDecoder();
        var output = new MemoryStream();
        var buffer = new byte[81920];
        var source = input.AsSpan();

        while (true)
        {
            var status = decoder.Decompress(source, buffer, out var consumed, out var written);
            source = source[consumed..];
            output.Write(buffer, 0, written);

            if (output.Length > MaxOutputBytes)
            {
                return null;
            }

            switch (status)
            {
                case System.Buffers.OperationStatus.Done:
                    return source.IsEmpty ? output.ToArray() : null;
                case System.Buffers.OperationStatus.DestinationTooSmall:
                    continue;
                default:
                    // NeedMoreData (truncated) or InvalidData.
                    return null;
            }
        }
    }

    /// <summary>zlib: CMF says Deflate with a window up to 32 KB, and CMF·FLG is a multiple of 31.</summary>
    private static bool IsZlib(byte[] b) => b.Length > 6 && (b[0] & 0x0f) == 8 && (b[0] >> 4) <= 7 && ((b[0] << 8) | b[1]) % 31 == 0;

    private static byte[] DecodeZstd(byte[] input) => ReadAll(new DecompressionStream(new MemoryStream(input)));

    /// <summary>A raw LZ4 block after its decompressed length (4 bytes, little-endian), as lz4 libraries write it.</summary>
    private static byte[] DecodeLz4Block(byte[] input)
    {
        if (input.Length < 5)
        {
            return null;
        }

        var length = BinaryPrimitives.ReadInt32LittleEndian(input);

        if (length <= 0 || length > MaxOutputBytes || length > input.Length * 255L)
        {
            return null;
        }

        var output = new byte[length];
        var written = LZ4Codec.Decode(input, 4, input.Length - 4, output, 0, length);

        return written == length ? output : null;
    }

    private static byte[] DecodeSnappy(byte[] input)
    {
        var length = Snappy.GetUncompressedLength(input);

        if (length <= 0 || length > MaxOutputBytes)
        {
            return null;
        }

        return Snappy.DecompressToArray(input);
    }

    /// <summary>
    /// Reads the stream to the end, refusing more than <see cref="MaxOutputBytes"/>. For raw Deflate, which has
    /// no checksum, <paramref name="requireAllInput"/> rejects random bytes that happen to decode a little.
    /// </summary>
    private static byte[] ReadAll(Stream stream, int requireAllInput = 0)
    {
        using (stream)
        {
            var output = new MemoryStream();
            var buffer = new byte[81920];
            int read;

            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (output.Length + read > MaxOutputBytes)
                {
                    throw new InvalidDataException("The decompressed value is too large.");
                }

                output.Write(buffer, 0, read);
            }

            if (requireAllInput > 0 && stream is DeflateStream { BaseStream: MemoryStream source } && source.Position < requireAllInput)
            {
                return null;
            }

            return output.ToArray();
        }
    }
}
