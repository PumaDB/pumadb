# M10 — Managed API equivalents

M10 provides the core managed API families for the pinned SQLite 3.54.0 engine on
local macOS. Production SQL execution remains C#; native libraries are test oracles
and OS/VFS adapters. [Performance evidence](../performance/performance-m10.md) separates API costs
from the existing M1–M9 controls. [Compilable examples](../examples/ApiExamples.cs) are
compiled into the test project and executed by `ApiExamplesTests`.

The generated [API matrix](../reference/api-matrix.md) audits all **957** public declarations,
types and macros. It assigns **721** entries to implemented core mappings or managed
adaptations (including 259 C function declarations), **18** extension entries to
M11, and **218** to explicit exclusions. The generator fails on unrecognized core
functions, types or constants; it no longer invents planned `Database.*` methods.
`BaselineTests` verifies header coverage and rejects planned/unclassified entries.
Mapping families collapse encoding, pointer/destructor and 32/64-bit variants into
typed C# APIs; this is not a C binary ABI or identical allocator interface.

## Coverage and source comparisons

| M10 task | Implemented contract | SQLite source used | Evidence |
| --- | --- | --- | --- |
| Lifecycle, configuration, diagnostics | `EngineInfo` initialization/configuration/version/logging; `Database` strict/deferred close, error snapshots, SQL byte offsets/OS errno, 64-bit changes/rowids; serialized connections and lock-free interruption | `main.c`, `prepare.c`, `vdbeapi.c`, `malloc.c` | `ManagedApiTests`, `SqlEngineTests`, `SqlTransactionTests`, `SqlParserTests`, `VfsFaultTests` |
| Bind/value/column APIs | Primitive/string/UTF-8/UTF-16/blob/object binding; borrowed column spans and owned copies; subtype, encoding, numeric type, from-bind/no-change; table/statement column metadata and expanded SQL | `vdbeapi.c`, `vdbemem.c`, `main.c` | `ManagedApiTests`, `ValueTests`, `ValueNativeEncodingTests`, `StatementOptimizationTests` |
| Application functions/collations | Scalar, aggregate and window registrations; per-group state, inverse/value/finalization, DISTINCT/FILTER/ORDER BY/EXCLUDE; schema safety flags, replacements, lazy collation registration; auxdata and result-string modes | `main.c:sqlite3CreateFunc/createCollation`, `vdbeapi.c`, `expr.c`, `select.c`, `window.c` | `ManagedApiTests`, `VirtualTableContractTests`; aggregate/window outputs compared with native equivalents |
| Hooks and cancellation | Busy retry/timeout, progress, interrupt, authorizer, trace, update/commit/rollback/WAL hooks, callback error translation and reentrancy rules | `main.c`, `vdbe.c`, `vdbeaux.c`, `wal.c` | NORMAL/FULL hook tests, commit veto/publication tests, nested cancellation, cross-thread interruption and concurrent connection use |
| Maintenance/inspection | Result-code BLOB/backup adapters; owned images; statement enumeration, EXPLAIN mode, transaction state, all-schema checkpoints, cache flush/release, autovacuum callback and typed file controls | `vdbeblob.c`, `backup.c`, `memdb.c`, `main.c`, `pager.c` | `ManagedApiTests`, `SqlSchemaMaintenanceTests`, `SqlMaintenanceFaultTests`, `SqlMaintenanceOptimizationTests` |
| Helpers | Keywords, SQL completeness/incompleteness, SQL-value formatting, bounded UTF-8 formatting, sticky-error string builder, LIKE/GLOB/case comparison, randomness/sleep, URI metadata and convenience execution | `tokenize.c`, `complete.c`, `printf.c`, `main.c`, `pragma.c` | Native keyword/error/completeness comparisons; `BuiltinFunctionTests`, `ManagedApiTests`, compiled examples |
| Typed status/configuration | `DatabaseSetting`, `DatabaseStatus`, `FileControl`, `EngineConfiguration`, `EngineMemoryStatus`; explicit managed resource budgets | `main.c`, `status.c`, `malloc.c`, `pcache.c`, `os_unix.c` | `RuntimeConfigurationTests`, `MemoryTests`, `ManagedApiTests` |
| Core virtual-table API | Owned module registrations, safe replacement/drop, overload placeholders, planner constraints/collations/RHS/IN iteration, conflict/no-change state, transactions/savepoints/integrity, translated callback failures | `vtab.c`, `where.c`, `whereexpr.c`, `vdbe.c` | `VirtualTableTests`, `VirtualTableContractTests`, `ManagedApiModuleTests` |

