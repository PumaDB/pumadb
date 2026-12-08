# Fixtures, reproducibility and test attribution

Current qualification hosts are macOS arm64, Windows x64 and Ubuntu 24.04 x64.
The native oracle is test and benchmark infrastructure;
the production assembly never calls native SQLite. Build it with
`python3 tools/native/build.py`. This verifies archive sizes, SHA3-256, ZIP CRCs, the amalgamation
hash, and every extracted upstream file against its original archive before compiling.

The `default` reference receives only `-O3 -DNDEBUG`; the `enabled` reference additionally receives
`SQLITE_ENABLE_FTS4`, `SQLITE_ENABLE_FTS5` and `SQLITE_ENABLE_RTREE`. Outputs, exported symbols,
preprocessor macros, compiler identity, runtime defaults and registration lists are in
`artifacts/native/{default,enabled}`. The CLI is a fixture tool; its shell-specific registrations
do not expand engine scope. Regenerate the two inventories with
`python3 tools/generate-inventories.py` after building.

## Fixture contract

`tests/PumaDB.Tests/Native/Fixtures.cs` owns `typed-v1`, seed `0x504D4442`. Its explicitly specified
xorshift32 generator produces stable bytes independently of the runtime's `Random` algorithm.
`CreateDatabase` generates 128 ordered rows by default, fixed rowids, UTF-8 text containing λ,
and reproducible blobs, using 4096-byte pages, WAL, FULL or NORMAL and disabled autocheckpoint.
The file is explicitly checkpointed before reopening. Every test gets a unique temporary
directory, closes handles, and deletes its own files in `finally`.

The native adapter preserves NULL/integer/real/text/blob classes, Int64 boundaries, empty blobs
and strings, embedded NULs, UTF-8 text, result and extended codes, changes, rowid and autocommit.
Queries bind every parameter explicitly. Results are copied before statement finalization.
Ordered comparison is the default; unordered comparison is an explicit multiset comparison
that preserves duplicates and storage classes. Error-message text is captured for diagnosis,
but exact wording is not a compatibility requirement; error codes and side effects are.

Control time, randomness, row ordering and collation inputs in differential cases. Do not compare
unseeded `random()`, wall-clock `now`, unspecified row order or planner text as deterministic
results. A managed/native difference needs an individually named regression and a documented
scope exception. No broad exception for numeric coercion, encoding, transaction state or
floating-point discrepancies is allowed.

Corruption cases start from copied native fixtures. Use `Fixtures.Flip` for reproducible
single-bit mutations, explicit truncation for short pages/headers/frames, and targeted field
changes for sizes, salts, checksums, page numbers and commit markers. Preserve the pristine
fixture and test that error paths leave the input unchanged. The deterministic fault VFS
separately models volatile/durable state and injected I/O failures; process-kill tests provide
different evidence from modeled power loss.

`StorageProcessTests` starts the managed `tools/PumaDB.StorageWorker` in a separate process,
waits for a named pager observer boundary, and kills the process without graceful disposal.
Its 15 cases cover uncommitted spill/header/body, commit header/body, FULL commit sync,
publication, successful commit acknowledgement, and interrupted checkpoint writes. The
parent recovers two independent copies of each crashed database/WAL/shared-memory image:
one with the managed pager and one with native SQLite, then checks `user_version` and native
`integrity_check`. NORMAL and FULL process termination leaves the operating system's cache
alive; successful recovery here establishes crash handling, not power-loss durability.

## Converting an existing rollback database

With other connections closed, let the pinned native engine recover any rollback journal and
verify the database, then convert it to WAL:

```sh
artifacts/native/enabled/sqlite3 /path/to/database.db 'PRAGMA integrity_check; PRAGMA journal_mode=WAL; PRAGMA wal_checkpoint(TRUNCATE);'
```

Check that integrity returns `ok` and journal mode returns `wal` before opening writable with
PumaDB. Keep database and recovery sidecars together until native recovery finishes; PumaDB
does not delete uncertain rollback journals or attempt rollback-mode recovery. Clean
rollback-header databases can instead be admitted with `PagerOptions.ReadOnly = true`.

## Public upstream suites

Canonical SQLite tests are retained unmodified under `vendor/sqlite/source/test`, with upstream
provenance in `vendor/sqlite/upstream.json`. SQLite's public-domain dedication is preserved in
`vendor/sqlite/source/LICENSE.md` and individual source headers. Imported regression cases must
record the original relative filename, test name, source ID, adaptation and scope decision.
Use the tracked ledger `tests/upstream-imports.json` for direct imports from the pinned source
and `tests/PumaDB.SqliteParityTests/Upstream/cases.json` for the 13,743 earlier adapted identities.
`python3 tools/audit-m12-coverage.py` reconciles these with the current public files and all
188 individually justified exclusions in `tests/upstream-coverage.json`. Repository-authored
fixtures and tests are not upstream imports; a file with imported cases is not a completed file.

