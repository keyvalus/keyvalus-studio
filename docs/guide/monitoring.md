[Docs](README.md) / Server

# Monitoring & Admin

Live charts, server info and config, connected clients and the slow log.

![The live monitor: tiles for commands, hit ratio, clients, memory and network, server facts, the memory chart and the top commands](images/monitoring.png)

## Live monitor

**Show Monitor** on a connection opens a live dashboard:

- **Tiles** for commands per second, hit ratio, clients, used memory, and network in and out. Each shows the latest value in its own color, the lowest, highest and average over the last minute, a note (total commands, hits and misses, blocked clients, how full the memory limit is or the peak, total traffic), and a bar for each recent sample.
- **Server facts**: version, role, uptime, total keys, expired and evicted keys, memory fragmentation and blocked clients.
- **Memory** over the last minute: used, RSS, peak and Lua.
- **Top commands**: the eight busiest commands, by calls per second over the last minute, with the server's average time per call.
- **CPU** over the last minute, user and system, as a percentage of one core.
- **Keys per database** over the last minute.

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
