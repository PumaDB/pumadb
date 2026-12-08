# M19.3–M19.4 corrected ports: performance qualification

Local macOS arm64, Release .NET 10, SQLite 3.54.0. C147 contains the corrected query/schema ports and engine fixes; C143 is the frozen starting engine. The [implementation report](../testing/m19-reopened-implementation.md) maps every corrected task to source and correctness evidence.

Final engine SHA-256: `7ae01764ffa7f4594c785cf7d7484343926c7205f4a0dc61186a9710c0143ba1`. The complete sweep ran from `2026-10-25T11:07:49.591230+00:00` to `2026-10-25T11:11:10.502717+00:00`. All original 448 identities, operations, native reference and six timed harness binaries are retained. The complete inventory uses the established untiered runtime; default-runtime common controls remain separate.

## Complete original inventory

Counts are cumulative. Both independent **unrounded** managed/native median ratios must be strictly below each threshold. Supplemental cases and follow-ups never replace full-inventory measurements.

| macOS / 448 | <1× | <1.2× | <1.6× | <2× | <5× |
| --- | ---: | ---: | ---: | ---: | ---: |
| Historical C143 | 75 | 168 | 261 | 331 | 441 |
| Final C147 | 80 | 168 | 262 | 334 | 440 |

The M18 numerical gate remains separate: the shortfall is **73 below 1.2× / 99 below 1.6×** against the required 241 / 361. Dated complete sweeps are historical observations, not a matched estimate of implementation effects.

| Scenario group | Population | <1× | <1.2× | <1.6× | <2× | <5× |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Primitive controls | 69 | 41 | 58 | 66 | 67 | 69 |
| Storage controls | 37 | 6 | 21 | 31 | 34 | 36 |
| Shared SQL preparation | 107 | 4 | 17 | 42 | 67 | 104 |
| Ordinary SQL and DML controls | 35 | 5 | 24 | 35 | 35 | 35 |
| Query and aggregate execution | 30 | 7 | 11 | 16 | 21 | 30 |
| JSON and scalar execution | 33 | 1 | 5 | 18 | 29 | 33 |
| Managed callbacks and API | 14 | 1 | 5 | 8 | 11 | 14 |
| RTREE | 10 | 1 | 3 | 3 | 9 | 10 |
| FTS reads | 62 | 14 | 14 | 18 | 29 | 61 |
| FTS writes and merge | 39 | 0 | 7 | 17 | 20 | 36 |
| Transfer and maintenance | 12 | 0 | 3 | 8 | 12 | 12 |

Every ratio and absolute native/managed time is available in the 448-scenario inventory (`docs/performance/performance-m19-c147-full448-scenarios.md`), CSV (`benchmarks/results/m19-c147-times.csv`) and machine review (`benchmarks/results/m19-c147-review.json`). Windows and Ubuntu were not rerun for these local changes; their [C143 three-platform report](performance-fresh448-20261024-platforms.md) remains explicitly historical.

## Matched development checkpoints

Two reversed AB/BA process pairs compare frozen C143 and C147 with identical harness bytes and native inputs. Three warmups and seven alternating samples remain unchanged where used by the established harness. Correctness suites, builds and timings run separately.

| Checkpoint | Scenarios | Before <1 / <1.2 / <1.6 / <2 / <5× | Current counts | Repeated >10% alerts |
| --- | ---: | --- | --- | ---: |
| Default-runtime common controls | 28 | 1 / 7 / 8 / 9 / 13 | 2 / 7 / 8 / 8 / 13 | 0 |
| Untiered affected codecs/prepare/execution/DML/queries | 168 | 47 / 93 / 131 / 146 / 168 | 45 / 92 / 132 / 146 / 168 | 0 |
| Supplemental original-shape query controls | 22 | 0 / 1 / 1 / 1 / 14 | 1 / 2 / 2 / 2 / 15 | 4 |

The earlier C144 checkpoint measured 28 common controls and 99 affected SQL/prepare/DML/query controls with no repeated >10% alert. Its raw results remain separate; C145 added the record-codec family; C146 fixed the grouped-sort spill found during qualification; final C147 also corrects the application-comparator collation boundary. Both changes retain the original memory budget and native contracts.

## Query changes compared with SQLite

