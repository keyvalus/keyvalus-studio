using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using KeyvalusStudio.App.Services;
using KeyvalusStudio.App.ViewModels.Dialogs;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KeyvalusStudio.Core.Configuration;
using KeyvalusStudio.Core.Decoding;
using KeyvalusStudio.Core.Models;
using KeyvalusStudio.Core.Models.Rows;
using KeyvalusStudio.Core.Redis;
using StackExchange.Redis;

namespace KeyvalusStudio.App.ViewModels;

/// <summary>
/// An open key: name, TTL and actions on top, the elements in a grid, the selected
/// element's field and value below with a choice of views (Text, JSON, MessagePack, Protobuf, PHP, Pickle,
/// Decompressed, Base64, Hex, Binary). Double-click the value (or a hash field / score) to edit it, then Save or Cancel.
/// Streams add Groups, Trim and Load Older. On a read-only connection nothing can be changed.
/// </summary>
public partial class KeyDocumentViewModel : DocumentViewModel, IConnectionDocument
{

    private static readonly JsonSerializerOptions IndentedJson = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static readonly JsonSerializerOptions CompactJson = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly IRedisService _redis;
    private readonly MainWindowViewModel _shell;

    private CancellationTokenSource _cts;

    /// <summary>A string key's value as text, and as stored: the Hex, Binary and decoding views work from the bytes.</summary>
    private string _stringValue = "";
    private byte[] _stringBytes = [];

    /// <summary>The value or key text when editing began, to compare on Save and restore on Cancel.</summary>
    private string _detailKeyBeforeEdit;

