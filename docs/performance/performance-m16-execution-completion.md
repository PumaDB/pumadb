# M16.6–M16.10: execution and storage optimization

M16.6–M16.10 implementation and assessments are complete. C24 (`559b5a69`) is
the final engine, with eighteen qualification cohorts, seven paired follow-ups,
independent ablations and thirteen work profiles. The <1.2× numerical goal remains
open. Full suites pass: 3,701 engine tests and 13,611 parity tests, with
188 unchanged parity skips and two explicit experiments outside the ordinary
engine suite. The solution builds with no warnings or errors.

Baseline is committed M16.0–M16.5 C14, engine `7158cf5c`, at commit `4229315`.
All comparisons use local macOS arm64, Release .NET 10.0.12 and pinned SQLite
3.54.0. Native source, durability, page sizes, original harnesses and the original
448 denominator remain fixed. The [checkpoint log](performance-m16-execution-transfers.md)
retains failed prototypes, measured regressions, independent ablations and dynamic
compilation results. The [architecture](../design/architecture.md#m16-execution-and-retained-storage)
describes the retained ownership and execution boundaries.

## Qualification overview

The [complete measured overview](performance-m16-execution-c24-overview.md) contains
all eighteen populations, every original family, all new 10k scenarios, preparation/
first-row/cold costs and all 68 repeated movements above 5%. Twenty-two of those
movements exceed 10% in managed time, native ratio or preparation. These overlapping
populations are not added into one denominator.

| Original 448, cumulative strict threshold in both pairs | Current C24 | Fresh M16.0–.5 baseline |
| --- | ---: | ---: |
| <1.2× | **154** | 157 |
| <1.6× | **232** | 229 |
| <2× | **285** | 282 |

At 1.2×, 280 cases remain above in both pairs and 14 cross the threshold. The
decrease in the first count and increases in the other two are retained as measured;
these unweighted counts are not a production workload speedup. All original rows
are in the [448-case matrix](performance-m16-execution-c24-qualification-scenarios.md).

The original matrix has one repeated managed-time flag (`common-limit-column`
FTS lookup), plus three native-ratio flags without comparable managed deterioration.
The 120 retained controls have no repeated managed-time flag and three ratio flags.
The exact eight-case default startup cohort has no repeated flag. The broader 68-case
default cohort retains three short cold FTS time flags. The default 74-case read
cohort and new sparse numeric controls retain separate flags; follow-ups never replace
these observations.

Both forced-spill budgets (64 KiB and 1 KiB), the 8 KiB overflow payload controls,
all three encoding cohorts, the 100k/zero/tiny-cache RTREE cohorts and twelve WAL
controls have no repeated >10% time, ratio or preparation flag. Resource-constrained
spill ratios remain far above target in several cases; this statement is about
regressions against the frozen managed baseline, not parity with SQLite.

## New execution controls

The final C24 70-case untiered cohort has cumulative counts of **11 / 25 / 39** below 1.2 / 1.6 / 2×. Sparse numeric scanning retains a repeated execution flag; numeric point preparation also remains flagged. The 70-case default-runtime counterpart has **14 / 26 / 38** and no repeated >10% execution-time or native-ratio flag, with six preparation flags. Selected 10k cases retain both reversed pairs. These populations are separate from the original 448.

| Scenario | Native slowdown × | Managed time change % | Allocation before → current B/op |
| --- | ---: | ---: | ---: |
| numeric-long | 1.813 / 1.827 | -13.0 / -13.6 | 563,352 → 563,416 |
| numeric-dense | 1.872 / 1.929 | -15.7 / -15.0 | 563,352 → 563,416 |
| numeric-sparse | 4.387 / 4.387 | 11.0 / 11.7 | 16,344 → 16,408 |
| group-low | 0.903 / 0.997 | -77.3 / -75.2 | 10,999,896 → 17,496 |
| group-expression | 1.200 / 1.201 | -70.8 / -69.8 | 10,996,794 → 15,848 |
| group-desc | 1.587 / 1.513 | -91.7 / -91.4 | 10,356,432 → 11,024 |
| group-range | 1.648 / 1.589 | -86.7 / -86.6 | 5,178,184 → 7,264 |
| sort-descending | 2.677 / 2.743 | -16.6 / -13.6 | 2,170,472 → 23,384 |
| rtree-broad | 1.619 / 1.557 | -31.6 / -33.4 | 2,717,656 → 563,080 |
| rtree-limit | 1.267 / 1.305 | -66.1 / -65.7 | 19,616 → 3,080 |
| rtree-coordinates | 0.997 / 0.992 | -21.9 / -20.8 | 3,997,912 → 1,843,336 |
| record-length | 0.696 / 0.685 | -45.3 / -43.7 | 2,800,000 → 0 |
| record-type | 0.821 / 0.801 | -39.2 / -40.4 | 2,800,000 → 0 |
| record-set | 1.360 / 1.370 | -33.7 / -35.1 | 8,904 → 6,080 |

The complete overview retains all 35 shapes at 10k, 1k counterparts, preparation, first-row and cold observations. Small/sparse/mixed arithmetic, high-cardinality grouping, general full sorts and owned BLOB scans remain separate controls. Lower allocation does not guarantee lower latency; the movement audit retains every repeated >5% increase.

## Implementation and SQLite comparison

| Milestone | Retained implementation | Source comparison and boundaries |
| --- | --- | --- |
| M16.6 | A bounded integer/NULL interpreter for 6–64 pure operations; private active frames; constants/bindings loaded once; dead temporary reuse with constant-time lifetime checks | [ProjectionProgram](../../src/PumaDB/Vm/ProjectionProgram.cs), [integer lane](../../src/PumaDB/Vm/ProjectionProgram.Integers.cs), SQLite [vdbe.c](../../vendor/sqlite/source/src/vdbe.c) arithmetic and [expr.c](../../vendor/sqlite/source/src/expr.c) temporary registers. Unsupported classes/subtypes/overflow fall back before publishing outputs; callbacks remain on the original path. |
| M16.7 | Bounded hash prefix with existing SUM/count states and first representative; stable spilled tail; descending covering groups use direct operands | [HashAggregation](../../src/PumaDB/Api/Database.HashAggregation.cs), [AggregateScan](../../src/PumaDB/Api/Database.AggregateScan.cs), SQLite [select.c](../../vendor/sqlite/source/src/select.c) accumulator input and [func.c](../../vendor/sqlite/source/src/func.c) SUM behavior. No replay or combination of partial floating sums. UTF-16 prefix/tail comparison uses one encoding. |
| M16.8 | Shared projected-key ordinals and recycled private survivors for top-K; direct key arrays for full sorts | [RecordSorter](../../src/PumaDB/Storage/RecordSorter.cs), [QueryOrderComparer](../../src/PumaDB/Vm/QueryOrderComparer.cs), SQLite [vdbesort.c](../../vendor/sqlite/source/src/vdbesort.c) and `pushOntoSorter`. Existing PMA spool/fan-in, stable sequence and subtype envelopes remain. Observable projection calls are evaluated before rejection. |
| M16.9 | Owned packed RTREE snapshots, direct coordinate tests, demanded columns, bounded ancestor traversal, byte-accounted branch/leaf LRU; decoded copy-on-write mutation nodes | [RtreeReadNodes](../../src/PumaDB/Extensions/RtreeReadNodes.cs), [RtreeCursor](../../src/PumaDB/Extensions/RtreeCursor.cs), SQLite [rtree.c](../../vendor/sqlite/source/ext/rtree/rtree.c) `readCoord`/`nodeAcquire`/`rtreeStepToLeaf`. Full loaded-node validation, callbacks, score ordering, mappings, rounding and mutation algorithms remain. |
| M16.10 | Synchronous length/octet_length/typeof from validated record metadata; bounded ascending literal rowid sets reuse validated leaves | [DeferredRecordProjection](../../src/PumaDB/Vm/DeferredRecordProjection.cs), [RecordCodec](../../src/PumaDB/Core/RecordCodec.cs), [TableSetCursor](../../src/PumaDB/Storage/BtreeTableSetCursor.cs), SQLite `OP_Column` TYPEOF/LENGTH flags and [btree.c](../../vendor/sqlite/source/src/btree.c) positioned searches. Public values stay owned; gaps/image changes use rooted seeks. |

The [alternative-source review](performance-m16-alternative-review.md) maps each
idea to its supplied implementation. Its boxed VM representation and immutable
page rebuilds were not copied into our struct-register/local-page engine.
Existing selective decoding, encoded comparison, versioned validation and
[full-key index resume](../../src/PumaDB/Api/Database.Planner.cs) already cover
several proposed primitives. Finer tree generations remain deferred: the existing
global image fallback is still required for external/unknown mutations, page
reuse and rollback.

Hash state retains at most 128 groups and the smaller of 256 KiB or half the
operator budget. Its charge includes keys, representative owners, dictionary/
merge overhead and accumulator frames; the tail gets the remaining sorter
budget. Matching ANALYZE prefixes with more than 128 estimated groups and fewer
than four rows per group choose sorting directly. Unknown statistics retain the
bounded prefix/tail path. Statistics affect strategy only; ANALYZE invalidation
and intentionally inaccurate statistics have correctness coverage.

The RTREE budget remains the conservative byte envelope of the previous 256
decoded nodes: `256 × (192 + capacity × (64 + 16 × dimensions))`. Both encoded
and decoded cache owners are charged. Replacement cache entries reuse their private
links; unchanged decoded snapshots remain published, and writes retain their final
already-encoded byte array instead of re-encoding it on the next read. Branches survive leaf pressure; active
cursor owners are separate from cache residency. This budget remains independent
of query/sort memory and pager `cache_size`, including zero/tiny pager settings.
Charges estimate retained owners; they are not a cap on the entire GC heap or
active cursors. The retained RTREE controls also sample managed heap retention.
An intermediate prototype disabled secondary admission at `cache_size=0`; the
final policy restores the original separation. No larger cache allowance or new
per-match rowid/parent validation workload is used to claim a gain.

## Work attribution and resource bounds

[Thirteen separate instrumented profiles](performance-m16-execution-c24-work.md)
verify the intended mechanisms. These are process totals, including warmups, cold
execution, prepare and reset, not per-query native-equivalent operation counts.
Ordinary Release builds omit both counters and argument evaluation.

- The numeric control completes 501,001 guarded attempts and 6,012,012 integer
  operations with no fallback. Mixed storage classes cause 300,600 fallbacks;
  the existing coercion/value path remains active where required.
- Low-cardinality grouping records 502,000 input visits and 5,020 admissions,
  charging 5,943,680 bytes cumulatively over executions. High-cardinality grouping
  chooses the existing sorter; descending covering groups have no hash admissions.
- Reverse-input top-100 retains a 16,000-byte charged resident peak; full sort
  retains a distinct 224,000-byte peak in the 1k profile. Both preserve PMA spilling
  under the separately measured small budgets.
- All three packed RTREE read profiles allocate **zero coordinate arrays**.
  The 100k broad fixture records 143,521 evictions and a **1,302,140-byte** cache
  peak under its unchanged **1,302,528-byte** allowance. It still validates about
  177 MB of node bytes over the process: avoiding coordinate arrays does not remove
  shadow BLOB acquisition or repeated reads after eviction.
- Metadata reads bypass 384,768,768 logical field bytes across repeated consumers;
  the owned-BLOB control materializes about 128 MB. Repeated length/typeof calls
  count the same logical field again. The rowid-set profile records 5,522 rooted
  seeks and 1,004 same-leaf reuses; it does not scan sparse gaps.

The 8 KiB overflow fixture still allocates **8,232,000 B/query** for length/type
metadata and measures **4.801/5.020×** and **6.121/6.154×**. Owned overflow reads
remain **1.093/1.090×**. UTF-16LE metadata length is **1.330/1.325×**, while a narrow
projection across these wide records remains **9.124/8.919×**. These controls expose
payload acquisition/conversion costs rather than hiding them behind the zero-
allocation small-BLOB result.

## Experiments and rejected paths

The optional dynamic-expression experiment is isolated from the library. At the
historical C11 checkpoint, after static constant loading and lifetime improvements,
its measured break-even was about 176k/362k invocations for 3/12 terms; the 32-term
delegate was slower. These kernel numbers are not measurements of final C24. Compile
time, compilation allocation, retained managed memory, native code size and all
kernel samples are retained in the checkpoint log. These are kernel timings,
not SQLite ratios. No automatic 128-use threshold, production dynamic code cache
or new AOT requirement was added. An optional C24 rerun could not launch because
automatic approval review was at capacity. No command was executed or check bypassed;
the failed launch receipt (`benchmarks/results/m16-execution-c24-numeric-kernel-review-failure.json`)
records that limitation. C10/C11 compilation allocation, retained memory, code size
and semantic checks remain the completed experimental evidence.

Independent sorter ablations show that recycling removes about 1.27 MB/op from
the 10k descending top-100 case, while projected-key sharing removes another
0.88 MB/op when recycling is disabled. Shared keys gave small untiered full-sort
gains but repeatedly regressed default-runtime full sorts, so the retained path
uses sharing only with a positive LIMIT. No extra row-reference merge scratch
was adopted without a complete-query benefit.

Generated ARM64 code exposed prolonged instrumented Tier0 execution in the new
numeric/comparison kernels. Targeted optimized compilation, local rejected-cell
loops and by-reference RTREE constraints address that overhead. Cold observations
and default-runtime cohorts remain separate from warm untiered acceptance;
instrumented JIT/work runs are not substitutes for clean timing.

## Validation and evidence contracts

New tests cover numeric overflow/NULL/REAL/coercion/subtypes, independent bindings,
callbacks and interrupts; hash exhaustion, representatives, floating order,
UTF-16, custom collations and ANALYZE; sort ties/NULL/collations/aliases/OFFSET/
spills/subtypes/owned BLOBs/comparison errors; packed 2D–5D nodes, signed/integer
coordinates, tiny/zero pager caches, other writes, rollback and corruption;
record defaults/overrides/malformed trailing fields; and sorted probes across
signed extrema, sparse gaps, recycled pages, rollback, cancellation and LIMIT.
Existing scored RTREE, native exchange, percentile/window, callback, storage/fault
and parity suites remain in qualification.

The original 448 cases use identical frozen original harness DLLs around each
engine. New execution cases use one identical current harness for both engines,
fresh native-generated images, full typed hashes and early-reset checks. The
schedule is baseline/current/current/baseline; all CPU/timing/build/test work is
serial. Raw reports retain native/managed samples, prepare, cold and first-row
costs, allocation and spill data. Forced managed spills compare resource policies:
SQLite retains its standard in-memory temporary-storage policy, not an equal
per-operator allocator limit. Paired flags and original rows are never replaced
by focused follow-ups.

The original 448, retained 120, broader default 68, exact eight startup cases,
previous M16 read/WAL controls and new execution/encoding/cache/spill populations
have separate denominators. The numerical goal and M15 contentless-delete,
default complete-phrase, denser-leaf, maintenance and callback obligations remain
open wherever current evidence does not meet their gates.

## Regression dispositions

The movement audit (`benchmarks/results/m16-execution-c24-movement-audit.json`)
retains every repeated >5% change in time, native ratio or preparation. The
follow-up schedule (`benchmarks/results/m16-execution-c24-followup-plan.json`)
was recorded before those runs. Full original rows remain unchanged. This is
**not a universal no-regression result** and no less-common exception is silently
accepted.

| Population / issue | Original C24 observation | Investigation and disposition |
| --- | --- | --- |
| New sparse numeric, 10k | Time +11.0/+11.7%; 4.387/4.387× | Full 70-case repeat (`docs/performance/performance-m16-execution-c24-layers-repeat.md`) has no repeated >10% flag; sparse time is +4.2/+3.3%. Only 232 of 10k inputs reach projection, so field/predicate/iterator costs dominate. Keep the original flag and target those shared boundaries. |
| New point preparation and six default preparation flags | Point +11.6/+22.8%; default group/metadata preparation increases | Untiered repeat has no repeated flag. Extra-prepare history (`docs/performance/performance-m16-execution-c24-prepare-history.md`) retains substantial group/metadata flags and introduces others; extra warmup does not resolve them. New strategy/metadata proofs and compiler lifetime handling add preparation work; default JIT history also matters. Preparation amortization remains open. |
| 74 untiered reads: BETWEEN and range preparation | BETWEEN +18.3/+22.7%; range prepare +16.1/+17.0% | Whole read repeat (`docs/performance/performance-m16-execution-c24-reads-repeat.md`) repeats BETWEEN at +17.6/+27.3%, but not range preparation. Both engines use covering index `ib`. This is a retained common-query regression, not a native-ratio-only flag. |
| Shared query pipeline attribution | BETWEEN improvement of 9.8/9.1% when only the old pipeline is restored | 74-case ablation (`docs/performance/performance-m16-execution-c24-pipeline-ablation-reads.md`) sacrifices top-K allocation gains. Generated code (`benchmarks/results/m16-execution-c24-read-codegen-attribution.json`) grows from 7,696 to 8,420 bytes in the general iterator; the physical-access iterator remains 13,536 bytes. This identifies a code-shape contribution, not a sampled CPU percentage. Focused timings alone do not reproduce the full-history flag. |
| 74 default reads: COUNT / clustered COUNT | Ratio +22.6/+10.3%; clustered time +51.6/+18.2% | Same-family repeat (`docs/performance/performance-m16-execution-c24-default-repeat.md`) measures COUNT +0.0/+2.9% and clustered COUNT +0.0/+0.0%. Different join/distinct/partial-index histories are flagged in the repeat and remain visible. Structural COUNT implementation is unchanged. |
| Original 448: narrow integer encode, FULL checkpoint commits, tombstone merge | Native-ratio flags; managed time +1–6% or improves | 134-case family repeat (`docs/performance/performance-m16-execution-c24-original-repeat-scenarios.md`) does not repeat these flags. Native denominator movement is visible in the raw pairs. The repeat adds declared-integer conversion and merge-column flags; they are retained, not substituted into the 448 matrix. |
| Original 448: `common-limit-column` | Time +19.4/+23.0%; 2.565/2.535× | Family repeat is +5.4/+36.2%, and deleted LIMIT newly repeats at +13.3/+16.6%. 49-case pipeline ablation (`docs/performance/performance-m16-execution-c24-pipeline-ablation-fts-scenarios.md`) does not establish a consistent remedy. Cold shadow-query/iterator overhead remains a target. |
| Retained 120: NOT history, reverse phrase bounds, large FTS5 updates | Three native-ratio flags, no repeated managed-time flag | 52-case extension repeat (`docs/performance/performance-m16-execution-c24-retained-repeat.md`) does not repeat these three flags. Two FTS4 cold controls instead show large managed/native time movements. Preserve their own history and ratios. |
| Broader default 68: cold phrase / NEAR / prefix | Three repeated time flags | 52-case repeat (`docs/performance/performance-m16-execution-c24-default-retained-repeat.md`) does not repeat phrase time, but NEAR remains +22.0/+13.1% and prefix +24.4/+15.7%. Prefix is still faster than native; that does not erase its regression. Reverse phrase bounds and skewed 5D point lookup are newly flagged in the repeat. |
| Exact original startup eight | No repeated flag | Original eight-case schedule (`docs/performance/performance-m16-execution-c24-startup8.md`) stays separate from the broader 68. Its counts are 0/0/1 below 1.2/1.6/2×, so the absence of a new regression does not mean native parity. |
| Other repeated 5–10% movements | 46 additional rows in the audit | Small sorting/rejection, RTREE mutation/point, numeric/projection, window, conversion, maintenance and preparation costs remain listed individually. Many reuse unchanged leaf/codec or mutation algorithms but share changed frames/comparers. No source-independent causal claim or numerical waiver is made; the follow-ups retain moved flags and dispersion. |

C25 tested a boolean-only sorter flag and optional numeric-state owner. Ordinary
query allocation fell by 16 B, but eligible numeric allocation grew by 24 B/query.
Default sparse scanning rose to +15.9/+17.4% against C14, and BETWEEN still increased
+8.5/+16.1% (ratio +13.8/+21.9%). It was **rejected**, with four completed cohorts and
its disposition (`benchmarks/results/m16-execution-c25-rejection.json`) preserved.
Its solution build passed; two unit-test launches did not execute because the
automatic approval service was at capacity. Benchmark parity checks are not labeled
as a full test suite. Restoration verification (`benchmarks/results/m16-execution-c24-restoration.json`)
confirms all 230 C24 source/project hashes and the exact eight maintained Release
engine copies. The earlier C24 test receipts therefore cover the final binary.

## Remaining optimization directions

- Fuse safe field/predicate/projection boundaries further; small/sparse and
  mixed-type general query dispatch still dominate some numeric queries.
- Improve high-cardinality grouping and unknown-statistics fallback without
  changing input accumulation or callback/error order. Retain current fast
  ordered percentiles and sliding medians as controls.
- Optimize full-sort key access and general expression/text admission before
  reconsidering shared full-sort keys; retain top-K allocation gains. The retained
  separate comparer shapes keep the projected-key branch out of ordinary loops;
  retain default-runtime window/full-sort histories when changing either shape.
- Reduce RTREE virtual-table/shadow-lookup startup and loaded-node validation
  cost, preserving cache ownership, exact point and scored callback contracts.
  Native `nodeAcquire` reuses a BLOB handle; the current packed path still uses
  owned scalar shadow reads and parses bound constraint specifications. Measure
  immutable constraint metadata and a direct shadow BLOB reader as separate targets.
- Metadata projections still acquire full overflow payloads and UTF-16 length
  still uses conversion. Any further laziness needs an explicit complete-record/
  overflow validation and retention proof. Public owned scans remain distinct.
- Keep general IN affinity/deduplication and global mutation invalidation until
  broader set consumers and finer generations demonstrate a safe measured gain.


## Reproduction and evidence

Use a fresh prefix for each timing run; receipts and failed prototypes are preserved.

```sh
python3 tools/qualify-m16-execution.py --archive artifacts/performance/m16-execution-c24 --prefix UNIQUE
python3 tools/report-m16-execution-overview.py --prefix UNIQUE
```

The final evidence inventory (`benchmarks/results/m16-execution-c24-evidence.json`)
verifies engine/source/native/harness identities, raw report hashes, the unchanged
188 parity skip names, instrumented source identity and all eighteen scenario counts.
Work build instructions and defines (`benchmarks/results/m16-execution-c24-work-build.json`)
keep profiling outside ordinary Release outputs. The original checkpoint record
retains all failed tests and rejected candidates; no prototype result is relabeled
as final qualification. M16.15 and unmet M15 numerical gates remain open.
