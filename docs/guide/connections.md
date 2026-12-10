[Docs](README.md) / Start here

# Connections

Add servers, organize them in categories, and connect over TLS or SSH.

Keyvalus Studio keeps any number of connections and can have many open at once. Each one remembers its own security, timeouts and key settings.

![The Modify Connection dialog, General tab](images/connections.png)

## General

| Field | Meaning |
|---|---|
| Name | How the connection is shown in Server Explorer and on tabs. |
| Host, Port | The server address. Port `6379` unless your server uses another. |
| User | The ACL user name (Redis 6 and later). Leave it empty for the default user. |
| Password | For servers with `requirepass` or ACL users. Turn off the **Save Password** button next to it to keep it for the current session only; it is then never written to disk. |
| Database | The database to open first. |
| Service Name | For Redis Sentinel: the name of the monitored master. |
| Category | Groups connections and gives them a color and shape (see [Categories](#categories)). |

## TLS and SSH

Turn on **Enable Security** on the **Security** tab, then pick one:

- **SSL** connects over TLS. Add the certificate authority, and a client certificate with its password if the server asks for one.
- **SSH Tunnel** reaches a server that is only visible from a jump host. Enter the SSH address, port and user, and sign in with one of:
  - **Password**.
  - **Private Key**: an unprotected key file (`.pem`, `.key`, `.ppk` or an OpenSSH `id_*` file).
  - **SSH Agent**: the keys in your running SSH agent, so the key file and its passphrase stay in the agent. On Windows that is the OpenSSH Authentication Agent service, Pageant, or the SSH agent of 1Password or Bitwarden; on Linux the agent in `SSH_AUTH_SOCK`.

Every tool uses the same secured connection, including the [console](console.md), which never starts an external `redis-cli`.

### Hosts from ~/.ssh/config

The SSH address can be a `Host` alias from your OpenSSH config (`%USERPROFILE%\.ssh\config` on Windows, `~/.ssh/config` on Linux). Keyvalus Studio then uses its settings as `ssh` would:

| Config keyword | Used for |
|---|---|
| `HostName` | The address connected to. |
| `User` | The SSH user, when the connection leaves **SSH User** empty. |
| `Port` | The SSH port, when the connection keeps port 22. |
| `IdentityFile` | The key file, when **Private Key** is chosen with an empty path. With **SSH Agent**, tried after the agent's keys. |
| `ProxyJump` | Jump hosts to go through first, in order, each `[user@]host[:port]` or an alias of its own. A jump host signs in with the agent, its `IdentityFile`, the connection's key or password, then the default `~/.ssh/id_*` keys. |

```
Host prod-redis
    HostName 10.20.0.5
    User deploy
    IdentityFile ~/.ssh/prod_key
    ProxyJump bastion.example.com
```

`Host` patterns with `*`, `?` and `!`, and `Include`, work as in `ssh`. `Match` blocks are skipped, and keys protected by a passphrase are only used through the agent.

## Redis Cluster

Connect to any node of a Redis or Valkey cluster with its address. Keyvalus Studio finds the other nodes itself and marks the connection **Cluster** in Server Explorer; the badge's tooltip lists the primaries and replicas. A cluster has database 0 only, so Server Explorer shows just `db0`.

Everything works across the whole cluster:

- **Keys**: loading keys, **Load More**, Find (also by type), the [Memory Analyzer](memory-analyzer.md), delete and set TTL by pattern, export and Copy Keys scan every primary. Reading and editing a key goes to the node that owns it.
- **Rename** to a name in another hash slot (on another node) copies the key there with `DUMP`/`RESTORE`, keeping its TTL, then deletes the old one. That isn't one atomic step, so the Rename dialog asks you to click **OK** a second time to confirm.
- **Flush** and **Backup** run on every primary.
- **Copy Keys** to or from a cluster sends each key to the node that owns its slot.
- **Server tools**: Server Info, Statistics, Clients, Slow Log, Configuration and the Monitor have a node picker. **All nodes** (the default) adds up the primaries' counters and lists every node's clients and slow log entries, each with its node. A change in Configuration goes to every node. Pick a node to see only that one.
- **Pub/Sub** lists the channels of every node, with subscriber counts added up.
- **Console**: keyed commands go to the node that owns the key; commands without a key (`INFO`, `DBSIZE`, `CONFIG GET`) go to the node in the prompt. `NODE` lists the nodes and `NODE 2` or `NODE host:port` picks another (see [Console](console.md)).

### Nodes behind Docker, NAT or SSH

A cluster tells clients its nodes' addresses as the nodes see them. When those addresses can't be reached from your computer (a Docker network's `172.18.0.x`, private addresses behind NAT), enter a **Cluster Node Address Map** on the **Advanced** tab: `announced=reachable` entries separated by commas, each side `host:port`, or a host alone to map every port of it.

```
172.18.0.2:6379=127.0.0.1:7000, 172.18.0.3:6379=127.0.0.1:7001, 172.18.0.4:6379=127.0.0.1:7002
```

Through an **SSH tunnel** no map is needed: each node is reached through the SSH host by its own forwarded port. A map still applies first if the SSH host can't reach the announced addresses either.

## Cloud sign-in

Azure Cache for Redis, Amazon ElastiCache and MemoryDB (Redis OSS or Valkey), Google Memorystore and other hosted services work like any server. Most of them require TLS: enable **SSL** and use the host name and port your provider shows.

Where access keys or passwords are turned off, sign in with your cloud identity instead, on the **Sign-in** tab:

- **Microsoft Entra ID** for Azure Cache for Redis and Azure Managed Redis. Keyvalus Studio signs in as your own account, in the browser or with the account you signed in to the Azure CLI with (`az login`). Give the account a Redis access policy on the cache (Data Owner, Contributor or Reader). Enter a **Tenant ID** when the cache is in another directory than your account's home one. The user name is your account's object ID, filled in for you. The browser opens once per app session.
- **AWS IAM** for ElastiCache (including Serverless) and MemoryDB. Enter the **Cache Name** (the replication group, serverless cache or cluster name, not the endpoint), the **Region** and the **User ID** of an IAM-enabled Redis user. Credentials come from the **Profile** in `~/.aws` (access keys, a role, or `aws sso login` for SSO), or else from the environment and the default profile.

Both tokens are short-lived (an hour for Entra ID, 15 minutes for IAM) and renew on their own while the connection is open.

## Advanced settings

| Setting | Meaning |
|---|---|
| Connection timeout | How long to wait when connecting, in seconds. |
| Execution timeout | How long a single command may take, in seconds. |
| Databases discovery limit | How many databases to look for on servers that do not report their count. |
| Cluster node address map | For a cluster behind Docker or NAT: where to connect for each node address it announces. See [Nodes behind Docker, NAT or SSH](#nodes-behind-docker-nat-or-ssh). |
| Default filter | The key pattern used when a database is opened, for example `user:*`. |
| Namespace separators | Characters that split key names into folders, `:` by default. You can use more than one. |
| Key name style in folder | Show the short name or the full key name inside folders. |
| Read-only | Blocks writes, deletes, flushes and admin commands. See [Security & Updates](security.md). |

## Categories

Categories such as *Production*, *Staging* and *Dev* are set up in <kbd>Tools</kbd> → <kbd>Options</kbd> → <kbd>Environment</kbd> → <kbd>Categories</kbd>. Each has a color and a shape, shown next to the connection in Server Explorer and on every tab that belongs to it, so a production key never looks like a dev key.

## Importing and exporting connections

Use <kbd>File</kbd> → <kbd>Export Connections</kbd> to save your connections to a file, and <kbd>Import Connections</kbd> → <kbd>Keyvalus Studio (.json)</kbd> to load them on another machine.

---

[← Previous: Getting Started](getting-started.md) · [Next: Keys & Values →](keys.md)
