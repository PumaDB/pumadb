# M16.0–M16.5 completion and current performance

M16.0–M16.5 implementation, correctness coverage and measurement tasks are complete.
The common-scenario **<1.2× SQLite goal remains open**. This report uses the final
C14 engine, `7158cf5c61d3efa8875718414d9a75e5aae7f4c3ea444c018ae0a8dde968505e`,
on local macOS arm64 with .NET SDK 10.0.401 / runtime 10.0.12 Release and pinned
SQLite 3.54.0. All timing, builds and tests ran serially. Portability, release and
async work remain separate milestones.

The comparator is the pre-M16 C6 engine `f4ecadb4`, freshly measured with identical
harnesses. “C6” here means the M15 starting engine; the implementation log also
contains an intermediate M16 C6 integration checkpoint. The [source review](performance-m16-alternative-review.md)
and [implementation log](performance-m16-read-transfers.md) retain all intermediate
measurements, source comparisons, rejected prototypes and corrections.

**3,673 engine tests and 13,611 parity tests pass, with 188 unchanged parity skips;
zero build warnings/errors.** The ordinary engine suite excludes one explicit
Bloom experiment, which has a separate passing receipt. The validation receipt (`benchmarks/results/m16-validation.json`)
hashes the TRX files and checks the actual skipped-test names against the prior
qualification. No new feature skips were added. The evidence inventory (`benchmarks/results/m16-evidence.json`)
verifies the final engine/source/native/harness hashes and preserves raw results.

## Implementation and source comparison

| Milestone | Retained implementation | SQLite comparison and correctness coverage |
| --- | --- | --- |
| M16.0 | Frozen baseline, maintained read/CHECK probes, separate cold/prepare/first-row/full metrics, and 16 optional work counters | Native C batch timer; typed result contracts; ordinary Release IL contains no work-counter calls. Instrumented work is separate from acceptance timing. |
| M16.1 | Cached assigned-column/CHECK dependencies and generated closure; unaffected checks skipped; immutable pure CHECK programs with private registers | `sqlite3ExprReferencesUpdatedColumn`; invalid existing rows, `SET a=a`, rowid shadowing, callbacks, registration/schema changes, triggers, UPSERT and rollback. |
| M16.2 | Validated B-tree cell counting and ordered first qualifying non-NULL MIN/MAX | `isSimpleCount`, `sqlite3BtreeCount`, ordered access; rowid/WITHOUT ROWID, interior/overflow pages, one-page cache, corruption, cancellation, residuals and overridden aggregates. |
| M16.3 | Selected-plan uniqueness/order facts, redundant/adjacent DISTINCT, eligible duplicate-prefix seeks, and bounded equal-prefix block sorting | `codeDistinct`, `nOBSat`, duplicate-prefix seeking; nullable/composite keys, mixed types, custom collations, stable ties, spill, LIMIT/OFFSET and owned results. |
| M16.4 | Conservative comparison/OR partial-index implication and safe predicate/projection pushdown into UNION ALL arms | `sqlite3ExprImpliesExpr`, `exprImpliesNotNull`, select pushdown; affinity/large integers, unequal widths, materialization/window/aggregate/outer-join/callback fences and reprepare. |
| M16.5 | Bounded reuse of join candidates, compact required automatic-index payloads/private frames, build/probe and proved early-demand costing | `wherePathSolver`; 64-source support, join forms, statistics/parameters, collation, fanout, spill, cancellation and nested callbacks. A universal Bloom filter was rejected after measured resident regressions. |

Tests are maintained in [M16ReadTests](../../tests/PumaDB.Tests/M16ReadTests.cs),
[CHECK tests](../../tests/PumaDB.Tests/M16CheckDependencyTests.cs),
[aggregate tests](../../tests/PumaDB.Tests/M16AggregateShortcutTests.cs),
[order tests](../../tests/PumaDB.Tests/M16OrderProofTests.cs),
[pushdown tests](../../tests/PumaDB.Tests/M16PushdownTests.cs) and
[join tests](../../tests/PumaDB.Tests/M16JoinTests.cs). The [architecture](../design/architecture.md)
describes ownership, fallback and execution boundaries.

Integration fixes remove negative-proof allocations, preserve window partition input
order, return virtual/derived iterators directly, and separate reverse-table and
special query iterators from common streaming. Full tests caught an extracted
reverse iterator borrowing a record before reading the encoding; that ordering was
corrected and tested before C14 qualification. Failed receipts remain in the log.

C14 also fixes an inherited range-plan error: skip-scan costing charged one seek
despite ten distinct prefixes. SQLite's `whereLoopAddBtreeIndex` includes that
multiplicity. Charging each prefix chooses the direct ordered covering index and
removes the temporary sort. Dropping that index still selects a correct skip-scan.
The six-case plan probe (`docs/performance/performance-m16-c14-range-plans.md`) retains before/after
plans and work totals; range/BETWEEN execution improves 75–80% there.

## Original 448 scenarios

Slowdown is managed median / pinned native median. Both reversed pairs must be
strictly below each threshold using unrounded values. Counts overlap, are unweighted,
and include every original ownership/diagnostic control. New probes do not change
this denominator. Follow-ups never replace an original full-run row.

| Cumulative threshold | Fresh pre-M16 C6 | Final C14 |
| --- | ---: | ---: |
| <1.2× | 154 / 448 | **154 / 448** |
| <1.6× | 229 / 448 | **227 / 448** |
| <2× | 279 / 448 | **279 / 448** |

At 1.2×, 280 scenarios are above in both pairs and 14 cross the threshold.
[All 448 rows and raw evidence](performance-m16-c14-qualification-scenarios.md) retain elapsed time, native slowdown, allocation and every flag.

