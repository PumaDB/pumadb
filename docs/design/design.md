# PumaDB engine design

Status: implementation design, updated 2026-10-17. M0–M11 provide the managed page/B-tree
engine, generated front end, SQL VM/API, advanced planner/execution, schema/DML and maintenance layers,
native reference harness and macOS VFS, now joined by the [Windows](windows-vfs.md)
and [Linux](linux-vfs.md) adapters.
See [storage evidence](../milestones/milestones-m4-storage.md),
[SQL coverage](../milestones/milestones-m5-m7.md), [advanced queries](../milestones/milestones-m8.md), and
[core API mappings/adaptations](../milestones/milestones-m10.md) and [FTS4/FTS5/RTREE](../milestones/milestones-m11.md)
for implemented behavior. Extension codecs use native-compatible shadow formats;
managed posting caches and compaction policies have explicit scaling limits.
Contentless FTS5 writes use native origin tombstones and can retain only pending postings;
MATCH streams simple terms in both directions, seeks integer bounds using native
doclist indexes when present, and retains completed results in a bounded read cache.
A separate small encoded-page working set reduces repeated LIMIT allocation.
Completed decoded entries use directional bounded cursors, with lazy position
filters; a separately bounded reverse-offset cache reduces repeated stream setup.
Merge/optimize stream native segment records and persist resumable
level state; ordinary-content writes, secure-delete and complex query/auxiliary
views still have materialization limits. See the
[fifth M11 optimization report](../performance/performance-m11-optimization-5.md). Private memory storage
omits simulated durable copies; public MemoryVfs retains its fault model. Development
now covers macOS arm64, Windows x64 and the dedicated Ubuntu 24.04 x64 VM.
[M12 qualification](../testing/m12-qualification.md) records reliability evidence
for these hosts; additional architectures and physical power-cut testing remain open.
Read [architecture.md](architecture.md) for module boundaries and [todo.md](../todo.md) for
the ordered implementation backlog.

## Objective and baseline

Build a modern C# implementation of the SQLite engine, preserving its overall design,
SQL semantics, supported database formats, and transaction behavior. The production query,
storage, indexing, and recovery code will be managed C#. Native calls are appropriate for
operating-system services whose locking, shared-memory, or durability contracts require them.
Native SQLite is the correctness/performance reference, not the production execution backend.

Pin SQLite **3.54.0** (2026-10-09), the latest stable release on the official download page
when retrieved on 2026-10-13. Both the canonical source and generated amalgamation are stored
under [vendor/sqlite](../../vendor/sqlite/README.md); [upstream.json](../../vendor/sqlite/upstream.json)
records source identity and verified hashes. Scope follows this snapshot, not a moving latest release.

Use .NET 10 LTS and C# 14 as the initial stable toolchain; the local SDK is 10.0.401.
Pin the SDK and package versions when scaffolding. Keep NativeAOT/trimming viable through
explicit registration and source-generated interop; certify it after the JIT implementation works.
See Microsoft's [.NET 10 overview](https://learn.microsoft.com/en-us/dotnet/core/whats-new/dotnet-10/overview).

## Feature selection rule

The starting point is the library built directly from the unmodified `sqlite3.c` with no
feature-enabling or feature-omitting definitions. Add **FTS4, FTS5, and RTREE** explicitly.
The subsequent parity-suite request also adds **math functions and percentile/median
aggregates and windows**. These are deliberate additions to the original scope.
Then apply only the named exclusions below. Configure-script defaults, the SQLite CLI's
built-in extensions, and distribution packages do not define this scope.

A feature compiled into that library remains in scope when its initial runtime setting is off.
Examples include foreign-key enforcement, auto-vacuum, mapped reads, and the query planner
stability guarantee. Conversely, code merely present behind an inactive preprocessor branch
does not become a requirement. Some `SQLITE_ENABLE_*` definitions set runtime defaults rather
than include code, so neither name matching nor `PRAGMA compile_options` alone is sufficient.
Use source guards plus runtime SQL/API probes to produce an exhaustive feature manifest in M0.

### Retained capabilities