Eligible correlated EXISTS predicates use a lookup following the cost rationale of SQLite’s `select.c/existsToJoin`. The original 1000-by-100 work control drops from 96,050 visits to at most 1,100. Known small IN subqueries select the declared index, matching the original analyzed singleton-input case. Grouped stored expressions retain their index cells across aggregate evaluation and spill, following SQLite’s stored-expression reuse.

The eleven supplemental SQL identities produce twenty-two prepare/execution measurements. The original eight analyzed controls remain; three new unanalyzed EXISTS cases exercise the costing defect independently of ANALYZE. They retain 1001 outer/102 inner EXISTS rows including NULLs, a 4096-row analyzed IN table, two 6000-row grouped JSON layouts, and point/indexed lookup controls. LIMIT is the unchanged fallback control. Native builds the shared fixture; full typed checksums, row counts, native plans, preparation, execution and reset contracts remain checked. They do not increase the 448 denominator.

| Scenario | Before slowdown × | Current slowdown × | Managed change % | Current managed ms | Current native ms | Operations | Current B/op |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| exists_equality / prepare | 2.646 / 2.639 | 2.577 / 2.781 | -1.8 / 4.2 | 0.855 / 0.894 | 0.332 / 0.322 | 250 | 9296.0 / 9296.0 |
| exists_equality / execute | 12.046 / 11.657 | 11.986 / 12.003 | -0.0 / 1.7 | 4.635 / 4.635 | 0.387 / 0.386 | 16 | 1036320.0 / 1036320.0 |
| exists_is / prepare | 2.601 / 2.660 | 2.611 / 2.697 | 1.4 / 0.8 | 0.878 / 0.896 | 0.336 / 0.332 | 250 | 9320.0 / 9320.0 |
| exists_is / execute | 12.394 / 12.003 | 12.197 / 12.297 | -1.1 / 2.3 | 4.662 / 4.663 | 0.382 / 0.379 | 16 | 1036984.0 / 1036984.0 |
| exists_limit_control / prepare | 2.713 / 2.736 | 2.708 / 2.806 | 0.0 / -0.1 | 0.859 / 0.875 | 0.317 / 0.312 | 250 | 9768.0 / 9768.0 |
| exists_limit_control / execute | 8.446 / 8.325 | 8.581 / 8.654 | 2.7 / 2.2 | 2.363 / 2.373 | 0.275 / 0.274 | 8 | 1036320.0 / 1036320.0 |
| exists_unanalyzed_equality / prepare | 2.273 / 2.283 | 2.580 / 2.649 | 13.2 / 16.4 | 0.857 / 0.890 | 0.332 / 0.336 | 250 | 9408.0 / 9408.0 |
| exists_unanalyzed_equality / execute | 246.976 / 238.212 | 11.986 / 12.258 | -95.1 / -95.1 | 4.663 / 4.713 | 0.389 / 0.385 | 16 | 1036320.0 / 1036320.0 |
| exists_unanalyzed_is / prepare | 2.324 / 2.356 | 2.598 / 2.689 | 15.4 / 16.6 | 0.876 / 0.899 | 0.337 / 0.334 | 250 | 9432.0 / 9432.0 |
| exists_unanalyzed_is / execute | 253.095 / 249.408 | 12.221 / 12.545 | -95.1 / -95.2 | 4.705 / 4.691 | 0.385 / 0.374 | 16 | 1036984.0 / 1036984.0 |
| exists_unanalyzed_limit_control / prepare | 2.807 / 2.891 | 2.768 / 2.875 | -0.5 / -0.5 | 0.768 / 0.783 | 0.278 / 0.272 | 250 | 8912.0 / 8912.0 |
| exists_unanalyzed_limit_control / execute | 4.312 / 4.283 | 4.456 / 4.414 | 2.4 / 2.8 | 50.074 / 49.672 | 11.236 / 11.254 | 8 | 23146432.0 / 23146432.0 |
| in_analyzed_singleton / prepare | 2.909 / 2.952 | 3.115 / 3.248 | 3.7 / 10.3 | 0.827 / 0.864 | 0.265 / 0.266 | 250 | 7936.0 / 7936.0 |
| in_analyzed_singleton / execute | 9.966 / 9.989 | 0.022 / 0.020 | -99.8 / -99.8 | 0.194 / 0.180 | 8.869 / 8.793 | 128 | 6448.0 / 6448.0 |
| stored_group_range / prepare | 2.222 / 2.079 | 2.750 / 2.855 | 31.6 / 41.7 | 2.198 / 2.281 | 0.799 / 0.799 | 250 | 13456.0 / 13456.0 |
| stored_group_range / execute | 11.732 / 11.710 | 5.132 / 5.258 | -55.6 / -55.5 | 86.838 / 87.380 | 16.920 / 16.619 | 32 | 527384.0 / 527384.0 |
| stored_group_order / prepare | 2.129 / 2.142 | 2.778 / 2.749 | 31.4 / 32.6 | 2.116 / 2.136 | 0.762 / 0.777 | 250 | 13344.0 / 13344.0 |
| stored_group_order / execute | 17.973 / 18.727 | 13.036 / 13.017 | -28.3 / -27.7 | 135.130 / 136.157 | 10.366 / 10.460 | 32 | 6251480.0 / 6251480.0 |
| indexed_lookup_control / prepare | 3.299 / 3.244 | 3.278 / 3.476 | 1.7 / 7.7 | 0.537 / 0.569 | 0.164 / 0.164 | 250 | 5040.0 / 5040.0 |
| indexed_lookup_control / execute | 2.875 / 2.796 | 2.895 / 2.844 | 0.9 / 2.2 | 0.177 / 0.173 | 0.061 / 0.061 | 256 | 3128.0 / 3128.0 |
| point_control / prepare | 3.026 / 2.947 | 3.027 / 2.984 | -4.6 / 2.5 | 0.394 / 0.397 | 0.130 / 0.133 | 250 | 4056.0 / 4056.0 |
| point_control / execute | 0.973 / 1.010 | 1.010 / 0.966 | 3.5 / -2.9 | 0.041 / 0.040 | 0.041 / 0.042 | 256 | 32.0 / 32.0 |

