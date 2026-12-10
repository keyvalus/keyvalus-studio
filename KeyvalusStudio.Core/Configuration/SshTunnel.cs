using Renci.SshNet;
using SshNet.Agent;

namespace KeyvalusStudio.Core.Configuration;

/// <summary>
/// An SSH tunnel to Redis: possibly through jump hosts (ProxyJump), each hop a local port forwarded
/// through the previous one, the last hop forwarding a local port to Redis.
/// </summary>
/// <remarks>
/// The address may be a <c>Host</c> alias from <c>~/.ssh/config</c> (<see cref="SshConfigFile"/>): its
/// HostName, User, Port, IdentityFile and ProxyJump fill in what the connection leaves open. The SSH agent
/// (Windows OpenSSH agent or Pageant, <c>SSH_AUTH_SOCK</c> elsewhere) signs logins without the key ever
/// leaving it.
/// </remarks>
public sealed class SshTunnel : IDisposable
{
    /// <summary>The settings a tunnel opens with; taken from the connection.</summary>
    public sealed record Settings(
        string Host, int Port, string User, SshAuth Auth, string Password, string PrivateKeyPath,
        string RedisHost, int RedisPort, TimeSpan Timeout);

    public enum SshAuth
    {
        Password,
        PrivateKey,
        Agent
    }

    /// <summary>Opened clients, first hop first; the last one carries the Redis forward.</summary>
    private readonly List<SshClient> _clients = [];
    private readonly List<ForwardedPortLocal> _ports = [];

    private SshTunnel()
    {
    }

    /// <summary>The local end that reaches Redis, e.g. "127.0.0.1:53211".</summary>
    public string LocalEndPoint { get; private set; }

    private string _redisHost;
    private int _redisPort;

    /// <summary>Further forwards through the last hop, by "host:port": a cluster's other nodes.</summary>
    private readonly Dictionary<string, ForwardedPortLocal> _nodeForwards = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _nodeForwardsLock = new();

