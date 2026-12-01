using System.Text;

namespace KeyvalusStudio.Core.Redis;

/// <summary>
/// Builds SCAN/KEYS glob patterns from literal key and folder names.
/// </summary>
public static class RedisPattern
{
    /// <summary>
    /// Escapes the glob metacharacters (<c>* ? [ ] \</c>) so <paramref name="literal"/> matches only itself.
    /// </summary>
    public static string Escape(string literal)
    {
        if (string.IsNullOrEmpty(literal))
        {
            return literal;
        }

        var sb = new StringBuilder(literal.Length + 8);

        foreach (var c in literal)
        {
            if (c is '*' or '?' or '[' or ']' or '\\')
            {
                sb.Append('\\');
            }

            sb.Append(c);
        }

        return sb.ToString();
    }

    /// <summary>
    /// Pattern matching every key under the folder <paramref name="folderPath"/>: the folder path,
    /// then one of the namespace separators, then anything. Without the separator a folder "user"
    /// would also match unrelated keys such as "username".
    /// </summary>
    public static string ForFolder(string folderPath, string namespaceSeparator)
    {
        var prefix = Escape(folderPath);

        if (string.IsNullOrEmpty(namespaceSeparator))
        {
            return $"{prefix}*";
        }

        if (namespaceSeparator.Length == 1)
        {
            return $"{prefix}{Escape(namespaceSeparator)}*";
        }

        // Each character of the separator setting is a separator on its own (see ParseKey), so
        // match any one of them. Every character is backslash-escaped inside the class so that
        // ']', '^', '-' and '\' are taken literally.
        var sb = new StringBuilder(prefix).Append('[');

        foreach (var c in namespaceSeparator.Distinct())
        {
            sb.Append('\\').Append(c);
        }

        return sb.Append("]*").ToString();
    }

    /// <summary>
    /// Tests <paramref name="key"/> against a Redis glob pattern the same way the server does for
    /// KEYS/SCAN MATCH: <c>*</c>, <c>?</c>, <c>[abc]</c>, <c>[^a]</c>, <c>[a-z]</c> and <c>\</c> escapes.
    /// </summary>
    public static bool IsMatch(string pattern, string key)
    {
        if (pattern is null || key is null)
        {
            return false;
        }

        return IsMatch(pattern, 0, key, 0);
    }

    private static bool IsMatch(string p, int pi, string s, int si)
    {
        while (pi < p.Length)
        {
            switch (p[pi])
            {
                case '*':
                    while (pi + 1 < p.Length && p[pi + 1] == '*')
                    {
                        pi++;
                    }

                    if (pi + 1 == p.Length)
                    {
                        return true;
                    }

                    for (var i = si; i <= s.Length; i++)
                    {
                        if (IsMatch(p, pi + 1, s, i))
                        {
                            return true;
                        }
                    }

                    return false;

                case '?':
                    if (si >= s.Length)
                    {
                        return false;
                    }

                    si++;
                    pi++;
                    break;

                case '[':
                    {
                        if (si >= s.Length)
                        {
                            return false;
                        }

                        pi++;

                        var negate = pi < p.Length && p[pi] == '^';

                        if (negate)
                        {
                            pi++;
                        }

                        var matched = false;

                        while (pi < p.Length && p[pi] != ']')
                        {
                            if (p[pi] == '\\' && pi + 1 < p.Length)
                            {
                                pi++;
                                matched |= p[pi] == s[si];
                                pi++;
                            }
                            else if (pi + 2 < p.Length && p[pi + 1] == '-' && p[pi + 2] != ']')
                            {
                                var start = p[pi];
                                var end = p[pi + 2];

                                if (start > end)
                                {
                                    (start, end) = (end, start);
                                }

                                matched |= s[si] >= start && s[si] <= end;
                                pi += 3;
                            }
                            else
                            {
                                matched |= p[pi] == s[si];
                                pi++;
                            }
                        }

                        // Skip the closing bracket (an unterminated class runs to the end, like Redis).
                        if (pi < p.Length)
                        {
                            pi++;
                        }

                        if (matched == negate)
                        {
                            return false;
                        }

                        si++;
                        break;
                    }

                case '\\' when pi + 1 < p.Length:
                    pi++;

                    if (si >= s.Length || p[pi] != s[si])
                    {
                        return false;
                    }

                    si++;
                    pi++;
                    break;

                default:
                    if (si >= s.Length || p[pi] != s[si])
                    {
                        return false;
                    }

                    si++;
                    pi++;
                    break;
            }
        }

        return si == s.Length;
    }
}