The supplemental inventory (`docs/performance/performance-m19-c147-reopened01-scenarios.md`) retains the complete paired data. Generated projections evaluate only needed virtual-column dependencies, while a separate helper keeps evaluator closures off ordinary row decoding. DELETE clear-path eligibility uses allocation-free loops; triggers, foreign keys, RETURNING and callbacks retain row handling. Missing-collation validation stays on the unresolved-collation path, apart from required index-creation validation.

## Ordinary read/write protection

Absolute times in these tables are median milliseconds for the stated number of operations. They are batch measurements; per-query costs divide by that operation count.

These are the separate default-runtime common controls. Values are run 1 / run 2; positive changes mean slower. Prepared point reads, NORMAL/FULL inserts and indexed writes remain visible alongside scan/join/aggregate and FTS/RTREE controls.

| Scenario | Before slowdown × | Current slowdown × | Managed change % | Ratio change % | Managed ms | Native ms | Operations |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| sql: prepare_finalize / NORMAL | 6.851 / 7.024 | 6.831 / 6.977 | 4.0 / 0.3 | -0.3 / -0.7 | 7.139 / 6.968 | 1.045 / 0.999 | 2500 |
| sql: prepared_primary_key_lookup / NORMAL | 4.628 / 4.819 | 4.999 / 5.056 | 6.3 / 4.0 | 8.0 / 4.9 | 7.880 / 7.857 | 1.576 / 1.554 | 10000 |
| sql: batched_insert / NORMAL | 5.002 / 4.986 | 5.083 / 5.422 | -3.2 / 5.6 | 1.6 / 8.7 | 0.918 / 0.977 | 0.181 / 0.180 | 1000 |
| sql: batched_insert / FULL | 4.390 / 4.283 | 4.575 / 4.528 | 4.0 / 0.1 | 4.2 / 5.7 | 1.017 / 0.975 | 0.222 / 0.215 | 1000 |
| sql: single_insert_commits / NORMAL | 1.998 / 1.988 | 2.012 / 1.995 | -0.9 / -1.5 | 0.7 / 0.4 | 1.139 / 1.134 | 0.566 / 0.568 | 100 |
| sql: single_insert_commits / FULL | 1.450 / 1.416 | 1.423 / 1.422 | 2.9 / -8.2 | -1.8 / 0.5 | 4.582 / 4.545 | 3.220 / 3.196 | 100 |
| indexed-writes: indexed_update_same_rowid / NORMAL | 0.950 / 0.954 | 0.997 / 0.950 | 3.9 / 1.8 | 4.9 / -0.4 | 33.226 / 32.417 | 33.338 / 34.115 | 131072 |
| indexed-writes: indexed_update_changed_rowid / NORMAL | 1.083 / 1.083 | 1.094 / 1.074 | 2.6 / 0.1 | 1.1 / -0.9 | 44.902 / 44.111 | 41.028 / 41.084 | 131072 |
| indexed-writes: indexed_update_interior_pages / NORMAL | 0.994 / 1.012 | 1.006 / 0.992 | 0.9 / -1.5 | 1.1 / -2.0 | 46.680 / 46.190 | 46.424 / 46.576 | 131072 |
| indexed-writes: indexed_update_moving_rowids / NORMAL | 1.026 / 1.014 | 1.007 / 1.023 | 10.0 / -0.1 | -1.9 / 0.9 | 71.282 / 64.506 | 70.787 / 63.035 | 131072 |
| indexed-writes: indexed_update_all_values_changed / NORMAL | 0.947 / 1.049 | 0.971 / 0.970 | 1.6 / -7.3 | 2.6 / -7.5 | 32.623 / 32.692 | 33.581 / 33.692 | 131072 |
| indexed-writes: indexed_update_interior_all_values_changed / NORMAL | 1.039 / 1.011 | 1.013 / 1.027 | 0.0 / 3.7 | -2.5 / 1.6 | 48.185 / 48.833 | 47.566 / 47.546 | 131072 |
| indexed-writes: update_with_unaffected_index / NORMAL | 1.055 / 1.023 | 1.003 / 1.015 | -3.5 / 3.7 | -4.9 / -0.8 | 20.829 / 21.503 | 20.763 / 21.178 | 131072 |
| query-scan: scan / prepare | 10.210 / 10.278 | 10.263 / 10.328 | 0.7 / -0.2 | 0.5 / 0.5 | 1.544 / 1.541 | 0.150 / 0.149 | 250 |
| query-scan: scan / execute | 2.555 / 2.580 | 2.672 / 2.559 | -0.7 / 1.2 | 4.6 / -0.8 | 3.210 / 3.254 | 1.202 / 1.272 | 8 |
| query-aggregate: aggregate / prepare | 13.299 / 13.501 | 13.764 / 13.613 | 1.3 / 3.7 | 3.5 / 0.8 | 4.029 / 4.114 | 0.293 / 0.302 | 250 |
| query-aggregate: aggregate / execute | 9.121 / 8.696 | 9.127 / 8.765 | -0.2 / 0.2 | 0.1 / 0.8 | 3.106 / 3.142 | 0.340 / 0.358 | 8 |
| query-sort_top100: sort_top100 / prepare | 11.170 / 10.918 | 10.951 / 10.917 | -3.0 / 1.2 | -2.0 / -0.0 | 2.469 / 2.490 | 0.226 / 0.228 | 250 |
| query-sort_top100: sort_top100 / execute | 5.302 / 5.327 | 5.350 / 5.259 | 1.1 / -1.9 | 0.9 / -1.3 | 3.364 / 3.292 | 0.629 / 0.626 | 8 |
| query-join: join / prepare | 21.544 / 21.505 | 21.953 / 21.900 | 0.7 / 0.7 | 1.9 / 1.8 | 7.271 / 7.374 | 0.331 / 0.337 | 250 |
| query-join: join / execute | 12.126 / 12.519 | 12.888 / 12.581 | 1.3 / 0.3 | 6.3 / 0.5 | 2.959 / 2.978 | 0.230 / 0.237 | 4 |
| fts: fts4 / term / memory / one batch transaction | 2.531 / 11.467 | 5.077 / 2.520 | 100.7 / -78.4 | 100.6 / -78.0 | 22.751 / 11.269 | 4.481 / 4.472 | 500 |
| fts: fts4 / update-changing / memory / one batch transaction | 4.755 / 3.761 | 4.716 / 4.777 | 1.2 / 24.0 | -0.8 / 27.0 | 7.385 / 7.284 | 1.566 / 1.525 | 250 |
| fts: fts5 / term / memory / one batch transaction | 3.458 / 14.536 | 3.420 / 3.566 | -0.0 / -76.8 | -1.1 / -75.5 | 12.957 / 13.344 | 3.788 / 3.742 | 500 |
| fts: fts5 / update-changing / memory / one batch transaction | 5.094 / 1.913 | 4.343 / 5.137 | -16.0 / 199.6 | -14.7 / 168.5 | 5.837 / 7.711 | 1.344 / 1.501 | 250 |
| rtree: rtree / range / memory / one batch transaction | 5.152 / 5.201 | 5.314 / 5.094 | 2.1 / 1.8 | 3.1 / -2.1 | 12.328 / 12.332 | 2.320 / 2.421 | 1000 |
| rtree: rtree / point / memory / one batch transaction | 6.843 / 6.605 | 7.015 / 6.797 | 3.1 / 5.5 | 2.5 / 2.9 | 31.637 / 31.926 | 4.510 / 4.697 | 10000 |
| rtree: rtree / update-changing / memory / one batch transaction | 6.853 / 8.001 | 9.179 / 6.389 | 34.5 / -20.0 | 33.9 / -20.1 | 4.782 / 3.399 | 0.521 / 0.532 | 250 |

