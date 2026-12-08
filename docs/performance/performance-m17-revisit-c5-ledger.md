# M17 fixed population: m17-revisit-c5

Both unrounded ratios must be below each cumulative threshold. The original 165 targets remain identifiable even when timings cross 2×. Missing GC observations are unmeasured, not zero.

| Threshold | Original C10 / 448 | Current / 448 |
| --- | ---: | ---: |
| <1× | 75 | 79 |
| <1.2× | 154 | 184 |
| <1.6× | 230 | 258 |
| <2× | 283 | 340 |
| <5× | 437 | 440 |

| Family | Cases | Initial targets | Closed | Remaining | New misses | Crossings |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| m1-codecs | 1 | 0 | 0 | 0 | 0 | 0 |
| m1-codecs-representative | 12 | 2 | 0 | 2 | 0 | 1 |
| m1-codecs-records | 16 | 0 | 0 | 0 | 0 | 0 |
| m1-codecs-values | 27 | 0 | 0 | 0 | 0 | 0 |
| m1-codecs-comparisons | 1 | 0 | 0 | 0 | 0 | 0 |
| m1-codecs-checksums | 12 | 0 | 0 | 0 | 0 | 0 |
| m2-vfs | 10 | 3 | 1 | 2 | 0 | 1 |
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
| queries | 38 | 26 | 10 | 16 | 0 | 1 |
| builtins | 60 | 39 | 20 | 19 | 0 | 3 |
| api | 14 | 3 | 3 | 0 | 0 | 0 |
| extensions | 39 | 23 | 10 | 13 | 0 | 1 |
| fts-maintenance | 12 | 10 | 1 | 9 | 0 | 0 |
| fts-lookup | 49 | 26 | 1 | 25 | 2 | 3 |
| fts-merge | 11 | 5 | 0 | 5 | 0 | 0 |
| parity-functions | 28 | 16 | 2 | 14 | 0 | 0 |
| parity-maintenance | 12 | 4 | 3 | 1 | 0 | 0 |

## Initial failures of <5×

| Scenario | Original ratio | Current ratio | Owner |
| --- | ---: | ---: | --- |
| m2-vfs / shared_owner_churn | 56.918 / 57.024 | 57.388 / 58.548 | M17.12 |
| queries / join / prepare | 7.525 / 7.823 | 4.077 / 4.278 | M17.2 |
| builtins / json_each / prepare | 9.885 / 9.858 | 5.269 / 5.016 | M17.2 |
| builtins / json_tree / prepare | 8.663 / 8.575 | 5.042 / 5.048 | M17.2 |
| extensions / fts4 / rowid-point / memory / one batch transaction | 5.019 / 5.166 | 3.964 / 3.933 | M17.6 |
| extensions / fts5 / insert / memory / one batch transaction | 8.841 / 8.897 | 6.915 / 6.901 | M17.7 |
| extensions / fts5 / delete / memory / one batch transaction | 6.410 / 6.565 | 5.813 / 5.736 | M17.7 |
| fts-maintenance / update-batch / memory | 7.289 / 7.460 | 6.703 / 6.835 | M17.7 |
| fts-merge / default-inserts-normal / WAL/NORMAL | 5.304 / 5.262 | 5.236 / 5.300 | M17.8 |
| fts-merge / crisis-inserts / WAL/NORMAL | 4.737 / 5.833 | 5.344 / 5.560 | M17.8 |
| parity-functions / json_filtered_key / prepare | 9.321 / 10.010 | 4.726 / 4.757 | M17.2 |

## Largest remaining absolute gaps

Ordered by the smaller paired managed-minus-native gap per stated harness operation. A complete scan/merge and a scalar primitive are different units; this is an investigation priority aid, not a weighted application speedup. Full operation counts and contracts remain in the ledger.

| Scenario | Current × | Excess µs / stated operation | Owner |
| --- | ---: | ---: | --- |
| fts-merge / complete-16 / WAL/NORMAL | 2.283 / 2.302 | 4,482.300 / 4,493.200 | M17.8 |
| fts-lookup / common-desc-scan | 2.572 / 2.517 | 3,473.100 / 3,478.200 | M17.6 |
| parity-maintenance / backup_1024_to_4096 | 2.208 / 2.038 | 3,721.100 / 3,454.200 | M17.11 |
| fts-merge / optimize / WAL/NORMAL | 2.403 / 2.205 | 3,133.300 / 2,958.100 | M17.8 |
| fts-lookup / common-large-cold | 3.710 / 3.712 | 2,717.700 / 2,706.700 | M17.6 |
| fts-lookup / common-limit-offset | 3.014 / 3.051 | 1,545.100 / 1,521.600 | M17.6 |
| fts-lookup / common-large-warm | 2.409 / 2.457 | 1,385.390 / 1,394.068 | M17.6 |
| fts-lookup / common-cold | 3.516 / 3.525 | 880.600 / 861.000 | M17.6 |
| fts-lookup / prefix-indexed | 3.407 / 3.148 | 864.200 / 855.100 | M17.6 |
| parity-functions / json_filtered_key / execute | 2.683 / 2.686 | 741.288 / 743.875 | M17.4 |
| fts-lookup / common-warm | 2.397 / 2.379 | 460.266 / 461.682 | M17.6 |
| fts-merge / crisis-inserts / WAL/NORMAL | 5.344 / 5.560 | 399.372 / 401.103 | M17.8 |
| builtins / format_real / execute | 2.004 / 2.017 | 275.600 / 281.637 | M17.4 |
| extensions / fts4 / snippet / memory / one batch transaction | 2.478 / 2.456 | 263.520 / 265.260 | M17.6 |
| fts-merge / default-inserts-full / WAL/FULL | 3.490 / 3.503 | 181.381 / 186.997 | M17.8 |
| fts-merge / default-inserts-normal / WAL/NORMAL | 5.236 / 5.300 | 170.424 / 171.251 | M17.8 |
| queries / correlated_subquery / execute | 2.025 / 2.070 | 77.625 / 79.850 | M17.5 |
| queries / join / execute | 2.245 / 2.244 | 75.025 / 74.850 | M17.5 |
| fts-lookup / common-desc-no-index | 2.132 / 2.190 | 67.900 / 61.900 | M17.6 |
| fts-lookup / prefix-cold | 3.242 / 3.259 | 53.800 / 49.700 | M17.6 |
| fts-lookup / common-limit-desc | 2.576 / 2.537 | 52.000 / 49.200 | M17.6 |
| fts-lookup / common-desc-deleted | 2.506 / 2.422 | 51.200 / 45.500 | M17.7 |
| fts-lookup / common-desc-none | 2.042 / 1.932 | 44.800 / 41.000 | M17.6 |
| fts-lookup / common-desc-column | 2.272 / 2.500 | 40.700 / 45.000 | M17.6 |
| fts-lookup / common-desc-multilevel | 2.666 / 2.317 | 83.300 / 38.200 | M17.6 |

Full ledger and hashed raw evidence (`benchmarks/results/m17-revisit-c5-ledger.json`). Supplemental populations keep separate denominators.
