# PumaDB.Async API and architecture

`PumaDB.Async` is an optional library referencing the matching `PumaDB` core. It
provides asynchronous caller completion using bounded blocking workers. SQL, the
pager, WAL, VFS, and application callbacks execute synchronously on a worker. An
idle connection consumes no worker. The synchronous API creates no executor and
retains its direct execution path.

The [M14 feasibility report](async-api-feasibility.md) records the source comparison
and alternatives. This document describes the implemented surface; illustrative
signatures in that earlier report are not binding declarations. Native-style result
codes and the existing [synchronous contract](../reference/api-contract.md) still
govern engine behavior.

## Package and executor ownership

Create a connection with `AsyncDatabase.OpenAsync`, or inspect `TryOpenAsync`'s
`AsyncResult<AsyncDatabase>`. A connection is created on its worker and never adopts
an application's existing synchronous connection. The optional `AsyncExecutor`
defaults to two workers, 128 outstanding requests globally, eight per connection,
16 MiB of retained request inputs globally, and 4 MiB per connection. These limits
are configurable. The process-wide default executor starts lazily; custom executors
must outlive their connections and are disposed explicitly.

Admission returns BUSY with `DiagnosticOrigin.SchedulerCapacity` when a request or
input limit is exhausted. There is no unbounded queue of waiting producers. A
connection has one FIFO and at most one entry in the executor's ready queue. Workers
rotate connections after each request. A long engine operation or callback can
occupy its worker for its entire duration. Cleanup has a coalesced slot per owning
handle and remains admissible when ordinary capacity is full.

The executor wakes the most recently idle worker to reduce worker switching for
consecutive requests. Request selection remains FIFO. Workers wait on events without
spinning; a connection has no dedicated thread or thread-affinity guarantee.

SQL and owned input copying can take caller CPU time. UTF-8 SQL and parameter buffers
are copied during admission, before the method returns its awaitable. Streaming is
lazy: its parameter snapshot is taken when enumeration starts. BLOB Memory buffers
are explicitly leased until completion; callers must not mutate/recycle/dispose
them during the operation. Object-valued SQL bindings retain their existing shared
application-object semantics rather than pretending to deep-copy arbitrary objects.

## API coverage

| Family | Implemented entry points and behavior |
| --- | --- |
| Open and images | `OpenAsync`, `TryOpenAsync`, `DeserializeAsync`, `SerializeAsync`; owned database images and existing size limits |
| Prepare | `PrepareAsync`, `PrepareUtf8Async`; nullable statement for empty input, full owned SQL, exact consumed UTF-8 offset and prepare options |
| Statements | `StepAsync`, `ResetAsync`, `FinalizeAsync`, `DisposeAsync`; ROW/DONE/BUSY and owned row values |
| Coarse prepared work | `RunAsync`, `RunBatchAsync`; bind, consume, and reset on one worker request; no hidden transaction; previous sets can have committed when a later set fails |
| Bindings and values | Synchronous idle-handle `Bind`, `BindValue`, text/blob/NULL/zeroblob, `ClearBindings`, parameter lookup and immutable metadata; values are staged in the facade and applied on the worker |
| SQL convenience | `TryExecuteAsync`, `ExecuteAsync`, `QueryAsync`, `StreamAsync`; callback abort semantics, bounded materialization and pull-based streaming |
| Sessions and transactions | `BeginSessionAsync`, `BeginTransactionAsync`, session commands, `TryCommitAsync`/`CommitAsync`, `TryRollbackAsync`/`RollbackAsync`, savepoint/release/rollback-to; disposal aborts children and rolls back an unfinished transaction |
| Maintenance | `CheckpointAsync`, `FlushCacheAsync`, `ReleaseMemoryAsync`; existing WAL modes and checkpoint counters |
| BLOBs | `OpenBlobAsync` on connection/session, `ReadAsync`, `WriteAsync`, `ReopenAsync`, `CloseAsync`, disposal; cached Length/Writable |
| Backup | `BeginBackupAsync`, `StepAsync`, `FinishAsync`, `BackupToAsync`; atomic reservation of both idle connections in the same executor, bounded page steps and original error codes |
| Statement inspection | `GetQueryPlanAsync`, `GetExpandedSqlAsync`, `GetColumnMetadataAsync`, `GetStatusAsync`; owned results |
| Connection controls | `ConfigureAsync`, `SetLimitAsync`, `GetStatusAsync`, `ControlFileAsync`, `GetDatabasesAsync`, table metadata, client data and last-insert-rowid setting |
| Callback policy | Async registration/replacement of busy/progress/authorizer/trace/update/commit/rollback/WAL/autocheckpoint/collation-needed callbacks; callback bodies remain synchronous |
| Extensions | Async scalar/aggregate/window/collation/module/FTS tokenizer/FTS auxiliary/RTREE registration and auto-vacuum handler; `AsyncRegistration.DisposeAsync` releases on a worker |
| Close | `TryCloseAsync`, `CloseDeferredAsync`, `DisposeAsync`; strict BUSY versus deferred physical completion |
| Independent control | Synchronous `Interrupt`; process-global EngineInfo and CPU-only SQL/value/string/URI helpers remain synchronous |

