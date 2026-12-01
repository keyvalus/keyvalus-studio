namespace KeyvalusStudio.Core.Configuration.Options;

public class ConnectionOptions : IOptions
{
    public int ExecutionTimeOut { get; set; } = 30;

    public string FilterPattern { get; set; } = "*";

    public int ConnectionTimeOut { get; set; } = 30;

    public string NamespaceSeparator { get; set; } = ":";

    public void Reset()
    {
        ConnectionTimeOut = 30;
        ExecutionTimeOut = 30;
        FilterPattern = "*";
        NamespaceSeparator = ":";
    }
}