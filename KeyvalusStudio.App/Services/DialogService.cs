using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using KeyvalusStudio.App.Controls;
using KeyvalusStudio.App.ViewModels.Dialogs;

namespace KeyvalusStudio.App.Services;

/// <summary>
/// <see cref="IDialogService"/> for the desktop. Dialogs are modal to the window on top: the main
/// window, or the dialog that opened them (a dialog may open another, as Options' color picker).
/// </summary>
/// <remarks>Each dialog view model type is mapped to its window once, in <see cref="App"/>, with <see cref="Register{TViewModel,TWindow}"/>.</remarks>
public sealed class DialogService(Window mainWindow) : IDialogService
{
    private static readonly Dictionary<Type, Func<DialogWindow>> Windows = [];

    private readonly Stack<Window> _open = new();

    private Window Owner => _open.Count > 0 ? _open.Peek() : mainWindow;

    public static void Register<TViewModel, TWindow>()
        where TViewModel : DialogViewModel
        where TWindow : DialogWindow, new()
    {
        Windows[typeof(TViewModel)] = () => new TWindow();
    }

    public async Task<bool> ShowAsync(DialogViewModel viewModel)
    {
        if (!Windows.TryGetValue(viewModel.GetType(), out var create))
        {
            throw new InvalidOperationException($"No dialog window is registered for {viewModel.GetType().Name}.");
        }

        var window = create();
        window.DataContext = viewModel;

        var owner = Owner;
        window.PrepareShow(owner);
        _open.Push(window);

        try
        {
            await window.ShowDialog(owner);
        }
        finally
        {
            _open.Pop();
        }

        return viewModel.DialogResult;
    }

    public async Task<TResult> ShowAsync<TResult>(DialogViewModel<TResult> viewModel)
    {
        return await ShowAsync((DialogViewModel)viewModel) ? viewModel.Result : default;
    }

    public async Task<MessageBoxResult> MessageAsync(string text, MessageBoxKind kind = MessageBoxKind.Info,
        MessageBoxButtons buttons = MessageBoxButtons.Ok, int? defaultButton = null)
    {
        var viewModel = new MessageBoxViewModel(text, kind, buttons, defaultButton ?? (kind == MessageBoxKind.Question ? 1 : 0));

        await ShowAsync(viewModel);

        return viewModel.Result;
    }

    public async Task<IReadOnlyList<string>> OpenFilesAsync(string title, bool allowMultiple = false,
        params (string Name, string[] Patterns)[] filters)
    {
        var files = await Owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = allowMultiple,
            FileTypeFilter = ToFileTypes(filters)
        });

        return files.Select(f => f.TryGetLocalPath()).Where(p=>p is not null).ToList();
    }

    public async Task<string> SaveFileAsync(string title, string suggestedName = null, string defaultExtension = null,
        params (string Name, string[] Patterns)[] filters)
    {
        var file = await Owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggestedName,
            DefaultExtension = defaultExtension,
            FileTypeChoices = ToFileTypes(filters)
        });

        return file?.TryGetLocalPath();
    }

    public async Task<string> PickFolderAsync(string title)
    {
        var folders = await Owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title });

        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }

    public async Task SetClipboardTextAsync(string text)
    {
        if (Owner.Clipboard is { } clipboard)
        {
            await clipboard.SetTextAsync(text);
        }
    }

    private static List<FilePickerFileType> ToFileTypes((string Name, string[] Patterns)[] filters)
    {
        return filters.Length == 0
            ? null 
            : filters.Select(f => new FilePickerFileType(f.Name) { Patterns = f.Patterns }).ToList();
    }
}
