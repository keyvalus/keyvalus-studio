using CommunityToolkit.Mvvm.Input;
using RemlexonStudio.App.Services;

namespace RemlexonStudio.App.ViewModels.Dialogs;

/// <summary>
/// The app's message box: icon, text, buttons on the right.
/// Escape and the window's close button give Cancel when there is one, else No, else OK.
/// </summary>
public sealed partial class MessageBoxViewModel : DialogViewModel<MessageBoxResult>
{
    public string Text { get; }

    public MessageBoxKind Kind { get; }

    public IReadOnlyList<MessageBoxButton> Buttons { get; }

    public bool IsError => Kind == MessageBoxKind.Error;

    public bool IsWarning => Kind == MessageBoxKind.Warning;

    public bool IsInfo => Kind == MessageBoxKind.Info;

    public bool IsQuestion => Kind == MessageBoxKind.Question;

    /// <summary>The character drawn in the round icon. ✕ is Windows' (Segoe UI Symbol); Inter has only ×.</summary>
    public string Glyph => Kind switch
    {
        MessageBoxKind.Error => OperatingSystem.IsWindows() ? "✕" : "×",
        MessageBoxKind.Warning => "!",
        MessageBoxKind.Question => "?",
        _ => "i"
    };

    public MessageBoxViewModel(string text, MessageBoxKind kind, MessageBoxButtons buttons, int defaultButton)
    {
        Text = text;
        Kind = kind;

        var results = buttons switch
        {
            MessageBoxButtons.OkCancel => new[] { MessageBoxResult.Ok, MessageBoxResult.Cancel },
            MessageBoxButtons.YesNo => new[] { MessageBoxResult.Yes, MessageBoxResult.No },
            MessageBoxButtons.YesNoCancel => new[] { MessageBoxResult.Yes, MessageBoxResult.No, MessageBoxResult.Cancel },
            _ => new[] { MessageBoxResult.Ok }
        };

        defaultButton = Math.Clamp(defaultButton, 0, results.Length - 1);

        Buttons =
        [
            .. results.Select((r, i) =>
                new MessageBoxButton(r == MessageBoxResult.Ok ? "OK" : r.ToString(), r, i == defaultButton))
        ];

        // What Escape / the close button mean.
        Result = results.Contains(MessageBoxResult.Cancel) ? MessageBoxResult.Cancel
            : results.Contains(MessageBoxResult.No) ? MessageBoxResult.No
            : MessageBoxResult.Ok;
    }

    [RelayCommand]
    private void Choose(MessageBoxResult result)
    {
        Result = result;
        Close(result is MessageBoxResult.Ok or MessageBoxResult.Yes);
    }
}
