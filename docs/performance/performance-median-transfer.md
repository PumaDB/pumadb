# Median aggregation and generated-column transfer optimization

Measured locally on macOS arm64 / Apple M4 Max, .NET 10.0.12 Release with
`DOTNET_TieredCompilation=0`, against the pinned SQLite 3.54.0 source. This completes
the covering-index aggregate and streaming generated-transfer optimization pass
identified in the [parity-feature report](performance-parity-features.md).

The ordinary 2,048-row median is **1.26–1.27× SQLite**, down from **5.48–5.95×**.
Three-percentile aggregation is **0.84×**, and ordered grouped median/percentile is
**0.88–0.95×**. The indexed 10,000-row generated-column transfer is **1.32–1.52×**,
down from **7.58–7.95×**. These are workload-specific measurements; the overall
1.2× engine goal remains open.

## Method and reproducibility

The baseline is commit `bd791493cd118a7fe6a15927eebb91e1f6974257`, frozen before edits.
Its engine SHA-256 is
`47f50cbf8496728a81db5fd406c66435a9a498ca22865bfffcd450aac0add155`.
The tested current engine is
`88691f66bd989946cd11ce3d3e42cabf69a53989ffe849a74624fc7057fcd7fa`.
Both archives run identical benchmark harnesses, including the added scenarios.
The native source ID is
`2026-10-09 15:46:58 be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3`.
The enabled oracle library SHA-256 is
`c972993c7bd98b9c0c7aa8020bd4e3c93766945dbdee59a406e793b31569bdba`.
Reports separately hash each native benchmark helper and its source.

Two independent comparisons reverse baseline/current process order. Each SQL
measurement uses three warmups and seven alternating native/managed samples;
pager controls use four warmups and seven samples. Final measurements run serially,
without concurrent builds, tests or other benchmarks. An early run that overlapped
the parity suite was excluded and rerun completely. Profiling traces and ordinary
tiered-JIT probes are diagnostic only.

Slowdown is **managed median / native median**. Before/after changes compare
managed elapsed times directly; native timing can change between processes.
Function execution excludes preparation, consumes all typed results and resets
the prepared statement. Prepare/finalize is reported separately. Native and managed
checksums, row counts, final contents and integrity checks must pass.

Transfer times include SQL preparation and execution inside an explicit transaction,
excluding commit. Both engines use WAL/NORMAL. The source and target start from the
same native fixture. The original fixture retains its 10,000 rows, 512–575-byte BLOBs,
stored generated column and nonunique generated-column index. It exceeds PumaDB's
unchanged 1 MiB undo budget. Native uses its default page-cache setting; PumaDB uses
128 public-cache pages and its separate bounded undo storage. These are the original
benchmark configurations, not a claim that total cache budgets are identical.

The [complete scenario tables](performance-median-transfer-scenarios.md),
machine-readable summary (`benchmarks/results/median-transfer-summary.json`)
and hashed manifests retain both pairs and allocations. Reproduce using the frozen
archives or rebuild the baseline/current revisions with matching harnesses:

```sh
python3 tools/run-parity-features.py --baseline artifacts/performance/median-transfer-baseline --current artifacts/performance/median-transfer-final --prefix median-transfer-targets --only parity-functions parity-maintenance
python3 tools/run-parity-features.py --baseline artifacts/performance/median-transfer-baseline --current artifacts/performance/median-transfer-final --prefix median-transfer-controls
python3 tools/run-parity-features.py --baseline artifacts/performance/median-transfer-baseline --current artifacts/performance/median-transfer-final --prefix median-transfer-pager --only pager-workloads
python3 tools/report-median-transfer.py
```

Use a fresh prefix for new measurements; the runner refuses to overwrite evidence.
Archived binaries and profiling traces are local artifacts, not source-controlled
deliverables.

## Causes and implementation

### Aggregate scan and dispatch

Both engines already selected the same covering index for the original median
fixture. The large difference came after planning: PumaDB crossed access, input and
group iterators for every row, mapped all index cells to a logical row, then resolved
the aggregate's bound column again. A baseline sample attributed approximately
62% of aggregate time to these iterator frames themselves, 13% to record decoding
and 13% inclusively to generic aggregate stepping. These are sampled proportions,
not precise timing attribution; the profile summary (`benchmarks/results/median-transfer-profile-summary.json`)
records the stack breakdowns and local trace hashes.

