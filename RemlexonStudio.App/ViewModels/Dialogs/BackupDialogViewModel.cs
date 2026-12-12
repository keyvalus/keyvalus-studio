using RemlexonStudio.App.Services;
using RemlexonStudio.Core.Configuration;
using RemlexonStudio.Core.Redis;
using StackExchange.Redis;

namespace RemlexonStudio.App.ViewModels.Dialogs;

/// <summary>
/// Backup Server: BGSAVE, then waits until LASTSAVE moves on, or INFO persistence says
/// the save failed. Cancel stops the wait; the save itself keeps running on the server.
/// </summary>
public sealed class BackupDialogViewModel : DialogViewModel
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);

    private readonly string _connectionId;
    private readonly IDialogService _dialogs;

    public BackupDialogViewModel(string connectionId, IDialogService dialogs)
    {
        _connectionId = connectionId;
        _dialogs = dialogs;

        Title = "Backup Server";
        OkText = "Backup";
        ConnectionName = RedisCommunicator.Instance.GetConnection(connectionId).Name;
    }

    protected override async Task<bool> OnConfirmAsync()
    {
        // A cluster saves on every primary; each has to finish.
        var saves = await RedisCommunicator.Instance.Save(_connectionId, SaveType.BackgroundSave);

        foreach (var (server, lastSave) in saves)
        {
            if (!await WaitForBackgroundSave(server, lastSave, Cancellation))
            {
                Error = saves.Count > 1
                    ? $"The background save failed on {ConnectionModel.NodeName(server.EndPoint)}. Check that node's Redis log for the reason (for example disk space or permissions)."
                    : "The background save failed on the server. Check the Redis log for the reason (for example disk space or permissions).";
                return false;
            }
        }

        await _dialogs.MessageAsync("Backup finished successfully!");
        return true;
    }

    /// <returns>True when LASTSAVE moved past <paramref name="lastSave"/>, false when the save failed.</returns>
    private static async Task<bool> WaitForBackgroundSave(IServer server, DateTime lastSave, CancellationToken ct)
    {
        while (true)
        {
            await Task.Delay(PollInterval, ct);

            if (await server.LastSaveAsync() > lastSave)
            {
                return true;
            }

            var persistence = (await server.InfoAsync("persistence"))
                .SelectMany(g => g)
                .ToDictionary(kv => kv.Key, kv => kv.Value);

            var inProgress = persistence.TryGetValue("rdb_bgsave_in_progress", out var progress) && progress == "1";
            var lastFailed = persistence.TryGetValue("rdb_last_bgsave_status", out var status) && status == "err";

            if (!inProgress && lastFailed)
            {
                return false;
            }
        }
    }
}