| Area | Required behavior |
| --- | --- |
| SQL and schema | SELECT and compound queries, all default join forms including RIGHT/FULL, subqueries, CTEs and recursive CTEs, INSERT/UPDATE/DELETE, UPSERT, RETURNING, views, triggers, constraints/conflict actions, foreign keys, STRICT tables, generated columns, rowid/AUTOINCREMENT and WITHOUT ROWID tables. |
| Schema maintenance | CREATE/DROP/ALTER, including the pinned grammar's constraint and column alterations; schema invalidation/reprepare, ATTACH/DETACH, TEMP schema, ANALYZE, VACUUM/VACUUM INTO, full and incremental auto-vacuum. |
| Query execution | SQLite affinity/coercion, NULL and collation rules, aggregates, FILTER/ORDER BY where supported, window functions/frames, sorting/spilling, indexes including expression/partial/covering/automatic indexes, statistics and default optimizer transformations. |
| Built-in functions | Every function registered by the default build: scalar/string/blob/numeric basics, aggregates, date/time, formatting, Unicode helpers, JSON/JSONB, JSON table-valued functions and operators. The requested math and percentile/median additions are also included. |
| Storage | Current SQLite format-3 database files with schema format 4; UTF-8 and UTF-16LE/BE database encodings, supported page sizes, overflow/freelist/pointer-map pages, incremental BLOB I/O, integrity/quick checks, bounded page caches and temporary storage. |
| Connections | Read-only/read-write/create, private in-memory and temporary databases, supported URI parameters, limits/configuration, serialized access by default, independent connections, busy/progress/interrupt handling, extended result codes. |
| Introspection | Supported PRAGMAs and table-valued PRAGMAs, compile/runtime feature reporting, EXPLAIN and EXPLAIN QUERY PLAN, statement/database/global diagnostics, table-column metadata available without optional origin metadata. |
| Extensibility | Managed scalar/aggregate/window functions, collations, virtual tables including planner constraint negotiation, callbacks/hooks/authorizer, managed FTS tokenizers and auxiliary functions. |
| Data movement | Online backup, serialize/deserialize with explicit ownership and the upstream WAL restrictions, incremental BLOBs, managed replacements for pointer/context associations. |
| Full text and spatial | FTS4 and FTS5 with their supported query syntax, tokenizers, auxiliary functions, index maintenance and formats; RTREE and integer RTREE with geometry/query callbacks. |

The pinned source contains recent features that an older SQLite checklist would miss: JSONB
iteration and array insertion, `unistr`, extended ALTER operations, `%J`/`%j` formatting,
`sqlite3_result_str`, `sqlite3_incomplete`, and schema/trigger-step limits. Inventory actual
registrations and [parse.y](../../vendor/sqlite/source/src/parse.y),
[json.c](../../vendor/sqlite/source/src/json.c), [func.c](../../vendor/sqlite/source/src/func.c),
[date.c](../../vendor/sqlite/source/src/date.c), and [sqlite3.h](../../vendor/sqlite/amalgamation/sqlite3.h).
Do not treat this overview table as a substitute for the exhaustive manifest.

### Explicit exclusions and adaptations

These are deliberate exceptions to the default-amalgamation rule, implementing the requested
omission of legacy/exotic features. Any additional exception must be recorded with its reason
and a negative test, rather than silently reducing scope.