SQLite's `select.c/updateAccumulator` feeds `OP_Column` registers directly into
`AggStep`. PumaDB now has a direct covering-index loop for eligible ungrouped
aggregates. Plain column median/percentile calls bind their physical column once,
feed numeric state directly, and validate literal/parameter fractions on the first
input row. Empty inputs still do not evaluate the fraction; NULL inputs still do.
Varying fractions, expressions, FILTER, DISTINCT, aggregate ORDER BY, custom functions
and min/max bare-row selection retain their required general semantics.

When calls use the same indexed column, subsequent rows decode only that SQL value.
The complete record header, every serial type, field bounds, trailing payload and
index width remain validated. The first representative row remains owned for bare
columns. Ordered groups reuse percentile buffers between groups. Grouped results
and custom aggregate callbacks retain cursor restoration after pager-image changes.
Table scans also use direct column accumulation while preserving missing-column
defaults, REAL affinity and rowid substitution.

`PercentileAccumulator` retains the `func.c/percentSort` partial-rank algorithm and
`percentStep` validation rules. Its selection loop uses managed references within
the algorithm's proven partition bounds. Interpolation still uses the pinned arm64
build's fused multiply-add behavior. Window inverse maintenance is unchanged.

### Spill writes and record ownership

The original transfer spent approximately 72% of its sampled time in private undo
page writes. Once the undo store exceeded its memory budget, each small edit appended
another complete page to the spill file. This defeated the existing local B-tree
append paths. SQLite's pager instead keeps active dirty pages writable in its cache
after spilling other pages.

The spilled undo store now keeps up to **eight active pages**, bounded by the existing
undo-memory limit. A zero or sub-page budget still writes through. Repeated cell edits
patch the resident page; eviction writes its final image. A captured version is flushed
before its buffer can be reused for a new offset, preserving independently released
or restored statement/savepoint snapshots. Public read leases remain immutable.
Resident references and layout proofs expire on mutation, eviction, restore, truncation
and reset. Failed flushes retain the complete resident bytes for rollback/retry.
Lowering the budget flushes and releases excess spill buffers.

The transfer now walks the source index with a cursor and reuses one pooled record
buffer. Previously it materialized the entire index and allocated a table-record copy
per row. The new ownership boundary follows `OP_RowCell`'s reusable transfer workspace:
source bytes are copied before a destination access can evict their page, including
with a one-page public cache. Index keys still use the existing validated insertion
machinery. This is encoded-record streaming, not a new bulk tree replacement or a
complete port of `BTREE_PREFORMAT` overflow-cell copying.

After these changes, profiling mainly finds source-page reads, bounded spill eviction,
page creation and B-tree insertion. Per-cell spill writes and whole-index materialization
are no longer the dominant costs.

## Current results

The retained untiered-JIT checkpoints show the original median fixture moving from
5.58× before changes (`benchmarks/results/median-transfer-functions-baseline1.json`)
to 3.16× with the fused covering scan (`benchmarks/results/median-transfer-functions-fused1.json`),
1.52× with direct column accumulation (`benchmarks/results/median-transfer-functions-column-probe.json`),
and 1.28× with selected-column decoding (`benchmarks/results/median-transfer-functions-column2-probe.json`).
These intermediate probes guided implementation; the final two paired runs below
provide the regression qualification.

Ranges retain the two final runs. Managed changes are relative to the baseline in the
same pair; a negative percentage means faster.

