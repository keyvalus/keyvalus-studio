using CommunityToolkit.Mvvm.ComponentModel;
using RemlexonStudio.Core.Redis;
using StackExchange.Redis;

namespace RemlexonStudio.App.ViewModels.Dialogs;

/// <summary>
/// Add Row: one more element of an open list, set, sorted set, hash or stream. The
/// fields follow the type: a value; a score and a member; a field and a value; an entry ID and its
/// field/value pairs. Used by the key document (phase 3).
/// </summary>
public sealed partial class AddRowDialogViewModel : DialogViewModel
{
    private readonly string _connectionId;
    private readonly int _databaseId;
    private readonly string _keyName;

    [ObservableProperty] private string _field;
    [ObservableProperty] private decimal? _score = 0;
    [ObservableProperty] private string _value;

    public RedisType Type { get; }

    public bool HasScore => Type == RedisType.SortedSet;

    /// <summary>Hash field or stream entry ID.</summary>
    public bool HasField => Type is RedisType.Hash or RedisType.Stream;

    public bool IsHash => Type == RedisType.Hash;

    public bool IsStream => Type == RedisType.Stream;

    public string FieldLabel => IsStream ? "ID:" : "Key:";

    public string ValuePrompt => IsStream ? "{\"field\": \"value\"}   or one \"field value\" pair per line" : "";

    public AddRowDialogViewModel(string connectionId, int databaseId, string keyName, RedisType type)
    {
        _connectionId = connectionId;
        _databaseId = databaseId;
        _keyName = keyName;
        Type = type;

        Title = type == RedisType.Stream ? "Add Stream Entry" : "Add Row";
        ConnectionName = RedisCommunicator.Instance.GetConnection(connectionId).Name;
        DatabaseName = $"db{databaseId}";

        if (type == RedisType.Stream)
        {
            _field = "*";
        }
    }

    protected override async Task<bool> OnConfirmAsync()
    {
        switch (Type)
        {
            case RedisType.Hash when string.IsNullOrEmpty(Field):
                Error = "The key is required.";
                return false;
            case RedisType.SortedSet or RedisType.List or RedisType.Set when string.IsNullOrEmpty(Value):
                Error = "The value is required.";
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

        switch (Type)
        {
            case RedisType.Hash:
                await redis.HashSet(_connectionId, _databaseId, _keyName, Field, Value ?? "");
                break;
            case RedisType.SortedSet:
                await redis.SortedSetAdd(_connectionId, _databaseId, _keyName, Value, (double)Score.Value);
                break;
            case RedisType.List:
                await redis.ListRightPush(_connectionId, _databaseId, _keyName, Value);
                break;
            case RedisType.Set:
                await redis.SetAdd(_connectionId, _databaseId, _keyName, Value);
                break;
            case RedisType.Stream:
                await redis.AddStreamEntry(_connectionId, _databaseId, _keyName, Field ?? "*", streamFields);
                break;
        }

        return true;
    }
}
