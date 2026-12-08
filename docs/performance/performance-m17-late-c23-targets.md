# M17.9–M17.11: all fourteen original targets

[Implementation, contracts and remaining work](performance-m17-late.md).
Both complete candidate histories must be strictly below 2× in both unrounded pairs. Different-page backup contracts remain explicitly labelled even when their numerical ratio passes. Matched-endpoint and default-runtime controls stay separate.

| Owner | Original targets | Below 2× in both complete histories | Matching endpoints below 2× |
| --- | ---: | ---: | ---: |
| M17.9 | 7 | 7 | 7/7 |
| M17.10 | 3 | 3 | 3/3 |
| M17.11 | 4 | 3 | 2/2 |

| Scenario | Endpoint | Immediate before × | Immediate current × | Fixed-anchor current × | Managed change % | Allocation before → current B/op | Numerical <2× gate |
| --- | --- | ---: | ---: | ---: | ---: | ---: | --- |
| M17.10 / aggregate_callback | matching | 2.538 / 2.510 | 1.920 / 1.909 | 1.919 / 1.935 | -23.4 / -22.2 | 3,779 → 3,779 | pass |
| M17.10 / custom_collation_sort | matching | 2.327 / 2.322 | 1.934 / 1.906 | 1.915 / 1.941 | -18.9 / -21.1 | 188,814 → 39,246 | pass |
| M17.10 / custom_collation_distinct | matching | 2.993 / 3.021 | 1.674 / 1.772 | 1.735 / 1.735 | -44.1 / -41.9 | 139,378 → 139,378 | pass |
| M17.9 / rtree / range / memory / one batch transaction | matching | 2.312 / 2.296 | 1.934 / 1.880 | 1.910 / 1.841 | -17.8 / -18.8 | 4,762 → 3,683 | pass |
| M17.9 / rtree / point / memory / one batch transaction | matching | 2.346 / 2.290 | 1.881 / 1.850 | 1.872 / 1.867 | -19.5 / -19.3 | 3,344 → 2,808 | pass |
| M17.9 / rtree / update-changing / memory / one batch transaction | matching | 3.098 / 3.010 | 1.661 / 1.602 | 1.548 / 1.733 | -46.1 / -47.2 | 11,214 → 3,770 | pass |
| M17.9 / rtree / insert / memory / one batch transaction | matching | 2.804 / 2.809 | 1.868 / 1.763 | 1.682 / 1.944 | -34.2 / -37.9 | 6,476 → 1,628 | pass |
| M17.9 / rtree / delete / memory / one batch transaction | matching | 2.845 / 2.893 | 1.958 / 1.858 | 1.906 / 1.845 | -32.4 / -36.7 | 8,364 → 3,181 | pass |
| M17.9 / rtree / wal-update-batch / WAL/NORMAL / one batch transaction | matching | 3.011 / 2.957 | 1.597 / 1.573 | 1.540 / 1.562 | -44.3 / -46.6 | 11,214 → 3,770 | pass |
| M17.9 / rtree / wal-update-batch / WAL/FULL / one batch transaction | matching | 2.795 / 2.784 | 1.545 / 1.502 | 1.504 / 1.585 | -43.0 / -45.8 | 11,214 → 3,770 | pass |
| M17.11 / backup_1024_to_4096 | **different page size / journal policy** | 2.411 / 2.564 | 2.046 / 1.474 | 1.863 / 1.943 | -12.0 / -18.1 | 1,426,312 → 1,355,024 | open |
| M17.11 / backup_4096_to_512 | **different page size / journal policy** | 2.337 / 2.447 | 1.893 / 1.748 | 1.778 / 1.758 | -20.6 / -32.9 | 1,670,112 → 1,529,896 | pass |
| M17.11 / vacuum_into_4096 | matching | 2.249 / 1.946 | 1.626 / 1.523 | 1.684 / 1.760 | -17.7 / -18.2 | 516,760 → 373,720 | pass |
| M17.11 / vacuum_into_1024 | matching | 2.667 / 2.676 | 1.885 / 1.898 | 1.857 / 1.871 | -29.3 / -29.3 | 1,381,536 → 1,243,280 | pass |

For the two cross-page backups, SQLite adopts the source page size in its DELETE destination; PumaDB retains the requested destination size through a WAL rebuild. Their numerical states are retained in the original ledger, but do not establish equivalent conversion performance. VACUUM INTO matches logical contents and requested page size while preserving each engine’s existing output journal policy.


