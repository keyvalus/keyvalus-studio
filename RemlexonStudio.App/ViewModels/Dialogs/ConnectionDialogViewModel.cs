using Avalonia.Media;
using RemlexonStudio.App.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RemlexonStudio.Core.Configuration;
using RemlexonStudio.Core.Enums;
using RemlexonStudio.Core.Redis;
using StackExchange.Redis;

namespace RemlexonStudio.App.ViewModels.Dialogs;

/// <summary>
/// New / Modify Connection: General (host, port, password, database, name,
/// category), Security (SSL client certificates or an SSH tunnel) and Advanced (timeouts, discovery
/// limit, key settings, read-only) tabs, and Test Connection. OK adds or replaces the connection in
/// <see cref="RedisCommunicator"/>; <see cref="DialogViewModel{TResult}.Result"/> is the new model.
/// </summary>
public sealed partial class ConnectionDialogViewModel : DialogViewModel<ConnectionModel>
{
    private const string CertificateFilter = "Certificates and keys";

    private readonly OpenMode _mode;
    private readonly string _editedId;
    private readonly IDialogService _dialogs;

    // General
    [ObservableProperty] private string _host = "";
    [ObservableProperty] private decimal? _port = 6379;
    [ObservableProperty] private string _password;
    [ObservableProperty] private bool _showPassword;
    [ObservableProperty] private bool _savePassword = true;
    [ObservableProperty] private ComboItem _database;
    [ObservableProperty] private string _serviceName;
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private CategoryItem _category;
    [ObservableProperty] private string _user;

