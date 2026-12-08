# M16 paired measurements: m16-qualified-wide

Slowdown = managed median / pinned SQLite median. Both reversed pairs appear separately. These supplemental cases do not change the original 448 denominator.
Fresh prepare, first result, cold observations, allocation samples and complete typed result hashes remain in the linked raw reports. Cold observations include JIT/history and are not repeated startup medians.
Forced managed spill uses the stated per-operator budget; native retains its standard in-memory temporary-storage policy. This is a resource-policy stress comparison, not an equal allocator limit.

| Scenario | Before × | Current × | Managed elapsed change % | Prepare change % | Before → current B/op (pairs) |
| --- | ---: | ---: | ---: | ---: | ---: |
| automatic-join / 10000 / 2048 / 16777216 | 25.607 / 24.862 | 1.141 / 1.094 | -95.5 / -95.6 | 5.0 / 10.4 | 725305258 / 725305573 → 4677168 / 4677168 |
| left-join / 10000 / 2048 / 16777216 | 24.971 / 25.014 | 1.191 / 1.143 | -95.3 / -95.6 | 15.4 / 21.5 | 725305328 / 725304352 → 4677168 / 4677168 |
| miss-join / 10000 / 2048 / 16777216 | 26.063 / 25.776 | 1.155 / 1.123 | -95.6 / -95.8 | 0.2 / 8.8 | 718689976 / 718691037 → 4465728 / 4465728 |
| four-join / 10000 / 2048 / 16777216 | 30.608 / 30.799 | 1.107 / 1.079 | -96.5 / -96.6 | -23.8 / -17.7 | 673738174 / 673738616 → 4511944 / 4511944 |

Repeated >10% flags include preparation and are retained for investigation; an execution gain does not erase a preparation tradeoff.

Hashed manifest (`benchmarks/results/m16-qualified-wide-manifest.json`) · Complete summary and samples (`benchmarks/results/m16-qualified-wide-summary.json`)
