# M21 final windows controls and memory

These populations remain separate from the original 448. Both observations, unfavorable flags and raw samples are retained. A screening flag requires investigation; this report does not automatically waive or attribute it. See the [final assessment](performance-m21-final.md).

## Common controls

| Runtime | Engine cases / repeated >5% flags | Provider cases / repeated >5% flags |
| --- | ---: | ---: |
| untiered | 28 / 0 | 13 / 2 |
| default | 28 / 2 | 13 / 0 |

| Runtime / control | Managed-time change | Ratio change |
| --- | ---: | ---: |
| untiered provider / write-transaction-1-full | 0.531% / -2.236% | 7.848% / 6.276% |
| untiered provider / write-transaction-1-normal | -1.281% / 1.773% | 5.918% / 6.193% |
| default / batched_insert / NORMAL | 27.995% / 17.427% | 15.456% / 16.672% |
| default / batched_insert / FULL | 8.028% / 14.589% | 10.565% / 12.944% |

## First prepare, first execution and warm lifecycle

Each runtime has 63 SQL workloads, with first prepare and first complete execution separate from 126 repeated prepare/execute phases. Family order and original warmups are retained. Default-runtime tier transitions are included; these are not extra threshold passes. The receipt preserves every phase, allocation and ratio.

| Runtime | First-prepare time >5 / >10% | First-complete time >5 / >10% | Warm time-or-ratio >5 / >10% |
| --- | ---: | ---: | ---: |
| untiered | 1 / 0 | 0 / 0 | 1 / 1 |
| default | 2 / 1 | 6 / 4 | 9 / 4 |

## Separate synchronous provider population

The same 42 ADO.NET fixtures compare the current provider with Microsoft.Data.Sqlite and direct PumaDB. Stock and matched native builds have different purposes and are reported separately. Counts below are cumulative and require both ratios strictly below the threshold; they are not before/after engine improvements.

| Native reference | <1× | <1.2× | <1.6× | <2× | <5× | Provider first open+SELECT ms | Reference ms |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| stock | 12 | 17 | 25 | 30 | 38 | 164.551 / 163.176 | 32.396 / 29.452 |
| matched | 10 | 14 | 24 | 30 | 38 | 163.069 / 163.225 | 28.558 / 28.178 |

