# M17 fixed population: m17-mid-c21

Both unrounded ratios must be below each cumulative threshold. The original 165 targets remain identifiable even when timings cross 2×. Missing GC observations are unmeasured, not zero.

| Threshold | Original C10 / 448 | Current / 448 |
| --- | ---: | ---: |
| <1× | 75 | 71 |
| <1.2× | 154 | 167 |
| <1.6× | 230 | 252 |
| <2× | 283 | 328 |
| <5× | 437 | 439 |

| Family | Cases | Initial targets | Closed | Remaining | New misses | Crossings |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| m1-codecs | 1 | 0 | 0 | 0 | 0 | 0 |
| m1-codecs-representative | 12 | 2 | 0 | 2 | 0 | 1 |
| m1-codecs-records | 16 | 0 | 0 | 0 | 0 | 0 |
| m1-codecs-values | 27 | 0 | 0 | 0 | 0 | 0 |
| m1-codecs-comparisons | 1 | 0 | 0 | 0 | 0 | 0 |
| m1-codecs-checksums | 12 | 0 | 0 | 0 | 0 | 0 |
| m2-vfs | 10 | 3 | 0 | 3 | 0 | 0 |
| m3-pager-basic | 5 | 0 | 0 | 0 | 0 | 0 |
| m3-savepoints | 1 | 0 | 0 | 0 | 0 | 0 |
| m3-pager | 13 | 0 | 0 | 0 | 0 | 0 |
| m4-btree | 6 | 0 | 0 | 0 | 0 | 0 |
| m4-indexes | 1 | 0 | 0 | 0 | 0 | 0 |
| m4-indexes-owned | 1 | 0 | 0 | 0 | 0 | 0 |
| m5-prepare | 44 | 8 | 8 | 0 | 0 | 0 |
| m6-execution | 7 | 0 | 0 | 0 | 0 | 0 |
| m7-dml | 10 | 0 | 0 | 0 | 0 | 0 |
| m7-dml-long | 7 | 0 | 0 | 0 | 0 | 0 |
| m7-maintenance | 5 | 0 | 0 | 0 | 0 | 0 |
| sql | 6 | 0 | 0 | 0 | 0 | 0 |
| queries | 38 | 26 | 10 | 16 | 0 | 2 |
| builtins | 60 | 39 | 22 | 17 | 0 | 1 |
| api | 14 | 3 | 0 | 3 | 0 | 0 |
| extensions | 39 | 23 | 1 | 22 | 0 | 0 |
| fts-maintenance | 12 | 10 | 0 | 10 | 0 | 1 |
| fts-lookup | 49 | 26 | 1 | 25 | 1 | 1 |
| fts-merge | 11 | 5 | 0 | 5 | 0 | 0 |
| parity-functions | 28 | 16 | 2 | 14 | 0 | 0 |
| parity-maintenance | 12 | 4 | 2 | 2 | 0 | 1 |

## Initial failures of <5×

| Scenario | Original ratio | Current ratio | Owner |
| --- | ---: | ---: | --- |
| m2-vfs / shared_owner_churn | 56.918 / 57.024 | 58.198 / 58.039 | M17.12 |
| queries / join / prepare | 7.525 / 7.823 | 4.116 / 4.018 | M17.2 |
| builtins / json_each / prepare | 9.885 / 9.858 | 4.892 / 5.015 | M17.2 |
| builtins / json_tree / prepare | 8.663 / 8.575 | 5.320 / 5.094 | M17.2 |
| extensions / fts4 / rowid-point / memory / one batch transaction | 5.019 / 5.166 | 5.025 / 5.140 | M17.6 |
| extensions / fts5 / insert / memory / one batch transaction | 8.841 / 8.897 | 8.995 / 8.953 | M17.7 |
| extensions / fts5 / delete / memory / one batch transaction | 6.410 / 6.565 | 6.174 / 6.062 | M17.7 |
| fts-maintenance / update-batch / memory | 7.289 / 7.460 | 7.296 / 7.306 | M17.7 |
| fts-merge / default-inserts-normal / WAL/NORMAL | 5.304 / 5.262 | 4.997 / 5.248 | M17.8 |
| fts-merge / crisis-inserts / WAL/NORMAL | 4.737 / 5.833 | 5.134 / 5.095 | M17.8 |
| parity-functions / json_filtered_key / prepare | 9.321 / 10.010 | 4.766 / 4.868 | M17.2 |

