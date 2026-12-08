# Performance checks

The [M14 report](../docs/performance/performance-m14.md) refreshes all 448 synchronous
native comparisons on macOS and checks 28 common cases against a frozen pre-change
baseline. Async uses a separate eight-case `PumaDB.AsyncBench` harness, reporting
async/same-managed-sync time, latency, allocations and forced suspension. Its ratios
are not part of the five native slowdown groups. Build before timing, then run each
process serially:

```sh
DOTNET_TieredCompilation=0 dotnet benchmarks/PumaDB.AsyncBench/bin/Release/net10.0/PumaDB.AsyncBench.dll benchmarks/results/my-async-basic-1.json
DOTNET_TieredCompilation=0 dotnet benchmarks/PumaDB.AsyncBench/bin/Release/net10.0/PumaDB.AsyncBench.dll benchmarks/results/my-async-basic-2.json
```

Both outputs must be fresh paths. The async check uses warm in-memory reads, real
local WAL NORMAL/FULL commit plus checkpoint, and two warmups followed by seven
alternating paired rounds. It is a basic single-caller verification; concurrency,
queue bounds and cancellation are qualified by the async test suite.

The [macOS async optimization follow-up](../docs/performance/performance-m14-async-optimization.md)
uses `tools/run-m14-async-optimization.py --prefix my-async-comparison` to rerun the
retained original async assembly and current assembly with the exact same frozen
harness/core, in AB/BA order. It verifies that core production sources and bytes
remain unchanged. Use a fresh prefix and keep the baseline archive; the report
includes raw time changes as well as async/sync ratios and allocation changes.

The latest [M12 three-platform report](../docs/performance/performance-m12.md)
retains all original identities, five strict cumulative groups, common/indexed
operations, family summaries and matched regression rechecks. Qualification tests,
fuzzing, AOT publication and VM crashes run separately from timed sweeps. The
[M12 procedure](../docs/testing/m12-qualification.md) records exact commands and
evidence. `tools/compare-m12-performance.py` compares same-host summaries with
10% macOS/Windows and 30% Linux investigation thresholds; it preserves all raw
changes. `tools/report-m12.py` regenerates the final report and recheck assessment.

Windows x64 uses `tools/verify-windows.ps1 build` followed by
`tools/verify-windows.ps1 benchmark`. This builds native `.dll` helpers with
Win32 VFS/QPC timing and runs the full paired matrix twice in a frozen archive.
The original 448 identities yield 447 measured Windows cases and one explicitly
unavailable `HAS_MOVED` control. Keep Windows/native comparisons separate from
macOS results; see [the Windows port report](../docs/performance/performance-windows-port.md).

Linux x64 uses `sh tools/verify-linux.sh build` and `sh tools/verify-linux.sh benchmark`.
It builds `.so` references against the pinned SQLite source, uses the Linux `unix`
POSIX adapter and monotonic helper clocks, and retains all **448 measured cases**.
See [the Linux development guide](../docs/testing/linux-development.md); keep its
results separate from the other hosts.
The [dedicated Ubuntu 24.04 VM](../docs/testing/ubuntu24-vm.md) has its own
Clang 18 baseline. Keep its results separate from the original Ubuntu 20.04/
Clang 10 host baseline, including when both runs use the same engine commit.

The [M15 baseline](../docs/performance/performance-m15-baseline.md) refreshes **448
scenarios** against pinned SQLite: all 402 M11 optimization-5 controls, 40 restored
function/transfer cases and six basic pager/savepoint cases. The
[complete inventory](../docs/performance/performance-m15-baseline-scenarios.md) lists
both independent runs, native/managed batch times, slowdown and allocations. It keeps
different ownership/work contracts and threshold-crossing results explicit.

Build and validate before timing, then run serially without builds/tests/profiling:

```sh
python3 tools/run-m15-baseline.py --prefix m15-next --archive artifacts/performance/m15-next
python3 tools/report-m15-baseline.py --prefix m15-next
```

