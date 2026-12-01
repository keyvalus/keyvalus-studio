namespace KeyvalusStudio.Core.Configuration;

public class ConnectionExportModel
{
    public int Index { get; set; }

    public string Name { get; set; }

    public string Host { get; set; }

    /// <summary>Sentinel: the master's service name (empty for a plain server).</summary>
    public string ServiceName { get; set; }

    /// <summary>Production / Test / ... marker; matched by id when imported.</summary>
    public Guid CategoryId { get; set; }

    public int Port { get; set; }

    public int Database { get; set; }

    public int ConnectionTimeOut { get; set; }

    public int ExecutionTimeOut { get; set; }

    public string FilterPattern { get; set; } = "*";

    public string NamespaceSeparator { get; set; }

    public int KeyNameStyle { get; set; } = 1;

    public int DatabasesDiscoveryLimit { get; set; } = 20;

    public bool UseSsl { get; set; }

    public string SslPublicKeyPath { get; set; }

    public string SslPrivateKeyPath { get; set; }

    public string SslAuthorityPath { get; set; }

    public bool UseSshTunnel { get; set; }

    public string SshHost { get; set; }

    public int SshPort { get; set; } = 22;

    public string SshUser { get; set; }

    public bool SshUsePrivateKey { get; set; }

    public string SshPrivateKeyPath { get; set; }

    /// <summary>
    /// Guards a connection (typically production) against changes: writes, deletes, flushes and
    /// admin commands are refused before they reach the server.
    /// </summary>
    public bool ReadOnly { get; set; }
}