## Largest remaining absolute gaps

Ordered by the smaller paired managed-minus-native gap per stated harness operation. A complete scan/merge and a scalar primitive are different units; this is an investigation priority aid, not a weighted application speedup. Full operation counts and contracts remain in the ledger.

| Scenario | Current × | Excess µs / stated operation | Owner |
| --- | ---: | ---: | --- |
| parity-maintenance / vacuum_into_1024 | 2.655 / 2.644 | 6,562.200 / 6,650.100 | M17.11 |
| fts-merge / complete-16 / WAL/NORMAL | 2.458 / 2.497 | 4,952.700 / 5,074.900 | M17.8 |
| fts-lookup / common-desc-scan | 2.613 / 2.574 | 3,687.200 / 3,577.800 | M17.6 |
| fts-merge / optimize / WAL/NORMAL | 2.275 / 2.610 | 3,314.500 / 3,553.200 | M17.8 |
| fts-lookup / common-large-cold | 4.184 / 4.086 | 3,308.000 / 3,264.500 | M17.6 |
| fts-lookup / common-limit-offset | 3.926 / 4.010 | 2,185.500 / 2,167.200 | M17.6 |
| parity-maintenance / vacuum_into_4096 | 1.769 / 2.370 | 1,966.000 / 2,355.100 | M17.11 |
| fts-lookup / common-large-warm | 2.402 / 2.472 | 1,381.354 / 1,411.452 | M17.6 |
| fts-lookup / common-cold | 4.104 / 4.204 | 1,117.300 / 1,111.700 | M17.6 |
| fts-lookup / prefix-indexed | 4.028 / 3.738 | 1,074.900 / 1,062.300 | M17.6 |
| parity-functions / json_filtered_key / execute | 2.692 / 2.741 | 750.237 / 767.587 | M17.4 |
| extensions / fts5 / snippet / memory / one batch transaction | 3.252 / 3.227 | 649.520 / 648.824 | M17.6 |
| extensions / fts4 / snippet / memory / one batch transaction | 3.864 / 3.897 | 511.740 / 517.936 | M17.6 |
| fts-lookup / common-warm | 2.396 / 2.424 | 467.096 / 466.708 | M17.6 |
| fts-merge / crisis-inserts / WAL/NORMAL | 5.134 / 5.095 | 393.487 / 391.237 | M17.8 |
| api / custom_collation_distinct | 3.000 / 3.052 | 215.450 / 219.740 | M17.10 |
| fts-merge / default-inserts-normal / WAL/NORMAL | 4.997 / 5.248 | 163.523 / 172.568 | M17.8 |
| fts-merge / default-inserts-full / WAL/FULL | 3.178 / 2.967 | 161.906 / 164.322 | M17.8 |
| api / custom_collation_sort | 2.337 / 2.331 | 125.626 / 129.434 | M17.10 |
| queries / correlated_subquery / execute | 2.102 / 2.092 | 80.700 / 80.300 | M17.5 |
| queries / join / execute | 2.270 / 2.235 | 73.650 / 73.375 | M17.5 |
| fts-lookup / common-desc-no-index | 2.302 / 2.157 | 69.000 / 62.500 | M17.6 |
| fts-lookup / prefix-cold | 3.291 / 3.382 | 50.400 / 52.400 | M17.6 |
| fts-lookup / common-desc-deleted | 2.578 / 2.527 | 50.500 / 50.400 | M17.7 |
| fts-lookup / common-desc-none | 1.944 / 2.200 | 40.600 / 50.400 | M17.6 |

Full ledger and hashed raw evidence (`benchmarks/results/m17-mid-c21-ledger.json`). Supplemental populations keep separate denominators.
