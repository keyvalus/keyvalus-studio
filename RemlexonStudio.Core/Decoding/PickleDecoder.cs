using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json.Nodes;

namespace RemlexonStudio.Core.Decoding;

/// <summary>
/// Reads Python pickles (protocols 0–5: Django, Celery, RQ and Flask caches) into JSON without running any of
/// it: a pickled object is shown as its class name with the arguments and state it was pickled with, never
/// created. Dicts become objects, lists, tuples and sets arrays, bytes text or Base64, and datetime and
/// Decimal values their usual text.
/// </summary>
public static class PickleDecoder
{
    private const int MaxDepth = 64;
    private const int MaxItems = 1_000_000;

    private static readonly UTF8Encoding StrictUtf8 = new(false, throwOnInvalidBytes: true);

    /// <summary>Protocol 2+ pickles start with PROTO (0x80) and the version, and all end with STOP.</summary>
    public static bool LooksPickled(byte[] bytes) =>
        bytes is { Length: >= 4 } && bytes[0] == 0x80 && bytes[1] is >= 2 and <= 5 && bytes[^1] == '.';

    public static bool TryDecode(byte[] bytes, out JsonNode value)
    {
        value = null;

        if (bytes is not { Length: >= 2 } || bytes[^1] != '.')
        {
            return false;
        }

        try
        {
            var result = new Machine(bytes).Run();
            value = ToJson(result, 0);
            return true;
        }
        catch (Exception ex) when (ex is FormatException or InvalidOperationException or ArgumentException
                                       or IndexOutOfRangeException or OverflowException or KeyNotFoundException or InvalidCastException)
        {
            return false;
        }
    }

    #region Python values

    private sealed record PyGlobal(string Module, string Name)
    {
        public override string ToString() => $"{Module}.{Name}";
    }

    private sealed class PyObject(PyGlobal type, object args)
    {
        public PyGlobal Type { get; } = type;
        public object Args { get; } = args;
        public object State { get; set; }
    }

    private sealed class PyTuple(object[] items)
    {
        public object[] Items { get; } = items;
    }

    private sealed class PySet(bool frozen)
    {
        public bool Frozen { get; } = frozen;
        public List<object> Items { get; } = [];
    }

    private sealed class PyDict
    {
        public List<KeyValuePair<object, object>> Items { get; } = [];
    }

    private sealed class PyBytes(byte[] data)
    {
        public byte[] Data { get; } = data;
    }

    private sealed class Mark;

    private sealed record PyOpaque(string What);

    #endregion

    private sealed class Machine(byte[] data)
    {
        private readonly Stack<object> _stack = new();
        private readonly Dictionary<long, object> _memo = [];
        private int _p;

