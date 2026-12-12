using RemlexonStudio.Core.Enums;

namespace RemlexonStudio.Core.Configuration.Options;

public class GeneralOptions : IOptions
{
    public int ThemeId { get; set; }

    public int StartWindowOption { get; set; }

    public int OutputLinesLength { get; set; }

    public int DeleteKeysPageSize { get; set; }

    public int LoadKeysPageSize { get; set; }

    public int MonitorRefreshInterval { get; set; } = 1;

    public bool CloseDialog { get; set; }

    public void Reset()
    {
        LoadKeysPageSize = 10000;
        DeleteKeysPageSize = 10000;
        OutputLinesLength = 1000;
        MonitorRefreshInterval = 1;
        CloseDialog = false;

        ThemeId = (int)(Environment.OSVersion.Version.Major >= 10 /*Windows 10*/ ? Theme.System : Theme.Light);
    }
}