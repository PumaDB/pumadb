# M13 release performance evidence

The 28-case recurring set runs twice on each available host, with seven alternating
native/managed pairs per process after intentional warmup. All measured engines
are the exact **packaged PumaDB.dll**. On macOS this is also the M12-qualified
binary; Windows/Linux additionally compare it with their source-identical local
builds. Production source is unchanged. No engine optimization is claimed here.

The full 448-case inventory below is **retained M12 evidence**, not a new 448-case
run. The recurring set is a separate regression watchlist and never replaces those
identities or changes their denominator. Filtered query/extension histories are
new baselines; full SQL/indexed-write family histories remain comparable.

Ratios are managed/native median elapsed time, separately by host and mode.
Native batches execute in C through thin adapters; these are not standalone
native process startup measurements. All original fixture/checksum validation,
cache/page/mmap, compiler and checkpoint settings remain in the raw reports and
hash manifests. Prepared execution excludes prepare; reads are warm. Writes
include their stated transaction/commit boundary and exclude later checkpoints.
Default-tiered startup, cold FTS and standalone-native histories remain separately
labelled in the linked M15–M17 evidence; untiered steady-state numbers cannot
establish those targets. AOT deployment checks establish functionality, not
measured AOT throughput parity.

## Original 448 scenarios

Strict cumulative counts require both unrounded ratios below the threshold.
Windows has 447 measured plus one unsupported native HAS_MOVED identity; the
unavailable case never passes. Counts overlap and are not frequency weighted.

| Threshold | macOS / 448 | Windows / 448 | Ubuntu VM / 448 |
| --- | --- | --- | --- |
| <1.0× | 81 | 74 | 69 |
| <1.2× | 183 | 131 | 111 |
| <1.6× | 261 | 224 | 203 |
| <2.0× | 346 | 312 | 256 |
| <5.0× | 440 | 441 | 432 |

## Fresh common-operation measurements

Two independent ratios per row.

| Host | Workload / mode | Slowdown pair |
| --- | --- | --- |
| macos | prepare_finalize / NORMAL | 1.102× / 1.063× |
| macos | prepared_primary_key_lookup / NORMAL | 1.040× / 1.079× |
| macos | batched_insert / NORMAL | 1.162× / 1.201× |
| macos | batched_insert / FULL | 1.164× / 1.043× |
| macos | single_insert_commits / NORMAL | 1.451× / 1.477× |
| macos | single_insert_commits / FULL | 1.208× / 1.178× |
| windows | prepare_finalize / NORMAL | 1.053× / 1.035× |
| windows | prepared_primary_key_lookup / NORMAL | 1.255× / 1.263× |
| windows | batched_insert / NORMAL | 1.048× / 1.224× |
| windows | batched_insert / FULL | 1.156× / 1.177× |
| windows | single_insert_commits / NORMAL | 1.806× / 1.809× |
| windows | single_insert_commits / FULL | 1.194× / 1.189× |
| linux | prepare_finalize / NORMAL | 0.881× / 0.884× |
| linux | prepared_primary_key_lookup / NORMAL | 1.249× / 1.263× |
| linux | batched_insert / NORMAL | 1.131× / 1.241× |
| linux | batched_insert / FULL | 1.312× / 1.174× |
| linux | single_insert_commits / NORMAL | 1.342× / 1.525× |
| linux | single_insert_commits / FULL | 1.246× / 1.228× |

## Noise and regression budget

| Host | Median within-process managed MAD | Largest MAD | Repeated ratio investigation trigger | Common/indexed candidates vs M12 |
| --- | --- | --- | --- | --- |
| macos | 1.00% | 13.06% | >10% | 0 |
| windows | 0.66% | 25.44% | >10% | 0 |
| linux | 0.67% | 14.03% | >30% | 0 |

MAD is median absolute deviation divided by the sample median. A repeated ratio
increase above 10% on macOS/Windows, or 30% on the lower-priority Linux host,
requires a matched confirmation and native/managed time analysis. Shared CI is
informational. A single noisy sample, faster/slower native reference or a
different workload history is not an attributed regression. Preserve raw flags
and rejected pilots. Allocation/GC and first-row/commit tails must also be
reviewed when changing ownership, caches, batching or durability. The existing
M12 Windows numeric-affinity timing watchpoint remains open.