These foreground write measurements preserve their original commit policies; they do not replace checkpoint-inclusive latency evidence or claim transaction p95 from batch medians. The complete inventory additionally retains the ordinary SQL/DML, short/long indexed-write, transfer and maintenance groups.

## Regression and threshold review

Original alerts and threshold losses remain visible even when a separate matched follow-up does not reproduce them. Historical drift alone does not isolate a production-code effect.

| Threshold | Historical gains | Historical losses |
| --- | ---: | ---: |
| <1× | 8 | 3 |
| <1.2× | 8 | 8 |
| <1.6× | 7 | 6 |
| <2× | 5 | 2 |
| <5× | 0 | 1 |

The historical full-inventory comparison has 3 repeated >10% alerts. Matched common/affected/supplemental alerts are 0 / 0 / 4; the common watchlist also checks the stricter repeated >5% boundary. Detailed flags remain in the machine review and raw reports.

The **28 matched common controls have no repeated >5% time or ratio alert**. The 168 affected controls have no repeated >10% alert. Four smaller affected-family watchlist entries remain: owned text/BLOB encoding, held-read aliased-expression preparation, held-read expression execution and recursive-CTE execution. Their individual values remain in the machine review (`benchmarks/results/m19-c147-review.json`); this qualification does not claim that every measured path improved.

