# M16 paired measurements: m16-pipeline-ablation-default

Runtime: default; query warmup batches: 3; additional prepare warmups: 0; JIT counters: disabled. The candidate is an isolated ablation that removes implementation work; it is not a qualifying production engine. The baseline is C12, not pre-M16 C6.

Slowdown = managed median / pinned SQLite median. Both reversed pairs appear separately. These supplemental cases do not change the original 448 denominator.
Fresh prepare, first result, cold observations, allocation samples and complete typed result hashes remain in the linked raw reports. Cold observations include JIT/history and are not repeated startup medians.
Forced managed spill uses the stated per-operator budget; native retains its standard in-memory temporary-storage policy. This is a resource-policy stress comparison, not an equal allocator limit.

| Scenario | Before × | Current × | Managed elapsed change % | Prepare change % | Before → current B/op (pairs) |
| --- | ---: | ---: | ---: | ---: | ---: |
| range / 1000 / 0 / 16777216 | 125.254 / 129.952 | 124.711 / 128.704 | -0.4 / -0.6 | 1.9 / 0.7 | 7568 / 7568 → 7552 / 7552 |
| between / 1000 / 0 / 16777216 | 121.302 / 124.478 | 119.994 / 122.453 | -0.1 / -0.3 | 0.8 / -1.7 | 7568 / 7568 → 7552 / 7552 |
| clustered / 1000 / 0 / 16777216 | 23.694 / 23.694 | 23.253 / 23.570 | -1.4 / 0.4 | 1.7 / -0.3 | 3320 / 3320 → 3304 / 3304 |
| membership / 1000 / 0 / 16777216 | 31.412 / 32.654 | 31.728 / 32.325 | -0.7 / -1.1 | -0.1 / -0.2 | 12088 / 12088 → 12056 / 12056 |
| aggregate-control / 1000 / 0 / 16777216 | 5.970 / 5.930 | 5.893 / 5.817 | 0.7 / 0.0 | -0.8 / 1.6 | 3808 / 3808 → 3792 / 3792 |
| topk-control / 1000 / 0 / 16777216 | 9.556 / 2.768 | 9.662 / 3.221 | 0.2 / 16.5 | 14.5 / -1.9 | 79608 / 79608 → 79592 / 79592 |
| indexed-join / 1000 / 0 / 16777216 | 12.440 / 12.350 | 13.100 / 12.107 | 2.7 / 1.1 | 16.9 / -2.2 | 15304 / 15304 → 15288 / 15288 |
| materialized / 1000 / 0 / 16777216 | 4.312 / 4.387 | 4.553 / 4.331 | 2.9 / -1.6 | 6.1 / 0.6 | 301024 / 301024 → 300992 / 300992 |
| recursive-control / 1000 / 0 / 16777216 | 6.077 / 5.944 | 6.118 / 5.842 | 1.1 / -2.4 | 3.5 / 0.9 | 39640 / 39640 → 39368 / 39368 |
| range / 10000 / 0 / 16777216 | 99.733 / 87.894 | 96.473 / 84.835 | 1.3 / -0.6 | 15.0 / 0.2 | 7568 / 7568 → 7552 / 7552 |
| between / 10000 / 0 / 16777216 | 96.677 / 90.735 | 95.235 / 75.998 | 1.5 / -0.8 | 13.8 / -1.4 | 7568 / 7568 → 7552 / 7552 |
| clustered / 10000 / 0 / 16777216 | 14.880 / 17.387 | 17.547 / 16.700 | -11.6 / 2.5 | 12.6 / -0.3 | 3320 / 3320 → 3304 / 3304 |
| membership / 10000 / 0 / 16777216 | 25.553 / 21.290 | 25.182 / 23.260 | 2.0 / -3.4 | 8.7 / -0.3 | 12088 / 12088 → 12056 / 12056 |
| aggregate-control / 10000 / 0 / 16777216 | 2.067 / 2.020 | 2.045 / 2.000 | 1.2 / 0.0 | 12.4 / -0.9 | 3808 / 3808 → 3792 / 3792 |
| topk-control / 10000 / 0 / 16777216 | 2.652 / 2.567 | 2.269 / 2.318 | -15.3 / -8.7 | 7.1 / 10.0 | 104880 / 104880 → 104864 / 104864 |
| indexed-join / 10000 / 0 / 16777216 | 12.111 / 10.845 | 12.168 / 11.761 | 1.6 / 11.7 | 6.3 / 5.2 | 15304 / 15304 → 15288 / 15288 |
| materialized / 10000 / 0 / 16777216 | 3.553 / 3.528 | 3.422 / 3.608 | -2.8 / 0.1 | 2.6 / 109.2 | 3066880 / 3066880 → 3066848 / 3066848 |
| recursive-control / 10000 / 0 / 16777216 | 5.126 / 5.059 | 4.805 / 4.846 | -4.2 / 10.3 | 4.5 / 103.6 | 39640 / 39640 → 39368 / 39368 |

Repeated >10% flags include preparation and are retained for investigation; an execution gain does not erase a preparation tradeoff.

Hashed manifest (`benchmarks/results/m16-pipeline-ablation-default-manifest.json`) · Complete summary and samples (`benchmarks/results/m16-pipeline-ablation-default-summary.json`)
