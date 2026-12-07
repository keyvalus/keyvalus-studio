using Newtonsoft.Json;
using KeyvalusStudio.Core.Enums;

namespace KeyvalusStudio.Core.Configuration.Options;

public class FontOptions : IOptions
{
    public Dictionary<Component, FontSettings> Fonts { get; set; }

    [JsonIgnore]
    public Dictionary<Component, FontSettings> DefaultFonts { get; set; }

    public FontOptions()
    {
        Reset();
    }

    /// <summary>Windows' UI and code fonts; elsewhere Inter (the app bundles it) and DejaVu Sans Mono.</summary>
    public static string DefaultUIFont => OperatingSystem.IsWindows() ? "Segoe UI" : "Inter";

    public static string DefaultMonoFont => OperatingSystem.IsWindows() ? "Consolas" : "DejaVu Sans Mono";

    private static Dictionary<Component, FontSettings> GetDefaultFonts()
    {
        return new Dictionary<Component, FontSettings>
        {
            { Component.ServerExplorer, new FontSettings { Name = DefaultUIFont, Size = 9 } },
            { Component.TextEditor, new FontSettings { Name = DefaultMonoFont, Size = 10 } }
        };
    }

    public void Reset()
    {
        Fonts = GetDefaultFonts();
        DefaultFonts = GetDefaultFonts();
    }
}
