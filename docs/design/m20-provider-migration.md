# PumaDB.Data.Sqlite migration and compatibility profile

`PumaDB.Data.Sqlite` is a thin .NET 10 ADO.NET wrapper over PumaDB's existing
managed engine. Its reference is **Microsoft.Data.Sqlite 10.0.14**, using the
shipping SQLitePCLRaw 2.1.13 `e_sqlite3` bundle (SQLite 3.53.3). PumaDB targets
SQLite 3.54.0. This is source compatibility within the profile below, not an
unrestricted replacement for every Microsoft.Data.Sqlite application.

The [420-row API contract](../../tests/PumaDB.Data.Sqlite.Tests/Reference/api.json)
and source-case execution ledger (`tests/PumaDB.Data.Sqlite.Tests/Reference/completion-coverage.json`)
are executable inventories. See [qualification](../testing/m20-provider-completion.md)
for the actual host/build results and [performance](../performance/performance-m20-provider-completion.md)
for both engine and provider costs.

## Source migration

1. Replace the package reference with `PumaDB.Data.Sqlite`. The local qualification
   version is `0.1.0-preview.m20`; its exact dependency is the matching PumaDB
   package. It has no Microsoft.Data.Sqlite, SQLitePCLRaw or PumaDB.Async dependency.
2. Change `using Microsoft.Data.Sqlite;` to `using PumaDB.Data.Sqlite;` and rebuild
   the application and any libraries whose public signatures expose those types.
   The assembly names, CLR type identities and signing identities differ. Binding
   redirects cannot turn an already compiled Microsoft-specific consumer into a
   PumaDB consumer. Native SQLitePCL code also requires an application redesign.
3. For generic ADO.NET discovery, register
   `DbProviderFactories.RegisterFactory("PumaDB.Data.Sqlite", SqliteFactory.Instance)`.
   Factory/base-class dispatch, Dapper and `DataTable.Load` use the same consumer
   bodies in differential tests. Neither provider supplies a DataAdapter or
   CommandBuilder.
4. Use private-cache WAL databases and review the file/runtime boundaries below.
   Apply `PRAGMA synchronous=NORMAL` explicitly when NORMAL is intended. The
   default is FULL. Check application SQL against the existing
   [engine feature profile](../reference/feature-matrix.md).

The [ProviderUsage sample](../../samples/ProviderUsage/) demonstrates prepared
parameters, typed/base ADO.NET, readers, transactions, callbacks, incremental
BLOB writes, pooling and primary/extended error handling. It is compiled and
executed by `PumaDB.SamplesTests` in both NORMAL and FULL modes.

## Exact native and runtime boundaries

| Member or capability | Supported behavior / migration boundary |
| --- | --- |
| `SqliteConnection.Handle` | Public native property and getter omitted. No pointer or fake SQLitePCL handle is supplied. |
| `SqliteDataReader.Handle` | Public native property and getter omitted. |
| `SqliteException.ThrowExceptionForRC(int, SQLitePCL.sqlite3)` | Public native helper omitted; normal operations produce managed `SqliteException` diagnostics. |
| `EnableExtensions(false)` | Accepted; enabling on an open connection throws `NotSupportedException` with `PUMA_NATIVE_EXTENSION_UNSUPPORTED`. Deferred enabling/loading fails when opening. |
| `LoadExtension(...)` | Native loading unavailable; a closed connection retains the request and fails on Open, following reference timing while reporting the named boundary. |
| `Password` | Empty accepted. Nonempty rejected with `PUMA_ENCRYPTION_UNSUPPORTED`. The shipping unencrypted reference also rejects passwords, but with its own message. SQLCipher/SQLite3MC and custom native providers are not qualified. |
| `Vfs` | Empty/whitespace and `pumadb` select the existing managed platform VFS. Other values fail with `PUMA_NATIVE_VFS_UNSUPPORTED`; native VFS names are not forwarded. |
| `Cache=Shared`, shared named memory, read uncommitted | Rejected with the named shared-cache boundary. URI `cache=private` overrides the Shared keyword as in SQLite. Private WAL isolation remains supported; no shared-cache emulator is introduced. |
| Native ABI, SQLitePCLRaw provider selection | Unsupported. Native SQLite remains only a test/benchmark oracle. |
| Engine version / optional SQL | Actual engine version and capabilities are reported. Existing FTS4/FTS5/RTREE and default amalgamation features remain available; FTS3 and disabled/legacy engine features are not enabled by this wrapper. |
| `SqliteBlob.Reopen(long)` | Explicit PumaDB addition, implemented by the existing incremental BLOB handle. Successful reopen resets position and updates length. |
| Frameworks / RIDs | Only .NET 10; qualification targets macOS arm64, Windows x64 and Ubuntu 24 x64. No claim for other frameworks, OS versions, RIDs or mobile/browser targets. |

