# Restored parity features: performance and regression checks

The later [median/transfer optimization report](performance-median-transfer.md) resolves
the primary aggregate scan and generated-transfer bottlenecks below and rechecks the
existing controls. This document preserves the preceding feature-addition checkpoint.

Local macOS arm64, Apple M4 Max, .NET 10.0.12 / SDK 10.0.401, Release,
`DOTNET_TieredCompilation=0`. The final engine enables all 386 requested parity
cases. Across **219 existing scenarios**, no managed elapsed-time increase exceeds
10% in both final comparison pairs. The new JSON key-filter path improves execution
by **24.5–24.6%**. New percentile aggregation and generated-column transfer remain
substantially slower than SQLite; this work does not close the overall 1.2× target.

The [complete scenario tables](performance-parity-features-scenarios.md) retain both
runs, preparation/execution phases, allocations, transaction/ownership contracts,
earlier flagged measurements and follow-ups. The
summary JSON (`benchmarks/results/parity-features-summary.json`) is generated
by `tools/report-parity-features.py`, which verifies report hashes, matched harnesses
and comparable checksums before rendering results.

## Method and provenance

The baseline is committed `eb413be6427405cbffccf9317bf1efb77c47f2e9`, before these
feature changes, engine SHA-256
`7ff3eb010c9133082f2463d5c86a991b01112d891b2cc52bcacad72f43e22359`.
The final tested engine is
`356c40c4ddcef8244b0e1e858f663a7c29230d4e9a8933a366e5d5c0216dd0bb`.
Frozen engines use identical harnesses within each comparison. Benchmarks run
serially, with three warmups and seven alternating native/managed samples per
measurement. Two independent passes reverse the order of baseline and current
archives. Timings are medians; a slowdown ratio is **managed / native**. Managed
changes compare elapsed time directly, not the quotient of two native slowdown ratios.

Both archives use the pinned SQLite 3.54.0 source and the same native helpers.
The enabled native profile adds math and percentile flags to FTS4/FTS5/RTREE;
the bare-default profile remains unchanged. The enabled native library hash is
`c972993c7bd98b9c0c7aa8020bd4e3c93766945dbdee59a406e793b31569bdba`.
Each report records its helper and harness hashes. Original controls use their
existing batch sizes and correctness checks. New function cases compare typed
row hashes, including REAL bits. New maintenance cases verify row counts,
generated-column sums and integrity outside the timed interval.

The final controls manifest (`benchmarks/results/parity-features-rechecked-controls-manifest.json`)
records all 40 runs and commands. The
new-workloads manifest (`benchmarks/results/parity-features-rechecked-new-workloads-manifest.json`)
records eight runs, including additional baseline controls for JSON filtering,
same-size backup and same-size VACUUM INTO. Full engine/parity tests ran separately
from benchmarks. These are local measurements, not multi-platform or concurrency
qualification; the earlier 402-scenario M11 report remains historical evidence for
scenarios outside this 219-control set.

## Existing workload comparison

Ranges cover both final runs. Family medians summarize per-scenario managed-time
changes; they are not combined workload throughput or geometric means.

| Family | Scenarios | Slowdown vs native | Median managed change, two pairs |
| --- | ---: | ---: | ---: |
| SQL preparation | 44 | 0.60–3.47× | +1.2% / −0.5% |
| Prepared execution | 7 | 0.33–1.21× | +1.8% / +4.9% |
| DML | 10 | 0.92–1.73× | +0.4% / +2.5% |
| Maintenance controls | 5 | 0.34–1.14× | +4.8% / −2.8% |
| Advanced queries, both phases | 38 | 0.53–10.84× | +0.8% / +0.0% |
| Existing built-ins, both phases | 60 | 1.01–13.34× | −0.7% / −0.7% |
| Managed APIs | 14 | 0.29–3.06× | −0.5% / −0.8% |
| FTS4/FTS5/RTREE | 39 | 1.51–10.64× | +1.3% / −0.0% |
| Index-prefix seek | 1 | 1.40–1.41× | −4.9% / +1.5% |
| Owned index control | 1 | 1.11–1.16× | −2.1% / +0.1% |

