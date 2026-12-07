using KeyvalusStudio.Core;
using KeyvalusStudio.Core.Enums;
using KeyvalusStudio.Core.Redis;
using Velopack;
using Velopack.Sources;

namespace KeyvalusStudio.App.ViewModels.Dialogs;

/// <summary>
/// Looks for a newer release on the repository's GitHub releases (Velopack). Velopack checks each
/// download against the SHA-256 in the release feed before it installs it.
/// </summary>
public static class UpdateChecker
{
    private static readonly Lazy<UpdateManager> LazyManager = new(CreateManager);

    /// <summary>Null when Velopack was not started (<c>Program.Main</c> did not run, as in the designer or a test host).</summary>
    public static UpdateManager Manager => LazyManager.Value;

    /// <summary>The installed release's version, or the Core library's when the app runs from a build folder.</summary>
    public static string CurrentVersion =>
        Manager?.CurrentVersion?.ToString() ??
        typeof(RedisCommunicator).Assembly.GetName().Version?.ToString(3) ?? "";

    public static async Task<(NewVersionStatus Status, UpdateInfo Info)> CheckAsync()
    {
        if (Manager is not { IsInstalled: true })
        {
            return (NewVersionStatus.NotInstalled, null);
        }

        try
        {
            var info = await Manager.CheckForUpdatesAsync().ConfigureAwait(false);
            return info is null ? (NewVersionStatus.AlreadyInstalled, null) : (NewVersionStatus.Available, info);
        }
        catch
        {
            return (NewVersionStatus.CantReachService, null);
        }
    }

    private static UpdateManager CreateManager()
    {
        try
        {
            return new UpdateManager(new GithubSource(Constants.RepositoryURL, null, false));
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
