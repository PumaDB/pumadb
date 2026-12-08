# M21 final linux controls and memory

These populations remain separate from the original 448. Both observations, unfavorable flags and raw samples are retained. A screening flag requires investigation; this report does not automatically waive or attribute it. See the [final assessment](performance-m21-final.md).

## Common controls

| Runtime | Engine cases / repeated >5% flags | Provider cases / repeated >5% flags |
| --- | ---: | ---: |
| untiered | 28 / 0 | 13 / 0 |
| default | 28 / 1 | 13 / 2 |

| Runtime / control | Managed-time change | Ratio change |
| --- | ---: | ---: |
| default / aggregate / prepare | 12.241% / 14.692% | 12.208% / 16.749% |
| default provider / open-memory | 4.488% / 15.670% | 5.037% / 14.324% |
| default provider / write-transaction-1-normal | 24.139% / 3.443% | 26.800% / 19.708% |

## First prepare, first execution and warm lifecycle

Each runtime has 63 SQL workloads, with first prepare and first complete execution separate from 126 repeated prepare/execute phases. Family order and original warmups are retained. Default-runtime tier transitions are included; these are not extra threshold passes. The receipt preserves every phase, allocation and ratio.

| Runtime | First-prepare time >5 / >10% | First-complete time >5 / >10% | Warm time-or-ratio >5 / >10% |
| --- | ---: | ---: | ---: |
| untiered | 5 / 2 | 2 / 0 | 10 / 1 |
| default | 2 / 0 | 0 / 0 | 7 / 6 |

## Separate synchronous provider population

The same 42 ADO.NET fixtures compare the current provider with Microsoft.Data.Sqlite and direct PumaDB. Stock and matched native builds have different purposes and are reported separately. Counts below are cumulative and require both ratios strictly below the threshold; they are not before/after engine improvements.

| Native reference | <1× | <1.2× | <1.6× | <2× | <5× | Provider first open+SELECT ms | Reference ms |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| stock | 13 | 19 | 24 | 27 | 36 | 457.183 / 442.693 | 108.825 / 102.350 |
| matched | 13 | 17 | 21 | 25 | 36 | 446.315 / 448.423 | 108.740 / 102.300 |

