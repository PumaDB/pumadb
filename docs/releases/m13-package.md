# PumaDB M13 local preview package

`PumaDB 0.1.0-preview.m13` contains the managed .NET 10 engine and the small
operating-system ABI bridges for **macOS arm64** and **Linux glibc x64**.
**Windows x64** uses Windows system imports directly. These are the three
currently qualified configurations; other architectures and Linux musl are
not qualified by this package. Linux qualification is on Ubuntu 24.04.

This is a locally built development preview. It is not a public release or a
promise that all operations meet the long-term <1.2× SQLite slowdown target.
PumaDB's original source code is licensed under the MIT License. Distribution
of the M13 preview was limited to a local package feed.

Restore from the directory containing the `.nupkg`:

```sh
dotnet add package PumaDB --version 0.1.0-preview.m13 --source /absolute/path/to/feed
```

```csharp
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;

using var db = Database.Open("example.db", new()
{
    Storage = new() { Durability = Durability.Full }
});
db.Execute("CREATE TABLE IF NOT EXISTS items(id INTEGER PRIMARY KEY, name TEXT)");
using var insert = db.Prepare("INSERT INTO items(name) VALUES(?1)").Statement!;
if (insert.BindText(1, "café") != ResultCode.Ok || insert.Step() != ResultCode.Done)
    throw new InvalidOperationException(db.LastError?.Message);
foreach (var row in db.Query("SELECT id,name FROM items ORDER BY id"))
    Console.WriteLine($"{row[0].Integer}: {row[1].GetText()}");
```

Persistent files use WAL/FULL by default; WAL/NORMAL is an explicit option.
NORMAL may lose recent commits after power loss. FULL relies on the host's sync
guarantees. Neither mode is a substitute for backups or physical power-loss
qualification of the actual storage device. Bindings copy caller buffers;
current-row views end at the next step/reset/finalize. Dispose statements before
their database. `Prepare`/`Step`/`Reset` preserve result codes; `Execute`/`Query`
throw on errors. Serialize connection use and use separate connections for
independent work. Async APIs remain M14 work.

Existing writable files must already use WAL and supported schema format 4.
Use the pinned native SQLite tool to recover any hot rollback journal and
convert a rollback database to WAL before opening it writable in PumaDB.
Keep a backup first, close other users, run native `PRAGMA integrity_check`,
`PRAGMA journal_mode=WAL`, and `PRAGMA wal_checkpoint(TRUNCATE)`, then close the
native connection. Check the returned results. Never delete a WAL or journal
to force admission. Use the backup API for a live consistent copy; copying just
the main file while a WAL is active is not a backup.

Native SQLite is a development oracle only. The package contains no SQLite
native library and has no NuGet dependencies. The only native payloads are
`runtimes/osx-arm64/native/libpumadb_vfs.dylib` and
`runtimes/linux-x64/native/libpumadb_vfs.so`. Preserve these runtime assets when
publishing. JIT, trimmed and NativeAOT consumers are validated separately on
each qualified platform. Single-file extraction has not been qualified.

`provenance/sqlite-upstream.json` records the pinned SQLite 3.54.0 source,
archive hashes and source ID. `provenance/qualification.json` binds the package
payload to production source hashes and the M12 qualification records. The
repository's `docs/releases/m13-release-audit.md`, API contract, feature/API
matrices, and M12 performance/qualification reports record the evidence and
intentional differences. WAL-only persistence, managed ownership/runtime
budgets, excluded native pointer ABI/extension loading, legacy features and
compile-disabled SQLite extensions remain deliberate scope decisions.
