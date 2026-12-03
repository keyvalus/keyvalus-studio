[Docs](README.md) / Working with data

# Streams

Read, add and trim stream entries and manage consumer groups.

Open a stream key like any other key. The window lists entries newest first, each with its ID and its fields as JSON.

![A stream key: entries newest first, the selected entry shown as JSON](images/streams.png)

## Reading long streams

The first load shows the newest entries, up to the load limit. The status line says how many are loaded out of the total, for example *Newest 50,000 of 50,020 entries*. Click **Load Older** to page further back; it disappears once everything is loaded.

## Adding entries

Click **Add**. Leave the ID as `*` to let Redis create it, or type an explicit ID such as `1763460000000-0`. Fields can be entered as JSON or as one `field value` pair per line:

```
{ "item": "keyboard", "qty": "1" }

item keyboard
qty 1
```

Both forms keep repeated field names, which Redis allows.

## Deleting and trimming

Select an entry and click **Delete** to remove it (`XDEL`). Entries cannot be edited: stream entries are immutable in Redis.

**Trim...** removes old entries in one go (`XTRIM`):

- **Maximum length** keeps the newest N entries.
- **Minimum ID** removes every entry older than an ID.
- **Approximate** (on by default) lets Redis trim only whole internal nodes. It is much cheaper and may keep a few more entries than asked.

## Consumer groups

Click **Groups** to see the stream's consumer groups with their consumers, pending counts and lag.

| Action | What it does |
|---|---|
| New Group... | Creates a group that starts reading at the end (`$`), the beginning (`0`) or a given ID. |
| Set Position... | Moves where the group continues reading (`XGROUP SETID`). |
| Delete Group | Removes the group and its pending entries. |
| Delete Consumer | Removes a consumer; its pending entries are dropped with it. |

## Pending entries

Pick a group to list the entries delivered to its consumers but not acknowledged yet, with how long each has been idle and how often it was delivered. Select one or more rows, then:

- **Acknowledge** marks them as processed for the group (`XACK`).
- **Claim...** hands them to another consumer, optionally only those idle for a minimum time (`XCLAIM`). Use it to rescue work from a consumer that crashed.

> [!NOTE]
> On a [read-only](security.md#read-only-connections) connection the stream and its groups can be inspected, but every action that changes them is disabled.

---

[← Previous: Keys & Values](keys.md) · [Next: Pub/Sub →](pubsub.md)
