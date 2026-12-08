# M17 fixed population: m17-fts-c16

Both unrounded ratios must be below each cumulative threshold. The original 165 targets remain identifiable even when timings cross 2×. Missing GC observations are unmeasured, not zero.

| Threshold | Original C10 / 448 | Current / 448 |
| --- | ---: | ---: |
| <1× | 75 | 82 |
| <1.2× | 154 | 173 |
| <1.6× | 230 | 254 |
| <2× | 283 | 329 |
| <5× | 437 | 439 |

| Family | Cases | Initial targets | Closed | Remaining | New misses | Crossings |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| m1-codecs | 1 | 0 | 0 | 0 | 0 | 0 |
| m1-codecs-representative | 12 | 2 | 1 | 1 | 0 | 0 |
| m1-codecs-records | 16 | 0 | 0 | 0 | 0 | 0 |
| m1-codecs-values | 27 | 0 | 0 | 0 | 0 | 0 |
| m1-codecs-comparisons | 1 | 0 | 0 | 0 | 0 | 0 |
| m1-codecs-checksums | 12 | 0 | 0 | 0 | 0 | 0 |
| m2-vfs | 10 | 3 | 0 | 3 | 0 | 1 |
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
| queries | 38 | 26 | 9 | 17 | 0 | 2 |
| builtins | 60 | 39 | 21 | 18 | 0 | 1 |
| api | 14 | 3 | 0 | 3 | 0 | 0 |
| extensions | 39 | 23 | 4 | 19 | 0 | 0 |
| fts-maintenance | 12 | 10 | 1 | 9 | 0 | 0 |
| fts-lookup | 49 | 26 | 2 | 24 | 1 | 1 |
| fts-merge | 11 | 5 | 0 | 5 | 0 | 0 |
| parity-functions | 28 | 16 | 1 | 15 | 0 | 1 |
| parity-maintenance | 12 | 4 | 0 | 4 | 0 | 0 |

## Initial failures of <5×

| Scenario | Original ratio | Current ratio | Owner |
| --- | ---: | ---: | --- |
| m2-vfs / shared_owner_churn | 56.918 / 57.024 | 55.464 / 57.355 | M17.12 |
| queries / join / prepare | 7.525 / 7.823 | 4.077 / 3.860 | M17.2 |
| builtins / json_each / prepare | 9.885 / 9.858 | 5.211 / 5.186 | M17.2 |
| builtins / json_tree / prepare | 8.663 / 8.575 | 5.017 / 5.143 | M17.2 |
| extensions / fts4 / rowid-point / memory / one batch transaction | 5.019 / 5.166 | 4.016 / 4.123 | M17.6 |
| extensions / fts5 / insert / memory / one batch transaction | 8.841 / 8.897 | 7.260 / 7.284 | M17.7 |
| extensions / fts5 / delete / memory / one batch transaction | 6.410 / 6.565 | 5.632 / 5.718 | M17.7 |
| fts-maintenance / update-batch / memory | 7.289 / 7.460 | 6.714 / 6.762 | M17.7 |
| fts-merge / default-inserts-normal / WAL/NORMAL | 5.304 / 5.262 | 5.169 / 4.837 | M17.8 |
| fts-merge / crisis-inserts / WAL/NORMAL | 4.737 / 5.833 | 5.556 / 5.518 | M17.8 |
| parity-functions / json_filtered_key / prepare | 9.321 / 10.010 | 5.045 / 4.987 | M17.2 |

## Largest remaining absolute gaps

Ordered by the smaller paired managed-minus-native gap per stated harness operation. A complete scan/merge and a scalar primitive are different units; this is an investigation priority aid, not a weighted application speedup. Full operation counts and contracts remain in the ledger.

| Scenario | Current × | Excess µs / stated operation | Owner |
| --- | ---: | ---: | --- |
| parity-maintenance / vacuum_into_1024 | 2.670 / 2.562 | 6,698.800 / 6,402.700 | M17.11 |
| parity-maintenance / backup_4096_to_512 | 2.443 / 2.305 | 7,271.800 / 5,253.000 | M17.11 |
| parity-maintenance / backup_1024_to_4096 | 2.842 / 2.395 | 5,213.500 / 4,668.200 | M17.11 |
| fts-merge / complete-16 / WAL/NORMAL | 2.365 / 2.307 | 4,676.600 / 4,450.100 | M17.8 |
| fts-lookup / common-desc-scan | 2.642 / 2.493 | 3,655.600 / 3,518.200 | M17.6 |
| fts-merge / optimize / WAL/NORMAL | 2.485 / 2.242 | 3,347.700 / 3,197.700 | M17.8 |
| fts-lookup / common-large-cold | 3.666 / 3.570 | 2,804.800 / 2,752.700 | M17.6 |
| parity-maintenance / vacuum_into_4096 | 2.257 / 2.388 | 2,824.300 / 2,750.200 | M17.11 |
| fts-lookup / common-limit-offset | 3.313 / 3.296 | 1,658.400 / 1,680.700 | M17.6 |
| fts-lookup / common-large-warm | 2.453 / 2.325 | 1,397.074 / 1,346.500 | M17.6 |
| fts-lookup / prefix-indexed | 3.724 / 3.366 | 934.400 / 908.700 | M17.6 |
| fts-lookup / common-cold | 3.618 / 3.463 | 921.700 / 903.900 | M17.6 |
| parity-functions / json_filtered_key / execute | 2.718 / 2.729 | 765.400 / 754.312 | M17.4 |
| fts-lookup / common-warm | 2.449 / 2.338 | 467.324 / 455.308 | M17.6 |
| fts-merge / crisis-inserts / WAL/NORMAL | 5.556 / 5.518 | 385.841 / 388.159 | M17.8 |
| builtins / format_real / execute | 2.013 / 2.013 | 277.975 / 280.300 | M17.4 |
| extensions / fts4 / snippet / memory / one batch transaction | 2.481 / 2.514 | 266.452 / 270.632 | M17.6 |
| api / custom_collation_distinct | 3.104 / 3.124 | 220.470 / 220.280 | M17.10 |
| fts-merge / default-inserts-full / WAL/FULL | 3.379 / 3.266 | 167.005 / 164.442 | M17.8 |
| fts-merge / default-inserts-normal / WAL/NORMAL | 5.169 / 4.837 | 167.949 / 157.156 | M17.8 |
| api / custom_collation_sort | 2.404 / 2.310 | 129.732 / 122.184 | M17.10 |
| queries / correlated_subquery / execute | 2.081 / 2.075 | 80.475 / 79.925 | M17.5 |
| queries / sort_top100 / execute | 1.924 / 2.036 | 74.375 / 81.438 | M17.5 |
| queries / join / execute | 2.299 / 2.245 | 76.750 / 74.250 | M17.5 |
| fts-lookup / common-desc-no-index | 2.200 / 2.096 | 60.000 / 57.000 | M17.6 |

Full ledger and hashed raw evidence (`benchmarks/results/m17-fts-c16-ledger.json`). Supplemental populations keep separate denominators.
