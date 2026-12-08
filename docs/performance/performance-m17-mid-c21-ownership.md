# M17 SQL source ownership controls

[Contracts, method and limitations](performance-m17-execution.md#ownership-and-cold-path-controls). These twelve scenarios per runtime are supplemental; they do not change the original 448 denominator. Full-SQL native/managed contracts differ as documented. Retained deltas include runtime/connection state and can be negative. Retained values are whole-measurement deltas, not bytes per operation or per-connection cache sizes.

## untiered

| Scenario | Slowdown × | Managed time change % | Allocated B/op before → after (pair 1) | Retained B after full GC, medians | GC collections, totals across 7 samples (pair 1; generations 0/1/2) |
| --- | ---: | ---: | ---: | ---: | --- |
| first-use / execute | 0.380 / 0.329 | -5.7 / -2.3 | 21,336 → 21,376 | 10466216 / 10465936 | 0 / 0 / 0 |
| first-use / full-sql | 0.365 / 0.348 | -2.2 / 4.0 | 21,336 → 21,376 | 10467536 / 10463296 | 0 / 0 / 0 |
| repeated / execute | 1.181 / 1.301 | -53.2 / -42.3 | 21,313 → 1,453 | 379872 / 386616 | 0 / 0 / 0 |
| repeated / full-sql | 1.318 / 1.328 | -49.2 / -44.1 | 21,313 → 1,453 | 386616 / 379872 | 0 / 0 / 0 |
| changing / execute | 2.385 / 2.303 | -9.5 / 2.4 | 21,313 → 21,313 | -12176 / -12176 | 0 / 0 / 0 |
| changing / full-sql | 2.313 / 2.235 | -9.8 / -0.0 | 21,313 → 21,313 | -12176 / -12176 | 0 / 0 / 0 |
| alternating / execute | 2.340 / 2.335 | -11.1 / 6.2 | 21,313 → 21,313 | -12176 / -12176 | 0 / 0 / 0 |
| alternating / full-sql | 2.326 / 2.290 | -7.8 / 0.8 | 21,313 → 21,313 | -12176 / -12176 | 0 / 0 / 0 |
| uncached-large / execute | 14.854 / 14.744 | -6.8 / 0.3 | 193,534 → 193,534 | 193208 / 193208 | 42 / 42 / 7 |
| uncached-large / full-sql | 7.544 / 6.663 | -5.9 / -0.9 | 193,317 → 193,317 | 193208 / 193208 | 21 / 21 / 0 |
| batch / execute | 3.051 / 3.159 | -4.6 / 5.7 | 11,235,043 → 11,235,048 | 80 / 80 | 70 / 0 / 0 |
| batch / full-sql | 3.143 / 3.267 | 0.3 / 1.2 | 11,235,043 → 11,235,048 | 80 / -65504 | 70 / 0 / 0 |

Raw paired summary (`benchmarks/results/m17-mid-c21-source-summary.json`) retains native/managed milliseconds, all samples and retained deltas for both engines.

## default

| Scenario | Slowdown × | Managed time change % | Allocated B/op before → after (pair 1) | Retained B after full GC, medians | GC collections, totals across 7 samples (pair 1; generations 0/1/2) |
| --- | ---: | ---: | ---: | ---: | --- |
| first-use / execute | 0.842 / 0.849 | -1.0 / -2.3 | 21,336 → 21,376 | 10465656 / 10464336 | 0 / 0 / 0 |
| first-use / full-sql | 0.857 / 0.850 | -0.7 / -2.4 | 21,336 → 21,376 | 10464336 / 10464336 | 0 / 0 / 0 |
| repeated / execute | 4.703 / 4.664 | -23.2 / -23.5 | 21,313 → 1,453 | 379800 / 386544 | 0 / 0 / 0 |
| repeated / full-sql | 5.117 / 5.178 | -17.8 / -20.4 | 21,313 → 1,453 | 386616 / 386544 | 0 / 0 / 0 |
| changing / execute | 6.455 / 6.210 | 0.2 / -0.5 | 21,313 → 21,313 | -12176 / -12176 | 0 / 0 / 0 |
| changing / full-sql | 6.032 / 6.281 | -0.1 / -4.2 | 21,313 → 21,313 | -12176 / -12176 | 0 / 0 / 0 |
| alternating / execute | 6.193 / 6.248 | 0.3 / -1.2 | 21,313 → 21,313 | -12176 / -12176 | 0 / 0 / 0 |
| alternating / full-sql | 6.177 / 6.021 | 0.0 / -1.3 | 21,313 → 21,313 | -12176 / -12176 | 0 / 0 / 0 |
| uncached-large / execute | 16.569 / 15.550 | -1.9 / 3.0 | 193,534 → 193,534 | 193208 / 193208 | 42 / 42 / 7 |
| uncached-large / full-sql | 9.175 / 5.993 | 34.0 / -28.4 | 193,317 → 193,317 | 193208 / 149184 | 21 / 21 / 0 |
| batch / execute | 12.663 / 8.733 | 61.1 / -15.2 | 11,235,043 → 11,235,048 | -91976 / 80 | 70 / 0 / 0 |
| batch / full-sql | 7.352 / 6.494 | 7.0 / -9.4 | 11,235,043 → 11,235,048 | 80 / 80 | 70 / 0 / 0 |

Raw paired summary (`benchmarks/results/m17-mid-c21-source-default-summary.json`) retains native/managed milliseconds, all samples and retained deltas for both engines.

## Instrumented ownership work

Process totals include both SQL-consumption variants, two warmups and seven measured batches per variant. Instrumented elapsed time is not acceptance. SqlSourceCopiedBytes counts exact UTF-8 cache keys; SqlDecodedBytes counts input bytes passed to full UTF-8 decoding. It does not count initial string-to-UTF-8 encoding in Execute or infer retained memory.

| Workload (both consumption variants) | Decoded input bytes | Copied UTF-8 cache-key bytes | Exact cache hits |
| --- | ---: | ---: | ---: |
| first-use | 46,158,336 | 0 | 0 |
| repeated | 360,612 | 180,306 | 4,572 |
| changing | 46,158,336 | 0 | 0 |
| alternating | 46,158,336 | 0 | 0 |
| uncached-large | 55,305,792 | 0 | 0 |
| batch | 648,648,000 | 0 | 0 |

Instrumented work manifest (`benchmarks/results/m17-mid-c21-source-work-manifest.json`). Clean-build timing remains the acceptance evidence.
