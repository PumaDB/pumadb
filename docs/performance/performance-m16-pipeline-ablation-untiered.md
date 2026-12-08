# M16 paired measurements: m16-pipeline-ablation-untiered

Runtime: untiered; query warmup batches: 3; additional prepare warmups: 0; JIT counters: disabled. The candidate is an isolated ablation that removes implementation work; it is not a qualifying production engine. The baseline is C12, not pre-M16 C6.

Slowdown = managed median / pinned SQLite median. Both reversed pairs appear separately. These supplemental cases do not change the original 448 denominator.
Fresh prepare, first result, cold observations, allocation samples and complete typed result hashes remain in the linked raw reports. Cold observations include JIT/history and are not repeated startup medians.
Forced managed spill uses the stated per-operator budget; native retains its standard in-memory temporary-storage policy. This is a resource-policy stress comparison, not an equal allocator limit.

| Scenario | Before × | Current × | Managed elapsed change % | Prepare change % | Before → current B/op (pairs) |
| --- | ---: | ---: | ---: | ---: | ---: |
| range / 1000 / 0 / 16777216 | 20.098 / 19.771 | 19.888 / 20.163 | 0.2 / 0.0 | -1.0 / -2.4 | 7568 / 7568 → 7552 / 7552 |
| between / 1000 / 0 / 16777216 | 18.035 / 19.408 | 20.615 / 19.314 | 5.7 / -1.8 | 0.3 / -3.6 | 7568 / 7568 → 7552 / 7552 |
| clustered / 1000 / 0 / 16777216 | 5.348 / 5.248 | 5.188 / 5.332 | -0.5 / -0.5 | 1.8 / -7.3 | 3320 / 3320 → 3304 / 3304 |
| membership / 1000 / 0 / 16777216 | 5.838 / 6.080 | 5.909 / 6.049 | 2.1 / 0.7 | 12.5 / -0.1 | 12088 / 12088 → 12056 / 12056 |
| aggregate-control / 1000 / 0 / 16777216 | 1.801 / 1.771 | 1.750 / 1.711 | 1.0 / -0.4 | 1.4 / 1.5 | 3808 / 3808 → 3792 / 3792 |
| topk-control / 1000 / 0 / 16777216 | 2.363 / 2.269 | 2.253 / 2.217 | -6.4 / -1.0 | -1.3 / -2.6 | 79608 / 79608 → 79592 / 79592 |
| indexed-join / 1000 / 0 / 16777216 | 4.512 / 4.536 | 4.491 / 4.557 | -1.8 / -0.6 | -1.4 / -1.7 | 15304 / 15304 → 15288 / 15288 |
| materialized / 1000 / 0 / 16777216 | 2.068 / 2.060 | 1.988 / 2.099 | 1.7 / 1.2 | 1.9 / -0.3 | 301024 / 301024 → 300992 / 300992 |
| recursive-control / 1000 / 0 / 16777216 | 2.753 / 2.877 | 2.846 / 2.944 | 1.8 / 1.4 | 1.2 / 3.5 | 39640 / 39640 → 39368 / 39368 |
| range / 10000 / 0 / 16777216 | 19.682 / 19.927 | 20.381 / 19.962 | 0.4 / -4.4 | -1.3 / -2.1 | 7568 / 7568 → 7552 / 7552 |
| between / 10000 / 0 / 16777216 | 19.454 / 19.756 | 21.160 / 20.614 | 0.4 / -2.1 | 0.5 / -2.9 | 7568 / 7568 → 7552 / 7552 |
| clustered / 10000 / 0 / 16777216 | 5.019 / 5.190 | 5.022 / 5.134 | -2.2 / -1.1 | -1.3 / -6.1 | 3320 / 3320 → 3304 / 3304 |
| membership / 10000 / 0 / 16777216 | 6.288 / 6.578 | 6.312 / 6.368 | 3.2 / -1.6 | -0.9 / -1.1 | 12088 / 12088 → 12056 / 12056 |
| aggregate-control / 10000 / 0 / 16777216 | 1.748 / 1.765 | 1.765 / 1.653 | -0.6 / -0.4 | -0.6 / 1.0 | 3808 / 3808 → 3792 / 3792 |
| topk-control / 10000 / 0 / 16777216 | 3.106 / 3.035 | 3.050 / 2.863 | -0.4 / -4.9 | 2.7 / -7.7 | 104880 / 104880 → 104864 / 104864 |
| indexed-join / 10000 / 0 / 16777216 | 4.527 / 4.633 | 4.450 / 4.382 | 1.0 / -3.3 | -22.5 / 1.4 | 15304 / 15304 → 15288 / 15288 |
| materialized / 10000 / 0 / 16777216 | 1.905 / 1.958 | 1.826 / 1.839 | -3.0 / -4.2 | 3.0 / 0.7 | 3066880 / 3066880 → 3066848 / 3066848 |
| recursive-control / 10000 / 0 / 16777216 | 2.914 / 2.951 | 2.759 / 2.860 | -0.5 / 0.9 | 0.2 / 5.6 | 39640 / 39640 → 39368 / 39368 |

Repeated >10% flags include preparation and are retained for investigation; an execution gain does not erase a preparation tradeoff.

Hashed manifest (`benchmarks/results/m16-pipeline-ablation-untiered-manifest.json`) · Complete summary and samples (`benchmarks/results/m16-pipeline-ablation-untiered-summary.json`)