The runner freezes all six current Release harnesses with one engine, validates native
source IDs and checksums, clears diagnostic `PUMADB_*` overrides and runs two sweeps
with reversed family order. It preserves original fixture counts and each harness's
sampling protocol. Use fresh prefix/archive names; existing evidence is never overwritten.
`--only` selects named families for labelled follow-ups, and `--resume` verifies prior
completed runs before continuing. This is current versus native, not a before/after
engine comparison; implementation checkpoints still need matched baseline/current archives.

The requested parity-feature additions have two new SQL benchmark groups:
`--parity-functions` (math, percentile aggregates/windows and filtered JSON traversal)
and `--parity-maintenance` (backup, output page-size conversion and generated-column
record transfer). Reports retain seven alternating native/managed samples after three
warmups, validate results and record allocations and binary hashes. Cross-page-size
backup compares logical contents: native SQLite uses a rollback destination and adopts
the source size; PumaDB rebuilds into the destination size through WAL.

`tools/run-parity-features.py` compares archived baseline/current engines across 219
existing scenarios, using identical harnesses and reversing archive order for the
second run. Pass `--baseline`, `--current` and a new `--prefix` for later comparisons;
existing evidence is never overwritten. `tools/report-parity-features.py` verifies the
retained manifests and renders the [complete tables](../docs/performance/performance-parity-features-scenarios.md).
See [analysis, contracts and remaining targets](../docs/performance/performance-parity-features.md).
The [median/transfer optimization report](../docs/performance/performance-median-transfer.md)
adds table/covering/filtered/distinct/expression/range median controls and resident,
narrow, overflow, nonempty-target, unindexed and small-page transfer cases. The runner
also accepts `--only parity-functions parity-maintenance` and `--only pager-workloads`;
its default remains the original 219 controls. `tools/report-median-transfer.py`
verifies the three final manifests and renders the expanded paired scenario tables.
`PUMADB_BUILTINS_ONLY` selects one function case; `PUMADB_PARITY_MAINTENANCE_ONLY`
accepts comma-separated maintenance names. Extension reports include per-sample GC
counts; `PUMADB_EXTENSIONS_FORCE_GC=1` collects before each sample for a separately
labelled diagnostic and must not replace ordinary-condition measurements.

M11 optimization 5 extends `--fts-lookup` to 49 cases. Nine new cache-history cases
complete a full scan before 999 LIMIT queries, including rotating bounds, column
filters, indexed prefixes, reduced detail and contentless deletions. The initial
scan is timed in both engines; a separate control runs 50 complete descending
scans. Existing repeated cold-stream LIMIT cases remain distinct. Use
`tools/run-m11-optimization-5.py` with frozen matched harnesses and engines, then
`tools/report-m11-optimization-5.py`. The [analysis](../docs/performance/performance-m11-optimization-5.md)
retains two implementation checkpoints, memory tradeoffs and all 402 scenarios.

M11 optimization 4 expands `--fts-lookup` to 39 cases, adding reverse scans,
repeated descending LIMIT, rowid bounds, multi-level doclist indexes and no-index
fallbacks. All preceding controls remain. Use `tools/run-m11-optimization-4.py`
with frozen baseline/current engines, followed by `tools/report-m11-optimization-4.py`.
The [analysis](../docs/performance/performance-m11-optimization-4.md) explains source mappings,
cache bounds, timing boundaries and residual costs.
Merge follow-ups can set `PUMADB_FTS_MERGE_SCALE=4` for longer insert runs or
`PUMADB_FTS_MERGE_DIAGNOSTIC_GC=1` to collect before timing. The diagnostic harness
records collection counts and pause deltas. These are separate controls; the main
matrix keeps its original timing conditions and frozen harness.

M11 optimization 3 extends `--fts-lookup` to 27 cases and adds eleven `--fts-merge`
cases for budgeted steps, complete resumption, optimize, native-started merges,
detail/tombstone variants, default WAL/NORMAL and WAL/FULL inserts, and crisis
merges. Step latency is not equal work versus the old engine, which ignored page
budgets. Completion and optimize compare equivalent endpoints. Both engines use
identical copies of the native-generated merge fixture; output layouts may differ.