        public object Run()
        {
            while (true)
            {
                var op = Byte();

                switch (op)
                {
                    case 0x80: Byte(); break;                                   // PROTO
                    case 0x95: Bytes(8); break;                                 // FRAME
                    case (byte)'.': return _stack.Count == 1 ? _stack.Pop() : throw new FormatException();

                    case (byte)'(': _stack.Push(new Mark()); break;
                    case (byte)'0': _stack.Pop(); break;
                    case (byte)'1': PopToMark(); break;
                    case (byte)'2': _stack.Push(_stack.Peek()); break;

                    case (byte)'N': _stack.Push(null); break;
                    case 0x88: _stack.Push(true); break;
                    case 0x89: _stack.Push(false); break;

                    case (byte)'I':
                        var intLine = Line();
                        _stack.Push(intLine switch
                        {
                            "01" => true,
                            "00" => false,
                            _ => (object)BigInteger.Parse(intLine, CultureInfo.InvariantCulture)
                        });
                        break;
                    case (byte)'L': _stack.Push(BigInteger.Parse(Line().TrimEnd('L'), CultureInfo.InvariantCulture)); break;
                    case (byte)'J': _stack.Push((BigInteger)BinaryPrimitives.ReadInt32LittleEndian(Bytes(4))); break;
                    case (byte)'K': _stack.Push((BigInteger)Byte()); break;
                    case (byte)'M': _stack.Push((BigInteger)BinaryPrimitives.ReadUInt16LittleEndian(Bytes(2))); break;
                    case 0x8a: _stack.Push(new BigInteger(Bytes(Byte()), isUnsigned: false, isBigEndian: false)); break;
                    case 0x8b: _stack.Push(new BigInteger(Bytes(Length4()), isUnsigned: false, isBigEndian: false)); break;

                    case (byte)'F': _stack.Push(double.Parse(Line(), CultureInfo.InvariantCulture)); break;
                    case (byte)'G': _stack.Push(BinaryPrimitives.ReadDoubleBigEndian(Bytes(8))); break;

                    case (byte)'S': _stack.Push(Unquote(Line())); break;
                    case (byte)'T': _stack.Push(Py2String(Bytes(Length4()))); break;
                    case (byte)'U': _stack.Push(Py2String(Bytes(Byte()))); break;

                    case (byte)'V': _stack.Push(RawUnicodeLine()); break;
                    case (byte)'X': _stack.Push(Encoding.UTF8.GetString(Bytes(Length4()))); break;
                    case 0x8c: _stack.Push(Encoding.UTF8.GetString(Bytes(Byte()))); break;
                    case 0x8d: _stack.Push(Encoding.UTF8.GetString(Bytes(Length8()))); break;

                    case (byte)'B': _stack.Push(new PyBytes(Bytes(Length4()).ToArray())); break;
                    case (byte)'C': _stack.Push(new PyBytes(Bytes(Byte()).ToArray())); break;
                    case 0x8e or 0x96: _stack.Push(new PyBytes(Bytes(Length8()).ToArray())); break;

                    case (byte)']': _stack.Push(new List<object>()); break;
                    case (byte)'a': var item = _stack.Pop(); List().Add(item); break;
                    case (byte)'e': var items = PopToMark(); List().AddRange(items); break;
                    case (byte)'l': _stack.Push(PopToMark()); break;

                    case (byte)')': _stack.Push(new PyTuple([])); break;
                    case (byte)'t': _stack.Push(new PyTuple(PopToMark().ToArray())); break;
                    case 0x85: _stack.Push(new PyTuple(PopN(1))); break;
                    case 0x86: _stack.Push(new PyTuple(PopN(2))); break;
                    case 0x87: _stack.Push(new PyTuple(PopN(3))); break;

                    case (byte)'}': _stack.Push(new PyDict()); break;
                    case (byte)'d': var dict = new PyDict(); AddPairs(dict, PopToMark()); _stack.Push(dict); break;
                    case (byte)'s': var v = _stack.Pop(); var k = _stack.Pop(); Dict().Items.Add(new(k, v)); break;
                    case (byte)'u': var pairs = PopToMark(); AddPairs(Dict(), pairs); break;

                    case 0x8f: _stack.Push(new PySet(false)); break;
                    case 0x90: var added = PopToMark(); ((PySet)_stack.Peek()).Items.AddRange(added); break;
                    case 0x91: var frozen = new PySet(true); frozen.Items.AddRange(PopToMark()); _stack.Push(frozen); break;

                    case (byte)'g': _stack.Push(_memo[long.Parse(Line(), CultureInfo.InvariantCulture)]); break;
                    case (byte)'h': _stack.Push(_memo[Byte()]); break;
                    case (byte)'j': _stack.Push(_memo[Length4()]); break;
                    case (byte)'p': _memo[long.Parse(Line(), CultureInfo.InvariantCulture)] = _stack.Peek(); break;
                    case (byte)'q': _memo[Byte()] = _stack.Peek(); break;
                    case (byte)'r': _memo[Length4()] = _stack.Peek(); break;
                    case 0x94: _memo[_memo.Count] = _stack.Peek(); break;

                    case (byte)'c': _stack.Push(new PyGlobal(Line(), Line())); break;
                    case 0x93: var name = (string)_stack.Pop(); var module = (string)_stack.Pop(); _stack.Push(new PyGlobal(module, name)); break;

                    case (byte)'R': var args = _stack.Pop(); _stack.Push(Call((PyGlobal)_stack.Pop(), args)); break;
                    case 0x81: var newArgs = _stack.Pop(); _stack.Push(Call((PyGlobal)_stack.Pop(), newArgs)); break;
                    case 0x92: _stack.Pop(); var exArgs = _stack.Pop(); _stack.Push(Call((PyGlobal)_stack.Pop(), exArgs)); break;
                    case (byte)'i': var instArgs = PopToMark(); _stack.Push(Call(new PyGlobal(Line(), Line()), new PyTuple(instArgs.ToArray()))); break;
                    case (byte)'o': var objArgs = PopToMark(); _stack.Push(Call((PyGlobal)objArgs[0], new PyTuple(objArgs.Skip(1).ToArray()))); break;
                    case (byte)'b': var state = _stack.Pop(); Build(_stack.Peek(), state); break;

                    case (byte)'P': _stack.Push(new PyOpaque($"persistent id {Line()}")); break;
                    case (byte)'Q': _stack.Pop(); _stack.Push(new PyOpaque("persistent id")); break;
                    case 0x82: _stack.Push(new PyOpaque($"extension {Byte()}")); break;
                    case 0x83: _stack.Push(new PyOpaque($"extension {BinaryPrimitives.ReadUInt16LittleEndian(Bytes(2))}")); break;
                    case 0x84: _stack.Push(new PyOpaque($"extension {Length4()}")); break;

                    default:
                        throw new FormatException($"Unknown pickle opcode 0x{op:x2}");
                }

                if (_stack.Count > MaxItems)
                {
                    throw new FormatException();
                }
            }
        }

