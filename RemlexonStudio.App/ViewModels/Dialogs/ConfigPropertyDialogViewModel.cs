using CommunityToolkit.Mvvm.ComponentModel;
using RemlexonStudio.Core.Models;
using RemlexonStudio.Core.Redis;

namespace RemlexonStudio.App.ViewModels.Dialogs;

/// <summary>Config Property: CONFIG SET of one parameter, opened from Server Info's Configuration page.</summary>
public sealed partial class ConfigPropertyDialogViewModel : DialogViewModel
{
    private readonly ConfigProperty _property;

    [ObservableProperty] private string _value;

    public string Name => _property.Name;

    public ConfigPropertyDialogViewModel(ConfigProperty property)
    {
        _property = property;
        _value = property.Value;

        Title = "Config Property";
        ConnectionName = RedisCommunicator.Instance.GetConnection(property.ConnectionId).Name;
    }

    protected override async Task<bool> OnConfirmAsync()
    {
        // A value the server rejects (bad value, read-only parameter) is shown, not swallowed.
        await RedisCommunicator.Instance.ChangeConfigValue(_property.Name, Value, _property.ConnectionId, _property.Node);

        _property.Value = Value;
        return true;
    }
}
