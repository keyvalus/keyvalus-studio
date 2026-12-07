namespace KeyvalusStudio.Core.Redis;

/// <summary>The text of one console reply and whether to show it as an error.</summary>
public readonly record struct ConsoleReply(string Text, bool IsError, bool StartedListening = false)
{
    public static ConsoleReply Error(string message)
    {
        return new ConsoleReply($"(error) {message}", true);
    }
}
