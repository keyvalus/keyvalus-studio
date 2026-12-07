using CommunityToolkit.Mvvm.ComponentModel;

namespace KeyvalusStudio.App.ViewModels.Dialogs;

/// <summary>
/// The small input behind the consumer group commands: a new group, a group's
/// new position, or the consumer that pending entries are claimed for. Result is (name, value).
/// </summary>
public sealed partial class StreamGroupEditDialogViewModel : DialogViewModel<(string Name, string Value)>
{
    private readonly Func<string, string, string> _validate;

    [ObservableProperty] private string _name;
    [ObservableProperty] private string _value;

    public string NameLabel { get; }
    public bool IsNameReadOnly { get; }
    public string ValueLabel { get; }
    public IReadOnlyList<string> Suggestions { get; }
    public string Hint { get; }

    private StreamGroupEditDialogViewModel(string title, string nameLabel, string name, bool nameReadOnly,
        string valueLabel, string value, IEnumerable<string> suggestions, string hint, string okText,
        Func<string, string, string> validate)
    {
        Title = title;
        NameLabel = nameLabel;
        _name = name;
        IsNameReadOnly = nameReadOnly;
        ValueLabel = valueLabel;
        _value = value;
        Suggestions = [.. suggestions];
        Hint = hint;
        OkText = okText;
        _validate = validate;
    }

    /// <summary>XGROUP CREATE: the group name and where it starts reading.</summary>
    public static StreamGroupEditDialogViewModel ForNewGroup(string keyName)
    {
        return new StreamGroupEditDialogViewModel(
            $"New Consumer Group - {keyName}", "Group Name:", "", false,
            "Start reading at:", "$", ["$", "0"],
            "$ delivers only entries added from now on; 0 delivers the whole stream; or enter an entry ID to start after it.",
            "Create", (name, id) => string.IsNullOrEmpty(name) ? "Enter a group name." : ValidateId(id));
    }

    /// <summary>XGROUP SETID: where the group's next read continues from.</summary>
    public static StreamGroupEditDialogViewModel ForSetId(string keyName, string group, string lastDeliveredId)
    {
        return new StreamGroupEditDialogViewModel(
            $"Set Group Position - {keyName}", "Group:", group, true,
            "Last delivered ID:", lastDeliveredId, ["$", "0"],
            "The group's next read returns entries after this ID: 0 re-delivers the whole stream, $ skips everything there is now. Pending entries are not changed.",
            "Set", (_, id) => ValidateId(id));
    }

    /// <summary>XCLAIM: the consumer that gets the selected pending entries.</summary>
    public static StreamGroupEditDialogViewModel ForClaim(string keyName, string group, int count, IEnumerable<string> consumers)
    {
        return new StreamGroupEditDialogViewModel(
            $"Claim Pending Entries - {keyName}", "Group:", group, true,
            "Give to consumer:", "", consumers,
            $"The {count:N0} selected entries are delivered to this consumer, whatever their idle time; a new name creates the consumer.",
            "Claim", (_, consumer) => string.IsNullOrEmpty(consumer) ? "Choose or enter a consumer." : null);
    }

    protected override Task<bool> OnConfirmAsync()
    {
        var name = (Name ?? "").Trim();
        var value = (Value ?? "").Trim();

        if (_validate(name, value) is { } error)
        {
            Error = error;
            return Task.FromResult(false);
        }

        Result = (name, value);
        return Task.FromResult(true);
    }

    private static string ValidateId(string id)
    {
        return id is "$" or "0" || StreamIds.IsValid(id) ? null : "Enter $, 0 or an entry ID such as 1763460000000-0.";
    }
}