| Fixture | Provider / stock Microsoft ratios | Provider / matched Microsoft ratios | Matched provider / direct PumaDB |
| --- | ---: | ---: | ---: |
| open-memory | 0.992 / 1.002 | 1.395 / 1.315 | 1.215 / 1.122 |
| open-file-unpooled | 33.515 / 36.878 | 32.882 / 43.802 | 0.768 / 1.131 |
| open-file-pooled | 3.285 / 3.581 | 3.232 / 3.454 | N/A |
| prepare-and-first-point | 1.538 / 1.494 | 1.501 / 1.466 | 1.365 / 1.431 |
| point-read-reused | 1.128 / 1.172 | 1.137 / 1.090 | 1.289 / 1.357 |
| indexed-read-reused | 2.026 / 2.025 | 2.070 / 1.958 | 1.247 / 1.291 |
| point-update-reused | 0.828 / 0.863 | 0.984 / 0.963 | 1.715 / 1.724 |
| indexed-update-reused | 1.162 / 1.164 | 1.365 / 1.302 | 1.397 / 1.400 |
| mixed-result-batch-reused | 0.916 / 0.912 | 0.993 / 0.977 | 1.702 / 1.698 |
| write-transaction-1-normal | 1.296 / 1.520 | 2.257 / 1.969 | 1.270 / 1.308 |
| write-transaction-50-normal | 1.479 / 1.495 | 1.731 / 1.664 | 1.247 / 1.212 |
| write-transaction-1-full | 0.949 / 1.189 | 1.029 / 1.127 | 0.739 / 0.952 |
| write-transaction-50-full | 0.878 / 1.262 | 0.755 / 1.074 | 0.608 / 0.857 |
| parameter-scalar-unchanged | 0.405 / 0.436 | 0.410 / 0.463 | 2.257 / 2.146 |
| parameter-scalar-changing | 0.531 / 0.572 | 0.650 / 0.622 | 3.062 / 3.045 |
| parameter-mutable-blob-65536 | 2.184 / 2.170 | 2.091 / 2.130 | 1.203 / 1.148 |
| parameter-mutable-blob-1048576 | 8.336 / 8.755 | 8.367 / 5.476 | 0.934 / 1.109 |
| parameter-blob-1m-truncated-256 | 3.058 / 1.952 | 1.997 / 1.819 | 1.622 / 0.834 |
| reader-narrow-typed-1000 | 0.464 / 0.471 | 0.477 / 0.501 | 1.193 / 1.226 |
| reader-wide-typed-1000 | 0.425 / 0.448 | 0.474 / 0.434 | 1.075 / 1.020 |
| reader-wide-boxed-1000 | 0.371 / 0.387 | 0.378 / 0.388 | N/A |
| reader-repeated-ordinal-1000 | 0.381 / 0.390 | 0.433 / 0.387 | N/A |
| reader-derived-command-1000 | 0.531 / 0.544 | 0.535 / 0.562 | N/A |
| reader-schema-table | 5.523 / 5.282 | 5.571 / 5.602 | N/A |
| write-autocommit-normal | 2.232 / 2.567 | 1.821 / 2.201 | 1.411 / 1.413 |
| write-autocommit-full | 0.274 / 0.311 | 0.342 / 0.361 | 0.998 / 1.108 |
| reader-getbytes-4k-chunks | 2.547 / 2.526 | 2.556 / 2.783 | N/A |
| reader-getchars-4k-chunks | 0.148 / 0.148 | 0.144 / 0.171 | N/A |
| callback-scalar-1000 | 0.942 / 0.962 | 0.945 / 0.791 | 1.611 / 1.593 |
| callback-aggregate-1000 | 1.008 / 1.018 | 1.293 / 0.784 | 2.267 / 1.810 |
| callback-collation-1000 | 1.827 / 1.868 | 2.171 / 2.001 | 1.098 / 1.012 |
| blob-random-write-128-of-65536 | 2.140 / 1.699 | 2.614 / 2.622 | 0.761 / 1.158 |
| blob-read-4k-of-65536 | 1.697 / 1.709 | 2.062 / 2.025 | 1.121 / 1.149 |
| blob-random-write-128-of-1048576 | 11.058 / 7.248 | 9.190 / 9.116 | 0.928 / 1.029 |
| blob-read-4k-of-1048576 | 1.404 / 1.331 | 1.640 / 1.670 | 1.103 / 1.168 |
| backup-65536-page512 | 3.292 / 3.537 | 4.185 / 3.988 | 1.004 / 1.001 |
| backup-1048576-page512 | 9.416 / 9.593 | 10.370 / 11.032 | 1.006 / 1.007 |
| backup-65536-page4096 | 2.111 / 1.971 | 2.048 / 2.153 | 1.006 / 0.975 |
| backup-1048576-page4096 | 6.138 / 5.623 | 5.649 / 5.776 | 0.975 / 0.999 |
| consumer-dapper-point | 1.187 / 1.146 | 1.119 / 1.104 | N/A |
| consumer-dapper-stream-1000 | 0.467 / 0.474 | 0.470 / 0.488 | N/A |
| consumer-datatable-1000 | 1.990 / 1.880 | 1.914 / 1.818 | N/A |

## Basic async checks

These eight checks compare PumaDB.Async with direct synchronous PumaDB, not SQLite. Queueing, ownership and dispatch are included. Large ratios for sub-microsecond synchronous calls are visible; batching amortizes that cost. Neither async timings nor these ownership contracts enter the 448 synchronous denominator. Ratios are medians of the seven paired async/sync samples; the time columns are independent medians, so dividing the displayed times need not reproduce the ratio.