The initial convenience surface intentionally does not expose raw statement
enumeration, raw tokenizer leases, an arbitrary delegate-to-worker escape, awaitable
extension callbacks, or separate async equivalents of every alias/accessor. Use
owned metadata/results and supported registration methods. `SetExplainMode` and the
unsupported lock-timeout control remain synchronous-only; prepare EXPLAIN SQL for
async query plans. Async does not restore excluded SQLite features. These are explicit
surface boundaries, not claims that the native inventory has gained 739 async methods.

## Reservations and callbacks

An active statement or BLOB reserves its connection until completion/reset/close.
An `AsyncSession` or `AsyncTransaction` holds an explicit logical reservation across
application awaits. Multiple idle prepared statements are allowed; only one active
execution per connection is supported. Unrelated operations return ownership BUSY.
Requests accepted before another request establishes a reservation are checked again
at dispatch, so they cannot accidentally join the new transaction.

Transaction-control SQL is accepted only through a session. Unscoped scripts are
parsed in full before executing their first statement; transaction keywords inside
strings/comments or trigger bodies are not mistaken for top-level commands. A failed
commit retains its transaction when the engine does. Savepoints retain SQLite naming
and ordering rules. Attached databases retain per-file WAL atomicity.

One successful script preflight can be reused for identical SQL at the same limit
revision. The cache retains at most 16 KiB of UTF-8 and its immutable SQL string.
It caches syntax/transaction validation and encoding, not compilation or authorization.
Each statement is still prepared at execution time; semantic errors in later
statements can follow earlier committed effects, as in synchronous execution.

Callbacks run on the current worker and may use the nested synchronous API where its
existing contract permits. Raw database/statement references obtained from callbacks
cannot later execute on an application thread: core ownership guards reject that
access before taking a connection lock. Async work on the callback's executing
connection fails immediately to avoid enqueue-and-wait deadlock. No synchronization
context is captured, and no CLR monitor remains held across an await. Callback
bodies must not block waiting for async worker work on other connections either:
a bounded pool can run out of workers if callbacks wait on each other. Use the
permitted nested synchronous callback API or return before scheduling more work.

Backup requires distinct connections using the same executor. Both owners are acquired
atomically while idle. Opposite-direction or otherwise conflicting admission returns
BUSY. Both are reserved until Finish; source mutation during an incremental async
backup is deliberately excluded in this initial facade. The core's page-size-changing
backup remains available, including its potentially long final worker step. The
convenience method does not silently retry BUSY/LOCKED or replay writes.

## Results, cancellation, and close

`AsyncResult<T>` contains the result code, owned error, operation snapshot, cancellation
observation, publication effects, diagnostic origin and any separately captured cleanup
error. Snapshot state is captured before another request can execute. ROW/DONE are
successful engine results. Cancellation before execution returns INTERRUPT; active
work preserves the engine's terminal code and records token observation separately.
For example, cancelling a busy handler can end with BUSY. The result-code API's Task
does not become cancelled. Argument errors still throw.

Unchanged immutable snapshots and transaction maps may be shared between results.
Consumers can retain earlier results across later transaction and schema changes.

`ThrowIfFailed` throws `AsyncOperationCanceledException` only for token-driven
INTERRUPT with no reported publication and successful cleanup. Errors after an earlier
statement committed, or uncertain persistence, throw `AsyncDatabaseException` carrying
effects. Publication records distinguish Published and Indeterminate by schema;
an empty list means no commit publication was recorded during this request. This does
not undo prior requests or application callback side effects. Completed statements and
the UTF-8 execution offset are recorded for scripts; batches record completed sets.

