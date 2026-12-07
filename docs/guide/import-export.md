[Docs](README.md) / Working with data

# Import & Export

Move keys in and out as CSV, copy databases, and back up or restore.

![The Export Keys wizard listing the keys a pattern matches](images/import-export.png)

## Exporting keys

Choose **Export Keys...** on a database, folder or key (also on the Database toolbar). The wizard asks for:

- **Source**: the key type to export and a key pattern, such as `user:*`.
- **Output**: one CSV file for all keys, or a separate file per key, optionally with a timestamp in the file name.
- **Errors**: abort at the first error, ask you each time, or ignore errors and carry on.

Files are standard CSV (RFC 4180) that open in Excel. Each file records the key type, so it imports back exactly. In separate-file mode, key names are turned into file names that are valid on both Windows and Linux.

## Importing keys

Choose **Import Keys...** on a database (or the Database toolbar) and pick one or more CSV files. Files exported by Keyvalus Studio are recognized automatically; for other CSV files, choose the key type yourself. The wizard lists the keys it found, with any problems, before anything is written.

Then choose what happens to keys that already exist:

| Option | Effect |
|---|---|
| Skip | Existing keys are left alone. The check and the write happen together, so a key created meanwhile is never overwritten. |
| Replace | The existing key is deleted and written again from the file, in one transaction. |
| Merge | Values from the file are added to the existing key: list items appended, set and hash members added or updated. |

Strings, lists, sets, sorted sets, hashes and streams can all be imported. As with export, you choose whether errors abort, ask, or are ignored.

## Copying databases

**Copy Database...** (and **Copy...** on a folder or key) copies or moves keys to another database on the same server or on another connection. Keys are transferred with `MIGRATE`, which also works with password-protected targets.

## Backup & restore

**Backup...** on a server starts a background save (`BGSAVE`) and waits until the server reports that the snapshot was written, or tells you that it failed. **Restore...** copies keys back into a database from another database or server.

> [!TIP]
> Take a backup before deleting keys by pattern or flushing a database.

## Moving your settings

<kbd>Tools</kbd> → <kbd>Import and Export Settings...</kbd> saves your options, fonts and categories to a `.kssettings` file and loads them on another machine. Connections are moved separately, from the <kbd>File</kbd> menu: see [Connections](connections.md#importing-and-exporting-connections).

---

[← Previous: Console](console.md) · [Next: Memory Analyzer →](memory-analyzer.md)
