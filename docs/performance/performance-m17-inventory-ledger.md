# M17 fixed population: m17-inventory

Both unrounded ratios must be below each cumulative threshold. The original 165 targets remain identifiable even when timings cross 2×. Missing GC observations are unmeasured, not zero.

| Threshold | Original C10 / 448 | Current / 448 |
| --- | ---: | ---: |
| <1× | 75 | 75 |
| <1.2× | 154 | 159 |
| <1.6× | 230 | 232 |
| <2× | 283 | 284 |
| <5× | 437 | 437 |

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
| m5-prepare | 44 | 8 | 0 | 8 | 0 | 0 |
| m6-execution | 7 | 0 | 0 | 0 | 0 | 0 |
| m7-dml | 10 | 0 | 0 | 0 | 0 | 0 |
| m7-dml-long | 7 | 0 | 0 | 0 | 0 | 0 |
| m7-maintenance | 5 | 0 | 0 | 0 | 0 | 0 |
| sql | 6 | 0 | 0 | 0 | 0 | 0 |
| queries | 38 | 26 | 0 | 26 | 0 | 1 |
| builtins | 60 | 39 | 1 | 38 | 1 | 1 |
| api | 14 | 3 | 0 | 3 | 0 | 0 |
| extensions | 39 | 23 | 0 | 23 | 0 | 0 |
| fts-maintenance | 12 | 10 | 0 | 10 | 0 | 0 |
| fts-lookup | 49 | 26 | 1 | 25 | 2 | 3 |
| fts-merge | 11 | 5 | 0 | 5 | 0 | 0 |
| parity-functions | 28 | 16 | 1 | 15 | 0 | 0 |
| parity-maintenance | 12 | 4 | 0 | 4 | 0 | 0 |

## Initial failures of <5×

| Scenario | Original ratio | Current ratio | Owner |
| --- | ---: | ---: | --- |
| m2-vfs / shared_owner_churn | 56.918 / 57.024 | 57.486 / 58.677 | M17.12 |
| queries / join / prepare | 7.525 / 7.823 | 7.764 / 7.727 | M17.2 |
| builtins / json_each / prepare | 9.885 / 9.858 | 9.498 / 9.688 | M17.2 |
| builtins / json_tree / prepare | 8.663 / 8.575 | 8.470 / 8.745 | M17.2 |
| extensions / fts4 / rowid-point / memory / one batch transaction | 5.019 / 5.166 | 4.979 / 5.222 | M17.6 |
| extensions / fts5 / insert / memory / one batch transaction | 8.841 / 8.897 | 8.751 / 8.943 | M17.7 |
| extensions / fts5 / delete / memory / one batch transaction | 6.410 / 6.565 | 6.345 / 6.049 | M17.7 |
| fts-maintenance / update-batch / memory | 7.289 / 7.460 | 7.354 / 7.308 | M17.7 |
| fts-merge / default-inserts-normal / WAL/NORMAL | 5.304 / 5.262 | 5.141 / 5.420 | M17.8 |
| fts-merge / crisis-inserts / WAL/NORMAL | 4.737 / 5.833 | 5.391 / 5.869 | M17.8 |
| parity-functions / json_filtered_key / prepare | 9.321 / 10.010 | 9.259 / 9.107 | M17.2 |

Full ledger and hashed raw evidence (`benchmarks/results/m17-inventory-ledger.json`). Supplemental populations keep separate denominators.