The public Tcl suite is source evidence, not an executed or translated full test suite.
TH3 and other proprietary/unavailable suites are not assumed. Session, snapshot, optional
extensions, rollback-journal, shared-cache and legacy cases are excluded only when their
individual feature decision is in the inventory. Future imports keep per-case exclusions;
skipping an entire public test file needs a reason covering every skipped case.

## Local verification jobs

Run `bash tools/verify-local.sh all` for source/native build, inventory regeneration, Release
build, all unit/differential/fault/interoperability tests, native SQL baselines, and paired codec
and pager benchmarks. Paired benchmark processes use `DOTNET_TieredCompilation=0`, perform
their documented warmups, and record that runtime setting. `benchmark` also builds its
prerequisites before running all three benchmark programs.
The `build`, `test`, `fault`, `interop` and `benchmark` arguments split the work for local use.
After `build`, `test` runs the shorter suites; `fault` includes VFS faults and the storage,
storage-edge and WAL-recovery suites, and `interop` includes native differential tests and
managed/native subprocess tests. These convenience selections may overlap; `all` invokes
the complete test assembly once. No hosted CI or
non-macOS build qualification is claimed. macOS arm64 is the currently exercised machine;
macOS x64 needs real target hardware before qualification. Linux/Windows and other
architectures are deferred by the current local-development scope.

For paired checks without rebuilding every native library, run after `build`:

```sh
DOTNET_TieredCompilation=0 dotnet run --project benchmarks/PumaDB.PrimitiveBench -c Release --no-build --no-restore
DOTNET_TieredCompilation=0 dotnet run --project benchmarks/PumaDB.PagerBench -c Release --no-build --no-restore
```

The .NET SDK is pinned by `global.json`. `NUGET_PACKAGES` can select an existing cache; the
verification script honors it and otherwise uses the current user's usual `.nuget/packages`.
Package restore needs a populated cache or access to the configured package sources.

## M11 full-text and spatial fixtures

Optimization 4 retains all 27 lookup controls and adds twelve cases: repeated
descending LIMIT, reduced detail, tombstones, multiple segments, reverse full
scans and rowid bounds, 64-byte leaves with multi-level doclist indexes, and
accelerator-free fallback reads. The latter remove only optional doclist indexes
from native fixtures and pass native integrity checking before timing. They retain
identical leaf packing in both engines; managed writer geometry is covered by
separate differential tests. See [optimization 4](../performance/performance-m11-optimization-4.md).

Optimization 5 adds ten decoded-cache-history performance cases and
`Fts5PackedCursorTests`. Bounds cover signed extremes, fractional/text/blob/NULL
operands, contradictions and both directions after a complete cache fill. Tests
also cover lazy column/initial filters, highlights, shared reverse offsets,
independent cursors, eviction, held snapshots and reseek after writes. Nine timed
cases complete one scan followed by 999 LIMIT queries; the initial scan is
included for both engines. See [optimization 5](../performance/performance-m11-optimization-5.md).

Optimization 3 retains these corpora and expands lookup coverage to 27 scenarios:
repeated broad LIMIT, reduced-detail/deleted data, eight segments with automatic
merges disabled, large offsets, lower rowid bounds and descending LIMIT. The new
`--fts-merge` corpus starts from identical native-generated 6,000-row files with
eight insertion transactions, updates/deletes, prefix=3, 512-byte FTS leaves and
483-page caches. Eleven cases record native slowdown, allocation, first/p95/maximum
latency, `%_data` payload bytes, WAL bytes, segment counts and resume steps. Both
engines verify final MATCH checksums and integrity outside timing. See
[optimization 3](../performance/performance-m11-optimization-3.md) for equal-work distinctions,
GC diagnostics and complete provenance.

Optimization 2 adds `--fts-lookup`: nineteen scenarios over identical native-created
WAL files with 2,000, 20,000 or 60,000 rows, two indexed columns, a four-character
prefix index, unique document terms, common words and multilingual text. Default
merge settings remain except deletion merging is disabled in the contentless-delete
case. Every sample reopens the connection; the OS cache is warm and cache size is
483 pages. Open, prepare, BEGIN and setup are excluded. Binding, stepping, resetting
and the first MATCH are timed; warm scenarios include that first cold operation.
Three warmups precede seven alternating native/managed samples. Both engines check
the same result checksum; full row/auxiliary contracts have separate native tests.