    private long _streamLength;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStream), nameof(KeyTypeText))]
    [NotifyCanExecuteChangedFor(nameof(AddRowCommand))]
    private RedisType _type = RedisType.None;

    [ObservableProperty] private string _ttlText = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeleteRowCommand))]
    private ValueRow _selectedRow;

    /// <summary>False for strings: no grid, just the value.</summary>
    [ObservableProperty] private bool _isCollection;

    /// <summary>Hashes, sorted sets and streams have a second column; lists and sets do not.</summary>
    [ObservableProperty] private bool _showColumn1;

    [ObservableProperty] private string _column1Header = "Key";
    [ObservableProperty] private string _column2Header = "Value";

    [ObservableProperty] private string _detailKeyHeader = "Key";
    [ObservableProperty] private string _detailKey;
    [ObservableProperty] private string _detailValue;
    [ObservableProperty] private string _detailValueInfo = "";
    [ObservableProperty] private string _selectedViewMode = ViewText;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditing), nameof(IsViewModeEnabled))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(CancelEditCommand))]
    private bool _isEditingValue;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditing))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(CancelEditCommand))]
    private bool _isEditingKey;

    [ObservableProperty] private string _copyCommandText = "Copy Command";

    [ObservableProperty] private string _streamLoadedText = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoadOlderCommand))]
    private bool _hasOlderStreamEntries;

    public const string ViewText = "Text";
    public const string ViewJson = "JSON";
    public const string ViewMessagePack = "MessagePack";
    public const string ViewProtobuf = "Protobuf";
    public const string ViewPhp = "PHP";
    public const string ViewPickle = "Pickle";
    public const string ViewDecompressed = "Decompressed";
    public const string ViewBase64 = "Base64";
    public const string ViewHex = "Hex";
    public const string ViewBinary = "Binary";

    public string ConnectionId { get; }

    public string ConnectionName { get; }

    public string Host { get; }

    public int DatabaseId { get; }

    public string DatabaseLabel => $"db{DatabaseId}";

    public string KeyName { get; private set; }

    /// <summary>The connection is read-only: the key can be viewed, reloaded and copied, not changed.</summary>
    public bool IsReadOnly { get; }

    public bool CanWrite => !IsReadOnly;

    public string CategoryName { get; }

    public override string Title => KeyName.Length > 30 ? $"{KeyName[..30]}…" : KeyName;

    public override string Icon => Icons.Key;

    public override string Tooltip => $"{KeyName} ({ConnectionName}, db{DatabaseId})";

    public override string CategoryConnectionId => ConnectionId;

    public IReadOnlyList<string> ViewModes { get; } =
        [ViewText, ViewJson, ViewMessagePack, ViewProtobuf, ViewPhp, ViewPickle, ViewDecompressed, ViewBase64, ViewHex, ViewBinary];

    public string KeyTypeText => Type == RedisType.None ? "" : Type.ToString();

    public bool IsStream => Type == RedisType.Stream;

    public ObservableCollection<ValueRow> Rows { get; } = [];

    public bool IsEditing => IsEditingValue || IsEditingKey;

    /// <summary>The view cannot change while the value is edited: the editor holds that view's text.</summary>
    public bool IsViewModeEnabled => !IsEditingValue;

    private IDialogService Dialogs => _shell.Dialogs;

    public KeyDocumentViewModel(IRedisService redis, MainWindowViewModel shell, ConnectionModel connection, int databaseId, string keyName)
    {
        _redis = redis;
        _shell = shell;

        ConnectionId = connection.Id;
        ConnectionName = connection.Name;
        Host = connection.Host;
        DatabaseId = databaseId;
        KeyName = keyName;
        IsReadOnly = redis.IsReadOnly(connection.Id);
        CategoryName = Config.Settings?.Category?.Categories?.FirstOrDefault(c => c.Id == connection.CategoryId)?.Name;
    }

    /// <summary>The key was renamed (Rename Key): the tab follows the new name.</summary>
    public void ApplyRename(string newName)
    {
        KeyName = newName;

        OnPropertyChanged(nameof(KeyName));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Tooltip));
    }

    #region Showing

    /// <summary>The shown value as text: the string, or the selected element.</summary>
    private string CurrentValue => Type == RedisType.String ? _stringValue : SelectedRow?.DetailValue;

    partial void OnSelectedRowChanged(ValueRow value)
    {
        // Moving to another row drops an edit that was not saved.
        IsEditingValue = false;
        IsEditingKey = false;

        ShowRow(value);
    }

    private void ShowRow(ValueRow row)
    {
        DetailKey = row is null ? null
            : Type is RedisType.List or RedisType.Set ? (row.N - 1).ToString(CultureInfo.InvariantCulture)
            : row.Column1;

        SetDetail(row?.DetailValue);
    }

    partial void OnSelectedViewModeChanged(string value)
    {
        FormatDetail();
    }

    /// <summary>
    /// Shows a value in the view that suits it: Decompressed for gzip, Zstandard, LZ4 or Snappy data, PHP or
    /// Pickle for serialized objects, JSON for JSON, and Text otherwise.
    /// </summary>
    private void SetDetail(string raw)
    {
        var bytes = GetBytes();
        var mode = raw is null ? ViewText
            : Decompressor.HasSignature(bytes) ? ViewDecompressed
            : PhpUnserializer.LooksSerialized(bytes) && PhpUnserializer.TryDecode(bytes, out _) ? ViewPhp
            : PickleDecoder.LooksPickled(bytes) && PickleDecoder.TryDecode(bytes, out _) ? ViewPickle
            : ParseJson(raw) is not null ? ViewJson
            : ViewText;

        if (SelectedViewMode != mode)
        {
            SelectedViewMode = mode;
        }
        else
        {
            FormatDetail();
        }
    }

    /// <summary>
    /// The shown value as bytes: as stored for a string or an element (a stream entry, built from its fields,
    /// as the UTF-8 of its text).
    /// </summary>
    private byte[] GetBytes()
    {
        return Type == RedisType.String ? _stringBytes : SelectedRow?.Bytes ?? Encoding.UTF8.GetBytes(CurrentValue ?? "");
    }

    private void FormatDetail()
    {
        if (CurrentValue is not { } raw)
        {
            DetailValue = null;
            DetailValueInfo = "";
            return;
        }

        var bytes = GetBytes();
        DetailValueInfo = $"({bytes.Length:N0} bytes)";

        DetailValue = SelectedViewMode switch
        {
            ViewJson => ParseJson(raw) is { } json ? json.ToJsonString(IndentedJson) : raw,
            ViewMessagePack => ValueFormatter.TryMessagePackToJson(bytes, out var mp, out var error)
                ? (ParseJson(mp)?.ToJsonString(IndentedJson) ?? mp)
                : $"({error})",
            ViewProtobuf => ProtobufDecoder.TryDecode(bytes, out var message)
                ? message.ToJsonString(IndentedJson)
                : "(The value is not Protocol Buffers data.)",
            ViewPhp => PhpUnserializer.TryDecode(bytes, out var php)
                ? php?.ToJsonString(IndentedJson) ?? "null"
                : "(The value is not PHP serialize() data.)",
            ViewPickle => PickleDecoder.TryDecode(bytes, out var pickle)
                ? pickle?.ToJsonString(IndentedJson) ?? "null"
                : "(The value is not a Python pickle.)",
            ViewDecompressed => Decompress(bytes),
            ViewBase64 => DescribeBase64(raw),
            ViewHex => ValueFormatter.HexDump(bytes),
            ViewBinary => BinaryDump(bytes),
            _ => raw
        };
    }

    /// <summary>The decompressed value, itself shown in the view that suits it, and the sizes in the info line.</summary>
    private string Decompress(byte[] bytes)
    {
        if (!Decompressor.TryDecompress(bytes, tryUnmarked: true, out var output, out var format))
        {
            return "(The value is not compressed with gzip, zlib, Deflate, Brotli, Zstandard, LZ4 or Snappy.)";
        }

        DetailValueInfo = $"({format}: {bytes.Length:N0} → {output.Length:N0} bytes)";

        return DescribeBytes(output);
    }

    /// <summary>Decoded bytes in the view that suits them: JSON or text, PHP or Pickle data, MessagePack, else a hex dump.</summary>
    private static string DescribeBytes(byte[] bytes)
    {
        if (ValueFormatter.TryGetText(bytes, out var text))
        {
            if (PhpUnserializer.LooksSerialized(bytes) && PhpUnserializer.TryDecode(bytes, out var php))
            {
                return php?.ToJsonString(IndentedJson) ?? "null";
            }

            return ParseJson(text) is { } json ? json.ToJsonString(IndentedJson) : text;
        }

        if (PickleDecoder.LooksPickled(bytes) && PickleDecoder.TryDecode(bytes, out var pickle))
        {
            return pickle?.ToJsonString(IndentedJson) ?? "null";
        }

        if (ValueFormatter.TryMessagePackToJson(bytes, out var mp, out _))
        {
            return ParseJson(mp)?.ToJsonString(IndentedJson) ?? mp;
        }

        return $"(Binary data){Environment.NewLine}{Environment.NewLine}{ValueFormatter.HexDump(bytes)}";
    }

    /// <summary>The value parsed as JSON when it is an object or array, else null.</summary>
    private static JsonNode ParseJson(string value)
    {
        var trimmed = value?.Trim();

        if (string.IsNullOrEmpty(trimmed) ||
            !((trimmed[0] == '{' && trimmed[^1] == '}') || (trimmed[0] == '[' && trimmed[^1] == ']')))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(trimmed);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Decoded Base64: text (formatted when it is JSON) or, for binary content, a hex dump.</summary>
    private static string DescribeBase64(string value)
    {
        if (!ValueFormatter.TryDecodeBase64(value, out var bytes))
        {
            return "(The value is not Base64.)";
        }

        if (!ValueFormatter.TryGetText(bytes, out var text))
        {
            return $"(Decoded {bytes.Length:N0} bytes of binary data){Environment.NewLine}{Environment.NewLine}{ValueFormatter.HexDump(bytes)}";
        }

        return ParseJson(text) is { } json ? json.ToJsonString(IndentedJson) : text;
    }

    /// <summary>Each byte as eight bits, eight bytes per line.</summary>
    private static string BinaryDump(byte[] bytes)
    {
        var length = Math.Min(bytes.Length, ValueFormatter.MaxDumpBytes / 4);
        var dump = new StringBuilder(length * 9 + 64);

        for (var i = 0; i < length; i++)
        {
            dump.Append(Convert.ToString(bytes[i], 2).PadLeft(8, '0'));
            dump.Append(i % 8 == 7 ? Environment.NewLine : " ");
        }

        if (bytes.Length > length)
        {
            dump.AppendLine().Append($"... {bytes.Length - length:N0} more bytes not shown");
        }

        return dump.ToString();
    }

    #endregion

    #region Loading

    [RelayCommand]
    public async Task Reload()
    {
        _cts?.Cancel();
        var cts = _cts = new CancellationTokenSource();
        var ct = cts.Token;

        IsEditingValue = false;
        IsEditingKey = false;

        await _shell.RunBusy($"Loading {KeyName}...", async () =>
        {
            var type = await _redis.GetKeyType(ConnectionId, DatabaseId, KeyName, ct);
            var ttl = await _redis.KeyTimeToLive(ConnectionId, DatabaseId, KeyName);

            ct.ThrowIfCancellationRequested();

            Type = type;
            TtlText = FormatTtl(ttl);
            HasOlderStreamEntries = false;

            switch (type)
            {
                case RedisType.String:
                    var value = await _redis.StringGet(ConnectionId, DatabaseId, KeyName);
                    ct.ThrowIfCancellationRequested();

                    _stringValue = value.ToString() ?? "";
                    _stringBytes = value.IsNull ? [] : (byte[])value;
                    IsCollection = false;
                    Rows.Clear();
                    DetailKey = null;
                    SetDetail(_stringValue);
                    return;

                case RedisType.List:
                    var list = await _redis.GetListValues(ConnectionId, DatabaseId, KeyName, ct);
                    ShowGrid(ct, null, "Value", "Index", list.Select((v, i) => new ValueRow(i + 1, null, v.ToString() ?? "") { Index = i, Bytes = v }));
                    break;

                case RedisType.Set:
                    var set = await _redis.GetSetValues(ConnectionId, DatabaseId, KeyName, ct);
                    ShowGrid(ct, null, "Member", "N", set.Select((v, i) => new ValueRow(i + 1, null, v.ToString() ?? "") { Bytes = v }));
                    break;

                case RedisType.SortedSet:
                    var sortedSet = await _redis.GetSortedSetValues(ConnectionId, DatabaseId, KeyName, ct);
                    ShowGrid(ct, "Score", "Member", "Score", sortedSet.OrderBy(v => v.Score)
                        .Select((v, i) => new ValueRow(i + 1, FormatScore(v.Score), v.Value.ToString() ?? "") { Score = v.Score, Bytes = v.Value }));
                    break;

                case RedisType.Hash:
                    var hash = await _redis.GetHashValues(ConnectionId, DatabaseId, KeyName, ct);
                    ShowGrid(ct, "Key", "Value", "Key", hash.Select(v => (Field: v.Field.ToString() ?? "", v.Value))
                        .OrderBy(v => v.Field, StringComparer.Ordinal)
                        .Select((v, i) => new ValueRow(i + 1, v.Field, v.Value.ToString() ?? "") { Bytes = v.Value }));
                    break;

                case RedisType.Stream:
                    var entries = await _redis.GetStreamEntries(ConnectionId, DatabaseId, KeyName, ct);
                    _streamLength = await _redis.GetStreamLength(ConnectionId, DatabaseId, KeyName);
                    ShowGrid(ct, "ID", "Fields", "ID", entries.Select((e, i) => StreamRow(i, e.Id, e.Fields)));
                    ShowStreamLoaded();
                    break;

                case RedisType.None:
                    IsCollection = false;
                    Rows.Clear();
                    _stringValue = "";
                    _stringBytes = [];
                    SetDetail(null);
                    _shell.Status = $"\"{KeyName}\" no longer exists.";
                    break;

                default:
                    _shell.Status = $"{type} keys cannot be shown.";
                    break;
            }
        });
    }

    private void ShowGrid(CancellationToken ct, string column1, string column2, string detailKeyHeader, IEnumerable<ValueRow> rows)
    {
        ct.ThrowIfCancellationRequested();

        ShowColumn1 = column1 is not null;
        Column1Header = column1 ?? "";
        Column2Header = column2;
        DetailKeyHeader = detailKeyHeader;

        Rows.Clear();

        foreach (var row in rows)
        {
            Rows.Add(row);
        }

        IsCollection = true;
        SelectedRow = Rows.FirstOrDefault();

        if (SelectedRow is null)
        {
            ShowRow(null);
        }
    }

    private static ValueRow StreamRow(int i, string id, IReadOnlyList<(string Field, string Value)> fields)
    {
        return new ValueRow(i + 1, id, string.Join("   ", fields.Select(f => $"{f.Field} = {f.Value}")),
            StreamFields.ToJson(fields));
    }

    private void ShowStreamLoaded()
    {
        HasOlderStreamEntries = Rows.Count < _streamLength;
        StreamLoadedText = HasOlderStreamEntries
            ? $"Newest {Rows.Count:N0} of {_streamLength:N0} entries"
            : $"{Rows.Count:N0} {(Rows.Count == 1 ? "entry" : "entries")}";
    }

    /// <summary>Appends the next page of older stream entries, continuing from the oldest one shown.</summary>
    [RelayCommand(CanExecute = nameof(HasOlderStreamEntries))]
    private Task LoadOlder()
    {
        return _shell.RunBusy("Loading older entries...", async () =>
        {
            if (Rows.Count == 0)
            {
                return;
            }

            var page = await _redis.GetOlderStreamEntries(ConnectionId, DatabaseId, KeyName, Rows[^1].Column1);
            _streamLength = await _redis.GetStreamLength(ConnectionId, DatabaseId, KeyName);

            var start = Rows.Count;

            foreach (var (entry, i) in page.Select((e, i) => (e, i)))
            {
                Rows.Add(StreamRow(start + i, entry.Id, entry.Fields));
            }

            ShowStreamLoaded();

            if (page.Count == 0)
            {
                HasOlderStreamEntries = false;
            }
        });
    }

    private static string FormatTtl(TimeSpan? ttl)
    {
        return ttl is { } t ? ((long)t.TotalSeconds).ToString(CultureInfo.InvariantCulture) : "-1";
    }

    /// <summary>Round-trippable text for a score, so 1.75 is not shown (and saved back) as 2.</summary>
    private static string FormatScore(double score)
    {
        return score.ToString("R", CultureInfo.InvariantCulture);
    }

    [RelayCommand]
    private Task RefreshTtl()
    {
        return _shell.RunBusy("Reading TTL...",
            async () => { TtlText = FormatTtl(await _redis.KeyTimeToLive(ConnectionId, DatabaseId, KeyName)); });
    }

    /// <summary>redis-cli commands that recreate the key; the button says "Copied" for a moment.</summary>
    [RelayCommand]
    private async Task CopyCommand()
    {
        string commands = null;

        if (!await _shell.RunBusy("Building commands...", async () => commands = await _redis.GetKeyAsCommands(ConnectionId, DatabaseId, KeyName)) ||
            commands is null)
        {
            return;
        }

        await _shell.CopyToClipboard(commands);

        CopyCommandText = "Copied";
        await Task.Delay(1500);
        CopyCommandText = "Copy Command";
    }

    #endregion

    #region Editing

    /// <summary>Double-click on the value: it becomes editable, in the Text or JSON view.</summary>
    [RelayCommand]
    private async Task BeginEditValue()
    {
        if (IsReadOnly || IsEditingValue || (Type != RedisType.String && SelectedRow is null) || Type == RedisType.None)
        {
            return;
        }

        if (Type == RedisType.Stream)
        {
            await Dialogs.MessageAsync("Stream entries cannot be changed. Add a new entry instead.");
            return;
        }

        // A string that isn't valid UTF-8 can't go through text and back: saving would replace every
        // invalid byte with U+FFFD and corrupt the value.
        if (Type == RedisType.String && !System.Text.Unicode.Utf8.IsValid(_stringBytes))
        {
            await Dialogs.MessageAsync("This value contains binary data that is not text, so it cannot be edited here. Use the console to change it.");
            return;
        }

        // The other views show a decoding of the value; saving that text would replace the value with its own dump.
        if (SelectedViewMode is not (ViewText or ViewJson))
        {
            await Dialogs.MessageAsync("Switch the view to Text or JSON to edit the value.");
            return;
        }

        _detailKeyBeforeEdit = DetailKey;
        IsEditingValue = true;
    }

    /// <summary>Double-click on the hash field or the score: it becomes editable.</summary>
    [RelayCommand]
    private void BeginEditKey()
    {
        if (IsReadOnly || IsEditingKey || SelectedRow is null || Type is not (RedisType.Hash or RedisType.SortedSet))
        {
            return;
        }

        _detailKeyBeforeEdit ??= DetailKey;
        IsEditingKey = true;
    }

    [RelayCommand(CanExecute = nameof(IsEditing))]
    private void CancelEdit()
    {
        IsEditingValue = false;
        IsEditingKey = false;
        _detailKeyBeforeEdit = null;

        if (Type == RedisType.String)
        {
            DetailKey = null;
            SetDetail(_stringValue);
        }
        else
        {
            ShowRow(SelectedRow);
        }
    }

    /// <summary>
    /// Writes the edited value, and only then leaves edit mode, so a save that fails cannot hide
    /// behind an editor that was already reset.
    /// </summary>
    [RelayCommand(CanExecute = nameof(IsEditing))]
    private async Task Save()
    {
        if (IsReadOnly)
        {
            return;
        }

        string value;

        try
        {
            value = await TryGetValueOnSave();
        }
        catch (JsonException ex)
        {
            await Dialogs.MessageAsync($"The value is not valid JSON: {ex.Message}", MessageBoxKind.Error);
            return;
        }

        if (value is null)
        {
            return;
        }

        var saved = false;

        await _shell.RunBusy($"Saving {KeyName}...", async () =>
        {
            saved = Type switch
            {
                RedisType.String => await SaveString(value),
                RedisType.Hash => await SaveHashField(value),
                RedisType.SortedSet => await SaveSortedSetMember(value),
                RedisType.Set => await SaveSetMember(value),
                RedisType.List => await SaveListElement(value),
                _ => false
            };
        }, reportErrors: true);

        if (!saved)
        {
            return;
        }

        IsEditingValue = false;
        IsEditingKey = false;
        _detailKeyBeforeEdit = null;

        if (Type == RedisType.String)
        {
            SetDetail(_stringValue);
        }
        else
        {
            ShowRow(SelectedRow);
        }
    }

    /// <summary>
    /// The editor text back as the value to store. Text: as is. JSON: an edit that leaves the JSON
    /// equivalent keeps the stored value untouched; otherwise a compact value is saved compact again.
    /// Null when the value is not to be saved (the user was told why).
    /// </summary>
    private async Task<string> TryGetValueOnSave()
    {
        var original = CurrentValue ?? "";
        var edited = DetailValue ?? "";

        if (!IsEditingValue)
        {
            return original;
        }

        switch (SelectedViewMode)
        {
            case ViewText:
                return edited;

            case ViewJson:
                var editedJson = JsonNode.Parse(edited);
                var originalJson = ParseJson(original);

                if (originalJson is not null && JsonNode.DeepEquals(originalJson, editedJson))
                {
                    return original;
                }

                return original.Contains('\n') ? edited : editedJson?.ToJsonString(CompactJson) ?? edited;

            default:
                await Dialogs.MessageAsync("Switch the view to Text or JSON to edit the value.", MessageBoxKind.Error);
                return null;
        }
    }

    private async Task<bool> SaveString(string value)
    {
        if (value == _stringValue)
        {
            return true;
        }

        // The key keeps whatever expiry it has now.
        if (!await _redis.UpdateStringValue(ConnectionId, DatabaseId, KeyName, value))
        {
            await Dialogs.MessageAsync("The value was not saved because the key no longer exists (it may have expired).", MessageBoxKind.Error);
            return false;
        }

        _stringValue = value;
        _stringBytes = Encoding.UTF8.GetBytes(value);
        TtlText = FormatTtl(await _redis.KeyTimeToLive(ConnectionId, DatabaseId, KeyName));

        return true;
    }

    private async Task<bool> SaveHashField(string value)
    {
        var row = SelectedRow;
        var field = DetailKey ?? "";

        if (row.Column1 == field && row.Column2 == value)
        {
            return true;
        }

        if (row.Column1 != field)
        {
            // One transaction, refused when the new name is taken: never overwrite another field.
            if (!await _redis.RenameHashField(ConnectionId, DatabaseId, KeyName, row.Column1, field, value))
            {
                await Dialogs.MessageAsync($"The hash already has a field named \"{field}\". Choose another name.", MessageBoxKind.Error);
                return false;
            }
        }
        else
        {
            await _redis.SetHashValue(ConnectionId, DatabaseId, KeyName, field, value);
        }

        ReplaceSelected(row with { Column1 = field, Column2 = value, Bytes = Encoding.UTF8.GetBytes(value) });
        return true;
    }

    private async Task<bool> SaveSortedSetMember(string value)
    {
        var row = SelectedRow;
        double score;

        // An untouched score keeps the stored double rather than one that went through text and back.
        if (DetailKey == FormatScore(row.Score))
        {
            score = row.Score;
        }
        else if (!double.TryParse(DetailKey, NumberStyles.Float, CultureInfo.InvariantCulture, out score) &&
                 !double.TryParse(DetailKey, out score))
        {
            await Dialogs.MessageAsync("The score has to be a number!", MessageBoxKind.Error);
            return false;
        }

        if (row.Score.Equals(score) && row.Column2 == value)
        {
            return true;
        }

        if (row.Column2 != value)
        {
            // One transaction, refused when the new member already exists: never merge into another one.
            if (!await _redis.RenameSortedSetMember(ConnectionId, DatabaseId, KeyName, row.Column2, value, score))
            {
                await Dialogs.MessageAsync("The sorted set already has that member. Choose another value.", MessageBoxKind.Error);
                return false;
            }
        }
        else
        {
            await _redis.AddSortedSetValue(ConnectionId, DatabaseId, KeyName, value, score);
        }

        ReplaceSelected(row with { Column1 = FormatScore(score), Column2 = value, Score = score, Bytes = Encoding.UTF8.GetBytes(value) });
        return true;
    }

    private async Task<bool> SaveSetMember(string value)
    {
        var row = SelectedRow;

        if (row.Column2 == value)
        {
            return true;
        }

        // One transaction, refused when the new member already exists: the old one would just vanish.
        if (!await _redis.RenameSetMember(ConnectionId, DatabaseId, KeyName, row.Column2, value))
        {
            await Dialogs.MessageAsync("The set already has that member. Choose another value.", MessageBoxKind.Error);
            return false;
        }

        ReplaceSelected(row with { Column2 = value, Bytes = Encoding.UTF8.GetBytes(value) });
        return true;
    }

    private async Task<bool> SaveListElement(string value)
    {
        var row = SelectedRow;

        if (row.Column2 == value)
        {
            return true;
        }

        if (!await _redis.SetListValue(ConnectionId, DatabaseId, KeyName, row.Index, row.Column2, value))
        {
            await Dialogs.MessageAsync("The list has changed since it was loaded, so the value was not saved. Refresh the key and try again.", MessageBoxKind.Error);
            return false;
        }

        ReplaceSelected(row with { Column2 = value, Bytes = Encoding.UTF8.GetBytes(value) });
        return true;
    }

    /// <summary>Puts the saved element in place of the selected row, keeping it selected.</summary>
    private void ReplaceSelected(ValueRow updated)
    {
        var index = SelectedRow is { } row ? Rows.IndexOf(row) : -1;

        if (index < 0)
        {
            return;
        }

        IsEditingValue = false;
        IsEditingKey = false;

        Rows[index] = updated;
        SelectedRow = updated;
    }

    private bool CanAddRow()
    {
        return CanWrite && Type is RedisType.List or RedisType.Set or RedisType.SortedSet or RedisType.Hash
            or RedisType.Stream;
    }

    [RelayCommand(CanExecute = nameof(CanAddRow))]
    private async Task AddRow()
    {
        if (await Dialogs.ShowAsync(new AddRowDialogViewModel(ConnectionId, DatabaseId, KeyName, Type)))
        {
            await Reload();
        }
    }

    private bool CanDeleteRow()
    {
        return CanWrite && IsCollection && SelectedRow is not null;
    }

    [RelayCommand(CanExecute = nameof(CanDeleteRow))]
    private Task DeleteRow()
    {
        return _shell.RunBusy("Deleting...", async () =>
        {
            if (SelectedRow is not { } row)
            {
                return;
            }

            switch (Type)
            {
                case RedisType.Hash:
                    await _redis.RemoveHashValue(ConnectionId, DatabaseId, KeyName, row.Column1);
                    break;
                case RedisType.SortedSet:
                    await _redis.RemoveSortedSetValue(ConnectionId, DatabaseId, KeyName, row.Column2);
                    break;
                case RedisType.Set:
                    await _redis.RemoveSetValue(ConnectionId, DatabaseId, KeyName, row.Column2);
                    break;
                case RedisType.List:
                    if (!await _redis.RemoveListValue(ConnectionId, DatabaseId, KeyName, row.Index, row.Column2))
                    {
                        await Dialogs.MessageAsync(
                            "The list has changed since it was loaded, so nothing was removed. Refresh the key and try again.",
                            MessageBoxKind.Error);
                    }

                    // Removing shifts every later element down by one, so reload rather than keep stale indexes.
                    await Reload();
                    return;
                case RedisType.Stream:
                    await _redis.DeleteStreamEntry(ConnectionId, DatabaseId, KeyName, row.Column1);
                    _streamLength = Math.Max(0, _streamLength - 1);
                    break;
                default:
                    return;
            }

            var index = Rows.IndexOf(row);
            Rows.Remove(row);
            SelectedRow = Rows.Count == 0 ? null : Rows[Math.Min(index, Rows.Count - 1)];

            if (SelectedRow is null)
            {
                ShowRow(null);
            }

            if (Type == RedisType.Stream)
            {
                ShowStreamLoaded();
            }
        }, reportErrors: true);
    }

    #endregion

    #region Streams

    [RelayCommand]
    private async Task StreamGroups()
    {
        StreamInfoModel info = null;

        if (await _shell.RunBusy("Reading the stream's groups...", async () => info = await _redis.GetStreamInfo(ConnectionId, DatabaseId, KeyName), reportErrors: true) &&
            info is not null)
        {
            await Dialogs.ShowAsync(new StreamGroupsDialogViewModel(_redis, Dialogs, ConnectionId, DatabaseId, KeyName, info));
        }
    }

    [RelayCommand]
    private async Task TrimStream()
    {
        if (IsReadOnly)
        {
            return;
        }

        StreamInfoModel info = null;

        if (!await _shell.RunBusy("Reading the stream...", async () => info = await _redis.GetStreamInfo(ConnectionId, DatabaseId, KeyName), reportErrors: true) ||
            info is null ||
            await Dialogs.ShowAsync(new StreamTrimDialogViewModel(KeyName, info.Length, info.FirstEntryId, info.LastEntryId, Dialogs)) is not { } options)
        {
            return;
        }

        long removed = 0;

        if (!await _shell.RunBusy("Trimming...", async () =>
                removed = await _redis.TrimStream(ConnectionId, DatabaseId, KeyName, options.MaxLength, options.MinId, options.Approximate), reportErrors: true))
        {
            return;
        }

        await Dialogs.MessageAsync(removed == 0
            ? "Nothing was removed." + (options.Approximate ? " An approximate trim only removes whole internal nodes; try an exact one." : "")
            : $"{removed:N0} {(removed == 1 ? "entry was" : "entries were")} removed.");

        await Reload();
    }

    #endregion
}
