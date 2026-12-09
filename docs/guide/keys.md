[Docs](README.md) / Working with data

# Keys & Values

Browse the keyspace tree, edit every data type, set TTLs and view values in different formats.

![A sorted set open in its key document, with the selected member below](images/keys.png)

## The keyspace tree

When you expand a database, its keys load page by page and are grouped into folders by the connection's namespace separator: `user:1001:profile` sits in *user* → *1001*. Folders are real targets: delete, set a TTL, copy or export a folder and exactly the keys inside it are affected (folder *user* never touches `username`).

The page size is set in <kbd>Options</kbd> → <kbd>General</kbd> → <kbd>Load keys page size</kbd>.

## Filtering

Right-click a database and choose **Filter...** (or <kbd>View</kbd> → <kbd>Filter Database</kbd>). Pick an operator such as *Begins with*, *Contains* or *Ends with* and type part of a key name, or tick **Enter Custom Pattern** to use a Redis glob pattern directly:

```
user:*            every key that starts with "user:"
session:??:*      two characters after "session:"
order:[0-9]*      order IDs that start with a digit
```

**Clear Filter** shows all keys again.

## Editing every data type

Double-click a key to open it in its own tab. The editor matches the type:

| Type | What you can do |
|---|---|
| String | Edit the value in a text editor and save. The key keeps its TTL. A value that isn't text (binary data) can't be edited here; use the [Console](console.md). |
| List | Add, edit and remove items. Only the row you pick changes, even when other items have the same value. |
| Set | Add, edit and remove members. |
| Sorted set | Add members with scores, edit members and scores, remove members. Scores are shown exactly, never rounded. |
| Hash | Add, edit and remove fields, and rename a field. |
| Stream | See the [Streams](streams.md) page. |

> [!NOTE]
> Renaming a hash field, or changing a set or sorted-set member, never overwrites another one: if the new name already exists you are told and nothing changes.

Create a key with **New Key...** on a database or folder: choose the type, name and first value, and optionally a TTL.

## Value views

A value opens in the view that suits it: compressed values decompressed, PHP and Python serialized values decoded, JSON indented, anything else as text. Switch the view to read it in another way:

| View | Shows |
|---|---|
| Text | The value as UTF-8 text. |
| JSON | Indented and validated JSON. Edits must be valid JSON; an unchanged document is not rewritten. |
| MessagePack | Decodes a MessagePack value and shows it as JSON. |
| Protobuf | Decodes Protocol Buffers without a schema (like `protoc --decode_raw`): field numbers instead of names, repeated fields as arrays, nested messages as objects. |
| PHP | Decodes PHP `serialize()` data (Laravel, Symfony and WordPress caches and sessions) as JSON. Objects show their class in `__class`. |
| Pickle | Decodes a Python pickle (Django, Celery and RQ caches) as JSON, without running it: objects show their class in `__class`, and dates and decimals their value. |
| Decompressed | Decompresses gzip, zlib, Deflate, Brotli, Zstandard, LZ4 or Snappy data, then shows what is inside as JSON, text, PHP, Pickle or MessagePack data, or a hex dump. The info line names the format and both sizes. |
| Base64 | Decodes a Base64 value and shows what is inside. |
| Hex | A hex dump of the exact stored bytes. |
| Binary | The stored bytes as bits. |

Every view works on list, set, sorted set and hash elements as well as on string values, using the bytes as stored.

> [!NOTE]
> Editing is only possible in the Text and JSON views, so a decoded view can never write a changed value back by accident.

## TTL

Set or remove a key's expiry with **Set TTL** in the key's tab. Enter a number of seconds, or `-1` to make the key persistent. To set a TTL on many keys, use **Set TTL...** on a database or folder and give a key pattern.

> [!NOTE]
> 0 and negative values other than -1 are refused: in Redis they would delete the key immediately.

## Rename, copy and delete

- **Rename...** uses `RENAMENX`: if a key with the new name exists, you are told and nothing is overwritten.
- **Copy...** copies or moves a key or a whole folder to another database or server.
- **Delete Keys...** on a database or folder deletes every key matching a pattern, page by page.
- **Flush Database** removes every key in the database.

> [!WARNING]
> Deleting and flushing cannot be undone. Take a [backup](import-export.md#backup--restore) first, or open production servers as [read-only](security.md#read-only-connections).

## Copy as Command

**Copy as Command** (on a key, or the **Copy Command** button in its tab) puts redis-cli commands on the clipboard that recreate the key, including its TTL. Binary values are escaped, so the commands are safe to paste into any console:

```
HSET user:1001 name "Ann Smith" plan pro
PEXPIRE user:1001 86400000
```

---

[← Previous: Connections](connections.md) · [Next: Streams →](streams.md)
