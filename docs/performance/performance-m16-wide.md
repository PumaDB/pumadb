# M16 paired measurements: m16-wide

Slowdown = managed median / pinned SQLite median. Both reversed pairs appear separately. These supplemental cases do not change the original 448 denominator.
Fresh prepare, first result, cold observations, allocation samples and complete typed result hashes remain in the linked raw reports. Cold observations include JIT/history and are not repeated startup medians.
Forced managed spill uses the stated per-operator budget; native retains its standard in-memory temporary-storage policy. This is a resource-policy stress comparison, not an equal allocator limit.

| Scenario | Before × | Current × | Managed elapsed change % | Prepare change % | Before → current B/op (pairs) |
| --- | ---: | ---: | ---: | ---: | ---: |
| block-sort / 1000 / 2048 / 16777216 | 24.617 / 25.539 | 1.598 / 1.571 | -93.7 / -93.7 | 33.7 / 29.2 | 39912 / 39912 → 10272 / 10272 |
| block-offset / 1000 / 2048 / 16777216 | 10.208 / 10.287 | 1.785 / 1.803 | -83.3 / -83.3 | 19.1 / 14.9 | 75480 / 75480 → 51352 / 51352 |
| ordered-distinct / 1000 / 2048 / 16777216 | 44.965 / 51.067 | 2.864 / 2.936 | -94.0 / -93.9 | 41.7 / 41.6 | 22008 / 22008 → 3376 / 3376 |
| automatic-join / 1000 / 2048 / 16777216 | 2.341 / 2.390 | 1.399 / 1.404 | -40.5 / -41.7 | -0.0 / 0.4 | 3714936 / 3714936 → 471368 / 471368 |
| left-join / 1000 / 2048 / 16777216 | 2.298 / 2.334 | 1.436 / 1.453 | -37.8 / -38.1 | 9.7 / -4.7 | 3714936 / 3714936 → 471368 / 471368 |
| indexed-join / 1000 / 2048 / 16777216 | 4.995 / 5.029 | 4.741 / 4.760 | -5.1 / -6.8 | -3.6 / -4.7 | 16240 / 16240 → 16008 / 16008 |
| singleton-join / 1000 / 2048 / 16777216 | 2676.896 / 2701.288 | 5.382 / 5.210 | -99.8 / -99.8 | -1.9 / -1.1 | 3043416 / 3043416 → 4776 / 4776 |
| miss-heavy-join / 1000 / 2048 / 16777216 | 2.745 / 2.726 | 1.667 / 1.669 | -38.6 / -38.2 | 3.8 / 4.0 | 3861256 / 3861256 → 496168 / 496168 |
| four-join / 1000 / 2048 / 16777216 | 2.754 / 2.798 | 1.583 / 1.565 | -41.8 / -43.1 | -22.7 / -24.1 | 3281104 / 3281104 → 473312 / 473312 |
| block-sort / 10000 / 2048 / 16777216 | 44.127 / 43.516 | 4.622 / 4.429 | -89.6 / -89.6 | 17.4 / 17.3 | 328128 / 328128 → 39288 / 39288 |
| block-offset / 10000 / 2048 / 16777216 | 33.269 / 31.388 | 3.920 / 3.826 | -88.2 / -88.4 | 14.1 / 6.0 | 409920 / 409920 → 121080 / 121080 |
| ordered-distinct / 10000 / 2048 / 16777216 | 397.916 / 414.832 | 2.786 / 2.782 | -99.3 / -99.3 | 43.6 / 39.6 | 180408 / 180408 → 3376 / 3376 |
| automatic-join / 10000 / 2048 / 16777216 | 25.562 / 25.435 | 1.101 / 1.069 | -95.6 / -95.7 | 11.3 / 4.2 | 725304679 / 725304491 → 4677304 / 4677304 |
| left-join / 10000 / 2048 / 16777216 | 25.195 / 25.686 | 1.116 / 1.116 | -95.6 / -95.6 | -8.5 / 1.5 | 725306431 / 725304488 → 4677304 / 4677304 |
| indexed-join / 10000 / 2048 / 16777216 | 4.913 / 4.898 | 4.806 / 4.669 | -5.7 / -3.8 | 0.6 / 0.1 | 16240 / 16240 → 16008 / 16008 |
| singleton-join / 10000 / 2048 / 16777216 | 451246.298 / 529819.859 | 5.300 / 5.350 | -100.0 / -100.0 | -1.4 / -3.1 | 651347760 / 651347124 → 4776 / 4776 |
| miss-heavy-join / 10000 / 2048 / 16777216 | 26.021 / 26.204 | 1.072 / 1.094 | -95.8 / -95.8 | -3.6 / 3.7 | 724947789 / 724947120 → 4507704 / 4507704 |
| four-join / 10000 / 2048 / 16777216 | 30.524 / 31.528 | 1.047 / 1.075 | -96.6 / -96.6 | -24.5 / -21.3 | 673738337 / 673738226 → 4512408 / 4512408 |

Repeated >10% flags include preparation and are retained for investigation; an execution gain does not erase a preparation tradeoff.

Hashed manifest (`benchmarks/results/m16-wide-manifest.json`) · Complete summary and samples (`benchmarks/results/m16-wide-summary.json`)