| Fixture | Provider / stock Microsoft ratios | Provider / matched Microsoft ratios | Matched provider / direct PumaDB |
| --- | ---: | ---: | ---: |
| open-memory | 0.995 / 0.798 | 1.263 / 1.238 | 0.869 / 0.931 |
| open-file-unpooled | 4.443 / 4.127 | 4.783 / 4.665 | 0.992 / 1.018 |
| open-file-pooled | 36.164 / 37.014 | 28.891 / 29.640 | N/A |
| prepare-and-first-point | 1.426 / 1.393 | 1.490 / 1.475 | 1.134 / 1.118 |
| point-read-reused | 1.304 / 1.311 | 1.364 / 1.371 | 1.099 / 1.094 |
| indexed-read-reused | 1.570 / 1.583 | 1.614 / 1.509 | 1.057 / 1.055 |
| point-update-reused | 1.091 / 1.094 | 1.213 / 1.191 | 1.550 / 1.523 |
| indexed-update-reused | 1.162 / 1.179 | 1.278 / 1.276 | 1.285 / 1.289 |
| mixed-result-batch-reused | 1.096 / 1.095 | 1.170 / 1.142 | 1.573 / 1.569 |
| write-transaction-1-normal | 2.479 / 2.862 | 2.970 / 2.492 | 0.960 / 1.042 |
| write-transaction-50-normal | 1.874 / 1.874 | 2.055 / 1.984 | 1.076 / 1.132 |
| write-transaction-1-full | 1.364 / 1.215 | 1.235 / 1.232 | 1.018 / 1.179 |
| write-transaction-50-full | 1.278 / 1.221 | 1.063 / 1.242 | 1.018 / 1.115 |
| parameter-scalar-unchanged | 0.583 / 0.605 | 0.654 / 0.598 | 3.412 / 3.403 |
| parameter-scalar-changing | 0.585 / 0.786 | 0.818 / 0.798 | 3.310 / 3.126 |
| parameter-mutable-blob-65536 | 2.600 / 2.299 | 2.378 / 2.332 | 1.141 / 1.116 |
| parameter-mutable-blob-1048576 | 0.526 / 0.415 | 0.467 / 0.578 | 0.934 / 1.345 |
| parameter-blob-1m-truncated-256 | 1.904 / 1.489 | 1.538 / 1.886 | 1.615 / 1.614 |
| reader-narrow-typed-1000 | 0.636 / 0.685 | 0.667 / 0.667 | 1.148 / 1.186 |
| reader-wide-typed-1000 | 0.425 / 0.434 | 0.419 / 0.439 | 1.201 / 1.250 |
| reader-wide-boxed-1000 | 0.342 / 0.415 | 0.409 / 0.401 | N/A |
| reader-repeated-ordinal-1000 | 0.454 / 0.476 | 0.460 / 0.477 | N/A |
| reader-derived-command-1000 | 0.724 / 0.728 | 0.744 / 0.898 | N/A |
| reader-schema-table | 5.221 / 4.910 | 5.122 / 4.989 | N/A |
| write-autocommit-normal | 2.098 / 2.031 | 2.322 / 2.003 | 1.074 / 1.133 |
| write-autocommit-full | 1.272 / 1.271 | 1.356 / 1.271 | 1.304 / 1.005 |
| reader-getbytes-4k-chunks | 1.739 / 1.812 | 1.588 / 1.554 | N/A |
| reader-getchars-4k-chunks | 0.081 / 0.087 | 0.098 / 0.099 | N/A |
| callback-scalar-1000 | 0.850 / 0.908 | 1.006 / 1.067 | 1.862 / 1.720 |
| callback-aggregate-1000 | 1.066 / 1.036 | 1.113 / 1.037 | 1.475 / 1.461 |
| callback-collation-1000 | 1.558 / 1.551 | 1.635 / 1.633 | 1.086 / 1.114 |
| blob-random-write-128-of-65536 | 2.332 / 2.378 | 2.050 / 2.421 | 1.167 / 1.153 |
| blob-read-4k-of-65536 | 1.541 / 1.519 | 1.525 / 1.592 | 1.169 / 1.113 |
| blob-random-write-128-of-1048576 | 12.315 / 12.171 | 14.904 / 12.723 | 1.038 / 1.097 |
| blob-read-4k-of-1048576 | 1.710 / 1.676 | 1.877 / 1.801 | 1.145 / 1.092 |
| backup-65536-page512 | 3.221 / 3.318 | 4.187 / 3.971 | 1.048 / 1.011 |
| backup-1048576-page512 | 6.182 / 5.734 | 7.084 / 6.632 | 1.003 / 1.021 |
| backup-65536-page4096 | 1.961 / 2.011 | 2.446 / 2.510 | 0.984 / 0.993 |
| backup-1048576-page4096 | 1.564 / 1.643 | 1.768 / 1.410 | 0.879 / 0.756 |
| consumer-dapper-point | 1.045 / 1.040 | 1.088 / 1.056 | N/A |
| consumer-dapper-stream-1000 | 0.528 / 0.550 | 0.558 / 0.546 | N/A |
| consumer-datatable-1000 | 2.018 / 1.971 | 1.954 / 1.980 | N/A |

## Basic async checks

These eight checks compare PumaDB.Async with direct synchronous PumaDB, not SQLite. Queueing, ownership and dispatch are included. Large ratios for sub-microsecond synchronous calls are visible; batching amortizes that cost. Neither async timings nor these ownership contracts enter the 448 synchronous denominator. Ratios are medians of the seven paired async/sync samples; the time columns are independent medians, so dividing the displayed times need not reproduce the ratio.

