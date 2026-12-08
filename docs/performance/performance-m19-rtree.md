# M19.9 RTREE performance

Measured on local macOS arm64 against the pinned SQLite 3.54.0 source
`be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3`.
The [coverage report](../testing/m19-rtree-implementation.md) records the
complete upstream populations, engine fixes, contracts and exclusions.

## Measurement contracts

- C197 is the engine before M19.9, SHA-256
  `702beee9d81e805cc1ef38827e55b1f30093dc4f01d10df7f05d9047e5c20d98`.
- C201 is the final engine, SHA-256
  `ba1464ae6b3ca6db21e0093ff1d21f19be9373846cf9e7947fc237c5abec83ce`.
- The established 448 scenarios retain their frozen harness, fixtures, native
  libraries, operation counts and allocation/ownership contracts. Two
  before/after process pairs reverse their order; the runtime is untiered.
  Slowdown is managed median divided by native median. Cumulative threshold
  counts require both unrounded ratios strictly below the threshold.
- A separate 28-operation watchlist uses the default runtime and protects
  common SQL reads/writes, indexed operations, FTS and RTREE. These results
  neither replace nor add cases to the 448 population.
- Five supplemental RTREE cases use fresh native-written 20,000-row,
  three-dimensional WAL fixtures. Query timings exclude preparation and use
  two warmups and seven alternating samples. Cold preparation has a separate
  instrumented run with VFS counts and allocation. Its clock measurements are
  diagnostic: VFS calls/requested bytes are not physical disk I/O.
- Correctness suites and qualification stop before timing starts. Native
  benchmark artifacts remain unchanged; the explicitly recorded observer
  exception concerns only the separate Tcl parity fixture.

## Measurements during development

The first complete comparison, C197 to C198 in receipt `056`, reported
**71 / 163 / 264 / 336 / 440** scenarios below **1 / 1.2 / 1.6 / 2 / 5×**,
against paired baseline counts **74 / 164 / 261 / 336 / 441**. Its only
repeatable >10% flag was the FTS `common-limit-rowid` slowdown ratio; final
measurements retain this case and the common-operation controls.
The complete intermediate inventory (`docs/performance/performance-m19-rtree-056-scenarios.md`)
preserves that result rather than replacing it with later timings.

RTREE reads and mutations had no repeatable >10% flag in that first pass.
Memory point reads measured **1.935 / 1.801×**, range reads **1.778 / 1.808×**,
changing updates **1.885 / 1.656×**, and WAL per-commit updates
**1.104 / 1.074× NORMAL**, **1.054 / 1.059× FULL**.

Supplemental receipt `054` exposed extra cold preparation work after ANALYZE:
the corrected implementation reads RTREE shadow statistics, whereas C197
ignored them. Preparing a separate SELECT raised allocation from **54,112 B**
to **68,896 B** and increased VFS reads from **6 to 9**. C199's guarded direct
metadata reader reduced allocation to **54,584 B** and reads to **8** in
receipt `060`. Requested bytes changed from **16,884 to 16,784**. These are
preparation measurements; query timing remains separate.

The remaining extra statistics-page read is required for correct estimates.
SQL remains necessary when authorization, trace/progress callbacks, custom
collations or a nonstandard statistics schema make its behavior observable.
Canonical statistics must also retain their raw first value, minimum of 100,
and different absent-table default; the core planner's normalized/stale cache
is not an equivalent substitute. C200 fixes cost multiplication at INT64_MAX;
C201 additionally restricts function-list case folding to ASCII. The
interrupted C200 source capture `061` receives no completion credit.

SQLite's `rtreeStepToLeaf` also guided the new lazy query-callback traversal.
The regression test checks that broad `MATCH ... LIMIT 1` visits one accepted
child per level and releases callback state on early disposal. This is a
bounded-work improvement; no callback timing ratio is inferred from that test.

## Remaining optimization targets

- Cold RTREE connection and point preparation still own SQL programs, shadow
  lookups and managed metadata. Further reuse must preserve schema changes,
  trigger binding, authorization and transaction visibility.
- Range scans and deletes remain candidates for reducing cursor/value and
  shadow-write overhead. Keep the existing point, unchanged-update and WAL
  commit controls alongside them.
- A statistics cache would need raw values, exact first-match semantics and
  transaction/schema invalidation. Avoid a second cache solely to hide one
  page read without demonstrating a worthwhile common-workload benefit.
- Corruption reporting and direct shadow-image restoration favor complete
  diagnostics and safe invalidation. Their rare-path costs must remain
  separate from ordinary point/range and mutation results.

## Final 448-scenario comparison

