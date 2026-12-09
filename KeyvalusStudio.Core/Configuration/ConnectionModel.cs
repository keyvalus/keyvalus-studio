using Newtonsoft.Json;
using KeyvalusStudio.Core.Enums;
using KeyvalusStudio.Core.Redis;
using StackExchange.Redis;
using System.Security.Cryptography.X509Certificates;

namespace KeyvalusStudio.Core.Configuration;

public class ConnectionModel
{
    private ConnectionMultiplexer _connectionMultiplexer;

    // Dialogs reach GetConnection from background tasks; without this two callers could both
    // connect and one multiplexer would be leaked.
    private readonly Lock _connectLock = new();

    private X509Certificate2 _clientCertificate;

    private SshTunnel _sshTunnel;

    /// <summary>The options the multiplexer was built with; it keeps this instance, so a renewed IAM token goes here.</summary>
    private ConfigurationOptions _options;

    /// <summary>Renews the AWS IAM token before its 15 minutes run out, for reconnects.</summary>
    private Timer _tokenTimer;

    public string Id { get; set; }

    public int Index { get; set; }

    public string Name { get; set; }

    public string Host { get; set; }

    public int Port { get; set; }

    public bool SavePassword { get; set; }

    /// <summary>ACL user name (Redis 6+); empty for the default user. With AWS IAM, the user ID.</summary>
    public string User { get; set; }

    public string Password { get; set; }

    /// <summary>Password (with <see cref="User"/>), Microsoft Entra ID or AWS IAM.</summary>
    public RedisSignIn SignIn { get; set; }

    /// <summary>Entra ID: the directory (tenant) to sign in to; empty for the account's home tenant.</summary>
    public string EntraTenantId { get; set; }

    /// <summary>Entra ID: use the <c>az login</c> account instead of signing in in the browser.</summary>
    public bool EntraUseAzureCli { get; set; }

    /// <summary>AWS IAM: the region, e.g. us-east-1.</summary>
    public string AwsRegion { get; set; }

    /// <summary>AWS IAM: the replication group, serverless cache or MemoryDB cluster name.</summary>
    public string AwsCacheName { get; set; }

    /// <summary>AWS IAM: the profile in ~/.aws to take credentials from; empty for the default chain.</summary>
    public string AwsProfile { get; set; }

    /// <summary>AWS IAM: an ElastiCache Serverless cache.</summary>
    public bool AwsServerless { get; set; }

    /// <summary>AWS IAM: MemoryDB rather than ElastiCache.</summary>
    public bool AwsMemoryDb { get; set; }

    public int Database { get; set; } = -2/*All*/;

    public int ConnectionTimeOut { get; set; }

    public int ExecutionTimeOut { get; set; }

    public string FilterPattern { get; set; } = "*";

    public Guid CategoryId { get; set; }

    public string NamespaceSeparator { get; set; }

    public int KeyNameStyle { get; set; } = 1;

    public int DatabasesDiscoveryLimit { get; set; } = 20;

    public string ServiceName { get; set; }

    /// <summary>Whether the connection is made over TLS.</summary>
    public bool UseSsl { get; set; }

    /// <summary>PEM file holding the client certificate presented to the server.</summary>
    public string SslPublicKeyPath { get; set; }

    /// <summary>PEM file holding the private key belonging to <see cref="SslPublicKeyPath"/>.</summary>
    public string SslPrivateKeyPath { get; set; }

    /// <summary>PEM file holding the authority the server's certificate is checked against.</summary>
    public string SslAuthorityPath { get; set; }

    /// <summary>
    /// Password for the client certificate: the import password of a PKCS#12 file, or the
    /// passphrase of an encrypted PEM private key. Empty when neither is protected.
    /// </summary>
    public string SslCertificatePassword { get; set; }

    /// <summary>Whether Redis is reached through an SSH tunnel rather than directly.</summary>
    public bool UseSshTunnel { get; set; }

    /// <summary>Address of the SSH server the tunnel is opened to, or a Host alias from ~/.ssh/config.</summary>
    public string SshHost { get; set; }

    public int SshPort { get; set; } = 22;

    /// <summary>Empty when ~/.ssh/config gives the host a User.</summary>
    public string SshUser { get; set; }

    /// <summary>Authenticate with a private key file instead of a password.</summary>
    public bool SshUsePrivateKey { get; set; }

