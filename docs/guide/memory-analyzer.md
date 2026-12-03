[Docs](README.md) / Server

# Memory Analyzer

Find what uses your memory: prefixes, the biggest keys and totals per type.

Open it with **Memory Analyzer** on a connection (Server toolbar or <kbd>Tools</kbd> menu), or **Analyze Memory** on a database to open it with that database already analyzed.

![Memory Analyzer results by prefix](images/memory-analyzer.png)

## Running an analysis

1. Pick the **database**.
2. Optionally narrow it with a **key pattern**, such as `session:*`.
3. Optionally set **Stop after** to analyze only a sample of a big database. SCAN returns keys in an effectively random order, so a sample gives a fair picture.
4. Click **Analyze**. Results fill in while the scan runs; click again to stop.

Each key is measured with `MEMORY USAGE`, along with its type, TTL and element count. The scan uses `SCAN`, so the server is never blocked.

## Reading the results

| Tab | Shows |
|---|---|
| By Prefix | Memory per key prefix as a tree, with the share of everything scanned, the key count, the average size and how many keys have no TTL. Segments that look like IDs are grouped as `{id}`, so `user:1001:cart` and `user:1002:cart` add up under `user:{id}:cart`. |
| Biggest Keys | The 200 largest keys, with type, memory, length and TTL. Double-click one to open it. |
| By Type | Totals and averages for strings, lists, sets, sorted sets, hashes and streams. |

> [!TIP]
> A large **Without TTL** count under a prefix like `session:` or `cache:` is often the first sign of a leak.

---

[← Previous: Import & Export](import-export.md) · [Next: Monitoring & Admin →](monitoring.md)
