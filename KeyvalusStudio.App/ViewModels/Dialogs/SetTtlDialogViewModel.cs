using KeyvalusStudio.App.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using KeyvalusStudio.Core.Redis;

namespace KeyvalusStudio.App.ViewModels.Dialogs;

/// <summary>Set TTL for one key, a folder or a database (by pattern). -1 removes the expiry (PERSIST).</summary>
public sealed partial class SetTtlDialogViewModel : BulkKeysDialogViewModel
{
    [ObservableProperty] private decimal? _ttl = -1;

    public SetTtlDialogViewModel(KeysTarget target, IDialogService dialogs) : base(target, dialogs)
    {
        Title = target.Kind == NodeKind.Key ? "Set TTL" : "Set TTL for Keys";
    }

    protected override async Task<bool> OnConfirmAsync()
    {
        if (!CheckPattern())
        {
            return false;
        }

        if (!TryGetTtl(Ttl ?? 0, out var ttl, out var ttlError))
        {
            Error = ttlError;
            return false;
        }

        IsEditable = false;

        try
        {
            if (Target.Kind == NodeKind.Key)
            {
                IsProgressVisible = true;
                StatusText = "Setting...";

                // SetTtl logs the command itself.
                await RedisCommunicator.Instance.SetTtl(Target.ConnectionId, Target.DatabaseId, KeyPattern, ttl);
            }
            else
            {
                var what = ttl is null ? "expiry removed from" : $"set to expire in {ttl.Value:g} on";

                await RunOnPatternAsync(ttl is null ? "PERSIST" : "EXPIRE",
                    (db, key) => db.KeyExpireAsync(key, ttl),
                    (changed, total) => changed == total
                        ? $"OK, {what} {total:N0} keys"
                        : $"OK, {what} {changed:N0} of {total:N0} keys");
            }
        }
        catch
        {
            IsEditable = true;
            throw;
        }

        return Finish();
    }
}
