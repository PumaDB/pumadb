# M9 built-ins and runtime configuration

Development target: local macOS arm64, pinned SQLite 3.54.0, .NET 10. Production
execution is managed C#; native SQLite remains an independent oracle. The
[completion report](../performance/performance-m9.md) and current [optimization report](../performance/performance-m9-optimization-2.md) record implementation checkpoints,
allocation costs, all built-in scenarios and earlier milestone controls. Functional
completion does not mean the broader 1.2× performance target has been reached.

## Scope and source mapping

The generated [runtime catalog](../../src/PumaDB/Sql/RuntimeCatalog.Generated.cs)
contains 130 retained default function registrations (including encoding/arity
variants) and 58 PRAGMAs. It is regenerated from the pinned amalgamation's PRAGMA
flags/column tables and default-library registration probes with
`python3 tools/parser/generate-runtime.py --check`. The broader semantic function
catalog also knows the M11 extension names; those are not advertised as implemented
by `pragma_function_list`. Math, percentile, carray, loadable native extensions,
optional introspection modules and the public FTS3 tokenizer ABI are excluded.
FTS4/FTS5/RTREE and their auxiliaries remain M11 work.

| Retained area | SQLite implementation | Managed implementation | Executable evidence |
| --- | --- | --- | --- |
| Numeric, type, NULL/control, random, changes and identity functions | `func.c`, `vdbe.c`, `util.c` | `ExpressionRuntime`, `SqlValue`, `SqliteNumeric`, statement/connection state | `BuiltinFunctionTests`, existing `SqlEngineTests` and `ValueTests` |
| String/BLOB, Unicode, quoting, formatting, source/compile options and logging | `func.c`, `printf.c`, `utf.c`, `ctime.c` | `ExpressionRuntime.Builtins`, `SqlitePrintf`, `SqliteNumeric.Printf`, runtime catalog | Exact typed/byte comparisons; embedded NUL, malformed UTF-8, unhex separators, printf flags/precision and randomized binary exponent corpus |
| BINARY, NOCASE and RTRIM collations | `main.c`, `func.c`, `vdbeaux.c` | `SqliteText`, database-encoding-aware scalar/aggregate/sort/index comparisons | UTF-8 and UTF-16LE/BE min/max, comparisons, ORDER BY, existing index/codec tests |
| Default aggregates and windows | `func.c`, `window.c`, `select.c` | `AggregateAccumulator`, M8 aggregate/window execution, raw-byte group concatenation | M8 aggregate/window suites plus JSON ordered/window/spill tests |
| Date/time and every modifier | `date.c` | `SqliteDateTime`, statement clock cache and injectable `DatabaseOptions.Clock`/`TimeZone` | `DateFunctionTests`: date/modifier Cartesian corpus, floor/ceiling, timezones, negative weekday/end-of, timediff, clock resets and schema purity |
| JSON/JSON5/JSONB and arrows | `json.c` | `JsonBinary`, `JsonFunctions`, immutable owned/borrowed binary views | `JsonFunctionTests`: text/binary, malformed/error positions, flags, paths, depth, mutations, merge patch, nonminimal headers and native interchange |
| JSON aggregates and each/tree variants | `json.c`, `vtab.c`, `vdbesort.c` | `JsonAggregate`, four lazy `JsonTableModule` registrations; sorter subtype envelope | Ordered/DISTINCT/FILTER/windows, empty inputs, forced spill, correlated cursors, keys/paths/id/parent/subtypes |
| PRAGMAs and table-valued forms | `pragma.c`, `main.c`, `pager.c`, `wal.c` | `Database.Pragma*`, `PragmaTableModule`, generated metadata and pager configuration | `RuntimeConfigurationTests`, `RuntimeBehaviorTests`, existing pager/schema/maintenance suites |
| Runtime limits, URI, defensive/trusted configuration | `main.c`, `prepare.c`, `vdbemem.c`, `fkey.c` | `EngineLimits`, bind/value/record checks, `Database.Configuration`, schema and transaction guards | Lowered limits at bind/prepare/intermediate/result/record boundaries; URI modes; deferred FK/RESTRICT; schema repair; defensive writes; existing virtual-table trust tests |

## Function coverage

Every retained UTF-8 overload is exercised against native SQLite, including variadic
arity boundaries and window invocation. Randomness, clocks, logging and build
reporting use dedicated contract tests rather than requiring identical random bytes
or falsely claiming the C# assembly has native C compiler options. Registration
lists additionally compare builtin/type/encoding/arity/flags. Inactive branches of
CASE/iif/coalesce remain lazy. Deterministic calls with constant arguments use
statement-local owned result slots, corresponding to SQLite's `OP_Once`; resetting
or rebinding a statement clears them. Non-deterministic date inputs are rejected in
CHECK, generated-column and index expressions, while defaults may read the clock.

