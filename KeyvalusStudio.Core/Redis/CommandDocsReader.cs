using KeyvalusStudio.Core.Models;
using StackExchange.Redis;

namespace KeyvalusStudio.Core.Redis;

/// <summary>
/// Turns COMMAND DOCS (Redis 7+) or COMMAND (older servers) into <see cref="CommandDoc"/>s for the console's
/// suggestions and syntax hint.
/// </summary>
public static class CommandDocsReader
{
    /// <summary>
    /// COMMAND DOCS: name, then a map of summary, group, arguments and subcommands. RESP2 sends maps as flat
    /// key / value arrays.
    /// </summary>
    public static Dictionary<string, CommandDoc> FromDocs(RedisResult docs)
    {
        var commands = new Dictionary<string, CommandDoc>(StringComparer.OrdinalIgnoreCase);

        foreach (var (name, doc) in Pairs(docs))
        {
            commands[name] = Read(name.ToUpperInvariant(), doc);
        }

        return commands;
    }

    /// <summary>COMMAND: [name, arity, flags, first key, last key, step, …] per command; no summaries or syntax.</summary>
    public static Dictionary<string, CommandDoc> FromCommand(RedisResult command)
    {
        var commands = new Dictionary<string, CommandDoc>(StringComparer.OrdinalIgnoreCase);

        if (command.Resp2Type != ResultType.Array)
        {
            return commands;
        }

        foreach (var entry in (RedisResult[])command!)
        {
            if (entry.Resp2Type != ResultType.Array || entry.Length < 6)
            {
                continue;
            }

            var name = ((string)entry[0] ?? "").ToUpperInvariant();
            var first = (int)entry[3];
            var last = (int)entry[4];
            var step = Math.Max(1, (int)entry[5]);

            var positions = new List<int>();
            var fromThenOn = 0;

            if (first > 0)
            {
                if (last < 0)
                {
                    fromThenOn = first;
                }
                else
                {
                    for (var p = first; p <= last; p += step)
                    {
                        positions.Add(p);
                    }
                }
            }

            commands[name] = new CommandDoc { Name = name, KeyPositions = positions, KeysFromThenOn = fromThenOn, KeyStep = step };
        }

        return commands;
    }

    private static CommandDoc Read(string name, RedisResult doc)
    {
        string summary = "", group = "";
        RedisResult[] arguments = [];
        RedisResult subcommands = null;

        foreach (var (field, value) in Pairs(doc))
        {
            switch (field)
            {
                case "summary": summary = (string)value ?? ""; break;
                case "group": group = (string)value ?? ""; break;
                case "arguments" when value.Resp2Type == ResultType.Array: arguments = (RedisResult[])value!; break;
                case "subcommands": subcommands = value; break;
            }
        }

        var subs = new Dictionary<string, CommandDoc>(StringComparer.OrdinalIgnoreCase);

        if (subcommands is not null)
        {
            foreach (var (subName, subDoc) in Pairs(subcommands))
            {
                // "config|get": the docs name subcommands with their container.
                var word = subName.Contains('|') ? subName[(subName.IndexOf('|') + 1)..] : subName;
                subs[word] = Read($"{name} {word.ToUpperInvariant()}", subDoc);
            }
        }

        var args = arguments.Select(ReadArgument).ToList();
        var (positions, fromThenOn, keyStep) = KeyPositions(args);

        return new CommandDoc
        {
            Name = name,
            Summary = summary,
            Group = group,
            Arguments = string.Join(" ", args.Select(Syntax)),
            KeyPositions = positions,
            KeysFromThenOn = fromThenOn,
            KeyStep = keyStep,
            Subcommands = subs
        };
    }

    private sealed record Argument(string Name, string Type, string Token, bool Optional, bool Multiple, bool MultipleToken,
        IReadOnlyList<Argument> Children);

    private static Argument ReadArgument(RedisResult arg)
    {
        string name = "", type = "", token = null, display = null;
        var optional = false;
        var multiple = false;
        var multipleToken = false;
        IReadOnlyList<Argument> children = [];

        foreach (var (field, value) in Pairs(arg))
        {
            switch (field)
            {
                case "name": name = (string)value ?? ""; break;
                case "display_text": display = (string)value; break;
                case "type": type = (string)value ?? ""; break;
                case "token": token = (string)value; break;
                case "flags" when value.Resp2Type == ResultType.Array:
                    foreach (var flag in (RedisResult[])value!)
                    {
                        switch ((string)flag)
                        {
                            case "optional": optional = true; break;
                            case "multiple": multiple = true; break;
                            case "multiple_token": multipleToken = true; break;
                        }
                    }

                    break;
                case "arguments" when value.Resp2Type == ResultType.Array:
                    children = ((RedisResult[])value!).Select(ReadArgument).ToList();
                    break;
            }
        }

        return new Argument(display ?? name, type, token, optional, multiple, multipleToken, children);
    }

    /// <summary>The docs' notation: <c>[optional]</c>, <c>a | b</c>, <c>key [key ...]</c>, tokens in upper case.</summary>
    private static string Syntax(Argument a)
    {
        var core = a.Type switch
        {
            "pure-token" => a.Token ?? a.Name,
            "oneof" => string.Join(" | ", a.Children.Select(Syntax)),
            "block" => string.Join(" ", a.Children.Select(Syntax)),
            _ => a.Name
        };

        if (a.Type != "pure-token" && a.Token is not null)
        {
            core = $"{a.Token} {core}";
        }

        if (a.Multiple)
        {
            var again = a.MultipleToken || a.Token is null ? core : core[(a.Token.Length + 1)..];
            core = $"{core} [{again} ...]";
        }

        if (a.Optional)
        {
            return $"[{core}]";
        }

        // A required choice reads better grouped: <LEFT | RIGHT>.
        return a.Type == "oneof" ? $"<{core}>" : core;
    }

    /// <summary>
    /// Key positions from the leading required arguments: SET key value → 1; LMOVE source destination … → 1, 2;
    /// DEL key [key …] → 1 on. Stops at the first optional or compound argument, after which positions vary.
    /// </summary>
    private static (List<int> Positions, int FromThenOn, int Step) KeyPositions(List<Argument> args)
    {
        var positions = new List<int>();
        var position = 1;

        foreach (var arg in args)
        {
            // MSET key value [key value ...]: a repeated group of plain arguments, the first a key.
            if (arg is { Type: "block", Optional: false, Token: null, Multiple: true } &&
                arg.Children.Count > 0 && arg.Children[0].Type == "key" &&
                arg.Children.All(c => c is { Optional: false, Multiple: false, Token: null } && c.Type is not ("oneof" or "block" or "pure-token")))
            {
                return (positions, position, arg.Children.Count);
            }

            if (arg.Optional || arg.Token is not null || arg.Type is "oneof" or "block" or "pure-token")
            {
                break;
            }

            if (arg.Type == "key")
            {
                if (arg.Multiple)
                {
                    return (positions, position, 1);
                }

                positions.Add(position);
            }
            else if (arg.Multiple)
            {
                break;
            }

            position++;
        }

        return (positions, 0, 1);
    }

    /// <summary>A RESP2 map (flat key, value, key, value array) or a RESP3 map, as pairs.</summary>
    private static IEnumerable<(string Key, RedisResult Value)> Pairs(RedisResult map)
    {
        if (map is null || map.IsNull || map.Resp2Type != ResultType.Array)
        {
            yield break;
        }

        var items = (RedisResult[])map!;

        for (var i = 0; i + 1 < items.Length; i += 2)
        {
            yield return ((string)items[i] ?? "", items[i + 1]);
        }
    }
}
