using KeyvalusStudio.App.Services;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Velopack;

namespace KeyvalusStudio.App.ViewModels.Dialogs;

/// <summary>
/// New Version Available: Download fetches the release (Velopack checks its SHA-256), then offers
/// to restart into it. OK means the update is set to install once the app has closed, so the app
/// should close (and save its settings) now.
/// </summary>
public sealed partial class UpdaterDialogViewModel : DialogViewModel
{
    private readonly UpdateInfo _info;
    private readonly IDialogService _dialogs;

    [ObservableProperty] private bool _isDownloading;
    [ObservableProperty] private string _progressText = "Starting download...";
    [ObservableProperty] private double _progress;

    public string CurrentVersion => UpdateChecker.CurrentVersion;

    public string NewVersion => _info.TargetFullRelease.Version.ToString();

    public UpdaterDialogViewModel(UpdateInfo info, IDialogService dialogs)
    {
        _info = info;
        _dialogs = dialogs;

        Title = "Remlexon Studio Update";
        OkText = "Download";
        CancelText = "Skip";
    }

    protected override async Task<bool> ConfirmCancelWhileBusyAsync()
    {
        return await _dialogs.MessageAsync("Download is in process, are you sure you want cancel?",
            MessageBoxKind.Question, MessageBoxButtons.YesNo) == MessageBoxResult.Yes;
    }

    protected override async Task<bool> OnConfirmAsync()
    {
        IsDownloading = true;
        CancelText = "Cancel";
        ProgressText = $"Downloading version {NewVersion} ({_info.TargetFullRelease.Size / 1024d / 1024:#0.##} MB)...";

        try
        {
            await UpdateChecker.Manager.DownloadUpdatesAsync(_info, percent => Dispatcher.UIThread.Post(() => Progress = percent), Cancellation);
        }
        catch
        {
            IsDownloading = false;
            CancelText = "Skip";
            throw;
        }

        if (await _dialogs.MessageAsync("Download completed! Restart Remlexon Studio now to install the update?", MessageBoxKind.Question, MessageBoxButtons.YesNo) != MessageBoxResult.Yes)
        {
            // Velopack installs a downloaded update the next time the app starts.
            await _dialogs.MessageAsync("The update will be installed the next time Remlexon Studio starts.");
            Close(false);
            return false;
        }

        // Waits for this process to exit (the caller closes the window, which saves the settings),
        // then installs the update and starts the new version.
        UpdateChecker.Manager.WaitExitThenApplyUpdates(_info.TargetFullRelease, silent: false, restart: true);
        return true;
    }
}
