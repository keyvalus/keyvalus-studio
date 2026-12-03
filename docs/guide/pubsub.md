[Docs](README.md) / Working with data

# Pub/Sub

Listen to channels and patterns live and publish messages.

Open the window with **Pub/Sub** on a connection, the **Pub/Sub** button on the Server toolbar, or the <kbd>Tools</kbd> menu. Each connection has one Pub/Sub tab.

![The Pub/Sub tab with a pattern and a channel subscription, live messages and server channels](images/pubsub.png)

## Subscribing

Type a channel name and press <kbd>Enter</kbd> or click **Subscribe**. A name with `*`, `?` or `[ ]` is subscribed as a pattern (`PSUBSCRIBE`); untick **Pattern** to subscribe to such a name literally.

```
orders                 one channel
news.*                 every channel that starts with "news."
__keyspace@0__:*       keyspace notifications for db0 (needs notify-keyspace-events)
```

**My Subscriptions** lists what this window listens to, with a message count for each. Select subscriptions and click **Unsubscribe** (or press <kbd>Delete</kbd>) to stop them. Closing the tab, or the connection, unsubscribes everything.

## Watching messages

Each message shows its time, channel, the pattern that matched it, its size, and the first line of its text. Click a message to see all of it in **Selected Message**; JSON is indented, and values that are not valid text are shown with `\xHH` escapes instead of being garbled.

- The list follows new messages. Click an older one to stop following; select the last row to follow again.
- **Pause** (under the list) freezes the list while messages keep arriving; the counter next to it shows how many are waiting. **Resume** adds them.
- **Clear** empties the list. The newest 10,000 messages are kept.

## Server channels

**Server Channels** lists every channel that has subscribers on the server, from any client, with how many each has (`PUBSUB CHANNELS` and `NUMSUB`), and the number of pattern subscriptions. Double-click a channel to subscribe to it. Click **Refresh** to update the list.

## Publishing

Enter a channel and a message in **Publish** and click the button or press <kbd>Ctrl</kbd>+<kbd>Enter</kbd>. The result shows how many clients received it.

> [!NOTE]
> Publishing is turned off on [read-only](security.md#read-only-connections) connections, because services listening on a channel may act on what they receive. Subscribing still works.

---

[← Previous: Streams](streams.md) · [Next: Console →](console.md)