    // Sign-in
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPasswordSignIn), nameof(IsEntraId), nameof(IsAwsIam), nameof(PasswordPlaceholder))]
    private RedisSignIn _signIn;

    [ObservableProperty] private string _entraTenantId;
    [ObservableProperty] private bool _entraUseAzureCli;
    [ObservableProperty] private string _awsRegion;
    [ObservableProperty] private string _awsCacheName;
    [ObservableProperty] private string _awsProfile;
    [ObservableProperty] private bool _awsServerless;
    [ObservableProperty] private bool _awsMemoryDb;

    public bool IsPasswordSignIn
    {
        get => SignIn == RedisSignIn.Password;
        set { if (value) SignIn = RedisSignIn.Password; }
    }

    public bool IsEntraId
    {
        get => SignIn == RedisSignIn.EntraId;
        set { if (value) SignIn = RedisSignIn.EntraId; }
    }

    public bool IsAwsIam
    {
        get => SignIn == RedisSignIn.AwsIam;
        set { if (value) SignIn = RedisSignIn.AwsIam; }
    }

    public string PasswordPlaceholder => SignIn switch
    {
        RedisSignIn.EntraId => "Microsoft Entra ID (Sign-in tab)",
        RedisSignIn.AwsIam => "AWS IAM (Sign-in tab)",
        _ => "(Optional)"
    };

    // Security
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSslEnabled), nameof(IsSshEnabled), nameof(IsSslVisible))]
    private bool _enableSecurity;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSslEnabled))]
    // A new connection starts with SSL selected;
    // it only counts once Enable Security is checked.
    private bool _useSsl = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSshEnabled), nameof(IsSslVisible))]
    private bool _useSshTunnel;

    [ObservableProperty] private string _sslPublicKeyPath;
    [ObservableProperty] private string _sslPrivateKeyPath;
    [ObservableProperty] private string _sslAuthorityPath;
    [ObservableProperty] private string _sslCertificatePassword;
    [ObservableProperty] private bool _showCertificatePassword;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SshUserPlaceholder), nameof(SshKeyPlaceholder))]
    private string _sshHost;

    [ObservableProperty] private decimal? _sshPort = 22;
    [ObservableProperty] private string _sshUser;

    // Password, Private Key or SSH Agent: radio buttons in one group.
    [ObservableProperty] private bool _sshUsePassword = true;
    [ObservableProperty] private bool _sshUsePrivateKey;
    [ObservableProperty] private bool _sshUseAgent;

    [ObservableProperty] private string _sshPassword;
    [ObservableProperty] private bool _showSshPassword;
    [ObservableProperty] private string _sshPrivateKeyPath;

    // Advanced
    [ObservableProperty] private decimal? _connectionTimeOut = 10;
    [ObservableProperty] private decimal? _executionTimeOut = 60;
    [ObservableProperty] private decimal? _databasesDiscoveryLimit = 15;
    [ObservableProperty] private string _filterPattern;

    /// <summary>A cluster behind Docker or NAT: "announced=reachable" node addresses, comma separated.</summary>
    [ObservableProperty] private string _nodeAddressMap;
    [ObservableProperty] private string _namespaceSeparator = ":";
    [ObservableProperty] private ComboItem _keyNameStyle;
    [ObservableProperty] private bool _readOnly;

    public IReadOnlyList<ComboItem> Databases { get; }

    public IReadOnlyList<ComboItem> KeyNameStyles { get; }

    public IReadOnlyList<CategoryItem> Categories { get; }

    /// <summary>The SSL fields are usable; the SSL panel shows unless the SSH tunnel is chosen (they share the space).</summary>
    public bool IsSslEnabled => EnableSecurity && UseSsl;

    public bool IsSslVisible => !UseSshTunnel;

    public bool IsSshEnabled => EnableSecurity && UseSshTunnel;

    /// <summary>What ~/.ssh/config says for the SSH address, if it names a Host there.</summary>
    private SshConfigFile.Entry SshConfig => SshConfigFile.Resolve(SshHost?.Trim());

    public string SshUserPlaceholder => SshConfig.User is { } user ? $"{user} (from ~/.ssh/config)" : "";

    public string SshKeyPlaceholder => SshConfig.IdentityFiles.FirstOrDefault() is { } file
        ? $"{file} (from ~/.ssh/config)"
        : "Private key file (.pem, .key, .ppk)";

    public string SshAgentHint => OperatingSystem.IsWindows()
        ? "Signs in with the keys in the OpenSSH Authentication Agent, Pageant, or the SSH agent of 1Password or Bitwarden."
        : "Signs in with the keys in the SSH agent (SSH_AUTH_SOCK).";

    /// <param name="dialogs"></param>
    /// <param name="mode">Add, AddLike (a copy of <paramref name="source"/>) or Edit (<paramref name="source"/> itself).</param>
    /// <param name="source"></param>
    public ConnectionDialogViewModel(IDialogService dialogs, OpenMode mode = OpenMode.Add, ConnectionModel source = null)
    {
        _dialogs = dialogs;
        _mode = mode;

        Title = mode == OpenMode.Edit ? "Modify Connection" : "New Connection";
        OkText = "Connect";

        Databases = [new(-2, "All"), new(-1, "All Not Empty"), .. Enumerable.Range(0, 16).Select(i => new ComboItem(i, $"db{i}"))];
        KeyNameStyles = [new((int)RemlexonStudio.Core.Enums.KeyNameStyle.ShortName, "Short Name"), new((int)RemlexonStudio.Core.Enums.KeyNameStyle.FullName, "Full Name")];

        Categories = [new CategoryItem(Guid.Empty, "", null, null),
            .. (Config.Settings?.Category?.Categories ?? []).Select(c => new CategoryItem(c.Id, c.Name,
                Icons.CategoryShape((CategoryShape)c.Shape),
                new SolidColorBrush(Color.FromArgb(c.Color.A, c.Color.R, c.Color.G, c.Color.B))))];

        _database = Databases[0]; // "All", ConnectionModel's default
        _category = Categories[0];
        _keyNameStyle = KeyNameStyles[0];

        if (mode == OpenMode.Edit)
        {
            _editedId = source?.Id;
        }

        if (source is not null && mode != OpenMode.Add)
        {
            Load(source);
        }
        else
        {
            LoadDefaults();
        }
    }

    protected override Task<bool> OnConfirmAsync()
    {
        if (Validate(forConnect: true) is { } error)
        {
            Error = error;
            return Task.FromResult(false);
        }

        var connection = Build();
        bool done;

        if (_mode == OpenMode.Edit && _editedId is not null)
        {
            connection.Id = _editedId;
            done = RedisCommunicator.Instance.EditConnection(connection);
        }
        else
        {
            connection.Id = Guid.NewGuid().ToString();
            done = RedisCommunicator.Instance.AddConnection(connection);
        }

        if (!done)
        {
            Error = "Connection with this name already exist!";
            return Task.FromResult(false);
        }

        Result = connection;
        return Task.FromResult(true);
    }

    // The two kinds of security exclude each other.
    partial void OnUseSslChanged(bool value)
    {
        if (value)
        {
            UseSshTunnel = false;
        }
    }

    partial void OnUseSshTunnelChanged(bool value)
    {
        if (value)
        {
            UseSsl = false;
        }
    }

    /// <summary>The name follows the host as it is typed.</summary>
    partial void OnHostChanged(string value)
    {
        Name = value;
    }

    private void LoadDefaults()
    {
        var settings = Config.Settings;

        if (settings is null)
        {
            return;
        }

        KeyNameStyle = KeyNameStyles.FirstOrDefault(k => k.Id == settings.ServerExplorerGeneral.KeyNameStyle) ?? KeyNameStyles[0];
        DatabasesDiscoveryLimit = settings.ServerExplorerGeneral.DatabaseDiscoveryLimit;
        ExecutionTimeOut = settings.ConnectionGeneral.ExecutionTimeOut;
        ConnectionTimeOut = settings.ConnectionGeneral.ConnectionTimeOut;
        NamespaceSeparator = settings.ConnectionGeneral.NamespaceSeparator;
        FilterPattern = settings.ConnectionGeneral.FilterPattern;
        SavePassword = true;
    }

    private void Load(ConnectionModel c)
    {
        SavePassword = c.SavePassword;
        KeyNameStyle = KeyNameStyles.FirstOrDefault(k => k.Id == c.KeyNameStyle) ?? KeyNameStyles[0];
        FilterPattern = c.FilterPattern;
        NodeAddressMap = c.NodeAddressMap;
        Host = c.Host ?? "";
        Name = c.Name ?? "";
        Port = c.Port;
        Password = c.Password;
        Database = Databases.FirstOrDefault(d => d.Id == c.Database) ?? Databases[0];
        ConnectionTimeOut = c.ConnectionTimeOut;
        ExecutionTimeOut = c.ExecutionTimeOut;
        DatabasesDiscoveryLimit = c.DatabasesDiscoveryLimit;
        ReadOnly = c.ReadOnly;
        Category = Categories.FirstOrDefault(k => k.Id == c.CategoryId) ?? Categories[0];
        NamespaceSeparator = c.NamespaceSeparator;
        ServiceName = c.ServiceName;

        EnableSecurity = c.UseSsl || c.UseSshTunnel;
        UseSsl = c.UseSsl;
        SslPublicKeyPath = c.SslPublicKeyPath;
        SslPrivateKeyPath = c.SslPrivateKeyPath;
        SslAuthorityPath = c.SslAuthorityPath;
        SslCertificatePassword = c.SslCertificatePassword;

        UseSshTunnel = c.UseSshTunnel;
        SshHost = c.SshHost;
        SshPort = c.SshPort > 0 ? c.SshPort : 22;
        SshUser = c.SshUser;
        SshUseAgent = c.SshUseAgent;
        SshUsePrivateKey = c.SshUsePrivateKey && !c.SshUseAgent;
        SshUsePassword = !SshUseAgent && !SshUsePrivateKey;
        SshPassword = c.SshPassword;

        User = c.User;
        SignIn = c.SignIn;
        EntraTenantId = c.EntraTenantId;
        EntraUseAzureCli = c.EntraUseAzureCli;
        AwsRegion = c.AwsRegion;
        AwsCacheName = c.AwsCacheName;
        AwsProfile = c.AwsProfile;
        AwsServerless = c.AwsServerless;
        AwsMemoryDb = c.AwsMemoryDb;
        SshPrivateKeyPath = c.SshPrivateKeyPath;
    }

    /// <summary>Reads the dialog into a connection; shared by Test Connection and Connect.</summary>
    private ConnectionModel Build()
    {
        return new ConnectionModel
        {
            Host = Host.Trim(),
            DatabasesDiscoveryLimit = (int)(DatabasesDiscoveryLimit ?? 15),
            ReadOnly = ReadOnly,
            // Always used for this session; Save Password only decides whether it is written to disk.
            Password = string.IsNullOrEmpty(Password) ? null : Password,
            SavePassword = SavePassword,
            Database = Database.Id,
            ConnectionTimeOut = (int)(ConnectionTimeOut ?? 10),
            ExecutionTimeOut = (int)(ExecutionTimeOut ?? 60),
            Port = (int)(Port ?? 6379),
            CategoryId = Category.Id,
            Name = Name.Trim(),
            NamespaceSeparator = NamespaceSeparator,
            FilterPattern = FilterPattern,
            NodeAddressMap = string.IsNullOrWhiteSpace(NodeAddressMap) ? null : NodeAddressMap.Trim(),
            ServiceName = string.IsNullOrEmpty(ServiceName) ? null : ServiceName,
            KeyNameStyle = KeyNameStyle.Id,
            UseSsl = EnableSecurity && UseSsl,
            SslPublicKeyPath = SslPublicKeyPath,
            SslPrivateKeyPath = SslPrivateKeyPath,
            SslAuthorityPath = SslAuthorityPath,
            SslCertificatePassword = SslCertificatePassword,
            UseSshTunnel = EnableSecurity && UseSshTunnel,
            SshHost = SshHost,
            SshPort = (int)(SshPort ?? 22),
            SshUser = SshUser,
            SshUsePrivateKey = SshUsePrivateKey,
            SshUseAgent = SshUseAgent,
            SshPassword = SshPassword,
            SshPrivateKeyPath = SshPrivateKeyPath,
            User = string.IsNullOrWhiteSpace(User) ? null : User.Trim(),
            SignIn = SignIn,
            EntraTenantId = EntraTenantId?.Trim(),
            EntraUseAzureCli = EntraUseAzureCli,
            AwsRegion = AwsRegion?.Trim(),
            AwsCacheName = AwsCacheName?.Trim(),
            AwsProfile = AwsProfile?.Trim(),
            AwsServerless = AwsServerless && !AwsMemoryDb,
            AwsMemoryDb = AwsMemoryDb
        };
    }

    /// <summary>The checks made before connecting; null when all is well.</summary>
    private string Validate(bool forConnect)
    {
        if (forConnect)
        {
            if (string.IsNullOrWhiteSpace(Host))
            {
                return "Enter a host.";
            }

            if (Port is null)
            {
                return "Enter a port.";
            }

            try
            {
                Core.Configuration.NodeAddressTunnel.ParseMap(NodeAddressMap);
            }
            catch (FormatException ex)
            {
                return $"Node Address Map: {ex.Message}";
            }

            if (string.IsNullOrWhiteSpace(Name))
            {
                return "Enter a name.";
            }
        }

        if (EnableSecurity && UseSsl)
        {
            var hasPublicKey = !string.IsNullOrWhiteSpace(SslPublicKeyPath);
            var hasPrivateKey = !string.IsNullOrWhiteSpace(SslPrivateKeyPath);

            // A PKCS#12 file already holds the private key, so only a PEM certificate needs the pair.
            if (hasPublicKey != hasPrivateKey && !ConnectionModel.IsPkcs12File(SslPublicKeyPath))
            {
                return "A client certificate needs both the Public Key and the Private Key file, unless the Public Key is a .pfx or .p12 file.";
            }

            foreach (var (path, name) in new[] { (SslPublicKeyPath, "Public Key"), (SslPrivateKeyPath, "Private Key"), (SslAuthorityPath, "Authority") })
            {
                if (!string.IsNullOrWhiteSpace(path) && !File.Exists(path))
                {
                    return $"The {name} file was not found: {path}";
                }
            }
        }

        if (EnableSecurity && UseSshTunnel)
        {
            if (string.IsNullOrWhiteSpace(SshHost))
            {
                return "The SSH tunnel needs an address.";
            }

            var config = SshConfig;

            if (string.IsNullOrWhiteSpace(SshUser) && config.User is null)
            {
                return "The SSH tunnel needs a user.";
            }

            if (SshUsePrivateKey)
            {
                // An empty path takes the host's IdentityFile from ~/.ssh/config.
                var path = string.IsNullOrWhiteSpace(SshPrivateKeyPath) ? config.IdentityFiles.FirstOrDefault() : SshPrivateKeyPath;

                if (path is null || !File.Exists(path))
                {
                    return $"The SSH private key file was not found: {path}";
                }
            }
        }

        switch (SignIn)
        {
            case RedisSignIn.AwsIam when string.IsNullOrWhiteSpace(AwsCacheName):
                return "AWS IAM sign-in needs the cache name (Sign-in tab).";
            case RedisSignIn.AwsIam when string.IsNullOrWhiteSpace(AwsRegion):
                return "AWS IAM sign-in needs the region (Sign-in tab).";
            case RedisSignIn.AwsIam when string.IsNullOrWhiteSpace(User):
                return "AWS IAM sign-in needs the user ID (Sign-in tab).";
        }

        return null;
    }

    /// <summary>
    /// Test Connection: connects with the dialog's settings (through the SSH tunnel, with the
    /// certificates) and closes again. AbortOnConnectFail is on, so a server that cannot be reached
    /// fails here instead of "succeeding" on a multiplexer that keeps retrying.
    /// </summary>
    [RelayCommand]
    private async Task TestConnection()
    {
        Error = null;

        if (Validate(forConnect: false) is { } error)
        {
            Error = error;
            return;
        }

        var connection = Build();
        IsBusy = true;

        try
        {
            await Task.Run(async () =>
            {
                var options = connection.CreateConfiguration();
                options.AbortOnConnectFail = true;

                await using var multiplexer = await ConnectionMultiplexer.ConnectAsync(options);
            });

            await _dialogs.MessageAsync("Successfully connected!");
        }
        catch (Exception ex)
        {
            await _dialogs.MessageAsync(RedisCommunicator.ErrorText(ex), MessageBoxKind.Error);
        }
        finally
        {
            // Closes the SSH tunnel the test may have opened.
            connection.Disconnect();
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task BrowsePublicKey()
    {
        SslPublicKeyPath = await Browse("Public Key", SslPublicKeyPath, "*.pem", "*.crt", "*.cer", "*.key", "*.pfx",
            "*.p12");
    }

    [RelayCommand]
    private async Task BrowsePrivateKey()
    {
        SslPrivateKeyPath = await Browse("Private Key", SslPrivateKeyPath, "*.pem", "*.crt", "*.cer", "*.key", "*.pfx",
            "*.p12");
    }

    [RelayCommand]
    private async Task BrowseAuthority()
    {
        SslAuthorityPath = await Browse("Authority", SslAuthorityPath, "*.pem", "*.crt", "*.cer", "*.key", "*.pfx",
            "*.p12");
    }

    [RelayCommand]
    private async Task BrowseSshPrivateKey()
    {
        SshPrivateKeyPath = await Browse("Private Key", SshPrivateKeyPath, "*.pem", "*.key", "*.ppk", "id_*");
    }

    private async Task<string> Browse(string title, string current, params string[] patterns)
    {
        var files = await _dialogs.OpenFilesAsync($"Select the {title} file", false, (CertificateFilter, patterns), ("All files", ["*.*"]));

        return files.Count > 0 ? files[0] : current;
    }
}