    /// <summary>Authenticate with the keys in the SSH agent (wins over <see cref="SshUsePrivateKey"/>).</summary>
    public bool SshUseAgent { get; set; }

    public string SshPassword { get; set; }

    public string SshPrivateKeyPath { get; set; }

    /// <summary>
    /// Guards a connection (typically production) against changes: writes, deletes, flushes and
    /// admin commands are refused before they reach the server.
    /// </summary>
    public bool ReadOnly { get; set; }

    /// <summary>When the connection was last opened (local time), for the Start Window; null if never.</summary>
    public DateTime? LastUsed { get; set; }

    /// <summary>Pinned on the Start Window: listed first.</summary>
    public bool Pinned { get; set; }

    [JsonIgnore]
    public string ConnectionString => $"{Host}:{Port}";

    [JsonIgnore]
    public bool IsConnected => _connectionMultiplexer?.IsConnected ?? false;

    public void Connect()
    {
        lock (_connectLock)
        {
            // Never drop a live multiplexer on the floor: its sockets and reconnect loop would keep
            // running until the process exits.
            var old = _connectionMultiplexer;
            _connectionMultiplexer = null;
            old?.Dispose();

            _connectionMultiplexer = ConnectionMultiplexer.Connect(CreateConfiguration());
        }
    }

    /// <summary>
    /// Builds the options this connection opens with.
    /// </summary>
    /// <remarks>
    /// Shared with the connection dialog so that what Test Connection tries is what the connection
    /// will actually use. Callers that want a failure to throw rather than hand back an unconnected
    /// multiplexer have to set <see cref="ConfigurationOptions.AbortOnConnectFail"/> themselves.
    /// </remarks>
    public ConfigurationOptions CreateConfiguration()
    {
        // Opening the tunnel cannot wait: the endpoint below has to be its local end. Callers are
        // responsible for calling Disconnect to close it again.
        var endPoint = UseSshTunnel ? OpenSshTunnel() : ConnectionString;

        var options = new ConfigurationOptions
        {
            EndPoints = { endPoint },
            AllowAdmin = true,
            User = NullIfEmpty(User?.Trim()),
            Password = Password,
            ConnectTimeout = ConnectionTimeOut * 1000,
            SyncTimeout = ExecutionTimeOut * 1000,
            ServiceName = ServiceName,
            AbortOnConnectFail = false,
            ClientName = Constants.ClientName
        };

        ApplySsl(options);
        ApplySignIn(options);

        _options = options;

        return options;
    }

    /// <summary>
    /// Entra ID: a token for the user's account, renewed by Microsoft.Azure.StackExchangeRedis. AWS IAM: a signed
    /// token as the password, renewed here every 10 minutes (it is valid for 15) so reconnects sign in again.
    /// </summary>
    /// <remarks>Blocks: the first Entra sign-in may wait for the browser. Callers are on background threads.</remarks>
    private void ApplySignIn(ConfigurationOptions options)
    {
        _tokenTimer?.Dispose();
        _tokenTimer = null;

        switch (SignIn)
        {
            case RedisSignIn.EntraId:
                EntraSignIn.ConfigureAsync(options, EntraTenantId, EntraUseAzureCli).GetAwaiter().GetResult();
                break;

            case RedisSignIn.AwsIam:
                if (string.IsNullOrWhiteSpace(User))
                {
                    throw new InvalidOperationException("AWS IAM sign-in needs the user ID as the user name.");
                }

                options.User = User.Trim();
                options.Password = CreateIamToken();

                _tokenTimer = new Timer(_ =>
                {
                    try
                    {
                        options.Password = CreateIamToken();
                    }
                    catch (Exception)
                    {
                        // Kept the old token; the next round tries again.
                    }
                }, null, TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(10));

                break;
        }
    }

    private string CreateIamToken() =>
        AwsIamToken.CreateAsync(AwsCacheName, User?.Trim(), AwsRegion, AwsProfile, AwsServerless, AwsMemoryDb).GetAwaiter().GetResult();

