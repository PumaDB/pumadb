# Managed API contract

The optional **PumaDB.Async** package and its implemented coverage are documented in
[the async API and architecture](../design/async-api.md). The native inventory and
synchronous API below retain their original meaning; async coverage is tracked by
family in that separate contract and [M14 tests](../testing/m14-async.md).

The core connection, statement, callback, configuration and utility families are
implemented through M11. [M10 coverage](../milestones/milestones-m10.md) records concrete mappings,
ownership/reentrancy rules and deliberate managed adaptations. [M11 coverage](../milestones/milestones-m11.md)
adds FTS4/FTS5 tokenizers, FTS5 auxiliary contexts and RTREE callback registration. The complete native-symbol classification is in [api-matrix.md](api-matrix.md),
and [compiled examples](../examples/ApiExamples.cs) exercise string and UTF-8 paths.

`DatabaseOptions.Storage.NoFollowLinks` applies SQLite-style no-follow policy
to main and attached database opens. Unix VFS implementations reject links in
the final pathname or a parent component with `CannotOpenSymlink`. ATTACH
preserves that extended code and reports the failing filename. Temporary files
use their ordinary open policy. The Windows VFS ignores the option, matching
SQLite's Windows behavior; a custom VFS must implement `OpenNoFollow` or the
request fails with `CannotOpen`. macOS validation includes relative, directory,
dangling and URI paths; Linux/Windows confirmation belongs to M19.14.

`DatabaseOptions.Storage.PowerSafeOverwrite` controls the file-device assumption
used at open. Its default, `null`, uses `IVfsFile.PowerSafeOverwrite`: native macOS,
Linux and Windows adapters assume powersafe overwrite, matching SQLite's default;
custom VFS files default to `false`. A true value assumes a failed write cannot
damage bytes outside the requested range. It removes FULL WAL sector padding and
unnecessary checkpoint-sector neighbor protection, while retaining FULL syncs.
Set it to `false`, or use `file:database.db?psow=0` with `Uri=true`, for conservative
sector protection. URI `psow` overrides the storage option for that database,
including ATTACH. This is a storage assumption, not a hardware capability probe.
VFS decorators should forward the capability only if their own failure model
preserves it; fault injectors that damage adjacent bytes must report `false`.

M21 introduces no larger default memory budget or public cache mode. Low-level
`PagerOptions.CachePages` defaults to 128; `DatabaseOptions.Storage` supplies 483
pages for normal SQL connections. Query working structures use the existing per-operator
allowance, and FTS/RTREE/JSON retain their existing owner limits. These are charge
or entry limits, not a process-wide memory ceiling: dirty pages, active borrowers,
pool capacity and runtime overhead can outlive an eviction target. The memory
companion explicitly selects 483 pages; individual 448-scenario fixtures retain
their own budgets.
Public row/value ownership, callback lifetimes and the thin synchronous provider
remain unchanged. Performance experiments and rejected wider-cache policies are
listed in the [M21 integration review](../performance/performance-m21-integration.md).

## Connection and prepared statement

The primitive API returns SQLite primary/extended result codes. Throwing convenience methods
sit above it; they must not replace or obscure BUSY, ROW, DONE, interruption or I/O results.
`ResultCode` already preserves the pinned numeric values. Error state belongs to the
connection and includes a message, extended code, optional UTF-8 SQL byte offset and native
I/O detail. Diagnostic snapshots are owned values, independent of later connection calls.

`CheckpointResult.HasFrameCounts` is false when lock contention prevents reading
the WAL header. Its unsigned frame fields are then zero; SQL
`PRAGMA wal_checkpoint` reports SQLite's `1, -1, -1` busy row. A partial
checkpoint that did read the header retains its actual counts. Checkpointing
does not require loading the SQL catalog, including during WAL recovery.

