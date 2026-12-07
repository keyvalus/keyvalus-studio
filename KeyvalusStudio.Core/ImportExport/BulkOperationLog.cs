using KeyvalusStudio.Core.Redis;
using System.Diagnostics;

namespace KeyvalusStudio.Core.ImportExport;

/// <summary>
/// One Output-window line for a dialog that works through many keys (delete, move, migrate, set TTL
/// by pattern). Logging every key would bury everything else, so the dialog reports a single
/// summary, including how far it got when it failed.
/// </summary>
public sealed class BulkOperationLog(string connectionId, int databaseId, string command, string target)
{
    private readonly Stopwatch _stopwatch = Stopwatch.StartNew();

    private int? _total;

    /// <summary>Keys handled so far.</summary>
    public int Done { get; private set; }

    /// <summary>Call once the keys have been found; the work timer starts here.</summary>
    public void Start(int total)
    {
        _total = total;
        _stopwatch.Restart();
    }

    public void Step()
    {
        Done++;
    }

    public void Succeeded(string result)
    {
        RedisCommunicator.Instance.LogOperation(connectionId, databaseId, command, target, result, _stopwatch.Elapsed);
    }

    public void Failed(Exception ex)
    {
        // Before Start the failure came from finding the keys, which SCAN has already logged.
        if (_total is not { } total)
        {
            return;
        }

        RedisCommunicator.Instance.LogOperation(connectionId, databaseId, command, target,
            $"after {Done:N0} of {total:N0} keys: {RedisCommunicator.ErrorText(ex)}", _stopwatch.Elapsed, failed: true);
    }
}