Six final scenarios exceed +10% in only one pair: a long-tail prepare, sparse
parameter execution, indexed update, shuffled CREATE INDEX, JSONB extraction and
RTREE WAL/FULL short commits. The other pair does not reproduce each increase;
native timing also shifts materially in several of them. Every value remains in
the tables. The additional same-size backup control changes −6.4% / +1.5%, and
same-size VACUUM INTO changes −2.2% / −1.6%. This supports the absence of a
repeatable major regression in the measured set, not a guarantee about every
database or latency distribution.

### Investigated FTS4 commit flag

An earlier checkpoint showed FTS4's thirty WAL/NORMAL update commits at
**+11.3% / +10.8%**. Isolated original-condition repeats were **+10.0% / +8.7%**;
these were retained and investigated rather than dismissed as noise. Adding
per-sample GC counts showed generation-1 collections in four of seven current
samples versus two of seven baseline samples. The seven-sample median crossed
between the two latency groups. Forced collections before timing removed all
timed collections and reduced the difference to **+1.4% / +0.8%**. Those forced-GC
runs are diagnostics, not replacements for the original measurements.

Inspection found an unnecessary `InsertCommand` copy for every INSERT during
binding, including ordinary shadow-table inserts. Transfer metadata now joins the
existing final binding copy. Timed allocation per commit remains almost unchanged
(237,765 versus 237,653 baseline bytes); the removed copies occur during preparation
and setup, changing subsequent GC history. After this fix, original-condition
isolated repeats are **−1.8% / +0.6%**, with no timed generation-1 collections.
The final complete control passes show **+2.7% / −1.4%**, at **3.52–3.68× native**.
This is evidence of GC sensitivity and avoids attributing the whole initial flag
to slower FTS4 execution instructions.

The earlier controls (`benchmarks/results/parity-features-final-controls-manifest.json`),
isolated repeats (`benchmarks/results/parity-features-followups-manifest.json`),
GC diagnostics (`benchmarks/results/parity-features-gc-manifest.json`), and
allocation-fix verification (`benchmarks/results/parity-features-allocation-fix-manifest.json`)
preserve the sequence. The earlier isolated FTS5 delete spike also failed to
reproduce: follow-ups changed −0.30% / −0.21%.

## Newly enabled scenarios

These use 2,048 rows for functions, 2,000 rows for backup/VACUUM and 10,000 rows for
generated-column transfer. Scalar/window function checks run eight statement
executions per timed sample, ungrouped percentiles 32, grouped percentiles 16;
preparation runs 250 operations. Maintenance measures one complete operation.
No pre-feature performance comparison is possible for previously unsupported paths.

| Scenario | Execution slowdown vs native | Observation |
| --- | ---: | --- |
| Numeric math projection | 1.79–1.82× | sqrt/pow/ceil/floor/mod; no measured managed allocation during prepared execution. |
| Transcendental projection | 1.89–2.00× | sin/cos/ln/atan2; no measured managed allocation during prepared execution. |
| Median, unsorted values | 5.65–5.73× | Both plans use the same covering index; 121,584 managed bytes per query. |
| Three ungrouped percentiles | 3.87–3.93× | Shared input traversal, separate percentile state; 226,560 bytes per query. |
| Grouped median/percentile | 3.85–3.92× | Ordered covering-index groups; 247,416 bytes per query. |
| Sliding median, 32-row frame | 1.64–1.67× | Incremental sorted state; 2.19 MB per complete query including window input/output. |
| Two sliding percentiles, 128-row frame | 2.20–2.24× | Inverse updates retain sorted state; 3.95 MB per query. |
| JSON table with key equality | 3.30–3.33× | **24.5–24.6% faster** than baseline; skips unmatched values before rendering. |
| Same-size 4096-byte backup | 1.41–1.48× | Existing direct-copy path; about 87.8 KB allocated per backup. |
| Backup 1024 → 4096 bytes | 2.77–2.98× | Logical-content comparison with different physical geometry, described below. |
| Backup 4096 → 512 bytes | 2.18–2.45× | Includes staging and destination rebuild. |
| VACUUM INTO 4096 bytes | 3.17–3.19× | Existing same-size copy/compaction path. |
| VACUUM INTO 1024 bytes | 3.23–3.26× | Direct rebuild into the requested output geometry. |
| Compatible stored-generated transfer | 7.07–7.64× | 69.4–73.6 ms managed per 10,000 rows with a nonunique index. |