```csharp
public readonly record struct OpenResult(ResultCode Code, Database? Database, ErrorInfo? Error);
public readonly record struct PrepareResult(ResultCode Code, Statement? Statement, int ConsumedUtf8Bytes);
public readonly record struct ErrorInfo(ResultCode Code, string Message, int SqlByteOffset, int? NativeError);

public sealed class Database : IDisposable
{
    public static OpenResult TryOpen(string filename, DatabaseOptions? options = null);
    public static Database Open(string filename, DatabaseOptions? options = null); // throwing convenience
    public PrepareResult Prepare(ReadOnlySpan<byte> sqlUtf8, PrepareOptions options = default);
    public PrepareResult Prepare(string sql, PrepareOptions options = default);
    public ErrorInfo? LastError { get; }
    public long Changes { get; }
    public long TotalChanges { get; }
    public long LastInsertRowId { get; }
    public bool AutoCommit { get; }
    public TransactionState GetTransactionState(string? schema = null);
    public ResultCode TryClose();
    public void Dispose();
    public void Interrupt();
    public CheckpointResult Checkpoint(CheckpointMode mode = CheckpointMode.Passive, string? schema = null);
}

public sealed class Statement : IDisposable
{
    public string Sql { get; }
    public byte[] GetSqlUtf8();                     // owned original bytes, including the unused tail
    public int ParameterCount { get; }
    public int FindParameter(ReadOnlySpan<byte> nameUtf8);
    public string? GetParameterName(int oneBasedIndex);
    public ResultCode BindNull(int oneBasedIndex);
    public ResultCode Bind(int oneBasedIndex, long value);
    public ResultCode Bind(int oneBasedIndex, double value);
    public ResultCode BindText(int oneBasedIndex, ReadOnlySpan<byte> utf8);
    public ResultCode BindText(int oneBasedIndex, string text);
    public ResultCode BindBlob(int oneBasedIndex, ReadOnlySpan<byte> bytes);
    public ResultCode BindZeroBlob(int oneBasedIndex, long byteCount);
    public ResultCode ClearBindings();
    public ResultCode Step();                       // ROW, DONE or an extended error
    public ResultCode Reset();                      // retains bindings; reports prior execution error
    public ResultCode FinalizeStatement();          // explicit finalization result
    public void Dispose();                          // finishes an executed RETURNING statement, then releases
    public int ColumnCount { get; }
    public ColumnType GetColumnType(int zeroBasedColumn);
    public long GetInt64(int zeroBasedColumn);
    public double GetDouble(int zeroBasedColumn);
    public ReadOnlySpan<byte> GetTextUtf8(int zeroBasedColumn);
    public ReadOnlySpan<byte> GetBlob(int zeroBasedColumn);
    public SqlValue CopyValue(int zeroBasedColumn);
}
```

Prepare consumes one statement and returns the UTF-8 byte position of its tail; string
preparation still reports UTF-8 bytes. Empty/comment-only SQL can succeed with a null statement.
Preparation errors preserve the tail/error position where the native contract defines it.
`Statement.Sql` displays the full supplied SQL, including the unconsumed suffix,
and remains readable after disposal. Malformed UTF-8 uses replacement characters
for this managed display; `GetSqlUtf8()` returns an owned copy of the original
bytes, without normalization. Tail and error offsets still refer to the original
UTF-8 input. `ExpandedSql` describes the prepared first statement with its current
bindings. Caller mutation after UTF-8 preparation cannot change either statement's
source. Batch execution retains each complete original suffix for the statement;
`TraceEvent.Sql` describes only the executed statement, excluding the unused tail.
The bounded recurring-source cache shares decoded text only. Every preparation
still performs parsing, binding, schema checks and authorization.
`PrepareOptions.NoVirtualTables` also applies to trigger dependencies. Trigger
bodies bind at `Step` in this API, so a prohibited dependency there reports an
execution error. Reusing a cached trigger program cannot bypass its owning
statement's prepare policy.
Parameter indexes are one-based, result columns zero-based. Numeric getters retain SQLite
conversion semantics; callers use the column type to distinguish NULL from zero, or NULL
from an empty text/blob span.

Bindings copy caller data. No `SQLITE_STATIC` equivalent allows an arbitrary borrowed CLR
buffer to outlive its caller. A later explicit ownership-transfer overload must use an owned
buffer with deterministic release, not a native destructor pointer. `Statement.CopyValue`
results own their text/blob data. Column spans belong to the current row and expire on step,
reset, finalization, or a conversion that replaces that column's storage. Do not retain them
across an await or subsequent statement operation. Metadata views follow statement lifetime;
owned string/copy accessors remain available.

`GetBlob()` on a TEXT column exposes its existing bytes and preserves its TEXT
storage class, including embedded NUL. Numeric conversions retain their normal
replacement-storage behavior. Binding failures update connection diagnostics;
cleared and initially unbound parameters retain their binding origin.

`Statement.ReadOnly` describes the underlying operation even for EXPLAIN;
executing an EXPLAIN listing itself still makes no mutation. `GetQueryPlan()`
inspects the actual prepared compound arms without replanning application virtual
tables or changing the work performed by a later reset/execution.

DONE does not automatically clear bindings. Reset releases execution state and locks according
to the transaction state, reports the previous execution error, and makes the statement
ready for reuse. A BUSY return must preserve the native retry semantics for that operation.
Error codes are captured before cleanup can overwrite connection diagnostics.

