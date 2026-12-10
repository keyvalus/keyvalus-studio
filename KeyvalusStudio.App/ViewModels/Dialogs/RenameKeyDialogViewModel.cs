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

    /// <summary>The cross-slot name the user was warned about; OK with it again renames.</summary>
    private string _confirmedCrossSlot;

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

        // On a cluster a name in another hash slot can't be RENAMEd: the key is copied and the old one deleted,
        // which isn't atomic. Said once; confirming again goes ahead.
        if (_confirmedCrossSlot != KeyName &&
            await Task.Run(() => RedisCommunicator.Instance.IsCrossSlotRename(_connectionId, _oldName, KeyName)))
        {
            _confirmedCrossSlot = KeyName;
            Error = "On this cluster the new name belongs to another node's hash slot, so the key is copied there and " +
                    "the old key deleted (not one atomic rename). Click OK again to go ahead.";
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
