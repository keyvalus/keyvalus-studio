using KeyvalusStudio.App.Services;
using KeyvalusStudio.Core.Configuration;

namespace KeyvalusStudio.App.ViewModels.Dialogs;

/// <summary>Delete Keys of a folder or a database, by pattern.</summary>
public sealed class DeleteKeysDialogViewModel : BulkKeysDialogViewModel
{
    public DeleteKeysDialogViewModel(KeysTarget target, IDialogService dialogs) : base(target, dialogs)
    {
        Title = "Delete Keys";
    }

    protected override async Task<bool> OnConfirmAsync()
    {
        if (!CheckPattern())
        {
            return false;
        }

        IsEditable = false;

        try
        {
            await RunOnPatternAsync("DEL",
                (db, key) => db.KeyDeleteAsync(key),
                (deleted, total) => deleted == total
                    ? $"OK, {deleted:N0} keys deleted"
                    : $"OK, {deleted:N0} of {total:N0} keys deleted (the rest had already gone)",
                // Options > General > Delete keys page size: how many keys go per batch
                batchSize: Config.Settings?.General.DeleteKeysPageSize ?? DefaultBatchSize);
        }
        catch
        {
            IsEditable = true;
            throw;
        }

        return Finish();
    }
}
