using KeyvalusStudio.Core.Redis;
using System.Text;

namespace KeyvalusStudio.Core.Models;

/// <summary>One message received on a subscription.</summary>
public sealed class PubSubMessage
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    private string _text;

    public PubSubMessage(DateTime time, string channel, string pattern, byte[] payload)
    {
        Time = time;
        Channel = channel;
        Pattern = pattern;
        Payload = payload ?? [];
    }

    public DateTime Time { get; }

    /// <summary>The channel the message was published to.</summary>
    public string Channel { get; }

    /// <summary>The pattern that matched the channel; null for a plain channel subscription.</summary>
    public string Pattern { get; }

    public byte[] Payload { get; }

    public int Size => Payload.Length;

    /// <summary>
    /// The message as text: UTF-8 when it is valid UTF-8, otherwise quoted with escapes the way the
    /// console shows binary values, so nothing is silently replaced with '?'.
    /// </summary>
    public string Text => _text ??= Decode(Payload);

    /// <summary>The first line of the text, short enough for a grid cell.</summary>
    public string Preview
    {
        get
        {
            var text = Text;
            var end = text.IndexOfAny(['\r', '\n']);

            if (end >= 0)
            {
                text = text[..end] + " …";
            }

            return text.Length > 500 ? text[..500] + " …" : text;
        }
    }

    public static string Decode(byte[] payload)
    {
        try
        {
            return StrictUtf8.GetString(payload);
        }
        catch (DecoderFallbackException)
        {
            return RedisReplyFormatter.Quote(payload);
        }
    }
}
