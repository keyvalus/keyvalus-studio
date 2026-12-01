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

    private static Dictionary<Component, FontSettings> GetDefaultFonts()
    {
        return new Dictionary<Component, FontSettings>
        {
            { Component.ServerExplorer, new FontSettings { Name = "Segoe UI", Size = 9 } },
            { Component.TextEditor, new FontSettings { Name = "Consolas", Size = 10 } }
        };
    }

    public void Reset()
    {
        Fonts = GetDefaultFonts();
        DefaultFonts = GetDefaultFonts();
    }
}
