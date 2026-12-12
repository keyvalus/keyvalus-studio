namespace RemlexonStudio.Core.Configuration.Options;

public class ServerExplorerGeneralOptions : IOptions
{
    public string DatabaseName { get; set; } = "db";

    public int DatabaseDiscoveryLimit { get; set; } = 15;

    public int KeyNameStyle { get; set; } = 1;

    public void Reset()
    {
        DatabaseName = "db";
        DatabaseDiscoveryLimit = 15;
        KeyNameStyle = 1;
    }
}