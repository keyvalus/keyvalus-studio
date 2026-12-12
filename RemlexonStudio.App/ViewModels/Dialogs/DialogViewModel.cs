using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RemlexonStudio.Core.Redis;

namespace RemlexonStudio.App.ViewModels.Dialogs;

/// <summary>
/// Base of every dialog view model. Shown with
/// <see cref="Services.IDialogService"/> in a <see cref="RemlexonStudio.App.Controls.DialogWindow"/> whose
/// <see cref="Controls.DialogLayout"/> binds to the properties here.
/// </summary>
/// <remarks>
/// OK runs <see cref="OnConfirmAsync"/> with the busy indicator on; the dialog closes when it returns
/// true. An exception thrown there is shown as <see cref="Error"/> in the dialog (Core has already
/// logged it to Output), so the user can fix the input and try again. Cancel while busy cancels
/// <see cref="Cancellation"/> instead of closing.
/// </remarks>
public abstract partial class DialogViewModel : ViewModelBase
{
    private CancellationTokenSource _cancellation;

    /// <summary>Window title.</summary>
    [ObservableProperty] private string _title = "Remlexon Studio";

    /// <summary>Shown as "Connection:" at the top; the header is hidden when null.</summary>
    [ObservableProperty] private string _connectionName;

    /// <summary>Shown as "Database:" under the connection; hidden when null.</summary>
    [ObservableProperty] private string _databaseName;

    [ObservableProperty] private string _okText = "OK";
    [ObservableProperty] private string _cancelText = "Cancel";
    [ObservableProperty] private bool _showOk = true;
    [ObservableProperty] private bool _showCancel = true;

    [ObservableProperty] private string _error;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    private bool _isBusy;

    /// <summary>
    /// What Cancel (and Escape, and the close button) returns. A dialog that has finished its work
    /// hides OK, renames Cancel to "Close" and sets this to true, as Set TTL / Delete Keys do.
    /// </summary>
    protected bool CancelResult { get; set; }

    /// <summary>Canceled when the user presses Cancel during <see cref="OnConfirmAsync"/>.</summary>
    protected CancellationToken Cancellation => _cancellation?.Token ?? CancellationToken.None;

    /// <summary>True when the dialog was closed with OK.</summary>
    public bool DialogResult { get; private set; }

    /// <summary>Asks the window to close; the argument is <see cref="DialogResult"/>.</summary>
    public event EventHandler<bool> CloseRequested;

    /// <summary>
    /// Reads a TTL editor: -1 means no expiry (null), a positive whole number is seconds. Anything
    /// else is refused, because EXPIRE with 0 or a negative value deletes the key straight away.
    /// The TTL rules every dialog with a TTL box shares.
    /// </summary>
    public static bool TryGetTtl(decimal value, out TimeSpan? ttl, out string error)
    {
        ttl = null;
        error = null;

        if (value == -1)
        {
            return true;
        }

        if (value <= 0 || value != decimal.Truncate(value))
        {
            error = "TTL has to be -1 (no expiry) or a positive number of seconds.";
            return false;
        }

        if (value > int.MaxValue)
        {
            error = $"TTL can be at most {int.MaxValue} seconds.";
            return false;
        }

        ttl = TimeSpan.FromSeconds((int)value);
        return true;
    }

    /// <summary>Validates and does the dialog's work. Return false (and set <see cref="Error"/>) to stay open.</summary>
    protected virtual Task<bool> OnConfirmAsync()
    {
        return Task.FromResult(true);
    }

    /// <summary>Asked before Cancel stops running work; a bulk operation asks the user first.</summary>
    protected virtual Task<bool> ConfirmCancelWhileBusyAsync()
    {
        return Task.FromResult(true);
    }

    protected void Close(bool result)
    {
        DialogResult = result;
        CloseRequested?.Invoke(this, result);
    }

    private bool CanConfirm()
    {
        return !IsBusy;
    }

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private async Task Confirm()
    {
        Error = null;
        IsBusy = true;
        _cancellation = new CancellationTokenSource();

        try
        {
            if (await OnConfirmAsync())
            {
                Close(true);
            }
        }
        catch (OperationCanceledException)
        {
            // Canceled by the user: stay open, nothing to report.
        }
        catch (Exception ex)
        {
            Error = RedisCommunicator.ErrorText(ex);
        }
        finally
        {
            IsBusy = false;
            _cancellation.Dispose();
            _cancellation = null;
        }
    }

    [RelayCommand]
    private async Task Cancel()
    {
        if (IsBusy)
        {
            if (_cancellation is { IsCancellationRequested: false } cancellation && await ConfirmCancelWhileBusyAsync())
            {
                cancellation.Cancel();
            }

            return;
        }

        Close(CancelResult);
    }
}