```sh
DOTNET_TieredCompilation=0 dotnet run --project benchmarks/PumaDB.SqlBench -c Release --no-build --no-restore -- --fts-merge benchmarks/results/fts-merge-local.json
```

Use `tools/run-m11-optimization-3.py` after freezing identical harnesses with the
two engine assemblies. Run benchmarks serially, without builds/tests. The
[analysis](../docs/performance/performance-m11-optimization-3.md) and
[380 scenario tables](../docs/performance/performance-m11-optimization-3-scenarios.md) retain
checkpoints and timing flags. Maintenance reports now include GC collection/pause
telemetry. `PUMADB_FTS_MAINTENANCE_SCALE=4` extends diagnostic operation counts;
`PUMADB_FTS_DIAGNOSTIC_GC=1` collects before timing. Neither changes the original
main matrix, and reports distinguish these diagnostics explicitly.

M11 optimization 2 added nineteen FTS5 cold/warm lookup cases with 2,000–60,000 rows,
including broad queries, rare-first phrases, rotating terms and early LIMIT:

```sh
DOTNET_TieredCompilation=0 dotnet run --project benchmarks/PumaDB.SqlBench -c Release --no-build --no-restore -- --fts-lookup benchmarks/results/fts-lookup-local.json
```

`tools/run-m11-lookup.py` compares frozen engines in both orders, preserving latency,
allocation and approximate retained-heap samples. Its `--cases` option selects paired
follow-ups. See [optimization 2](../docs/performance/performance-m11-optimization-2.md) and the
[optimization 2 tables](../docs/performance/performance-m11-optimization-2-scenarios.md).

M11 optimization 1 adds twelve contentless FTS5 maintenance cases with slowdown,
allocation, statement latency, index size and WAL growth measurements:

```sh
DOTNET_TieredCompilation=0 dotnet run --project benchmarks/PumaDB.SqlBench -c Release --no-build --no-restore -- --fts-maintenance benchmarks/results/fts-maintenance-local.json
```