Preparation for math/percentile cases is **1.75–4.54× native**. Filtered JSON
preparation is **11.38–12.55×**, changing only +0.5% / +1.0% from baseline; its
improvement is in execution. See the complete table for each phase and allocation.

Cross-page-size backup compares equal logical contents, not identical I/O or file
geometry. Native SQLite uses a DELETE-mode destination and adopts the source page
size. PumaDB retains the destination size and commits through WAL/NORMAL. The final
backup step also performs conversion. Output size, sync policy and rebuild work
therefore differ intentionally; these ratios are capability costs rather than a
direct page-copy implementation comparison. The
[API contract](../reference/api-contract.md) and [feature report](../testing/sqlite-parity-features.md)
document incremental counts, cancellation and publication semantics.

## SQLite comparisons and remaining targets

The percentile implementation follows `func.c/percentSort`: append values and
select only the required ranks for final aggregation. Window evaluation sorts once,
then inserts/removes values by binary search and overlapping span copies. It does
not sort every frame. Native macOS arm64 interpolation uses FMADD; explicit
`Math.FusedMultiplyAdd` fixed the initial 128-row-window checksum mismatch. The
initial failing measurement remains a diagnostic checkpoint and is excluded from
the final performance tables.

The following targets follow from code comparison and allocation measurements;
they are not claimed as measured CPU-profile percentages:

- **Covering-index aggregate iteration.** Both engines choose the same index for
  median/percentile. PumaDB still traverses the general iterator and aggregate
  dispatcher, while its tighter aggregate scan currently covers table scans only.
  Extend that path to covering indexes while preserving rollback restoration,
  filtering, collations and bare-column aggregate behavior. Reduce percentile
  buffer growth/copies only after separating input-loop and selection costs.
- **Window input/output ownership.** Percentile state already supports inverse
  updates, but the shared window infrastructure retains input argument arrays,
  partitions and results. Its 2.19–3.95 MB/query allocations exceed the small
  sorted-frame state. Reusing argument registers or streaming eligible frames
  needs tests for FILTER, EXCLUDE, RANGE/GROUPS and spill boundaries.
- **Encoded cell transfer.** SQLite's `insert.c` emits `OP_RowCell`, which calls
  `sqlite3BtreeTransferRow` and inserts preformatted cells. PumaDB copies encoded
  records through ordinary B-tree insertion and decodes index keys for comparison.
  The implemented append-bound check avoids redundant rowid seeks, and reusable
  key storage reduces transfer allocation from 27,128,504 to 26,252,592 bytes,
  about 3.2%. Timing is lower than the initial 75.5 ms checkpoint, but not enough
  evidence for a stable >10% speedup. A streaming preformatted-cell append path
  is the main remaining target; buffering an entire database to exploit bulk
  replacement would trade away memory behavior.
- **Page-geometry conversion.** Cross-size backup stages the source, then rebuilds
  one tree at a time using existing bulk builders. Current fixtures allocate
  8.1–10.2 MB. Stream encoded cells into destination builders to reduce copying,
  peak memory and the last-step latency while retaining atomic WAL publication.
- **JSON traversal and preparation.** Key pushdown removes unmatched rendering,
  but virtual-row ownership and generic join/projection dispatch still allocate
  about 2.59 MB/query. Planner preparation remains a separate high-ratio target.
- **Math dispatch.** Compiled calls use spans and .NET numeric intrinsics without
  per-row allocation. Specializing known numeric operand types could reduce
  repeated storage-class/domain checks, provided NULL, numeric TEXT and SQLite's
  two-argument log behavior remain identical.

No extra bookmark allocations were added to ordinary live-cursor iteration: table
scans retain an integer rowid and index scans reuse their decoded record. Rollback
restoration and RTREE invalidation use cheap version/epoch checks. Final full
Release verification passes **3,400 engine tests** and **13,611 parity tests**,
with 188 intentional parity skips; see the
[hashed validation record](../../tests/PumaDB.SqliteParityTests/Validation.json).