The 90-case matched follow-up (`benchmarks/results/m19-c147-historical01-summary.json`) did not reproduce the historical write alerts. FULL single-row commit times improved by 8.9/2.8%, at 1.086/1.265× SQLite. FTS memory insert-commit times changed by −0.2/−27.1%, at 2.187/2.144×. The historical 6/7-byte encoder ratio alert accompanies only +0.09/+0.26% managed time and does not recur in the matched primitive family. These follow-ups explain alert disposition; they do not replace the original full-sweep ratios.

Four preparation costs are retained explicitly. Each corresponding execution saves milliseconds; preparation pays microseconds to retain the required planning facts. There is no repeated >10% execution alert in the 22 supplemental measurements.

| Preparation | Extra µs per prepare, pair 1 / 2 | Saved ms per execution, pair 1 / 2 | Current preparation slowdown × |
| --- | ---: | ---: | ---: |
| exists_unanalyzed_equality / prepare | 0.400 / 0.503 | 5.702 / 5.738 | 2.580 / 2.649 |
| exists_unanalyzed_is / prepare | 0.468 / 0.512 | 5.731 / 5.805 | 2.598 / 2.689 |
| stored_group_range / prepare | 2.112 / 2.685 | 3.404 / 3.403 | 2.750 / 2.855 |
| stored_group_order / prepare | 2.023 / 2.101 | 1.671 / 1.633 | 2.778 / 2.749 |

