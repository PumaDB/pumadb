# M17 fixed population: m17-c12

Both unrounded ratios must be below each cumulative threshold. The original 165 targets remain identifiable even when timings cross 2×. Missing GC observations are unmeasured, not zero.

| Threshold | Original C10 / 448 | Current / 448 |
| --- | ---: | ---: |
| <1× | 75 | 72 |
| <1.2× | 154 | 170 |
| <1.6× | 230 | 239 |
| <2× | 283 | 307 |
| <5× | 437 | 439 |

| Family | Cases | Initial targets | Closed | Remaining | New misses | Crossings |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| m1-codecs | 1 | 0 | 0 | 0 | 0 | 0 |
| m1-codecs-representative | 12 | 2 | 1 | 1 | 0 | 0 |
| m1-codecs-records | 16 | 0 | 0 | 0 | 0 | 0 |
| m1-codecs-values | 27 | 0 | 0 | 0 | 0 | 0 |
| m1-codecs-comparisons | 1 | 0 | 0 | 0 | 0 | 0 |
| m1-codecs-checksums | 12 | 0 | 0 | 0 | 0 | 0 |
| m2-vfs | 10 | 3 | 1 | 2 | 0 | 0 |
| m3-pager-basic | 5 | 0 | 0 | 0 | 0 | 0 |
| m3-savepoints | 1 | 0 | 0 | 0 | 0 | 0 |
| m3-pager | 13 | 0 | 0 | 0 | 0 | 0 |
| m4-btree | 6 | 0 | 0 | 0 | 0 | 0 |
| m4-indexes | 1 | 0 | 0 | 0 | 0 | 0 |
| m4-indexes-owned | 1 | 0 | 0 | 0 | 0 | 0 |
| m5-prepare | 44 | 8 | 0 | 8 | 0 | 0 |
| m6-execution | 7 | 0 | 0 | 0 | 0 | 0 |
| m7-dml | 10 | 0 | 0 | 0 | 0 | 0 |
| m7-dml-long | 7 | 0 | 0 | 0 | 0 | 0 |
| m7-maintenance | 5 | 0 | 0 | 0 | 0 | 0 |
| sql | 6 | 0 | 0 | 0 | 0 | 0 |
| queries | 38 | 26 | 7 | 19 | 0 | 0 |
| builtins | 60 | 39 | 15 | 24 | 0 | 0 |
| api | 14 | 3 | 0 | 3 | 0 | 0 |
| extensions | 39 | 23 | 0 | 23 | 0 | 1 |
| fts-maintenance | 12 | 10 | 0 | 10 | 0 | 0 |
| fts-lookup | 49 | 26 | 1 | 25 | 0 | 0 |
| fts-merge | 11 | 5 | 0 | 5 | 2 | 2 |
| parity-functions | 28 | 16 | 1 | 15 | 0 | 0 |
| parity-maintenance | 12 | 4 | 0 | 4 | 0 | 0 |

## Initial failures of <5×

| Scenario | Original ratio | Current ratio | Owner |
| --- | ---: | ---: | --- |
| m2-vfs / shared_owner_churn | 56.918 / 57.024 | 59.720 / 57.747 | M17.12 |
| queries / join / prepare | 7.525 / 7.823 | 4.206 / 3.976 | M17.2 |
| builtins / json_each / prepare | 9.885 / 9.858 | 5.055 / 5.153 | M17.2 |
| builtins / json_tree / prepare | 8.663 / 8.575 | 4.914 / 5.027 | M17.2 |
| extensions / fts4 / rowid-point / memory / one batch transaction | 5.019 / 5.166 | 4.918 / 5.030 | M17.6 |
| extensions / fts5 / insert / memory / one batch transaction | 8.841 / 8.897 | 8.937 / 8.869 | M17.7 |
| extensions / fts5 / delete / memory / one batch transaction | 6.410 / 6.565 | 6.215 / 6.205 | M17.7 |
| fts-maintenance / update-batch / memory | 7.289 / 7.460 | 7.416 / 7.276 | M17.7 |
| fts-merge / default-inserts-normal / WAL/NORMAL | 5.304 / 5.262 | 5.326 / 5.274 | M17.8 |
| fts-merge / crisis-inserts / WAL/NORMAL | 4.737 / 5.833 | 5.776 / 5.592 | M17.8 |
| parity-functions / json_filtered_key / prepare | 9.321 / 10.010 | 4.978 / 4.929 | M17.2 |

