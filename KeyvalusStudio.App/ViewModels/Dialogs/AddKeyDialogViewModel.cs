using CommunityToolkit.Mvvm.ComponentModel;
using KeyvalusStudio.Core.Redis;
using StackExchange.Redis;

namespace KeyvalusStudio.App.ViewModels.Dialogs;

/// <summary>
/// New Key: a name, a type, a TTL and the first value. The fields under the type follow
/// it: a value; a score and a member; a field and a value; a first entry ID and its fields.
/// <see cref="DialogViewModel{TResult}.Result"/> is the new key's name.
/// </summary>
public sealed partial class AddKeyDialogViewModel : DialogViewModel<string>
{
    private readonly string _connectionId;
    private readonly int _databaseId;

    [ObservableProperty] private string _keyName;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasScore), nameof(HasField), nameof(IsHash), nameof(IsStream), nameof(FieldLabel), nameof(ValuePrompt))]
    private RedisType _type = RedisType.String;

    [ObservableProperty] private decimal? _ttl = -1;
    [ObservableProperty] private decimal? _score = 0;
    [ObservableProperty] private string _field;
    [ObservableProperty] private string _value;

    /// <param name="databaseId"></param>
    /// <param name="folderPath">Opened on a folder: the name starts with the folder's path.</param>
    /// <param name="connectionId"></param>
    public AddKeyDialogViewModel(string connectionId, int databaseId, string folderPath)
    {
        _connectionId = connectionId;
        _databaseId = databaseId;
        _keyName = folderPath ?? "";

        Title = "New Key";
        ConnectionName = RedisCommunicator.Instance.GetConnection(connectionId).Name;
        DatabaseName = $"db{databaseId}";
    }

    public IReadOnlyList<RedisType> Types { get; } =
        [RedisType.String, RedisType.Set, RedisType.SortedSet, RedisType.List, RedisType.Hash, RedisType.Stream];

    public bool HasScore => Type == RedisType.SortedSet;

    public bool HasField => Type is RedisType.Hash or RedisType.Stream;

    public bool IsHash => Type == RedisType.Hash;

    public bool IsStream => Type == RedisType.Stream;

    public string FieldLabel => IsStream ? "First entry ID:" : "Key:";

    public string ValuePrompt => IsStream ? "{\"field\": \"value\"}   or one \"field value\" pair per line" : "";

    /// <summary>Leftovers of the stream layout must not carry over to another type.</summary>
    partial void OnTypeChanged(RedisType value)
    {
        if (value == RedisType.Stream)
        {
            Field = "*";
        }
        else if (Field == "*")
        {
            Field = "";
        }
    }

    protected override async Task<bool> OnConfirmAsync()
    {
        var name = KeyName;

        if (string.IsNullOrEmpty(name))
        {
            Error = "Enter the key name.";
            return false;
        }

        if (!TryGetTtl(Ttl ?? 0, out var ttl, out var ttlError))
        {
            Error = ttlError;
            return false;
        }

        List<(string Field, string Value)> streamFields = null;

        if (Type == RedisType.Stream && !StreamFields.TryParse(Value ?? "", out streamFields, out var fieldsError))
        {
            Error = fieldsError;
            return false;
        }

        if (Type == RedisType.SortedSet && Score is null)
        {
            Error = "The score has to be a number!";
            return false;
        }

        var redis = RedisCommunicator.Instance;
        var value = Value ?? "";

        var succeeded = Type switch
        {
            RedisType.String => await redis.StringSet(_connectionId, _databaseId, name, value, ttl),
            RedisType.Hash => await redis.HashSet(_connectionId, _databaseId, name, Field ?? "", value, ttl),
            RedisType.SortedSet => await redis.SortedSetAdd(_connectionId, _databaseId, name, value, (double)Score.Value, ttl),
            RedisType.List => await redis.ListRightPush(_connectionId, _databaseId, name, value, ttl),
            RedisType.Set => await redis.SetAdd(_connectionId, _databaseId, name, value, ttl),
            RedisType.Stream => await redis.AddStreamEntry(_connectionId, _databaseId, name, Field ?? "*", streamFields, ttl) is not null,
            _ => false
        };

        // For a collection false only means the member was there already: the key exists either way.
        if (!succeeded && Type == RedisType.String)
        {
            Error = "The key was not saved!";
            return false;
        }

        Result = name;
        return true;
    }
}
