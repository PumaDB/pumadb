# M15.5–M15.8 query, transfer, built-in and maintenance work

This pass implements cursor-local aggregate execution, bounded streaming numeric
windows, preformatted generated-column transfer, prepared math operations, JSON
constraint pushdown, auxdata/clientdata improvements and bounded table rebuilds.
It also removes a redundant backup/commit from same-page-size `VACUUM INTO`.
The numerical **<1.2× gates remain open for scenarios that exceed that target**;
implementation and qualification tasks are recorded separately in
[the roadmap](../archive/todo-m0-m17-2026-10-21.md#m155--m6m8-query-pipeline-aggregates-windows-and-planner).

## Measurement and evidence

Measurements use local macOS 26.6.2 arm64, Apple M4 Max, .NET SDK 10.0.401 /
runtime 10.0.12, Release, `DOTNET_TieredCompilation=0`, and pinned SQLite 3.54.0.
Slowdown is **managed median elapsed time / native median elapsed time**. CPU
tests, builds and timing jobs run serially. Ratios describe the named fixtures,
not a production workload average or a cross-platform qualification.

The baseline is commit `4682c3b` (`M15.1-4`), frozen in
`artifacts/performance/m15-query-baseline`, engine SHA-256
`9778b00cfdfda3ead0561e269dbc3694a2d6c3f880da11c6fb4d68e9588d3945`.
The retained C13 engine in `artifacts/performance/m15-query-c13` has SHA-256
`9c700782ae2e9d0507cde8ce72f9421bb8b1b18235734d6bf3978ed940086499`.
Original controls use identical frozen benchmark executables on both engines and
unchanged native libraries. Extra diagnostics use a separate, identical rebuilt
harness on both engines; they do not replace the original fixtures or counts.

The supplemental native helper runs query stepping and result hashing in C,
captures first-row latency and allocator high-water, and counts actual VFS
operations for maintenance. Both engines consume identical native-generated
fixture images. Fixture creation and preparation are outside query timing.
Managed allocation counts thread allocations. Retained heap is an **untimed
forced-GC sample** at the first row and every 1,024 rows, a lower bound on peak.
It is not equivalent to SQLite's allocator high-water. Forced GC is never added
to original qualification timing. Small sorter budgets apply to PumaDB; native
keeps its default sorter policy.

## Complete original-control qualification

The 448-scenario inventory (`docs/performance/performance-m15-query-final-scenarios.md`) retains two reversed before/after pairs and **112 hashed raw reports**.
**153 scenarios are below 1.2× in both pairs, 291 remain above, and four cross the threshold.** The paired baseline has 147 below, 290 above and eleven crossing.
Counts include preparation, ownership and durability diagnostics; they are not production frequency weights. The strict overall goal remains open.
The summary (`benchmarks/results/m15-query-final-summary.json`) and manifest (`benchmarks/results/m15-query-final-manifest.json`) verify supplied checksums, metadata, row counts, operation counts and native/managed plans.

| Original scenario | Before slowdown × | Current slowdown × | Managed elapsed change %, pair 1 / 2 |
| --- | ---: | ---: | ---: |
| General aggregate | 4.60 / 4.42 | 2.09 / 2.07 | -52.7 / -52.6 |
| Correlated aggregate | 4.91 / 4.95 | 2.46 / 2.34 | -50.2 / -52.4 |
| Derived-table aggregate | 5.39 / 5.40 | 2.73 / 2.90 | -49.6 / -47.9 |
| Materialized CTE | 4.12 / 4.29 | 2.15 / 2.23 | -47.3 / -46.6 |
| Ordinary median | 1.25 / 1.21 | 1.25 / 1.22 | -2.0 / 1.5 |
| Table median | 1.54 / 1.56 | 1.45 / 1.40 | -7.2 / -10.3 |
| Filtered covering median | 3.96 / 3.93 | 2.89 / 2.86 | -27.5 / -27.4 |
| Computed median | 3.33 / 3.40 | 2.26 / 2.22 | -33.2 / -33.2 |
| Index-range median | 5.14 / 4.98 | 2.27 / 2.33 | -55.2 / -54.6 |
| Covering count/sum/avg | 3.47 / 3.38 | 1.76 / 1.72 | -51.4 / -51.0 |
| Three percentiles | 0.83 / 0.84 | 0.83 / 0.81 | -1.1 / -0.3 |
| Grouped percentiles | 1.03 / 0.97 | 0.97 / 0.90 | -4.9 / -2.6 |
| Sliding median, frame 32 | 1.68 / 1.70 | 0.67 / 0.65 | -61.1 / -61.2 |
| Sliding percentiles, frame 128 | 2.24 / 2.25 | 0.75 / 0.75 | -67.8 / -67.4 |
| Numeric math | 1.98 / 1.74 | 1.15 / 1.15 | -43.4 / -32.9 |
| Transcendental math | 1.88 / 1.83 | 1.48 / 1.43 | -25.4 / -23.6 |
| Core numeric control | 1.02 / 0.99 | 1.00 / 1.05 | -0.5 / 2.2 |
| Original filtered JSON key | 3.31 / 3.24 | 3.22 / 3.15 | -4.3 / -2.1 |
| Aggregate callback | 2.99 / 3.05 | 2.79 / 2.80 | -7.8 / -8.0 |
| Clientdata | 1.81 / 1.84 | 1.43 / 1.23 | -23.9 / -27.0 |
| Original same-size VACUUM INTO | 3.68 / 3.18 | 2.03 / 2.21 | -43.6 / -40.3 |
| Original indexed generated transfer | 1.35 / 1.48 | 1.44 / 1.50 | -6.4 / 0.0 |
| Resident transfer | 1.51 / 1.33 | 1.39 / 1.44 | -9.0 / -18.4 |
| Narrow transfer | 1.52 / 1.33 | 1.21 / 1.33 | -17.0 / -2.6 |
| No-index transfer | 1.14 / 1.28 | 1.53 / 1.80 | -0.9 / -0.3 |
| Overflow transfer | 1.52 / 1.43 | 1.31 / 1.31 | -7.8 / -4.2 |
| Nonempty transfer | 1.47 / 1.51 | 1.52 / 1.45 | 12.1 / -0.5 |
| 512-byte-page transfer | 1.56 / 1.63 | 1.35 / 1.54 | -5.4 / -5.5 |

All seven original M6 controls remain below target (**0.30–1.15×**), as do the seven sustained M7 DML controls (**1.00–1.16×**).
The original transfer variants do not all meet 1.2×. In particular, no-index managed time is nearly unchanged in this full sweep while the native denominator is faster; that ratio flag remains in the report and is investigated separately.
Ranges and paired values are observed medians, not confidence intervals. C11's earlier 448-case inventory is superseded by C13; it is retained to document the regression investigation.

Intermediate checkpoints retain their own paired measurements. They show why
changes were kept or revised; the final qualification is the current evidence.

| Checkpoint | Change measured | Selected slowdown / effect |
| --- | --- | --- |
| C1 (`benchmarks/results/m15-query-c1-summary.json`) | Fused aggregate loop | Group aggregate 2.17–2.27×; managed time approximately halved |
| C2 (`benchmarks/results/m15-query-c2-summary.json`) | Fixed-layout operands, selected table columns, streaming windows | Sliding median 0.65–0.66×; sliding percentile 0.74–0.76×; time −61% / −68% |
| C3 (`benchmarks/results/m15-query-c3-summary.json`) | Preformatted table transfer and allocation/copy work | Narrow/no-index transfer time −14–18% / −14–16% |
| C4 (`benchmarks/results/m15-query-c4-summary.json`) | Prepared math enum and JSON constraints | Numeric math 1.37–1.38×, time −21–22%; filtered JSON time −4–5% |
| C5 (`benchmarks/results/m15-query-c5-summary.json`) | Bounded table rebuild, auxdata/clientdata | Clientdata 1.21–1.38×, time −24–28% |
| C7 (`benchmarks/results/m15-query-c7-summary.json`) | Encoded index append and one-page-cache lifetime fix | Indexed transfer 1.32–1.40×; allocation/I/O-sensitive variants retained |
| C8 smoke | Direct covering operands and added latency/allocation diagnostics | 2,000-row sliding median allocation 2,016,184 → 182,032 B; constant auxdata 64,112 → 144 B |
| C9 diagnostics (`docs/performance/performance-m15-query-c9-maintenance-diagnostics.md`) | Direct overflow scratch and constant operands | Same-size VACUUM exposed two commits: 6,006,640 managed versus 1,208,844 native written bytes under NORMAL |
| C10 | One-pass VACUUM and short-chain cycle validation | Full tests after metadata/fault fixes; timings included in later candidates |
| C11 (`benchmarks/results/m15-query-qualified-summary.json`) | Direct math opcode experiment, complete 448-case sweep | Numeric math 1.16–1.18×, but core numeric regression reproduced; superseded |
| C12 / C13 follow-up (`benchmarks/results/m15-query-c13-focused-summary.json`) | Page-size lifecycle fix, math register dispatch and explicit adapter call boundary | 95 original controls, two reversed pairs; no repeatable >10% regression flag in C13 |

C3 provenance records a correction to three source hashes: those math files were
edited after building that candidate. The archived binary and corrected hashes
identify the measured implementation. C6's failing cache/fault tests and C8's
incomplete large-fixture diagnostic are retained as failed experiments, not
qualified results.

## Supplemental latency, memory and I/O findings

The [41-case diagnostics](performance-m15-query-diagnostics.md) retain two reversed
pairs, all samples and checksums. They add larger inputs and equivalent output
geometries; their timings are separate from the original qualification matrix.

| Query diagnostic | Before slowdown | Current slowdown | Other measured effect |
| --- | ---: | ---: | --- |
| 2,000-row narrow median, frame 32 | 1.46–1.49× | 0.66–0.67× | First row 0.665–0.702 ms → 0.0015–0.0030 ms; allocation 2,016,184 → 182,032 B |
| 20,000-row narrow median, frame 32 | 3.64–3.69× | 0.65–0.67× | First row about 20 ms → 0.0013–0.0017 ms; allocation 21.85 MB → 1.77 MB |
| 20,000 rows, 1,024-byte payload, median/percentile | 13.35–13.68× | 0.73–0.74× | First row 415–435 ms → 0.015–0.018 ms; allocation about 351 MB → 23.37 MB |
| Dense / sparse filtered median | 3.83–3.94× / 4.11–4.30× | 2.83× / 3.33–3.59× | Time −25–26% / −17–19%; per-execution setup allocation increases about 1.1 KiB |
| Range count/sum/median | 4.24–4.25× | 1.65–1.66× | Time −61%; allocation 28,664 → 12,752 B |
| Correlated sum | 5.23–5.25× | 2.12–2.20× | Time −59%; allocation 362,832 → 126,248 B |
| Constant auxdata callback | 3.46–3.50× | 1.69–1.81× | Time −48–50%; allocation 64,112 → 144 B |
| Sparse JSON key / fullkey | 2.23–2.28× / 4.16× | 1.82–1.98× / 1.99–2.09× | Time −14–20% / −50–52%; broad traversal unchanged within measured variation |

These numbers do not imply every first Step is below 1.2×. For example, the wide
20,000-row window first Step is still 15–18 µs versus native 3–4 µs, even though
completion is faster. For narrow 20,000-row median, sampled retained-heap increase
falls from about 17.45 MB to 0.21 MB; page-cache growth is included. Zero net heap
samples in some cases mean no measured increase, not zero live state. The window's
frame ring and numeric accumulator have independently bounded capacity.

At 16 MiB query memory, supplemental GROUP improves from 3.66–3.78× to 1.56–1.62×,
but DISTINCT, sort, top-N and compound execution remain about 2.05–3.30×. Their
1 KiB forced-spill controls are hundreds of times slower than native's default
in-memory policy, with top-N reaching 1,116–1,252×. **This is a deliberately
asymmetric memory-pressure diagnostic, not an equal-memory SQLite slowdown.**
It exposes repeated private run I/O and serialization as future work without
changing the original sorter budget or hiding the stress results.

Matching-output VACUUM INTO at 4,096 bytes now allocates **447,656 B instead of
8,043,736 B**. NORMAL completion improves 38–43%, FULL without fullfsync 34–37%,
and FULL with fullfsync 25–27%. Ratios remain **2.11–2.14× / 1.88–1.92× /
1.73–1.84×**, respectively. NORMAL managed writes fall from **6,006,640 to
3,611,592 B**, and WAL writes from **2,430,832 to 1,215,432 B**. Native writes
1,208,844 B and no WAL for this operation. NORMAL file sync count remains four
versus native two; FULL falls from six to five versus native three. Fresh-output
initialization, private spill, WAL publication and checkpoint costs still matter.

The 1,024→4,096-byte rebuild allocates **430,808 instead of 9,144,632 B**;
the 4,096→512-byte rebuild allocates **1,708,312 instead of 8,108,456 B**. These
are matching page-size VACUUM endpoints. Same-size backup keeps **88,416 B** of
allocation and identical before/after VFS counts. Its FULL/no-fullfsync timing flag
does not recur in the [whole-maintenance follow-up](performance-m15-query-maintenance-followup.md):
managed time changes +0.8% / +6.5%, with slowdown 1.32× / 1.37×. The original
flag and all follow-up samples remain available.

## M15.5: query execution

SQLite's [`updateAccumulator`](../../vendor/sqlite/source/src/select.c) emits
`OP_AggStep` in the access loop. The previous general managed pipeline moved
rows through access/input/group/result iterators and evaluated arguments through
expression dispatch. [`Database.AggregateScan`](../../src/PumaDB/Api/Database.AggregateScan.cs)
now holds typed bound operands and accumulator states in one cursor loop for
eligible pure aggregates. It supports residual filters, computed arguments,
scalar equality prefixes, ascending/descending bounded covering ranges and
already ordered groups. Ungrouped covering operands address index cells directly;
only the representative bare row needs a logical table layout. Count/sum/avg/total
and percentile state share the pass. Integer remainder and constant-right operands
avoid general conversions and repeated expression-node calls.

The first representative row owns its values. Group results own their aggregate
map, state resets between groups, and cursor bookmarks survive caller mutation.
Progress/interrupt work remains in the scan. DISTINCT, aggregate ORDER BY, custom
callbacks and min/max bare-column selection retain their established paths.
Single-source fixed-layout column binding does not apply to arbitrary joins.

The ordinary percentile accumulator retains
[`percentile.c`](../../vendor/sqlite/source/ext/misc/percentile.c)'s sort/select,
lazy fraction validation and finite-number rules. Table-column scans decode only
the selected column after the representative row, while still validating the
complete record header and payload lengths. ALTER-added defaults, REAL affinity,
NULLs and rowid aliases retain their fallback handling. This does not eliminate
all table/filtered median overhead.

[`Database.WindowStreaming`](../../src/PumaDB/Api/Database.WindowStreaming.cs)
follows [`window.c`](../../vendor/sqlite/source/src/window.c)'s step/inverse/value
ordering for eligible ascending-rowid `ROWS` frames ending at CURRENT ROW.
Bounded numeric and percentile windows retain a ring of frame arguments;
unbounded numeric sums keep constant state. The conservative memory admission
check includes ring and accumulator capacity. Results stream from the first row
and LIMIT can stop consumption. Large text/blob sum inputs retain their numeric
conversion in the ring. Partitions, peer-sensitive frames, EXCLUDE, arbitrary
ordering, custom window callbacks and unbounded percentiles keep the general
budgeted storage path. No callback ownership or ordering contract was weakened.

Derived-table, correlated and CTE aggregates benefit from the same fused inner
execution. The existing flattening/materialization rules in `Database.QueryRewrites`
remain constrained by the equivalents in SQLite `select.c`: outer-join NULL
extension, lateral dependencies, nondeterministic expressions and callback
reentrancy prevent blanket pushdown or reuse. General joins still use the
established access/row pipeline. GROUP/DISTINCT/sort/top-N/compound/recursive
diagnostics exercise both 1 KiB and 16 MiB query budgets. Spill serialization,
owned key copies, comparisons and materialized query boundaries remain explicit
future targets where measured costs persist.

## M15.6: DML and generated-column transfer

Short and sustained DML remain separate controls. SQLite `insert.c`, `update.c`,
`delete.c`, `fkey.c` and `trigger.c` keep statement/savepoint, trigger and constraint
work even when the row mutation is cheap. The existing managed prepared mutation
paths already perform well on sustained workloads. This pass retains their
rollback, foreign-key, conflict, RETURNING and hook behavior.

SQLite's `xferOptimization`, `OP_RowCell` and `sqlite3BtreeTransferRow` pass
preformatted cells to B-tree insertion. The managed
[`BtreeTransfer`](../../src/PumaDB/Storage/BtreeTransfer.cs) copies a validated
local table cell into a proven append slot when rowid and layout permit it.
Encoded index append checks strict key order and the destination page/image proof,
avoiding redundant SQL value decoding. The source header is still validated in
full. Source/destination aliasing, rowid remapping, incompatible geometry,
overflow, gaps/splits, uniqueness and nonempty-target handling keep safe fallbacks.
Callback collations cannot use a borrowed-destination shortcut.

Source bytes are copied to bounded pooled scratch before destination writes can
evict their page, including a one-page cache. Overflow reads fill scratch directly;
short chain validation uses stack storage and grows to a set for longer chains.
Page allocation avoids copying page 1 unless its freelist changes. Overflow pages
are patched into already zeroed private pages instead of allocating another full
page image. Existing undo/cache budgets, immutable snapshots and rollback remain.

## M15.7: math, JSON and configuration

SQLite's `math1Func`/`math2Func` resolve the implementation through prepared
function metadata. Managed math now resolves an operation once, and nonconstant
numeric calls in [`ProjectionProgram`](../../src/PumaDB/Vm/ProjectionProgram.cs)
read their existing operand registers directly within function dispatch. The instruction remains 16 bytes;
per-row argument copies and name dispatch disappear. Constant caching, function
replacement, numeric TEXT versus BLOB, NULL/domain errors and SQLite's two-argument
log behavior remain. A differential signed-zero test also found and corrected
literal unary-minus handling to match SQLite `expr.c`/`codeReal`.

JSON virtual cursors push usable BINARY key/fullkey equalities into traversal.
Plain UTF-8 labels compare without constructing a SQL text value for each rejected
key. Escaped labels use the decoder. Fullkey filtering avoids materializing
rejected SQL rows while preserving native rowid/parent numbering, duplicate keys,
root handling and malformed-input evaluation. IN, unusable and non-BINARY
constraints retain general rechecks. Tests cover all four JSON/JSONB table modules,
joins, nested use, sparse/broad traversals and mutation.

The source comparison also limits the optimization: SQLite's
[`jsonReturnStringAsBlob`](../../vendor/sqlite/source/src/json.c) builds text and
parses it for JSONB construction. Replacing the managed constructor solely on the
assumption that native directly emits binary would be unsupported. JSON/JSONB
subtype and owned-byte boundaries remain intact. Shared preparation costs are
reported independently; JSON execution work does not close M15.4's prepare gap.

## M15.8: public API and maintenance

SQLite's `OP_Function`/`sqlite3VdbeDeleteAuxData` retain constant argument auxdata.
Managed function contexts now track only changing argument slots for per-call
cleanup instead of snapshotting all dictionary keys on every row. Constant and
parameter auxdata keep their execution lifetime; reset/final cleanup and
destructors retain the general path. Clientdata replacement without a destructor
uses one dictionary lookup. Paths with destructors remove before invoking user
code and hold no dictionary reference across reentrancy. Scalar/aggregate/window
callbacks still return owned values; their larger general dispatch costs remain.

For maintenance, [`BtreeBulkTransfer`](../../src/PumaDB/Storage/BtreeBulkTransfer.cs)
builds a fresh rowid table in source order using one leaf buffer and descriptors
for one interior page per level. Descriptor tuples can occupy more bytes than their
encoded page; this is bounded tree-level storage, not a literal one-page RAM bound.
It handles overflow, auto-vacuum pointer maps and
deep 512-byte trees without a list of every record. **Index and WITHOUT ROWID
rebuilds still use the materialized builder.** Same-size online backup keeps its
page-copy path. Cross-page-size backup stages pages and rebuilds at completion;
the final Step still includes conversion work and is not a bounded-CPU promise.

An I/O diagnostic exposed a double publication in same-size `VACUUM INTO`: a
complete backup commit preceded a second rebuild commit. SQLite `vacuum.c`
constructs the new image once. PumaDB now rebuilds and commits once for every
destination page size, and sets the output schema cookie to source + 1 as native
does. The source remains unchanged. Fault tests verify an empty or complete
output and source preservation at write/sync/truncate/directory-sync boundaries.

Original resize-backup controls remain labelled: native backup can adopt the
source size while PumaDB preserves the requested destination geometry. Additional
controls compare **matching VACUUM INTO page sizes** and same-size backup, with
first Step, total time, allocation, VFS I/O, WAL bytes and NORMAL/FULL modes kept
separate. FULL with `fullfsync` off/on is also separate. Native VACUUM output and
PumaDB WAL publication have different journal policies; equivalent output page
size does not imply identical durability work. Journal modes remain outside the
managed product scope.

## Validation

The retained engine passes **3,499 engine tests and 13,611 parity tests**, with
**188 unchanged parity skips and zero failures**. The Release solution build has
zero warnings/errors. The tested assembly is the measured C13 assembly. There
are 28 additional engine test cases relative to the M15.1–M15.4 checkpoint.

New coverage includes ascending/descending aggregate ranges with one-page caches,
NULL/mixed/REAL/overflow inputs, filters, parameters, group ownership, reset,
errors and interrupt; bounded window first-row behavior and small-budget fallback;
math replacement/signed zero; JSON constraint semantics; deep 512/4,096/65,536-byte
rebuilds, auto-vacuum maps, generated/index/WITHOUT ROWID content, cancellation,
native-readable images and NORMAL/FULL backup/VACUUM fault histories.

The tests caught an index-transfer borrow lifetime defect: reading the encoding
header could evict a leaf in a one-page cache. Encoding is now resolved before
borrowing that leaf. A native metadata test uses a file-backed source because
SQLite cannot resize its in-memory database. Initial large diagnostic construction
exhausted the memory VFS private undo file; diagnostics now deserialize identical
native images outside timing. Failed experiment manifests/logs remain retained,
and are not used as completed qualification evidence.

A final lifecycle test found that rolled-back CREATE/overflow allocations could
retain an old-size zero buffer before `PRAGMA page_size` resized the empty pager.
The buffer now checks its geometry. Both 512-byte and 65,536-byte reproductions
fail on C11 and pass after the correction, including native-readable output.

The C11 math-dispatch experiment is superseded. A two-pair C10/C11
bisect (`benchmarks/results/m15-query-math-bisect-summary.json`) reproduced
an unrelated core numeric regression of **18.8% / 28.1%**. Moving direct-register
math into function dispatch alone (C12) did not fix it. JIT disassembly showed
the new span-to-register adapter inlined into the constant branch of shared scalar
dispatch, growing its stack frame from 256 to 288 bytes and code from 1,068 to
1,164 bytes. C13 prevents that inlining while keeping prepared math register
access. This restores the smaller shared frame and removes the repeatable flag
in the 95-case follow-up. No forced GC, changed fixture or target waiver is used.

## Final regression investigations

The original gate flags more than 10% deterioration in **managed elapsed time or
native slowdown in both pairs**. All original flags remain in the full inventory;
subsequent measurements supplement that evidence rather than replacing it.

| Flag in the complete 448-case sweep | Follow-up and assessment |
| --- | --- |
| FTS5 memory insert commits: time +45.2% / +19.0% | The complete maintenance family preserves allocation history. Time changes −1.3% / −24.1% in the follow-up. GC pause was about 7.4 ms versus baseline 3.5 ms in one full-sweep pair; the same baseline binary previously measured about 7.1 ms. GC timing contributes, without proving every fluctuation has the same cause. |
| FTS5 multisegment cold LIMIT: slowdown +11.4% / +10.7% | Whole lookup-family follow-up changes managed time −4.6% / +12.3%; no repeated two-pair flag. |
| FTS5 default NORMAL inserts: time +22.0% / +21.8% | Whole merge-family follow-up changes +0.1% / −1.9%; no repeated flag. |
| No-index generated transfer: slowdown +34.0% / +40.6% | Managed time was −0.9% / −0.3% in the original sweep, so the flag came from the native denominator. Whole maintenance-family follow-up changes time −1.6% / −13.4%, with slowdown 1.58× / 1.26×; no repeated flag. |

The 84-case whole-family follow-up (`benchmarks/results/m15-query-regression-followup-summary.json`)
clears those four flags but introduces two short-sample flags: rare MATCH and
`detail=column` merge. The original-count focused follow-up (`benchmarks/results/m15-query-short-followup-summary.json`)
does not repeat the rare-query flag. It does repeat higher managed merge time,
so the merge received an additional instrumented investigation rather than a waiver.

The merge I/O diagnostic (`benchmarks/results/m15-query-merge-io-summary.json`)
uses identical rebuilt harnesses on both frozen engines, the original fixture and
one-page merge requests, without forced GC. Each engine retains its original work;
the extra managed VFS wrapper records counts and elapsed file-call time. Both managed
versions perform **36 reads / 83,520 B, 26 writes / 103,032 B, and one sync**.
WAL length, index bytes and remaining segments are also identical. Allocation falls
**350,760 → 313,680 B**. There is no added page reread from overflow patching in
this fixture.

For `detail=column`, baseline total medians are **1.063 / 2.286 ms**, versus current
**1.498 / 1.017 ms**. Measured file-call medians are **0.456 / 1.695 ms**, versus
**0.838 / 0.424 ms**. Median per-sample total less measured I/O is **0.632 / 0.595 ms**
before and **0.621 / 0.593 ms** after. This supports file I/O latency variation as
the cause of the large total-time swings; no repeatable flag remains in this
diagnostic. These subtractions are not a CPU profile: they include scheduling,
locks, mapping and other uninstrumented work, and instrumentation adds overhead.
The uninstrumented short-merge flags remain visible, so this is evidence against
a repeatable implementation regression, not proof of zero timing variance.

The 12-case supplemental maintenance follow-up (`benchmarks/results/m15-query-maintenance-followup-summary.json`)
also has no two-pair flag. It retains NORMAL, FULL and FULL/fullfsync and confirms
the original supplemental backup flag is not repeatable. No production change was
made to chase these remaining timing fluctuations.

## Reproducing and locating evidence

The evidence index (`benchmarks/results/m15-query-evidence.json`) seals baseline/current
provenance, current production source hashes, build/test logs, TRX results, original
and supplemental reports, failed experiments, JIT diagnostics and documentation.
All production execution remains managed; native helpers are measurement oracles.

```sh
# Use new output prefixes: runners refuse to overwrite retained evidence.
python3 tools/run-m15-foundations.py --baseline artifacts/performance/m15-query-baseline --current artifacts/performance/m15-query-c13 --prefix NEW_ORIGINAL_PREFIX
python3 tools/report-m15-foundations.py --prefix NEW_ORIGINAL_PREFIX --title 'M15.5–M15.8 performance scenario inventory' --overview performance-m15-query-engine.md
python3 tools/run-m15-query-diagnostics.py --current artifacts/performance/m15-query-c13 --prefix NEW_DIAGNOSTIC_PREFIX
python3 tools/report-m15-query-diagnostics.py --prefix NEW_DIAGNOSTIC_PREFIX
```

The first runner covers all 23 families by default; `--only` selects a subset.
The final manifest retains the explicit full selection used for this sweep.
The supplemental runner copies the currently built
SQL harness and swaps only the frozen engine; its manifest records that harness
revision. To reproduce the I/O investigation, use `run-m15-foundation-diagnostics.py`
with both archive paths, `--sql-harness benchmarks/PumaDB.SqlBench/bin/Release/net10.0`,
`--only merge-io-diagnostic` and a new prefix. Run builds/tests/benchmarks serially;
see [the benchmark guide](../../benchmarks/README.md#m155m158-supplemental-diagnostics)
for the helper build and memory/I/O interpretation.

## Remaining optimization work

The source comparisons and measurements identify these next targets. Numerical
gates remain separate from completed implementations and tests; no common-path
exception is silently granted because another workload is faster than SQLite.

| Area | Remaining cost and next experiment | Required controls |
| --- | --- | --- |
| Filtered/computed/range aggregates | Full selected-record validation/decode, virtual bound operand calls, per-row comparisons and accumulator dispatch remain. Prepare physical covering operands once per plan where execution isolation permits, and investigate fused validated filter/argument evaluation. | Empty/dense/sparse, ASC/DESC, REAL affinity, malformed unselected fields, interleaved groups and callback fallbacks |
| Ordinary/table median | Selected-column decode and cursor ownership still exceed the native `OP_Column` loop. Measure these separately from percentile partition selection before changing its algorithm. | Ordinary, NULL-heavy, duplicate, multi-percentile and already-fast grouped controls |
| General joins, sorts and compounds | Logical row/iterator transitions and materialized boundaries remain. Sort runs retain owned arrays and serialize keys/values separately; small budgets magnify file opens, length/read calls and multi-pass merge work. | Native plans, outer NULL extension, nondeterminism, stable ordering, subtype/collation, bounded memory and fault cleanup |
| Window fallback and first Step | General callback, peer/exclusion and multi-partition windows still materialize; wide first-row latency remains above native despite faster completion. | Callback inverse/value/final order, RANGE/GROUPS/EXCLUDE, low budgets, cancellation and retained results |
| Generated transfer | Splits/overflow, private spill and encoded-key comparison still cost time; gains vary with resident/nonempty/small-page geometry. | All seven original variants, undo/cache budgets, native-readable indexes, rowid remapping and rollback |
| JSON and math | Plain filtered labels improve; general path construction, JSON SQL-row publication and subtype-preserving copies remain. Transcendental conversion/dispatch still exceeds target. | All prepare/execute phases, broad traversal, duplicate/malformed paths, signed zero and replaced functions |
| Public callbacks | General context entry/exit, argument evaluation and owned result conversion remain; auxdata savings alone do not close aggregate/window/collation gaps. | Nested statements, function invalidation, destructors, full scans and multiple callback windows |
| Maintenance | Rowid-table rebuild memory is bounded, but index/WITHOUT ROWID rebuild lists remain. Private staging, WAL and checkpoint writes dominate some file cases; final backup conversion still has unbounded Step CPU latency. | Matched output geometry, original adoption-policy controls, NORMAL/FULL/fullfsync, snapshot/retry/cancellation and all I/O faults |

The 1 KiB sorter diagnostics and FULL/fullfsync cases are retained as explicitly
labelled stress/durability cases. They are not substitutes for the common controls
or evidence that those controls meet the target. Portability work remains scoped
to later milestones; this pass qualifies local macOS only.
