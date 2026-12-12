using RemlexonStudio.App.ViewModels.Dialogs;

namespace RemlexonStudio.App.Services;

/// <summary>
/// Everything a view model needs from windows: dialogs, message boxes, file pickers, the clipboard.
/// View models never create windows themselves.
/// </summary>
public interface IDialogService
{
    /// <summary>Shows the dialog registered for the view model's type; true when closed with OK.</summary>
    Task<bool> ShowAsync(DialogViewModel viewModel);

    /// <summary>Shows the dialog; its <see cref="DialogViewModel{TResult}.Result"/> after OK, else default.</summary>
    Task<TResult> ShowAsync<TResult>(DialogViewModel<TResult> viewModel);

    /// <summary>
    /// A message box (error, warning, info or question). <paramref name="defaultButton"/> is
    /// the index of the default button; questions default to the second (No), the safe answer.
    /// </summary>
    Task<MessageBoxResult> MessageAsync(string text, MessageBoxKind kind = MessageBoxKind.Info,
        MessageBoxButtons buttons = MessageBoxButtons.Ok, int? defaultButton = null);

    /// <summary>Local paths of the chosen files; empty when canceled. Filters as ("CSV files", ["*.csv"]).</summary>
    Task<IReadOnlyList<string>> OpenFilesAsync(string title, bool allowMultiple = false,
        params (string Name, string[] Patterns)[] filters);

    /// <summary>Local path to save to, or null when canceled.</summary>
    Task<string> SaveFileAsync(string title, string suggestedName = null, string defaultExtension = null,
        params (string Name, string[] Patterns)[] filters);

    /// <summary>Local folder path, or null when canceled.</summary>
    Task<string> PickFolderAsync(string title);

    Task SetClipboardTextAsync(string text);
}