Strict scalar calls compile to register operations with argument storage reused
within an execution. Collations are bound during preparation. Each execution owns
its register frames, and published values retain immutable ownership. Encoding
conversion uses the connection encoding for literals, CAST, concatenation and
BINARY comparisons. UTF-8 functions retain SQLite's byte/NUL behavior instead of
silently normalizing input through .NET strings.

Date text/modifiers parse UTF-8 spans and write owned byte output directly; strftime
uses bounded stack/private output storage. Date calculations retain SQLite's Julian-day millisecond representation, rounding,
normalization, modifier ordering and localtime year mapping. The injected timezone
uses the platform's timezone rules; alternate platforms and timezone database
versions have not been certified by this macOS milestone.

JSON text is parsed to SQLite's JSONB format, including JSON5 syntax and native
numeric lexemes. Navigation validates bounded headers on visited nodes. Mutation
copies changed containers and preserves nonminimal replacement headers when native
SQLite does so. Four statement-local parsed-text cache entries avoid redundant
parses. Containers carry SQL subtype 74 where the native operation does; storage,
CTE/derived boundaries and aggregate spilling deliberately preserve or clear it
according to the SQL boundary. Sorter spill subtype metadata is private to the
sorter and does not change SQLite's record/database format.

JSON and PRAGMA cursors are internal managed virtual tables. They keep normal cursor/read
ownership but avoid application callback guards. `ColumnsUsed` avoids building
unused full paths. Traversal uses JSONB offsets and a bounded parent stack; object
keys decode only when requested. Pure built-in query operands bind once, with private
row reuse restricted to non-retaining consumers. Scalar JSON paths remain UTF-8.
Application virtual tables retain callback guarding and lifetime
rules. PRAGMA virtual tables use native flags to determine which forms exist,
which hidden arguments they accept, and their result column names.

## PRAGMA coverage matrix

All names below are retained and executable. Read-only table forms follow the
native `Result0`/`Result1` flags; a setter is not silently exposed as a table-valued
function. `wal_checkpoint`, `wal_autocheckpoint`, `mmap_size`, `shrink_memory` and
`incremental_vacuum` retain their native form restrictions.

| PRAGMAs | Behavior / backing layer |
| --- | --- |
| `analysis_limit`, `automatic_index`, `optimize` | Existing M8 statistics/planner controls and optimize actions |
| `application_id`, `user_version`, `schema_version`, `encoding` | Header metadata, signed native integer conversion, initial database encoding; defensive mode suppresses schema-version writes |
| `auto_vacuum`, `incremental_vacuum`, `freelist_count`, `page_count`, `page_size`, `max_page_count` | B-tree/pager layout, new empty database page size, growth limits and existing full/incremental vacuum |
| `busy_timeout`, `locking_mode` | Increasing bounded busy sleeps; requested exclusive lock acquired on use, released by normal mode |
| `cache_size`, `default_cache_size`, `cache_spill`, `shrink_memory` | Cache resize, persistent header default, private undo spilling and release of unpinned buffers |
| `cell_size_check`, `integrity_check`, `quick_check` | Structural and semantic checks; page layout validation is always enabled, so cell_size_check never weakens it |
| `checkpoint_fullfsync`, `fullfsync`, `journal_mode`, `journal_size_limit`, `synchronous`, `wal_autocheckpoint`, `wal_checkpoint` | WAL/NORMAL/FULL, actual VFS sync selection, restart truncation of checkpointed WAL, checkpoint thresholds and modes |
| `collation_list`, `compile_options`, `database_list`, `function_list`, `module_list`, `pragma_list` | Actual implemented/runtime registration and build metadata; lazy modules appear after registration |
| `data_version` | Per-connection external snapshot-change counter, excluding the connection's own commits |
| `defer_foreign_keys`, `foreign_keys`, `foreign_key_check`, `foreign_key_list` | Enforcement, deferred commit checks including RESTRICT, reset at commit/rollback, diagnostics and declaration metadata |
| `ignore_check_constraints`, `query_only`, `recursive_triggers`, `reverse_unordered_selects` | Execution guards, prepared-statement invalidation/reuse and supported unordered scan reversal |
| `index_info`, `index_list`, `index_xinfo`, `table_info`, `table_list`, `table_xinfo` | Expression/partial/covering/WITHOUT ROWID indexes, views, virtual tables, hidden/generated columns and schema lookup |
| `mmap_size`, `secure_delete` | Read-only main-file mapping limit, OFF/ON/FAST deletion and zeroing freed overflow pages for ON |
| `soft_heap_limit`, `hard_heap_limit` | Managed buffer-budget adaptation described below |
| `temp_store`, `threads` | TEMP lifetime/location and query spill policy; bounded M8 sorter workers |
| `trusted_schema`, `writable_schema` | Virtual-table trust, controlled schema repair/reset; defensive mode blocks direct schema/shadow writes |