        /// <summary>REDUCE / NEWOBJ: a few builtins are rebuilt as values, anything else recorded as an object.</summary>
        private static object Call(PyGlobal type, object args)
        {
            var items = (args as PyTuple)?.Items ?? [];

            switch (type.Module, type.Name)
            {
                case ("builtins" or "__builtin__", "set" or "frozenset"):
                    var set = new PySet(type.Name == "frozenset");
                    if (items.Length > 0 && items[0] is List<object> list) set.Items.AddRange(list);
                    return set;

                case ("builtins" or "__builtin__", "bytearray" or "bytes"):
                    return items.Length > 0 && items[0] is string latin1 ? new PyBytes(Encoding.Latin1.GetBytes(latin1))
                        : items.Length > 0 && items[0] is PyBytes b ? b : new PyBytes([]);

                case ("_codecs", "encode") when items.Length > 0 && items[0] is string s:
                    // Protocol 2 writes bytes as _codecs.encode(text, "latin1").
                    return new PyBytes(Encoding.Latin1.GetBytes(s));

                case ("copy_reg" or "copyreg", "_reconstructor" or "__newobj__") when items.Length > 0 && items[0] is PyGlobal cls:
                    // Protocols 0 and 1 rebuild objects through copy_reg: show the class itself.
                    return new PyObject(cls, null);

                case ("collections", "OrderedDict" or "defaultdict"):
                    return new PyDict();

                case ("decimal", "Decimal") when items.Length > 0 && items[0] is string number:
                    return number;

                case ("datetime", "datetime" or "date" or "time") when items.Length > 0 && items[0] is PyBytes or string:
                    return DateTimeText(type.Name, items[0] is PyBytes db ? db.Data : Encoding.Latin1.GetBytes((string)items[0]));

                default:
                    return new PyObject(type, args);
            }
        }

        private static void Build(object target, object state)
        {
            switch (target)
            {
                case PyObject o:
                    o.State = state;
                    break;

                case PyDict d when state is PyDict s:
                    d.Items.AddRange(s.Items);
                    break;
            }
        }

        /// <summary>datetime's pickled form: year (2 bytes, big-endian), month, day, hour, minute, second, microseconds (3).</summary>
        private static string DateTimeText(string kind, byte[] b)
        {
            return kind switch
            {
                "datetime" when b.Length >= 10 =>
                    $"{b[0] << 8 | b[1]:0000}-{b[2]:00}-{b[3]:00}T{b[4]:00}:{b[5]:00}:{b[6]:00}.{b[7] << 16 | b[8] << 8 | b[9]:000000}",
                "date" when b.Length >= 4 => $"{b[0] << 8 | b[1]:0000}-{b[2]:00}-{b[3]:00}",
                "time" when b.Length >= 6 => $"{b[0]:00}:{b[1]:00}:{b[2]:00}.{b[3] << 16 | b[4] << 8 | b[5]:000000}",
                _ => $"{kind}(…)"
            };
        }

        private static void AddPairs(PyDict dict, List<object> flat)
        {
            for (var i = 0; i + 1 < flat.Count; i += 2)
            {
                dict.Items.Add(new(flat[i], flat[i + 1]));
            }
        }

        private List<object> List() => _stack.Peek() as List<object> ?? throw new FormatException();

        private PyDict Dict() => _stack.Peek() switch
        {
            PyDict d => d,
            PyObject { State: null } o => (PyDict)(o.State = new PyDict()),
            PyObject { State: PyDict d } => d,
            _ => throw new FormatException()
        };

        private List<object> PopToMark()
        {
            var items = new List<object>();

            while (_stack.Pop() is var item && item is not Mark)
            {
                items.Add(item);
            }

            items.Reverse();
            return items;
        }

        private object[] PopN(int n)
        {
            var items = new object[n];

            for (var i = n - 1; i >= 0; i--)
            {
                items[i] = _stack.Pop();
            }

            return items;
        }

        private byte Byte() => _p < data.Length ? data[_p++] : throw new FormatException();

        private ReadOnlySpan<byte> Bytes(int count)
        {
            if (count < 0 || _p + count > data.Length)
            {
                throw new FormatException();
            }

            var span = data.AsSpan(_p, count);
            _p += count;
            return span;
        }

        private int Length4() => BinaryPrimitives.ReadInt32LittleEndian(Bytes(4));

        private int Length8() => checked((int)BinaryPrimitives.ReadInt64LittleEndian(Bytes(8)));

        /// <summary>Protocol 0 arguments end at a newline.</summary>
        private string Line()
        {
            var end = Array.IndexOf(data, (byte)'\n', _p);

            if (end < 0)
            {
                throw new FormatException();
            }

            var text = Encoding.UTF8.GetString(data, _p, end - _p);
            _p = end + 1;
            return text;
        }

