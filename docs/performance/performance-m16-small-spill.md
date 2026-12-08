# M16 paired measurements: m16-small-spill

Runtime: untiered; query warmup batches: 3; additional prepare warmups: 0; JIT counters: disabled.

Slowdown = managed median / pinned SQLite median. Both reversed pairs appear separately. These supplemental cases do not change the original 448 denominator.
Fresh prepare, first result, cold observations, allocation samples and complete typed result hashes remain in the linked raw reports. Cold observations include JIT/history and are not repeated startup medians.
Forced managed spill uses the stated per-operator budget; native retains its standard in-memory temporary-storage policy. This is a resource-policy stress comparison, not an equal allocator limit.

| Scenario | Before × | Current × | Managed elapsed change % | Prepare change % | Before → current B/op (pairs) |
| --- | ---: | ---: | ---: | ---: | ---: |
| block-sort / 1000 / 128 / 1024 | 13.626 / 13.585 | 10.981 / 10.258 | -9.6 / -22.1 | 16.7 / 14.9 | 39912 / 39912 → 16728 / 16728 |
| block-offset / 1000 / 128 / 1024 | 274.920 / 279.843 | 66.639 / 66.857 | -76.1 / -76.3 | 14.6 / 12.4 | 2446480 / 2446480 → 545296 / 545296 |
| topk-control / 1000 / 128 / 1024 | 135.473 / 137.332 | 137.946 / 135.028 | 0.2 / -0.2 | 7.5 / 4.7 | 2405104 / 2405104 → 2404704 / 2404704 |
| mixed-block / 1000 / 128 / 1024 | 437.798 / 435.569 | 93.501 / 93.052 | -78.7 / -78.6 | 16.6 / 14.6 | 2461464 / 2461464 → 495608 / 495608 |

Repeated >10% flags include preparation and are retained for investigation; an execution gain does not erase a preparation tradeoff.

Hashed manifest (`benchmarks/results/m16-small-spill-manifest.json`) · Complete summary and samples (`benchmarks/results/m16-small-spill-summary.json`)