| Original family | Cases | <1.2× / <1.6× / <2× | Time / ratio flags |
| --- | ---: | ---: | ---: |
| m1-codecs | 1 | 1 / 1 / 1 | 0 / 0 |
| m1-codecs-representative | 12 | 6 / 10 / 11 | 0 / 0 |
| m1-codecs-records | 16 | 16 / 16 / 16 | 0 / 0 |
| m1-codecs-values | 27 | 22 / 27 / 27 | 0 / 0 |
| m1-codecs-comparisons | 1 | 1 / 1 / 1 | 0 / 0 |
| m1-codecs-checksums | 12 | 10 / 12 / 12 | 0 / 0 |
| m2-vfs | 10 | 6 / 6 / 7 | 0 / 0 |
| m3-pager-basic | 5 | 0 / 3 / 5 | 0 / 0 |
| m3-savepoints | 1 | 1 / 1 / 1 | 0 / 0 |
| m3-pager | 13 | 8 / 9 / 12 | 0 / 1 |
| m4-btree | 6 | 4 / 5 / 6 | 0 / 0 |
| m4-indexes | 1 | 0 / 1 / 1 | 0 / 0 |
| m4-indexes-owned | 1 | 1 / 1 / 1 | 0 / 0 |
| m5-prepare | 44 | 12 / 31 / 36 | 0 / 0 |
| m6-execution | 7 | 7 / 7 / 7 | 0 / 0 |
| m7-dml | 10 | 10 / 10 / 10 | 0 / 0 |
| m7-dml-long | 7 | 7 / 7 / 7 | 0 / 0 |
| m7-maintenance | 5 | 5 / 5 / 5 | 0 / 0 |
| sql | 6 | 4 / 6 / 6 | 0 / 0 |
| queries | 38 | 4 / 7 / 10 | 0 / 0 |
| builtins | 60 | 4 / 11 / 22 | 0 / 0 |
| api | 14 | 4 / 6 / 11 | 0 / 0 |
| extensions | 39 | 2 / 12 / 16 | 0 / 0 |
| fts-maintenance | 12 | 0 / 0 / 2 | 0 / 0 |
| fts-lookup | 49 | 13 / 13 / 20 | 1 / 0 |
| fts-merge | 11 | 0 / 2 / 6 | 0 / 0 |
| parity-functions | 28 | 6 / 9 / 12 | 0 / 0 |
| parity-maintenance | 12 | 0 / 8 / 8 | 0 / 0 |

| Representative original scenario | Current slowdown × | Managed elapsed change % |
| --- | ---: | ---: |
| record_wide_numeric_encode_owned | 1.195 / 1.128 | 1.0 / 15.8 |
| record_wide_alternating_nulls_encode_owned | 1.091 / 1.113 | -10.8 / -0.9 |
| record_wide_numeric_decode_owned | 0.985 / 0.994 | -6.1 / 0.7 |
| database_shared_owner_churn | 1.744 / 1.790 | 1.4 / -2.4 |
| growing_wal_300_commits / NORMAL / native-default | 1.667 / 1.710 | -0.2 / 2.4 |
| growing_wal_300_commits / FULL / native-default | 1.389 / 1.224 | 7.1 / -4.7 |
| cursor_scan_copy_payload | 1.465 / 1.694 | 2.6 / 10.7 |
| integer_index_random_prefix_seek_copy_record | 1.416 / 1.438 | -2.2 / -0.5 |
| first_statement_long_tail / autocommit / preencoded_utf8 | 2.672 / 2.542 | 2.3 / -2.1 |
| prepared_primary_key_lookup | 1.096 / 1.070 | 2.8 / -1.7 |
| aggregate_callback | 2.526 / 2.510 | -2.8 / -0.1 |
| scalar_callback_scan | 1.671 / 1.641 | 1.0 / -0.1 |
| join / prepare | 7.755 / 7.497 | -3.6 / -1.3 |
| join / execute | 2.919 / 2.788 | -1.3 / -11.3 |
| left_join / execute | 4.142 / 4.293 | -4.4 / -3.4 |
| aggregate / execute | 2.196 / 2.254 | 1.8 / 1.3 |
| sort_top100 / execute | 2.744 / 2.867 | 2.0 / 2.5 |
| cte_materialized / execute | 2.005 / 2.156 | -11.1 / -9.7 |
| window_rank / execute | 1.586 / 1.500 | 4.7 / 4.7 |
| json_each / prepare | 9.827 / 10.387 | 2.5 / 4.3 |
| json_each / execute | 2.552 / 2.668 | -13.1 / -12.4 |
| json_tree / execute | 1.697 / 1.799 | -11.3 / -11.1 |
| median_unsorted / execute | 1.193 / 1.206 | 0.5 / 2.2 |
| median_table_scan / execute | 1.377 / 1.357 | 0.4 / 0.9 |
| median_expression / execute | 2.238 / 2.192 | 0.2 / -8.2 |
| median_covering_filtered / execute | 2.821 / 2.778 | -0.3 / 0.4 |
| percentiles_unsorted / execute | 0.704 / 0.695 | -0.7 / 1.1 |
| median_sliding_32 / execute | 0.668 / 0.669 | -0.5 / 0.7 |
| generated_stored_transfer | 1.329 / 1.371 | 9.8 / 5.8 |
| generated_transfer_no_index | 1.441 / 1.414 | 13.6 / 8.0 |
| vacuum_into_4096 | 2.203 / 2.446 | -2.0 / -0.1 |
| rtree / update-changing / memory / one batch transaction | 3.151 / 3.332 | 0.6 / 7.7 |
| rtree / insert / memory / one batch transaction | 2.773 / 2.744 | -8.3 / -6.6 |
| fts4 / insert / memory / one batch transaction | 4.826 / 4.722 | 1.6 / 0.5 |
| fts5 / insert / memory / one batch transaction | 8.933 / 8.849 | 1.5 / 1.3 |
| fts5 / rank-top10 / memory / one batch transaction | 1.619 / 1.604 | -4.1 / -4.6 |
| delete-threshold / memory | 3.590 / 3.408 | 2.6 / -18.1 |
| complete-16 / WAL/NORMAL | 2.433 / 2.553 | -0.6 / 0.3 |
| optimize / WAL/NORMAL | 2.408 / 2.730 | 6.0 / 14.0 |

