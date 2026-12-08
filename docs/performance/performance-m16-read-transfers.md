# M16.0–M16.5 implementation and measurements

This report follows the [alternative source review](performance-m16-alternative-review.md)
and [M16 tasks](../archive/todo-m0-m17-2026-10-21.md#m16--transfer-verified-ideas-from-the-alternative-engine).
Implementation checkpoints below use local macOS arm64 and the pinned SQLite
3.54.0 oracle. An implemented shortcut does not close an unmet <1.2× numerical gate.
The [final C14 completion report](performance-m16-completion.md) contains the current
448-scenario counts, final supplemental populations and regression dispositions.
This implementation log preserves earlier checkpoints independently.

## Reproducible controls

The initial engine is the retained C6 build, SHA-256
`f4ecadb4dd79bbc55b4272766133a24214e6df44e7176fadd1ade829c6eb77d1`.
`artifacts/performance/m16-baseline/provenance.json` freezes source, native,
all original harness binaries, SDK/runtime and compile-option metadata before edits.
The existing C6 archive and historical receipts remain intact.

[M16Fixtures](../../benchmarks/Fixtures/M16Fixtures.cs) maintains the review's read
probes and neighboring controls; [run-m16.py](../../tools/run-m16.py) copies the
same harness around frozen engines and reverses baseline/candidate launch order.
Every result records engine/harness/native hashes, SQL, sizes, memory budget,
typed result hashes, allocations, cold execution, prepared full execution,
first-row latency and separate fresh prepare/finalize timing. Early reset is
checked outside timing. Native row loops/hashing run in C. New cases are separate
from the original 448, and in-memory write probes do not replace WAL/NORMAL/FULL
controls. Instrumented work totals are also separate from clean elapsed timings.
The performance checksum sums typed row hashes and verifies row counts; ordering
and stable ties are checked by the native differential tests. Native cold-query
memory is the SQLite library's high-water mark including already-live allocations,
not a statement-only peak or a directly comparable managed heap measurement. Early
receipts called this field `nativeStatementPeakBytes`; final receipts correct the
name to `nativeMemoryHighWaterBytes`. Untimed statement counters retain sort,
automatic-build and encoded spill bytes across the recorded execution history.

Initial 30-case controls were run under both ordinary tiering and untiered
execution; see untiered manifest (`benchmarks/results/m16-initial-untiered-manifest.json`)
and default-runtime manifest (`benchmarks/results/m16-initial-default-manifest.json`).
Each measurement uses three warmup batches and seven alternating measured batches;
cold execution is a separate single observation, not a repeated cold-start claim.

Source/test provenance: the supplied alternative's `ColumnDependencies`, M28 read,
constraint and boundary tests inform the dependency model and SQL cases. New code
uses current PumaDB representations and the native `insert.c`, `select.c`,
`where.c` and `btree.c` algorithms. No provider or files under `tmp/` are needed
to build or run the maintained fixtures. The supplied snapshot contains no
LICENSE/NOTICE file; no alternative engine files were copied wholesale. Source
comments and this report identify the adapted mechanisms and SQL test ideas.

Measurement corrections are retained, rather than overwriting their receipts:

- `m16-c1` and early `m16-c2*` runs use the original single-call timer. At 100k rows,
  very short native extrema rounded to zero and the scaling run failed JSON emission.
  `tools/native/m16-diagnostics.c` now uses integer raw-nanosecond deltas for complete
  batches, with reset included on both engines. First-row timing stays separate.
- `m16-c2-v2` exposed a configuration problem: `Deserialize` replaces the pager and
  does not carry `Storage.CachePages` into that replacement. A 128-page managed cache
  was being compared with 512 native pages. The harness now sets and verifies the
  live `cache_size=-2048` pragma. `m16-c2-matched` is the corrected comparison; the
  earlier apparent 150× COUNT result is not an acceptance result. The production
  Deserialize option-transfer issue is recorded as follow-up work.
- The first 2 KiB-wide scaling attempt exceeded Deserialize's default image-size
  limit before completing. The fixture now supplies the known generated image length
  explicitly; no production memory limit was increased. `m16-wide` retains both
  completed pairs. Failed logs remain under `artifacts/performance/`.
- The first instrumented CHECK profile exposed a harness limit error: using exactly
  the image length also capped the private WAL file and eventually returned `FULL`.
  Final fixtures preserve the API's 64 MiB per-file allowance, increasing it only
  when the serialized image itself is larger, and record the effective limit.
  The failed `m16-work` log and its seven completed read profiles remain separate.
- Final M16 runners copy the native helper into each frozen harness directory and
  record its hash. Existing M15 native helpers and original 448 harnesses are unchanged.

## C1 — CHECK dependencies

Schema-owned ordinal sets include generated-column closure and distinguish real
columns that shadow rowid names. Statements bind syntactic assignment masks once.
Unrelated checks are skipped, while `SET a=a` remains affected. Pure supported
checks can now use the prepared UPDATE registers; callbacks and unsupported
expressions retain the general evaluator. Both paths observe runtime CHECK pragmas.
UPSERT/cascade updates use the same dependency semantics.

The 73 focused tests passed, including the 27 maintained read cases, CHECK
regressions and existing prepared-write controls. One build attempt hit sandbox
IPC restrictions; the local test run used the required IPC access. A fixture
namespace collision was corrected before the passing run.

| 1,000-row in-memory prepared workload | Before/native pairs | C1/native pairs | Managed elapsed change |
| --- | --- | --- | --- |
| Unaffected CHECK column update | 6.381× / 6.690× | 5.430× / 5.465× | −19.0% / −18.3% |
| Affected CHECK column update | 6.081× / 6.370× | 5.145× / 4.938× | −19.4% / −18.6% |
| No-CHECK update control | 4.491× / 4.504× | 4.709× / 4.509× | +0.3% / +0.1% |

See the paired C1 manifest (`benchmarks/results/m16-c1-manifest.json`) and
source checkpoint (`benchmarks/results/m16-c1-source.json`). Aggregate, top-K,
indexed join and recursive controls moved between −2.4% and +2.2% managed time.
The very short composite lookup moved +19.2%/−7.2% in elapsed time while native
ratios moved in opposite directions; retain it for broader qualification rather
than classifying a single noisy pair as a regression. No repeated >10% control
regression was observed in this checkpoint. Numerical CHECK targets remain open.

The 16-CHECK WAL fixture exposed a preparation regression missed by the single-CHECK
probe. Ordinary NORMAL updates initially became 43–54% slower and allocated about
44 KiB per operation, because all sixteen expressions were compiled on every prepare.
The retained fix binds only affected checks, caches pure immutable instruction
templates in the schema and clones private registers. Application collations and
unsupported expressions use the general evaluator. Tests cover simultaneous prepared
statements, registration changes and schema reprepare.

The [corrected WAL pairs](performance-m16-wal-fixed.md) improve ordinary NORMAL
unaffected updates 18–20%, affected updates 7–10%, and prepared CHECK updates 25–31%.
The NORMAL ratios are 1.61/1.71× ordinary unaffected, 1.52/1.53× ordinary affected,
1.39/1.45× prepared unaffected and 1.51/1.52× prepared affected. FULL remains separately
reported, with no repeated >10% time/ratio flag in that checkpoint. Prepared execution
allocation falls from 3,605 to 61 B/op; ordinary unaffected falls from 6,957 to 5,325.
Ordinary affected still allocates 14,685 B/op, versus 6,957 before, because it owns
sixteen execution frames. Reduced preparation time does not erase that allocation
tradeoff; sharing a bounded register layout is future work.

## C2 — Structural COUNT and ordered extrema

[BtreeCount](../../src/PumaDB/Storage/BtreeCount.cs) follows `sqlite3BtreeCount` in
[btree.c](../../vendor/sqlite/source/src/btree.c): validated page totals, index interior
entries included, table separators and overflow pages excluded. The walk has bounded
depth, page/cycle checks and a cancellation tick per visited page. It uses the pager's
current read snapshot and preserves the general aggregation path when eligibility fails.

[AggregateShortcuts](../../src/PumaDB/Api/Database.AggregateShortcuts.cs) follows
`isSimpleCount`/MIN-MAX planning in [select.c](../../vendor/sqlite/source/src/select.c)
and [where.c](../../vendor/sqlite/source/src/where.c). It uses the chosen access descriptor,
including equality prefixes, ranges, direction, residuals and index collations. The
first non-NULL qualifying value is owned before returning. Bare columns, multiple
aggregates, FILTER, window/group cases and overridden functions retain general evaluation.
The existing scalar-subquery memoization is reused. A new registration test also fixed
an inherited bug: a custom zero-argument `count(*)` now receives zero arguments instead
of attempting to evaluate `*` as a column.

The first prototype repeated planning and increased preparation 23–61%. Folding the
extremum choice into the original candidate pass and skipping unused aggregate bindings
removed that duplicate work. Corrected matched-cache measurements are:

| Checkpoint workload | 1k rows × | 10k rows × | 100k rows × |
| --- | ---: | ---: | ---: |
| COUNT(*) | 2.770 / 2.954 | 2.005 / 2.049 | 0.963 / 1.064 |
| WITHOUT ROWID COUNT(*) | 2.759 / 2.450 | 1.948 / 1.903 | 1.395 / 1.356 |
| Indexed MAX | 3.890 / 4.423 | 3.907 / 4.387 | 3.800 / 3.697 |
| Bounded MIN | 3.559 / 3.408 | 3.166 / 3.819 | 3.314 / 3.767 |
| Equality-prefix MAX | 3.635 / 4.152 | 3.460 / 3.906 | 3.520 / 3.840 |
| Residual MAX | 2.932 / 3.091 | 2.176 / 2.257 | 2.399 / 2.473 |

These raw pairs (`benchmarks/results/m16-c2-matched-manifest.json`) eliminate
full-record aggregation: COUNT allocates 1,032 B/op independent of row count in these
fixtures. Small-query startup and cursor ownership remain above target. Tests cover
512/4096-byte pages, one-page caches, interior/overflow records, empty inputs, deletion,
savepoint rollback, corruption/cancellation, mixed values, NULLs, range precision,
custom collations/aggregate replacement and schema/statistics changes.

## C3 — Order, uniqueness and duplicate-prefix proofs

[QueryProperties](../../src/PumaDB/Api/Database.QueryProperties.cs) stores selected-plan
order prefix/direction, grouping contiguity and DISTINCT strategy. The implementation
adapts the alternative's `ReadProofs`/`PhysicalPlanProperties` through current bindings
and SQLite's `codeDistinct`, `nOBSat` and duplicate-prefix seek behavior. Nullable UNIQUE
columns, changed collations, expression projections and join fanout require conservative
fallbacks. EXPLAIN now identifies partial sorting and structural aggregate shortcuts,
and no longer claims a DISTINCT temporary tree when none is used.

Pure partial-order queries use [BlockSorting](../../src/PumaDB/Api/Database.BlockSorting.cs)
and the existing stable `RecordSorter`. One owned equal-prefix key and one lookahead
frame survive a block boundary; that lookahead is charged before results escape.
LIMIT/OFFSET is applied across blocks, and disposal releases spill files and projection
frames. Callback/custom-comparer cases keep the general path. Duplicate-prefix seeks
require exact ordered columns, no residual/index predicate, and statistics estimating
at least sixteen duplicates; sparse prefixes retain `Next` to avoid repeated root descents.

The C3 pairs reduce 1k partial-sort time 88%, offset sorting 67%, and ordered DISTINCT
94%; at 10k the reductions are 89%, 85% and 99.3%. First-block work is 101 entries
instead of 1,000 for the LIMIT-3 probe; duplicate-prefix DISTINCT visits three output
entries rather than 201. An ordered rowid query now costs its natural order correctly,
avoiding a covering-index scan plus sort. Tests cover nullable/composite uniqueness,
direction/NULL placement, residuals, joins, custom collations, stable ties, spill,
early reset, cancellation and subsequent mutation.

Proof construction adds preparation work. The wide checkpoint retains repeated
17–34% partial-sort and 40–44% ordered-DISTINCT prepare flags despite large execution
gains. These are explicit preparation tradeoffs and future optimization targets,
not erased by the faster row loop.

## C4 — Partial-index implication and UNION ALL pushdown

The proof rules follow `sqlite3ExprImpliesExpr`/`exprImpliesNotNull` in
[expr.c](../../vendor/sqlite/source/src/expr.c). Ordinary column comparisons imply
non-NULL; `IS` does not. A qualifying OR arm can establish a partial-index predicate.
Origin and collation checks remain conservative, and all unproved residuals remain.
Equality propagation now keys columns by resolved ordinals, avoiding Unicode case
folding that could conflate distinct SQLite identifiers.

[UnionPushdown](../../src/PumaDB/Api/Database.UnionPushdown.cs) duplicates safe
direct-column predicates into compatible UNION ALL arms and replaces unneeded private
projection slots with NULL. Original outer names/affinities and the residual are retained.
It applies to derived sources, views and eligible nonmaterialized CTE uses. Width,
per-arm affinity/collation, MATERIALIZED, LIMIT/OFFSET, grouping/window, outer-join,
callback and error boundaries remain fences. Tiny literal recursive products keep
their existing execution shape.

At 1k rows, partial NOT NULL index access falls from roughly 243–253× to 4.73–4.79×,
and the two-leg wrapper from 1,050–1,132× to 8.72–8.83×. At 10k those paths improve
99.8–99.9%, at about 4.80× and 8.36–8.54×. The wrapper now seeks in both arms instead
of materializing all rows. Its prepare time increases 37–54%, retained as a separate
proof/rewrite cost. Composite/range/BETWEEN/clustered/IN/derived controls remain in the
paired manifest (`benchmarks/results/m16-c4-manifest.json`).

Boundary tests include large INTEGER/REAL comparisons and parameter reuse, BLOB patterns,
non-ASCII names, malformed unequal-width compounds, retained BLOB values, scalar
callbacks, view/CTE fences and index/schema/ANALYZE changes. One initial LIMIT test had
no ORDER BY and compared different valid index orders; it was corrected to specify a
deterministic order before testing the OFFSET fence.

## C5 — Join planning and compact automatic indexes

The alternative's `RelationalJoinPlanner`/`BoundIndexJoins` and SQLite's `wherePathSolver`
motivated reuse within the current bounded N-best search. Metadata row parts are reused;
ordinary candidates are cached by available source set and target, capped at 2,048.
Only retained alternatives allocate an order vector. Virtual-table planning and explicit
CROSS/outer-join barriers remain intact, and the current 64-source limit is preserved.

Automatic-index build cost is paid once and probe/fanout cost uses table estimates and
equality-key count. A singleton outer input does not justify the build. Keys, affinities,
required payload ordinals and probe expressions bind once. Builds decode only demanded
columns; pure joins restore compact payloads into execution-private frames. General
callbacks and WITHOUT ROWID retain safe ownership/identity fallbacks. Existing bounded
ephemeral spill and exact comparisons remain authoritative.

The narrow pairs (`docs/performance/performance-m16-c5.md`) improve automatic/left/miss joins 34–43%,
at 0.91–1.17×, and four-table execution 41–49%, at 0.77–1.07×. Four-table preparation
improves 22–25%. The singleton LIMIT probe avoids a complete automatic build, but its
remaining startup is still about 5–6× native. The [wide pairs](performance-m16-wide.md)
improve 10k joins 96%, at 1.05–1.12×: removing unused 2 KiB payloads avoids the old
spill. Smaller wide joins remain 1.40–1.67×. Tests cover more than eight sources,
reordered/forced/CROSS/LEFT/RIGHT/FULL joins, composite keys, NULL/IS, custom comparers,
statistics/parameter changes, tiny budgets, nested callbacks and cancellation.

The Bloom experiment (`benchmarks/results/m16-bloom-experiment.json`) uses the
same exact lookup with a charged 8 KiB filter and 1 MiB total budget. Small resident
workloads become 6–25% slower including build; a 10,000-probe, 90%-miss workload
improves 38% resident and 51% spilled, with 130 false positives among 9,000 misses.
Forty/300 spilled probes gain only about 1–4% overall. No Bloom branch is enabled in
production. An adaptive long-run miss filter remains a targeted follow-up, with exact
comparison and build-memory cost required in any future implementation.

## C7–C12 — Integration regressions and preparation cost

The first complete sweep, C6 integration (`docs/performance/performance-m16-completion-scenarios.md`),
retains all 448 original cases. It exposed four 24-index preparation flags, top-100
preparation and unordered DISTINCT preparation. The latter allocated an unnecessary
1,152 B/prepare for proof objects and result-collation metadata despite having no
eligible optimized path. The 24-index case also repeated origin checks for every
candidate. C7 moves locality checks to the expression boundary, reuses window
analysis and omits negative-proof owners/arrays. Selected DISTINCT collations bind
directly against existing metadata.

C8 moves uncommon automatic-index/extremum/distinct-seek state off every candidate's
common layout. Group contiguity now uses the same order walker without constructing
temporary `OrderTerm` objects, and ordered aggregate execution no longer constructs
an unused grouping sorter description. The 82-case recheck (`docs/performance/performance-m16-c8-controls-scenarios.md`)
has no repeated preparation flag: aggregate preparation moves +2.4/+2.8%, and the
24-index string allocation increase falls from 864 to 464 B/prepare. Unordered
DISTINCT's increase falls to 200 B/prepare. These residual costs remain visible.

The recheck also confirmed approximately 10% extra window-rank execution time. Its
plan had changed from a covering index to a table scan because the new rowid-order
cost preference considered the final ORDER BY before window partitioning. SQLite's
[window rewrite](../../vendor/sqlite/source/src/window.c) keeps partition input order
and final output order separate. C9 excludes window queries from this new preference;
the full candidate and its window control are remeasured before qualification.

C10 removes capturing delegates from negative DISTINCT proofs and a redundant
ordinary-join iterator. Unordered DISTINCT's extra allocation is now 40 B/prepare,
versus 1,152 at the first integration; the 24-index increase is 296 B/prepare.
The window plan is restored. The C10 controls (`docs/performance/performance-m16-c10-controls-scenarios.md`)
still expose a 13–14% warm FTS aggregation regression, so reduced allocation alone
was not accepted as success.

An isolated ablation (`benchmarks/results/m16-aggregate-ablation-manifest.json`)
restores the entire pre-M16 aggregate implementation while retaining other C10 code.
It does not remove the FTS regression: the smaller warm case remains 22–24% slower,
and the larger one about 13% slower in that experiment. This rejects blaming the
aggregate shortcut or grouping proof alone; the ablation is not a production build.

C11 returns virtual and derived source iterators directly instead of forwarding every
row through the expanded physical-cursor state machine. The 191 controls (`docs/performance/performance-m16-c11-controls-scenarios.md`)
then improve warm FTS aggregation 25% and large warm aggregation 20–24%, with native
ratios 2.53–2.59×. JSON-tree execution improves 10% in both pairs, at 1.84–1.88×.
These are execution gains, not <1.2× qualification. The remaining short expression-index
and rare-small native-ratio flags stay in the inventory for full-run/follow-up checks.

Join build/probe costing also uses proved early demand for pure ordinary unordered
literal LIMIT/OFFSET at the final loop. Ordering, DISTINCT, aggregates, unknown limits,
virtual/derived sources and observable expressions keep conservative costs. Tests
verify that shallow demand avoids a complete automatic build, deep offsets retain it,
and output fences still build as needed. C12 adds the conservative source fence to
the tested C11 implementation; the following C12 checkpoint uses that exact binary.
The final completion report qualifies the later corrected C14 engine separately.

## C13–C14 — Resident iteration and skip-scan cost

C12's expanded physical iterator contributed to resident top-K cost. The
physical-access ablation (`benchmarks/results/m16-access-ablation-source.json`)
retains C12 planning/source dispatch but substitutes the old iterator for general
controls only. It improves 1k top-K 7–9%; the 10k pairs vary, and the entire
[20-case diagnostic](performance-m16-access-ablation-untiered.md) remains separate.
C13 dispatches reverse-table iteration and aggregate/block-sort query shapes
outside the common iterator. LIMIT/callback evaluation stays deferred until
execution. The [prototype pairs](performance-m16-iterator-prototype-untiered.md)
remove the repeated top-K flag, with 10k time +2.0/−2.0% versus C6.

Full tests rejected the first C13 build: the extracted reverse iterator fetched
the database encoding after borrowing a record, allowing a one-page cache to
evict that record. Caching encoding before borrowing restores the previous
ownership order. The failed checkpoint (`benchmarks/results/m16-c13-initial-validation.json`)
and failed TRX are retained; corrected C13b passes 3,671 engine and 13,611 parity
tests. Added tests cover mixed rowid bounds, retained BLOBs, early reset, deferred
LIMIT callbacks and interruption. Prototype timing does not qualify the failed build.

The C13 plan probe (`docs/performance/performance-m16-c13-range-plans.md`) then explains the large
remaining absolute range gap. Both C6 and C13 choose `ab` with ten skipped prefixes
and a temporary sort, while SQLite chooses the direct ordered `ib` range. In the
10k probe this produces 102 sorter invocations across its execution history; the
native plan needs none. This inherited plan was identical before and after M16,
so it does not alone explain every short-run relative timing change.

SQLite's `whereLoopAddBtreeIndex` combines index lookup/scan cost with the number
of skipped-prefix iterations (`nIter`/`nInMul`). PumaDB estimated returned rows
across prefixes but charged only one seek. C14 multiplies the existing seek-cost
unit by the estimated prefix count, retaining the current linear cost model.
The direct range index now wins the previous tie. Native differential tests verify
1k/10k competing indexes, no temporary sort, and prepared fallback to skip-scan
after the direct index is dropped. The unfinished C13 448 sweep is preserved as
an explicitly stopped run (`benchmarks/results/m16-c13-qualification-stopped.json`),
not a new qualification. Final measurements use the corrected C14 binary.

## C12 qualification checkpoint

The C12 checkpoint engine is
`4b7d59621ecc2515685a532dfd74f5d3f3d7daccd74dc3fb2eb1d935eb2ce2ee`.
The complete original matrix (`docs/performance/performance-m16-qualification-scenarios.md`) retains
all 448 scenarios and original harness binaries. Threshold counts require **both
unrounded reversed-pair ratios strictly below** the threshold:

| Cumulative threshold | C12 | Fresh paired C6 baseline |
| --- | ---: | ---: |
| <1.2× | **150 / 448** | 154 / 448 |
| <1.6× | **230 / 448** | 228 / 448 |
| <2× | **280 / 448** | 280 / 448 |

At 1.2×, 281 cases remain above in both pairs and 17 cross the threshold. These
are unweighted scenario counts, not workload frequencies. The historical M15
counts, 149/221/278, remain historical; they are not the freshly measured baseline.
The improvement in new query probes does not imply an increase in every original
threshold count, and the <1.2× common-case goal is not achieved.

No original scenario exceeds +10% managed elapsed time in **both** final pairs.
Two FTS merge native-ratio flags remain: step-16 is 1.761/1.929× with managed time
+31.0/−0.4%; step-none is 1.429/1.899× with time −3.8/+1.0%. Native timing changes
contribute to both. The full 11-case merge follow-up (`docs/performance/performance-m16-merge-controls-scenarios.md`)
repeats neither flag. This does not remove the original rows or qualify complete
merges, whose work/geometry and retained allocations remain separate obligations.

The C12 ordinary Release suites pass **3,669 engine tests and 13,611 parity tests**,
with **188 unchanged parity skips**, verified by test name against C6. One explicit
Bloom experiment is excluded from the ordinary engine run and has its own earlier
receipt. The C12 validation record (`benchmarks/results/m16-c12-validation.json`)
hashes the complete TRX files; the solution build has zero warnings/errors. The
adapter's TRX summary incorrectly reports zero `notExecuted`, so the validation
counts individual skipped results instead of trusting that field.

### Original-family coverage

Every row below is part of the unchanged 448. Counts are cumulative and require both pairs.

| Area | Cases | <1.2× | <1.6× | <2× |
| --- | ---: | ---: | ---: | ---: |
| M1 codecs and checksums | 69 | 53 | 66 | 68 |
| M2 VFS | 10 | 6 | 6 | 7 |
| M3 pager/WAL/savepoints | 19 | 10 | 14 | 19 |
| M4 B-trees and cursors | 8 | 5 | 7 | 8 |
| M5 preparation/API ownership | 44 | 11 | 30 | 36 |
| M6 execution | 7 | 7 | 7 | 7 |
| M7 DML and schema | 22 | 22 | 22 | 22 |
| SQL API | 6 | 3 | 6 | 6 |
| General queries | 38 | 3 | 8 | 10 |
| Built-ins and JSON | 60 | 5 | 11 | 22 |
| Callbacks and maintenance API | 14 | 4 | 7 | 11 |
| RTREE/FTS basic operations | 39 | 2 | 12 | 16 |
| FTS historical maintenance | 12 | 0 | 0 | 2 |
| FTS query histories | 49 | 13 | 14 | 21 |
| FTS merge schedules | 11 | 0 | 3 | 6 |
| Percentiles and related controls | 28 | 6 | 9 | 11 |
| Generated transfer and parity maintenance | 12 | 0 | 8 | 8 |

The complete matrix retains absolute times, native samples, allocations, operation
counts, plan changes and every original identity. Low-level successes coexist with
large remaining general-query, extension, callback and preparation costs.

### New query and durability populations

These tables retain separate denominators. They do not enlarge the original 448.
Prepare, cold, first-row and allocation observations remain separate fields for
each identity, not additional counted scenarios.

| Final profile | Cases | <1.2× / <1.6× / <2× | Repeated >10% flag identities, including preparation |
| --- | ---: | ---: | ---: |
| [Untiered, 1k/10k reads and update controls](performance-m16-qualified-reads.md) | 74 | 14 / 14 / 22 | 13 |
| [Default runtime, same three-warmup history](performance-m16-qualified-default.md) | 74 | 13 / 13 / 15 | 33 |
| [100k narrow COUNT/extrema and controls](performance-m16-qualified-scale-narrow.md) | 8 | 2 / 2 / 3 | 1 |
| [1k/10k/100k, 256-byte payload](performance-m16-qualified-scale-wide.md) | 24 | 2 / 2 / 4 | 1 |
| [64 KiB operator budget, 1k rows](performance-m16-qualified-spill.md) | 10 | 0 / 0 / 2 | 5 |
| [10k joins, 2 KiB payload](performance-m16-qualified-wide.md) | 4 | 4 / 4 / 4 | 1 |
| [16-CHECK WAL/NORMAL and WAL/FULL](performance-m16-qualified-wal.md) | 12 | 1 / 10 / 12 | 0 |

Representative **prepared full-execution** results below show the final paired
ratios, not the best checkpoint or first-row latency:

| Workload | Rows / width | Before/native × | C12/native × | Managed elapsed change % |
| --- | --- | ---: | ---: | ---: |
| COUNT(*) | 100k / narrow | 477.398 / 460.975 | 1.000 / 1.015 | −99.7 / −99.7 |
| WITHOUT ROWID COUNT(*) | 100k / narrow | 1,510.737 / 1,684.238 | 1.019 / 0.987 | −99.9 / −99.9 |
| COUNT(*) | 100k / 256 B | 409.805 / 449.885 | 1.021 / 1.029 | −99.7 / −99.7 |
| Indexed MAX | 10k / narrow | 5,047.033 / 4,490.646 | 3.958 / 3.790 | −99.9 / −99.9 |
| Residual MAX | 10k / narrow | 199.404 / 219.633 | 2.237 / 2.154 | −99.0 / −99.0 |
| Partial sort LIMIT 3 | 10k / narrow | 14.843 / 14.242 | 1.614 / 1.623 | −89.2 / −89.2 |
| Partial sort with OFFSET | 10k / narrow | 10.479 / 11.011 | 1.739 / 1.719 | −85.0 / −84.9 |
| Ordered DISTINCT LIMIT 3 | 10k / narrow | 392.123 / 380.110 | 2.765 / 2.722 | −99.3 / −99.3 |
| Mixed-storage ordered DISTINCT | 10k / narrow | 6.780 / 6.742 | 5.856 / 5.825 | −20.2 / −21.7 |
| Partial NOT NULL index seek | 10k / narrow | 2,035.029 / 2,561.217 | 4.799 / 4.740 | −99.8 / −99.8 |
| UNION ALL predicate pushdown | 10k / narrow | 9,410.467 / 9,473.367 | 7.800 / 8.035 | −99.9 / −99.9 |
| Automatic join | 10k / narrow | 1.576 / 1.593 | 0.896 / 0.911 | −42.9 / −42.9 |
| Four-table join | 10k / narrow | 1.651 / 1.608 | 0.771 / 0.773 | −53.7 / −51.8 |
| Automatic join | 10k / 2 KiB | 25.607 / 24.862 | 1.141 / 1.094 | −95.5 / −95.6 |
| Left join | 10k / 2 KiB | 24.971 / 25.014 | 1.191 / 1.143 | −95.3 / −95.6 |
| Miss-heavy join | 10k / 2 KiB | 26.063 / 25.776 | 1.155 / 1.123 | −95.6 / −95.8 |
| Four-table join | 10k / 2 KiB | 30.608 / 30.799 | 1.107 / 1.079 | −96.5 / −96.6 |

The early LIMIT join is unusually faster than SQLite, at about 0.002× for 10k
rows: native builds an automatic index while the new cost model scans only enough
inner rows to produce three outputs. OFFSET 17 is about 0.010×. Those are specified
early-demand fixtures, not general join-throughput claims; deep-offset, ordered,
DISTINCT and aggregate controls retain build costs. Wide automatic-join allocation
falls from about 725 MB to 4.68 MB per complete operation. The 64 KiB join profile
actually spills: process encoded spill falls from 82,159,328 to 16,899,328 bytes
for automatic/left joins. The LIMIT-3 block sorter fits that budget and records
zero spill; a low budget alone is not evidence that a particular sorter spilled.

Final NORMAL ordinary unaffected CHECK updates improve 17–20%, at 1.672/1.583×;
affected updates improve 4–7%, at 1.458/1.546×. Prepared unaffected improves 30–32%,
at 1.433/1.373×, and prepared affected improves 19–24%, at 1.492/1.672×. FULL
prepared unaffected is 1.187/1.164×; other FULL cases remain separate, with mixed
small changes and no repeated >10% flag. The ordinary affected 14,685 versus
6,957 B/op allocation tradeoff remains; prepared CHECK execution is 61 versus
3,605 B/op. Durability policies and close/checkpoint exclusion are unchanged.

### Preparation and runtime-history flags

The new untiered read matrix has twelve preparation flags and one execution flag.
Proof/rewrite costs are visible even where saved row work is large. At 1k rows:

| Fresh prepare/finalize | Before µs, pairs | C12 µs, pairs | Before → C12 B/prepare |
| --- | ---: | ---: | ---: |
| Partial sort | 2.039 / 2.035 | 2.346 / 2.320 | 4,696 → 4,888 |
| Ordered DISTINCT | 1.671 / 1.672 | 1.944 / 1.957 | 4,456 → 4,736 |
| UNION ALL pushdown | 5.681 / 4.793 | 7.107 / 7.112 | 12,408 → 16,848 |
| Mixed DISTINCT | 1.671 / 1.655 | 1.906 / 1.994 | 4,544 → 4,784 |
| Mixed block sort | 1.974 / 1.958 | 2.197 / 2.216 | 4,872 → 5,064 |
| Four-table join | 151.698 / 148.718 | 120.002 / 120.489 | 103,464 → 76,080 |

These are explicitly retained preparation tradeoffs; repeated prepared execution
and one-shot preparation are different contracts. The 10k top-K execution flag is
+10.4/+16.1%, at 0.748/0.779 ms versus 0.677/0.671 ms. The original 448 top-100
control moves +5.4/+7.3%, below the reporting flag but still a cost to investigate.
The 10k short range control also has +11.5/+9.5% execution movement and +16.4/+15.5%
preparation. Neither is removed from the current inventory.

Default-runtime short-run histories expose larger flags: general aggregation,
indexed/automatic joins, materialization and several tiny seeks. Some sample
sequences visibly change regimes, such as top-K falling from 679 to 97 µs across
one measured sequence, while other cases are consistently slower throughout a
short sequence. This supports investigating tiering/code shape but does not by
itself prove compilation is the cause. Longer warmups and JIT counters are labelled
diagnostics and cannot replace the original three-warmup or retained M15 startup
cohorts. No default-runtime flag is treated as a less-common exception.

The [same-cohort untiered repeat](performance-m16-reads-confirmation.md) repeats
the 10k top-K cost (+12.6/+14.0%) and the short range cost (+11.6/+14.6%). A new
1k composite native-ratio flag accompanies +7.9/+7.8% managed time. The
[same-cohort default repeat](performance-m16-default-confirmation.md) retains
38 flagged identities including preparation; several short seeks remain much
slower in that particular process history. These receipts remain separate from
the initial qualification and are not averaged into it.

An isolated pipeline ablation (`benchmarks/results/m16-pipeline-ablation-source.json`)
restores only pre-M16 `StreamQuery` while keeping C12 planning and other execution.
Its [untiered](performance-m16-pipeline-ablation-untiered.md) and
[default-runtime](performance-m16-pipeline-ablation-default.md) results compare
directly with C12, not C6. It changes 10k top-K by −0.4/−4.9% untiered and
−15.3/−8.7% default, but does not remove the general-aggregate/default history
cost. Thus the new pipeline alone does not explain all the movement. It is an
attribution experiment, not a supported alternative engine or a rollback of features.

The [longer-history diagnostic](performance-m16-default-history.md) uses 100 fixed
warmup batches, 2,000 additional prepare/finalize operations, and JIT counters
outside query timing. Its 22 identities have no repeated execution-time or ratio
flag; three preparation flags remain. General aggregation changes +2.3/−0.6% at
1k and +2.7/+1.0% at 10k, with no measured JIT activity in the 10k samples.
Automatic joins improve 34–41%, indexed joins 4–6%, materialization 6–16% and
recursive controls 3–29%. Top-K still moves +7.1/+13.8% at 10k. The old COUNT/MAX
paths exercised general scans before these controls, whereas shortcuts remove
that preceding work. Changed prior execution is a source-supported hypothesis
consistent with these diagnostics; it does not prove every short-run gap is JIT
time, and longer history does not qualify the shorter startup contract.

The [1 KiB budget probe](performance-m16-small-spill.md) confirms actual block-sort
spill. At 1k rows, OFFSET block sorting improves 76%, reducing process spill from
17,447,512 to 2,989,912 bytes; mixed blocks improve 79%, reducing it from 23,288,784
to 3,433,680. Tiny-budget native ratios remain 66.6–93.5× because the native
temporary-storage policy stays in memory. LIMIT 3 spills 19,578 bytes including
charged lookahead at this budget, versus zero before; its elapsed time still
improves 10–22%. The top-K spill control has identical 19,600,088 spill bytes and
about ±0.3% elapsed movement. These are resource-policy stress cases, not equal
allocator-limit comparisons or a proposed exception to the numerical goal.

### Retained M15 supplemental and startup controls

The [120-case retained suite](performance-m16-retained.md) includes all 32 query,
12 maintenance, 52 extension, 16 coverage, six merge-completion and two RTREE
underflow cases. Its cumulative counts are 27/44/61 below 1.2/1.6/2×. The separate
[68-case default cohort](performance-m16-default-retained.md) is 18/24/34, and the
[exact eight-case startup cohort](performance-m16-startup8.md) is 0/1/1. The latter
preserves the original selection/order and two warmups and has no repeated >10%
flag. These counts are additional populations, not additions to the 448 denominator.

The 120-case run flags FULL same-page rebuild (+22.3/+22.5%), two managed-written
FTS no-index seeks (+68–161% absolute time), and NORMAL BLOB-write/reader-writer
native ratios. Rebuild allocation, I/O bytes/calls, five syncs and two directory
syncs are identical; elapsed samples vary within each run. The no-index seeks
retain identical 1,826-leaf / 929,931-byte geometry, and native time rises similarly
while managed allocation falls. These facts narrow the causes but do not erase
absolute-time flags.

The [80-case full-family repeat](performance-m16-retained-confirmation.md) repeats
none of those five flags: rebuild moves −3.9/+2.8%, BLOB write −3.8/−9.2%, contention
+1.5/+4.1%; both no-index seeks remain mixed. It exposes three new short cold
FTS time flags (AND, NOT and prefix LIMIT) and a skewed-5D native-ratio flag with
managed time +1.9/−0.3%. All remain visible with their original histories. The
default cohort's two short FTS4 token/prefix time flags do not repeat in the
[isolated original-warmup control](performance-m16-default-fts4-confirmation.md);
that isolated result does not substitute for the broader cohort.

Default complete-phrase still costs 26.37/26.48 ms, at 14.433/14.397×, versus
27.93/27.71 ms in fresh C6 controls. Its inherited pre-streaming comparison was
about 18 ms, so this remains an open M15 obligation despite the small current gain.
Contentless-delete collection history, denser-leaf seek allocation, callback,
JSON, maintenance and complete-merge costs also remain open. No scenario is
removed, relabelled as uncommon, or declared regression-free from a better ratio.

## Optional work attribution

[WorkDiagnostics](../../src/PumaDB/Core/WorkDiagnostics.cs) has sixteen fixed counters
in a separate `PUMADB_WORK_DIAGNOSTICS` build. Counts are process totals, including
deserialization/schema reads, preparation, warmups, measured executions, nested calls
and disposal. They are neither native VM-step equivalents nor per-query deltas.
`RecordDecodes` counts calls into the general record decoders; `DecodedFields` counts
their requested fields. Selective readers and direct serial-value comparisons need
their existing statement/cursor counters as well. `AccessPlans` counts `PlanAccess`
invocations, not every table/index alternative allocated inside one invocation;
the separate preparation counter records reused source/prefix candidates.
`JoinFrames` counts first entry into each join-loop iterator. `OwnedRows` counts
general pipeline row publication; it does not count every array allocated by the engine.

`HashAdmissions`, `SortAdmissions` and `OwnedKeys` count admission attempts at the
instrumented containers, including duplicate rejection or later eviction.
`AutomaticPayloadBytes` uses the query-memory estimator, not CLR heap size.
`CountPages` counts entered B-tree pages, excluding parent rereads while unwinding.
The node/pending/merge/WAL counters describe bytes or frames at their named hooks,
not physical storage traffic. Node bytes count loaded RTREE bodies on cache misses;
pending bytes estimate term bytes plus eight bytes per supplied position, including
replacements. Merge bytes count emitted FTS5 leaf bodies before shadow SQL writes.
WAL frames count append attempts before validation/publication, including a failed
attempt if one occurs. VFS diagnostics remain necessary for storage traffic.
`ChecksEvaluated` counts actually evaluated CHECK expressions in both execution paths.

[run-m16-work.py](../../tools/run-m16-work.py) isolates representative queries and
records their counter and preparation-phase reports with hashes. Instrumented timing
and allocation stay outside acceptance. The ordinary Release test reads every method's
IL and confirms that no call to `WorkDiagnostics` survives compilation; conditional
argument evaluation disappears as well. This checks disabled overhead directly.

All thirteen C12 work profiles (`benchmarks/results/m16-work-qualified-manifest.json`)
completed, including CHECK/WAL, pending FTS writes, RTREE nodes and FTS merge output.
The instrumented engine is `4b969b9b`; its clean checkpoint uses `4b7d5962`.
Representative **process totals**, not per-query timings, are:

| Profile | Observed work |
| --- | --- |
| COUNT, 1k rows | 2,008 page entries; 19 general record decodes from setup/metadata; zero full-scan steps |
| MAX, 1k rows | 502 cursor seeks; 521 general decodes, including setup/metadata |
| Partial sort LIMIT 3 | 50,702 input steps: 101 per execution, including lookahead; 6,526 sorter admissions |
| Ordered DISTINCT LIMIT 3 | 1,504 seeks and output admissions across full runs and early reset; no set admissions |
| Unaffected / affected CHECK | 0 / 501 CHECK evaluations; both profiles append 1,002 private-memory WAL frames |
| Automatic join | 502,000 key/payload admissions; 64,256,000 estimated payload bytes, or 128 B/admission |
| Four-table prepare | 29 `PlanAccess` calls and 11 reused source/prefix candidates per prepare, across 501 preparations |
| WAL CHECK matrix | 10,464 append attempts and 37,056 evaluated CHECKs, including setup |
| Pending FTS write | 358,074 logical posting bytes admitted |
| RTREE mutations | 31,478,776 node-body bytes loaded on cache misses |
| FTS merge matrix | 6,140,664 emitted leaf-body bytes |

Read profiles execute once cold, ten batches of fifty operations, and one early reset:
502 entries for single-row results. DISTINCT's early reset emits only one of its three
rows. Mutation profiles execute 501 updates and have no result-row reset. Five hundred
additional prepare/finalize operations contribute preparation counts without execution.
The broader WAL/extension profiles have their own recorded histories. Counter units
must not be combined into a single “work” score or divided by native VM steps.

## Remaining targets

- Small COUNT/extrema and partial-index seeks still spend too much time in statement,
  cursor and result ownership. Page counting removes row decoding, but does not make
  those fixed costs disappear. Preserve empty/NULL/callback and ownership controls.
- Ordinary affected CHECK updates still own one register frame per expression. A shared
  bounded register layout could reduce the sixteen-frame allocation increase without
  sharing mutable state between active prepared statements.
- Selected order/DISTINCT proof construction and UNION ALL rewriting have preparation
  costs. Cache only immutable facts tied to schema/registration validity; a faster
  prepared execution does not compensate for a regression in one-shot queries.
- Partial sorting still scans its first equal-prefix block. Mixed/sparse DISTINCT and
  small joins retain cursor/comparison/setup costs; later numeric/row-frame work must
  preserve residuals, stable ties, type rules and callback ordering.
- Automatic indexes now exclude unused wide payloads. Consider a charged adaptive Bloom
  filter only for sufficiently long miss-heavy runs; the measured small resident case
  rejects a universal filter. Four-table gains do not establish parity for all joins.
- Restore `Deserialize` storage/cache options when replacing its pager in later storage
  work. Current measurements explicitly set and verify the live cache on both engines.
- Retain M15's default-runtime complete-phrase, contentless-delete, denser-leaf,
  callback/JSON/maintenance and WAL costs. M16.0–.5 does not close those obligations,
  portability/reliability, release or async milestones.
