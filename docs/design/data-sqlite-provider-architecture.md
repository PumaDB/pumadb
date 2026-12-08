# PumaDB.Data.Sqlite ownership and execution

`PumaDB.Data.Sqlite` is a separate ADO.NET assembly over `PumaDB.Api`. It adapts
the pinned Microsoft provider's managed contracts and conversions. The engine
continues to own parsing, compilation, execution, schema invalidation, storage,
locks and platform I/O. Production code references neither Microsoft.Data.Sqlite
nor SQLitePCLRaw nor PumaDB.Async.

The public namespace contains familiar `Sqlite*` types. Native-handle members
are omitted according to the checked compatibility ledger. Internal adapter
methods retain SQLite call names to make comparison with the MIT provider
straightforward; their handles are actual `Database`, `Statement`, `BlobHandle`
and `BackupSession` instances. There is no fake native pointer or execution
fallback.

M20.5–M20.9 qualify the conversion, reader, transaction, callback, BLOB and
backup layers on macOS. See the [feature qualification](../testing/m20-provider-features-qualification.md)
for that checkpoint's source cases and adaptations. The
[M20 completion record](../testing/m20-provider-completion.md) adds complete
source-case reconciliation, async/error contracts, real consumers, packaging
and three-platform confirmation. The [migration profile](m20-provider-migration.md)
defines the exact native, binary, engine and EF Core boundaries.

## Ownership

| Owner | Owned state and release |
| --- | --- |
| Logical `SqliteConnection` | Connection string/options, state events, weak command registrations, provider transaction, callback definitions. Close disposes associated commands and transaction before releasing the physical lease. |
| Physical connection | One engine `Database`. Exactly one logical owner while rented. Discarded handles call engine disposal, which supports deferred close for surviving BLOB/statement owners. |
| Pool group | Exact, ordinal connection-string key; active leases, up to four idle handles, generation counter. Up to 32 groups retained globally, with FIFO eviction. |
| Command | SQL text, parameters, lazily prepared statements and bounded parameter-ordinal dictionaries. Changing SQL or connection finalizes those statements. |
| Reader | Statement enumerator and current row record. Values follow the reference conversion/ownership rules; no result-set cache. Disposal drains remaining batch statements as the reference does. |
| Transaction | Engine transaction association and rollback notification. Callback detachment happens outside the engine's restricted callback scope. |
| Callback registration | Existing engine registration token plus provider delegate/conversion state. Logical close removes registrations; reopen re-registers the logical definitions. |
| BLOB | Incremental engine BLOB handle; no whole-value rewrite. Opening one excludes its physical connection from pooling, allowing the BLOB to outlive logical close safely. |

The internal ownership-transfer constructor exists for deterministic managed-VFS
fault fixtures and does not add public API. The supplied alternative's pager
field replacement and custom resource scheduler are not used.

Bindings capture each statement's values when it executes. Mutable caller BLOBs
are copied once by `Statement.BindBlob`; provider truncation passes a span of
the requested bytes instead of copying an intermediate array. Text Size follows
the reference's UTF-16 units. Reader values are owned as required by each getter;
streams use incremental engine handles when row identity is available, otherwise
the reference-compatible owned value. `GetChars` decodes through StreamReader in
bounded blocks, preserving BOM/replacement and UTF-16 offset behavior without a
cross-call stream cache that could hide SQL invalidation.

Callback registrations retain their ownership token until unregistration
succeeds. Generated overloads use typed delegates and the shared conversion
boundary; there is no per-row reflection/DynamicInvoke. Embedded NUL callback
text follows the reference's terminated-string boundary, while collation text
and ordinary bound/column values retain their explicit lengths.

BLOB and backup adapters use the engine's result-returning operations, including
extended I/O diagnostics. Backup Finish publishes the destination error and
releases its existing atomic operation. `SqliteBlob.Reopen(long)` is an explicitly
recorded PumaDB addition over `BlobHandle.TryReopen`; successful reopen updates
the length and resets position. It does not add another lease or recovery path.

## Pooling

Pooling retains the physical engine handle. Tests compare object identity and
concurrent leases; rent does not close/reopen the database. ClearPool and
ClearAllPools dispose idle handles and invalidate active generations, including
an open racing with clear. Evicting keys retires their generations too. Parsing
options is cached even for nonpooled keys, subject to the same global bound.

Private `:memory:`, `Mode=Memory`, empty/temporary data sources and Pooling=False
do not retain handles. URI-memory behavior follows the pinned provider's key
rules and the existing engine URI parser. Shared caches remain unsupported;
an explicit URI `cache=private` correctly overrides a shared connection option.

Observed reference behavior retains TEMP objects, attachments, last insert state
and PRAGMAs such as cache size, recursive triggers and busy timeout. Provider
transactions roll back; explicit SQL transactions are also rolled back on close.
Provider commands and callbacks are released. The wrapper does not reset engine
state that the reference retains. Ordinary SQL/constraint errors may be retried;
interrupted, damaged, failed-open/reset or still-owned handles cannot return to
the pool. A later successful command does not rehabilitate a poisoned lease.

Rental checks the existing engine's file-identity control before reusing an idle
file handle. This detects replacement/deletion but adds a syscall cost compared
with Microsoft's minimal pool rental. There is one check on rent, not duplicate
checks on return. Pool lookup holds a short global key-map lock; opening,
execution and eviction checkpoint I/O occur outside that lock. Per-group locks
protect only its leases. A timer prunes idle and abandoned owners; background
cleanup failures are logged instead of escaping the timer callback.

## Preparation and execution

Commands encode SQL to UTF-8 and advance using `PrepareResult.ConsumedUtf8Bytes`.
The wrapper adds no SQL splitter. Empty/comment input and zero progress terminate
the loop; NUL terminates SQL. Later statements are prepared lazily during
execution, preserving the earlier result before a later failure. Explicit
`Prepare()` checks the complete batch without executing it.

Prepared statements survive repeated execution. Per-statement ordinal maps
avoid repeated name encoding and lookup and are bounded at 256 entries; names
and bindings still follow the parameter collection on every execution. Statement
reuse does not bypass engine schema/function reprepare. No VM-frame cache, query
result cache or provider plan graph is introduced.

The reference's `Cancel()` no-op and synchronous implementation of its typed
async methods are retained. These contracts are separate from PumaDB.Async's
optional scheduling API. CommandTimeout remains a busy/locked retry budget,
not a CPU execution deadline.

The pinned provider has two unsafe edge behaviors: embedded-NUL tails can loop
forever, and `Prepare()` with an active, not-yet-fully-prepared reader can finalize
that reader's statement. PumaDB terminates at NUL and rejects the latter operation
while keeping the reader usable. These are tested, named behavioral differences,
not passing parity claims. See the [qualification record](../testing/m20-provider-qualification.md).
