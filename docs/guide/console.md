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

## Suggestions and syntax hints

As you type, the console suggests what comes next, and a line under the input shows the command's syntax and what it does:

```
prod:6379> ZRANGE
ZRANGE key start stop [BYSCORE | BYLEX] [REV] [LIMIT offset count] [WITHSCORES]   Returns members in a sorted set within a range of indexes.
```

- **Commands**: the commands that start with what you typed, each with a short description. After a command such as `CONFIG`, `CLIENT` or `XINFO`, its subcommands.
- **Keys**: where the command takes a key, the key names that start with what you typed, from the console's database. Keys with spaces or quotes are inserted in quotes.

| Key | What it does |
|---|---|
| <kbd>Tab</kbd> | Takes the selected suggestion. With no list open, lists suggestions, and takes the only one at once. |
| <kbd>↑</kbd> / <kbd>↓</kbd> | Move through the list while it is open (otherwise they walk the history). |
| <kbd>Enter</kbd> | Takes the suggestion you moved to with the arrows; otherwise runs the line as typed. |
| <kbd>Ctrl</kbd>+<kbd>Space</kbd> | Lists suggestions, also before you have typed anything (all commands, or keys). |
| <kbd>Esc</kbd> | Closes the list. |

Commands and their syntax come from the server itself (`COMMAND DOCS`, read once per console), so they match its version and modules. Servers before Redis 7 give names and key positions only, without syntax or descriptions. Key names are found with a few short `SCAN` rounds, so in a very large database not every match is listed.

## Console commands

| Command | What it does |
|---|---|
| `SELECT n` | Switches this console's database. The prompt shows it, and other tabs are not affected. |
| `NODE` | On a [Redis Cluster](connections.md#redis-cluster): lists the nodes. `NODE 2` or `NODE host:port` sends commands without a key (`INFO`, `DBSIZE`, `CONFIG GET`) to that node; the prompt shows it. Commands with a key always go to the node that owns the key. |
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