The first exact-package Windows sweep had one point-lookup observation at
**1.527×** (2.9450 ms managed / 1.9282 ms native for 10,000 lookups), alongside
**1.212×** in its other process. An unchanged-binary full 28-case confirmation
returned **1.255 / 1.263×**, with no repeated >10% candidate against the initial
workspace watchlist. The confirmation supplies the Windows rows in this report;
the first sweep and the outlier remain in the machine-readable summary and raw
reports. This is a nonrepeating observation, not proof of a particular noise cause.
Linux's exact-package comparison has no repeated >30% candidate. All three
common/indexed families have no repeated platform-threshold ratio candidate
against their M12 full-family histories.

Release goals: protect these common cases below 2× in both repeats while reducing
them toward <1.2×; investigate every repeated comparable regression even below
2×. Long indexed-write cases above 2× and FTS/query misses remain explicit future
targets. A preview package is allowed with documented performance gaps; it is
not acceptance of the overall <1.2× goal. Do not relax workload semantics or
discard inconvenient cases to meet a number.

## Actual transaction tails and checkpoint-inclusive companion

Retained M12 pager evidence for 300 one-page commits, native-default PSOW, 128
separately clocked transactions after growing the WAL. These are storage-layer
diagnostics, not SQL statement latency. The diagnostic uses native then managed;
its fixed order is explicit. Inclusive ratios use the median of each foreground
sample plus its subsequent TRUNCATE checkpoint. Other pager/PSOW controls and all
raw distributions remain in the linked source reports.

| Host | Mode | Run | Native p50 / p95 ms | Managed p50 / p95 ms | p50 / p95 × | Checkpoint-inclusive × | Native / managed WAL bytes |
| --- | --- | --- | --- | --- | --- | --- | --- |
| macos | NORMAL | 1 | 0.00500 / 0.00600 | 0.00880 / 0.00950 | 1.760 / 1.583 | 1.612 | 1236032 / 1236032 |
| macos | FULL | 1 | 0.02800 / 0.03300 | 0.03590 / 0.04620 | 1.282 / 1.400 | 1.289 | 1236032 / 2472032 |
| macos | NORMAL | 2 | 0.00500 / 0.00700 | 0.00940 / 0.01280 | 1.880 / 1.829 | 1.621 | 1236032 / 1236032 |
| macos | FULL | 2 | 0.02600 / 0.03500 | 0.04030 / 0.04370 | 1.550 / 1.249 | 1.233 | 1236032 / 2472032 |
| windows | NORMAL | 1 | 0.00850 / 0.01650 | 0.03040 / 0.04160 | 3.576 / 2.521 | 2.549 | 1236032 / 1236032 |
| windows | FULL | 1 | 0.23980 / 0.28140 | 0.31140 / 0.35950 | 1.299 / 1.278 | 1.283 | 1236032 / 2472032 |
| windows | NORMAL | 2 | 0.00870 / 0.02430 | 0.03000 / 0.04200 | 3.448 / 1.728 | 2.477 | 1236032 / 1236032 |
| windows | FULL | 2 | 0.24250 / 0.31100 | 0.30720 / 0.34090 | 1.267 / 1.096 | 1.272 | 1236032 / 2472032 |
| linux | NORMAL | 1 | 0.01701 / 0.02275 | 0.02690 / 0.03350 | 1.582 / 1.473 | 1.198 | 1236032 / 1236032 |
| linux | FULL | 1 | 1.95623 / 2.90392 | 2.16970 / 3.67510 | 1.109 / 1.266 | 1.119 | 1236032 / 2472032 |
| linux | NORMAL | 2 | 0.02392 / 0.03015 | 0.02740 / 0.04260 | 1.145 / 1.413 | 1.288 | 1236032 / 1236032 |
| linux | FULL | 2 | 0.82839 / 1.79836 | 1.15000 / 2.45640 | 1.388 / 1.366 | 0.941 | 1236032 / 2472032 |

I/O call/byte counts, GC pauses, FTS retained charges, first-row/completion tails
and merge endpoints are recorded in the [M17 FTS metrics](performance-m17-fts-c16-metrics.md),
[M17 late qualification](performance-m17-late.md), and
[M16 work attribution](performance-m16-tail-c10-work.md). They are historical
instrumented controls, not measurements added to the new uninstrumented timing.
No missing native allocation/I/O-time value is treated as zero. The
[benchmark guide](../../benchmarks/README.md) keeps standalone native baselines
separate from managed-host/C-batch and per-call P/Invoke diagnostics.

## All 28 recurring cases, by host