C147 improves unanalyzed EXISTS execution by about **95%** (roughly 238–253× to **11.99–12.55×**), grouped-range execution by **55.5–55.6%** (**5.13/5.26×**) and grouped-order execution by **27.7–28.3%** (**13.04/13.02×**). The latter keeps 6.25 MB/query and the original 2 MiB sorter budget after the intermediate C145 spill defect was fixed. The extreme **0.020/0.022×** singleton-IN ratio belongs to the original skewed-statistics fixture: SQLite scans while PumaDB uses its declared index. It is not a typical indexed-read claim.

### Cold FTS residuals

The 90-case follow-up flagged `rare-cold`, `rank-cold`, `common-limit-none` and `common-limit-rowid`. None repeated the >10% time-or-ratio criterion in both pairs of the separate 49-case confirmation (`benchmarks/results/m19-c147-fts-confirm01-summary.json`); that run instead flagged `common-desc-deleted`. All five retain identical query/fixture contracts and 24 fewer allocated bytes per operation in C147.

A bounded four-pair follow-up (`benchmarks/results/m19-c147-fts-target01-summary.json`) used the unchanged harness, three warmups, seven samples and original timing boundary, selecting the two remaining rowid/descending cases. These are still **performance watchlist entries**, especially rowid LIMIT; the evidence is variable and does not establish zero regression.

| Cold case | Before slowdown ×, four pairs | C147 slowdown ×, four pairs | Managed change %, four pairs | >10% time / ratio pairs |
| --- | ---: | ---: | ---: | ---: |
| common-limit-rowid | 2.358 / 2.178 / 2.127 / 2.091 | 3.041 / 2.324 / 2.109 / 2.366 | 53.9 / 10.0 / 2.1 / 23.8 | 3/4 / 2/4 |
| common-desc-deleted | 2.221 / 2.552 / 2.426 / 2.564 | 2.465 / 2.588 / 2.328 / 2.580 | 20.8 / 8.0 / 1.6 / 6.7 | 1/4 / 1/4 |

The independent phase diagnostic (`artifacts/m19-reopened-implementation/fts-phases-124/summary.json`) records 600 observations across five cases, original/pinned-read variants and two AB/BA pairs. It **rules out the proposed newly shifted snapshot acquisition**: both C143 and C147 remain `None` through preparation and become `Read` on execution in these fixtures; the optional real schema read pins both equally. Native FTS preparation already enters `Read`, an existing engine-phase difference. The diagnostic records preparation plus execution and complete phase totals separately; it does not supply replacement SQLite slowdown ratios. Its rowid first-step differences are +4.6/+7.9%, while the deleted descending case is −1.8/+2.8%. This does not isolate the cause of the larger original-harness cold observations, which remain an open profiling target. Snapshot correctness is not weakened to improve a timing boundary.

### Remaining optimization targets

- Profile the cold FTS first bind/step/reset path, with the original GC boundary and preparation/first-execution costs kept visible. Distinguish process/layout variance from any repeatable extra setup work before changing the engine.
- Extend grouped skip-scan ordering only with NULL, descending, multi-prefix, reset and spill controls. SQLite preserves leading-key group order and avoids a sorter; PumaDB retains its sorter.
- Evaluate flattening eligible EXISTS predicates with a Bloom-filtered join. PumaDB currently retains a correlated subquery and cached automatic covering index, accounting for the remaining large fixture gap.
- Revisit the four smaller affected-family watchlist rows under the original runtime history before adopting another optimization; protect the current point-read/write and indexed-write controls.

The final disposition receipt (`benchmarks/results/m19-c147-followup-review.json`) hashes every follow-up and retains accepted preparation costs and unresolved cold timing observations. Later Windows/Linux confirmation and the M18 241/361 numerical goals are separate outstanding work.

## Reproduction

Use new prefixes and preserve raw histories. The final correctness, freeze and serial timing commands are recorded in the qualification driver (`artifacts/m19-reopened-implementation/final-validation-114.py`). The full manifest (`benchmarks/results/m19-c147-full448-manifest.json`), matched common manifest (`benchmarks/results/m19-c147-common01-manifest.json`), affected manifest (`benchmarks/results/m19-c147-affected01-manifest.json`) and supplemental manifest (`benchmarks/results/m19-c147-reopened01-manifest.json`) carry exact commands, hashes, environment and native provenance.
