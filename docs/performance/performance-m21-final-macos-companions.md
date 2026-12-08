# M21 final macos controls and memory

These populations remain separate from the original 448. Both observations, unfavorable flags and raw samples are retained. A screening flag requires investigation; this report does not automatically waive or attribute it. See the [final assessment](performance-m21-final.md).

## Common controls

| Runtime | Engine cases / repeated >5% flags | Provider cases / repeated >5% flags |
| --- | ---: | ---: |
| untiered | 28 / 0 | 13 / 0 |
| default | 28 / 1 | 13 / 1 |

| Runtime / control | Managed-time change | Ratio change |
| --- | ---: | ---: |
| default / fts4 / update-changing / memory / one batch transaction | 10.137% / 84.022% | 14.305% / 83.058% |
| default provider / indexed-read-reused | 2.333% / -0.217% | 5.562% / 15.009% |

## First prepare, first execution and warm lifecycle

Each runtime has 63 SQL workloads, with first prepare and first complete execution separate from 126 repeated prepare/execute phases. Family order and original warmups are retained. Default-runtime tier transitions are included; these are not extra threshold passes. The receipt preserves every phase, allocation and ratio.

| Runtime | First-prepare time >5 / >10% | First-complete time >5 / >10% | Warm time-or-ratio >5 / >10% |
| --- | ---: | ---: | ---: |
| untiered | 7 / 6 | 2 / 0 | 2 / 1 |
| default | 7 / 4 | 6 / 3 | 9 / 4 |

## Separate synchronous provider population

The same 42 ADO.NET fixtures compare the current provider with Microsoft.Data.Sqlite and direct PumaDB. Stock and matched native builds have different purposes and are reported separately. Counts below are cumulative and require both ratios strictly below the threshold; they are not before/after engine improvements.

| Native reference | <1× | <1.2× | <1.6× | <2× | <5× | Provider first open+SELECT ms | Reference ms |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| stock | 16 | 21 | 26 | 31 | 38 | 98.457 / 98.109 | 22.808 / 18.766 |
| matched | 15 | 19 | 25 | 31 | 38 | 98.533 / 98.147 | 18.895 / 18.267 |

