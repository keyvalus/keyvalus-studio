[Docs](README.md) / Server

# Monitoring & Admin

Live charts, server info and config, connected clients and the slow log.

![The live monitor: memory and keys charts, and commands, hit ratio, connections and network](images/monitoring.png)

## Live monitor

**Show Monitor** on a connection opens live charts:

- Memory usage (used, RSS, peak and Lua)
- Commands per second and keys per database
- Connected clients and keyspace hit ratio
- Network input and output

The charts refresh every second by default; change it in <kbd>Options</kbd> → <kbd>General</kbd> → <kbd>Monitor refresh interval</kbd>. If the server stops answering for a moment, the monitor leaves a gap and carries on.

## Server info, statistics and configuration

| Command | Shows |
|---|---|
| Info | Every `INFO` section: server, clients, memory, persistence, stats, replication, CPU, cluster and keyspace. |
| Statistics | Command statistics: calls and time spent per command. |
| Configuration | All `CONFIG` values. Double-click one to change it (`CONFIG SET`). |

## Clients

**Clients** lists every connected client with its address, name, database, idle time and subscriptions. Select a client to disconnect it (`CLIENT KILL`).

## Slow log

**Slow Log** shows the commands that took longer than the server's threshold, newest first, with their duration, time, and the client's address and name. The current thresholds are shown above the list. Copy a command to run it again in the console, or click **Reset** to clear the log.

## The Output window

Everything Keyvalus Studio sends to a server is logged in the Output window: the connection, database, command and key, the result, and how long it took. Failures show a short reason. Values are never logged.

> [!NOTE]
> On [read-only](security.md#read-only-connections) connections, configuration changes, client kills and slow-log resets are blocked.

---

[← Previous: Memory Analyzer](memory-analyzer.md) · [Next: Settings & Themes →](settings.md)
