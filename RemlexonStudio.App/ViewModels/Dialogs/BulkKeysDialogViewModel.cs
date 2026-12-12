using RemlexonStudio.App.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using RemlexonStudio.Core.Configuration;
using RemlexonStudio.Core.ImportExport;
using RemlexonStudio.Core.Redis;
using StackExchange.Redis;

namespace RemlexonStudio.App.ViewModels.Dialogs;

/// <summary>
/// Shared part of Set TTL and Delete Keys: a key pattern (fixed for a folder, editable for a
/// database), a progress bar while the keys are worked through, one summary line in Output
/// (<see cref="BulkOperationLog"/>), and "Finished successfully" with a Close button at the end.
/// </summary>
public abstract partial class BulkKeysDialogViewModel : DialogViewModel
{
    private readonly IDialogService _dialogs;

    [ObservableProperty] private string _keyPattern;
    [ObservableProperty] private string _patternLabel = "Key Pattern:";
    [ObservableProperty] private bool _isPatternReadOnly;

    [ObservableProperty] private bool _isProgressVisible;
    [ObservableProperty] private double _progressMaximum = 1;
    [ObservableProperty] private double _progressValue;
    [ObservableProperty] private string _statusText;

    /// <summary>True while the dialog's fields can still be changed (before OK).</summary>
    [ObservableProperty] private bool _isEditable = true;

    /// <summary>How many single-key commands (EXPIRE, MOVE) are sent at once.</summary>
    protected const int DefaultBatchSize = 1000;

    public KeysTarget Target { get; }

    protected BulkKeysDialogViewModel(KeysTarget target, IDialogService dialogs)
    {
        Target = target;
        _dialogs = dialogs;

        var connection = RedisCommunicator.Instance.GetConnection(target.ConnectionId);

        ConnectionName = connection.Name;
        DatabaseName = $"db{target.DatabaseId}";

        switch (target.Kind)
        {
            case NodeKind.Folder:
                _keyPattern = RedisPattern.ForFolder(target.FolderPath ?? "", connection.NamespaceSeparator);
                IsPatternReadOnly = true;
                break;
            case NodeKind.Key:
                _keyPattern = target.KeyName ?? "";
                PatternLabel = "Key Name:";
                IsPatternReadOnly = true;
                break;
            default:
                _keyPattern = target.FilterPattern ?? connection.FilterPattern ?? "";
                break;
        }
    }

    protected override Task<bool> ConfirmCancelWhileBusyAsync()
    {
        return AskAsync("Process is running! Do you want to stop it?");
    }

    /// <summary>
    /// Finds the keys of <see cref="KeyPattern"/> and runs <paramref name="perKey"/> on each, with the
    /// progress bar and the Output summary. <paramref name="summary"/> gets (changed, total).
    /// </summary>
    /// <remarks>
    /// Keys go in batches of <paramref name="batchSize"/>: a batch's commands are all sent before any reply
    /// is awaited, so StackExchange.Redis pipelines them and a batch costs about one round trip instead of
    /// one per key. Unlike a Lua script, the server is never blocked for the whole run. Stop takes effect
    /// between batches, so the count it reports is exact. A batch size of 1 runs the keys one by one, for
    /// commands that must not overlap (MIGRATE).
    /// </remarks>
    /// <param name="summary"></param>
    /// <param name="logTarget">The Output line's target; the pattern when null.</param>
    /// <param name="sourceWritable">False for a copy out of the source, which a read-only connection allows.</param>
    /// <param name="command"></param>
    /// <param name="perKey"></param>
    /// <param name="batchSize">Keys sent at once.</param>
    protected async Task RunOnPatternAsync(string command, Func<IDatabase, RedisKey, Task<bool>> perKey, Func<int, int, string> summary,
        string logTarget = null, bool sourceWritable = true, int batchSize = DefaultBatchSize)
    {
        var log = new BulkOperationLog(Target.ConnectionId, Target.DatabaseId, command, logTarget ?? KeyPattern);

        try
        {
            if (sourceWritable)
            {
                RedisCommunicator.Instance.EnsureWritable(Target.ConnectionId, command, Target.DatabaseId, KeyPattern);
            }

            StatusText = "Finding keys...";
            IsProgressVisible = true;

            var keys = await RedisCommunicator.Instance.FindKeys(Target.ConnectionId, Target.DatabaseId, KeyPattern, Cancellation);

            log.Start(keys.Count);
            ProgressMaximum = Math.Max(1, keys.Count);
            ProgressValue = 0;
            StatusText = $"0 of {keys.Count:N0} keys";

            var db = RedisCommunicator.Instance.GetDatabase(Target.ConnectionId, Target.DatabaseId);
            var changed = 0;

            foreach (var batch in keys.Chunk(Math.Max(1, batchSize)))
            {
                Cancellation.ThrowIfCancellationRequested();

                var tasks = batch.Select(key => perKey(db, key)).ToList();

                try
                {
                    // Replies come back in order, so the progress bar moves as they arrive
                    foreach (var task in tasks)
                    {
                        if (await task)
                        {
                            changed++;
                        }

                        log.Step();
                        ProgressValue++;

                        if (log.Done % 100 == 0)
                        {
                            StatusText = $"{log.Done:N0} of {keys.Count:N0} keys";
                        }
                    }
                }
                catch
                {
                    // The batch's other commands may fail too; observe them so they don't surface later
                    _ = Task.WhenAll(tasks).ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
                    throw;
                }
            }

            ProgressValue = ProgressMaximum;
            log.Succeeded(summary(changed, keys.Count));
        }
        catch (Exception ex)
        {
            log.Failed(ex);
            StatusText = ex is OperationCanceledException ? $"Stopped after {log.Done:N0} keys" : null;
            throw;
        }
    }

    /// <summary>
    /// "Finished successfully": closes right away when Options > Close dialog is on, else hides OK and
    /// leaves Close, which then returns OK.
    /// </summary>
    protected bool Finish()
    {
        StatusText = "Finished successfully";
        IsProgressVisible = true;
        ProgressValue = ProgressMaximum;

        if (Config.Settings?.General.CloseDialog == true)
        {
            return true;
        }

        ShowOk = false;
        CancelText = "Close";
        CancelResult = true;
        return false;
    }

    protected bool CheckPattern()
    {
        if (!string.IsNullOrEmpty(KeyPattern))
        {
            return true;
        }

        Error = "Field is Required!";
        return false;
    }

    private async Task<bool> AskAsync(string question)
    {
        return await _dialogs.MessageAsync(question, MessageBoxKind.Question, MessageBoxButtons.YesNo) ==
               MessageBoxResult.Yes;
    }
}