## New M16 populations

The following complete cohorts preserve their own runtime, sizes, budgets and history.
Columns count both pairs below each cumulative threshold. “Flags” includes fresh
preparation where that profile measures it; individual flags are retained below.

| Cohort | Cases | <1.2× / <1.6× / <2× | Flagged identities |
| --- | ---: | ---: | ---: |
| reads (`docs/performance/performance-m16-c14-reads.md`) | 74 | 14 / 14 / 22 | 12 |
| default (`docs/performance/performance-m16-c14-default.md`) | 74 | 13 / 14 / 17 | 36 |
| scale-narrow (`docs/performance/performance-m16-c14-scale-narrow.md`) | 8 | 2 / 2 / 3 | 2 |
| scale-wide (`docs/performance/performance-m16-c14-scale-wide.md`) | 24 | 1 / 2 / 3 | 1 |
| spill (`docs/performance/performance-m16-c14-spill.md`) | 10 | 0 / 1 / 3 | 5 |
| small-spill (`docs/performance/performance-m16-c14-small-spill.md`) | 4 | 0 / 0 / 0 | 3 |
| wide (`docs/performance/performance-m16-c14-wide.md`) | 4 | 4 / 4 / 4 | 1 |
| wal (`docs/performance/performance-m16-c14-wal.md`) | 12 | 0 / 11 / 12 | 0 |
| retained (`docs/performance/performance-m16-c14-retained.md`) | 120 | 23 / 44 / 63 | 1 |
| default-retained (`docs/performance/performance-m16-c14-default-retained.md`) | 68 | 19 / 28 / 36 | 3 |
| startup8 (`docs/performance/performance-m16-c14-startup8.md`) | 8 | 0 / 0 / 2 | 0 |

The 74 read cases are 37 identities at 1k and 10k rows. Narrow/wide structural
aggregation adds 100k rows. The wide join uses 10k rows with 2 KiB unused payloads.
Spill probes use 64 KiB or 1 KiB per-operator budgets; native temporary storage stays
in memory, so these are resource-policy stress comparisons, not equal memory limits.
The 120 retained cases include query, maintenance, extensions, BLOB/concurrency,
merge completion and RTREE controls. Default-runtime 68-case history and the exact
original eight startup cases remain separate. Cold measurements in M16 are single
first executions and include history/JIT, not repeated startup medians.

| Representative M16 case | Before × | Current × | Managed elapsed change % | Before → current B/op |
| --- | ---: | ---: | ---: | ---: |
| count, 100,000 (scale-narrow) | 510.849 / 423.359 | 1.004 / 1.076 | -99.7 / -99.7 | 3,920 / 3,920 → 896 / 896 |
| clustered-count, 100,000 (scale-narrow) | 1,589.814 / 2,133.941 | 1.019 / 1.093 | -99.9 / -99.9 | 53,602,928 / 53,602,928 → 896 / 896 |
| count, 100,000 (scale-wide) | 445.183 / 433.235 | 0.930 / 1.004 | -99.7 / -99.7 | 3,920 / 3,920 → 896 / 896 |
| clustered-count, 100,000 (scale-wide) | 1,725.722 / 1,460.491 | 1.384 / 0.997 | -99.9 / -99.9 | 53,602,928 / 53,602,928 → 896 / 896 |
| max, 10,000 (reads) | 4,643.399 / 4,683.133 | 3.891 / 3.747 | -99.9 / -99.9 | 667,520 / 667,520 → 2,168 / 2,168 |
| min, 10,000 (reads) | 3,586.907 / 3,891.573 | 3.619 / 3.435 | -99.9 / -99.9 | 323,216 / 323,216 → 2,224 / 2,224 |
| prefix-max, 10,000 (reads) | 641.333 / 601.532 | 3.361 / 3.455 | -99.4 / -99.4 | 379,640 / 379,640 → 2,288 / 2,288 |
| residual-max, 10,000 (reads) | 208.510 / 213.648 | 2.142 / 2.151 | -99.0 / -99.0 | 59,720 / 59,720 → 2,480 / 2,480 |
| block-sort, 10,000 (reads) | 15.039 / 15.125 | 1.668 / 1.545 | -89.2 / -89.3 | 328,128 / 328,128 → 39,136 / 39,136 |
| block-offset, 10,000 (reads) | 11.462 / 11.009 | 1.767 / 1.666 | -85.2 / -84.9 | 409,920 / 409,920 → 120,928 / 120,928 |
| ordered-distinct, 10,000 (reads) | 376.402 / 397.091 | 2.609 / 2.683 | -99.4 / -99.3 | 180,408 / 180,408 → 3,368 / 3,368 |
| mixed-distinct, 10,000 (reads) | 7.131 / 7.131 | 5.006 / 5.391 | -30.9 / -25.7 | 182,088 / 182,088 → 180,288 / 180,288 |
| partial-not-null, 10,000 (reads) | 2,388.686 / 2,384.971 | 4.508 / 4.391 | -99.8 / -99.8 | 2,680 / 2,680 → 2,952 / 2,952 |
| union-pushdown, 10,000 (reads) | 9,931.267 / 9,849.745 | 7.851 / 7.896 | -99.9 / -99.9 | 5,608,760 / 5,608,760 → 9,016 / 9,016 |
| automatic-join, 10,000 (reads) | 1.641 / 1.579 | 0.869 / 0.926 | -46.9 / -42.0 | 16,360,872 / 16,360,872 → 4,677,144 / 4,677,144 |
| four-join, 10,000 (reads) | 1.644 / 1.645 | 0.742 / 0.789 | -54.5 / -51.8 | 11,872,202 / 11,872,202 → 4,511,872 / 4,511,872 |
| range, 10,000 (reads) | 20.648 / 19.636 | 4.616 / 4.612 | -76.9 / -77.2 | 7,584 / 7,584 → 3,392 / 3,392 |
| between, 10,000 (reads) | 21.600 / 19.904 | 4.141 / 4.025 | -80.2 / -79.8 | 7,584 / 7,584 → 3,392 / 3,392 |
| topk-control, 10,000 (reads) | 2.805 / 2.791 | 3.027 / 2.929 | 3.6 / 3.9 | 105,280 / 105,280 → 104,864 / 104,864 |
| aggregate-control, 10,000 (reads) | 1.778 / 1.767 | 1.681 / 1.895 | 0.1 / 7.4 | 3,792 / 3,792 → 3,800 / 3,800 |
| indexed-join, 10,000 (reads) | 4.767 / 4.458 | 4.344 / 4.344 | -9.4 / -0.1 | 16,240 / 16,240 → 15,208 / 15,208 |
| materialized, 10,000 (reads) | 2.490 / 2.069 | 1.865 / 1.895 | -25.0 / -5.6 | 3,067,352 / 3,067,352 → 3,066,856 / 3,066,856 |
| recursive-control, 10,000 (reads) | 3.141 / 3.279 | 2.853 / 2.823 | -13.7 / -11.1 | 44,968 / 44,968 → 39,504 / 39,504 |
| automatic-join, 10,000 (wide) | 25.260 / 24.961 | 1.087 / 1.084 | -95.7 / -95.7 | 725,304,350 / 725,304,548 → 4,677,144 / 4,677,144 |
| left-join, 10,000 (wide) | 25.269 / 25.484 | 1.126 / 1.140 | -95.6 / -95.6 | 725,305,538 / 725,304,288 → 4,677,144 / 4,677,144 |
| miss-join, 10,000 (wide) | 25.882 / 26.325 | 1.094 / 1.101 | -95.8 / -95.9 | 718,690,586 / 718,691,241 → 4,465,704 / 4,465,704 |
| four-join, 10,000 (wide) | 30.517 / 29.927 | 1.067 / 1.070 | -96.6 / -96.6 | 673,737,940 / 673,738,289 → 4,511,872 / 4,511,872 |