    /// <summary>
    /// The local end that reaches <paramref name="host"/>:<paramref name="port"/> as the SSH host sees it: the
    /// tunnel's own for the connection's Redis address, else a forward opened on first use and kept with the tunnel.
    /// A Redis Cluster names its other nodes by addresses only the SSH host can reach.
    /// </summary>
    public System.Net.IPEndPoint Forward(string host, int port)
    {
        if (string.Equals(host, _redisHost, StringComparison.OrdinalIgnoreCase) && port == _redisPort)
        {
            return System.Net.IPEndPoint.Parse(LocalEndPoint);
        }

        lock (_nodeForwardsLock)
        {
            var name = $"{host}:{port}";

            if (!_nodeForwards.TryGetValue(name, out var forward))
            {
                forward = new ForwardedPortLocal("127.0.0.1", 0, host, (uint)port);
                _clients[^1].AddForwardedPort(forward);
                forward.Start();
                _nodeForwards[name] = forward;
            }

            return new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, (int)forward.BoundPort);
        }
    }

    /// <summary>False once the SSH session to the last hop is gone, which the Redis connection can't recover from.</summary>
    public bool IsConnected => _clients.Count > 0 && _clients.All(c => c.IsConnected);

    public static SshTunnel Open(Settings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.Host))
        {
            throw new InvalidOperationException("The SSH tunnel needs an address.");
        }

        var tunnel = new SshTunnel();

        try
        {
            var target = Resolve(settings.Host, settings.User, settings.Port);
            var hops = new List<Hop>();

            // Jump hosts: from the config, each possibly an alias with its own settings. A jump host's own
            // ProxyJump is not followed (ssh does; it is rare and would need loop detection).
            foreach (var jump in target.Jumps)
            {
                var (user, host, port) = ParseJump(jump);
                hops.Add(Resolve(host, user, port) with { Jumps = [] });
            }

            hops.Add(target);

            string via = null;

            for (var i = 0; i < hops.Count; i++)
            {
                var hop = hops[i];
                var last = i == hops.Count - 1;

                if (string.IsNullOrWhiteSpace(hop.User))
                {
                    throw new InvalidOperationException(last
                        ? "The SSH tunnel needs a user (or a User for this host in ~/.ssh/config)."
                        : $"The jump host {hop.HostName} needs a user (user@host in ProxyJump, or a User in ~/.ssh/config).");
                }

                // Through the previous hop: connect to its forwarded local port.
                var (connectHost, connectPort) = via is null ? (hop.HostName, hop.Port) : ("127.0.0.1", int.Parse(via));
                var info = new ConnectionInfo(connectHost, connectPort, hop.User, AuthMethods(hop, settings, last).ToArray())
                {
                    Timeout = settings.Timeout
                };

                var client = new SshClient(info);
                tunnel._clients.Add(client);

                try
                {
                    client.Connect();
                }
                catch (Exception ex) when (hops.Count > 1)
                {
                    throw new InvalidOperationException($"SSH to {hop.HostName}:{hop.Port} failed: {ex.Message}", ex);
                }

                var (toHost, toPort) = last ? (settings.RedisHost, settings.RedisPort) : (hops[i + 1].HostName, hops[i + 1].Port);

                // The local end gets a port the system picks, so any number of tunnels can be open at once.
                var forward = new ForwardedPortLocal("127.0.0.1", 0, toHost, (uint)toPort);
                client.AddForwardedPort(forward);
                forward.Start();
                tunnel._ports.Add(forward);

                via = forward.BoundPort.ToString();
            }

            tunnel.LocalEndPoint = $"127.0.0.1:{via}";
            tunnel._redisHost = settings.RedisHost;
            tunnel._redisPort = settings.RedisPort;
            return tunnel;
        }
        catch
        {
            tunnel.Dispose();
            throw;
        }
    }

    private sealed record Hop(string HostName, int Port, string User, IReadOnlyList<string> IdentityFiles, IReadOnlyList<string> Jumps);

    /// <summary>
    /// What the connection says first, then the config: the address may be an alias, the user and port come from
    /// the config only when the connection leaves them open (port 22 counts as open).
    /// </summary>
    private static Hop Resolve(string host, string user, int port)
    {
        var entry = SshConfigFile.Resolve(host);

        return new Hop(
            entry.HostName ?? host,
            port > 0 && port != 22 ? port : entry.Port ?? 22,
            string.IsNullOrWhiteSpace(user) ? entry.User : user,
            entry.IdentityFiles,
            entry.ProxyJump);
    }

    /// <summary>"[user@]host[:port]".</summary>
    private static (string User, string Host, int Port) ParseJump(string jump)
    {
        string user = null;
        var at = jump.LastIndexOf('@');

        if (at >= 0)
        {
            user = jump[..at];
            jump = jump[(at + 1)..];
        }

        var colon = jump.LastIndexOf(':');

        return colon > 0 && int.TryParse(jump[(colon + 1)..], out var port)
            ? (user, jump[..colon], port)
            : (user, jump, 0);
    }

    /// <summary>
    /// The last hop signs in the way the connection says. Jump hosts try what usually works for them: the agent,
    /// their IdentityFiles, the connection's own key or password, then the default key files.
    /// </summary>
    private static IEnumerable<AuthenticationMethod> AuthMethods(Hop hop, Settings settings, bool last)
    {
        if (last)
        {
            switch (settings.Auth)
            {
                case SshAuth.Password:
                    yield return new PasswordAuthenticationMethod(hop.User, settings.Password ?? "");
                    yield break;

                case SshAuth.PrivateKey:
                    // The connection's key file, or the host's IdentityFile when it names none.
                    var path = string.IsNullOrWhiteSpace(settings.PrivateKeyPath) ? hop.IdentityFiles.FirstOrDefault(File.Exists) : settings.PrivateKeyPath;

                    if (path is null || !File.Exists(path))
                    {
                        throw new InvalidOperationException($"The SSH private key file was not found:{Environment.NewLine}{path ?? settings.PrivateKeyPath}");
                    }

                    // Nothing asks for a passphrase, so the key file has to be an unprotected one.
                    yield return new PrivateKeyAuthenticationMethod(hop.User, new PrivateKeyFile(path));
                    yield break;

                case SshAuth.Agent:
                    var keys = AgentKeys();

                    if (keys.Length == 0)
                    {
                        throw new InvalidOperationException(
                            "The SSH agent has no keys. Add one (ssh-add, or load it in Pageant, 1Password or Bitwarden) and try again.");
                    }

                    yield return new PrivateKeyAuthenticationMethod(hop.User, keys);

                    // As ssh does, the host's own IdentityFiles are tried too.
                    if (KeyFiles(hop.IdentityFiles) is { Length: > 0 } files)
                    {
                        yield return new PrivateKeyAuthenticationMethod(hop.User, files);
                    }

                    yield break;
            }
        }

        if (TryAgentKeys() is { Length: > 0 } agent)
        {
            yield return new PrivateKeyAuthenticationMethod(hop.User, agent);
        }

        var candidates = hop.IdentityFiles.ToList();

        if (settings.Auth == SshAuth.PrivateKey && !string.IsNullOrWhiteSpace(settings.PrivateKeyPath))
        {
            candidates.Add(settings.PrivateKeyPath);
        }

        candidates.AddRange(SshConfigFile.DefaultIdentityFiles());

        if (KeyFiles(candidates) is { Length: > 0 } keyFiles)
        {
            yield return new PrivateKeyAuthenticationMethod(hop.User, keyFiles);
        }

        if (settings.Auth == SshAuth.Password)
        {
            yield return new PasswordAuthenticationMethod(hop.User, settings.Password ?? "");
        }
    }

    /// <summary>Key files that exist and open without a passphrase.</summary>
    private static IPrivateKeySource[] KeyFiles(IEnumerable<string> paths)
    {
        var keys = new List<IPrivateKeySource>();

        foreach (var path in paths.Distinct(StringComparer.OrdinalIgnoreCase).Where(File.Exists))
        {
            try
            {
                keys.Add(new PrivateKeyFile(path));
            }
            catch (Exception)
            {
                // Protected or not a key: skipped, as nothing asks for a passphrase.
            }
        }

        return keys.ToArray();
    }

    /// <summary>The agent's keys; an error explaining what to start when there is no agent.</summary>
    private static IPrivateKeySource[] AgentKeys()
    {
        var errors = new List<string>();

        foreach (var agent in Agents())
        {
            try
            {
                var keys = agent.RequestIdentities();

                if (keys.Length > 0)
                {
                    return keys.Cast<IPrivateKeySource>().ToArray();
                }
            }
            catch (Exception ex)
            {
                errors.Add(ex.Message);
            }
        }

        if (errors.Count > 0 && errors.Count == Agents().Count())
        {
            throw new InvalidOperationException(OperatingSystem.IsWindows()
                ? "No SSH agent is running. Start the \"OpenSSH Authentication Agent\" service, Pageant, or the SSH agent of 1Password or Bitwarden."
                : "No SSH agent was found. Start ssh-agent (SSH_AUTH_SOCK must be set) and add a key with ssh-add.");
        }

        return [];
    }

    private static IPrivateKeySource[] TryAgentKeys()
    {
        try
        {
            return AgentKeys();
        }
        catch (Exception)
        {
            return [];
        }
    }

    /// <summary>
    /// Where agents listen: SSH_AUTH_SOCK when set; on Windows the OpenSSH agent's pipe (1Password and Bitwarden
    /// use it too), then Pageant.
    /// </summary>
    private static IEnumerable<SshAgent> Agents()
    {
        var socket = Environment.GetEnvironmentVariable("SSH_AUTH_SOCK");
        var timeout = TimeSpan.FromSeconds(5);

        if (!string.IsNullOrWhiteSpace(socket))
        {
            yield return new SshAgent(socket, timeout);
        }

        // Also when SSH_AUTH_SOCK is set: Git Bash sets it to a Cygwin socket other programs can't open.
        if (OperatingSystem.IsWindows())
        {
            yield return new SshAgent("openssh-ssh-agent", timeout);
            yield return new Pageant(timeout);
        }
    }

    public void Dispose()
    {
        lock (_nodeForwardsLock)
        {
            foreach (var forward in _nodeForwards.Values)
            {
                try
                {
                    if (forward.IsStarted)
                    {
                        forward.Stop();
                    }
                }
                catch (Exception)
                {
                    // Closing anyway.
                }

                forward.Dispose();
            }

            _nodeForwards.Clear();
        }

        // Last hop first: each forward runs inside the session before it.
        for (var i = _clients.Count - 1; i >= 0; i--)
        {
            if (i < _ports.Count)
            {
                try
                {
                    if (_ports[i].IsStarted)
                    {
                        _ports[i].Stop();
                    }
                }
                catch (Exception)
                {
                    // Closing anyway.
                }

                _ports[i].Dispose();
            }

            _clients[i].Dispose();
        }

        _clients.Clear();
        _ports.Clear();
    }
}