The new contract tests found and fixed retained aggregate argument arrays in ordered
aggregates, stale metadata/EXPLAIN mode on reprepare, custom overload dispatch,
idle-read checkpoint cleanup, TEMP trigger/view behavior, keyword-table sentinel
exposure, and replacement-handle identity when the same callback/module is reused.
Registration introspection includes application functions/collations. Open-option
callbacks transfer into replaceable fields, configured busy handlers use the same
exception boundary as setters, and optimized writes observe dynamically installed
progress handlers. Text callback results use the connection encoding.
These fixes retain controls for the original behavior rather than deleting fixtures.

## Ownership, callback and threading contracts

`TryClose` returns BUSY while statements, backups or BLOBs remain. `Dispose` rejects
new work and defers final cleanup until the last child releases its parent. Function,
collation, module, autovacuum and client-data destructors run once on replacement or
release. Disposing a replaced handle cannot remove its replacement. Cleanup failures
are logged/suppressed when an existing SQL error or ownership release must prevail.
Trace-close and rollback notifications cannot prevent cleanup.

Each connection serializes API operations. A sequence of bind/step/column/reset calls
still needs application-level exclusion if shared across threads; borrowed column
getters are deliberately not individually locked. Parallel queries should use separate
connections. `Interrupt` does not acquire the executing connection lock. Nested
statements do not clear the parent's interruption; a new run clears an idle interrupt.
Same-statement recursive step/reset/finalization returns MISUSE. Registration changes
while work is active return BUSY/LOCKED. Deferred-close children remain usable.

Scalar functions may run nested SQL using other statements on the same connection.
Arguments and result row spans are borrowed; retain `OwnedCopy`, not a borrowed cell.
`FunctionContext` is usable only during its callback. Scalar contexts/registers are
reused across resets, but auxdata and retained result references are cleared. Constants
and parameters may retain auxdata for one execution; varying inputs invalidate it.
Aggregate/window factories create one state per group/partition. `Finish` runs once,
including on abort; `Dispose` then releases the state. Ordered aggregates and window
buffers copy values only when retaining them beyond the current input row.

Function results support typed values, subtypes, typed object associations, explicit
errors and `SqlTextBuilder` Copy/Transfer/Finish. Empty builders return SQL NULL.
Transfer empties the reusable builder, including sticky errors; Finish also disposes
it. Pointer-style associations stay opaque SQL NULL values with type-checked objects.
Managed `VirtualTableUpdate.Unchanged` and `SqlValue.NoChange` identify unassigned
columns while preserving their old values; there is no native `xColumn` no-change
handshake or pointer-valued SQL payload.

Busy/progress/authorizer/trace/update/commit/rollback/autovacuum hooks must not run
connection operations that mutate or execute SQL. Their public entry points reject
that reentrancy. WAL hooks run after publication and may checkpoint: returning an
error reports failure **without undoing the published commit**. Setting a WAL hook
replaces automatic checkpointing, and setting automatic checkpointing replaces the
hook. Commit veto rolls back with `ConstraintCommitHook`. Function cancellation
exceptions become INTERRUPT; ordinary callback exceptions become structured errors.
Hook setters root callbacks until replaced/cleared/closed; callback registrations
with destructors additionally return disposable handles.

## Deliberate managed adaptations