## Largest remaining absolute gaps

Ordered by the smaller paired managed-minus-native gap per stated harness operation. A complete scan/merge and a scalar primitive are different units; this is an investigation priority aid, not a weighted application speedup. Full operation counts and contracts remain in the ledger.

| Scenario | Current × | Excess µs / stated operation | Owner |
| --- | ---: | ---: | --- |
| parity-maintenance / vacuum_into_1024 | 2.380 / 2.619 | 6,477.900 / 6,808.300 | M17.11 |
| parity-maintenance / backup_4096_to_512 | 2.292 / 2.401 | 5,056.400 / 5,483.900 | M17.11 |
| fts-merge / complete-16 / WAL/NORMAL | 2.439 / 2.462 | 5,036.900 / 4,954.900 | M17.8 |
| parity-maintenance / backup_1024_to_4096 | 2.400 / 2.605 | 4,384.800 / 5,157.700 | M17.11 |
| fts-lookup / common-desc-scan | 2.850 / 2.822 | 4,220.700 / 4,145.200 | M17.6 |
| fts-lookup / common-large-cold | 4.346 / 4.344 | 3,412.600 / 3,390.800 | M17.6 |
| fts-merge / optimize / WAL/NORMAL | 2.386 / 2.549 | 3,350.400 / 3,818.500 | M17.8 |
| parity-maintenance / vacuum_into_4096 | 2.678 / 2.335 | 2,961.200 / 2,341.100 | M17.11 |
| fts-lookup / common-limit-offset | 3.944 / 3.969 | 2,122.900 / 2,152.500 | M17.6 |
| fts-lookup / common-large-warm | 2.573 / 2.553 | 1,528.786 / 1,535.394 | M17.6 |
| fts-lookup / prefix-indexed | 4.034 / 4.150 | 1,122.500 / 1,137.300 | M17.6 |
| fts-lookup / common-cold | 4.280 / 4.181 | 1,138.200 / 1,119.600 | M17.6 |
| builtins / json_mutate / execute | 2.128 / 2.126 | 1,067.037 / 1,070.438 | M17.4 |
| builtins / json_patch / execute | 2.761 / 2.800 | 1,050.125 / 1,058.300 | M17.4 |
| parity-functions / json_filtered_key / execute | 2.867 / 2.913 | 833.212 / 868.087 | M17.4 |
| builtins / jsonb_construct / execute | 2.585 / 2.554 | 667.575 / 665.400 | M17.4 |
| extensions / fts5 / snippet / memory / one batch transaction | 3.303 / 3.297 | 659.792 / 658.780 | M17.6 |
| fts-lookup / common-warm | 2.573 / 2.525 | 515.466 / 510.576 | M17.6 |
| extensions / fts4 / snippet / memory / one batch transaction | 3.833 / 3.851 | 503.520 / 508.544 | M17.6 |
| builtins / jsonb_mutate / execute | 2.025 / 2.073 | 502.663 / 519.050 | M17.4 |
| fts-merge / step-none / WAL/NORMAL | 2.033 / 1.973 | 481.400 / 476.900 | M17.8 |
| fts-merge / crisis-inserts / WAL/NORMAL | 5.776 / 5.592 | 460.894 / 401.962 | M17.8 |
| fts-merge / step-16 / WAL/NORMAL | 2.011 / 1.538 | 665.000 / 365.200 | M17.8 |
| builtins / format_real / execute | 2.302 / 2.268 | 364.913 / 352.963 | M17.4 |
| api / custom_collation_distinct | 3.110 / 3.138 | 223.690 / 223.380 | M17.10 |

Full ledger and hashed raw evidence (`benchmarks/results/m17-c12-ledger.json`). Supplemental populations keep separate denominators.
