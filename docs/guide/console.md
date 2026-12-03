[Docs](README.md) / Working with data

# Console

Run any Redis command with redis-cli style input and output.

Open a console with **Console** on a connection, the Server toolbar, or <kbd>Ctrl</kbd>+<kbd>T</kbd>. Commands run on Keyvalus Studio's own connection, so SSH tunnels and TLS work, and no password ever appears on a command line.

![A console session on a connection, in the bottom panel](images/console.png)

## Typing commands

Type commands exactly as in redis-cli. Double quotes understand `\n`, `\t`, `\"` and `\xHH` escapes; single quotes are taken literally. <kbd>↑</kbd> and <kbd>↓</kbd> walk through your history.

```
SET greeting "Hello,\nRedis"
GET greeting
HSET user:1 name 'Ann "the admin" Smith'
SELECT 2
```

Replies look like redis-cli: `"text"`, `(integer) 5`, `(nil)`, `(error) ...` and numbered, nested lists. Bytes that are not text are shown as `\xHH`.

## Console commands

| Command | What it does |
|---|---|
| `SELECT n` | Switches this console's database. The prompt shows it, and other tabs are not affected. |
| `SUBSCRIBE ch ...` | Prints messages as they arrive (`PSUBSCRIBE` for patterns) until you press <kbd>Esc</kbd>. For a richer view, use the [Pub/Sub window](pubsub.md). |
| <kbd>Esc</kbd> | Stops a running blocking command such as `BLPOP`, `XREAD BLOCK` or `WAIT`. |
| `clear` / `clr` | Clears the console. |
| `help` | Shows this list. |

## What is not available

`MONITOR`, transactions (`MULTI`, `EXEC`, `WATCH`) and connection-state commands (`AUTH`, `HELLO`, `QUIT`) are refused with a reason: the console shares its connection with the rest of the app, and these would break it.

## On read-only connections

The console asks the server which commands write (`COMMAND INFO`) and refuses them before they are sent, along with admin commands such as `FLUSHALL` or `CONFIG SET`:

```
prod:6379> DEL user:1
(error) "Prod" is a read-only connection, so DEL was not run.
```

## Logging

Each command writes one line to the Output window, including refused, failed and interrupted ones. Only the command and key are logged, never values.

---

[← Previous: Pub/Sub](pubsub.md) · [Next: Import & Export →](import-export.md)