Values separated by `/` are the two independent runs. Times are milliseconds
per original batch; allocations are managed bytes per operation. MAD columns
describe batch dispersion, not p50/p95 transaction latency. Per-sample GC counts,
allocation arrays, SQL/fixture checks and raw native/managed samples are retained
in each report referenced by the machine-readable summary (`benchmarks/results/m13-performance-summary.json`).

| Host | Scenario / phase / mode | Native ms | Managed ms | Slowdown × | Managed B/op | Managed MAD % |
| --- | --- | --- | --- | --- | --- | --- |
| macos | prepare_finalize / NORMAL | 1.015 / 1.035 | 1.118 / 1.101 | 1.102 / 1.063 | 1480.0 / 1480.0 | 3.50 / 4.22 |
| macos | prepared_primary_key_lookup / NORMAL | 1.663 / 1.572 | 1.729 / 1.697 | 1.040 / 1.079 | 0.2 / 0.2 | 1.15 / 1.21 |
| macos | batched_insert / NORMAL | 0.196 / 0.190 | 0.227 / 0.228 | 1.162 / 1.201 | 27.2 / 27.2 | 11.10 / 8.17 |
| macos | batched_insert / FULL | 0.224 / 0.228 | 0.261 / 0.238 | 1.164 / 1.043 | 27.2 / 27.2 | 2.84 / 1.18 |
| macos | single_insert_commits / NORMAL | 0.573 / 0.565 | 0.832 / 0.834 | 1.451 / 1.477 | 86.3 / 86.3 | 1.92 / 1.75 |
| macos | single_insert_commits / FULL | 3.180 / 3.429 | 3.840 / 4.038 | 1.208 / 1.178 | 86.3 / 86.3 | 2.75 / 4.18 |
| macos | indexed_update_same_rowid / NORMAL | 33.704 / 34.397 | 35.963 / 38.777 | 1.067 / 1.127 | 0.0 / 0.0 | 0.07 / 4.23 |
| macos | indexed_update_changed_rowid / NORMAL | 40.641 / 41.096 | 47.728 / 47.859 | 1.174 / 1.165 | 0.0 / 0.0 | 0.52 / 0.19 |
| macos | indexed_update_interior_pages / NORMAL | 46.474 / 47.231 | 48.982 / 49.618 | 1.054 / 1.051 | 97.4 / 97.4 | 0.92 / 0.24 |
| macos | indexed_update_moving_rowids / NORMAL | 63.605 / 64.641 | 64.408 / 64.503 | 1.013 / 0.998 | 225.3 / 225.3 | 0.53 / 0.34 |
| macos | indexed_update_all_values_changed / NORMAL | 33.472 / 34.114 | 35.972 / 36.352 | 1.075 / 1.066 | 0.0 / 0.0 | 1.00 / 0.10 |
| macos | indexed_update_interior_all_values_changed / NORMAL | 46.789 / 47.524 | 51.043 / 51.274 | 1.091 / 1.079 | 104.8 / 104.8 | 0.48 / 0.35 |
| macos | update_with_unaffected_index / NORMAL | 20.094 / 20.375 | 24.399 / 24.656 | 1.214 / 1.210 | 0.0 / 0.0 | 1.07 / 0.55 |
| macos | scan / prepare | 0.151 / 0.156 | 0.238 / 0.232 | 1.576 / 1.488 | 2360.0 / 2360.0 | 0.55 / 1.81 |
| macos | scan / execute | 1.200 / 1.266 | 0.930 / 0.936 | 0.775 / 0.740 | 0.0 / 0.0 | 1.37 / 0.43 |
| macos | aggregate / prepare | 0.318 / 0.300 | 0.767 / 0.812 | 2.411 / 2.701 | 6928.0 / 6928.0 | 2.41 / 7.58 |
| macos | aggregate / execute | 0.348 / 0.342 | 0.592 / 0.599 | 1.704 / 1.753 | 30920.0 / 30920.0 | 0.69 / 1.79 |
| macos | sort_top100 / prepare | 0.238 / 0.231 | 0.435 / 0.430 | 1.831 / 1.865 | 4288.0 / 4288.0 | 13.06 / 4.16 |
| macos | sort_top100 / execute | 0.634 / 0.618 | 1.210 / 1.183 | 1.909 / 1.914 | 23592.0 / 23592.0 | 0.26 / 0.74 |
| macos | join / prepare | 0.343 / 0.343 | 1.354 / 1.347 | 3.947 / 3.934 | 13240.0 / 13240.0 | 1.09 / 1.26 |
| macos | join / execute | 0.238 / 0.237 | 0.539 / 0.604 | 2.261 / 2.549 | 126976.0 / 126976.0 | 0.09 / 0.31 |
| macos | fts4 / term / memory | 4.542 / 4.539 | 8.455 / 8.399 | 1.862 / 1.850 | 5443.1 / 5443.1 | 0.94 / 0.74 |
| macos | fts4 / update-changing / memory | 1.547 / 1.543 | 1.507 / 1.495 | 0.974 / 0.969 | 9692.0 / 9692.0 | 0.84 / 0.30 |
| macos | fts5 / term / memory | 3.709 / 3.750 | 9.710 / 9.770 | 2.618 / 2.605 | 8644.0 / 8644.0 | 0.40 / 0.35 |
| macos | fts5 / update-changing / memory | 1.328 / 1.352 | 1.474 / 1.454 | 1.110 / 1.076 | 9386.2 / 9386.2 | 1.20 / 0.90 |
| macos | rtree / range / memory | 2.354 / 2.320 | 4.465 / 4.380 | 1.897 / 1.888 | 3682.6 / 3682.6 | 1.00 / 3.70 |
| macos | rtree / point / memory | 4.528 / 4.448 | 8.529 / 8.368 | 1.884 / 1.881 | 2808.2 / 2808.2 | 1.20 / 1.31 |
| macos | rtree / update-changing / memory | 0.527 / 0.514 | 0.816 / 0.819 | 1.548 / 1.592 | 3769.6 / 3769.6 | 0.75 / 0.26 |
| windows | prepare_finalize / NORMAL | 1.649 / 1.667 | 1.737 / 1.725 | 1.053 / 1.035 | 1480.0 / 1480.0 | 4.59 / 3.04 |
| windows | prepared_primary_key_lookup / NORMAL | 1.927 / 1.816 | 2.418 / 2.294 | 1.255 / 1.263 | 0.2 / 0.2 | 1.42 / 1.74 |
| windows | batched_insert / NORMAL | 0.914 / 0.825 | 0.959 / 1.010 | 1.048 / 1.224 | 27.7 / 27.7 | 6.89 / 8.20 |
| windows | batched_insert / FULL | 1.089 / 1.095 | 1.259 / 1.289 | 1.156 / 1.177 | 27.7 / 27.7 | 5.02 / 3.82 |
| windows | single_insert_commits / NORMAL | 1.804 / 1.701 | 3.259 / 3.077 | 1.806 / 1.809 | 328.3 / 328.3 | 1.77 / 1.94 |
| windows | single_insert_commits / FULL | 29.937 / 27.901 | 35.758 / 33.165 | 1.194 / 1.189 | 328.3 / 328.3 | 5.17 / 2.09 |
| windows | indexed_update_same_rowid / NORMAL | 45.727 / 46.090 | 79.237 / 78.655 | 1.733 / 1.707 | 0.0 / 0.0 | 0.20 / 0.42 |
| windows | indexed_update_changed_rowid / NORMAL | 57.573 / 65.143 | 94.992 / 95.680 | 1.650 / 1.469 | 0.0 / 0.0 | 0.17 / 0.11 |
| windows | indexed_update_interior_pages / NORMAL | 67.965 / 67.908 | 107.857 / 108.070 | 1.587 / 1.591 | 97.4 / 97.4 | 2.47 / 2.56 |
| windows | indexed_update_moving_rowids / NORMAL | 94.416 / 94.265 | 132.536 / 132.081 | 1.404 / 1.401 | 225.3 / 225.3 | 0.44 / 0.15 |
| windows | indexed_update_all_values_changed / NORMAL | 46.155 / 46.296 | 79.591 / 78.759 | 1.724 / 1.701 | 0.0 / 0.0 | 0.11 / 0.33 |
| windows | indexed_update_interior_all_values_changed / NORMAL | 68.279 / 68.314 | 108.870 / 110.608 | 1.594 / 1.619 | 104.8 / 104.8 | 0.12 / 0.28 |
| windows | update_with_unaffected_index / NORMAL | 20.346 / 20.594 | 47.964 / 47.216 | 2.357 / 2.293 | 0.0 / 0.0 | 0.73 / 0.20 |
| windows | scan / prepare | 0.265 / 0.260 | 0.496 / 0.530 | 1.873 / 2.036 | 2360.0 / 2360.0 | 0.95 / 3.94 |
| windows | scan / execute | 1.454 / 1.430 | 1.318 / 1.315 | 0.907 / 0.920 | 0.0 / 0.0 | 0.46 / 0.03 |
| windows | aggregate / prepare | 0.497 / 0.498 | 1.143 / 1.196 | 2.301 / 2.401 | 6928.0 / 6928.0 | 1.40 / 4.93 |
| windows | aggregate / execute | 0.555 / 0.553 | 1.124 / 1.156 | 2.024 / 2.089 | 30920.0 / 30920.0 | 0.07 / 0.47 |
| windows | sort_top100 / prepare | 0.392 / 0.391 | 0.925 / 0.913 | 2.363 / 2.335 | 4288.0 / 4288.0 | 25.29 / 25.44 |
| windows | sort_top100 / execute | 0.867 / 0.880 | 1.911 / 1.906 | 2.204 / 2.165 | 23592.0 / 23592.0 | 0.16 / 0.43 |
| windows | join / prepare | 0.565 / 0.576 | 1.833 / 1.818 | 3.246 / 3.153 | 13240.0 / 13240.0 | 1.06 / 1.64 |
| windows | join / execute | 0.255 / 0.244 | 0.859 / 0.863 | 3.371 / 3.532 | 126976.0 / 126976.0 | 0.56 / 0.15 |
| windows | fts4 / term / memory | 6.893 / 6.929 | 11.385 / 13.891 | 1.652 / 2.005 | 5443.1 / 5443.1 | 0.29 / 0.15 |
| windows | fts4 / update-changing / memory | 2.128 / 2.108 | 2.309 / 2.293 | 1.085 / 1.088 | 9692.0 / 9692.0 | 0.57 / 0.55 |
| windows | fts5 / term / memory | 6.664 / 6.667 | 12.534 / 15.069 | 1.881 / 2.260 | 8644.0 / 8644.0 | 0.32 / 0.22 |
| windows | fts5 / update-changing / memory | 1.983 / 1.991 | 2.259 / 2.220 | 1.139 / 1.115 | 9386.2 / 9386.2 | 0.65 / 0.40 |
| windows | rtree / range / memory | 2.935 / 3.104 | 6.770 / 6.689 | 2.307 / 2.155 | 3682.6 / 3682.6 | 1.18 / 2.30 |
| windows | rtree / point / memory | 6.440 / 6.467 | 13.424 / 12.901 | 2.085 / 1.995 | 2808.2 / 2808.2 | 0.91 / 0.68 |
| windows | rtree / update-changing / memory | 0.751 / 0.743 | 1.235 / 1.229 | 1.645 / 1.655 | 3769.6 / 3769.6 | 0.45 / 1.70 |
| linux | prepare_finalize / NORMAL | 6.157 / 6.074 | 5.422 / 5.368 | 0.881 / 0.884 | 1480.0 / 1480.0 | 3.07 / 2.97 |
| linux | prepared_primary_key_lookup / NORMAL | 4.952 / 4.908 | 6.186 / 6.200 | 1.249 / 1.263 | 0.2 / 0.2 | 0.96 / 0.21 |
| linux | batched_insert / NORMAL | 2.653 / 1.555 | 3.002 / 1.929 | 1.131 / 1.241 | 27.1 / 27.1 | 4.73 / 2.30 |
| linux | batched_insert / FULL | 4.842 / 3.336 | 6.350 / 3.917 | 1.312 / 1.174 | 27.1 / 27.1 | 4.94 / 14.03 |
| linux | single_insert_commits / NORMAL | 4.427 / 3.027 | 5.942 / 4.616 | 1.342 / 1.525 | 85.3 / 85.3 | 8.73 / 3.28 |
| linux | single_insert_commits / FULL | 125.289 / 78.395 | 156.051 / 96.273 | 1.246 / 1.228 | 85.3 / 85.3 | 7.61 / 2.41 |
| linux | indexed_update_same_rowid / NORMAL | 134.305 / 128.096 | 302.945 / 286.989 | 2.256 / 2.240 | 0.0 / 0.0 | 0.77 / 0.57 |
| linux | indexed_update_changed_rowid / NORMAL | 178.994 / 177.665 | 365.806 / 354.442 | 2.044 / 1.995 | 0.0 / 0.0 | 0.22 / 0.61 |
| linux | indexed_update_interior_pages / NORMAL | 189.830 / 181.953 | 420.163 / 410.727 | 2.213 / 2.257 | 97.4 / 97.4 | 0.29 / 0.56 |
| linux | indexed_update_moving_rowids / NORMAL | 263.232 / 259.893 | 525.035 / 513.293 | 1.995 / 1.975 | 225.3 / 225.3 | 0.49 / 0.21 |
| linux | indexed_update_all_values_changed / NORMAL | 134.307 / 128.765 | 304.140 / 287.776 | 2.265 / 2.235 | 0.0 / 0.0 | 0.46 / 0.49 |
| linux | indexed_update_interior_all_values_changed / NORMAL | 191.178 / 186.638 | 438.014 / 427.862 | 2.291 / 2.292 | 104.8 / 104.8 | 0.62 / 0.28 |
| linux | update_with_unaffected_index / NORMAL | 68.456 / 64.674 | 138.197 / 135.508 | 2.019 / 2.095 | 0.0 / 0.0 | 0.54 / 0.39 |
| linux | scan / prepare | 1.109 / 1.113 | 2.184 / 1.893 | 1.970 / 1.700 | 2360.0 / 2360.0 | 1.46 / 1.88 |
| linux | scan / execute | 4.175 / 4.550 | 4.108 / 3.971 | 0.984 / 0.873 | 0.0 / 0.0 | 0.21 / 0.12 |
| linux | aggregate / prepare | 2.000 / 2.037 | 6.098 / 5.968 | 3.049 / 2.930 | 6928.0 / 6928.0 | 7.66 / 1.57 |
| linux | aggregate / execute | 1.527 / 1.521 | 2.767 / 2.768 | 1.812 / 1.820 | 30920.0 / 30920.0 | 0.67 / 0.50 |
| linux | sort_top100 / prepare | 1.656 / 1.703 | 4.718 / 4.724 | 2.849 / 2.774 | 4288.0 / 4288.0 | 6.41 / 3.77 |
| linux | sort_top100 / execute | 2.368 / 2.392 | 5.167 / 5.149 | 2.182 / 2.152 | 23592.0 / 23592.0 | 0.33 / 0.38 |
| linux | join / prepare | 2.063 / 2.072 | 7.946 / 7.973 | 3.852 / 3.849 | 13240.0 / 13240.0 | 2.01 / 1.09 |
| linux | join / execute | 0.804 / 0.795 | 2.572 / 2.592 | 3.201 / 3.258 | 126976.0 / 126976.0 | 1.21 / 0.47 |
| linux | fts4 / term / memory | 18.471 / 18.672 | 39.400 / 39.322 | 2.133 / 2.106 | 5443.1 / 5443.1 | 0.24 / 0.18 |
| linux | fts4 / update-changing / memory | 7.617 / 6.749 | 15.146 / 14.874 | 1.988 / 2.204 | 9692.0 / 9692.0 | 1.93 / 0.34 |
| linux | fts5 / term / memory | 16.639 / 16.463 | 47.290 / 47.182 | 2.842 / 2.866 | 8644.0 / 8644.0 | 0.94 / 0.22 |
| linux | fts5 / update-changing / memory | 6.423 / 6.019 | 15.136 / 15.259 | 2.356 / 2.535 | 9386.2 / 9386.2 | 0.24 / 0.42 |
| linux | rtree / range / memory | 9.679 / 9.364 | 21.477 / 20.454 | 2.219 / 2.184 | 3682.6 / 3682.6 | 3.54 / 1.16 |
| linux | rtree / point / memory | 24.033 / 22.512 | 64.942 / 65.809 | 2.702 / 2.923 | 2808.2 / 2808.2 | 0.24 / 0.68 |
| linux | rtree / update-changing / memory | 2.495 / 2.382 | 8.538 / 8.466 | 3.422 / 3.554 | 3769.6 / 3769.6 | 1.13 / 0.71 |

## Reproduce

Build the existing Release harnesses and native references, then run with no
concurrent builds, tests or profilers on that host:

```sh
python3 tools/run-m13-performance.py --prefix m13-host-next
python3 tools/run-m13-performance.py --prefix m13-host-followup --compare benchmarks/results/m13-host-next-manifest.json
# Separate default-runtime history; do not compare it with the untiered one:
python3 tools/run-m13-performance.py --prefix m13-host-default --runtime default
```

Use `python` on Windows after `tools/windows/enter-env.ps1`, and initialize
`tools/linux/enter-env.sh` on Ubuntu. `--engine /path/to/packaged/PumaDB.dll`
loads a candidate only in the frozen archive. It never overwrites workspace
assemblies. Reports refuse to overwrite prior evidence and verify source,
native and frozen-assembly hashes before completion. `python3 tools/report-m13.py`
regenerates this checkpoint's report from the retained manifests. Full sweeps,
fault tests and richer diagnostics are still required for engine changes.