| Scenario | Baseline slowdown | Current slowdown | Managed time change |
| --- | ---: | ---: | ---: |
| Median, unsorted covering index, 2,048 rows | 5.48–5.95× | **1.26–1.27×** | −77.0% / −79.0% |
| Median, table scan | 2.62–2.70× | 1.63–1.64× | −40.4% / −37.4% |
| Median with FILTER | 6.42–6.44× | 3.94–3.95× | −38.9% / −40.0% |
| Median DISTINCT | 1.42–1.43× | 1.09–1.10× | −24.5% / −24.8% |
| Median/percentile over expressions | 4.59–4.66× | 3.29–3.48× | −26.4% / −27.8% |
| Median, equality-constrained index range | 4.49–4.61× | 5.01–5.05× | +2.3% / +1.7% |
| Three percentiles, unsorted | 3.92–4.09× | **0.84×** | −78.6% / −78.5% |
| Grouped median/percentile | 3.80–3.83× | **0.88–0.95×** | −75.4% / −76.3% |
| Covering count/sum/avg control | 5.23–5.29× | 3.20–3.41× | −35.1% / −34.9% |
| Sliding median, 32-row frame | 1.55–1.63× | 1.65–1.72× | +2.0% / +5.7% |
| Two sliding percentiles, 128-row frame | 2.15–2.23× | 2.22–2.24× | +3.7% / +1.9% |
| Generated stored transfer, 10,000 rows + index | 7.58–7.95× | **1.32–1.52×** | −82.7% / −79.3% |
| Resident transfer, 1,000 rows | 1.48–1.51× | 1.45–1.49× | −5.0% / −5.8% |
| Narrow transfer, 10,000 rows | 1.43–1.46× | 1.40–1.52× | +1.7% / −6.2% |
| Transfer without a secondary index | 5.14–5.35× | 1.57–1.72× | −68.8% / −71.1% |
| Overflow transfer, 1,000 wide rows | 2.61–2.77× | 1.39–1.43× | −48.5% / −40.9% |
| Nonempty target, 5,000 incoming rows | 4.79–4.93× | 1.55–1.68× | −73.4% / −69.7% |
| Transfer with 512-byte pages | 3.81–4.15× | 1.63–1.90× | −63.1% / −59.0% |

Median allocation falls from **121,584 to 54,792 bytes/query**; grouped percentile
allocation falls from **247,416 to 32,008 bytes/query**. The original transfer falls
from approximately **26.25 MB to 19.45 MB/operation**. These are total allocated bytes,
not peak retained memory. The transferred index is no longer retained as a complete
record collection. The spill working set retains at most eight pages within the
existing budget; record scratch is bounded by the largest encountered record.

## Validation and regression checks

The full Release build has zero warnings/errors. **3,446 engine tests** and **13,611
SQLite parity tests** pass. The **188 existing intentional parity skips** are unchanged;
no new tests were skipped. The source-ownership audit verifies all 13,743 imported
source cases and all 386 previously restored requested cases. Binary and TRX hashes
are retained in the validation record (`benchmarks/results/median-transfer-validation.json`).

The 46 additional engine cases cover rank boundaries and both interpolation ranks,
duplicate/sorted/reversed/extreme inputs, encodings and malformed trailing fields,
fraction rebinding and empty inputs, cancellation, grouped cursor restoration,
reentrant aggregate callbacks, generated columns/indexes/overflow under tiny cache
budgets, update hooks, commit/native reopen, mid-row and mid-index cancellation,
independent savepoints, truncation, budget reduction and torn spill writes. Existing
WAL, storage/SQL fault matrices and the complete parity suite also pass.

The final matrix covers **272 scenarios/phases**: 219 existing SQL/API/extension/B-tree
controls, 40 function/maintenance measurements and 13 pager/WAL controls. **No managed
elapsed-time increase exceeds 10% in both independent pairs.** Family medians for the
219 existing controls change by −2.4% to +1.5%. This is evidence against a repeatable
major regression in these fixtures, not a claim that every individual timing decreased.
The window and constrained-range increases are retained above. Pager controls include
hot/cyclic reads, caller-buffer ownership, NORMAL/FULL commits and conservative
PSOW=0 separately. All values are in the generated scenario tables.

The FULL batch control illustrates why both pairs and native timings are retained:
managed time rose 19.8% in one pair while native rose 21.5%; the second managed change
was +0.2%. This observation is consistent with shared I/O variation, without claiming
to establish its cause.

## Remaining optimization targets

- FILTER and computed aggregate arguments still pay expression evaluation and logical
  row costs. Constrained index ranges retain the general iterator path. Their measured
  ratios are above target; they are not being classified as uncommon exceptions.
- Table median still validates/decodes a wider row than a narrow covering index.
  Missing-column defaults and rowid/REAL-affinity behavior must survive any narrower
  decoder. Percentile buffer allocation also remains visible in repeated queries.
- Sliding windows retain their earlier input/result ownership costs. Their small
  measured increases are reported above; this pass does not claim a window speedup.
- Transfer still constructs destination cells through ordinary insertion. Preformatted
  local/overflow-cell transfer, reusable overflow read buffers and page-creation costs
  are possible next targets. They must preserve source ownership, snapshots, bounded
  memory and the same final contents, including nonempty targets.
- Preparation, page-size conversion, JSON traversal and the other historical engine
  gaps remain separate work. These measurements qualify local macOS only; other
  platforms and broader concurrency have not been requalified here.
