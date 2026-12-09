using System.Text.RegularExpressions;

namespace KeyvalusStudio.Core.Configuration;

/// <summary>
/// Reads the user's OpenSSH client config (<c>~/.ssh/config</c>), so an SSH tunnel's address can be a
/// <c>Host</c> alias there: its HostName, User, Port, IdentityFile and ProxyJump are used as ssh would.
/// </summary>
/// <remarks>
/// As in ssh, the first value found for a keyword wins, <c>Host</c> patterns take <c>*</c>, <c>?</c> and
/// <c>!</c>, and <c>Include</c> is followed. <c>Match</c> blocks are skipped: their conditions (exec, user,
/// …) need more than a host name to evaluate.
/// </remarks>
public static class SshConfigFile
{
    /// <summary>What the config says for one host; nulls where it says nothing.</summary>
    public sealed class Entry
    {
        public string HostName { get; set; }

        public string User { get; set; }

        public int? Port { get; set; }

        public List<string> IdentityFiles { get; } = [];

        /// <summary>Jump hosts in order, as written: <c>[user@]host[:port]</c>, each possibly an alias itself.</summary>
        public List<string> ProxyJump { get; } = [];

        internal bool ProxyJumpSet { get; set; }

        /// <summary>Whether any Host block (other than <c>*</c>) matched.</summary>
        public bool Matched { get; set; }
    }

    public static string SshDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh");

    /// <summary>Another config file instead of ~/.ssh/config; null in the app (set by test harnesses).</summary>
    private static string _pathOverride = null;

    public static string DefaultPath => _pathOverride ?? Path.Combine(SshDirectory, "config");

    /// <summary>The settings for <paramref name="host"/>; an empty entry when there is no config file.</summary>
    public static Entry Resolve(string host, string path = null)
    {
        var entry = new Entry();
        path ??= DefaultPath;

        if (!string.IsNullOrWhiteSpace(host) && File.Exists(path))
        {
            Read(path, host, entry, depth: 0);
        }

        // Tokens ssh expands: %h is the HostName (or the alias), %% a percent sign.
        if (entry.HostName is not null)
        {
            entry.HostName = entry.HostName.Replace("%h", host).Replace("%%", "%");
        }

        return entry;
    }

    /// <summary>The key files ssh tries when the config names none.</summary>
    public static IEnumerable<string> DefaultIdentityFiles() =>
        new[] { "id_ed25519", "id_ecdsa", "id_rsa" }.Select(f => Path.Combine(SshDirectory, f));

    private static void Read(string path, string host, Entry entry, int depth)
    {
        if (depth > 8)
        {
            return;
        }

        // Lines before the first Host apply to every host.
        var applies = true;

        foreach (var raw in File.ReadLines(path))
        {
            var (keyword, args) = Split(raw);

            if (keyword is null)
            {
                continue;
            }

            switch (keyword)
            {
                case "host":
                    applies = HostMatches(args, host);

                    if (applies && args.Any(a => a != "*"))
                    {
                        entry.Matched = true;
                    }

                    continue;

                case "match":
                    applies = false;
                    continue;
            }

            if (!applies)
            {
                continue;
            }

            switch (keyword)
            {
                case "include":
                    foreach (var pattern in args)
                    {
                        foreach (var file in Expand(pattern))
                        {
                            Read(file, host, entry, depth + 1);
                        }
                    }

                    break;

                case "hostname":
                    entry.HostName ??= args.FirstOrDefault();
                    break;

                case "user":
                    entry.User ??= args.FirstOrDefault();
                    break;

                case "port" when int.TryParse(args.FirstOrDefault(), out var port):
                    entry.Port ??= port;
                    break;

                case "identityfile":
                    // Every IdentityFile adds to the list, in order.
                    foreach (var file in args)
                    {
                        entry.IdentityFiles.Add(ExpandHome(file.Replace("%d", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))));
                    }

                    break;

                case "proxyjump" when !entry.ProxyJumpSet:
                    // The first value wins, "none" included.
                    entry.ProxyJumpSet = true;

                    if (args.FirstOrDefault() is { } jumps && !jumps.Equals("none", StringComparison.OrdinalIgnoreCase))
                    {
                        entry.ProxyJump.AddRange(jumps.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
                    }

                    break;
            }
        }
    }

    /// <summary>"Keyword value…" or "Keyword=value"; quotes keep spaces. Null keyword for blanks and comments.</summary>
    private static (string Keyword, List<string> Args) Split(string line)
    {
        line = line.Trim();

        if (line.Length == 0 || line[0] == '#')
        {
            return (null, null);
        }

        var tokens = Regex.Matches(line, "\"([^\"]*)\"|([^\\s=\"]+)")
            .Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value)
            .ToList();

        return tokens.Count == 0 ? (null, null) : (tokens[0].ToLowerInvariant(), tokens.Skip(1).ToList());
    }

    /// <summary>A Host line matches when one of its patterns matches and none of its negated ones does.</summary>
    private static bool HostMatches(List<string> patterns, string host)
    {
        var matched = false;

        foreach (var pattern in patterns)
        {
            var negated = pattern.StartsWith('!');
            var glob = negated ? pattern[1..] : pattern;
            var regex = "^" + Regex.Escape(glob).Replace("\\*", ".*").Replace("\\?", ".") + "$";

            if (Regex.IsMatch(host, regex, RegexOptions.IgnoreCase))
            {
                if (negated)
                {
                    return false;
                }

                matched = true;
            }
        }

        return matched;
    }

    private static IEnumerable<string> Expand(string pattern)
    {
        var path = ExpandHome(pattern);

        // Relative includes are relative to ~/.ssh.
        if (!Path.IsPathRooted(path))
        {
            path = Path.Combine(SshDirectory, path);
        }

        var directory = Path.GetDirectoryName(path);
        var name = Path.GetFileName(path);

        if (directory is null || !Directory.Exists(directory))
        {
            return [];
        }

        return name.IndexOfAny(['*', '?']) >= 0
            ? Directory.GetFiles(directory, name).Order(StringComparer.Ordinal)
            : File.Exists(path) ? [path] : [];
    }

    public static string ExpandHome(string path) =>
        path.StartsWith('~')
            ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + path[1..]
            : path;
}
