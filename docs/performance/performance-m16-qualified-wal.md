# M16 paired measurements: m16-qualified-wal

Slowdown = managed median / pinned SQLite median. Both reversed pairs appear separately. These supplemental cases do not change the original 448 denominator.
Fresh prepare, first result, cold observations, allocation samples and complete typed result hashes remain in the linked raw reports. Cold observations include JIT/history and are not repeated startup medians.
Forced managed spill uses the stated per-operator budget; native retains its standard in-memory temporary-storage policy. This is a resource-policy stress comparison, not an equal allocator limit.

| Scenario | Before × | Current × | Managed elapsed change % | Prepare change % | Before → current B/op (pairs) |
| --- | ---: | ---: | ---: | ---: | ---: |
| unaffected / Normal / False | 2.003 / 2.111 | 1.672 / 1.583 | -19.9 / -17.4 | — / — | 6957 / 6957 → 5325 / 5325 |
| affected / Normal / False | 1.595 / 1.631 | 1.458 / 1.546 | -6.9 / -4.4 | — / — | 6957 / 6957 → 14685 / 14685 |
| control / Normal / False | 1.595 / 1.654 | 1.596 / 1.529 | -0.7 / -6.2 | — / — | 4989 / 4989 → 4981 / 4981 |
| unaffected / Normal / True | 2.060 / 1.978 | 1.433 / 1.373 | -29.8 / -32.0 | — / — | 3605 / 3605 → 61 / 61 |
| affected / Normal / True | 1.966 / 2.064 | 1.492 / 1.672 | -23.5 / -18.9 | — / — | 3605 / 3605 → 61 / 61 |
| control / Normal / True | 1.429 / 1.434 | 1.459 / 1.403 | -1.4 / 0.9 | — / — | 61 / 61 → 61 / 61 |
| unaffected / Full / False | 1.286 / 1.309 | 1.212 / 1.189 | -8.6 / -13.2 | — / — | 6957 / 6957 → 5325 / 5325 |
| affected / Full / False | 1.219 / 1.245 | 1.184 / 1.363 | -2.3 / 10.5 | — / — | 6957 / 6957 → 14685 / 14685 |
| control / Full / False | 1.238 / 1.222 | 1.239 / 1.231 | -0.7 / -2.0 | — / — | 4989 / 4989 → 4981 / 4981 |
| unaffected / Full / True | 1.318 / 1.296 | 1.187 / 1.164 | -11.8 / -13.2 | — / — | 3605 / 3605 → 61 / 61 |
| affected / Full / True | 1.379 / 1.350 | 1.332 / 1.220 | -2.4 / -9.8 | — / — | 3605 / 3605 → 61 / 61 |
| control / Full / True | 1.173 / 1.197 | 1.215 / 1.199 | 1.2 / -2.6 | — / — | 61 / 61 → 61 / 61 |

Repeated >10% flags include preparation and are retained for investigation; an execution gain does not erase a preparation tradeoff.

Hashed manifest (`benchmarks/results/m16-qualified-wal-manifest.json`) · Complete summary and samples (`benchmarks/results/m16-qualified-wal-summary.json`)