| Case | Async / sync | Sync µs/op | Async µs/op | Sync B/op | Async B/op |
| --- | ---: | ---: | ---: | ---: | ---: |
| prepared-read-1 | 13.018 / 14.745 | 2.366 / 2.340 | 30.755 / 35.425 | 208.000 / 208.000 | 1232.531 / 1232.531 |
| prepared-read-128 | 0.933 / 1.412 | 1093.775 / 998.906 | 1243.406 / 1240.800 | 1076598.000 / 1076442.500 | 1088757.000 / 1088796.000 |
| query-scan-1024 | 1.523 / 1.260 | 817.800 / 1128.756 | 1690.338 / 1357.494 | 1212914.500 / 1213122.500 | 1238646.000 / 1238553.500 |
| stream-scan-1024 | 1.337 / 1.724 | 1416.938 / 1031.294 | 1842.725 / 1777.575 | 1106524.000 / 1106519.500 | 1254973.500 / 1255531.500 |
| cpu-aggregate-65536 | 0.923 / 0.975 | 82673.250 / 83503.550 | 77357.775 / 81649.175 | 96423498.000 / 96423148.000 | 96381676.000 / 96385102.000 |
| blob-read-1MiB | 1.728 / 1.754 | 130.969 / 119.319 | 241.688 / 230.838 | 0.000 / 0.000 | 712.500 / 712.500 |
| commit-checkpoint-normal | 1.552 / 1.098 | 1265.328 / 1278.491 | 2259.891 / 1440.938 | 13739.000 / 13754.250 | 15196.250 / 15196.250 |
| commit-checkpoint-full | 1.248 / 1.595 | 1515.894 / 1237.450 | 1865.006 / 1886.372 | 13736.000 / 13736.000 | 15196.250 / 15196.250 |

## Ownership and pressure diagnostics

Eighteen histories each run as baseline managed, current managed and native SQLite (54 fresh processes). Forced-GC live snapshots include runtime, fixtures, result owners and pools. Periodic peaks are lower bounds. Native allocator high-water is a different measurement from managed heap/RSS. These diagnostics cannot establish throughput or compare all budgets equally: SQLite has no equivalent query/undo knob. Defaults remain unchanged. Disposal must release charged cache, statement and VFS owners.

| History | Baseline / current max live heap MiB | Baseline / current disposed heap MiB | Current sampled heap / RSS peak MiB | Native allocator peak MiB |
| --- | ---: | ---: | ---: | ---: |
| owners-1-owners | 4.112 / 4.111 | 2.172 / 2.172 | 8.449 / 74.609 | 1.572 |
| owners-1-pressure | 3.557 / 3.556 | 1.177 / 1.176 | 16.464 / 81.758 | 1.572 |
| owners-8-owners | 28.794 / 28.787 | 8.089 / 8.090 | 34.209 / 109.199 | 11.913 |
| owners-8-pressure | 26.241 / 26.236 | 7.157 / 7.157 | 69.846 / 152.770 | 11.913 |
| owners-64-owners | 226.263 / 226.216 | 19.487 / 19.487 | 251.762 / 339.402 | 94.642 |
| owners-64-pressure | 207.725 / 207.664 | 19.024 / 19.025 | 280.264 / 390.684 | 94.642 |
| locality-rtree2-1 | 0.896 / 0.873 | 0.342 / 0.342 | 7.867 / 77.191 | 1.068 |
| locality-rtree2-483 | 1.098 / 1.074 | 0.342 / 0.342 | 8.612 / 77.395 | 1.068 |
| locality-rtree5-1 | 0.803 / 0.785 | 0.343 / 0.343 | 9.582 / 77.996 | 2.165 |
| locality-rtree5-483 | 1.005 / 0.986 | 0.343 / 0.343 | 8.587 / 77.883 | 2.165 |
| locality-blob-local-1 | 0.204 / 0.204 | 0.190 / 0.190 | 0.727 / 63.586 | 0.208 |
| locality-blob-local-483 | 0.245 / 0.245 | 0.227 / 0.227 | 0.589 / 63.812 | 0.208 |
| locality-blob-overflow-1 | 0.204 / 0.204 | 0.190 / 0.190 | 1.773 / 65.090 | 2.558 |
| locality-blob-overflow-483 | 0.526 / 0.531 | 0.321 / 0.321 | 2.893 / 66.449 | 2.558 |
| fts-read-bytes | 10.324 / 10.324 | 1.273 / 1.272 | 197.413 / 302.359 | 4.036 |
| fts-read-entries | 1.961 / 1.267 | 1.267 / 1.267 | 209.292 / 300.387 | 4.036 |
| fts-pending-normal | 7.462 / 7.462 | 1.717 / 1.717 | 76.117 / 156.617 | 4.763 |
| fts-pending-full | 7.462 / 7.462 | 1.718 / 1.708 | 75.917 / 156.520 | 4.763 |

Verified input hashes, all measurements and memory stages (`benchmarks/results/m21-final-linux-companions.json`).
