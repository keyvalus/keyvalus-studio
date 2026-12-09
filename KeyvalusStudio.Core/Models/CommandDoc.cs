namespace KeyvalusStudio.Core.Models;

/// <summary>
/// What the console knows about a command, from COMMAND DOCS (Redis 7+) or, on older servers, COMMAND:
/// its syntax and summary for the hint, and where its key arguments are for key suggestions.
/// </summary>
public sealed class CommandDoc
{
    /// <summary>Upper case; a subcommand has the container's name too ("CONFIG GET").</summary>
    public required string Name { get; init; }

    /// <summary>One line, e.g. "Returns members in a sorted set within a range of indexes." Empty when the server doesn't say.</summary>
    public string Summary { get; init; } = "";

    /// <summary>The arguments as the docs write them: <c>key start stop [BYSCORE | BYLEX] [REV]</c>. Empty when unknown.</summary>
    public string Arguments { get; init; } = "";

    /// <summary>"sorted-set", "string", "server", … (empty on older servers).</summary>
    public string Group { get; init; } = "";

    /// <summary>
    /// Positions of key arguments after the command name, 1 for the first argument. A subcommand counts from its
    /// own name. With <see cref="KeysFromThenOn"/> every position from that one on is a key (DEL key [key …]).
    /// </summary>
    public IReadOnlyList<int> KeyPositions { get; init; } = [];

    /// <summary>All arguments from this position on are keys, every <see cref="KeyStep"/>th (MSET key value [key value …]), or 0.</summary>
    public int KeysFromThenOn { get; init; }

    public int KeyStep { get; init; } = 1;

    /// <summary>CONFIG, CLIENT, XINFO, …: the second word is one of these.</summary>
    public IReadOnlyDictionary<string, CommandDoc> Subcommands { get; init; } = new Dictionary<string, CommandDoc>();

    public bool IsKeyPosition(int position) =>
        KeyPositions.Contains(position) ||
        (KeysFromThenOn > 0 && position >= KeysFromThenOn && (position - KeysFromThenOn) % Math.Max(1, KeyStep) == 0);
}
