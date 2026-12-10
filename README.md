<h1><img src="KeyvalusStudio.App/Assets/Icons/Keyvalus.svg" alt="" width="44" align="absmiddle"> Keyvalus Studio</h1>

The management studio for Redis®, Valkey and compatible key-value databases

Keyvalus Studio is a free GUI for Redis and Valkey on Windows and Linux. Browse and edit keys, run commands, watch Streams and Pub/Sub live, find what uses your memory and keep an eye on your servers, with SSH, TLS and read-only connections for production.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/main-dark.png">
  <img src="docs/images/main-light.png" alt="Keyvalus Studio: Server Explorer with three connections, and a hash key open with a JSON field formatted">
</picture>

## Features

- **Connections**: any number of saved connections, many open at once. SSL/TLS with client certificates, SSH tunnels (SSH agent, `~/.ssh/config` hosts and jump hosts), ACL users, Redis Sentinel, and cloud services such as Azure Cache for Redis and Amazon ElastiCache, with Microsoft Entra ID or AWS IAM sign-in. Categories give connections a color and shape on every tab.
- **Keys and values**: the keyspace as a tree grouped by your namespace separators, loaded page by page. Editors for strings, lists, sets, sorted sets, hashes and streams. Values viewed as Text, JSON, Hex, Binary, Base64, MessagePack, Protobuf, PHP or Python pickle, and decompressed from gzip, zlib, Deflate, Brotli, Zstandard, LZ4 or Snappy. TTL, rename, copy and delete by key, folder or pattern. **Copy as Command** turns a key into redis-cli commands.
- **Console**: redis-cli style commands and replies on the app's own connection, so SSH and TLS work. Suggests commands, subcommands and key names as you type and shows each command's syntax. Its own database per console, and blocking commands and `SUBSCRIBE` run until Esc.
- **Streams**: newest entries first with paging, add, delete and trim entries, consumer groups and their consumers, pending entries with acknowledge and claim.
- **Pub/Sub**: subscribe to channels and patterns and watch messages live, see every active channel on the server, and publish.
- **Memory Analyzer**: measures every key and shows memory per prefix, the biggest keys and totals per type.
- **Import and export**: keys to and from CSV (Skip, Replace or Merge for existing keys), copy databases between servers, backup with `BGSAVE`, and settings export.
- **Monitoring**: live charts for memory, commands, clients, hit ratio and network; server info, configuration, clients and the slow log. Every command is logged in the Output window, values never are.
- **Safe for production**: read-only connections refuse every change before it reaches the server, including in the console. Updates come only from this repository's GitHub releases and are checked against the release before they install.
- **Redis and Valkey**: tested with both; Valkey servers show as Valkey with their own version, and Valkey-only commands such as `DELIFEQ`, `HSETEX` and `COMMANDLOG` get console suggestions, syntax hints and read-only protection like any other.
- **Light and dark themes**, or follow the system setting.

## Installation

### Windows

1. Download `KeyvalusStudio-Setup.exe` from the [latest release](https://github.com/keyvalus/keyvalus-studio/releases/latest).
2. Run it, accept the license and click **Install**. It installs for the current user, so it doesn't ask for administrator rights.
3. Start **Keyvalus Studio** from the Start menu.

### Linux

1. Download `KeyvalusStudio.AppImage` from the [latest release](https://github.com/keyvalus/keyvalus-studio/releases/latest).
2. Make it executable and start it:

   ```
   chmod +x KeyvalusStudio.AppImage
   ./KeyvalusStudio.AppImage
   ```

The AppImage brings its own .NET runtime. It needs the ICU library, which most desktops have; on a minimal Ubuntu install it with `sudo apt install libicu-dev`.

The app checks for updates when it starts (you can turn this off in **Tools → Options → Environment → Product Update**) and installs new releases from GitHub when you agree; the app restarts to finish.

## Quick start

1. Choose **File → New Connection**.
2. Enter a name, the host and port (`6379` by default) and the password if the server needs one. For production servers, tick **Read-only** on the **Advanced** tab.
3. Click **Test Connection**, then **Connect**.
4. Expand a database in **Server Explorer** and double-click a key to open it. Right-click any node for its actions, or press **Ctrl+T** for a console.

Connections and settings are kept in `%AppData%\Keyvalus Studio` on Windows and `~/.config/Keyvalus Studio` on Linux.

The full user guide is in the [wiki](https://github.com/keyvalus/keyvalus-studio/wiki); **Help → View Help** in the app opens it.

## System requirements

- Windows 10 or 11, 64-bit, with the .NET 10 Desktop Runtime (the installer adds it if it is missing)
- Or 64-bit (x64) Linux with a graphical desktop (X11, or Wayland with XWayland) and the ICU library
- Screen of 1280 × 720 or larger
- Redis 4 or later, Valkey 7.2 or later, or any Redis-compatible server

## Building from source

Requirements: the .NET 10 SDK. The UI is built with Avalonia.

```
dotnet build KeyvalusStudio.slnx -c Release
```

For a Linux build, publish for `linux-x64`; the output folder runs with `./Keyvalus`:

```
dotnet publish KeyvalusStudio.App -c Release -r linux-x64 --self-contained true -o publish-linux
```

| Project | What it is |
|---|---|
| `KeyvalusStudio.App` | The app (Avalonia); builds `Keyvalus.exe` (`Keyvalus` on Linux) |
| `KeyvalusStudio.Core` | Redis access, settings, CSV import/export and other shared code |

## Support

For issues, feature requests or questions, please [open an issue](https://github.com/keyvalus/keyvalus-studio/issues).

## License

© Khvicha Gvalia. All rights reserved. The license terms are shown in the application
(Help > About > License).

Keyvalus Studio includes open-source components (Avalonia, SkiaSharp, Svg.Skia, ScottPlot,
CommunityToolkit.Mvvm, StackExchange.Redis, SSH.NET, BouncyCastle, Newtonsoft.Json, MessagePack,
ZstdSharp, K4os LZ4, Snappier, SshNet.Agent, the Azure SDK (Azure.Identity, MSAL), the AWS SDK and
Microsoft .NET libraries) under their own licenses; see
[THIRD-PARTY-NOTICES.txt](KeyvalusStudio.App/THIRD-PARTY-NOTICES.txt), which is also installed next
to the application.

## Trademarks

Redis is a registered trademark of Redis Ltd. Any rights therein are reserved to Redis Ltd. Any use
by Keyvalus Studio is for referential purposes only and does not indicate any sponsorship,
endorsement or affiliation between Redis and Keyvalus Studio.

Valkey is a trademark of LF Projects, LLC. Keyvalus Studio is not affiliated with or endorsed by
the Valkey project or the Linux Foundation.

## Version

Current version: 1.0.0. The release notes are on the [Releases](https://github.com/keyvalus/keyvalus-studio/releases) page.