## Complete original population

| Cumulative threshold | Fixed-anchor current / 448 | Fresh fixed control / 448 | Immediate-anchor current / 448 | Fresh immediate control / 448 |
| --- | ---: | ---: | ---: | ---: |
| <1× | 76 | 76 | 79 | 78 |
| <1.2× | 173 | 157 | 179 | 178 |
| <1.6× | 259 | 231 | 255 | 251 |
| <2× | 341 | 284 | 344 | 331 |
| <5× | 440 | 437 | 440 | 439 |

Counts overlap; there is no workload weighting. All absolute batch medians, operations, allocation/GC samples and flags remain in the linked raw reports. Numerical target closure does not waive a regression elsewhere.

## Matched maintenance endpoints

These 24 additional clean controls remove both counting VFS wrappers. NORMAL, FULL and fullfsync remain separate. The six rich cross-page backups are different contracts and stay in the complete maintenance report. Instrumented I/O and conversion profiles are separate attribution, never substituted for these clean timings.

| Scenario | Before × | Current × | Both pairs <2× |
| --- | ---: | ---: | --- |
| maintenance / backup_same / NORMAL | 1.427 / 0.700 | 1.081 / 0.429 | pass |
| maintenance / backup_same / FULL | 1.367 / 1.024 | 1.082 / 1.107 | pass |
| maintenance / backup_same / FULL / fullfsync | 1.140 / 1.201 | 1.030 / 1.045 | pass |
| maintenance / rebuild_1024_to_4096 / NORMAL | 1.807 / 1.851 | 1.431 / 1.617 | pass |
| maintenance / rebuild_1024_to_4096 / FULL | 1.592 / 1.750 | 1.557 / 1.450 | pass |
| maintenance / rebuild_1024_to_4096 / FULL / fullfsync | 1.692 / 1.685 | 1.549 / 1.653 | pass |
| maintenance / rebuild_4096_to_512 / NORMAL | 2.874 / 2.790 | 1.861 / 1.735 | pass |
| maintenance / rebuild_4096_to_512 / FULL | 2.769 / 2.738 | 1.732 / 1.386 | pass |
| maintenance / rebuild_4096_to_512 / FULL / fullfsync | 1.409 / 1.414 | 1.150 / 1.185 | pass |
| maintenance / rebuild_same / NORMAL | 1.976 / 2.113 | 1.317 / 1.403 | pass |
| maintenance / rebuild_same / FULL | 2.013 / 2.058 | 1.790 / 1.382 | pass |
| maintenance / rebuild_same / FULL / fullfsync | 1.859 / 1.798 | 1.727 / 1.708 | pass |
| index-maintenance / backup_same / NORMAL | 1.609 / 1.157 | 1.376 / 1.183 | pass |
| index-maintenance / backup_same / FULL | 1.312 / 1.142 | 1.315 / 1.250 | pass |
| index-maintenance / backup_same / FULL / fullfsync | 1.232 / 1.374 | 1.285 / 1.221 | pass |
| index-maintenance / rebuild_1024_to_4096 / NORMAL | 1.374 / 1.282 | 1.130 / 1.257 | pass |
| index-maintenance / rebuild_1024_to_4096 / FULL | 1.272 / 1.268 | 1.071 / 1.155 | pass |
| index-maintenance / rebuild_1024_to_4096 / FULL / fullfsync | 1.521 / 1.469 | 1.399 / 1.401 | pass |
| index-maintenance / rebuild_4096_to_512 / NORMAL | 2.167 / 2.211 | 1.647 / 1.653 | pass |
| index-maintenance / rebuild_4096_to_512 / FULL | 2.193 / 2.157 | 1.588 / 1.612 | pass |
| index-maintenance / rebuild_4096_to_512 / FULL / fullfsync | 1.863 / 1.667 | 1.377 / 1.377 | pass |
| index-maintenance / rebuild_same / NORMAL | 1.812 / 1.977 | 1.177 / 1.629 | pass |
| index-maintenance / rebuild_same / FULL | 1.672 / 1.368 | 1.381 / 1.350 | pass |
| index-maintenance / rebuild_same / FULL / fullfsync | 1.420 / 1.387 | 1.284 / 1.257 | pass |