Queued cancellation removes the request before completing it. Active cancellation
targets the current request under the same control lock used for execution handoff.
It cannot forcibly stop an OS call or a callback: completion waits for that call and
safe cleanup. Paused statement cancellation schedules a generation-checked abort;
reset/reuse invalidates old registrations. A successful commit wins over a late token
request and reports TooLate. WAL publication is recorded inside the pager before
Finish clears its flags, including exceptions raised after publication. Failed write
attempts conservatively report Indeterminate. NORMAL and FULL retain their original
sync ordering and durability promises.

Normal Reset/Finalize or early stream disposal can complete and commit DML RETURNING,
matching the synchronous engine. Cancellation uses a distinct VM abort path. Cancelling
an active writable BLOB aborts its transaction before close, potentially rolling back
the entire explicit transaction. An application needing control over early termination
should use an explicit transaction.

Streaming defaults to 64 rows/64 KiB per batch, one batch at a time, without speculative
prefetch. A larger single row may exceed the batch byte target, bounded by the SQL value
limit. Retained rows belong to the consumer. A slow consumer retains its snapshot and
can delay checkpoint progress. Query and prepared-batch materialization default to a
16 MiB result budget; callers can adjust it or stream instead.

Strict close drains accepted requests, then returns BUSY if children or reservations
remain. Deferred close stops new connection work and returns a receipt whose Completion
waits for physical close. Existing children can finish. Dispose children/sessions before
awaiting parent disposal; otherwise the parent correctly waits for those owners.
Cleanup has no cancellation deadline and repeated handle disposal observes its retained
completion. Custom executor disposal rejects live connections rather than abandoning
their workers.

## Qualification and performance

### Core integration and SQLite correspondence

The facade does not replace SQLite-style execution with a second query engine.
Prepare/step/reset and BLOB/backup calls delegate to the existing managed API.
The source mapping in the [feasibility review](async-api-feasibility.md#engine-and-sqlite-source-comparison)
still applies: `vdbe.c`/`vdbeaux.c` govern statement completion versus abort,
`wal.c` publication and checkpoint ordering, and `backup.c` incremental copying.

Small core hooks enforce contracts the facade cannot infer safely after a call:

- `Database.AsyncOwnership` rejects escaped raw handles, scopes interrupts to
  the executing worker, and captures per-operation cleanup/publication records.
- `PagePager.Commit` records publication before transaction cleanup clears the
  WAL flag. It preserves the existing append, FULL sync, index publication and
  error-cleanup order. Failed write attempts conservatively record uncertainty.
- `WalLog.Checkpoint` polls at safe frame boundaries, preserving WAL-before-data
  synchronization and data-before-backfill publication. A cancelled copy retains
  committed WAL recovery data.
- Statement/BLOB abort helpers distinguish token-driven rollback from normal
  reset/finalization, which can commit. Busy-wait cancellation retains the actual
  engine BUSY result, as specified in the feasibility contract.

Ordinary synchronous connections do not create workers, cancellation registrations,
snapshots or publication lists. Their hot paths do gain ownership branches and
optional null observer checks, so the synchronous regression measurements remain
part of async acceptance.

### Supported scope

The initial delivery targeted local macOS. M18's final confirmation runs the full
async and sample suites in Debug and Release on macOS arm64, Windows x64 and the
dedicated Ubuntu 24 VM, plus a package-only async consumer on each host. See the
[current validation](../testing/validation-m18.md). The core package also passes
JIT, trimmed and NativeAOT deployment checks; those core checks do not establish
NativeAOT qualification of the async facade. The executor uses portable managed
threads and the existing platform VFS, with no native SQLite execution fallback.
True suspendable VFS/pager/VM execution and dedicated-thread affinity are deferred.

Per the implementation request, the established native comparison and its 448 identities
remain **synchronous-only**. The async library has a smaller eight-scenario check of
async/same-managed-sync overhead, latency, allocations and caller responsiveness.
It does not claim reduced single-query latency or <1.2× async overhead. See the
[performance report](../performance/performance-m14.md) and
[test qualification](../testing/m14-async.md).
The [macOS optimization follow-up](../performance/performance-m14-async-optimization.md)
records worker reuse, snapshot/batch changes and their paired measurements.