Literal early LIMIT/OFFSET joins have exceptionally small ratios because PumaDB
avoids an automatic-index build that SQLite performs in these fixtures. They are
retained in the full cohort, but do not establish general join parity. Large absolute
gains in partial sorting, DISTINCT and pushdown likewise leave fixed statement,
cursor and result-ownership overhead above 1.2× in many small queries.

## Preparation, first-row and write costs

These costs remain distinct from full prepared execution. Native and managed cold,
first-row and fresh prepare/finalize samples are all in the linked raw summaries.
The following rows use 1k fixtures; latency is in microseconds.

| Case | Before → current prepare µs | Before → current prepare B | Before → current first row µs | Current first-row × |
| --- | ---: | ---: | ---: | ---: |
| range | 2.545 / 2.630 → 3.735 / 3.054 | 5,128 / 5,128 → 5,248 / 5,248 | 5.024 / 4.894 → 0.842 / 0.734 | 8.564 / 7.606 |
| block-sort | 2.055 / 2.017 → 2.324 / 2.300 | 4,696 / 4,696 → 4,888 / 4,888 | 137.784 / 137.192 → 17.174 / 16.046 | 1.836 / 1.687 |
| ordered-distinct | 1.623 / 1.628 → 1.934 / 1.970 | 4,456 / 4,456 → 4,736 / 4,736 | 1.168 / 1.086 → 0.550 / 0.554 | 3.929 / 3.843 |
| mixed-distinct | 1.623 / 1.585 → 1.910 / 1.887 | 4,544 / 4,544 → 4,784 / 4,784 | 1.136 / 1.094 → 0.590 / 0.584 | 0.250 / 0.218 |
| union-pushdown | 4.760 / 4.797 → 7.442 / 7.221 | 12,408 / 12,408 → 16,848 / 16,848 | 50.358 / 47.802 → 1.362 / 1.322 | 14.731 / 13.913 |
| four-join | 150.129 / 151.186 → 113.955 / 120.649 | 103,464 / 103,464 → 76,080 / 76,080 | 351.666 / 348.902 → 169.980 / 185.284 | 1.047 / 1.133 |
| topk-control | 1.941 / 1.891 → 2.037 / 2.045 | 4,688 / 4,688 → 4,728 / 4,728 | 113.856 / 111.638 → 115.214 / 116.308 | 2.541 / 2.516 |

The WAL matrix measures affected/unaffected sixteen-CHECK updates and no-CHECK
controls, ordinary and prepared, separately under NORMAL and FULL. Close/checkpoint
exclusion and durability policy are unchanged. Allocation decreases for unaffected
and prepared updates, but ordinary affected updates still clone sixteen private
register frames; M16.11 retains that allocation target. M16.12 retains proof and
UNION rewrite preparation costs, including one-shot use.