Complete scenario inventory (`docs/performance/performance-m19-rtree-070-scenarios.md`); hashed summary (`benchmarks/results/m19-rtree-070-summary.json`).
All 448 cases are measured in two reversed pairs, with 112 raw reports. Counts are cumulative; supplemental rechecks never replace these observations.

| Threshold | C197 baseline | C201 current |
| --- | ---: | ---: |
| <1× | 74 | 74 |
| <1.2× | 161 | 163 |
| <1.6× | 258 | 262 |
| <2× | 332 | 336 |
| <5× | 440 | 441 |

Small changes in threshold counts are sensitive to process timing and do not by themselves establish an engine-wide speedup. The overall <1.2× goal remains open.

### RTREE operations

Each cell contains pair 1 / pair 2. Time change compares managed elapsed time with C197; positive is slower.

| Scenario | Before × SQLite | Current × SQLite | Managed change % |
| --- | ---: | ---: | ---: |
| rtree / range / memory / one batch transaction | 1.750 / 1.780 | 1.772 / 1.798 | 2.3 / 0.1 |
| rtree / point / memory / one batch transaction | 1.876 / 1.912 | 1.877 / 1.839 | -1.3 / -1.6 |
| rtree / update / memory / one batch transaction | 0.672 / 0.707 | 0.699 / 0.693 | 0.8 / 0.5 |
| rtree / update-changing / memory / one batch transaction | 1.742 / 1.822 | 1.875 / 1.813 | 3.2 / -1.8 |
| rtree / insert / memory / one batch transaction | 1.851 / 1.876 | 1.879 / 1.893 | -0.8 / -0.7 |
| rtree / delete / memory / one batch transaction | 2.008 / 2.097 | 2.111 / 2.082 | 1.5 / 1.6 |
| rtree / wal-update-batch / WAL/NORMAL / one batch transaction | 1.658 / 1.719 | 1.734 / 1.740 | 0.5 / 0.7 |
| rtree / wal-update-commits / WAL/NORMAL / one commit per operation | 1.056 / 1.050 | 1.073 / 1.076 | 0.2 / 3.1 |
| rtree / wal-update-batch / WAL/FULL / one batch transaction | 1.649 / 1.713 | 1.726 / 1.729 | -4.2 / 1.8 |
| rtree / wal-update-commits / WAL/FULL / one commit per operation | 1.106 / 1.023 | 1.031 / 1.087 | -2.5 / 5.4 |

No RTREE operation in this population has a >10% time or ratio flag in both pairs. The changing-update, insertion, deletion and both WAL durability/commit policies retain their original checksums and fixtures.

### Default-runtime common operations

Original 28-case watchlist summary (`benchmarks/results/m19-rtree-common-071-summary.json`). These short processes include runtime startup and promotion effects; they are separate from the untiered 448.