`TryClose` models strict close and returns BUSY while children remain. `Dispose` models
deferred close: prevent new work, retain resources required by existing children, and close
when the final child releases them. Statement/BLOB/backup disposal deterministically releases
ownership. Connection disposal rolls back an explicit transaction. Reset/finalize after a successful
DML RETURNING row finishes that statement, including its implicit transaction, as SQLite
does. Closing the final writable BLOB handle likewise finishes its implicit transaction;
an explicitly opened SQL transaction remains under caller control. Default
connection operations serialize; parallel query execution uses separate connections. Interrupt
must not wait for the connection's executing-operation mutex.

## Configuration, extensions and utility families

`DatabaseOptions` carries typed open/access/URI options, durability, cache/mmap budgets,
busy policy and VFS selection. It keeps runtime-off retained features configurable. New
persistent databases default to WAL/FULL; NORMAL is explicit. Unsupported journal, synchronous,
legacy and optional features report the stable `ScopePolicy` diagnostic. Excluded modes
must never be silently converted to a supported setting.

When `DatabaseOptions.Vfs` is unset, `PlatformVfs.Default` selects `MacOsVfs` on
macOS, `WindowsVfs` on Windows, or `LinuxVfs` on Linux, including query temporary storage. `:memory:`
retains its private memory pager. The [Windows VFS contract](../design/windows-vfs.md)
records file sharing, lock conversion, mapping and synchronization. The
[M12 qualification](../testing/m12-qualification.md) records the tested architectures,
filesystems and remaining hardware limits across all three adapters.

| Native family | Managed contract |
| --- | --- |
| Process config/version/compile options | Immutable `EngineConfiguration`, `EngineInfo`, and typed supported-feature queries. Initialization is lazy and synchronized; process config freezes when its first dependent resource initializes. |
| Limits/db_config/file_control/status | Typed option/counter enums and value records, preserving values for retained controls. Limit setters return the previous value. Optional native allocator/VFS controls are explicit internal adaptations or exclusions in the matrix. |
| Function/collation/module registration | Owned registration handles; managed delegates/interfaces are rooted through deregistration and in-flight callbacks. Scalar/aggregate/window contexts expose result setters, auxdata, subtype, user state and error results. Registration transfers no arbitrary native pointer. |
| Hooks/authorizer/progress/busy/trace | Connection-owned typed callback setters with documented reentrancy; replace/clear/close releases roots. Busy receives the retry count; progress can request interruption. Callback failures become engine diagnostics; cleanup notifications cannot prevent resource release. |
| Incremental BLOB | Disposable `BlobHandle`; `TryRead(long offset, Span<byte>)`, `TryWrite(long offset, ReadOnlySpan<byte>)`, `TryReopen(long rowid)` and `Close` return codes. Throwing `Read`/`Write`/`Reopen` conveniences remain. |
| Backup | Disposable `BackupSession`; `Step(int pages)` returns OK/DONE/BUSY/LOCKED/error, with remaining/total counts. Source/destination ownership and locks survive retries and release on finish. |
| Serialize/deserialize | Explicit owned image buffers and readonly/copy/ownership options. Preserve WAL image restrictions; no returned native malloc pointer. |
| Clientdata/pointer associations | Typed opaque managed associations whose lifetime follows their owner; no pointer-to-integer or pointer-in-BLOB protocol. |
| SQL helpers and utility formatting | `Execute`/materialization above prepare/step; explicit SQLite-compatible `Format`, `Complete`, `Incomplete`, escaping and string-builder helpers. Do not substitute .NET formatting/conversion where semantics differ. |
| FTS4/FTS5/RTREE | `RegisterFtsTokenizer`/`CreateFtsTokenizer`, `RegisterFtsFunction`, `RegisterRtreeGeometry`/`RegisterRtreeQuery`: owned registrations, UTF-8 spans, callback-scoped FTS contexts and owned match/token collections; cursor-owned auxiliary/query state has deterministic cleanup. Integrated with virtual-table planning and transactions; no loadable C extension ABI. |

Aggregate/window callback arguments and `FunctionContext` are valid only during
the callback. Step/inverse results are discarded after error and size validation;
value/final results retain normal encoding conversion and ownership. An ordinary
empty aggregate receives `Finish`. A window partition that never calls `Step`
can receive `Value` without `Finish`, matching SQLite's empty-accumulator
behavior. The managed state is still disposed and its auxdata released. ROWS
frame callback order, including large 64-bit FOLLOWING offsets, is checked
against native SQLite.