        /// <summary>
        /// UNICODE's argument: Python's raw-unicode-escape, Latin-1 bytes with \uXXXX and \UXXXXXXXX for anything
        /// else (and for "\", newline and NUL).
        /// </summary>
        private string RawUnicodeLine()
        {
            var end = Array.IndexOf(data, (byte)'\n', _p);

            if (end < 0)
            {
                throw new FormatException();
            }

            var latin1 = Encoding.Latin1.GetString(data, _p, end - _p);
            _p = end + 1;

            var text = new StringBuilder(latin1.Length);

            for (var i = 0; i < latin1.Length; i++)
            {
                if (latin1[i] == '\\' && i + 5 < latin1.Length && latin1[i + 1] == 'u' &&
                    int.TryParse(latin1.AsSpan(i + 2, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
                {
                    text.Append((char)code);
                    i += 5;
                }
                else if (latin1[i] == '\\' && i + 9 < latin1.Length && latin1[i + 1] == 'U' &&
                         int.TryParse(latin1.AsSpan(i + 2, 8), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var wide))
                {
                    text.Append(char.ConvertFromUtf32(wide));
                    i += 9;
                }
                else
                {
                    text.Append(latin1[i]);
                }
            }

            return text.ToString();
        }

        private static string Unquote(string text) =>
            text.Length >= 2 && text[0] is '\'' or '"' && text[^1] == text[0] ? text[1..^1] : text;

        /// <summary>A Python 2 str: text when it is UTF-8, else bytes.</summary>
        private static object Py2String(ReadOnlySpan<byte> bytes)
        {
            try
            {
                return StrictUtf8.GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                return new PyBytes(bytes.ToArray());
            }
        }
    }

    private static JsonNode ToJson(object value, int depth)
    {
        if (depth > MaxDepth)
        {
            return "…";
        }

        return value switch
        {
            null => null,
            bool b => b,
            BigInteger i => i >= -(BigInteger.One << 53) && i <= BigInteger.One << 53 ? JsonValue.Create((long)i) : JsonValue.Create(i.ToString()),
            double d => double.IsFinite(d) ? JsonValue.Create(d) : JsonValue.Create(d.ToString(CultureInfo.InvariantCulture)),
            string s => s,
            PyBytes bytes => BytesText(bytes.Data),
            List<object> list => new JsonArray(list.Select(x => ToJson(x, depth + 1)).ToArray()),
            PyTuple tuple => new JsonArray(tuple.Items.Select(x => ToJson(x, depth + 1)).ToArray()),
            PySet set => new JsonArray(set.Items.Select(x => ToJson(x, depth + 1)).ToArray()),
            PyDict dict => DictJson(dict, depth),
            PyGlobal g => $"<{g}>",
            PyObject o => ObjectJson(o, depth),
            PyOpaque opaque => $"<{opaque.What}>",
            _ => value.ToString()
        };
    }

    private static JsonObject DictJson(PyDict dict, int depth)
    {
        var json = new JsonObject();

        foreach (var (key, value) in dict.Items)
        {
            json[KeyText(key)] = ToJson(value, depth + 1);
        }

        return json;
    }

    private static JsonObject ObjectJson(PyObject o, int depth)
    {
        var json = new JsonObject { ["__class"] = o.Type.ToString() };

        if (o.Args is PyTuple { Items.Length: > 0 } or not (PyTuple or null))
        {
            json["__args"] = ToJson(o.Args, depth + 1);
        }

        switch (o.State)
        {
            case PyDict state:
                foreach (var (key, value) in state.Items)
                {
                    json[KeyText(key)] = ToJson(value, depth + 1);
                }

                break;

            case null:
                break;

            default:
                json["__state"] = ToJson(o.State, depth + 1);
                break;
        }

        return json;
    }

    /// <summary>JSON keys are text: a tuple key reads (1, 2), bytes b'…'.</summary>
    private static string KeyText(object key) => key switch
    {
        null => "None",
        string s => s,
        bool b => b ? "True" : "False",
        PyTuple t => $"({string.Join(", ", t.Items.Select(KeyText))})",
        PyBytes b => $"b'{BytesText(b.Data)}'",
        double d => d.ToString(CultureInfo.InvariantCulture),
        _ => key.ToString()
    };

    private static string BytesText(byte[] bytes)
    {
        try
        {
            var text = StrictUtf8.GetString(bytes);

            if (!text.Any(c => char.IsControl(c) && c is not ('\r' or '\n' or '\t')))
            {
                return text;
            }
        }
        catch (DecoderFallbackException)
        {
        }

        return "base64:" + Convert.ToBase64String(bytes);
    }
}
