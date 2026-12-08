# M16 paired measurements: m16-wal-fixed

Slowdown = managed median / pinned SQLite median. Both reversed pairs appear separately. These supplemental cases do not change the original 448 denominator.
Fresh prepare, first result, cold observations, allocation samples and complete typed result hashes remain in the linked raw reports. Cold observations include JIT/history and are not repeated startup medians.
Forced managed spill uses the stated per-operator budget; native retains its standard in-memory temporary-storage policy. This is a resource-policy stress comparison, not an equal allocator limit.

| Scenario | Before × | Current × | Managed elapsed change % | Prepare change % | Before → current B/op (pairs) |
| --- | ---: | ---: | ---: | ---: | ---: |
| unaffected / Normal / False | 2.103 / 2.083 | 1.610 / 1.709 | -18.4 / -19.7 | — / — | 6957 / 6957 → 5325 / 5325 |
| affected / Normal / False | 1.652 / 1.635 | 1.521 / 1.527 | -9.6 / -6.8 | — / — | 6957 / 6957 → 14685 / 14685 |
| control / Normal / False | 1.556 / 1.562 | 1.457 / 1.625 | 1.0 / 1.5 | — / — | 4989 / 4989 → 4981 / 4981 |
| unaffected / Normal / True | 2.034 / 2.028 | 1.394 / 1.449 | -30.6 / -28.7 | — / — | 3605 / 3605 → 61 / 61 |
| affected / Normal / True | 2.111 / 1.948 | 1.513 / 1.525 | -27.0 / -24.7 | — / — | 3605 / 3605 → 61 / 61 |
| control / Normal / True | 1.337 / 1.397 | 1.406 / 1.460 | -2.9 / -1.7 | — / — | 61 / 61 → 61 / 61 |
| unaffected / Full / False | 1.326 / 1.299 | 1.281 / 1.253 | -7.1 / -0.8 | — / — | 6957 / 6957 → 5325 / 5325 |
| affected / Full / False | 1.261 / 1.281 | 1.241 / 1.219 | -1.3 / 8.0 | — / — | 6957 / 6957 → 14685 / 14685 |
| control / Full / False | 1.219 / 1.237 | 1.277 / 1.397 | -0.3 / 16.3 | — / — | 4989 / 4989 → 4981 / 4981 |
| unaffected / Full / True | 1.400 / 1.336 | 1.226 / 1.299 | -0.3 / 4.2 | — / — | 3605 / 3605 → 61 / 61 |
| affected / Full / True | 1.326 / 1.425 | 1.206 / 1.399 | -2.3 / 1.0 | — / — | 3605 / 3605 → 61 / 61 |
| control / Full / True | 1.175 / 1.209 | 1.268 / 1.360 | 1.7 / 13.0 | — / — | 61 / 61 → 61 / 61 |

Repeated >10% flags include preparation and are retained for investigation; an execution gain does not erase a preparation tradeoff.

Hashed manifest (`benchmarks/results/m16-wal-fixed-manifest.json`) · Complete summary and samples (`benchmarks/results/m16-wal-fixed-summary.json`)