| WAL contract | Before × | Current × | Managed elapsed change % | Before → current B/op |
| --- | ---: | ---: | ---: | ---: |
| unaffected / Normal / ordinary | 2.132 / 2.126 | 1.682 / 1.649 | -21.7 / -25.2 | 6,957 / 6,957 → 5,325 / 5,325 |
| affected / Normal / ordinary | 1.595 / 1.621 | 1.409 / 1.444 | -11.2 / -9.5 | 6,957 / 6,957 → 14,685 / 14,685 |
| control / Normal / ordinary | 1.588 / 1.528 | 1.532 / 1.537 | -4.3 / 1.2 | 4,989 / 4,989 → 4,981 / 4,981 |
| unaffected / Normal / prepared | 2.090 / 2.033 | 1.401 / 1.348 | -32.0 / -29.5 | 3,605 / 3,605 → 61 / 61 |
| affected / Normal / prepared | 1.992 / 2.131 | 1.509 / 1.490 | -29.1 / -31.0 | 3,605 / 3,605 → 61 / 61 |
| control / Normal / prepared | 1.379 / 1.341 | 1.502 / 1.455 | 4.4 / -4.5 | 61 / 61 → 61 / 61 |
| unaffected / Full / ordinary | 1.373 / 1.348 | 1.225 / 1.286 | -4.3 / -6.6 | 6,957 / 6,957 → 5,325 / 5,325 |
| affected / Full / ordinary | 1.254 / 1.266 | 1.229 / 1.212 | -1.7 / -6.2 | 6,957 / 6,957 → 14,685 / 14,685 |
| control / Full / ordinary | 1.259 / 1.204 | 1.317 / 1.241 | 0.7 / -7.8 | 4,989 / 4,989 → 4,981 / 4,981 |
| unaffected / Full / prepared | 1.421 / 1.328 | 1.307 / 1.213 | -7.8 / -10.8 | 3,605 / 3,605 → 61 / 61 |
| affected / Full / prepared | 1.373 / 1.319 | 1.254 / 1.209 | -8.5 / -9.6 | 3,605 / 3,605 → 61 / 61 |
| control / Full / prepared | 1.232 / 1.259 | 1.174 / 1.257 | -4.3 / 1.9 | 61 / 61 → 61 / 61 |

WAL/CHECK rows above are median per-operation batch timings, not commit percentiles.
The unchanged original pager harness also times 128 individual transactions after
growing each WAL. These separate latency diagnostics exclude open/setup/checkpoint/
close and keep fullfsync/PSOW contracts distinct; checkpoint samples are retained
separately in the original matrix. They do not replace complete batch measurements.

| Pager latency contract | Current p50 slowdown × | Current p95 slowdown × |
| --- | ---: | ---: |
| batch_16_pages / NORMAL / native-default | 0.972 / 0.977 | 0.967 / 0.980 |
| growing_wal_300_commits / NORMAL / native-default | 1.760 / 1.780 | 1.600 / 1.800 |
| growing_wal_3000_commits / NORMAL / native-default | 1.667 / 1.683 | 1.363 / 1.586 |
| batch_16_pages / FULL / native-default | 1.072 / 0.970 | 1.031 / 0.980 |
| growing_wal_300_commits / FULL / native-default | 1.376 / 1.307 | 1.133 / 1.358 |
| growing_wal_3000_commits / FULL / native-default | 1.746 / 1.255 | 1.935 / 1.211 |
| batch_16_pages / FULL / conservative-psow-0 | 0.980 / 0.985 | 0.974 / 0.935 |
| growing_wal_300_commits / FULL / conservative-psow-0 | 1.105 / 1.074 | 1.115 / 1.058 |
| growing_wal_3000_commits / FULL / conservative-psow-0 | 1.116 / 1.112 | 1.744 / 1.111 |

## Regression inventory and disposition

The mechanical flag is a >10% increase in managed time, native ratio or fresh prepare
in **both** independent pairs. A better native ratio does not excuse a managed-time
increase. A follow-up that does not repeat a flag narrows its interpretation without
replacing the original evidence. The table retains every flagged identity in the
final complete cohorts; individual family reports contain all unflagged controls.

