# M17 fixed population: m17-late-c23

Both unrounded ratios must be below each cumulative threshold. The original 165 targets remain identifiable even when timings cross 2×. Missing GC observations are unmeasured, not zero.

| Threshold | Original C10 / 448 | Current / 448 |
| --- | ---: | ---: |
| <1× | 75 | 76 |
| <1.2× | 154 | 173 |
| <1.6× | 230 | 259 |
| <2× | 283 | 341 |
| <5× | 437 | 440 |

| Family | Cases | Initial targets | Closed | Remaining | New misses | Crossings |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| m1-codecs | 1 | 0 | 0 | 0 | 0 | 0 |
| m1-codecs-representative | 12 | 2 | 0 | 2 | 0 | 0 |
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
| queries | 38 | 26 | 11 | 15 | 0 | 1 |
| builtins | 60 | 39 | 21 | 18 | 0 | 2 |
| api | 14 | 3 | 3 | 0 | 0 | 0 |
| extensions | 39 | 23 | 10 | 13 | 0 | 1 |
| fts-maintenance | 12 | 10 | 1 | 9 | 0 | 0 |
| fts-lookup | 49 | 26 | 0 | 26 | 2 | 4 |
| fts-merge | 11 | 5 | 0 | 5 | 0 | 0 |
| parity-functions | 28 | 16 | 2 | 14 | 0 | 0 |
| parity-maintenance | 12 | 4 | 4 | 0 | 0 | 0 |

## Initial failures of <5×

| Scenario | Original ratio | Current ratio | Owner |
| --- | ---: | ---: | --- |
| m2-vfs / shared_owner_churn | 56.918 / 57.024 | 52.552 / 52.692 | M17.12 |
| queries / join / prepare | 7.525 / 7.823 | 3.944 / 4.065 | M17.2 |
| builtins / json_each / prepare | 9.885 / 9.858 | 5.122 / 5.207 | M17.2 |
| builtins / json_tree / prepare | 8.663 / 8.575 | 5.040 / 5.199 | M17.2 |
| extensions / fts4 / rowid-point / memory / one batch transaction | 5.019 / 5.166 | 3.956 / 3.875 | M17.6 |
| extensions / fts5 / insert / memory / one batch transaction | 8.841 / 8.897 | 6.957 / 7.036 | M17.7 |
| extensions / fts5 / delete / memory / one batch transaction | 6.410 / 6.565 | 5.679 / 5.686 | M17.7 |
| fts-maintenance / update-batch / memory | 7.289 / 7.460 | 6.761 / 6.881 | M17.7 |
| fts-merge / default-inserts-normal / WAL/NORMAL | 5.304 / 5.262 | 5.195 / 5.079 | M17.8 |
| fts-merge / crisis-inserts / WAL/NORMAL | 4.737 / 5.833 | 5.448 / 5.621 | M17.8 |
| parity-functions / json_filtered_key / prepare | 9.321 / 10.010 | 4.735 / 4.995 | M17.2 |

## Largest remaining absolute gaps

Ordered by the smaller paired managed-minus-native gap per stated harness operation. A complete scan/merge and a scalar primitive are different units; this is an investigation priority aid, not a weighted application speedup. Full operation counts and contracts remain in the ledger.

| Scenario | Current × | Excess µs / stated operation | Owner |
| --- | ---: | ---: | --- |
| fts-merge / complete-16 / WAL/NORMAL | 2.373 / 2.392 | 4,576.100 / 4,615.000 | M17.8 |
| fts-lookup / common-desc-scan | 2.590 / 2.475 | 3,578.800 / 3,470.900 | M17.6 |
| fts-merge / optimize / WAL/NORMAL | 2.348 / 2.093 | 3,157.700 / 2,829.700 | M17.8 |
| fts-lookup / common-large-cold | 3.703 / 3.647 | 2,794.600 / 2,758.400 | M17.6 |
| fts-lookup / common-limit-offset | 3.334 / 3.327 | 1,757.400 / 1,679.900 | M17.6 |
| fts-lookup / common-large-warm | 2.278 / 2.419 | 1,315.962 / 1,379.464 | M17.6 |
| fts-lookup / prefix-indexed | 3.509 / 3.647 | 908.200 / 942.300 | M17.6 |
| fts-lookup / common-cold | 3.483 / 3.310 | 911.100 / 880.100 | M17.6 |
| parity-functions / json_filtered_key / execute | 2.771 / 2.801 | 790.500 / 793.213 | M17.4 |
| fts-lookup / common-warm | 2.287 / 2.406 | 442.816 / 460.942 | M17.6 |
| fts-merge / crisis-inserts / WAL/NORMAL | 5.448 / 5.621 | 395.275 / 401.347 | M17.8 |
| builtins / format_real / execute | 2.057 / 1.986 | 288.363 / 272.537 | M17.4 |
| extensions / fts4 / snippet / memory / one batch transaction | 2.503 / 2.484 | 267.092 / 264.860 | M17.6 |
| fts-merge / default-inserts-full / WAL/FULL | 3.482 / 3.356 | 179.824 / 169.394 | M17.8 |
| fts-merge / default-inserts-normal / WAL/NORMAL | 5.195 / 5.079 | 169.680 / 166.543 | M17.8 |
| queries / correlated_subquery / execute | 2.087 / 2.052 | 79.875 / 78.850 | M17.5 |
| queries / join / execute | 2.239 / 2.257 | 74.325 / 73.700 | M17.5 |
| fts-lookup / common-desc-no-index | 2.221 / 2.079 | 64.700 / 62.600 | M17.6 |
| fts-lookup / prefix-cold | 3.204 / 3.296 | 55.100 / 55.100 | M17.6 |
| fts-lookup / common-desc-deleted | 2.488 / 2.364 | 49.100 / 45.000 | M17.7 |
| fts-lookup / common-limit-desc | 2.353 / 2.285 | 46.000 / 42.400 | M17.6 |
| fts-lookup / common-desc-multilevel | 2.403 / 2.300 | 46.300 / 39.000 | M17.6 |
| fts-lookup / common-desc-none | 2.019 / 1.900 | 43.800 / 38.700 | M17.6 |
| fts-lookup / common-limit-rowid | 2.219 / 2.267 | 39.000 / 38.000 | M17.6 |
| fts-lookup / common-desc-column | 2.194 / 2.187 | 40.600 / 36.800 | M17.6 |

Full ledger and hashed raw evidence (`benchmarks/results/m17-late-c23-ledger.json`). Supplemental populations keep separate denominators.
