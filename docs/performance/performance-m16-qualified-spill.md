# M16 paired measurements: m16-qualified-spill

Slowdown = managed median / pinned SQLite median. Both reversed pairs appear separately. These supplemental cases do not change the original 448 denominator.
Fresh prepare, first result, cold observations, allocation samples and complete typed result hashes remain in the linked raw reports. Cold observations include JIT/history and are not repeated startup medians.
Forced managed spill uses the stated per-operator budget; native retains its standard in-memory temporary-storage policy. This is a resource-policy stress comparison, not an equal allocator limit.

| Scenario | Before × | Current × | Managed elapsed change % | Prepare change % | Before → current B/op (pairs) |
| --- | ---: | ---: | ---: | ---: | ---: |
| block-sort / 1000 / 128 / 65536 | 14.314 / 14.555 | 1.626 / 1.677 | -88.9 / -88.2 | 28.3 / 28.3 | 39912 / 39912 → 10280 / 10280 |
| block-offset / 1000 / 128 / 65536 | 6.444 / 6.438 | 2.006 / 2.093 | -69.6 / -66.7 | 15.5 / 13.7 | 75480 / 75480 → 51360 / 51360 |
| ordered-distinct / 1000 / 128 / 65536 | 49.876 / 48.672 | 2.900 / 2.844 | -94.1 / -94.1 | 20.3 / 20.6 | 22008 / 22008 → 3384 / 3384 |
| aggregate-control / 1000 / 128 / 65536 | 1.828 / 1.832 | 1.803 / 1.826 | 0.4 / 0.2 | -1.6 / 3.5 | 3792 / 3792 → 3808 / 3808 |
| topk-control / 1000 / 128 / 65536 | 2.331 / 2.246 | 2.254 / 2.338 | -0.5 / 3.7 | 5.0 / 4.0 | 80008 / 80008 → 79608 / 79608 |
| automatic-join / 1000 / 128 / 65536 | 25.495 / 25.094 | 9.321 / 10.711 | -63.4 / -57.4 | 1.5 / -0.7 | 5736338 / 5736338 → 2472356 / 2472356 |
| left-join / 1000 / 128 / 65536 | 24.861 / 24.675 | 9.384 / 10.053 | -62.7 / -59.2 | -4.1 / -4.0 | 5736338 / 5736338 → 2472356 / 2472356 |
| miss-join / 1000 / 128 / 65536 | 25.697 / 25.554 | 9.361 / 9.274 | -64.1 / -64.0 | 2.3 / -0.9 | 5521212 / 5521212 → 2304745 / 2304745 |
| mixed-distinct / 1000 / 128 / 65536 | 6.493 / 6.383 | 4.305 / 4.923 | -31.0 / -22.8 | 17.1 / 19.4 | 23688 / 23688 → 21904 / 21904 |
| mixed-block / 1000 / 128 / 65536 | 6.135 / 6.174 | 2.652 / 2.770 | -57.1 / -55.1 | 15.5 / 13.8 | 94256 / 94256 → 55136 / 55136 |

Repeated >10% flags include preparation and are retained for investigation; an execution gain does not erase a preparation tradeoff.

Hashed manifest (`benchmarks/results/m16-qualified-spill-manifest.json`) · Complete summary and samples (`benchmarks/results/m16-qualified-spill-summary.json`)
