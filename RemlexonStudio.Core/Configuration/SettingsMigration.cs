namespace RemlexonStudio.Core.Configuration;

/// <summary>
/// The app was first released as Keyvalus Studio and kept its files in a folder of that name. The first
/// start without a Remlexon Studio folder copies them over, so connections and settings carry on.
/// The old folder is left as it is.
/// </summary>
internal static class SettingsMigration
{
    private const string OldFolderName = "Keyvalus Studio";

    private static readonly string[] FileNames = ["cache_settings", "cache_conn", "key"];

    /// <summary>Returns a message for the user when the old files are there but could not be copied, else null.</summary>
    public static string Run()
    {
        var target = Constants.CacheLocation;
        var oldFolder = Path.Combine(Path.GetDirectoryName(target)!, OldFolderName);

        if (Directory.Exists(target))
        {
            return null;
        }

        // Keyvalus Studio joined the folder and file names with a backslash, which on Linux is part of the name:
        // "~/.config/Keyvalus Studio\cache_conn" is a file beside the folder.
        var files = FileNames
            .Select(name => (Name: name, Source: new[] { Path.Combine(oldFolder, name), $"{oldFolder}\\{name}" }.FirstOrDefault(File.Exists)))
            .Where(f => f.Source is not null)
            .ToList();

        if (files.Count == 0)
        {
            return null;
        }

        // Copied under another name and renamed when complete: a half-copied folder would stop the next try.
        var temp = target + ".tmp";

        try
        {
            if (Directory.Exists(temp))
            {
                Directory.Delete(temp, recursive: true);
            }

            if (OperatingSystem.IsWindows())
            {
                Directory.CreateDirectory(temp);
            }
            else
            {
                Directory.CreateDirectory(temp, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }

            foreach (var (name, source) in files)
            {
                File.Copy(source, Path.Combine(temp, name));
            }

            Directory.Move(temp, target);

            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"Your connections and settings from {OldFolderName} could not be copied: {ex.Message}{Environment.NewLine}" +
                   $"They are still in:{Environment.NewLine}{oldFolder}";
        }
    }
}