| Family / scenario | Before × SQLite | Current × SQLite | Managed change % |
| --- | ---: | ---: | ---: |
| sql / prepare_finalize / NORMAL | 7.176 / 7.166 | 7.180 / 7.128 | -0.9 / 0.7 |
| sql / prepared_primary_key_lookup / NORMAL | 5.027 / 5.045 | 4.947 / 5.026 | -0.3 / 0.8 |
| sql / batched_insert / NORMAL | 5.413 / 4.870 | 5.082 / 4.848 | -1.4 / -2.8 |
| sql / batched_insert / FULL | 4.654 / 4.419 | 4.612 / 4.470 | 1.1 / -2.0 |
| sql / single_insert_commits / NORMAL | 1.961 / 2.031 | 2.079 / 2.054 | 26.1 / -9.1 |
| sql / single_insert_commits / FULL | 1.299 / 1.302 | 1.401 / 1.376 | 12.9 / -3.8 |
| indexed-writes / indexed_update_same_rowid / NORMAL | 0.966 / 0.952 | 0.981 / 0.967 | 0.2 / -2.0 |
| indexed-writes / indexed_update_changed_rowid / NORMAL | 1.106 / 1.269 | 1.238 / 1.248 | 13.4 / -2.0 |
| indexed-writes / indexed_update_interior_pages / NORMAL | 0.998 / 0.994 | 0.996 / 0.995 | -0.5 / -0.8 |
| indexed-writes / indexed_update_moving_rowids / NORMAL | 1.035 / 1.024 | 1.035 / 1.031 | -0.6 / -0.0 |
| indexed-writes / indexed_update_all_values_changed / NORMAL | 0.979 / 0.973 | 0.980 / 0.994 | -0.7 / -1.3 |
| indexed-writes / indexed_update_interior_all_values_changed / NORMAL | 1.029 / 1.032 | 1.013 / 1.031 | -1.1 / -1.1 |
| indexed-writes / update_with_unaffected_index / NORMAL | 1.055 / 1.014 | 1.021 / 1.035 | -1.1 / 0.2 |
| query-scan / scan / prepare | 10.425 / 10.609 | 10.337 / 10.119 | -0.0 / 0.1 |
| query-scan / scan / execute | 2.692 / 2.831 | 2.740 / 2.755 | -0.4 / -6.5 |
| query-aggregate / aggregate / prepare | 13.704 / 13.804 | 13.657 / 13.765 | -0.7 / 4.3 |
| query-aggregate / aggregate / execute | 8.966 / 9.055 | 9.071 / 9.157 | 1.8 / 1.5 |
| query-sort_top100 / sort_top100 / prepare | 10.914 / 10.923 | 11.214 / 10.929 | -0.5 / -2.4 |
| query-sort_top100 / sort_top100 / execute | 5.351 / 5.197 | 5.358 / 5.362 | 0.2 / 0.5 |
| query-join / join / prepare | 21.899 / 21.682 | 22.066 / 22.300 | -0.6 / 0.1 |
| query-join / join / execute | 12.473 / 12.691 | 12.516 / 12.200 | 0.2 / -4.9 |
| fts / fts4 / term / memory / one batch transaction | 11.208 / 11.409 | 11.297 / 4.884 | -0.2 / -56.7 |
| fts / fts4 / update-changing / memory / one batch transaction | 3.106 / 3.779 | 4.084 / 5.114 | 34.8 / 34.5 |
| fts / fts5 / term / memory / one batch transaction | 14.459 / 13.139 | 13.197 / 3.162 | -9.8 / -75.3 |
| fts / fts5 / update-changing / memory / one batch transaction | 1.897 / 1.686 | 1.914 / 3.898 | 4.1 / 131.0 |
| rtree / rtree / range / memory / one batch transaction | 5.259 / 5.314 | 5.408 / 5.436 | 1.6 / 1.8 |
| rtree / rtree / point / memory / one batch transaction | 7.083 / 6.854 | 6.769 / 6.300 | -4.9 / -7.1 |
| rtree / rtree / update-changing / memory / one batch transaction | 7.498 / 8.092 | 5.800 / 5.940 | -22.2 / -25.6 |

Point reads/writes, all seven indexed-write cases and the other SQL/query and RTREE common controls have no repeated >10% flag. The FTS4 changing-update startup flag is retained and investigated below.

## Cold RTREE queries and preparation

Initial final-engine diagnostic 072 (`artifacts/performance/m19-rtree-diagnostics-072/report.json`) and complete repeat 078 (`artifacts/performance/m19-rtree-diagnostics-078/report.json`) retain all five cases and both reversed pairs. Query and preparation clocks remain separate.

| Cold query | 072 before × | 072 current × | 078 before × | 078 current × |
| --- | ---: | ---: | ---: | ---: |
| rtree_cold_point | 1.406 / 1.340 | 1.400 / 1.586 | 1.320 / 1.307 | 1.582 / 1.335 |
| rtree_cold_range | 1.076 / 1.110 | 1.129 / 1.117 | 1.074 / 1.077 | 1.123 / 1.124 |
| rtree_cold_broad | 0.973 / 0.941 | 0.997 / 0.996 | 0.968 / 0.951 | 0.994 / 0.994 |
| rtree_cold_broad_limit | 1.082 / 1.183 | 1.245 / 1.367 | 1.193 / 1.194 | 1.220 / 1.098 |
| rtree_analyzed_prepare | 1.248 / 1.561 | 1.395 / 1.424 | 1.360 / 1.217 | 1.351 / 1.348 |

| Cold preparation, receipt 072 | Before × SQLite | Current × SQLite | Current managed µs | Before / current B |
| --- | ---: | ---: | ---: | ---: |
| rtree_cold_point | 1.661 / 1.852 | 2.039 / 1.747 | 94.2 / 77.9 | 51,120 / 50,848 |
| rtree_cold_range | 1.781 / 1.937 | 1.754 / 1.987 | 73.5 / 89.0 | 49,984 / 49,712 |
| rtree_cold_broad | 2.157 / 1.949 | 2.164 / 1.765 | 93.5 / 90.2 | 50,208 / 49,936 |
| rtree_cold_broad_limit | 1.726 / 1.609 | 1.772 / 1.590 | 65.4 / 63.9 | 50,672 / 50,400 |
| rtree_analyzed_prepare | 1.682 / 1.868 | 2.533 / 2.333 | 121.1 / 119.0 | 54,112 / 54,584 |

