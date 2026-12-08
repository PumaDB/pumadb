# M17 fixed population: m17-finish-c3

Both unrounded ratios must be below each cumulative threshold. The original 165 targets remain identifiable even when timings cross 2×. Missing GC observations are unmeasured, not zero.

| Threshold | Original C10 / 448 | Current / 448 |
| --- | ---: | ---: |
| <1× | 75 | 82 |
| <1.2× | 154 | 176 |
| <1.6× | 230 | 257 |
| <2× | 283 | 342 |
| <5× | 437 | 440 |

| Family | Cases | Initial targets | Closed | Remaining | New misses | Crossings |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| m1-codecs | 1 | 0 | 0 | 0 | 0 | 0 |
| m1-codecs-representative | 12 | 2 | 1 | 1 | 0 | 0 |
| m1-codecs-records | 16 | 0 | 0 | 0 | 0 | 0 |
| m1-codecs-values | 27 | 0 | 0 | 0 | 0 | 0 |
| m1-codecs-comparisons | 1 | 0 | 0 | 0 | 0 | 0 |
| m1-codecs-checksums | 12 | 0 | 0 | 0 | 0 | 0 |
| m2-vfs | 10 | 3 | 0 | 3 | 0 | 0 |
| m3-pager-basic | 5 | 0 | 0 | 0 | 0 | 0 |
| m3-savepoints | 1 | 0 | 0 | 0 | 0 | 0 |
| m3-pager | 13 | 0 | 0 | 0 | 1 | 1 |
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
| builtins | 60 | 39 | 21 | 18 | 0 | 2 |
| api | 14 | 3 | 3 | 0 | 0 | 0 |
| extensions | 39 | 23 | 11 | 12 | 0 | 0 |
| fts-maintenance | 12 | 10 | 1 | 9 | 0 | 0 |
| fts-lookup | 49 | 26 | 2 | 24 | 1 | 1 |
| fts-merge | 11 | 5 | 0 | 5 | 0 | 0 |
| parity-functions | 28 | 16 | 1 | 15 | 0 | 1 |
| parity-maintenance | 12 | 4 | 4 | 0 | 0 | 0 |

## Initial failures of <5×

| Scenario | Original ratio | Current ratio | Owner |
| --- | ---: | ---: | --- |
| m2-vfs / shared_owner_churn | 56.918 / 57.024 | 58.210 / 56.216 | M17.12 |
| queries / join / prepare | 7.525 / 7.823 | 4.229 / 3.983 | M17.2 |
| builtins / json_each / prepare | 9.885 / 9.858 | 4.990 / 5.043 | M17.2 |
| builtins / json_tree / prepare | 8.663 / 8.575 | 5.176 / 5.136 | M17.2 |
| extensions / fts4 / rowid-point / memory / one batch transaction | 5.019 / 5.166 | 3.878 / 3.919 | M17.6 |
| extensions / fts5 / insert / memory / one batch transaction | 8.841 / 8.897 | 6.960 / 6.983 | M17.7 |
| extensions / fts5 / delete / memory / one batch transaction | 6.410 / 6.565 | 5.727 / 5.821 | M17.7 |
| fts-maintenance / update-batch / memory | 7.289 / 7.460 | 6.819 / 6.696 | M17.7 |
| fts-merge / default-inserts-normal / WAL/NORMAL | 5.304 / 5.262 | 5.275 / 4.933 | M17.8 |
| fts-merge / crisis-inserts / WAL/NORMAL | 4.737 / 5.833 | 5.636 / 5.478 | M17.8 |
| parity-functions / json_filtered_key / prepare | 9.321 / 10.010 | 4.841 / 4.746 | M17.2 |

## Largest remaining absolute gaps

Ordered by the smaller paired managed-minus-native gap per stated harness operation. A complete scan/merge and a scalar primitive are different units; this is an investigation priority aid, not a weighted application speedup. Full operation counts and contracts remain in the ledger.

| Scenario | Current × | Excess µs / stated operation | Owner |
| --- | ---: | ---: | --- |
| fts-merge / complete-16 / WAL/NORMAL | 2.311 / 2.374 | 4,543.200 / 4,612.600 | M17.8 |
| fts-lookup / common-desc-scan | 2.559 / 2.652 | 3,575.900 / 3,745.000 | M17.6 |
| fts-merge / optimize / WAL/NORMAL | 2.271 / 2.226 | 3,022.100 / 2,967.400 | M17.8 |
| fts-lookup / common-large-cold | 3.703 / 3.854 | 2,819.000 / 2,877.000 | M17.6 |
| fts-lookup / common-limit-offset | 3.413 / 3.258 | 1,746.700 / 1,689.200 | M17.6 |
| fts-lookup / common-large-warm | 2.434 / 2.455 | 1,385.684 / 1,393.854 | M17.6 |
| fts-lookup / prefix-indexed | 3.563 / 3.597 | 935.600 / 950.400 | M17.6 |
| fts-lookup / common-cold | 3.460 / 3.579 | 890.700 / 920.600 | M17.6 |
| parity-functions / json_filtered_key / execute | 2.779 / 2.687 | 770.225 / 747.850 | M17.4 |
| fts-lookup / common-warm | 2.480 / 2.434 | 479.046 / 467.848 | M17.6 |
| fts-merge / crisis-inserts / WAL/NORMAL | 5.636 / 5.478 | 398.513 / 385.544 | M17.8 |
| builtins / format_real / execute | 1.983 / 2.006 | 274.025 / 274.350 | M17.4 |
| extensions / fts4 / snippet / memory / one batch transaction | 2.464 / 2.455 | 264.720 / 261.416 | M17.6 |
| fts-merge / default-inserts-full / WAL/FULL | 3.320 / 3.266 | 178.911 / 168.123 | M17.8 |
| fts-merge / default-inserts-normal / WAL/NORMAL | 5.275 / 4.933 | 174.477 / 165.913 | M17.8 |
| queries / correlated_subquery / execute | 2.053 / 2.050 | 78.250 / 79.325 | M17.5 |
| queries / join / execute | 2.351 / 2.216 | 78.550 / 74.700 | M17.5 |
| queries / sort_top100 / execute | 2.017 / 1.873 | 78.612 / 71.413 | M17.5 |
| fts-lookup / common-desc-no-index | 2.176 / 2.070 | 60.000 / 56.700 | M17.6 |
| fts-lookup / common-desc-deleted | 2.421 / 2.530 | 46.900 / 50.500 | M17.7 |
| fts-lookup / common-desc-multilevel | 2.637 / 2.557 | 49.100 / 46.700 | M17.6 |
| fts-lookup / prefix-cold | 2.987 / 3.300 | 45.700 / 57.500 | M17.6 |
| fts-lookup / common-limit-desc | 2.324 / 2.446 | 43.700 / 50.600 | M17.6 |
| fts-lookup / common-limit-rowid | 2.324 / 2.206 | 38.400 / 38.600 | M17.6 |
| fts-lookup / common-desc-column | 2.268 / 2.177 | 39.300 / 36.500 | M17.6 |

Full ledger and hashed raw evidence (`benchmarks/results/m17-finish-c3-ledger.json`). Supplemental populations keep separate denominators.