| Feature | Decision |
| --- | --- |
| Persistent rollback journaling | Omit DELETE, TRUNCATE, PERSIST, MEMORY, and OFF journal modes for persistent databases, hot rollback-journal recovery, and super-journal coordination. `journal_mode=TRUNCATE` is distinct from the supported WAL TRUNCATE checkpoint. |
| Other durability settings | Persistent WAL accepts NORMAL and FULL. Reject synchronous OFF and EXTRA explicitly; do not silently downgrade or substitute. |
| Legacy SQL compatibility | Omit double-quoted string literal fallback, legacy ALTER behavior and obsolete schema formats 1–3. Preserve SQLite's remaining permissive typing and comparison behavior; modernization does not authorize changing SQL semantics. |
| Shared cache | Omit shared-cache mode, `cache=shared`, and its read-uncommitted behavior. Keep normal private-cache connections, ATTACH, and WAL reader concurrency. |
| Native extension ABI | Omit loading arbitrary C extensions and public raw-pointer/allocator/mutex replacement APIs. Provide managed registration and typed configuration/object lifetimes instead. Native VFS bindings are implementation details. |
| Obsolete API/platform support | Omit deprecated native entry points, ancient operating systems/VFS variants and historical locking workarounds that do not apply to supported platforms. Map useful nondeprecated convenience APIs to managed equivalents. |
| FTS3 public surface | Omit the legacy FTS3 module as a product feature. Retain all shared FTS3/FTS4 implementation required by FTS4, including its on-disk behavior and auxiliary support. Replace pointer-in-BLOB tokenizer registration with managed registration. |

Optional capabilities disabled at compile time in the bare amalgamation are excluded unless
required by FTS4/FTS5/RTREE or explicitly added by the math/percentile request. Exclusions include session/changesets/preupdate
hooks, snapshot API, unlock-notify, STAT4, ICU, GEOPOLY, RBU, recovery/expert extensions,
DBSTAT/DBPAGE/statement/bytecode introspection virtual tables, scan-status instrumentation,
optional result-column origin metadata, SQL UPDATE/DELETE LIMIT, ordered-set aggregates,
carray and optional FTS query/tokenizer variants. Ordered-set `WITHIN GROUP` syntax
remains excluded; the supported percentile functions use ordinary aggregate/window calls.
Extensions distributed separately, such as diskused, vec1, ZIP/CSV/file I/O helpers, and the
shell/Tcl/WASM/JNI applications, are not engine deliverables. Keep ordinary table metadata,
statement status, date/time arithmetic, and all default JSON functionality.

FTS4 enables shared FTS3 implementation in the reference build; FTS3's public alias appearing
in its module list is therefore an explicit comparison exception. Do not assume every native
symbol or PRAGMA needs an identically named public C# method; the API manifest must instead
give every symbol a supported equivalent, an internal-only adaptation, or an explicit exclusion.

## Storage and durability contract

New persistent databases use **WAL/FULL** by default; **WAL/NORMAL** is an explicit performance
choice. Both are first-priority modes, with separate tests and benchmark series. Keep the native
defaults for unrelated in-scope runtime settings unless a documented difference is necessary;
for example, retain foreign-key support even though its default enforcement setting is off.

| Mode | Intended guarantee, assuming the VFS/filesystem honors its contract |
| --- | --- |
| WAL/NORMAL | Atomicity and consistency through recovery; recent acknowledged commits may be lost after power/system failure. |
| WAL/FULL | Additionally synchronize the WAL for each committed transaction before acknowledging durable success. |

