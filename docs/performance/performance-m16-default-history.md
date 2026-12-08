# M16 paired measurements: m16-default-history

Runtime: default; query warmup batches: 100; additional prepare warmups: 2000; JIT counters: enabled. This is a runtime-history/instrumentation diagnostic, not a replacement for the original warmup contract.

Slowdown = managed median / pinned SQLite median. Both reversed pairs appear separately. These supplemental cases do not change the original 448 denominator.
Fresh prepare, first result, cold observations, allocation samples and complete typed result hashes remain in the linked raw reports. Cold observations include JIT/history and are not repeated startup medians.
Forced managed spill uses the stated per-operator budget; native retains its standard in-memory temporary-storage policy. This is a resource-policy stress comparison, not an equal allocator limit.

| Scenario | Before × | Current × | Managed elapsed change % | Prepare change % | Before → current B/op (pairs) |
| --- | ---: | ---: | ---: | ---: | ---: |
| range / 1000 / 0 / 16777216 | 117.357 / 116.008 | 120.097 / 114.563 | 0.4 / 0.6 | 2.4 / 1.6 | 7584 / 7584 → 7568 / 7568 |
| between / 1000 / 0 / 16777216 | 119.465 / 64.542 | 116.047 / 68.809 | 0.6 / 8.7 | 11.0 / 2.8 | 7584 / 7584 → 7568 / 7568 |
| clustered / 1000 / 0 / 16777216 | 26.377 / 11.232 | 27.439 / 11.329 | 1.0 / 4.4 | 8.4 / 1.2 | 3288 / 3288 → 3320 / 3320 |
| membership / 1000 / 0 / 16777216 | 32.542 / 9.580 | 31.384 / 9.633 | -2.3 / 2.8 | -5.1 / 2.1 | 12072 / 12072 → 12088 / 12088 |
| aggregate-control / 1000 / 0 / 16777216 | 1.306 / 1.327 | 1.362 / 1.317 | 2.3 / -0.6 | -0.3 / 2.2 | 3728 / 3728 → 3744 / 3744 |
| topk-control / 1000 / 0 / 16777216 | 1.737 / 1.723 | 1.904 / 1.841 | 8.4 / 6.7 | 2.8 / 4.2 | 80008 / 80008 → 79608 / 79608 |
| automatic-join / 1000 / 0 / 16777216 | 1.228 / 1.257 | 0.757 / 0.839 | -37.4 / -34.4 | 14.4 / 22.7 | 1642936 / 1642936 → 471232 / 471232 |
| indexed-join / 1000 / 0 / 16777216 | 8.590 / 4.132 | 8.448 / 3.787 | -6.0 / -5.8 | -7.0 / 0.9 | 16240 / 16240 → 15304 / 15304 |
| mixed-distinct / 1000 / 0 / 16777216 | 6.854 / 5.103 | 5.531 / 3.792 | -28.3 / -25.8 | 21.8 / 33.7 | 23688 / 23688 → 21904 / 21904 |
| materialized / 1000 / 0 / 16777216 | 2.366 / 2.190 | 2.068 / 1.829 | -11.2 / -15.9 | 2.9 / 3.7 | 301496 / 301496 → 301024 / 301024 |
| recursive-control / 1000 / 0 / 16777216 | 3.378 / 3.471 | 3.231 / 3.342 | -3.5 / -4.3 | 4.1 / 5.0 | 44968 / 44968 → 39640 / 39640 |
| range / 10000 / 0 / 16777216 | 12.982 / 12.260 | 17.829 / 12.724 | 35.3 / 0.6 | 3.3 / 3.5 | 7584 / 7584 → 7568 / 7568 |
| between / 10000 / 0 / 16777216 | 12.909 / 12.610 | 17.524 / 12.255 | 29.6 / 0.3 | 3.0 / 2.8 | 7584 / 7584 → 7568 / 7568 |
| clustered / 10000 / 0 / 16777216 | 4.213 / 4.201 | 5.067 / 4.137 | 20.3 / 5.2 | 2.2 / 1.2 | 3288 / 3288 → 3320 / 3320 |
| membership / 10000 / 0 / 16777216 | 5.120 / 5.198 | 6.686 / 5.443 | 29.0 / 7.7 | 1.5 / 3.9 | 12072 / 12072 → 12088 / 12088 |
| aggregate-control / 10000 / 0 / 16777216 | 1.278 / 1.299 | 1.302 / 1.336 | 2.7 / 1.0 | 0.3 / 0.4 | 3728 / 3728 → 3744 / 3744 |
| topk-control / 10000 / 0 / 16777216 | 2.392 / 2.339 | 2.631 / 2.674 | 7.1 / 13.8 | 5.6 / 3.1 | 105280 / 105280 → 104880 / 104880 |
| automatic-join / 10000 / 0 / 16777216 | 1.186 / 1.276 | 0.711 / 0.744 | -40.5 / -41.2 | 4.5 / 3.9 | 16360872 / 16360872 → 4677168 / 4677168 |
| indexed-join / 10000 / 0 / 16777216 | 3.603 / 3.662 | 3.424 / 3.512 | -5.7 / -4.1 | 3.2 / -1.0 | 16240 / 16240 → 15304 / 15304 |
| mixed-distinct / 10000 / 0 / 16777216 | 6.071 / 5.074 | 5.453 / 5.045 | -11.2 / -1.4 | 31.6 / 12.6 | 182088 / 182088 → 180304 / 180304 |
| materialized / 10000 / 0 / 16777216 | 2.026 / 1.973 | 1.878 / 1.664 | -6.0 / -14.2 | -0.5 / 3.5 | 3067352 / 3067352 → 3066880 / 3066880 |
| recursive-control / 10000 / 0 / 16777216 | 2.990 / 3.007 | 2.124 / 2.119 | -28.9 / -26.8 | 0.6 / -1.8 | 44968 / 44968 → 39640 / 39640 |

Repeated >10% flags include preparation and are retained for investigation; an execution gain does not erase a preparation tradeoff.

Hashed manifest (`benchmarks/results/m16-default-history-manifest.json`) · Complete summary and samples (`benchmarks/results/m16-default-history-summary.json`)