| Case | Async / sync | Sync µs/op | Async µs/op | Sync B/op | Async B/op |
| --- | ---: | ---: | ---: | ---: | ---: |
| prepared-read-1 | 14.455 / 13.928 | 0.516 / 0.520 | 7.501 / 7.384 | 208.000 / 208.000 | 1232.531 / 1232.531 |
| prepared-read-128 | 1.630 / 1.559 | 117.800 / 121.631 | 189.456 / 187.537 | 1075916.500 / 1076075.000 | 1088591.000 / 1088286.500 |
| query-scan-1024 | 1.217 / 1.206 | 152.294 / 171.706 | 199.281 / 220.000 | 1212729.000 / 1212842.000 | 1238349.500 / 1238241.000 |
| stream-scan-1024 | 2.551 / 2.759 | 149.625 / 139.737 | 383.881 / 391.050 | 1106322.000 / 1106291.000 | 1255033.000 / 1255124.500 |
| cpu-aggregate-65536 | 1.002 / 0.993 | 16076.200 / 16360.425 | 16310.575 / 16931.450 | 96422140.000 / 96411008.000 | 96419226.000 / 96405006.000 |
| blob-read-1MiB | 1.724 / 1.652 | 22.019 / 22.081 | 37.769 / 37.213 | 0.000 / 0.000 | 712.500 / 712.500 |
| commit-checkpoint-normal | 1.074 / 1.051 | 899.969 / 886.906 | 988.531 / 937.131 | 14538.000 / 14551.250 | 15996.250 / 15996.250 |
| commit-checkpoint-full | 1.079 / 1.103 | 901.334 / 905.991 | 970.534 / 979.397 | 14536.000 / 14536.000 | 15996.250 / 15996.250 |

## Ownership and pressure diagnostics

Eighteen histories each run as baseline managed, current managed and native SQLite (54 fresh processes). Forced-GC live snapshots include runtime, fixtures, result owners and pools. Periodic peaks are lower bounds. Native allocator high-water is a different measurement from managed heap/RSS. These diagnostics cannot establish throughput or compare all budgets equally: SQLite has no equivalent query/undo knob. Defaults remain unchanged. Disposal must release charged cache, statement and VFS owners.

| History | Baseline / current max live heap MiB | Baseline / current disposed heap MiB | Current sampled heap / RSS peak MiB | Native allocator peak MiB |
| --- | ---: | ---: | ---: | ---: |
| owners-1-owners | 4.304 / 4.303 | 2.666 / 2.665 | 8.478 / 64.504 | 1.572 |
| owners-1-pressure | 3.736 / 3.735 | 1.361 / 1.361 | 16.195 / 68.715 | 1.572 |
| owners-8-owners | 28.974 / 28.966 | 9.280 / 9.280 | 32.595 / 96.145 | 11.915 |
| owners-8-pressure | 26.421 / 26.414 | 7.337 / 7.337 | 61.526 / 138.027 | 11.915 |
| owners-64-owners | 226.459 / 226.401 | 36.683 / 36.682 | 252.260 / 329.359 | 94.657 |
| owners-64-pressure | 207.908 / 207.848 | 35.211 / 35.211 | 273.627 / 364.055 | 94.657 |
| locality-rtree2-1 | 1.214 / 1.190 | 0.659 / 0.659 | 8.424 / 60.402 | 1.068 |
| locality-rtree2-483 | 1.300 / 1.277 | 0.659 / 0.659 | 8.680 / 60.336 | 1.068 |
| locality-rtree5-1 | 1.121 / 1.102 | 0.661 / 0.661 | 6.776 / 60.465 | 2.165 |
| locality-rtree5-483 | 1.207 / 1.189 | 0.661 / 0.661 | 7.094 / 60.418 | 2.165 |
| locality-blob-local-1 | 0.388 / 0.388 | 0.377 / 0.377 | 0.553 / 45.539 | 0.208 |
| locality-blob-local-483 | 0.432 / 0.432 | 0.414 / 0.414 | 0.605 / 46.191 | 0.208 |
| locality-blob-overflow-1 | 0.388 / 0.388 | 0.377 / 0.377 | 1.409 / 47.254 | 2.558 |
| locality-blob-overflow-483 | 0.716 / 0.716 | 0.624 / 0.624 | 1.346 / 48.238 | 2.558 |
| fts-read-bytes | 10.508 / 10.508 | 2.342 / 2.354 | 206.227 / 279.246 | 4.035 |
| fts-read-entries | 2.340 / 2.351 | 2.340 / 2.351 | 196.892 / 284.008 | 4.035 |
| fts-pending-normal | 7.647 / 7.647 | 2.925 / 2.925 | 71.488 / 137.605 | 4.763 |
| fts-pending-full | 7.647 / 7.647 | 2.925 / 2.913 | 72.323 / 138.016 | 4.763 |

Verified input hashes, all measurements and memory stages (`benchmarks/results/m21-final-windows-companions.json`).