`tools/run-m11-maintenance.py` compares frozen engines in both orders. See the
[method and timing boundaries](../docs/testing/fixtures.md#m11-full-text-and-spatial-fixtures)
and [optimization report](../docs/performance/performance-m11-optimization-1.md).

M11 adds 39 FTS4/FTS5/RTREE query and mutation scenarios, including separate
WAL/NORMAL and WAL/FULL batch/individual commit workloads. Build the native helper
with `python3 tools/native/build.py --extensions-only`, then run:

```sh
DOTNET_TieredCompilation=0 dotnet run --project benchmarks/PumaDB.SqlBench -c Release --no-build --no-restore -- --extensions benchmarks/results/extensions-local.json
```

For short diagnostic samples, `PUMADB_BUILTINS_PREPARE_SCALE` increases built-in
preparation counts, while `PUMADB_QUERY_ONLY` and `PUMADB_QUERY_SCALE` select and
lengthen query execution. `PUMADB_QUERY_PREPARE_SCALE` independently lengthens query
preparation (up to 64×); defaults preserve the original workload counts.

Reports include three warmups, seven alternating pairs, both engine times, slowdown,
managed allocation, query/final-state checksums and engine/harness/helper hashes.
`tools/run-m11-extensions.py` compares frozen engines serially with identical harnesses.
See [the corpus and timing boundaries](../docs/testing/fixtures.md#m11-full-text-and-spatial-fixtures),
[M11 performance analysis](../docs/performance/performance-m11.md) and
[all current scenario measurements](../docs/performance/performance-m11-scenarios.md).

M10 has fourteen API checks with native C callbacks and batched native timing:

```sh
DOTNET_TieredCompilation=0 dotnet run --project benchmarks/PumaDB.SqlBench -c Release --no-build --no-restore -- --api benchmarks/results/m10-api-local.json
```

These cover scalar/aggregate/window callbacks, collation sorting, binding/columns,
metadata, trace/progress hooks, client data and formatting. The four added controls
retain full scalar scans, multiple callback windows, custom-collation DISTINCT and
custom-collation partitioning. Setup and initial prepare
are excluded; the progress case includes automatic reprepare after handler installation.
Reports preserve seven alternating samples after three warmups, checksums,
hook counts, allocations and engine/harness/native-helper hashes. Each ratio is
managed elapsed time divided by original SQLite elapsed time. Native allocation is
not inferred from managed allocation. `PUMADB_API_ONLY` selects comma-separated
scenario names for diagnostics; the default always runs all fourteen. Build the
native API helper alone with `python3 tools/native/build.py --api-only` (the command
still validates the pinned source). Use `tools/run-m10-api-comparison.py` for two
serial pairs with reversed engine order and identical harness hashes. Freeze both
archives first; do not build or run tests during timing. See the
[M10 optimization evidence](../docs/performance/performance-m10-optimization-1.md) for checkpoints
and existing-layer controls; [M10 completion evidence](../docs/performance/performance-m10.md)
preserves the earlier ten-case measurements.

The [current status](../docs/performance/performance-status.md) and
[M8 optimization follow-up](../docs/performance/performance-m8-optimization-3.md) cover 19 advanced query scenarios
(preparation and execution separately) and all 179 earlier-layer controls with
fresh controls against the previous optimization and serial repeats. The
evidence manifest (`benchmarks/results/m8-opt3-performance-manifest.json`) identifies the exact
engines and report checksums. The [first M8 optimization](../docs/performance/performance-m8-optimization.md)
and [round-27 report](../docs/performance/performance-round27.md) preserve earlier checkpoints. The [M8 implementation report](../docs/performance/performance-m8.md)
retains its original pre-M8 comparisons; those are a different baseline.

The M8 runner is included in `tools/verify-local.sh benchmark`. Run it separately
after building with:

```sh
DOTNET_TieredCompilation=0 dotnet run --project benchmarks/PumaDB.SqlBench -c Release --no-build --no-restore -- --queries benchmarks/results/m8-queries-local.json
```

It records native and managed plans, typed result checksums, allocations and seven
alternating samples after three warmups. Prepare/finalize and prepared
step/consume/reset have separate ratios. Missing or incorrect queries have no
managed timing. The native C batch helper is `tools/native/query-benchmark.c`;
`tools/native/build.py` builds and fingerprints it. For matched archived controls,
use `tools/run-m8-controls.py`; archive requirements and final commands are in the
[performance review](../docs/performance/performance-m8-optimization-3.md#reproduction-and-provenance).

Run `python3 tools/run-benchmarks.py` after the native build. This measures the pinned native
engine directly in an optimized C process, without C# interop overhead. Each workload warms
once, repeats seven times, and validates its result outside timing. The fixed fixture has 4096
integer rows. Prepared lookup, scan/aggregate, batched writes and individual commits are
separate workloads; NORMAL and FULL write results stay separate. Preparation/startup is
excluded. WAL checkpoints run explicitly and have separate raw and inclusive elapsed times.

`bash tools/verify-local.sh benchmark` builds prerequisites and runs that baseline plus the
paired managed/native codec, VFS, page/WAL, B-tree and SQL programs. These write
`benchmarks/results/m1-codec-optimized.json`,
`benchmarks/results/m1-codec-optimized-representative.json` and
`benchmarks/results/m3-pager-optimized.json` and
`benchmarks/results/pager-workloads.json`, use warmed
Release code with `DOTNET_TieredCompilation=0`, and validate workload results. The page/WAL
native shim is compiled with the requested FTS4/FTS5/RTREE profile at `-O3 -DNDEBUG`; its
compiler/flags are captured in `artifacts/native/pager/metadata.json`. The original
`benchmarks/results/m1-codec.json` and `benchmarks/results/m3-pager.json` remain
historical baselines. See [production improvements](../docs/performance/performance-improvements.md)
for the integrated changes and current assessment.

The primitive runner also writes `-records.json`, `-values.json`, `-comparisons.json`
and `-checksums.json` reports beside its main output. The checksum checks include
both byte orders and header/page sizes. Set `PUMADB_CHECKSUM_ONLY=1` to run just
that diagnostic with an explicit output filename.

[VFS checks](PumaDB.VfsBench/README.md) measure warm positional reads/writes,
metadata and locking against SQLite's `unix-posix` VFS and write
`benchmarks/results/reanalysis-m2-vfs.json`. The separate unchanged-savepoint
diagnostic writes `benchmarks/results/reanalysis-m3-savepoint.json`; its setup
opens one write transaction and savepoint outside timing, then compares repeated
`PagePager.RollbackTo` with native `sqlite3BtreeSavepoint`. Run it independently
after the native and Release builds:

```sh
DOTNET_TieredCompilation=0 dotnet benchmarks/PumaDB.PagerBench/bin/Release/net10.0/PumaDB.PagerBench.dll --savepoints benchmarks/results/savepoint-local.json
```

Both diagnostics are included in `tools/verify-local.sh benchmark` and record
the actual loaded production assembly SHA256. Use distinct output filenames to
retain before/after measurements; run all timing programs serially.

[Broader pager checks](PumaDB.PagerWorkloads/README.md) cover rotating hot pages, cyclic
cache misses, multi-page batches and growing WALs, including separate transaction-latency
diagnostics and default/conservative native FULL references. The intermediate report before
the additional header-frame/LRU changes is preserved separately.

Core baseline reports use [report.schema.json](report.schema.json). Raw samples, median, dispersion,
operations, native source identity, compiler flags, configuration and machine identity are
recorded. Historical standalone native baseline reports keep their original managed slots `null`; the new paired SQL report is a separate measurement with its own fixtures.
The reference baseline is not a claim of managed SQL performance. Allocations/GC and paired
run order are likewise unmeasured for a standalone native baseline. Low-level managed
page/WAL or codec reports must identify their own workload and cannot be presented as full SQL parity.

Elapsed-time slowdown is `managed_elapsed / native_elapsed`; throughput slowdown is
`native_ops_per_second / managed_ops_per_second`. `1.00x` is parity; `2.00x` is twice as slow.
Keep matched fixtures, transaction boundaries, page/cache/mmap settings, durability,
checkpoint policy and result validation. Future paired runs warm both engines and alternate
order, then report p50/p95 per-transaction latency, allocations/GC and I/O counts separately.
Do not derive transaction p95 from a handful of batch medians.

The local machine is not a controlled performance lab. Shared load, power state, filesystem
cache and storage can move timings. Investigate repeated comparable slowdown regressions
over 10%; no release budget is inferred from one local sample.

## Investigation programs

[Historical performance investigation](../docs/performance/performance-investigation.md) analyzed the
initial slowdown in ownership/cache overhead, WAL work, physical I/O assumptions and codec
code shape. Its recommended priorities have since been integrated into production. The
diagnostic programs retain their own structured report formats; their candidate variants
are separate from the production code. Follow each reproduction guide to distinguish
historical source copies from a measurement of the current workspace, and preserve the
original reports.

- [Cache ownership](PumaDB.CacheInvestigation/README.md): direct lease and scoped-borrow experiments.
- [Storage](PumaDB.StorageInvestigation/README.md): historical or current copied-source WAL/lock variants, allocation phases,
  VFS call counts, and native default/conservative device-capability comparisons.
- [Codecs](PumaDB.CodecInvestigation/README.md): independent encode/decode/pair cases across five widths.

Run investigations separately with other timing jobs idle. They intentionally remain outside
the standard solution: source-copy setup and diagnostic references are explicit prerequisites.

## M4–M7 B-tree and SQL checks

After the Release solution/native helpers are built, run these **serially**, with other
builds/tests/timing jobs idle:

```sh
DOTNET_TieredCompilation=0 dotnet benchmarks/PumaDB.BtreeBench/bin/Release/net10.0/PumaDB.BtreeBench.dll
DOTNET_TieredCompilation=0 dotnet benchmarks/PumaDB.BtreeBench/bin/Release/net10.0/PumaDB.BtreeBench.dll --indexes benchmarks/results/btree-index.json
DOTNET_TieredCompilation=0 dotnet benchmarks/PumaDB.BtreeBench/bin/Release/net10.0/PumaDB.BtreeBench.dll --indexes-owned benchmarks/results/btree-index-owned.json
DOTNET_TieredCompilation=0 dotnet benchmarks/PumaDB.SqlBench/bin/Release/net10.0/PumaDB.SqlBench.dll
DOTNET_TieredCompilation=0 dotnet benchmarks/PumaDB.SqlBench/bin/Release/net10.0/PumaDB.SqlBench.dll --prepare benchmarks/results/prepare-local.json
DOTNET_TieredCompilation=0 dotnet benchmarks/PumaDB.SqlBench/bin/Release/net10.0/PumaDB.SqlBench.dll --execution benchmarks/results/execution-local.json
DOTNET_TieredCompilation=0 dotnet benchmarks/PumaDB.SqlBench/bin/Release/net10.0/PumaDB.SqlBench.dll --dml benchmarks/results/dml-local.json
DOTNET_TieredCompilation=0 dotnet benchmarks/PumaDB.SqlBench/bin/Release/net10.0/PumaDB.SqlBench.dll --maintenance benchmarks/results/maintenance-local.json
```

The reports are `benchmarks/results/m4-btree.json` and `benchmarks/results/m6-sql.json`.

The ordinary B-tree report retains its original caller-buffer native comparisons
and adds separately named native-owned scan/seek controls. `--indexes-owned`
adds the corresponding index diagnostic. These controls allocate/copy/free native
payloads and keep managed work unchanged; changing the denominator is not an
engine optimization. Native allocation and managed GC lifetimes still differ.
Preparation retains the original tail case and adds late-Unicode, quoted-semicolon
and timed full-SQL-access controls. Native SQL ownership covers the consumed prefix;
the full managed SQL diagnostic explicitly includes the unused tail.
They include independent warmups, seven alternating paired repetitions, full raw elapsed
samples, median slowdown, managed allocations/GC, source identity and configuration.
B-tree checks also record untimed managed VFS operation/byte counts. Result verification
and native integrity checks are outside timing. Native operations run in a C batch helper,
so there is no per-row P/Invoke penalty added to the reference.

The current B-tree fixture (`sampled-consumption-full-validation-v2`) consumes rowid,
length and three payload bytes during timing, then validates every row and complete
record outside timing. This avoids attributing C versus C# byte-sum loop code generation
to B-tree performance. Earlier reports used a full byte checksum inside the timed loop
and should not be compared directly with this fixture.

The separate integer-index check copies one native-created database for each engine,
then compares 3,000 random one-field prefix seeks. It retains the native cursor and
caller buffer; managed results own their record arrays. Both copy the complete result
and validate every index record and seek result outside timing. It records allocations,
raw times and actual assembly hashes, and is included in the standard benchmark job.

The preparation diagnostic separates string and preencoded UTF-8 inputs, held-read and
autocommit connections, simple expressions, table lookup, wide projection, many indexes,
and a short statement followed by a long SQL tail. It times prepare/finalize only and
checks complete statement metadata outside timing. The execution diagnostic prepares
once, then measures repeated binding, stepping, typed column reads and reset for
expressions, point lookup and scans, plus parameter metadata lookup. Every execution
profile verifies complete result values and types outside timing. Both record actual
assembly/helper hashes and native slowdown ratios; neither implies planner completeness.
The [sequential reanalysis](../docs/performance/performance-reanalysis.md) preserves before/after
reports for each milestone and records the remaining optimization targets.

The DML supplement measures constrained/generated/indexed inserts, trigger writes,
updates retaining or changing rowids, and foreign-key parent checks. Its explicit write
transaction and prepared statement are established before timing; each statement's
undo and constraint work is included, while final commit is excluded. The maintenance
supplement measures small writes into a large BLOB, nullable ADD COLUMN on two table
sizes, and creation of an index beside existing indexes. DDL preparation is included;
transaction setup, BLOB open/close and commit are excluded symmetrically. Native checks
verify complete contents, secondary-index reads and integrity after managed handoff.
These supplements use NORMAL; the default SQL runner retains separate NORMAL/FULL
batch and individual-commit profiles.

These workloads include commits where indicated and exclude subsequent checkpoint/close
cost. They do not supply transaction p95, SQL scan/join/FTS ratios, or complete-engine parity.
The read workloads intentionally use an explicit read transaction to isolate prepared
lookup/cursor work from repeated snapshot acquisition. See [the report](../docs/performance/performance-m4-m7.md)
for exact results and remaining allocation/balancing costs.

## M15.5–M15.8 supplemental diagnostics

The original 448-case matrix remains the qualification suite. Additional query
diagnostics measure 32/128-row sliding frames on 2,000/20,000-row narrow/wide
inputs, small/spilling query budgets, sparse/dense/empty filters, constant auxdata
and JSON traversal. Maintenance diagnostics compare matching destination page
sizes, separate NORMAL/FULL and macOS fullfsync policies, and report VFS calls and
bytes, WAL size, first Step and completion latency. Fixture creation and output
validation are outside timing.

Build the isolated helper and Release solution before timing. With archived
baseline/current engines available, run serially using a new evidence prefix:

```sh
python3 tools/build-m15-diagnostics.py
python3 tools/run-m15-query-diagnostics.py --current artifacts/performance/CANDIDATE --prefix NEW_PREFIX
python3 tools/report-m15-query-diagnostics.py --prefix NEW_PREFIX
```

The runner copies identical supplemental harnesses into isolated directories and
substitutes only the baseline/current engine assemblies. It preserves two reversed
before/after pairs, source/library hashes and result/endpoint checks. `--only query`
or `--only maintenance` selects a family; `--query-only` is a labelled comma-separated
fixture filter for follow-up investigations. Neither filtering nor supplemental
results replace original qualification controls. Do not rebuild the native helper
or run concurrent builds/tests while timing.

Managed retained heap is sampled with forced GC in a separate untimed pass; it
is a lower bound on peak and is not directly comparable to native allocator
high-water. Native default sorter memory and output journal policy are recorded
comparison limits. See the [implementation report](../docs/performance/performance-m15-query-engine.md).

For the short-merge I/O investigation, `run-m15-foundation-diagnostics.py` accepts
`--only merge-io-diagnostic --sql-harness benchmarks/PumaDB.SqlBench/bin/Release/net10.0`
with the same baseline/current archive arguments and a fresh prefix. It keeps the
original merge fixture/counts and adds managed VFS read/write/sync counts and elapsed
file-call time. The rebuilt harness is identical before/after. Instrumented timings
are separate from the original controls; total less measured file-call time is
not a CPU profile. GC is not forced in this diagnostic.

## M15.9–M15.12 recurring gate and supplemental coverage

The recurring gate retains **131 original scenarios** spanning codecs, values,
VFS/pager, owned B-tree scans, preparation, execution/DML, query/built-in/API,
FTS/RTREE, contentless writes, cold/reduced-detail lookup and merge completion.
It was expanded from the C9 96-case gate after the complete sweep flagged record
encoding, contentless updates, column-detail LIMIT, indexed prefix lookup and
maintenance. It checks two reversed
before/after pairs and flags >10% deterioration in either managed time or slowdown
in both pairs. Use a new prefix for every run; it never overwrites evidence.

```sh
python3 tools/run-m15-gate.py --current artifacts/performance/CANDIDATE --prefix NEW_GATE --fail-regressions
python3 tools/run-m15-gate.py --current artifacts/performance/CANDIDATE --prefix NEW_FULL --full
python3 tools/report-m15-foundations.py --prefix NEW_FULL --title 'M15 extension qualification' --overview performance-m15-extensions.md
```

The full gate retains all **448 original scenarios**. Additional workloads use
identical rebuilt harnesses with the archived baseline/current engines:

```sh
python3 tools/run-m15-query-diagnostics.py --baseline artifacts/performance/m15-extensions-baseline --current artifacts/performance/CANDIDATE --prefix NEW_DIAGNOSTICS --only extensions coverage merge
python3 tools/report-m15-query-diagnostics.py --prefix NEW_DIAGNOSTICS --title 'M15 extension and coverage diagnostics'
```

The extension family adds 52 scenarios: cold LIMIT/complete and repeated limited
compound queries, bounds/OFFSET, native/managed/no-index writer geometry, selective
FTS4 lookup, 20,000-row owned/contentless/external writes (including FTS4
contentless, an external-content insert trigger and legacy FTS5 contentless inserts), and clustered 3-D/skewed
5-D RTREE. Equivalent explicit-range update controls isolate BETWEEN constraint
planning from write-engine work. The repeated limited workloads include their first cold LIMIT query;
the original 49-case lookup family separately retains histories that begin with a
complete scan. FTS/RTREE integrity and row checksums are validated outside timing.

Coverage adds 16 cases: 20,000-row sort/join/window under 1 KiB and 16 MiB managed
budgets, trigger/FK cascades, checkpoint-inclusive SQL in NORMAL/FULL, cold schema
open, 4 MiB incremental BLOB transfer, and eight-reader/one-writer thread workloads.
The 1 KiB spill stress is **asymmetric**: native uses its default policy. The thread
cases measure barriers/scheduling with held read snapshots and 64 writer commits;
they are not cross-process or arbitrary-contention qualification. API cases share
C# orchestration on both engines rather than using the original native C loops.
SQL companion reports are hashed and verified in the same manifest.

For a separate BLOB I/O investigation, add `--coverage-io --only coverage
--query-only blob_read_64k,blob_write_64k_NORMAL,blob_write_64k_FULL`. This captures
VFS call/byte counts on both engines and managed time spent inside file calls;
native file-call duration remains null. Keep the uninstrumented cases. File-call
time includes OS scheduling/cache latency and is not a CPU profile.

Six merge diagnostics separate 1/16-page requests, complete16, optimize and
native-started resume on 6,000-row/eight-batch fixtures. A second complete16
control omits between-step output scans to expose cache/GC perturbation. Per-step requested/produced
pages and bytes, VFS calls, allocation, GC pause and raw latency samples accompany
completion totals. The instrumentation probes are excluded from command time and
included in the separately recorded `WithProbes` duration. Whole-term overshoot
is retained, not hidden by reporting only the first Step.

Memory reports distinguish estimated cache charges, active borrowers, pending/write
views, sampled retained heap, live tracked rented-buffer capacity and the sum of
live budgets' lifetime peaks. That sum is not simultaneous process peak; free
ArrayPool inventory remains unmeasured. Native allocator high-water is a different
scope. Default-runtime experiments use `--runtime default` with a separate prefix;
they are exploratory and never mixed into untiered qualification. NativeAOT is not
qualified by these runs. See [the implementation report](../docs/performance/performance-m15-extensions.md).

Use `--only extensions --extension-warmups 16` for a separately labelled runtime
history diagnostic. Every sample still reopens the database; only the process's
prior warmup operations change. Retain the original two-warmup result and record
this setting in the manifest and each scenario rather than combining medians.

Add `--jit-info --only extensions` to a separate default-runtime run to record
compiled method/IL counts and process/current-thread compilation time around the
timed loop. Reading these counters is outside query timing. They do not measure
time spent executing Tier 0 code, and process compilation can include background
work; retain the uninstrumented result.

For private-memory allocation attribution, use `run-m15-foundation-diagnostics.py`
with `--only contentless-delete-storage --sql-harness
benchmarks/PumaDB.SqlBench/bin/Release/net10.0`. Untimed before/after snapshots
report logical file lengths, contiguous/chunk/native allocation capacities and
active heap WAL-index blocks. Capacity is not physical resident memory. The
`contentless-delete-original`, `contentless-delete-gc` and
`contentless-delete-long` groups retain the original, forced-GC and four-times-longer
conditions separately; these diagnostic conditions never replace qualification.