The harness tracks elapsed slowdown, managed allocation, first/p95 statement latency
and approximate process-wide retained-heap deltas. GC runs before and after timing
for the latter measurement, which can be negative and is neither peak memory nor an
exact cache-size measure. Native allocation is not measured. `PUMADB_FTS_LOOKUP_ONLY`
selects diagnostics; `tools/run-m11-lookup.py --cases` records paired subsets with
reversed engine order and matched harness hashes. See [optimization 2](../performance/performance-m11-optimization-2.md)
and [all scenario tables](../performance/performance-m11-optimization-2-scenarios.md).

`ExtensionsBench.cs` embeds a reproducible five-document corpus repeated over 1,000
explicit rowids. The texts are “database engine transaction wal commit”, “search text
unicode phrase query”, “database engine index page cache”, “spatial tree coordinates
range query” and “transaction rollback wal durability”. Spatial rows use
`x = rowid * 73 % 1000`, `y = rowid * 137 % 1000` and width/height ten. Setup uses identical
SQL and a 483-page cache in both engines. Default runs retain constant updates and add
changing updates, inserts, deletes, rowid lookups, phrase/prefix/prefix-index queries,
snippets and ranking. WAL/NORMAL and WAL/FULL batches and individual commits are separate.

Each case has three warmups and seven alternating native/managed samples. Setup,
open/prepare and final verification are excluded; binding, stepping/reset, result
consumption and COMMIT/index flush are included. Native timing stays inside a C batch.
Query checksums and independent final-state SQL checksums must agree before a report is
accepted. Allocation counts are managed bytes per operation, not a native heap comparison.
The query workloads are warm, small-index measurements; they do not qualify cold large
indexes, memory scaling or contention. FULL measurements include local sync latency and
are sensitive to storage/cache conditions.

```sh
python3 tools/native/build.py --extensions-only
DOTNET_TieredCompilation=0 dotnet benchmarks/PumaDB.SqlBench/bin/Release/net10.0/PumaDB.SqlBench.dll --extensions benchmarks/results/extensions-local.json
```

`PUMADB_EXTENSIONS_ONLY=fts4,fts5,rtree` selects modules;
`PUMADB_EXTENSION_CASES=term,phrase,update-changing` selects cases. The default runs all 39.
`tools/run-m11-extensions.py` pairs frozen engines with identical harness hashes, reversing
engine order on the second run. Do not build or run other tests/benchmarks during timing.
See [M11 measurements](../performance/performance-m11.md) for exact archives and evidence hashes.

`FtsMaintenanceBench.cs` adds twelve contentless-delete workloads over 2,000 rows:
`database engine transaction café group{rowid % 47} token{rowid}`, with prefix lengths
two and three. It covers batch/individual inserts, updates and deletes, deletion
thresholds, full/column/none detail, and WAL/NORMAL/FULL. Merging is disabled to expose
append/tombstone costs, except the deletion-threshold case (`automerge=4`,
`deletemerge=10`); `crisismerge=1000` applies throughout. These are controlled
maintenance-policy fixtures, not a claim about all default sustained workloads.

Each uses three warmups and seven alternating pairs, with native timing inside C.
The setup WAL is checkpointed and truncated before timing; final WAL bytes measure
subsequent growth, including headers and frames. The first post-checkpoint write is
included. Reports include elapsed slowdown, allocation, p50/p95/maximum statement
latency, final index/segment/tombstone sizes, and MATCH/rowid checksums. Batch elapsed
time includes COMMIT, but per-statement latency excludes that final COMMIT. No forced
GC is inserted between setup and timing; GC pauses remain visible.

```sh
DOTNET_TieredCompilation=0 dotnet benchmarks/PumaDB.SqlBench/bin/Release/net10.0/PumaDB.SqlBench.dll --fts-maintenance benchmarks/results/maintenance-local.json
python3 tools/run-m11-maintenance.py --baseline artifacts/performance/m11-opt1-baseline --current artifacts/performance/m11-opt1-verified --prefix local-maintenance-comparison
```

`PUMADB_FTS_MAINTENANCE_ONLY=delete-batch,update-commits` selects diagnostic cases.
[Optimization 1](../performance/performance-m11-optimization-1.md) retains checkpoints and matched
baseline/final runs; the original 39 extension scenarios remain separate controls.

Repository-authored extension tests include separate dense query/tokenizer corpora,
native/managed file round trips, 1,400 independently built spatial rows and mixed edits,
large positions/terms with FTS5 page settings 32/512/65,536, and targeted corruption.
`ExtensionRecoveryTests` adds eight process-termination cases spanning FTS4, FTS5 and RTREE
in one WAL transaction. It uses independent native and managed recovery copies, checks
MATCH/spatial results and extension/core integrity. This extends process-crash evidence;
it does not model lost operating-system buffers or establish power-loss durability.
