using CommunityToolkit.Mvvm.ComponentModel;
using KeyvalusStudio.App.Services;
using KeyvalusStudio.Core.Configuration;

namespace KeyvalusStudio.App.ViewModels.Dialogs;

/// <summary>
/// Import and Export Settings: export the settings to a .kssettings file,
/// import them from one, or reset them to the defaults. <see cref="SettingsChanged"/> tells the
/// caller to apply them.
/// </summary>
public sealed partial class ImportExportSettingsDialogViewModel : DialogViewModel
{
    private readonly IDialogService _dialogs;
    private bool _done;

    [ObservableProperty] private bool _export = true;
    [ObservableProperty] private bool _import;
    [ObservableProperty] private bool _reset;

    [ObservableProperty] private string _resultText;
    [ObservableProperty] private string _resultPath;

    public bool SettingsChanged { get; private set; }

    public bool HasResult => ResultText is not null;

    public ImportExportSettingsDialogViewModel(IDialogService dialogs)
    {
        _dialogs = dialogs;

        Title = "Import and Export Settings Wizard";
        OkText = "Execute";
    }

    protected override async Task<bool> OnConfirmAsync()
    {
        if (_done)
        {
            return true;
        }

        if (Export)
        {
            var path = await _dialogs.SaveFileAsync("Export Settings", $"Exported-{DateTime.Now:yyyy-MM-dd}.kssettings", "kssettings",
                ("Settings File", ["*.kssettings"]));

            if (path is null)
            {
                return false;
            }

            Config.Export(path);
            ShowResult("Your settings were successfully exported to", path);
        }
        else if (Import)
        {
            var paths = await _dialogs.OpenFilesAsync("Import Settings", false, ("Settings File", ["*.kssettings"]));

            if (paths.Count == 0)
            {
                return false;
            }

            var (success, message) = Config.Import(paths[0]);

            if (!success)
            {
                Error = message;
                return false;
            }

            SettingsChanged = true;
            ShowResult("Your settings were successfully imported from", paths[0]);
        }
        else if (Reset)
        {
            Config.Reset();
            SettingsChanged = true;
            ShowResult("Your settings were successfully reset to default settings.", null);
        }

        return false;
    }

    partial void OnResultTextChanged(string value)
    {
        OnPropertyChanged(nameof(HasResult));
    }

    /// <summary>The result replaces the choices; Execute becomes Close.</summary>
    private void ShowResult(string text, string path)
    {
        ResultText = text;
        ResultPath = path;
        _done = true;
        OkText = "Close";
        ShowCancel = false;
        CancelResult = true;
    }
}
