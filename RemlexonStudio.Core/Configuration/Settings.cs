using RemlexonStudio.Core.Configuration.Options;
using Newtonsoft.Json;

namespace RemlexonStudio.Core.Configuration;

public class Settings : IOptions
{
    // Saved under its old name, so settings files written before the rename keep the window place.
    [JsonProperty("MainForm")]
    public MainWindowOptions MainWindow { get; set; } = new();

    public GeneralOptions General { get; set; } = new();

    public CategoryOptions Category { get; set; } = new();

    public ProductUpdateOptions ProductUpdate { get; set; } = new();

    public FontOptions Fonts { get; set; } = new();

    public ServerExplorerGeneralOptions ServerExplorerGeneral { get; set; } = new();

    public ConnectionOptions ConnectionGeneral { get; set; } = new();

    public void Reset()
    {
        var properties = GetType().GetProperties();

        foreach (var propertyInfo in properties)
        {
            var property = (IOptions)propertyInfo.GetValue(this);

            property?.Reset();
        }
    }
}