| Cohort / identity | Time change % | Ratio change % | Prepare change % | Flags |
| --- | ---: | ---: | ---: | --- |
| qualification: growing_wal_3000_commits / FULL / native-default | -17.8 / 129.4 | 96.2 / 131.2 | — / — | ratio |
| qualification: rare-small | 14.9 / 13.6 | 0.5 / 5.5 | — / — | time |
| reads: range / 1000 / 0 / 16777216 | -75.1 / -76.8 | -77.1 / -75.4 | 46.8 / 16.1 | prepare |
| reads: block-sort / 1000 / 0 / 16777216 | -87.3 / -88.1 | -87.0 / -88.0 | 13.1 / 14.0 | prepare |
| reads: block-offset / 1000 / 0 / 16777216 | -67.5 / -67.7 | -67.1 / -68.3 | 10.2 / 15.4 | prepare |
| reads: ordered-distinct / 1000 / 0 / 16777216 | -94.1 / -94.0 | -93.8 / -94.0 | 19.2 / 21.0 | prepare |
| reads: union-pushdown / 1000 / 0 / 16777216 | -99.3 / -99.2 | -99.3 / -99.2 | 56.3 / 50.5 | prepare |
| reads: mixed-distinct / 1000 / 0 / 16777216 | -31.5 / -26.7 | -25.2 / -28.3 | 17.7 / 19.1 | prepare |
| reads: mixed-block / 1000 / 0 / 16777216 | -55.1 / -56.7 | -54.6 / -56.8 | 17.1 / 15.2 | prepare |
| reads: block-sort / 10000 / 0 / 16777216 | -89.2 / -89.3 | -88.9 / -89.8 | 15.6 / 13.1 | prepare |
| reads: ordered-distinct / 10000 / 0 / 16777216 | -99.4 / -99.3 | -99.3 / -99.3 | 13.5 / 19.8 | prepare |
| reads: union-pushdown / 10000 / 0 / 16777216 | -99.9 / -99.9 | -99.9 / -99.9 | 35.8 / 52.6 | prepare |
| reads: mixed-distinct / 10000 / 0 / 16777216 | -30.9 / -25.7 | -29.8 / -24.4 | 17.2 / 21.2 | prepare |
| reads: mixed-block / 10000 / 0 / 16777216 | -57.1 / -57.4 | -55.9 / -60.0 | 15.6 / 19.2 | prepare |
| default: union-pushdown / 1000 / 0 / 16777216 | -98.1 / -98.1 | -98.1 / -98.2 | 41.7 / 194.8 | prepare |
| default: partial-not-null / 1000 / 0 / 16777216 | -93.8 / -95.8 | -94.1 / -95.9 | 16.8 / 123.8 | prepare |
| default: max / 1000 / 0 / 16777216 | -96.4 / -96.5 | -96.3 / -96.5 | 13.4 / 90.7 | prepare |
| default: prefix-max / 1000 / 0 / 16777216 | -79.7 / -78.3 | -76.0 / -78.3 | 20.1 / 129.0 | prepare |
| default: residual-max / 1000 / 0 / 16777216 | -83.6 / -85.0 | -80.7 / -84.9 | 31.3 / 132.2 | prepare |
| default: aggregate-control / 1000 / 0 / 16777216 | 76.9 / 48.1 | 80.9 / 50.3 | -0.7 / 86.0 | time, ratio |
| default: topk-control / 1000 / 0 / 16777216 | -47.3 / 59.1 | -47.0 / 61.0 | 281.6 / 770.4 | prepare |
| default: automatic-join / 1000 / 0 / 16777216 | 29.1 / 12.6 | 30.3 / 13.3 | 415.8 / 393.9 | time, ratio, prepare |
| default: left-join / 1000 / 0 / 16777216 | -37.8 / -24.7 | -37.6 / -24.8 | 76.4 / 69.8 | prepare |
| default: indexed-join / 1000 / 0 / 16777216 | 95.9 / 107.8 | 97.6 / 106.8 | -3.4 / -12.4 | time, ratio |
| default: mixed-distinct / 1000 / 0 / 16777216 | 5.8 / 23.2 | 13.5 / 24.7 | 31.7 / 37.5 | ratio, prepare |
| default: mixed-block / 1000 / 0 / 16777216 | -32.1 / -36.5 | -33.4 / -37.4 | 23.4 / 26.8 | prepare |
| default: materialized / 1000 / 0 / 16777216 | 33.2 / 34.3 | 35.1 / 32.6 | 12.4 / 11.9 | time, ratio, prepare |
| default: recursive-control / 1000 / 0 / 16777216 | -7.8 / -9.3 | -6.8 / -8.5 | 11.9 / 11.1 | prepare |
| default: composite / 10000 / 0 / 16777216 | 201.2 / 196.4 | 191.9 / 215.4 | 30.6 / 25.5 | time, ratio, prepare |
| default: range / 10000 / 0 / 16777216 | -53.1 / -45.4 | -50.2 / -41.0 | 10.8 / 13.0 | prepare |
| default: derived / 10000 / 0 / 16777216 | 167.2 / 170.7 | 160.7 / 184.7 | 11.6 / 9.6 | time, ratio |
| default: clustered / 10000 / 0 / 16777216 | 268.7 / 265.2 | 244.1 / 282.1 | 14.6 / 14.0 | time, ratio, prepare |
| default: unique-distinct / 10000 / 0 / 16777216 | -32.4 / -33.0 | -37.0 / -29.0 | 20.7 / 24.3 | prepare |
| default: scalar-once / 10000 / 0 / 16777216 | -99.7 / -99.7 | -99.7 / -99.6 | 40.7 / 41.3 | prepare |
| default: count / 10000 / 0 / 16777216 | -99.6 / -99.6 | -99.6 / -99.6 | 63.3 / 53.7 | prepare |
| default: clustered-count / 10000 / 0 / 16777216 | -99.9 / -99.9 | -99.9 / -99.9 | 63.9 / 67.3 | prepare |
| default: block-sort / 10000 / 0 / 16777216 | -80.4 / -80.8 | -81.1 / -80.1 | 16.7 / 27.8 | prepare |
| default: block-offset / 10000 / 0 / 16777216 | -78.3 / -78.3 | -77.3 / -77.6 | 23.3 / 26.0 | prepare |
| default: ordered-distinct / 10000 / 0 / 16777216 | -97.3 / -97.3 | -97.4 / -97.5 | 38.2 / 39.9 | prepare |
| default: union-pushdown / 10000 / 0 / 16777216 | -99.8 / -99.8 | -99.8 / -99.8 | 115.1 / 84.6 | prepare |
| default: partial-not-null / 10000 / 0 / 16777216 | -99.6 / -99.7 | -99.6 / -99.6 | 16.4 / 15.5 | prepare |
| default: max / 10000 / 0 / 16777216 | -99.8 / -99.8 | -99.8 / -99.8 | 93.8 / 85.8 | prepare |
| default: min / 10000 / 0 / 16777216 | -99.8 / -99.8 | -99.8 / -99.8 | 81.6 / 76.8 | prepare |
| default: prefix-max / 10000 / 0 / 16777216 | -98.5 / -98.5 | -98.6 / -98.5 | 89.1 / 87.6 | prepare |
| default: residual-max / 10000 / 0 / 16777216 | -97.5 / -97.7 | -97.7 / -97.7 | 83.2 / 84.6 | prepare |
| default: aggregate-control / 10000 / 0 / 16777216 | 35.4 / 50.8 | 33.7 / 52.3 | 111.9 / 117.4 | time, ratio, prepare |
| default: mixed-distinct / 10000 / 0 / 16777216 | -8.6 / -12.0 | -10.0 / -12.5 | 31.9 / 34.7 | prepare |
| default: mixed-block / 10000 / 0 / 16777216 | -57.0 / -58.1 | -56.6 / -58.4 | 16.5 / 15.1 | prepare |
| default: materialized / 10000 / 0 / 16777216 | -9.5 / -12.7 | -11.7 / -12.4 | 18.9 / 17.2 | prepare |
| default: recursive-control / 10000 / 0 / 16777216 | 23.9 / 23.1 | 22.9 / 28.1 | 26.1 / 28.3 | time, ratio, prepare |
| scale-narrow: scalar-once / 100000 / 0 / 16777216 | -100.0 / -100.0 | -100.0 / -100.0 | 18.1 / 17.6 | prepare |
| scale-narrow: min / 100000 / 0 / 16777216 | -100.0 / -100.0 | -100.0 / -100.0 | 12.6 / 10.0 | prepare |
| scale-wide: scalar-once / 1000 / 256 / 16777216 | -97.7 / -97.8 | -97.8 / -97.7 | 14.3 / 13.8 | prepare |
| spill: block-sort / 1000 / 128 / 65536 | -88.4 / -89.6 | -88.6 / -90.0 | 28.8 / 30.3 | prepare |
| spill: block-offset / 1000 / 128 / 65536 | -69.0 / -68.1 | -69.3 / -72.8 | 16.0 / 32.3 | prepare |
| spill: ordered-distinct / 1000 / 128 / 65536 | -94.0 / -93.3 | -94.1 / -94.1 | 20.8 / 38.2 | prepare |
| spill: mixed-distinct / 1000 / 128 / 65536 | -31.0 / -32.7 | -30.7 / -35.3 | 18.4 / 19.4 | prepare |
| spill: mixed-block / 1000 / 128 / 65536 | -56.4 / -57.9 | -57.3 / -57.8 | 14.1 / 15.1 | prepare |
| small-spill: block-sort / 1000 / 128 / 1024 | -11.9 / -17.0 | -23.8 / -19.8 | 26.5 / 17.2 | prepare |
| small-spill: block-offset / 1000 / 128 / 1024 | -77.1 / -76.4 | -77.1 / -75.9 | 12.7 / 15.2 | prepare |
| small-spill: mixed-block / 1000 / 128 / 1024 | -78.3 / -78.9 | -78.6 / -79.4 | 32.3 / 23.8 | prepare |
| wide: left-join / 10000 / 2048 / 16777216 | -95.6 / -95.6 | -95.5 / -95.5 | 15.8 / 13.0 | prepare |
| retained: skewed5_changing | -4.1 / -8.1 | 22.0 / 16.0 | — / — | ratio |
| default-retained: fts4_lookup_token19990 | 11.4 / 123.4 | -36.7 / -6.6 | — / — | time |
| default-retained: fts4_large_update | -1.7 / -15.0 | 15.4 / 13.5 | — / — | ratio |
| default-retained: large_sort_budget16777216 | 10.6 / 3.4 | 15.0 / 11.5 | — / — | ratio |