| Fixture | Provider / stock Microsoft ratios | Provider / matched Microsoft ratios | Matched provider / direct PumaDB |
| --- | ---: | ---: | ---: |
| open-memory | 0.862 / 0.896 | 1.167 / 1.189 | 0.949 / 0.945 |
| open-file-unpooled | 5.875 / 6.114 | 6.643 / 6.637 | 0.944 / 0.986 |
| open-file-pooled | 4.345 / 4.423 | 4.404 / 4.477 | N/A |
| prepare-and-first-point | 1.371 / 1.543 | 1.347 / 1.533 | 1.196 / 1.181 |
| point-read-reused | 1.163 / 1.194 | 1.175 / 1.251 | 1.192 / 1.194 |
| indexed-read-reused | 1.402 / 1.566 | 1.577 / 1.608 | 1.155 / 1.160 |
| point-update-reused | 0.845 / 0.849 | 0.867 / 0.874 | 1.572 / 1.538 |
| indexed-update-reused | 0.878 / 0.893 | 0.939 / 0.918 | 1.299 / 1.321 |
| mixed-result-batch-reused | 0.949 / 0.908 | 0.961 / 0.957 | 1.567 / 1.533 |
| write-transaction-1-normal | 1.298 / 1.251 | 1.273 / 1.258 | 1.103 / 1.107 |
| write-transaction-50-normal | 1.157 / 1.116 | 1.196 / 1.192 | 1.147 / 1.177 |
| write-transaction-1-full | 1.065 / 1.092 | 1.088 / 0.862 | 1.213 / 1.033 |
| write-transaction-50-full | 1.008 / 1.089 | 1.063 / 0.991 | 1.020 / 1.113 |
| parameter-scalar-unchanged | 0.811 / 0.758 | 0.778 / 0.737 | 3.092 / 3.097 |
| parameter-scalar-changing | 0.771 / 0.771 | 0.776 / 0.727 | 3.097 / 3.051 |
| parameter-mutable-blob-65536 | 1.672 / 1.678 | 1.603 / 1.554 | 1.166 / 1.163 |
| parameter-mutable-blob-1048576 | 4.324 / 4.248 | 4.199 / 4.439 | 1.009 / 1.038 |
| parameter-blob-1m-truncated-256 | 1.667 / 1.667 | 1.727 / 1.528 | 1.503 / 1.470 |
| reader-narrow-typed-1000 | 0.490 / 0.486 | 0.489 / 0.508 | 1.184 / 1.269 |
| reader-wide-typed-1000 | 0.382 / 0.377 | 0.382 / 0.374 | 1.323 / 1.314 |
| reader-wide-boxed-1000 | 0.331 / 0.325 | 0.320 / 0.330 | N/A |
| reader-repeated-ordinal-1000 | 0.415 / 0.406 | 0.400 / 0.413 | N/A |
| reader-derived-command-1000 | 0.520 / 0.521 | 0.524 / 0.521 | N/A |
| reader-schema-table | 5.145 / 5.227 | 5.952 / 5.855 | N/A |
| write-autocommit-normal | 0.862 / 0.706 | 0.840 / 0.874 | 0.768 / 0.801 |
| write-autocommit-full | 0.669 / 1.076 | 1.527 / 1.423 | 1.415 / 1.002 |
| reader-getbytes-4k-chunks | 2.047 / 2.040 | 1.933 / 2.043 | N/A |
| reader-getchars-4k-chunks | 0.121 / 0.124 | 0.120 / 0.121 | N/A |
| callback-scalar-1000 | 0.919 / 0.937 | 0.958 / 0.938 | 2.526 / 2.401 |
| callback-aggregate-1000 | 0.908 / 0.921 | 0.927 / 0.980 | 2.658 / 2.648 |
| callback-collation-1000 | 1.298 / 1.281 | 1.326 / 1.343 | 1.076 / 1.045 |
| blob-random-write-128-of-65536 | 3.035 / 3.378 | 3.283 / 3.227 | 1.180 / 1.160 |
| blob-read-4k-of-65536 | 1.669 / 1.668 | 1.800 / 1.776 | 1.166 / 1.152 |
| blob-random-write-128-of-1048576 | 10.811 / 10.774 | 10.321 / 11.284 | 1.056 / 1.090 |
| blob-read-4k-of-1048576 | 1.725 / 1.749 | 1.898 / 1.877 | 1.150 / 1.138 |
| backup-65536-page512 | 2.909 / 2.888 | 3.171 / 3.152 | 1.022 / 1.014 |
| backup-1048576-page512 | 6.058 / 5.898 | 6.544 / 6.452 | 1.017 / 1.012 |
| backup-65536-page4096 | 2.056 / 2.101 | 2.138 / 2.124 | 0.970 / 1.014 |
| backup-1048576-page4096 | 3.748 / 3.629 | 3.729 / 3.713 | 1.025 / 1.021 |
| consumer-dapper-point | 1.232 / 1.201 | 1.253 / 1.265 | N/A |
| consumer-dapper-stream-1000 | 0.496 / 0.473 | 0.462 / 0.478 | N/A |
| consumer-datatable-1000 | 1.879 / 1.931 | 1.930 / 1.985 | N/A |

## Basic async checks

These eight checks compare PumaDB.Async with direct synchronous PumaDB, not SQLite. Queueing, ownership and dispatch are included. Large ratios for sub-microsecond synchronous calls are visible; batching amortizes that cost. Neither async timings nor these ownership contracts enter the 448 synchronous denominator. Ratios are medians of the seven paired async/sync samples; the time columns are independent medians, so dividing the displayed times need not reproduce the ratio.

