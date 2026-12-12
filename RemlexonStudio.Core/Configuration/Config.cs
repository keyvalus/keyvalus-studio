using Newtonsoft.Json;
using RemlexonStudio.Core.Configuration.Options;
using RemlexonStudio.Core.Enums;
using RemlexonStudio.Core.ImportExport;
using RemlexonStudio.Core.Redis;
using System.Security.Cryptography;

namespace RemlexonStudio.Core.Configuration;

public static class Config
{
    private static readonly string SettingsFilePath = Path.Combine(Constants.CacheLocation, "cache_settings");
    private static readonly string ConnectionsFilePath = Path.Combine(Constants.CacheLocation, "cache_conn");

    #region Public Properties

    private static readonly List<string> LoadWarningsList = [];

    public static Settings Settings { get; private set; }

    /// <summary>
    /// Problems found while loading the cache files, for the UI to show once it is up. A file that
    /// could not be read is set aside rather than overwritten, and its new name is reported here.
    /// </summary>
    public static IReadOnlyList<string> LoadWarnings => LoadWarningsList;

    #endregion

    #region Public Methods

    public static void Load()
    {
        if (SettingsMigration.Run() is { } problem)
        {
            LoadWarningsList.Add(problem);
        }

        LoadSettings();

        LoadConnections();
    }

    public static void Save()
    {
        SaveSettings();

        SaveConnections();
    }

    public static void SetTheme(Theme theme)
    {
        Settings.General.ThemeId = (int)theme;
    }

    public static (bool success, string message) Import(string path)
    {
        using var reader = new StreamReader(path);

        var json = reader.ReadToEnd();

        Settings imported;

        try
        {
            imported = JsonConvert.DeserializeObject<Settings>(json);
        }
        catch (Exception)
        {
            return (false, "Invalid file format!");
        }

        // A file holding just "null" (or an empty one) used to set Settings to null, and the next
        // access to Config.Settings threw. Keep the current settings in that case.
        if (imported is null)
        {
            return (false, "Invalid file format!");
        }

        Settings = Normalize(imported);

        return (true, null);
    }

    public static void Export(string path)
    {
        var data = JsonConvert.SerializeObject(Settings);

        ReWriteFile(path, data);
    }

    public static void Reset()
    {
        Settings.Reset();
    }

    public static void ExportConnections(string path)
    {
        var connections = RedisCommunicator.Instance.GetConnections();

        var data = JsonConvert.SerializeObject(connections.Select(s => s.ToExportedModel()).ToList());

        ReWriteFile(path, data);
    }

    public static IEnumerable<ConnectionModel> ImportConnections(string path, ImportFrom importFrom)
    {
        if (!File.Exists(path))
        {
            return [];
        }

        using var reader = new StreamReader(path);

        var data = reader.ReadToEnd();

        var connections = importFrom == ImportFrom.Remlexon
            ? (JsonConvert.DeserializeObject<List<ConnectionModel>>(data) ?? throw new InvalidOperationException()).OrderBy(s => s.Index).ToList()
            : (JsonConvert.DeserializeObject<List<RdmConnection>>(data) ?? throw new InvalidOperationException()).Select(s => s.ToConnectionModel()).OrderBy(s => s.Index).ToList();

        return RedisCommunicator.Instance.ImportConnections(connections);
    }

    /// <summary>
    /// Fills in whatever a settings file left out. A section missing from the file deserialized as
    /// null, and values left at 0 broke things that need them positive: a 0 page size was passed
    /// straight to SCAN.
    /// </summary>
    private static Settings Normalize(Settings settings)
    {
        foreach (var property in typeof(Settings).GetProperties())
        {
            if (!typeof(IOptions).IsAssignableFrom(property.PropertyType) || !property.CanWrite)
            {
                continue;
            }

            if (property.GetValue(settings) is null)
            {
                var section = (IOptions)Activator.CreateInstance(property.PropertyType);

                section!.Reset();

                property.SetValue(settings, section);
            }
        }

        var defaults = new GeneralOptions();
        defaults.Reset();

        var general = settings.General;

        if (general.LoadKeysPageSize <= 0)
        {
            general.LoadKeysPageSize = defaults.LoadKeysPageSize;
        }

        if (general.DeleteKeysPageSize <= 0)
        {
            general.DeleteKeysPageSize = defaults.DeleteKeysPageSize;
        }

        if (general.MonitorRefreshInterval <= 0)
        {
            general.MonitorRefreshInterval = defaults.MonitorRefreshInterval;
        }

        return settings;
    }

