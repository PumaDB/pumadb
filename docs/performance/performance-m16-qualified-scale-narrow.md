# M16 paired measurements: m16-qualified-scale-narrow

Slowdown = managed median / pinned SQLite median. Both reversed pairs appear separately. These supplemental cases do not change the original 448 denominator.
Fresh prepare, first result, cold observations, allocation samples and complete typed result hashes remain in the linked raw reports. Cold observations include JIT/history and are not repeated startup medians.
Forced managed spill uses the stated per-operator budget; native retains its standard in-memory temporary-storage policy. This is a resource-policy stress comparison, not an equal allocator limit.

| Scenario | Before × | Current × | Managed elapsed change % | Prepare change % | Before → current B/op (pairs) |
| --- | ---: | ---: | ---: | ---: | ---: |
| scalar-once / 100000 / 0 / 16777216 | 19842.712 / 17937.748 | 5.443 / 5.244 | -100.0 / -100.0 | 16.6 / 19.5 | 6646968 / 6646968 → 5312 / 5312 |
| count / 100000 / 0 / 16777216 | 477.398 / 460.975 | 1.000 / 1.015 | -99.7 / -99.7 | -14.5 / -5.3 | 3920 / 3920 → 1048 / 1048 |
| clustered-count / 100000 / 0 / 16777216 | 1510.737 / 1684.238 | 1.019 / 0.987 | -99.9 / -99.9 | -17.1 / -10.9 | 53602928 / 53602928 → 1048 / 1048 |
| max / 100000 / 0 / 16777216 | 36100.685 / 36651.286 | 3.506 / 3.697 | -100.0 / -100.0 | -1.3 / -5.2 | 6643520 / 6643520 → 2328 / 2328 |
| min / 100000 / 0 / 16777216 | 27668.533 / 27855.067 | 3.520 / 2.966 | -100.0 / -100.0 | 6.7 / 6.2 | 3203216 / 3203216 → 2384 / 2384 |
| prefix-max / 100000 / 0 / 16777216 | 4975.262 / 5018.441 | 4.320 / 4.048 | -99.9 / -99.9 | -1.5 / -2.3 | 3763640 / 3763640 → 2448 / 2448 |
| residual-max / 100000 / 0 / 16777216 | 2186.293 / 2790.267 | 2.400 / 2.258 | -99.9 / -99.9 | 2.5 / 0.1 | 564096 / 564096 → 2544 / 2544 |
| aggregate-control / 100000 / 0 / 16777216 | 1.692 / 1.728 | 1.684 / 1.690 | 0.1 / -0.1 | 9.0 / 13.7 | 3792 / 3792 → 3808 / 3808 |

Repeated >10% flags include preparation and are retained for investigation; an execution gain does not erase a preparation tradeoff.

Hashed manifest (`benchmarks/results/m16-qualified-scale-narrow-manifest.json`) · Complete summary and samples (`benchmarks/results/m16-qualified-scale-narrow-summary.json`)