The 62-case original-family follow-up (`docs/performance/performance-m16-c14-controls-scenarios.md`)
repeats neither original flag and has no repeated time/ratio flag. Cold `rare-small`
changes −3.7/−8.1%, at 3.178/2.757×, with allocation falling from 54,760 to 51,736 B.
FULL 3,000-commit WAL changes +10.8/−9.9%, at 1.146/1.072×; allocation remains
80.451 B/commit. Its original batch samples range from 123 to 576 ms on the current
engine, and a separately sampled transaction contains a 291 ms stall. WAL production
changes in this batch are diagnostic calls removed from ordinary IL; sync/checkpoint
policies are identical. This supports treating the original result as unresolved
run variation, without discarding it or claiming that storage tails are solved.

The 74-case untiered read cohort has **no repeated execution-time or ratio flag**.
Its twelve flags are preparation costs. Scale, spill and wide-join execution also
have no repeated time/ratio flag. The previously confirmed 10k top-K increase
(+13–14% at C12) falls to **+3.6/+3.9%** after the iterator changes. The original
448 top-100 control changes +2.0/+2.5%. Range/BETWEEN execution improves 77–80%;
the plan probe reduces range allocation from 7,584 to 3,392 B/op and history-wide
sort counts from 502/102 at 1k/10k to zero. The selected direct-order proof still
costs 120 extra B/prepare. This and the order/DISTINCT/UNION preparation costs remain
explicit M16.12 targets, not execution gains counted against preparation losses.

The short **default-runtime 74-case cohort retains 36 flagged identities**, including
preparation. Its large elapsed increases include aggregate/indexed/materialized and
small lookup controls. The 26-case longer-history diagnostic (`docs/performance/performance-m16-c14-default-history.md`)
uses 100 query warmup batches, 2,000 additional prepare/finalize operations and JIT
counters outside timing. At 10k rows, aggregation changes +3.6/+3.3% and indexed
join −8.5/−7.0%. However, the clustered lookup remains **+38.7/+20.5%**, at
5.428/4.903×, and four preparation flags remain, including top-K. Longer history
does not remove every cost or qualify the original startup contract.

The 20-case control-history diagnostic (`docs/performance/performance-m16-c14-default-control-history.md`)
keeps the original three warmup batches but omits preceding COUNT/extremum/pushdown
work. The 10k composite change drops from +201/+196% in the complete cohort to
+6.3/−1.9%; indexed join changes −0.2/−2.6%. This is consistent with the old full
COUNT/extremum scans incidentally warming shared query code before later controls.
It is not proof that all overhead is compilation: 1k automatic join still changes
+50.1/+18.9%, and materialization +10.9/+12.7%; two preparation flags remain.
Process JIT counters do not measure time spent executing Tier0 code. M16.12 retains
method-shape, tiering and fixed-cost investigation with both original histories intact.

The 120 retained cases have no repeated managed-time flag. The skewed-5D native-ratio
flag accompanies −4.1/−8.1% managed time and does not repeat in the
52-case extension follow-up (`docs/performance/performance-m16-c14-retained-confirmation.md`).
That follow-up exposes time flags for NEAR, AND, warm AND, OR and managed-written
reverse seek, plus a contentless-delete ratio flag. Reverse-seek geometry is identical
in every sample (1,826 leaves, 929,931 index bytes, no doclist index), allocation
falls from 197,024 to 186,136 B, and native time also rises substantially. The
six-case isolated follow-up (`docs/performance/performance-m16-c14-fts-focused.md`) repeats none of
these flags: reverse seek changes −1.1/−59.5% and contentless delete −0.8/+2.5%.
Some individual pairs still vary widely; isolation narrows the diagnosis without
replacing the full-family history or establishing universal regression freedom.