The native omissions are [five inventory rows for three members](../../tests/PumaDB.Data.Sqlite.Tests/Reference/native-signature-boundaries.json).
The BLOB addition and its getter's incidental compiler-generated attribute change
have [separate dispositions](../../tests/PumaDB.Data.Sqlite.Tests/Reference/managed-api-additions.json).
Private managed handles inside the adapter are not a public ABI substitute.

## Existing files and durability

Native SQLite may defer schema/WAL initialization until the first operation.
PumaDB initializes during Open, so those failures can occur earlier. Concurrent
creation receives the logical DefaultTimeout retry budget; zero means no timeout.

New persistent files start in WAL/FULL. Existing WAL databases open in read-write,
read-write-create or read-only mode as applicable. The wrapper never silently
converts a rollback-journal database or relaxes durability to make Open succeed.
Switch to NORMAL only when explicitly requested by the application. Pool reset
and physical connection ownership follow the documented provider lifecycle;
reapply application-specific PRAGMAs as needed when opening a logical connection.

| Existing file state | Outcome |
| --- | --- |
| Valid WAL file, permitted access | Supported; native and managed readers/writers coordinate through the existing host VFS locks. |
| Rollback-format file opened writable | READONLY (8); source bytes remain unchanged. Convert it explicitly with native SQLite, after completing recovery and closing other users. |
| Rollback-format file opened read-only, no recovery required | Read-only snapshot is supported; bytes remain unchanged. The engine's `PRAGMA journal_mode` reports `wal` as its supported mode even though that original header remains rollback format. Do not use this PRAGMA as a file-conversion check. |
| Nonempty `-journal` sidecar | Conservatively rejected as READONLY_ROLLBACK (776), including a non-hot zero-filled sidecar. Native SQLite must recover or verify the state; the wrapper does not delete journal files. |
| Empty `-journal` sidecar | Accepted; fixture bytes remain unchanged. |
| Invalid/corrupt file, permissions or resource failure | Existing engine diagnostics and cleanup apply; no fallback SQLite engine or silent new database is created. |

Rollback journal modes, synchronous OFF/EXTRA, shared cache and broader engine
features remain outside this milestone. The precise engine profile controls SQL
acceptance and diagnostics; matching a connection-string keyword alone does not
establish encryption, native-extension or binary compatibility.

## Async-shaped methods and errors

The Microsoft provider executes its async-shaped database operations synchronously.
This wrapper follows those contracts, including typed/base dispatch, pre-canceled
tokens, synchronous exceptions versus faulted/canceled tasks, transaction methods,
and disposal. `Cancel()` is a no-op in the pinned provider. Cancellation during a
callback or busy wait does not interrupt the operation, and a late cancellation
does not affect the next command. Tests compare those timings directly; no
Task.Run, queue or second execution subsystem is added here.

For queued engine operations, the independent [PumaDB.Async library](async-api.md)
has a different API and cancellation/ownership contract. It is not used to change
ADO.NET behavior. Its costs and the provider's task-shaped checks remain separate
from the 448 synchronous engine scenarios.

Preparation, stepping, callbacks, budgets, open and physical close failures map
to `SqliteException` primary/extended codes. I/O close failures still release the
managed owner and leave the logical connection Closed. StateChanged observer
exceptions preserve the already observable state, as in the reference. Source
tests retain exact reference exception ordering where it is meaningful; declared
unsupported capabilities use named errors instead of successful no-ops.

Two deliberate fixes diverge from reproducible pinned provider defects:

- `M20-NUL-TAIL`: terminate SQL at NUL instead of repeatedly preparing the tail
  indefinitely. Isolated reference processes demonstrate the hang with a watchdog.
- `M20-PREPARE-ACTIVE-READER`: reject unsafe Prepare on a partially prepared active
  reader with InvalidOperationException and preserve that reader. Already prepared
  commands keep the reference no-op behavior. The reference can invalidate its
  active statement and later throw ObjectDisposedException.

Neither issue has been reported upstream by this task. Pool limits, resource
plateaus and physical file replacement checks are explicit PumaDB policies.

## Real consumer limits

Typed provider consumers must be recompiled. Unchanged generic consumer bodies
cover Dapper sync/async, typed values, multiple results, transactions, prepared
reuse, DataTable loading and 128 KiB BLOB streaming. EF Core SQLite **10.0.14**
probes separately exercise DbContext construction, queries, migrations and
transactions with a supplied DbConnection. Those operations work for the tested
model, but EF Core conditionally registers functions only for the concrete
Microsoft connection type. `ef_compare` therefore remains missing with PumaDB.
An EF-specific adapter is required before claiming EF Core provider replacement;
the successful generic DbConnection probes do not remove that boundary.

The M20 packages were built for local qualification. The provider includes
Microsoft's MIT attribution, and the engine package includes SQLite's
public-domain notice. PumaDB's original code is licensed under the
[MIT License](../../LICENSE).