Analyzed preparation is a real correctness cost: **121.1 / 119.0 µs**, versus **69.8 / 86.1 µs** before. Repeat 078 records **105.5 / 107.9 µs**, versus **67.7 / 74.7 µs**. The final reader removes **14,312 B** from the first statistics implementation, leaving **472 B** above C197 and one extra statistics page plus header read. Ordinary preparation allocates **272 B less** than C197. Authorization and extreme-statistics regression tests protect the optimized path and fallback.

Cold `LIMIT 1` initially flags a ratio change: managed **58.5 / 61.5 µs**, versus **48.7 / 61.5 µs**; the second managed time is unchanged while native timing moves. The complete repeat measures **1.220 / 1.098×**, with managed changes **+2.2% / −15.6%**, so the original ratio flag is not reproduced.

Analyzed point execution itself varies in the opposite direction between the two diagnostics: receipt 072 is faster in both managed observations; 078 is **+12.6% / +15.4%** in absolute time. In 078 native time also rises, while relative slowdowns are **1.351 / 1.348×**. All instrumented runs retain exactly **four VFS reads / 12,388 requested bytes** for execution. Cursor allocation grows by **48 B**. These cold-latency observations remain a residual target; they are not evidence of extra query I/O or a sustained point-read regression.

## Regression investigations

- Intermediate 056 flags FTS `common-limit-rowid`; final 070 does not reproduce it.
- Final 070 flags `resume-native / WAL/NORMAL` absolute merge time: managed **+110.3% / +26.2%**, native **+155.2% / +50.5%**, with improved relative ratios. The complete 11-case family repeat 075 (`benchmarks/results/m19-rtree-merge-075-summary.json`) does not reproduce that flag. It instead flags the short `step-1` ratio (**+16.4% / +43.7%**); that step is faster in both managed observations of 070. Baseline single-step times themselves span roughly **0.9–1.9 ms** across these runs. Small WAL merge timings remain variable; all original flags and complete-merge controls remain recorded. This is not a claim of a reliably faster merge engine.
- Default-runtime watchlist 071 flags FTS4 changing updates at **+34.8% / +34.5%** managed time. The identical four-case fresh-process repeat 076 (`benchmarks/results/m19-rtree-fts-default-076-summary.json`) has no repeated flag: baseline **7.329 / 6.541 ms**, current **4.690 / 3.721 ms**. No SQL, fixture, operation count or warmup is changed.

The separate runtime-history diagnostic 077 (`artifacts/m19-rtree/runtime-history-077/manifest.json`) calls the exact frozen method four times per process, with one second between calls for background compilation. All passes remain recorded. Pass 3 was selected before execution; no startup result is removed. Its final-pass comparisons are:

| Workload | Baseline managed ms | Current managed ms | Current × SQLite | Managed change % |
| --- | ---: | ---: | ---: | ---: |
| fts4 / term | 5.638 / 5.690 | 5.612 / 5.639 | 1.265 / 1.263 | -0.5 / -0.9 |
| fts4 / update-changing | 1.158 / 1.160 | 1.162 / 1.143 | 0.743 / 0.746 | 0.4 / -1.5 |
| fts5 / term | 6.493 / 6.510 | 6.329 / 6.405 | 1.670 / 1.687 | -2.5 / -1.6 |
| fts5 / update-changing | 1.094 / 1.129 | 1.099 / 1.101 | 0.811 / 0.799 | 0.4 / -2.5 |

These measurements are consistent with runtime promotion/history effects in short processes, with no sustained FTS regression in the fixed-history control. They do not promise equal startup latency or replace the watchlist. Short-lived default-runtime performance and small cold/WAL timings remain explicit optimization targets.

## Evidence and reproduction

Final correctness: **4,778 engine tests**, **14,124 parity NUnit tests**, **235,666 managed original-source assertions**, and **1,283 managed fault assertions** pass. The reconciled receipt (`artifacts/m19-rtree/correctness-074.json`) distinguishes the populations and platform/existing skips. Builds report zero warnings or errors. Three-platform confirmation remains assigned to M19.14.

```sh
python3 tools/run-m15-foundations.py --baseline artifacts/performance/m19-c197 --current artifacts/performance/m19-c201 --prefix NEW-448 --allow-test-observer-drift
python3 tools/report-m15-foundations.py --prefix NEW-448 --allow-plan-changes
python3 tools/run-m18-common-control.py --baseline artifacts/performance/m19-c197 --current artifacts/performance/m19-c201 --prefix NEW-common --runtime default --allow-test-observer-drift
python3 tools/run-m19-rtree-diagnostics.py --baseline artifacts/performance/m19-c197 --current artifacts/performance/m19-c201 --output artifacts/performance/NEW-rtree
```

Use fresh output names and run timings serially after builds and tests. Each immutable archive retains the engine and harness hashes; intermediate and recheck results remain separate from the final 448 counts.