    /// <summary>Whether <paramref name="path"/> names a PKCS#12 bundle rather than a PEM file.</summary>
    public static bool IsPkcs12File(string path)
    {
        return !string.IsNullOrWhiteSpace(path) &&
               (path.EndsWith(".pfx", StringComparison.OrdinalIgnoreCase) ||
                path.EndsWith(".p12", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Returns the connection's multiplexer, creating it on first use.
    /// </summary>
    /// <remarks>
    /// A multiplexer that exists but is momentarily disconnected is reused: it is built with
    /// AbortOnConnectFail = false and reconnects on its own. Rebuilding it whenever
    /// <see cref="IsConnected"/> was false leaked a multiplexer (and blocked the caller for up to
    /// ConnectTimeout) on every call during an outage. The one case it cannot recover from is a
    /// dropped SSH tunnel, whose local endpoint is gone, so that one is rebuilt.
    /// </remarks>
    public ConnectionMultiplexer GetConnection()
    {
        lock (_connectLock)
        {
            var tunnelLost = UseSshTunnel && _connectionMultiplexer is not null && _sshTunnel?.IsConnected != true;

            if (_connectionMultiplexer is null || tunnelLost)
            {
                Connect();
            }

            return _connectionMultiplexer;
        }
    }

    public IServer GetServer()
    {
        var connection = GetConnection();

        return connection.GetServer(connection.GetEndPoints().First());
    }

    /// <summary>
    /// Opens a separate, short-lived connection to the same server, for commands that must not run
    /// on the shared multiplexer (blocking commands such as BLPOP would stall every other request).
    /// The caller disposes it.
    /// </summary>
    /// <remarks>
    /// It goes through the endpoint the main connection already uses, so an open SSH tunnel is
    /// reused, and reuses the loaded client certificate. CreateConfiguration cannot be used here:
    /// it reopens the tunnel and reloads the certificate, which would break the main connection.
    /// </remarks>
    public async Task<ConnectionMultiplexer> ConnectDedicatedAsync(TimeSpan commandTimeout)
    {
        var main = GetConnection();

        var options = new ConfigurationOptions
        {
            AllowAdmin = true,
            // The main options' current sign-in: for AWS IAM the latest token.
            User = _options?.User ?? NullIfEmpty(User?.Trim()),
            Password = _options?.Password ?? Password,
            ConnectTimeout = ConnectionTimeOut * 1000,
            SyncTimeout = (int)Math.Min(int.MaxValue, commandTimeout.TotalMilliseconds),
            AsyncTimeout = (int)Math.Min(int.MaxValue, commandTimeout.TotalMilliseconds),
            ServiceName = ServiceName,
            AbortOnConnectFail = true,
            ClientName = Constants.ClientName + "-console"
        };

        foreach (var endPoint in main.GetEndPoints())
        {
            options.EndPoints.Add(endPoint);
        }

        if (UseSsl)
        {
            options.Ssl = true;
            options.SslHost = Host;

            if (!string.IsNullOrWhiteSpace(SslAuthorityPath))
            {
                options.TrustIssuer(SslAuthorityPath);
            }

            var certificate = _clientCertificate;

            if (certificate is not null)
            {
                options.CertificateSelection += (_, _, _, _, _) => certificate;
            }
        }

        if (SignIn == RedisSignIn.EntraId)
        {
            // The same credential, so its cached token: no second browser sign-in.
            await EntraSignIn.ConfigureAsync(options, EntraTenantId, EntraUseAzureCli);
        }

        return await ConnectionMultiplexer.ConnectAsync(options);
    }

    public void Disconnect()
    {
        lock (_connectLock)
        {
            _connectionMultiplexer?.Dispose();
            _connectionMultiplexer = null;

            _clientCertificate?.Dispose();
            _clientCertificate = null;

            _tokenTimer?.Dispose();
            _tokenTimer = null;
            _options = null;

            CloseSshTunnel();
        }
    }

    public ConnectionExportModel ToExportedModel()
    {
        return new ConnectionExportModel
        {
            Index = Index,
            Host = Host,
            ServiceName = ServiceName,
            CategoryId = CategoryId,
            Name = Name,
            Port = Port,
            User = User,
            SignIn = SignIn,
            EntraTenantId = EntraTenantId,
            EntraUseAzureCli = EntraUseAzureCli,
            AwsRegion = AwsRegion,
            AwsCacheName = AwsCacheName,
            AwsProfile = AwsProfile,
            AwsServerless = AwsServerless,
            AwsMemoryDb = AwsMemoryDb,
            Database = Database,
            ConnectionTimeOut = ConnectionTimeOut,
            ExecutionTimeOut = ExecutionTimeOut,
            NamespaceSeparator = NamespaceSeparator,
            FilterPattern = FilterPattern,
            KeyNameStyle = KeyNameStyle,
            DatabasesDiscoveryLimit = DatabasesDiscoveryLimit,
            UseSsl = UseSsl,
            SslPublicKeyPath = SslPublicKeyPath,
            SslPrivateKeyPath = SslPrivateKeyPath,
            SslAuthorityPath = SslAuthorityPath,
            UseSshTunnel = UseSshTunnel,
            SshHost = SshHost,
            SshPort = SshPort,
            SshUser = SshUser,
            SshUsePrivateKey = SshUsePrivateKey,
            SshUseAgent = SshUseAgent,
            SshPrivateKeyPath = SshPrivateKeyPath,
            ReadOnly = ReadOnly
        };
    }

    /// <summary>
    /// Opens the SSH tunnel (through any jump hosts) and returns the local endpoint that reaches Redis through it.
    /// </summary>
    private string OpenSshTunnel()
    {
        CloseSshTunnel();

        var auth = SshUseAgent ? SshTunnel.SshAuth.Agent : SshUsePrivateKey ? SshTunnel.SshAuth.PrivateKey : SshTunnel.SshAuth.Password;

        _sshTunnel = SshTunnel.Open(new SshTunnel.Settings(
            SshHost?.Trim(), SshPort, SshUser?.Trim(), auth, SshPassword, SshPrivateKeyPath, Host, Port,
            TimeSpan.FromSeconds(ConnectionTimeOut > 0 ? ConnectionTimeOut : 30)));

        return _sshTunnel.LocalEndPoint;
    }

    private void CloseSshTunnel()
    {
        _sshTunnel?.Dispose();
        _sshTunnel = null;
    }

    private void ApplySsl(ConfigurationOptions options)
    {
        if (!UseSsl)
        {
            return;
        }

        options.Ssl = true;

        // The server's certificate has to be made out to the host being connected to.
        options.SslHost = Host;

        if (!string.IsNullOrWhiteSpace(SslAuthorityPath))
        {
            // Trusts a server certificate signed by this authority even when the machine store has
            // never heard of it, which is the usual case for an internal Redis certificate.
            options.TrustIssuer(SslAuthorityPath);
        }

        _clientCertificate?.Dispose();
        _clientCertificate = LoadClientCertificate();

        if (_clientCertificate is null)
        {
            return;
        }

        var certificate = _clientCertificate;

        options.CertificateSelection += (_, _, _, _, _) => certificate;
    }

    /// <summary>
    /// Loads the client certificate from its PEM pair, or null when none is configured.
    /// </summary>
    private X509Certificate2 LoadClientCertificate()
    {
        var hasPublicKey = !string.IsNullOrWhiteSpace(SslPublicKeyPath);
        var hasPrivateKey = !string.IsNullOrWhiteSpace(SslPrivateKeyPath);

        if (!hasPublicKey && !hasPrivateKey)
        {
            return null;
        }

        // A PKCS#12 file carries the certificate and its key together.
        if (IsPkcs12File(SslPublicKeyPath))
        {
            if (SslPublicKeyPath != null)
            {
                return X509CertificateLoader.LoadPkcs12FromFile(SslPublicKeyPath, NullIfEmpty(SslCertificatePassword));
            }
        }

        if (!hasPublicKey || !hasPrivateKey)
        {
            throw new InvalidOperationException("A client certificate needs both the Public Key and the Private Key file.");
        }

        using var pemCertificate = string.IsNullOrEmpty(SslCertificatePassword)
            ? X509Certificate2.CreateFromPemFile(SslPublicKeyPath, SslPrivateKeyPath)
            : X509Certificate2.CreateFromEncryptedPemFile(SslPublicKeyPath, SslCertificatePassword, SslPrivateKeyPath);

        // Windows will not use a private key read straight out of a PEM file for TLS. Exporting and
        // reloading it as PKCS#12 gives the certificate a key handle schannel accepts.
        return X509CertificateLoader.LoadPkcs12(pemCertificate.Export(X509ContentType.Pkcs12), null);
    }

    private static string NullIfEmpty(string value)
    {
        return string.IsNullOrEmpty(value) ? null : value;
    }
}