| Native control or ABI | Managed behavior |
| --- | --- |
| Single/multi/serialized threading, native mutex APIs | Connections always use CLR serialization; separate connections supply concurrency. No raw mutex or unsafe unlocked mode. |
| malloc/realloc/free/msize, lookaside, scratch, pcache methods, heap/mutex callbacks, SMALL_MALLOC and PCACHE_HDRSZ | CLR allocation plus `BufferPool`, `ResourceBudget`, `PageCache`, and typed pager/query/undo budgets. Native allocator callbacks/layout/sizes are not meaningful CLR controls. |
| MEMSTATUS/status/db_status | Managed buffer capacity, live-owner peak sums, process GC bytes, schema/statement object counts, changes, deferred-FK state and temporary spill bytes. Sampled high-water values are labeled; no fabricated native malloc, lookaside, or cache-hit statistics. |
| URI, mmap, sorter PMA, statement-journal spill, memory DB sizing, global defaults | `EngineConfiguration.DefaultOptions`, `DatabaseOptions`, `PagerOptions`, `QueryMemoryBytes`, `UndoMemoryBytes`, image allocation limits and resource budgets. Persistent statement undo uses WAL/private pages, not public rollback-journal modes. |
| Covering-index tuning/ROWID_IN_VIEW | The planner retains covering-index selection; no global planner-optimization bitmask. Rowids on views remain unsupported as in the pinned default build. |
| MAINDBNAME | Stable `main`/`temp` names and explicit attached-schema names; native main-schema alias replacement is omitted as an exotic naming control. `GetDatabaseName` retains the reserved TEMP slot. |
| RESET_DATABASE | Use a fresh `Database` or owned `Deserialize` image. In-place destruction of an unknown/corrupt file through VACUUM is omitted as an exotic recovery control. Ordinary VACUUM remains implemented. |
| TRIGGER_EQP | `Statement.GetQueryPlan` and explicit EXPLAIN statements expose managed plans. Native EQP text/internal trigger-program annotations are not promised. |
| FP_DIGITS | SQL coercion keeps the pinned default 17-digit policy. Explicit `SqliteUtilities.Format("%!.*g", digits, value)`/SQL `format` supplies caller-selected precision; no connection-wide coercion switch. |
| NO_CKPT_ON_CLOSE and retained boolean db_config options | Typed `DatabaseSetting`, with positive `CheckpointOnClose` polarity. Foreign keys, triggers/views, QPSG, defensive/trusted/writable schema, scan order, ATTACH permissions and comments are configurable. TEMP trigger/view exceptions follow SQLite. |
| prepare_v3 flags | `PrepareOptions`: persistent hint, prohibit virtual tables, suppress prepare-error logging, treat calls as from DDL. NORMALIZE is a no-op in the pinned build. String input replaces native UTF-16 prepare variants; byte offsets remain UTF-8. |
| File controls and setlk_timeout | Typed data-version, moved-file, mmap, persistent-WAL, VFS-name, logical transaction-lock and reserved-byte queries. Unrecognized device controls return NOTFOUND. Internal platform locking owns raw file handles. `SetLockTimeout` is a no-op like the default build without SETLK_TIMEOUT. |
| Result codes/diagnostics | Extended errors are always enabled; `ErrorCode` masks to the primary code. `LastError` is an owned failure snapshot, not a borrowed mutable native string. Row/DONE remain `Step` results, not diagnostic strings. |
| Formatting/exec/get_table and string/filename ownership | CLR strings/arrays/values replace malloc results and destructor pointers. Format uses SQLite SQL-value argument semantics (`%c` takes text; `%n` is ignored). URI filenames are owned metadata, not VFS pointer capabilities. |
| Serialize NOCOPY/FREEONCLOSE/RESIZEABLE | Owned copies with explicit allocation bounds and read-only images; no mutable caller-buffer borrowing or arbitrary native destructor. |
| FTS4/FTS5/RTREE registration/auxiliary/tokenizer/geometry APIs | Explicit M11 work, including `Fts5*`, `fts5_*`, FTS5 token flags and RTREE callbacks. Core virtual tables are complete separately. |

Deprecated APIs, C extension loading/ABI, shared cache, persistent rollback-journal
modes, disabled optional branches, CARRAY, ordered-set aggregates, internal test
controls and legacy platform proxies remain excluded. Linux/Windows qualification
remains M12; asynchronous APIs remain M14. These are scope/mapping decisions, not
unclassified core APIs or silently accepted native configuration opcodes.

## Validation and performance follow-ups

Current local macOS validation after the first optimization pass: **3,137 tests
pass, zero failures/skips; Release builds with zero warnings/errors.** Grammar/Lemon,
function/runtime catalog checks and upstream archive/extracted-source verification
pass. The completion report retains the header audit and its original 3,117-test
evidence. Fourteen API checks, all 98 M8/M9 phases and 179 earlier controls now have
fresh comparisons against completed M10, including implementation checkpoints and
paired regression follow-ups in the [optimization report](../performance/performance-m10-optimization-1.md).

Run `python3 tools/generate-inventories.py`, the Release build, and the complete
test project. API benchmarks are built by `tools/native/build.py` and run with
`PumaDB.SqlBench --api`. The [performance report](../performance/performance-m10.md) records the
original test counts, hashes and samples. The
[current performance overview](../performance/performance-status.md) links the latest complete
scenario tables and remaining slow paths.

The callback benchmark led to compiled scalar register dispatch, reused callback
contexts, bound aggregate operands, removal of per-row trace closures, removal
of client-data closures without destructors, and allocation-free ordinary commit
dispatch. A collation-related instruction-size regression was fixed by restoring
16-byte projection operations, with local slots for custom collation identities.
The first optimization pass removes aggregate row closures, fuses eligible full
scans, binds collation comparers, replaces quadratic custom DISTINCT/partition
lookups, reduces window result/peer allocations, caches scalar contexts by scope
and adds stack-first format buffers. Aggregate callbacks improve from 5.36–5.44×
to 3.12–3.13×; custom DISTINCT from 106–107× to 2.89–3.01×; custom partitions from
41–43× to 1.56–1.59×. Registered DISTINCT arguments now retain independent owned
keys, and partial aggregate factory failures clean up already-created states.

Future targets are remaining aggregate dispatch/general query iteration, window
input/result retention, custom-collation automatic joins/IN sets and persistent
index binding, callback auxdata/result work, and direct formatter output. The
overall 1.2× objective remains open. Any optimization must retain callback order,
error/finalizer behavior, SQL/tail ownership and all existing controls.