Port sync ordering from [wal.c](../../vendor/sqlite/source/src/wal.c) and
[pager.c](../../vendor/sqlite/source/src/pager.c), including checkpoint database sync, WAL reuse,
directory operations where required, and close-time behavior. `synchronous=FULL`, VFS
`SQLITE_SYNC_FULL`, and macOS `fullfsync` are separate concepts.
See [synchronous semantics](https://www.sqlite.org/pragma.html#pragma_synchronous).

Preserve one writer/multiple readers, snapshot isolation, read marks, checksums, frame commit
markers, shared-memory synchronization, busy behavior and stale-reader write-upgrade failures.
Support automatic checkpoints and explicit NOOP, PASSIVE, FULL, RESTART and TRUNCATE checkpoint
modes from the pinned header. Long readers must prevent unsafe WAL reuse, not lose their snapshot.
Checkpoint scheduling starts synchronously; any later background service must preserve this protocol.

SQL ROLLBACK, savepoints, statement atomicity, conflict handling and trigger undo remain required.
Temporary B-trees, sorter spill files, in-memory databases and serialized images need a private
ephemeral pager with undo and bounded-memory spill. These internal mechanisms do not expose
persistent rollback-journal modes. Failed statements must restore the correct state even when
dirty data has already spilled or frames have been appended to an uncommitted WAL transaction.

Retain ATTACH and per-database transaction guarantees; there is no crash-atomic commit spanning
multiple attached WAL databases. Keep WAL's restriction on changing page size in-place.
Implement VACUUM/INTO using a tested temporary-image/rebuild path compatible with this storage
profile; do not remove VACUUM simply because upstream internally uses other pager paths.
Document unsupported page-size changes after creation. See [WAL restrictions](https://www.sqlite.org/wal.html).

### File admission and interoperability

Preserve SQLite database, WAL and WAL-index formats for supported databases, so native SQLite
and the port can exchange files. Verify bidirectional reopen and cross-process reader/writer
behavior. Byte-for-byte identical database output and identical query plans are not required;
logical results, invariants, supported format semantics and concurrency contracts are.

Existing WAL databases can be opened after format/feature validation and recovery. Clean
rollback-header databases may be opened read-only after the necessary lock/journal checks;
require conversion to WAL by native SQLite before opening them writable. Reject files needing
hot rollback-journal recovery, or cases where safety cannot be established, without deleting
or rewriting sidecars. Supply a native conversion/recovery recipe in implementation documentation.
Reject unsupported schema formats explicitly; keep the format-3 header terminology distinct
from schema-format numbers and database header read/write versions.

Read-only WAL, immutable files, missing/read-only sidecars and private in-memory databases need
separate admission rules matching their guarantees. A process kill is not a power-loss simulation.
The test suite must cover both and distinguish loss of NORMAL commits from corruption.

Use local same-host filesystems for the supported WAL deployment. Network filesystem locking,
browser storage, distributed VFS, mobile-specific packaging, 32-bit and big-endian certification
are out of the first release. Concurrent native and managed access to the same file **inside one
process** is unsupported until both share proven lock/handle coordination: POSIX descriptor
closure can invalidate another connection's locks. Separate-process native interoperation is a
required test. See [SQLite's lock hazards](https://www.sqlite.org/howtocorrupt.html).

## Managed API contract

Expose a low-allocation API close to SQLite's execution model, plus optional .NET convenience
overloads. The M0 [managed API contract](../reference/api-contract.md) fixes core signatures and lifetime behavior;
these SQL-facing declarations are implementation targets for M6/M10.
Keep SQLite primary and extended result-code values, limits, parameter indexes and result types.

| Native family | Proposed C# equivalent |
| --- | --- |
| initialize/config/version/compile-option queries | Lazy process initialization, typed immutable engine configuration, version/source metadata and an explicit supported-feature registry. |
| open/open_v2, close/close_v2 | `Database.Open`/`TryOpen`, typed open options and deterministic `IDisposable`; a strict close result and a defined deferred-close/dispose policy for outstanding children. |
| prepare_v2/v3, step, reset, finalize | Owned `Statement`; UTF-8 and string prepare overloads returning consumed SQL/tail offset, `Step()` returning Row/Done/error, reset preserving bindings, and disposal/finalize result handling. |
| bind_*, clear_bindings, column_*, value_* | Typed scalar access, UTF-8/blob spans, SQL NULL distinct from empty values, parameter metadata, value/subtype/encoding APIs, explicit copy or ownership transfer. |
| exec/get_table and SQL string helpers | Convenience execution/materialization and format/build/complete/incomplete helpers on top of the core API. Avoid per-row allocations in the primitive API. |
| errcode/extended_errcode/errmsg/error_offset | Per-connection diagnostic state and typed errors; optional exceptions above the result-code layer. Preserve errors from step/reset/finalize and I/O. |
| functions, collations and context/results | Managed callback registrations with scalar, aggregate and window contexts, result builders, user data, auxdata/subtypes and deterministic cleanup. |
| virtual-table/module and planner APIs | Managed module/table/cursor interfaces with constraint/cost/order negotiation, conflict handling, transactions/savepoints and argument ownership. |
| hooks, authorizer, busy, progress, interrupt | Owned callback registrations; safe exception translation, documented reentrancy, cancellable execution and per-connection interruption. |
| blob_*, backup_*, serialize/deserialize | Disposable incremental BLOB/backup objects and owned image buffers; offsets, chunking, busy states and image lifetime restrictions retained. |
| wal_*, txn_state, autocommit | Typed durability/checkpoint options/results, WAL hooks, transaction state and savepoints. High-level transaction helpers must tolerate SQL-driven transaction changes. |
| status/db_status/stmt_status, limits, db_config, file_control | Typed supported counters/options and VFS controls, including 64-bit variants, table metadata, cache flush/release and auto-vacuum callbacks. Report managed memory honestly rather than mimicking malloc statistics. |
| bind_pointer/result_pointer, clientdata | Opaque managed object associations with type identity and lifetime rules; no unsafe pointer-integer emulation. |

SQL byte APIs and all error/tail offsets use UTF-8. The lexer scans managed strings
directly and preserves UTF-8 byte offsets and replacement behavior, avoiding a
redundant encode/decode copy. Stored values retain their explicit UTF-8/UTF-16 byte
encodings. Support SQLite's on-disk UTF-16 and encoding-sensitive collation semantics.
Do not replace SQLite conversions, comparisons, formatting or date/JSON semantics with superficially
similar .NET operations. Managed spans must never outlive their owner or escape across an await.

Binding copies caller data unless an explicit owned-buffer API transfers ownership. A borrowed
current-row view is invalid after step/reset/dispose or a conversion that replaces storage;
offer owned-copy accessors and generation-checked views where needed. Pager callers
can use `CopyPageRange` with caller-owned buffers when they need only a range;
public pinned reads retain their immutable-image lifetime. Closing a parent with
live statements/BLOBs/backups must be deterministic. Finalizers may release resources as a
fallback but cannot be required for releasing locks or committing transactions.

Default connection access is serialized, with SQLite-compatible callback/reentrancy rules.
Parallel queries use separate connections. Avoid placing a lock or allocating a task around
every opcode; one operation owns execution. `Interrupt` must work from another thread without
waiting for the executing connection's mutex. Catch user callback exceptions at the API boundary
and restore engine invariants. Keep blocking storage operations synchronous in the core.

## Performance design constraints

Preserve tokenizer/parser, planner/code-generator, VDBE, B-tree, pager/cache, WAL and VFS boundaries.
Optimize representation and hot loops while retaining recognizable upstream algorithms and
invariant comments. Port by subsystem with native differential tests, not a literal pointer-for-object
translation or a new storage/query architecture.

Use contiguous opcode/register/cursor arrays, tagged SQL-value structs, bounded scratch spans,
`BinaryPrimitives`, pooled page/sort buffers and explicit leases. Prefer UTF-8 byte operations,
integer handles/indices and concrete sealed implementations where they remove measured overhead.
That preference applies to stored text and binary data; it does not require encoding
managed SQL text merely to decode its token spellings again.
Use native gathered writes where they remove a measured syscall boundary. The
current macOS/Linux WAL paths use `pwritev` for frame header/page pairs, with ordinary
Windows buffered combined writes and a two-write fallback for other adapters and
observable crash boundaries. Platform evidence covers macOS arm64, Windows x64 and Linux x64;
the broader durability and reliability qualification remains in M12.
Avoid boxing, LINQ/iterator pipelines, reflection, per-cell heap objects, large struct copies,
unbounded stackalloc and repeated string conversion in execution/storage loops. Keep checked
bounds for hostile input; confine audited `unsafe` to necessary interop or measured hot spots.

Measure before adding SIMD, custom allocation, lock-free structures, aggressive inlining or
specialized opcode dispatch. Preserve overflow/NaN/rounding/collation behavior and safe GC pinning.
Pools need budgets and deterministic release; a faster benchmark that retains unbounded memory
is not an improvement. NativeAOT and JIT are separate measured configurations.

Common M8 operands are bound during preparation; unsupported expressions preserve
the interpreter's evaluation contracts. Reuse a query's private input cells only
when every consumer finishes before the next row. Publish owned result rows and
retain aggregate representatives independently. LIMIT sorting must preserve
offsets, stable ties and collation/NULL ordering, and must return to the bounded
spill path when its retained payloads exceed the budget. Optional optimization
metadata must not enlarge every scalar/point-query plan unnecessarily. Current
evidence and residual tradeoffs are in the [M8 optimization report](../performance/performance-m8-optimization-3.md).

Index-readable residuals may run before table lookup only when the complete pure
expression binds to index cells with the original affinity/collation semantics.
Do not weaken record validation to save decoding work. Keep window operands
immutable in prepared metadata, while scratch partition/result cells belong to
one execution. Copy retained keys/results at ownership boundaries, and evaluate
the required window partition before applying final LIMIT sorting. Retain winning
join-loop decisions instead of repeating their costing; invalidate them when a
rewrite or reprepare changes their inputs. Measure preparation separately so
execution improvements do not conceal added setup cost.

Eliminate a residual predicate only after proving its chosen access path enforces
the entire SQL comparison. Keep outer-join post-filters and unsupported proofs.
Reuse cursor/key frames within one execution, with exclusive rental, deterministic
return and cleared references. Window LIMIT optimization must preserve full
partition evaluation before trimming final results. Track preparation separately:
recomputing liveness for every already-covering index was a measured regression.

## Tests and performance evidence

Every implementation increment includes unit tests, native differential cases for its new
behavior, regression tests for fixes and the relevant performance checks once runnable.
Use deterministic seeds, invariant/property tests, malformed inputs, injectable clocks/randomness,
allocation-budget failures and a fault-injecting VFS. Port applicable public upstream tests with
source attribution and exclusion reasons; do not assume proprietary SQLite test suites are available.

Run integration tests against the pinned optimized native amalgamation, compiled with
`SQLITE_ENABLE_FTS4`, `SQLITE_ENABLE_FTS5`, `SQLITE_ENABLE_RTREE`,
`SQLITE_ENABLE_MATH_FUNCTIONS`, and `SQLITE_ENABLE_PERCENTILE`, plus recorded platform flags.
Keep a bare-default build for scope probes. Apply matched settings for DQS and other supported
runtime choices; filter intentional exclusions with named tests. Compare typed values, row order
only when specified, changes/rowids, transaction state and error codes. Do not normalize away
real differences; control time/random inputs and classify allowed diagnostic-text differences.

Start with a small benchmark set and add extension cases when implemented:

| Check | What it isolates |
| --- | --- |
| Prepared indexed point lookup | Reused statement, bind/step/reset, B-tree seek; one-row and small-range variants. |
| Scan/aggregate and sort/join | VDBE/value conversion, sequential access, planner and temporary spill behavior. |
| Batched insert/update | Fixed transaction sizes, index maintenance and WAL volume. |
| Single-transaction commits in NORMAL and FULL | Sync cost and p50/p95 latency, separately for each mode. |
| FTS4/FTS5 search and RTREE range queries | Extension query correctness, ranking/filtering, and index costs. |

Always report **slowdown = managed elapsed time / native elapsed time** for equal work;
for throughput use **native operations/sec / managed operations/sec**. `1.00×` is parity,
`2.00×` is twice as slow, and values below `1.00×` are faster. These are definitions, not measured
claims. Measured codec/page/WAL baselines are recorded in [milestone evidence](../milestones/milestones-m0-m3.md);
the first paired B-tree and SQL measurements are in [the M4–M7 report](../performance/performance-m4-m7.md).

Each record contains workload/dataset/seed, engine commits/source ID, native flags/compiler,
OS/CPU/architecture/storage/filesystem, .NET/GC/JIT settings, page/cache/mmap sizes, indexes,
WAL mode/synchronous/checkpoint policy, raw native and managed measurements, slowdown ratio,
repeat count/dispersion, allocations/GC and checkpoint/I/O totals. Compare identical datasets,
parameters, transactions and result checks. Separate prepare from execute, cold startup from
warmed runs, warm from controlled cold caches, and checkpoint-inclusive from foreground-only cost.

Use a thin equally shaped C# native adapter for end-to-end comparisons, amortize equivalent
boundary overhead, and label an optional standalone native harness separately. Do not compare a
high-overhead ORM wrapper against the primitive managed API. Run native and managed engines in
separate processes when file/lock state could interact. Alternate paired run order and keep
fixture setup/result validation outside timed regions.

Establish initial baselines before setting budgets. Record ratios on shared CI without hard
latency gates; use repeated runs on controlled machines for regression enforcement. Initial policy:
investigate a repeated >10% increase in slowdown relative to the last accepted comparable baseline,
only after accounting for measurement noise. A shipping slowdown target is an explicit later
decision based on actual data, never permission to weaken durability or correctness.

## Completion criteria

The engine is complete for this profile when every retained feature/API/PRAGMA is implemented
and tested, every exclusion is explicit, cross-platform file/WAL interoperability and recovery
gates pass, and the small benchmark suite publishes real slowdown ratios for both durability
modes. Partial milestones must report their remaining scope rather than claim whole-engine parity.
Documentation must describe actual supported platform/runtime versions, ownership, durability,
file admission, known differences and reproducible native/managed benchmark commands.


## M9 built-ins and configuration implementation

See [the M9 coverage matrix](../milestones/milestones-m9.md), [completion evidence](../performance/performance-m9.md)
and the current [optimization report](../performance/performance-m9-optimization-2.md).
`Values` owns SQLite-compatible numeric formatting, Unicode and date calculations;
`Vm/ExpressionRuntime.Builtins` dispatches scalar calls, and `Json` owns the native
JSONB format, JSON5 parsing, mutation, aggregation and internal virtual cursors.
Strict scalar calls use reusable argument registers. Constant calls use owned
statement-local slots cleared at reset; lazy conditional branches stay lazy.
BINARY collation follows database encoding, while NOCASE/RTRIM retain SQLite's
UTF-8 rules. Date functions read an injectable clock once per statement step. Date text
and modifiers are scanned as UTF-8 spans; fixed date/time output writes directly
to its owned buffer. strftime appends byte runs and numeric fields through a
bounded stack buffer that grows into private owned storage when needed.

Internal JSON cursors advance JSONB offsets with a bounded parent stack. Pure
built-in virtual-query operands are bound once, and proven non-retaining consumers
reuse private row frames. Retaining consumers keep owned rows; predicates still
containing virtual omissions use their existing per-row interpreter semantics.
Application virtual tables retain callback/lifetime guards. Scalar JSON paths
stay in UTF-8 rather than round-tripping through managed strings.

Correlated JSON scans reuse internal cursor/argument frames within a query execution,
with separate frames for nested uses of the same plan. Reset clears input references;
private rows are reused only for proven non-retaining consumers. Application virtual
tables retain their public callback and immutable argument contracts. JSON rowids are
local to each filter input, so IN scans preserve rows from distinct documents.

Emit JSON string escapes and integer printf fields directly into private output storage.
Size SQL quotes and JSON edit nodes from their final extent, then publish owned memory.
Keep sequential edit order, duplicate labels and nonminimal JSONB headers. The current
edit path still rebuilds ancestors; a single private edit buffer remains a measured
future target. Preserve SQLite floating formatting and convert printf output to database
encoding, including incomplete UTF-8 sequences produced by byte precision.

`Sql/RuntimeCatalog` is generated from native registrations and PRAGMA metadata.
It drives actual feature reporting, names/columns and lazy PRAGMA table modules.
`Database.Configuration` separates connection defaults from schema/pager settings.
Settings reach cache, WAL, mapping, private spill and VFS code rather than only
changing reported values. Runtime-off capabilities remain implemented. Heap-limit
PRAGMAs count resource-budgeted buffer leases, not the complete GC heap; this
managed adaptation and WAL-only policy are explicit in the coverage matrix.

JSON results retain immutable owners. SQL subtype 74 is preserved through ordered
aggregate spills using private sorter metadata and cleared at relational storage
boundaries. Native extension loading is excluded; M11 extension names are not
advertised by runtime registration lists until implemented.
