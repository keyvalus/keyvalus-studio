using KeyvalusStudio.App.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace KeyvalusStudio.App.ViewModels.Dialogs;

/// <summary>Trim Stream: keep the newest N entries (MAXLEN) or drop those older than an ID (MINID).</summary>
public sealed partial class StreamTrimDialogViewModel : DialogViewModel<StreamTrimOptions>
{
    private readonly IDialogService _dialogs;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ByMinId))]
    private bool _byMaxLength = true;

    [ObservableProperty] private decimal? _maxLength;
    [ObservableProperty] private string _minId;
    [ObservableProperty] private bool _approximate = true;

    public string Info { get; }

    public bool ByMinId
    {
        get => !ByMaxLength;
        set => ByMaxLength = !value;
    }

    public StreamTrimDialogViewModel(string keyName, long length, string firstId, string lastId, IDialogService dialogs)
    {
        _dialogs = dialogs;

        Title = $"Trim Stream - {keyName}";
        OkText = "Trim";
        Info = $"The stream has {length:N0} entries, from {firstId ?? "-"} to {lastId ?? "-"}.";

        _maxLength = Math.Max(0, Math.Min(length, 1000));
        _minId = firstId ?? "";
    }

    protected override async Task<bool> OnConfirmAsync()
    {
        StreamTrimOptions options;

        if (ByMaxLength)
        {
            if (MaxLength is not { } max || max < 0 || max != decimal.Truncate(max))
            {
                Error = "The number of entries to keep has to be a whole number, 0 or more.";
                return false;
            }

            options = new StreamTrimOptions((long)max, null, Approximate);
        }
        else
        {
            var id = MinId.Trim();

            if (!StreamIds.IsValid(id))
            {
                Error = "Enter an entry ID such as 1763460000000-0, or just the milliseconds part.";
                return false;
            }

            options = new StreamTrimOptions(null, id, Approximate);
        }

        var what = options.MaxLength is { } n
            ? $"keep only the newest {n:N0} entries"
            : $"remove every entry older than {options.MinId}";

        if (await _dialogs.MessageAsync(
                $"This will {what}{(Approximate ? " (approximately)" : "")}. Removed entries cannot be recovered.{Environment.NewLine}{Environment.NewLine}Trim the stream?",
                MessageBoxKind.Question, MessageBoxButtons.YesNo) != MessageBoxResult.Yes)
        {
            return false;
        }

        Result = options;
        return true;
    }
}
