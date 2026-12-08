# M16 paired measurements: m16-access-ablation-untiered

Runtime: untiered; query warmup batches: 3; additional prepare warmups: 0; JIT counters: disabled. The candidate is an isolated ablation that removes implementation work; it is not a qualifying production engine. The baseline is C12, not pre-M16 C6.

Slowdown = managed median / pinned SQLite median. Both reversed pairs appear separately. These supplemental cases do not change the original 448 denominator.
Fresh prepare, first result, cold observations, allocation samples and complete typed result hashes remain in the linked raw reports. Cold observations include JIT/history and are not repeated startup medians.
Forced managed spill uses the stated per-operator budget; native retains its standard in-memory temporary-storage policy. This is a resource-policy stress comparison, not an equal allocator limit.

| Scenario | Before × | Current × | Managed elapsed change % | Prepare change % | Before → current B/op (pairs) |
| --- | ---: | ---: | ---: | ---: | ---: |
| composite / 1000 / 0 / 16777216 | 4.824 / 4.313 | 4.488 / 4.679 | -8.5 / 8.5 | 1.3 / -0.3 | 3320 / 3320 → 3304 / 3304 |
| range / 1000 / 0 / 16777216 | 21.047 / 20.044 | 20.431 / 20.377 | -2.0 / 0.4 | 0.0 / -9.0 | 7568 / 7568 → 7552 / 7552 |
| between / 1000 / 0 / 16777216 | 19.968 / 18.579 | 19.596 / 18.481 | -2.2 / -0.2 | 7.1 / -0.3 | 7568 / 7568 → 7552 / 7552 |
| clustered / 1000 / 0 / 16777216 | 5.557 / 5.212 | 5.604 / 5.522 | -2.1 / 4.9 | -2.7 / -2.1 | 3320 / 3320 → 3304 / 3304 |
| membership / 1000 / 0 / 16777216 | 6.241 / 6.030 | 6.022 / 5.982 | -3.6 / 1.1 | 1.5 / -1.9 | 12088 / 12088 → 12056 / 12056 |
| aggregate-control / 1000 / 0 / 16777216 | 1.782 / 1.750 | 1.747 / 1.813 | -0.6 / 0.6 | 0.3 / -1.2 | 3808 / 3808 → 3808 / 3808 |
| topk-control / 1000 / 0 / 16777216 | 2.335 / 2.393 | 2.206 / 2.219 | -9.2 / -7.0 | 0.1 / 3.5 | 79608 / 79608 → 79592 / 79592 |
| indexed-join / 1000 / 0 / 16777216 | 4.713 / 4.511 | 4.621 / 4.616 | -2.7 / 1.2 | 4.7 / 1.4 | 15304 / 15304 → 15128 / 15128 |
| materialized / 1000 / 0 / 16777216 | 2.248 / 2.106 | 2.106 / 2.052 | -7.8 / -2.6 | 9.9 / 3.8 | 301024 / 301024 → 301008 / 301008 |
| recursive-control / 1000 / 0 / 16777216 | 2.971 / 2.882 | 2.889 / 3.003 | -2.4 / 2.1 | -1.1 / 2.2 | 39640 / 39640 → 39640 / 39640 |
| composite / 10000 / 0 / 16777216 | 3.909 / 3.599 | 3.831 / 3.733 | -2.0 / 5.4 | -4.9 / -1.6 | 3320 / 3320 → 3304 / 3304 |
| range / 10000 / 0 / 16777216 | 21.143 / 20.267 | 19.985 / 19.818 | -4.0 / 2.4 | 1.2 / 0.5 | 7568 / 7568 → 7552 / 7552 |
| between / 10000 / 0 / 16777216 | 21.684 / 21.320 | 19.240 / 20.044 | -2.5 / 1.9 | -0.2 / -1.7 | 7568 / 7568 → 7552 / 7552 |
| clustered / 10000 / 0 / 16777216 | 5.413 / 5.078 | 5.360 / 5.301 | -1.0 / 4.4 | -1.1 / -1.5 | 3320 / 3320 → 3304 / 3304 |
| membership / 10000 / 0 / 16777216 | 6.631 / 6.307 | 5.745 / 6.390 | -1.9 / 2.1 | -0.6 / -0.1 | 12088 / 12088 → 12056 / 12056 |
| aggregate-control / 10000 / 0 / 16777216 | 1.770 / 1.725 | 1.743 / 1.719 | -0.2 / -1.4 | -2.0 / -3.1 | 3808 / 3808 → 3808 / 3808 |
| topk-control / 10000 / 0 / 16777216 | 3.171 / 3.009 | 2.901 / 2.848 | -12.9 / -2.4 | -8.5 / -2.4 | 104880 / 104880 → 104864 / 104864 |
| indexed-join / 10000 / 0 / 16777216 | 4.709 / 4.629 | 4.570 / 4.548 | -3.5 / 3.8 | 1.7 / 0.0 | 15304 / 15304 → 15128 / 15128 |
| materialized / 10000 / 0 / 16777216 | 2.030 / 2.017 | 1.950 / 1.939 | -4.6 / -0.7 | 12.5 / 7.7 | 3066880 / 3066880 → 3066864 / 3066864 |
| recursive-control / 10000 / 0 / 16777216 | 2.881 / 2.924 | 2.933 / 2.807 | 0.3 / 0.5 | 1.0 / -3.3 | 39640 / 39640 → 39640 / 39640 |

Repeated >10% flags include preparation and are retained for investigation; an execution gain does not erase a preparation tradeoff.

Hashed manifest (`benchmarks/results/m16-access-ablation-untiered-manifest.json`) · Complete summary and samples (`benchmarks/results/m16-access-ablation-untiered-summary.json`)