The broader default cohort flags FTS4 token elapsed time, FTS4 update native ratio
and a resident-sort native ratio. The 68-case same-cohort repeat (`docs/performance/performance-m16-c14-default-retained-confirmation.md`)
repeats none of those three, but flags a cold OR ratio with elapsed change
+21.9/−49.1%. The four-case isolated control (`docs/performance/performance-m16-c14-default-isolated.md`)
has no repeated flag. The exact original eight startup cases have no repeated flag,
while remaining above their numerical targets. Default complete-phrase consumption
costs **27.95/30.58 ms**, at **15.721/16.972×**, versus 30.02/28.76 ms in fresh C6.
The inherited pre-streaming comparison was about 18 ms; that obligation remains open,
along with contentless-delete collection history and denser-leaf seek costs.

Follow-ups have separate populations and never alter the original 448 counts:

| Follow-up | Cases | <1.2× / <1.6× / <2× | Flagged identities |
| --- | ---: | ---: | ---: |
| controls (`docs/performance/performance-m16-c14-controls-scenarios.md`) | 62 | 22 / 23 / 36 | 0 |
| retained-confirmation (`docs/performance/performance-m16-c14-retained-confirmation.md`) | 52 | 12 / 21 / 23 | 6 |
| default-retained-confirmation (`docs/performance/performance-m16-c14-default-retained-confirmation.md`) | 68 | 18 / 26 / 35 | 1 |
| default-history (`docs/performance/performance-m16-c14-default-history.md`) | 26 | 2 / 4 / 7 | 5 |
| default-control-history (`docs/performance/performance-m16-c14-default-control-history.md`) | 20 | 1 / 3 / 3 | 4 |
| fts-focused (`docs/performance/performance-m16-c14-fts-focused.md`) | 6 | 3 / 6 / 6 | 0 |
| default-isolated (`docs/performance/performance-m16-c14-default-isolated.md`) | 4 | 0 / 0 / 2 | 0 |

The first isolated FTS attempt selected the coverage family despite having no coverage
cases. The runner rejected the empty population; its two extension receipts and empty
output remain explicitly incomplete (`benchmarks/results/m16-c14-fts-isolated-incomplete.json`).
The corrected six-case `fts-focused` run above is the completed comparison.

## Work attribution and remaining targets

All thirteen final work profiles (`benchmarks/results/m16-c14-work-manifest.json`)
complete on the same C14 source, using instrumented engine `66ddbafb`; clean timing
uses `7158cf5c`. The build receipt (`benchmarks/results/m16-c14-work-build.json`)
records the separate compile symbols and zero-warning/error build. The
[implementation log](performance-m16-read-transfers.md#optional-work-attribution)
defines counter scope and preserves C12 independently. Counts include setup,
preparation, warmups, nested execution and disposal; they are not native VM-step
equivalents. Conditional calls and arguments disappear from ordinary Release IL,
verified by the passing diagnostics test. No instrumented elapsed result contributes
to acceptance timing.

| Final instrumented profile | Process totals |
| --- | --- |
| COUNT, 1k | 2,008 page entries; 19 general record decodes from setup/metadata; no row scan |
| MAX, 1k | 502 seeks, including cold/warm/full runs and early reset |
| Block-sort LIMIT 3 | 6,526 sorter admissions; 50,702 input steps, including lookahead |
| Ordered DISTINCT LIMIT 3 | 1,504 seeks/outputs, with no set admissions |
| Unaffected / affected CHECK | 0 / 501 evaluated CHECKs; 1,002 private-memory WAL append attempts each |
| Automatic join | 502,000 admissions; 64,256,000 estimated payload bytes, 128 B/admission |
| Four-table prepare | 14,529 PlanAccess calls across 501 preparations: 29 per prepare |
| WAL/CHECK matrix | 10,464 append attempts and 37,056 evaluated CHECKs, including setup |
| Pending FTS update | 358,074 logical posting bytes admitted |
| RTREE mutation | 31,478,776 node-body bytes loaded on cache misses |
| Merge matrix | 6,140,664 FTS5 leaf-body bytes emitted before shadow writes |

The Bloom experiment (`benchmarks/results/m16-bloom-experiment.json`) remains
separate: small resident cases become 6–25% slower, while 10k probes with 90% misses
improve 38% resident and 51% spilled, including build. There are 130 false positives
among 9,000 misses. No filter is enabled in production; future adaptive admission
must charge build/memory cost and retain authoritative exact comparisons.

Remaining work is explicit in [M16.6–M16.15](../archive/todo-m0-m17-2026-10-21.md#m166--fuse-pure-numeric-work-and-bound-temporary-registers):
typed numeric/row-frame work; bounded grouping; fixed query/prepare costs; CHECK frame
allocation; adaptive long miss-heavy join filters; full SQL/tail and JSON ownership;
FTS cold/complete scans and pending/merge state; RTREE mutation; and pager/cache costs.
Deserialize's replacement pager still needs to preserve storage/cache options; these
benchmarks set and verify the live cache pragma instead. The inherited default-runtime
complete-phrase, contentless-delete/GC-history and denser-leaf obligations remain open.
No common case has been relabelled uncommon to close a numerical gate.

Reproduce each cohort with the exact configuration in its hashed manifest, using
[run-m16.py](../../tools/run-m16.py), [run-m15-foundations.py](../../tools/run-m15-foundations.py)
or [run-m15-query-diagnostics.py](../../tools/run-m15-query-diagnostics.py). Use a new
prefix to preserve existing evidence, run one CPU job at a time, and use the frozen
engine/harness pair. [report-m16-evidence.py](../../tools/report-m16-evidence.py)
verifies the final receipts, source and skipped-test identities without rewriting raw data.