Table-valued PRAGMAs invoke the authorizer for the underlying `PRAGMA` on every
cursor filter, including reused cursors. The request carries the PRAGMA name,
optional argument and schema; the managed API uses `main` for an unspecified
schema. `Ignore` suppresses the rows and `Deny` returns `Authorization`.

Statement/profile trace events expose owned executed SQL in `TraceEvent.Sql`.
Trigger and nested execution use SQLite-style comment descriptions; row events
have no SQL/timing payload. Authorizer callbacks retain trigger/view origin
contexts. Replacing an enabled progress handler updates runtime callback state
without causing extra virtual planning callbacks.

`Database.GetTableColumnMetadata(table, null, schema)` checks that the named
table exists; it does not describe a view or a specific column. Column-origin
metadata follows scalar subqueries and renamed CTE outputs back to their source
columns, including correlated references.

Application virtual tables can expose a two-argument scalar overload to the
planner by returning a code from 150 through 255 from
`VirtualTable.FindFunctionConstraint`. Zero keeps ordinary expression evaluation;
other nonzero codes are rejected. The corresponding `FindFunction` supplies the
scalar implementation. `BestIndex` also receives unary NULL constraints and
separate original LIMIT/OFFSET values. Consuming a LIMIT must not truncate rows
before an unconsumed OFFSET or filter; the planner can request another proposal
without that LIMIT. Callback order, unused constraints and cleanup are covered
by the original bestindex/vtab schedules and managed boundary tests.

The native spelling is traceability, not a requirement for one C# method per C declaration.
Allocator/destructor/pointer variants collapse into explicit managed ownership. Obsolete
entry points and compile-disabled APIs retain their exclusion reasons. Each implemented
family updates its inventory coverage and adds lifecycle, error, native differential and
allocation tests before its milestone can be marked complete.

## Implemented maintenance adapters

`Database.Serialize(schema, maximumBytes)` returns an owned complete snapshot image,
including visible WAL pages. `Database.Deserialize(image, options, readOnly, maximumBytes)`
copies its input into a private pager. The managed adapter accepts a complete WAL-format
snapshot by normalizing the private image; this does not recover a raw main file with a
missing external WAL. Native `sqlite3_deserialize` WAL restrictions remain documented in
the maintenance evidence. No mutable caller buffer is borrowed. The live image pager
receives the supplied cache, undo, durability and read-only/immutable settings; its
page size comes from the serialized header. The explicit `readOnly` flag and storage
read-only policy both apply. Image-size validation happens before copying ownership.

`BeginBackup(destination)` returns a disposable `BackupSession`; `Step(pages)` exposes
OK/DONE/LOCKED and copies incrementally. A held source snapshot survives outside writers;
a same-connection mutation restarts the copy. The destination remains inaccessible through
its SQL API until the backup child releases it. Matching page sizes use direct page copying.
Different sizes stage the source snapshot and rebuild its B-trees into the destination's
existing page size, publishing atomically through WAL. This preserves logical contents;
native SQLite instead adopts the source size and requires a rollback-mode destination
for this case. `PageCount`/`RemainingPages` count source pages. The final `Step` also
performs the rebuild, so its conversion cost is not bounded by the requested page count.
Disposal before completion restores the old destination. `VACUUM INTO` honors the pending
`PRAGMA page_size` request without changing the source WAL file's geometry.
I/O failures use `EngineException`/`VfsException` in these convenience APIs.

`TryBeginBackup` and `TryOpenBlob` return owned handles plus structured diagnostics;
`BackupSession.TryStep`/`Finish`, `BlobHandle.TryRead`/`TryWrite`/`TryReopen`/`Close`,
and `TryCheckpoint` supply result-code paths. A fatal `TryStep` result remains on
the backup handle, including repeated calls; it does not change the destination's
`LastError` until `Finish`. `Finish` publishes the final diagnostic and ends the
handle lifetime. Incremental page counts include the reserved locking-page hole,
which is skipped during copying. `OpenBlob(table, column, rowid, writable, schema)` returns a fixed-size `BlobHandle` with
`Read`, `ReadAll`, `Write`, and `Reopen`. These methods throw structured engine exceptions;
they complement the result-code adapters above. Writable
indexed/generated/FK-dependent columns are rejected. Updating/deleting the row expires its
handle. A read-only handle survives data-only transaction/savepoint rollback by refreshing
its payload; writable handles and handles invalidated by schema rollback expire.
Child handles participate in strict/deferred close ownership.
Failed reopen or detected expiration releases the handle's transaction lease
and makes `Length` zero. Raw result-code reads/writes still validate the retained
original range before reporting an expired-handle ABORT, matching SQLite's error
ordering. The disposable handle remains owned until close, and existing children
keep their connection alive after deferred close.
