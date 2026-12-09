[Docs](README.md) / App

# Security & Updates

Read-only connections, how passwords are kept, and updates.

![A console on a read-only connection refusing HSET and DEL](images/security.png)

## Read-only connections

Tick **Read-only** on a connection's **Advanced** tab. From then on, Keyvalus Studio refuses every change on that server before anything is sent:

- key edits, new keys, renames, TTL changes and deletes;
- bulk operations: delete by pattern, set TTL by pattern, copy, import, flush;
- stream entries, consumer groups and acknowledgements;
- publishing, configuration changes, client kills and slow-log resets;
- write and admin commands typed in the console.

Buttons and menu items for these actions are disabled, the server is marked in Server Explorer, and every refusal is written to the Output window. Reading, browsing, searching, monitoring, the Memory Analyzer and subscribing all keep working.

> [!TIP]
> Make read-only the default for every production connection, and use a separate, writable connection when you really mean to change something.

## Passwords

- Saved passwords are kept encrypted in the connections file, in `%AppData%\Keyvalus Studio` on Windows (encrypted for your Windows account) or `~/.config/Keyvalus Studio` on Linux (encrypted with a key file in that folder that only your user can read). Anyone who can use your account can still connect with them, so do not save passwords on shared machines.
- Turn off **Save Password** on a connection to keep its password in memory for the current session only.
- The console runs commands through the app's own connection, so a password is never put on a command line where other programs could read it.
- With an **SSH Agent** tunnel, the private key stays in the agent: Keyvalus Studio only asks the agent to sign the login.
- With **Microsoft Entra ID** or **AWS IAM** sign-in nothing secret is saved: tokens are fetched when connecting and kept in memory only.

## Updates

Keyvalus Studio is released on [GitHub](https://github.com/keyvalus/keyvalus-studio/releases). When a newer release is published, the app offers to download it:

1. Click **Download**. Only the changes since your version are downloaded when that is possible, otherwise the full package.
2. The download is checked against the SHA-256 listed in the release before anything is installed. If it does not match, nothing is installed.
3. Choose to restart now, or let the update install the next time Keyvalus Studio starts. Your settings are saved first.

On Linux the update replaces your `KeyvalusStudio.AppImage` file with the new version, so keep the AppImage where you can write to it.

Turn the check at startup on or off under <kbd>Options</kbd> → <kbd>Environment</kbd> → <kbd>Product Update</kbd>, and check by hand with <kbd>Help</kbd> → <kbd>Check for Updates...</kbd>.

## Privacy

Keyvalus Studio collects no usage data. It talks to the Redis servers you add and, if enabled, to GitHub to check for a new release. Your connections and settings never leave your machine unless you export them.

## Support

Found a bug or missing something? [Open an issue on GitHub](https://github.com/keyvalus/keyvalus-studio/issues). Include the version from <kbd>Help</kbd> → <kbd>About</kbd> and, if you can, the lines from the Output window.

---

[← Previous: Settings & Themes](settings.md)