| Case | Async / sync | Sync µs/op | Async µs/op | Sync B/op | Async B/op |
| --- | ---: | ---: | ---: | ---: | ---: |
| prepared-read-1 | 15.057 / 14.282 | 0.285 / 0.286 | 4.681 / 4.230 | 208.000 / 208.000 | 1232.531 / 1232.531 |
| prepared-read-128 | 1.357 / 1.272 | 95.388 / 99.638 | 132.981 / 129.269 | 1075820.500 / 1075875.500 | 1089342.000 / 1088954.500 |
| query-scan-1024 | 1.166 / 1.133 | 136.688 / 138.575 | 158.844 / 157.537 | 1212676.500 / 1212856.000 | 1239077.000 / 1238753.000 |
| stream-scan-1024 | 2.987 / 2.868 | 121.375 / 120.544 | 353.169 / 358.425 | 1106075.000 / 1106091.500 | 1255876.000 / 1255705.500 |
| cpu-aggregate-65536 | 1.039 / 0.927 | 23268.700 / 24769.350 | 24751.175 / 22692.325 | 96377164.000 / 96375812.000 | 96377376.000 / 96379694.000 |
| blob-read-1MiB | 1.424 / 1.496 | 25.631 / 24.519 | 36.606 / 36.419 | 0.000 / 0.000 | 712.500 / 712.500 |
| commit-checkpoint-normal | 1.373 / 1.371 | 70.891 / 70.984 | 96.162 / 96.294 | 13739.000 / 13739.000 | 15196.250 / 15204.250 |
| commit-checkpoint-full | 1.277 / 1.259 | 73.456 / 72.713 | 93.016 / 91.925 | 13736.000 / 13736.000 | 15196.250 / 15196.250 |

## Ownership and pressure diagnostics

Eighteen histories each run as baseline managed, current managed and native SQLite (54 fresh processes). Forced-GC live snapshots include runtime, fixtures, result owners and pools. Periodic peaks are lower bounds. Native allocator high-water is a different measurement from managed heap/RSS. These diagnostics cannot establish throughput or compare all budgets equally: SQLite has no equivalent query/undo knob. Defaults remain unchanged. Disposal must release charged cache, statement and VFS owners.

| History | Baseline / current max live heap MiB | Baseline / current disposed heap MiB | Current sampled heap / RSS peak MiB | Native allocator peak MiB |
| --- | ---: | ---: | ---: | ---: |
| owners-1-owners | 8.209 / 8.182 | 5.200 / 5.192 | 10.740 / 80.172 | 1.718 |
| owners-1-pressure | 5.308 / 5.306 | 2.574 / 2.564 | 16.684 / 88.688 | 1.718 |
| owners-8-owners | 64.920 / 64.813 | 18.147 / 18.147 | 64.784 / 115.078 | 12.998 |
| owners-8-pressure | 42.869 / 42.151 | 14.261 / 14.261 | 58.548 / 121.172 | 12.998 |
| owners-64-owners | 442.567 / 462.264 | 36.502 / 36.501 | 485.711 / 342.469 | 103.241 |
| owners-64-pressure | 315.254 / 318.999 | 70.009 / 70.009 | 422.236 / 398.875 | 103.241 |
| locality-rtree2-1 | 2.035 / 1.988 | 0.913 / 0.913 | 9.403 / 79.500 | 1.208 |
| locality-rtree2-483 | 2.210 / 2.162 | 0.913 / 0.913 | 7.487 / 79.812 | 1.208 |
| locality-rtree5-1 | 1.837 / 1.800 | 0.916 / 0.916 | 8.510 / 82.906 | 2.459 |
| locality-rtree5-483 | 2.021 / 1.974 | 0.916 / 0.916 | 8.229 / 83.500 | 2.459 |
| locality-blob-local-1 | 0.441 / 0.531 | 0.378 / 0.531 | 0.513 / 69.000 | 0.229 |
| locality-blob-local-483 | 0.459 / 0.625 | 0.445 / 0.610 | 0.616 / 69.250 | 0.229 |
| locality-blob-overflow-1 | 0.422 / 0.426 | 0.378 / 0.378 | 1.326 / 73.328 | 2.909 |
| locality-blob-overflow-483 | 1.015 / 1.019 | 0.872 / 0.871 | 1.368 / 73.688 | 2.909 |
| fts-read-bytes | 20.614 / 22.262 | 4.291 / 4.251 | 421.899 / 313.969 | 4.384 |
| fts-read-entries | 4.286 / 4.282 | 4.286 / 4.282 | 424.590 / 309.844 | 4.384 |
| fts-pending-normal | 13.236 / 13.259 | 5.134 / 5.134 | 146.841 / 170.562 | 5.128 |
| fts-pending-full | 13.243 / 13.259 | 5.110 / 5.134 | 147.123 / 170.531 | 5.128 |

Verified input hashes, all measurements and memory stages (`benchmarks/results/m21-final-macos-companions.json`).