Per-schema settings stay on `DatabaseSchema`/`PagePager`. Connection-wide settings
are inherited by newly attached/TEMP schemas where native SQLite does so. Header
cache defaults survive reopen. TEMP starts lazily; changing temp_store outside a
transaction drops the TEMP schema, while changing it in a transaction is rejected.
Explicit `DatabaseOptions.Storage` overrides remain available for tests and callers.
The SQL default cache is approximately -2000 KiB (483 4096-byte pages with native
page metadata allowance); low-level `PagerOptions.CachePages` stays 128.

### Deliberate managed adaptations and exclusions

* soft/hard_heap_limit account for **live resource-budgeted buffer capacity**
  (page-cache and scratch leases), not every managed object, the GC heap or memory
  owned by the embedding application. The hard PRAGMA can only lower a positive
  ceiling; soft pressure encourages eviction. Undo-store/plain-array allocations
  are not included in this accounting. M10 memory/status APIs must report this
  boundary explicitly.
* cache_spill controls the private uncommitted-page/undo store. Numeric thresholds
  use max(cache pages, spill pages) times page size; OFF keeps it in memory. This
  port never exposes uncommitted frames in the shared WAL. Default private undo
  memory remains the configured pager budget.
* WAL remains the only journal mode; synchronous OFF/EXTRA, rollback journals,
  shared cache/read_uncommitted, proxy locking and the legacy PRAGMAs identified
  in the [feature matrix](../reference/feature-matrix.md) are explicit exclusions. No setting
  silently activates native SQLite execution.
* Compile options describe the managed build, including `PUMADB_MANAGED`, rather
  than repeating native allocator/compiler flags or announcing unfinished M11
  modules. `sqlite_source_id()` identifies the compatibility reference snapshot.
* reverse_unordered_selects affects supported unordered scans; it cannot promise
  an order for every plan, just as SQLite does not guarantee unordered output.

## Runtime-off audit

| Capability | Default | Enabled behavior / evidence |
| --- | --- | --- |
| Foreign keys | OFF | Full existing enforcement, actions and deferred checks; M9 verifies defer_foreign_keys applies to RESTRICT and resets on transaction completion |
| Recursive triggers | OFF | Existing trigger programs and recursion/depth guards; PRAGMA changes invalidate prepared dependencies |
| mmap | 0 | Existing macOS VFS mapped reads; SQL size changes update pager options, negative values restore the configured default; `PagerMmapTests` cover leases/invalidation |
| Auto-vacuum | NONE | Full/incremental pointer maps, relocation and VACUUM conversion; schema/maintenance/fault tests retained |
| URI filenames | OFF | Explicit `DatabaseOptions.Uri`; percent decoding, localhost authority, ro/rw/rwc/memory, private cache, local VFS, immutable; shared-cache/nolock rejected |
| QPSG | OFF | Existing `Database.QueryPlannerStability`, binding-sensitive planning rules and `QueryPlannerExtendedTests` retained |
| Worker threads | 0 | `threads`/WorkerThreads limit up to 8; M8 bounded sorter workers honor the actual available memory budget |

These are implemented capabilities, not compile-disabled omissions. Separate
negative tests verify absence of advanced math, percentile, carray, optional
introspection and native extension loading. Full managed callback registration
and the remaining native API equivalents stay in M10.

## Validation and performance acceptance

The final evidence in [performance-m9.md](../performance/performance-m9.md) records the tested
assembly hash, full test count, Release build result, generator checks and serial
benchmark procedure. Native helpers run outside production and preserve typed
checksums, row counts, plans, individual timing samples and managed allocations.
Every M9 benchmark must validate before reporting a ratio. Initial incomplete
checkpoints remain in the repository with null timings, rather than being used
as evidence of parity. The v1 benchmark's unordered aggregate/LIMIT fixture was
corrected in v2; those earlier invalid cases cannot be compared numerically.
