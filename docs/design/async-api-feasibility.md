# M14 — Async API feasibility and proposed contracts

Status: **historical feasibility decision; implementation now documented in
[PumaDB.Async API and architecture](async-api.md)**. Reviewed
2026-10-21 against repository revision `fb496144`, the M13 synchronous engine, and
pinned SQLite 3.54.0 (`be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3`).
The names and signatures below are proposals, not APIs available in the package.
The [experimental measurements](../performance/performance-m14-feasibility.md) and
[isolated harness](../../tools/experiments/m14-async-feasibility/README.md) satisfy
the prototype item in [M14](../archive/todo-m0-m17-2026-10-21.md#m14--async-api-feasibility-implementation-and-testing).
No implementation, qualification or delivery item is completed by this report.

## Decision

An async **caller API is feasible** using bounded blocking workers, with exclusive
ownership of each connection and coarse work requests. Select that model for the
first implementation. Keep the existing synchronous engine/API and its direct
execution path. Use a separately owned `AsyncDatabase` facade; do not add an async
method that silently borrows a caller's live `Database`.

The worker executes a complete synchronous engine call, releases all CLR monitors,
captures its result, then completes the awaitable. A read cursor, transaction or
backup can retain a logical connection reservation between calls without retaining
a thread. Different connections can execute on different workers, subject to WAL's
existing many-readers/one-writer rules. This improves caller responsiveness; it does
not make the storage calls nonblocking or promise faster single-query execution.

Do not select a fully awaitable VFS/pager/VM now. The performance experiments show
useful responsiveness without rewriting the storage algorithms, and show that
scheduling at each tiny API call would be expensive. A real suspendable engine is
a separate, substantially larger project. An inline, already-completed `ValueTask`
is a useful measurement control but does not satisfy the responsiveness contract.

The first implementation must add **ownership guards, operation-scoped diagnostics
and commit-outcome recording**, not merely wrap calls in `Task.Run`. Those missing
facilities are why the experiment is not a supported implementation.

## API coverage and classification

The current [957-entry native inventory](../reference/api-matrix.md) contains 614
managed adaptations, 125 retained entries and 218 exclusions. The supported 739
entries include constants/types and collapsed encoding variants, not 739 methods.
The [M10 mapping](../milestones/milestones-m10.md),
[current contract](../reference/api-contract.md) and M11 extension mappings remain
the authoritative synchronous surface. The following classifies all its families.

**C** means CPU/memory work with no intended file I/O, **B** means potentially
blocking I/O, waits or application callbacks, and **O** means dependent on outstanding
connection/child work. A cheap method that takes `Database.Gate` can still block behind
another call today; C does not authorize racing a running async operation.

| Current family / representative calls | Class and reason | Proposed treatment |
| --- | --- | --- |
| `Open` / `TryOpen`, URI processing, schema initialization | B: open/stat, locks, WAL recovery, schema pages, option callbacks | `OpenAsync` / `TryOpenAsync`; worker owns connection from creation, including failed-open cleanup |
| `Prepare(string/ReadOnlySpan<byte>)`, reprepare | C+B+O: tokenize/compile, authorize, schema reads, SQL/tail decoding | `PrepareAsync(string)` and distinctly named `PrepareUtf8Async(ReadOnlyMemory<byte>)`; owned SQL and exact UTF-8 tail offsets |
| `Statement.Step` | C+B+O: CPU loops, cache misses, spill, busy callbacks, implicit commit | `StepAsync` result with ROW/DONE/extended code and an owned row on ROW; no borrowed column spans in this result |
| `Execute` / `TryExecute`, row callbacks | C+B+O: multiple statements, callbacks and possibly multiple commits | `ExecuteAsync` / `TryExecuteAsync`; one serialized request; synchronous row callback stays on worker, with existing abort semantics |
| `Query` materialization | C+B+O: engine work and owned-result allocation | `QueryAsync` plus optional `StreamAsync`; materialization stays bounded by caller limits, no hidden unbounded prefetch |
| BEGIN/COMMIT/ROLLBACK, savepoints, transaction state | B+O, even COMMIT/ROLLBACK may invoke callbacks or I/O | Explicit `AsyncSession` / `AsyncTransaction` ownership; state is returned as a snapshot, savepoints retain SQLite semantics |
| `Checkpoint` / `TryCheckpoint`, `FlushCache`, `ReleaseMemory` | B+O: WAL/backfill/sync, dirty spill or ownership cleanup | Async maintenance methods; preserve checkpoint mode/frames and cache-flush result; memory release is not assumed trivial |
| `OpenBlob` / `TryOpenBlob`, Read/Write/Reopen/Close | B+O: cursor/pages, expiration, last writer close may commit | Async handle methods using `Memory<byte>` / `ReadOnlyMemory<byte>`; synchronous cached Length/Writable |
| `BeginBackup` / `TryBeginBackup`, Step/TryStep/Finish, `BackupTo` | B+O: **two connections**, snapshot, restart, I/O, final publication | Async session with two-connection reservation, bounded page-step requests, explicit finish result and completion |
| `Serialize` / `Deserialize` | C+B+O: whole image copies, WAL reads, validation; large allocation | Async owned-image operations with existing maximum-size limits; no NOCOPY escape |
| `TryClose`, deferred `Dispose` | B+O: active children, rollback, checkpoint-on-close, destructors | `TryCloseAsync`, deferred-close receipt and `IAsyncDisposable`; distinguish request acceptance from physical close |
| Statement Reset/Finalize/Dispose | B+O: execution cleanup and **RETURNING completion can commit** | `ResetAsync`, `FinalizeAsync`, `DisposeAsync`; return prior error before cleanup overwrites it |
| Bind/BindValue/Text/Blob/ZeroBlob, ClearBindings, parameter lookup | C+O: copies/conversions; no inherent I/O | Keep synchronous on an idle, exclusively owned statement; fail fast on illegal overlap rather than wait on an executing monitor |
| Column conversion, `CopyValue`, `SqlValue` operations | C+O for live statement; C for owned values | Worker copies ROW values before handoff; getters/conversions on owned rows remain synchronous. No async GetInt64/IsNull |
| Statement SQL, names/counts, cached readonly/explain flags | C+O, with statement lifetime/version constraints | Immutable metadata snapshots, synchronously readable; refresh after reprepare in the operation result |
| Expanded SQL, query plans, origin/table-column metadata | C+B+O: formatting may be large; resolution can touch schema/callbacks | `GetMetadataAsync` / `GetQueryPlanAsync` / `GetExpandedSqlAsync` when accessing engine state; already returned snapshots remain synchronous |
| Changes, total changes, last insert rowid, errors, transaction status | C+O: mutable connection state | Include owned snapshot in every async result. Do not require a separate post-await `LastError` read |
| Limits, db_config, file controls, status, attached DB/statement enumeration | C+B+O: some controls stat/remap/spill or affect execution | Worker configuration/inspection requests return owned snapshots; static enums/known immutable options remain synchronous |
| Function/collation/module registration and release, client data | C+B+O: invalidates programs, may invoke destroy callbacks | Serialized async registration/release; root delegates through last use. Callback bodies stay synchronous |
| Busy/progress/authorizer/trace/update/commit/rollback/WAL/autovacuum hooks | B+O: arbitrary synchronous caller code; current reentrancy restrictions | Set/replace through worker, invoke inline during the engine call; no awaitable hook overloads |
| FTS4/FTS5 tokenizer, auxiliary, RTREE geometry/query, virtual-table hooks | C+B+O: tokens, postings, merges, callbacks, virtual transaction phases | Execute within the same worker/request. Retain supported hooks and callback-scoped spans; no async extension ABI |
| `Interrupt`, interrupted observation | Independent atomic control | Keep synchronous and independently callable; token adapter targets an operation generation, not just a connection |
| `EngineInfo` initialize/configure/shutdown, version/options/status/buffer limits | C with short global synchronization; shutdown reports BUSY | Keep synchronous; process policy freezes as today, no implicit shutdown while async connections exist |
| Format/strings, completeness/keywords, LIKE/GLOB, URI/value helpers | C, possibly input-sized | Keep synchronous; optional application offload is not a database async API |
| Randomness / explicit `SqliteUtilities.Sleep` | OS service / intentionally blocking sleep | No engine async equivalents; application may use `Task.Delay`, which is not a SQLite VFS sleep replacement |
| Excluded journal modes, shared cache, legacy controls, loadable C ABI, compile-disabled features | Excluded | Async does not restore the 218 excluded inventory entries |

Future implementation must update the API matrix only when the corresponding async
family is implemented and tested. Do not reclassify current synchronous coverage
as async coverage. Async virtual-table methods and raw buffer/handle escapes are
explicitly deferred; ordinary synchronous virtual tables remain usable on workers.

## Engine and SQLite source comparison

Source locations below refer to the reviewed revision, with symbol names retained
for navigation as line numbers change. None of these engine paths currently awaits.

| Layer | PumaDB path and actual work | Pinned SQLite equivalent | What real suspension would require |
| --- | --- | --- | --- |
| OS reads/writes | [MacOsVfs](../../src/PumaDB/Platform/MacOsVfs.cs) Read/Write/WriteGathered call pread/pwrite/pwritev, retry short I/O/EINTR, zero-fill short reads | [os_unix.c](../../vendor/sqlite/source/src/os_unix.c), unixRead:3512, unixWrite:3643, seekAndRead/seekAndWrite | Owned buffer/request lifetime and partial-result state; defer errno capture safely; never hold a Span across await |
| Durability and metadata | MacOsVfs.Sync:239, SyncDirectory, open/stat/truncate/close; [native shim](../../src/PumaDB/Platform/Native/pumadb_vfs.c) uses F_FULLFSYNC when requested | os_unix.c full_fsync:3778, unixSync:3911; directory sync and fullfsync policy | Explicit ordering and blocking fallback for sync/metadata; F_FULLFSYNC is not replaced by a completed write |
| Locks / busy waits | MacOsVfs registry monitors and fcntl nonblocking locks; [busy timeout](../../src/PumaDB/Api/Database.Configuration.cs) sleeps up to 100 ms per retry; WalLog.Lock retries callbacks | os_unix.c unixLock:1866/unixSleep:7143; pager_wait_on_lock:4000; walBusyLock:2189; main.c busy callback | Separate OS/logical ownership from CLR monitor ownership. Awaitable retry requires resumable acquisition and exact callback/count/deadline rules |
| Pager/cache | [PagePager](../../src/PumaDB/Storage/PagePager.cs) Begin:225, ReadPage:306, borrow/copy, spill, undo, Commit:532, Checkpoint:674, Dispose:694 | [pager.c](../../vendor/sqlite/source/src/pager.c) sqlite3PagerGet:5788, CommitPhaseOne:6527, CommitPhaseTwo:6764 | Keep page leases/version and dirty/undo state live; reconstruct stack locals and resume partial writes; do not allow another operation to evict borrowed data |
| WAL publication | [WalLog](../../src/PumaDB/Storage/WalLog.cs) Append, Publish:507 writes/syncs FULL frames before Index.WriteHeader; CommitPublished then set | [wal.c](../../vendor/sqlite/source/src/wal.c) walFrames:4124, sqlite3WalFrames:4361, walIndexWriteHdr | Phase-specific cancellation and publication ledger; preserve sector padding, checksums, barriers and locks across I/O completion |
| Checkpoint/recovery | WalLog.Checkpoint:553 locks readers/writer, syncs WAL, copies safe pages, syncs DB, publishes backfill; recovery rebuilds index | walCheckpoint:2281 and sqlite3WalCheckpoint:4387; native page loop checks isInterrupted | Add cancellation only at verified safe loop boundaries. Current managed checkpoint copy loop has no equivalent per-page interrupt check; wrapping it cannot give prompt cancellation |
| B-tree / overflow | [BtreeDatabase](../../src/PumaDB/Storage/BtreeDatabase.cs) SeekTable:256/SeekIndex:430, [BtreeReadCursor](../../src/PumaDB/Storage/BtreeReadCursor.cs), payload chains, balance/insert/delete | [btree.c](../../vendor/sqlite/source/src/btree.c) sqlite3BtreeNext:6416, sqlite3BtreeInsert:9441, commit phases:4343/4432 | Continuations for traversal, compare and mutation, preserved cursor version/bookmark/undo; callbacks and page leases cannot remain stack-borrowed |
| VM / query CPU | [Statement.Step](../../src/PumaDB/Api/Statement.cs):154 holds Gate; [VmMachine](../../src/PumaDB/Vm/VmMachine.cs) saves pc/cursors at ROW but query IEnumerator.MoveNext, sorting, JSON, FTS merges and RTREE loops are synchronous | [vdbe.c](../../vendor/sqlite/source/src/vdbe.c) sqlite3VdbeExec:903, check_for_interrupt:1148, OP_ResultRow:1807, OP_Transaction:4246 | ROW is already a resumable API boundary, **not** an arbitrary I/O suspension point. Heap continuation state needed inside execution; preserve ExecutingScope/CurrentStatement/QueryContext handoff |
| Finalization / transactions | VmMachine.Dispose:192 completes buffered DML RETURNING; StatementScope.Complete commits; BlobHandle.Dispose:296 may commit; connection close rolls back explicit transaction | vdbeapi.c reset/finalize, vdbeaux.c sqlite3VdbeHalt, vdbeblob.c close, main.c close | Cleanup can write/sync/callback. Cancel-and-drop, or treating all disposal as rollback, changes existing semantics |
| Backup | [Database.Maintenance](../../src/PumaDB/Api/Database.Maintenance.cs) BackupGate plus source/destination gates, snapshot restart, final copy/commit | backup.c sqlite3_backup_step/finish | Atomic two-owner handoff and finalization outcome; page-size conversion's final rebuild is not bounded by requested page count |

`IVfsMapping.Bytes` and pager borrowed spans expire with their mapping/cache owner;
even mmap page faults can block. “Cache hit” cannot safely be determined by a public
Step wrapper before running the engine. SQL CPU work and application callbacks can
also make an operation slow without any read syscall.

The current `Database.Interrupt` publishes pager flags before its connection flag
without acquiring Gate. `ClearIdleInterrupt` clears them only when no statement is
busy, like `vdbeapi.c:sqlite3Step`. A statement paused at ROW is still busy. The async
design must not let cancellation of one execution poison another paused execution.

## Execution model alternatives and platform requirements

| Candidate | Caller / storage behavior | Costs and decision |
| --- | --- | --- |
| Immediate completed Task/ValueTask facade | Caller performs all SQL/I/O before receiving the awaitable | Almost no scheduling cost, but blocks; retained only as experimental control |
| Unbounded Task.Run per API call | Offloads blocking work to the general pool | No admission/transaction ownership; queue growth and starvation; not selected |
| Bounded shared blocking workers, serialized per connection | Caller receives an awaitable; worker blocks inside unchanged engine | Selected. Bound worker count and accepted requests; amortize dispatch through batches; independent connections share capacity |
| Dedicated thread per connection | Same offload, stable thread affinity | Simpler affinity for special callers but one stack/thread per idle connection; no observed need in current engine. Deferred optional policy; not measured separately |
| Awaitable VFS through pager/B-tree/VM | Can release a worker during supported I/O | Large state-machine/lifetime redesign; synchronous OS calls and callbacks still need fallback. Deferred pending a distinct measured benefit |

The experiment uses one bounded lane because it measures one connection/caller.
It does **not** implement or validate the proposed multi-connection executor. A
shared executor would use dedicated blocking threads and normal Task continuations,
with an explicit shutdown/drain lifecycle. Start qualification with configurable
worker count 1–4, queue capacity 8 per connection and 128 accepted waiting requests
globally. These are initial limits, not auto-tuned promises. Idle connections do not
reserve threads; one long engine call can occupy one worker for its full duration.

Admission must be nonblocking and bounded in both items and retained input bytes.
No unbounded set of `Channel.WriteAsync` waiters is allowed behind a bounded channel.
Reject excess requests before accepting/copying payload ownership with BUSY plus
`DiagnosticOrigin.SchedulerCapacity`; native BUSY retains `DiagnosticOrigin.Engine`.
Use an explicit payload budget (initial qualification setting: 16 MiB globally,
4 MiB per connection; larger requests require a configured increase). Cleanup uses
one coalesced pending-close slot per owner and remains admissible under saturation.
Do not permanently consume a worker while waiting for a logical owner.

Completion of a quantum rotates eligible connections fairly. A quantum is one engine
call or bounded row/backup batch, not an instruction-time preemption guarantee.
Built-in busy sleeps and user callbacks occupy a worker. They are included in
capacity accounting; do not recursively grow the executor to hide them.

Memory cost is worker stack reservation/commit plus bounded queue items, owned input
copies, outputs and existing pager/query budgets. Actual stack commitment depends on
runtime/OS; no measured per-thread MB claim is made. The pilot adds about 209–239
managed bytes per dispatched job; cancellation registrations, ownership guards and
diagnostic snapshots are absent and must fit the later budget or be reported.

| Platform | Available mechanisms / source evidence | Required future work |
| --- | --- | --- |
| Local macOS | Existing pread/pwritev, fsync/F_FULLFSYNC and fcntl; Apple documents dispatch I/O and POSIX AIO; inspected .NET 10.0.0 Unix RandomAccess source queues async operations to a thread-pool value-task source | First implementation keeps blocking VFS on workers. Any later AIO/dispatch adapter needs short-I/O, completion, cancellation, buffer lifetime and exact fullfsync/directory-sync semantics; no assumption that an async file API removes kernel/worker blocking |
| Windows | Existing synchronous handle/ReadFile/WriteFile/FlushFileBuffers adapter; overlapped I/O and IOCP are possible future mechanisms | Worker model should preserve current adapter. An overlapped design needs compatible handle flags, per-request OVERLAPPED lifetime, completion drain after CancelIoEx, safe handle/lock/mapping coexistence and full WAL validation |
| Linux | Existing pread/pwritev/fsync/fdatasync and locks; io_uring submission/completion model is available in documented kernels | Probe kernel/filesystem/sandbox support before optional io_uring; retain bounded blocking fallback, drain completion before releasing buffers/fds; preserve sync and directory ordering |

Primary platform references, reviewed 2026-10-21:
[Apple dispatch I/O](https://developer.apple.com/documentation/dispatch/dispatch-i-o?language=objc),
[Apple aio_read and buffer lifetime](https://developer.apple.com/library/archive/documentation/System/Conceptual/ManPages_iPhoneOS/man2/aio_read.2.html),
[Apple fsync](https://developer.apple.com/library/archive/documentation/System/Conceptual/ManPages_iPhoneOS/man2/fsync.2.html),
[versioned .NET Unix RandomAccess source](https://github.com/dotnet/runtime/blob/v10.0.0/src/libraries/System.Private.CoreLib/src/System/IO/RandomAccess.Unix.cs),
[Microsoft overlapped I/O](https://learn.microsoft.com/windows/win32/fileio/synchronous-and-asynchronous-i-o),
[Microsoft cancellation/completion requirements](https://learn.microsoft.com/en-us/windows/desktop/FileIO/canceling-pending-i-o-operations),
[Linux io_uring manual](https://man7.org/linux/man-pages/man7/io_uring.7.html).
These establish available APIs, not prototype support. No Windows/Linux async
development or qualification was performed; carry that work with M12.

## Proposed API shape and result semantics

Use `ValueTask<AsyncResult<T>>` for low-level single-consumption operations, including
prepare/step/BLOB/backup/maintenance. Cheap invalid/pre-cancelled/redundant-close
results can complete synchronously; queued engine calls may also finish before the
caller observes them. Do not promise suspension. Never execute a potentially blocking
engine call inline merely because its last run hit the cache. Callers await a ValueTask
once; callers needing multiple observers convert it once with `AsTask()`.

Use `Task<T>` for materializing conveniences, transaction factories and shared close
completion. Their owned output and longer work make simplicity preferable to saving
a task allocation. Internal awaits use `ConfigureAwait(false)`; user callbacks run
on the executing worker, not on the caller's SynchronizationContext. No public
delegate-to-worker escape is part of the first surface.

Illustrative signatures, **not compiled/supported declarations**:

```csharp
// Proposed records carry owned values, not mutable LastError references.
record AsyncResult<T>(ResultCode Code, T? Value, ErrorInfo? Error,
    OperationSnapshot Snapshot, CancellationObservation Cancellation,
    OperationEffects Effects, DiagnosticOrigin Origin);

// Separate factories/types prevent accidental mixing with Database.Open.
Task<AsyncDatabase> AsyncDatabase.OpenAsync(string filename,
    DatabaseOptions? options = null, CancellationToken cancellationToken = default);
ValueTask<AsyncResult<AsyncDatabase>> AsyncDatabase.TryOpenAsync(...);

ValueTask<AsyncResult<PreparedStatementInfo>> db.PrepareAsync(string sql,
    PrepareOptions options = default, CancellationToken cancellationToken = default);
ValueTask<AsyncResult<PreparedStatementInfo>> db.PrepareUtf8Async(ReadOnlyMemory<byte> sql,
    PrepareOptions options = default, CancellationToken cancellationToken = default);
ValueTask<AsyncResult<OwnedRow>> statement.StepAsync(CancellationToken cancellationToken = default);
ValueTask<AsyncResult<Unit>> statement.ResetAsync();
Task<ExecutionSummary> db.ExecuteAsync(string sql, CancellationToken cancellationToken = default);
Task<IReadOnlyList<OwnedRow>> db.QueryAsync(string sql, IReadOnlyList<SqlValue> parameters,
    CancellationToken cancellationToken = default);
IAsyncEnumerable<OwnedRow> db.StreamAsync(string sql, IReadOnlyList<SqlValue> parameters,
    StreamOptions options, CancellationToken cancellationToken = default);
Task<AsyncSession> db.BeginSessionAsync(CancellationToken cancellationToken = default);
Task<AsyncTransaction> db.BeginTransactionAsync(TransactionMode mode,
    CancellationToken cancellationToken = default);
ValueTask<AsyncResult<CheckpointResult>> db.CheckpointAsync(...);
ValueTask<AsyncResult<Unit>> blob.ReadAsync(long offset, Memory<byte> destination, CancellationToken cancellationToken = default);
ValueTask<AsyncResult<Unit>> blob.WriteAsync(long offset, ReadOnlyMemory<byte> source, CancellationToken cancellationToken = default);
ValueTask<AsyncResult<BackupProgress>> backup.StepAsync(int pages, CancellationToken cancellationToken = default);
ValueTask<AsyncResult<Unit>> db.TryCloseAsync();
ValueTask<CloseReceipt> db.CloseDeferredAsync(); // receipt.Completion is a shared Task
ValueTask db.DisposeAsync();                    // no cancellation parameter
```

`PreparedStatementInfo` includes the nullable handle (empty SQL succeeds), exact
ConsumedUtf8Bytes and owned metadata. Full supplied SQL including the tail remains
owned and readable after statement disposal, as today; invalid UTF-8 normalization,
error offsets and prepare flags retain existing semantics. String and UTF-8 entry
points have different names to avoid ambiguous null/default/memory overloads.
Every cancellation token is last; no `async void` or span-based async overloads.

`OperationSnapshot` captures changes/total changes/last rowid/autocommit, per-schema
transaction state and the operation's owned diagnostic **before releasing execution
ownership**. ROW and DONE stay results; BUSY/LOCKED/extended I/O/constraint codes
are not transformed into exceptions on `Try*`/Step/backup APIs. Reset reports the
previous execution result according to the synchronous contract. Finalization error
and original error are retained separately when both occur.

The result-code layer never produces a cancelled Task for operational cancellation.
Before execution it returns INTERRUPT / NotStarted; during execution it retains the
actual terminal engine code (usually INTERRUPT), with cancellation stage and effects,
after completion/cleanup. Argument errors still throw. Throwing convenience methods use
`OperationCanceledException` only for token-driven INTERRUPT with no published effects
and successful cleanup; the exception carries the operation snapshot/effects.
If prior statements committed, publication is indeterminate, or cleanup fails,
throw a structured engine-operation exception carrying those facts instead.
External `Interrupt` without that token returns/throws the normal engine INTERRUPT.
Successful completion after a late cancellation remains success, with `TooLate`
observation; checking the token after every successful call and throwing would lie.

BUSY retries remain the engine's configured timeout/handler and operation-specific
retry semantics. The facade never silently reruns an entire SQL statement or commit.
Scheduler saturation has its own origin and did not enter the engine. A backup
convenience may retry only documented BUSY/LOCKED step states, with an explicit
retry policy and deadline; the primitive returns them unchanged.

Draft usage (not runnable until implementation):

```csharp
await using var db = await AsyncDatabase.OpenAsync(path, options, cancellationToken);
await using (var transaction = await db.BeginTransactionAsync(TransactionMode.Immediate, cancellationToken))
{
    await transaction.ExecuteAsync("UPDATE accounts SET balance=balance+1 WHERE id=7", cancellationToken);
    var commit = await transaction.TryCommitAsync(cancellationToken);
    // Inspect commit.Code and commit.Effects before considering a retry.
    commit.ThrowIfFailed();
}
await foreach (OwnedRow row in db.StreamAsync(sql, parameters, streamOptions, cancellationToken))
{
    await ConsumeAsync(row); // row owns its values; no borrowed engine span crosses this await
    if (EnoughRows()) break; // awaited enumerator disposal drains/reset/finalizes
}
// Cheap synchronous bindings are allowed only while this owned statement is idle.
await using var statement = (await db.PrepareAsync("SELECT v FROM t WHERE id=?1")).Value!.Statement!;
statement.Bind(1, 7L);
var step = await statement.StepAsync(cancellationToken);
if (step.Code == ResultCode.Row) UseOwnedValue(step.Value![0]);
await statement.ResetAsync();
```

## Serialization, transactions and callbacks

An async connection has a logical owner, request generation and state
Open → ClosingDeferred → Closed (plus a temporary strict-close admission barrier).
One engine request executes at a time. Requests hold no Monitor, reader/writer-lock
thread token or native stack frame across **a managed await**. Inside the worker,
existing Gate/BackupGate/registry locks are acquired and released synchronously.
OS advisory locks and WAL snapshot marks may outlive that call through their existing
handle/logical owner; they do not imply ownership of a CLR thread.

Initially allow one active execution reservation per connection: a statement from
first Step until DONE/reset/finalize, a stream, or an explicit session/transaction.
Multiple prepared **idle** handles are allowed. Unrelated work encountering a retained
reservation returns ownership BUSY rather than sitting in a queue whose owner may be
waiting for it. A session can prepare/bind multiple statements but initially keeps
only one suspended active execution. This deliberately narrows the synchronous API's
interleaved active-statement capability and confines connection-wide interruption.
Use separate async connections for independent streaming queries.

Transaction ownership is an explicit handle, never thread ID, AsyncLocal inference
or whoever happens to run next. `AsyncTransaction` retains the session reservation
across application awaits. All its commands go through that handle; a concurrent
caller of `db.ExecuteAsync` must not accidentally join its transaction. Savepoint
names/order and deferred-FK behavior stay native. Transaction disposal rolls back
an uncommitted explicit transaction and waits for cleanup.

Raw BEGIN/SAVEPOINT/COMMIT/ROLLBACK SQL is accepted through an explicitly acquired
`AsyncSession` so existing SQL scripts can retain ownership. Unscoped convenience
execution rejects transaction-control commands **before executing them**, using the
parsed command kind, not a string-prefix heuristic; users move such scripts to a
session. A prepared transaction-control statement requires the same owner at Step.
An ownerless multi-statement script must be preflighted for this restriction before
its first statement executes. ATTACH/DETACH and all-schema maintenance run within
that connection's reservation; WAL does not become atomic across attached databases.

Synchronous binding/metadata getters on owned idle handles acquire a short admission
guard, not the executing Gate. Concurrent same-handle calls fail fast with MISUSE
(or the corresponding throwing convenience). The facade does not expose its raw
Database as a generally usable object. Existing synchronous `Database` users retain
their current behavior and performance. Implementation must guard raw references
that can escape through FunctionContext/trace/WAL callbacks; merely hiding a field
is insufficient. Guard overhead must be measured on the synchronous path.

Callbacks remain synchronous on the worker. Busy/progress/authorizer/trace/update/
commit/rollback/autovacuum restrictions remain as documented. Scalar functions may
execute permitted nested synchronous SQL using other statements; WAL hooks may
checkpoint after publication. Provide a callback-scoped access capability for these
existing permissions, valid only on the current worker and during the callback.
Do not enqueue-and-wait or await an operation on the same connection from its callback;
reject that dependency instead of deadlocking. No `async void` callbacks. Callback
code needing external async work must obtain that data outside engine execution.

Virtual-table and extension transaction/auxiliary/tokenizer hooks participate in the
same scope. Roots live through in-flight callbacks and cleanup. Changing OS worker
between calls creates no thread-affinity promise for plugin state; extensions that
require such affinity need a separately qualified dedicated-thread option (deferred).

Backup reserves both connections atomically through the scheduler in stable owner-ID
order; never hold one logical lease while awaiting the other. Destination reservation
lasts through Finish. Source access is admitted per chunk within its session, preserving
existing restart semantics if an explicitly authorized same-source mutation occurs.
Opposite-direction backups must resolve admission BUSY without a two-owner deadlock.
No concurrent underlying source/destination calls bypass BackupGate. Page-size-changing
backup remains supported but its final rebuild is a documented long worker quantum.

## Ownership, streaming and cleanup

SQL strings are immutable owned inputs. The UTF-8 prepare overload reserves its input
budget, then copies bytes before returning the awaitable, preserving today's no-borrow
contract. Parameter arrays/SqlValues are copied before scheduling, including owned
text/blob values; caller mutations cannot race queued preparation/execution. These
copies are input-sized CPU work on the caller and are charged separately from queue
time; the small-invocation latency budget below excludes large input copying.

BLOB async I/O follows an explicit memory-lease contract: caller retains the buffer
and must not inspect, mutate, recycle or dispose it until the operation completes.
Write inputs are read-only to the callee, not magically immutable to the caller.
An optional copying convenience may be added later with distinct naming and measured
cost. Pin only during each current synchronous native call, never for the entire
queued lifetime. Future true asynchronous I/O must hold the pin/owner until OS
completion, including after a cancellation request. No stack spans cross suspension.

Low-level Step returns an owned row snapshot before releasing its worker. Its values
survive next Step/reset/finalize and application awaits. Borrowed current-row spans
remain available only in the existing synchronous API or an explicitly scoped
synchronous callback. Page/cache leases, cursor buffers, mapped memory and query
temporaries stay inside the executing/reserved engine; child-handle release cannot
unmap or recycle them while accepted work is running.

Streaming is pull-based. Default batch target: at most 64 rows and 64 KiB of owned
values, one batch in flight, no speculative prefetch. A single row exceeding 64 KiB
is allowed up to the configured SQL value/row bound and becomes its own batch;
the honest bound is `max(batch byte target, maximum admitted row size)`, plus metadata
and existing engine memory. Consumers retaining rows own that extra memory. A
materializing query needs its own total-result budget; streaming is not an unbounded
List hidden behind `IAsyncEnumerable`.

The enumerator holds its execution reservation and WAL reader snapshot while the
consumer awaits, so a slow consumer can delay checkpoint progress and grow the WAL.
Backpressure bounds rows, not WAL size. No automatic snapshot release/restart between
batches: that would change query semantics. Early enumerator `DisposeAsync` drains
accepted work and resets/finalizes on a worker before releasing the reservation.
For DML RETURNING, normal early disposal can finish/commit just as synchronous reset
does; it is **not rollback**. Use an explicit transaction for a caller-controlled
rollback boundary. Cancellation-abort and normal disposal are distinct actions.

Strict close is an admission barrier: drain already accepted requests, then attempt
native-style strict close; return BUSY if children/owners remain and restore admission
on BUSY. Do not wait indefinitely for a child just to discover this result. Deferred
close rejects child creation and new connection-level work; existing child operations
remain admissible under their ownership rules so those children can finish.
`CloseDeferredAsync` acknowledges that transition and returns a shared final
completion Task. `DisposeAsync` awaits physical close (including rollback, optional
checkpoint and destructors); it must not report completion while a worker mutates
or uses released state. Dispose children/transactions before awaiting parent disposal.
Awaiting parent disposal while retaining the child needed to close it will not finish;
use the receipt when requesting deferred close with outstanding children.

Dispose/finalize/rollback cleanup cannot be abandoned with a cancellation token.
Repeated disposal observes the same completion/error. Synchronous `Dispose` is not
added to async-only owner types: implicit blocking waits would obscure that contract.

## Cancellation and publication

Cancellation is a request, not a rollback guarantee. Define observations
`None`, `NotStarted`, `ObservedDuringExecution`, `TooLate`. `OperationEffects` records
the current statement/tail position, completed statements, and per-schema publication
states `NotApplicable`, `NotPublished`, `Published`, `Indeterminate`, plus whether
changes remain in an explicit transaction. “NotPublished” does not imply callbacks
had no external side effects, or that earlier statements in the request did not commit.

| Boundary | Required outcome |
| --- | --- |
| Token already cancelled / admission not accepted | Do not open, copy expensive payloads or execute SQL; result INTERRUPT / NotStarted, no effects |
| Queued, not running | Remove or mark the request, release its owned input; complete after it is impossible to dispatch it. Never interrupt the connection's other operation |
| Active CPU/VM work | Generation-scoped Interrupt; observe existing Tick/progress/pager checks; await engine abort and required reset/rollback before completing |
| Synchronous pread/pwrite/fsync, mmap fault or callback | Interrupt cannot forcibly terminate the syscall/callback. Await its return and safe engine cleanup; cancellation latency is not bounded by the token timer |
| Busy timeout/handler | Preserve retries and callback ordering; builtin sleep can delay observation up to the current 100-ms sleep plus OS scheduling. A custom callback has no finite guaranteed bound. Preserve native BUSY when that is the actual terminal result; report token observation separately |
| Paused ROW / idle stream | Mark that execution owner cancelled and schedule its abort/cleanup; do not merely set an idle flag that Prepare may clear. Release its snapshot only after cleanup |
| Write before publication | Abort through the engine's statement/transaction rules. Interruption or storage errors may roll back the whole explicit transaction; do not promise statement-only rollback |
| Commit after publication | Preserve the real commit result; successful commit wins over a late cancellation. If a later hook/checkpoint/cleanup errors, return that error **with Published effects**. Never claim rollback or retry the commit automatically |
| Commit/sync failure with uncertain persistence | Preserve I/O error and Indeterminate publication/durability; application must recover/reopen/reconcile before retrying a non-idempotent mutation |
| Checkpoint | Preserve committed WAL data; cancellation at safe boundaries may leave valid partial backfill. Required WAL-before-DB and DB-before-backfill-publication syncs cannot be omitted. Current long copy loop needs new safe polling points before a prompt-cancellation claim |
| Backup | Between bounded steps stop and Finish/rollback unfinished destination; cancellation racing final publication reports actual destination outcome. Page-size conversion can exceed a chunk's time budget |
| Writable BLOB close / RETURNING finalize | Ordinary cleanup may commit. Explicit token-driven abort needs a distinct engine path and outcome recording, not `Dispose` disguised as rollback |
| Close/disposal already accepted | Drain and finish without a cancellation deadline; retain original plus cleanup failures. Do not return a cancelled task leaving unobserved mutation behind |

For an active operation the cancellation registration uses a short control lock to
check the **connection generation and execution owner** before calling independent
`Interrupt`. Worker completion invalidates that generation under the same control
lock; unregister/drain the cancellation callback **outside** that lock before dispatch
of the next owner. Never dispose a callback registration while holding a lock that
its callback needs. Do not let a stale registration interrupt the next operation.
Nested permitted callbacks share the outer operation's cancellation generation.

Only one active execution reservation initially avoids multiple paused statements
sharing sticky interruption. An interrupted owner must release/abort all its active
children before reuse; new generations clear interruption using the engine's idle
rules. `Task.WhenAny`/`WaitAsync(token)` around a still-running mutation does not
satisfy completion: the worker and its outcome must be observed and drained first.

NORMAL preserves WAL publication and checkpoint ordering; it does not acquire FULL's
per-commit sync durability. FULL must finish its configured fsync/F_FULLFSYNC before
successful publication acknowledgement. Async does not change either policy or
autocheckpoint behavior. Partial multi-statement/attached-schema commits remain
possible; report per-statement/per-schema effects, never an invented global atomicity.

**Required implementation gap:** `CommitSequence` and `WalLog.CommitPublished` help
locate publication but are not a sufficient external outcome ledger. Failure can
occur after index publication and before CommitSequence increments; Finish clears
CommitPublished. Record outcome inside the publish/exception path before cleanup,
including observer/hook failures, without relying on a post-call query. Ambiguous
sync/publication failures remain Indeterminate. This report does not add that code.

## Acceptance budgets for later implementation

These are **pre-implementation gates**, not claims that the experimental scheduler
meets the final API contract. Use two independent, alternating paired runs with at
least seven retained rounds and report native slowdown plus async/sync overhead.
Retain identical fixtures, result consumption, transaction/sync/checkpoint boundaries
and cache configuration. Do not improve a ratio by weakening ownership or durability.

| Dimension | Gate / treatment |
| --- | --- |
| Existing synchronous API | Common point/indexed read/write median elapsed ≤1.05× the unchanged-engine control on each repeated run; any repeated >1.10× blocks acceptance and requires attribution |
| Coarse async work | 128-read batches and ≥1-MiB BLOB jobs ≤1.20× same-managed-sync median; target ≤1.10× once a job costs ≥1 ms. Tiny single reads retain an explicitly reported scheduling exception, with target added median ≤10 µs and p99 ≤100 µs on this local host |
| Commit/checkpoint | At equal durability, ≤1.20× same-managed-sync median for these short local jobs; ≤1.10× for jobs ≥1 ms. Report commit foreground and checkpoint-inclusive separately in qualification, retaining hook/auto-checkpoint policies |
| Native comparison | Always publish direct managed/native, worker managed/worker native, and worker managed/direct native separately. Overall <1.2× engine goal remains; worker/native alone must not conceal scheduler cost |
| Caller responsiveness | Small-input admission p99 ≤100 µs on an unsaturated local executor, independent of injected 20-ms I/O. No caller-thread engine I/O. Input copying and queue-full rejection measured separately |
| Memory/queue | Hard configured item/byte limits, no unbounded awaiting producers; ≤512 B scheduler allocation per coarse operation excluding SQL/input/output ownership; one owned row batch in flight; no full-lifetime pinned buffers |
| Completion/cancellation | Zero mutation/resource use after reported terminal completion; no stale-generation interrupts. Controlled CPU cancellation target p99 ≤10 ms; queued cancellation ≤1 ms when executor control is unsaturated. Report OS/callback/busy-sleep bounds separately, never claim a hard deadline for them |
| Capacity/fairness | No more than configured workers, no leaked thread per idle connection; measure 1/4 workers, 1/8/32 connections, same-connection contention, callback stalls and full queues before selecting defaults |
| Regression coverage | Existing synchronous suite plus future async unit/differential/lifetime/fault/crash tests. Publish GC/allocations, CPU, queue/busy time, first row, p50/p95/p99, I/O/WAL and full completion frequency; repeated >10% changes get a disposition |

Keep the 448-scenario inventory unchanged. When reporting it, retain the requested
five cumulative thresholds **<1×, <1.2×, <1.6×, <2×, <5×**, label the measured host and
baseline date, and never count these seven experimental scenarios as new inventory
members. The pilot preserves the identical M13 engine and all 251 production source
files; it provides no new full-inventory speedup/regression claim.

## Estimated effort, unresolved risks and handoff

Engineering estimates for one experienced maintainer, excluding queue time and
unforeseen engine correctness fixes; these are planning ranges, not measured effort:

| Work | Estimate | Principal risk |
| --- | --- | --- |
| Bounded executor, ownership/admission and lifecycle | 1–2 weeks | Callback escape, two-owner backup deadlocks, close under saturation |
| Core operations, diagnostics, transaction/session model | 1–2 weeks | Raw transaction SQL preflight and interleaved error/result ownership |
| Cancellation generations, publication ledger and safe aborts | 2–3 weeks | Post-publication errors, RETURNING/BLOB implicit commit, attached schemas |
| Owned rows/streaming, BLOB/backup, registration/inspection adapters | 1–2 weeks | Memory amplification, slow readers, page-size conversion and callback lifetimes |
| Differential/fault/recovery tests, performance gates, docs/package | 2–3 weeks | Rare races and maintaining both immediate/suspended completion coverage |
| First macOS delivery total | Roughly 7–12 engineer-weeks with overlap | Gate on contracts and evidence, not schedule |
| True suspendable storage/engine, if separately authorized | Roughly 4–8 engineer-months for design/implementation/qualification | Cross-layer continuation state and platform I/O semantics; feasibility not proven by this pilot |

Ongoing maintenance adds an ownership/cancellation review to every new API family,
callbacks to every extension lifetime review, and an async variant of each applicable
crash/fault boundary. Budget roughly 15–25% extra API/storage validation effort as a
planning allowance; revise after the first implementation slice. Worker scheduling
is portable in principle; Windows/Linux qualification effort is unestimated until
the macOS contract has executable coverage.

Remaining **implementation risks**, with concrete work assigned to existing M14
tasks: verify callback-scoped raw-handle guards without slowing legacy calls; add the
publication ledger and explicit cancellation-abort path; test fair bounded queues and
two-connection acquisition; measure copying/streaming under long-lived readers; add
safe checkpoint/large-loop interrupt points; prove native-readable recovery around
every write/cleanup boundary. Dedicated-thread affinity and true nonblocking engine
I/O are deferred with the reasons above, not silently counted as completed features.

The next authorized work would be M14 Implementation, starting with ownership and
outcome recording tests/design gates. **This change stops at feasibility/contracts.**
