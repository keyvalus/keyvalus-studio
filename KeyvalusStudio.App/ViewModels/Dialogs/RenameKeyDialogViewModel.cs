using CommunityToolkit.Mvvm.ComponentModel;
using KeyvalusStudio.Core.Redis;

namespace KeyvalusStudio.App.ViewModels.Dialogs;

/// <summary>Rename Key. <see cref="DialogViewModel{TResult}.Result"/> is the new name.</summary>
/// <remarks>RENAMENX: an existing key of the new name is never overwritten.</remarks>
public sealed partial class RenameKeyDialogViewModel : DialogViewModel<string>
{
    private readonly string _connectionId;
    private readonly int _databaseId;
    private readonly string _oldName;

    [ObservableProperty] private string _keyName;

    public RenameKeyDialogViewModel(string connectionId, int databaseId, string keyName)
    {
        _connectionId = connectionId;
        _databaseId = databaseId;
        _oldName = keyName;
        _keyName = keyName;

        Title = "Rename Key";
        ConnectionName = RedisCommunicator.Instance.GetConnection(connectionId).Name;
        DatabaseName = $"db{databaseId}";
    }

    protected override async Task<bool> OnConfirmAsync()
    {
        if (string.IsNullOrEmpty(KeyName))
        {
            Error = "Field is Required!";
            return false;
        }

        if (KeyName == _oldName)
        {
            // Nothing to do: closes like Cancel.
            Close(false);
            return false;
        }

        if (!await RedisCommunicator.Instance.RenameKey(_connectionId, _databaseId, _oldName, KeyName))
        {
            Error = $"A key named \"{KeyName}\" already exists.";
            return false;
        }

        Result = KeyName;
        return true;
    }
}
