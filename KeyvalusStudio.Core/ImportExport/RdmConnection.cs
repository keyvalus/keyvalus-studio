using Newtonsoft.Json;
using KeyvalusStudio.Core.Configuration;

namespace KeyvalusStudio.Core.ImportExport;

public class RdmConnection
{
    [JsonProperty("auth")]
    public string Auth { get; set; }

    [JsonProperty("host")]
    public string Host { get; set; }

    [JsonProperty("name")]
    public string Name { get; set; }

    [JsonProperty("namespace_separator")]
    public string NamespaceSeparator { get; set; }

    [JsonProperty("port")]
    public int Port { get; set; }

    [JsonProperty("timeout_connect")]
    public int TimeoutConnect { get; set; }

    [JsonProperty("timeout_execute")]
    public int TimeoutExecute { get; set; }

    // Same defaults the connection dialog starts with.
    private const int DefaultConnectTimeoutSeconds = 10;
    private const int DefaultExecuteTimeoutSeconds = 60;

    public ConnectionModel ToConnectionModel()
    {
        return new ConnectionModel
        {
            Id = Guid.NewGuid().ToString(),
            Name = Name,
            Port = Port,
            ConnectionTimeOut = ToSeconds(TimeoutConnect, DefaultConnectTimeoutSeconds),
            ExecutionTimeOut = ToSeconds(TimeoutExecute, DefaultExecuteTimeoutSeconds),
            NamespaceSeparator = NamespaceSeparator,
            Host = Host,
            // "auth" was read but never copied, so every imported password-protected server failed
            // with NO AUTH.
            Password = string.IsNullOrEmpty(Auth) ? null : Auth,
            SavePassword = !string.IsNullOrEmpty(Auth),
        };
    }

    /// <summary>
    /// RDM stores milliseconds. A missing value used to become 0 seconds, i.e. a 0 ms timeout that
    /// failed every connection and command; a value under a second is rounded up instead.
    /// </summary>
    private static int ToSeconds(int milliseconds, int defaultSeconds)
    {
        return milliseconds <= 0 ? defaultSeconds : (int)Math.Ceiling(milliseconds / 1000d);
    }
}