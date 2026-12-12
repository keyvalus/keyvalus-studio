[Docs](README.md) / Start here

# Getting Started

Install Remlexon Studio, connect to a server and find your way around.

## What you need

| Item | Requirement |
|---|---|
| Windows | Windows 10 or 11, 64-bit, with the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) (the installer adds it if it is missing) |
| Linux | 64-bit (x64) Linux with a graphical desktop (X11, or Wayland with XWayland) and the ICU library. The .NET runtime is included. |
| Screen | 1280 × 720 or larger |
| Server | Redis 4 or later, Valkey 7.2 or later, or any Redis-compatible server, local, remote or in the cloud |

## Install on Windows

1. Download `RemlexonStudio-Setup.exe` from the [latest release](https://github.com/remlexon/remlexon-studio/releases/latest).
2. Run it, accept the license and click **Install**. It installs for the current user, so Windows does not ask for administrator rights.
3. Start **Remlexon Studio** from the Start menu.

## Install on Linux

1. Download `RemlexonStudio.AppImage` from the [latest release](https://github.com/remlexon/remlexon-studio/releases/latest).
2. Make it executable and start it:

   ```
   chmod +x RemlexonStudio.AppImage
   ./RemlexonStudio.AppImage
   ```

If it does not start, install the ICU library, which minimal installs leave out (on Ubuntu: `sudo apt install libicu-dev`).

> [!NOTE]
> Your connections and settings are kept on your machine: in `%AppData%\Remlexon Studio` on Windows, and in `~/.config/Remlexon Studio` on Linux.

## Your first connection

1. Click **New Connection** on the Start Window, or choose <kbd>File</kbd> → <kbd>New Connection</kbd>.
2. Enter a **name**, the **host** and **port** (Redis uses `6379` by default), and the **password** if the server needs one.
3. Click **Test Connection**, then **Connect**.

The server appears in **Server Explorer** with its databases. Expand a database to see its keys, grouped into folders by the namespace separator (`:` by default).

> [!TIP]
> Redis already running on your computer? While no connection is saved, the Start Window checks `localhost:6379`. If a Redis without a password answers, it offers **Connect to localhost:6379**, which saves the connection as "localhost" and connects.

## The Start Window

![The Start Window: recent connections on the left, the Connection, Database and Server tasks on the right](images/start-window.png)

The Start Window opens with the app. Bring it back with <kbd>View</kbd> → <kbd>Start Window</kbd> or the house button on the tool bar.

- **Recent connections**: your saved connections, pinned ones first, then the ones you used last. Each shows its category, address, whether it is connected or read-only, and when you last used it. Click a connection to connect. Right-click it to edit, duplicate, delete, or pin it. Type in the search box to filter by name or host. **Pinned** shows only the pinned connections.
- **Connection**: new connection, modify the selected connection, and import or export connections.
- **Database**: tasks for the database selected in Server Explorer (or the database of the selected folder or key): new key, Set TTL, import and export keys, copy the database, and delete keys. The heading names the database; with none selected, the tasks are unavailable.
- **Server**: tools for the connection selected in Server Explorer: Monitor, Statistics, Info, Configuration, Clients, Slow Log, Memory Analyzer and Console. Opening one connects. When the connection is connected, the heading shows its Redis version, memory, clients and uptime.

The bar at the bottom links to this guide, the release notes, and Check for Updates. Clear **Show this page at startup** there to start with an empty document area instead (also in [Settings](settings.md#general)).

> [!TIP]
> Connecting to production? Tick **Read-only** on the connection's **Advanced** tab and nothing can be changed by accident. See [Security & Updates](security.md).

## Finding your way around

![The main window: Server Explorer on the left, a key open in a document tab, the Output window below](images/getting-started.png)

| Area | What it is for |
|---|---|
| Server Explorer | Connections, databases, folders and keys. Right-click anything for its actions. Dock it on the left or right (see [Window layout](settings.md#window-layout)). |
| Documents | Each key, console, monitor or tool opens in its own tab. Tabs show the connection's category. |
| Output | A log of every command and bulk operation, with its result and how long it took. Consoles open as tabs next to it. Dock it on any side of the documents (see [Window layout](settings.md#window-layout)). |
| Toolbars | Standard, Server and Database actions for whatever is selected in Server Explorer. You can move, hide and customize them (see [Settings & Themes](settings.md#toolbars)). |

## Where to next

- [Keys & Values](keys.md): browse, edit and filter your data.
- [Console](console.md): run any command.
- [Streams](streams.md): entries and consumer groups.
- [Memory Analyzer](memory-analyzer.md): find what uses memory.

---

[Next: Connections →](connections.md)
