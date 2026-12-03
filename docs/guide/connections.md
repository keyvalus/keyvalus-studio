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
| Password | For servers with `requirepass` or ACL users. Turn off the **Save Password** button next to it to keep it for the current session only; it is then never written to disk. |
| Database | The database to open first. |
| Service Name | For Redis Sentinel: the name of the monitored master. |
| Category | Groups connections and gives them a color and shape (see [Categories](#categories)). |

## TLS and SSH

Turn on **Enable Security** on the **Security** tab, then pick one:

- **SSL** connects over TLS. Add the certificate authority, and a client certificate with its password if the server asks for one.
- **SSH Tunnel** reaches a server that is only visible from a jump host. Enter the SSH address, port and user, and sign in with a password or a private key.

Every tool uses the same secured connection, including the [console](console.md), which never starts an external `redis-cli`.

## Cloud providers

Azure Cache for Redis, Amazon ElastiCache and other hosted services work like any server. Most of them require TLS: enable **SSL** and use the host name and port your provider shows.

## Advanced settings

| Setting | Meaning |
|---|---|
| Connection timeout | How long to wait when connecting, in seconds. |
| Execution timeout | How long a single command may take, in seconds. |
| Databases discovery limit | How many databases to look for on servers that do not report their count. |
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