    #endregion

    #region Private Methods

    private static void SaveSettings()
    {
        if (!Directory.Exists(Constants.CacheLocation))
        {
            Directory.CreateDirectory(Constants.CacheLocation);
        }

        var data = DataProtector.Protect(JsonConvert.SerializeObject(Settings));

        ReWriteFile(SettingsFilePath, data);
    }

    private static void LoadSettings()
    {
        if (!File.Exists(SettingsFilePath))
        {
            Settings = new Settings();
            Settings.Reset();
            return;
        }

        try
        {
            var json = DataProtector.Unprotect(File.ReadAllText(SettingsFilePath));
            var loaded = JsonConvert.DeserializeObject<Settings>(json);

            // An empty file used to give a bare new Settings() with every value 0 (Reset was never
            // called), so the SCAN page size was 0.
            if (loaded is null)
            {
                loaded = new Settings();
                loaded.Reset();
            }

            Settings = Normalize(loaded);
        }
        catch (Exception ex) when (ex is JsonException or FormatException or CryptographicException)
        {
            var backup = SetAsideUnreadableFile(SettingsFilePath);

            LoadWarningsList.Add($"Your settings could not be read and the defaults are used instead.{Environment.NewLine}" +
                                 $"The unreadable file was kept as:{Environment.NewLine}{backup}");

            Settings = new Settings();
            Settings.Reset();
        }
    }

    private static void SaveConnections()
    {
        var connections = RedisCommunicator.Instance.GetConnections();

        // Drop unsaved passwords from what is written, not from the live connections: those keep
        // the password for the rest of the session.
        var array = Newtonsoft.Json.Linq.JArray.FromObject(connections);

        for (var i = 0; i < connections.Count; i++)
        {
            if (!connections[i].SavePassword)
            {
                array[i][nameof(ConnectionModel.Password)] = null;
            }
        }

        var data = DataProtector.Protect(array.ToString(Formatting.None));

        ReWriteFile(ConnectionsFilePath, data);
    }

    private static void LoadConnections()
    {
        if (!File.Exists(ConnectionsFilePath))
        {
            return;
        }

        try
        {
            var json = DataProtector.Unprotect(File.ReadAllText(ConnectionsFilePath));
            var connections = JsonConvert.DeserializeObject<List<ConnectionModel>>(json);

            if (connections == null)
            {
                return;
            }

            RedisCommunicator.Instance.InitConnections(
                connections.OrderBy(s => s.Index).ToDictionary(s => s.Id, s => s));
        }
        catch (Exception ex) when (ex is JsonException or FormatException or CryptographicException)
        {
            // Start with an empty list rather than crashing, but move the file out of the way first:
            // otherwise saving on exit would overwrite the only copy of the user's connections.
            var backup = SetAsideUnreadableFile(ConnectionsFilePath);

            LoadWarningsList.Add($"Your saved connections could not be read, so the connection list is empty.{Environment.NewLine}" +
                                 $"This happens when the file was copied from another computer or Windows user.{Environment.NewLine}" +
                                 $"The unreadable file was kept as:{Environment.NewLine}{backup}");
        }
    }

    /// <summary>
    /// Renames a cache file that could not be decrypted or parsed so the next save cannot replace it,
    /// and returns its new path.
    /// </summary>
    private static string SetAsideUnreadableFile(string path)
    {
        var backup = $"{path}.unreadable-{DateTime.Now:yyyyMMdd-HHmmss}";

        try
        {
            File.Move(path, backup, overwrite: true);

            return backup;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"{path} (could not be renamed: {ex.Message})";
        }
    }

    private static void ReWriteFile(string path, string data)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, data);
        File.Move(tmp, path, overwrite: true);
    }

    #endregion
}
