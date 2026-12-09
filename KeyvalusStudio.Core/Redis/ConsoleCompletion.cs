using KeyvalusStudio.Core.Models;

namespace KeyvalusStudio.Core.Redis;

/// <summary>What the word at the console's caret is: a command name, a subcommand, a key or anything else.</summary>
public enum CompletionKind
{
    None,
    Command,
    Subcommand,
    Key
}

/// <summary>
/// The word being typed at the caret and what it is, worked out from the line typed so far.
/// </summary>
/// <param name="WordStart">Where the word (including an opening quote) starts in the line.</param>
/// <param name="Word">The word's text so far, without quotes.</param>
/// <param name="Command">The command (or subcommand) the line is for, for the syntax hint; null while unknown.</param>
public sealed record ConsoleCompletion(CompletionKind Kind, int WordStart, string Word, CommandDoc Command)
{
    /// <summary>
    /// Reads the line up to <paramref name="caret"/>: words are split at whitespace outside quotes, as
    /// <see cref="RedisCommandLine"/> does, but an unclosed quote is fine here (the user is still typing).
    /// </summary>
    public static ConsoleCompletion At(string line, int caret, IReadOnlyDictionary<string, CommandDoc> commands)
    {
        line ??= "";
        caret = Math.Clamp(caret, 0, line.Length);

        var words = Split(line[..caret]);

        // After whitespace a new, empty word starts at the caret.
        if (words.Count == 0 || caret == 0 || (char.IsWhiteSpace(line[caret - 1]) && !InQuote(line[..caret])))
        {
            words.Add((caret, ""));
        }

        var index = words.Count - 1;
        var (start, word) = words[index];

        if (index == 0)
        {
            return new ConsoleCompletion(CompletionKind.Command, start, word, null);
        }

        if (commands is null || !commands.TryGetValue(words[0].Text, out var command))
        {
            return new ConsoleCompletion(CompletionKind.None, start, word, null);
        }

        var position = index;

        if (command.Subcommands.Count > 0)
        {
            if (index == 1)
            {
                return new ConsoleCompletion(CompletionKind.Subcommand, start, word, command);
            }

            if (command.Subcommands.TryGetValue(words[1].Text, out var sub))
            {
                command = sub;
                position = index - 1;
            }
        }

        return new ConsoleCompletion(command.IsKeyPosition(position) ? CompletionKind.Key : CompletionKind.None, start, word, command);
    }

    /// <summary>The words before the caret with where each starts; quotes are removed, escapes kept as typed.</summary>
    private static List<(int Start, string Text)> Split(string text)
    {
        var words = new List<(int, string)>();
        var i = 0;

        while (i < text.Length)
        {
            while (i < text.Length && char.IsWhiteSpace(text[i]))
            {
                i++;
            }

            if (i >= text.Length)
            {
                break;
            }

            var start = i;
            var word = new System.Text.StringBuilder();
            var quote = '\0';

            while (i < text.Length && (quote != '\0' || !char.IsWhiteSpace(text[i])))
            {
                var c = text[i];

                if (quote == '\0' && c is '"' or '\'')
                {
                    quote = c;
                }
                else if (quote != '\0' && c == quote)
                {
                    quote = '\0';
                }
                else if (quote == '"' && c == '\\' && i + 1 < text.Length)
                {
                    word.Append(text[++i]);
                }
                else
                {
                    word.Append(c);
                }

                i++;
            }

            words.Add((start, word.ToString()));
        }

        return words;
    }

    private static bool InQuote(string text)
    {
        var quote = '\0';

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];

            if (quote == '\0' && c is '"' or '\'')
            {
                quote = c;
            }
            else if (quote != '\0' && c == quote)
            {
                quote = '\0';
            }
            else if (quote == '"' && c == '\\')
            {
                i++;
            }
        }

        return quote != '\0';
    }

    /// <summary>How a key is typed back into the line: as is, or in double quotes when it has spaces, quotes or backslashes.</summary>
    public static string Quote(string value)
    {
        if (value.Length > 0 && !value.Any(c => char.IsWhiteSpace(c) || c is '"' or '\'' or '\\' || char.IsControl(c)))
        {
            return value;
        }

        var quoted = new System.Text.StringBuilder("\"");

        foreach (var c in value)
        {
            quoted.Append(c switch
            {
                '"' => "\\\"",
                '\\' => "\\\\",
                '\n' => "\\n",
                '\r' => "\\r",
                '\t' => "\\t",
                _ when char.IsControl(c) => $"\\x{(int)c:x2}",
                _ => c.ToString()
            });
        }

        return quoted.Append('"').ToString();
    }
}
