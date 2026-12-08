# M16 paired measurements: m16-qualified-scale-wide

Slowdown = managed median / pinned SQLite median. Both reversed pairs appear separately. These supplemental cases do not change the original 448 denominator.
Fresh prepare, first result, cold observations, allocation samples and complete typed result hashes remain in the linked raw reports. Cold observations include JIT/history and are not repeated startup medians.
Forced managed spill uses the stated per-operator budget; native retains its standard in-memory temporary-storage policy. This is a resource-policy stress comparison, not an equal allocator limit.

| Scenario | Before × | Current × | Managed elapsed change % | Prepare change % | Before → current B/op (pairs) |
| --- | ---: | ---: | ---: | ---: | ---: |
| scalar-once / 1000 / 256 / 16777216 | 228.233 / 220.583 | 5.444 / 4.929 | -97.6 / -97.8 | 16.3 / 13.0 | 74208 / 74208 → 6152 / 6152 |
| count / 1000 / 256 / 16777216 | 150.956 / 144.266 | 2.522 / 2.554 | -98.4 / -98.5 | -18.5 / -17.7 | 3920 / 3920 → 1048 / 1048 |
| clustered-count / 1000 / 256 / 16777216 | 647.893 / 588.389 | 2.592 / 2.497 | -99.6 / -99.6 | -15.6 / -15.0 | 538928 / 538928 → 1048 / 1048 |
| max / 1000 / 256 / 16777216 | 448.825 / 414.570 | 4.250 / 3.821 | -99.1 / -99.2 | 8.0 / 0.2 | 69920 / 69920 → 2328 / 2328 |
| min / 1000 / 256 / 16777216 | 388.276 / 315.806 | 3.817 / 3.635 | -99.0 / -99.1 | 4.8 / -2.8 | 35216 / 35216 → 2384 / 2384 |
| prefix-max / 1000 / 256 / 16777216 | 69.414 / 68.384 | 3.865 / 3.760 | -94.3 / -95.3 | 5.4 / -3.9 | 41240 / 41240 → 2448 / 2448 |
| residual-max / 1000 / 256 / 16777216 | 51.006 / 49.664 | 2.895 / 2.865 | -94.3 / -94.6 | 4.7 / 0.5 | 9592 / 9592 → 2480 / 2480 |
| aggregate-control / 1000 / 256 / 16777216 | 1.725 / 1.727 | 1.757 / 1.709 | 0.4 / 0.1 | 4.4 / 3.9 | 3792 / 3792 → 3808 / 3808 |
| scalar-once / 10000 / 256 / 16777216 | 1772.132 / 2043.570 | 4.120 / 4.250 | -99.8 / -99.8 | -0.5 / 1.7 | 671808 / 671808 → 6152 / 6152 |
| count / 10000 / 256 / 16777216 | 597.762 / 538.688 | 2.029 / 2.065 | -99.7 / -99.7 | -15.4 / -15.4 | 3920 / 3920 → 1048 / 1048 |
| clustered-count / 10000 / 256 / 16777216 | 2525.270 / 2198.376 | 1.682 / 1.903 | -99.9 / -99.9 | -14.0 / -17.3 | 5362928 / 5362928 → 1048 / 1048 |
| max / 10000 / 256 / 16777216 | 4705.253 / 4312.646 | 4.150 / 3.826 | -99.9 / -99.9 | -3.7 / -3.1 | 667520 / 667520 → 2328 / 2328 |
| min / 10000 / 256 / 16777216 | 3583.912 / 3428.599 | 3.762 / 3.655 | -99.9 / -99.9 | -3.5 / -3.8 | 323216 / 323216 → 2384 / 2384 |
| prefix-max / 10000 / 256 / 16777216 | 614.560 / 625.250 | 3.787 / 3.653 | -99.4 / -99.5 | -0.9 / -2.9 | 379640 / 379640 → 2448 / 2448 |
| residual-max / 10000 / 256 / 16777216 | 533.223 / 517.484 | 2.300 / 2.355 | -99.5 / -99.5 | 4.7 / 0.8 | 59720 / 59720 → 2640 / 2640 |
| aggregate-control / 10000 / 256 / 16777216 | 2.416 / 2.363 | 2.438 / 2.418 | 1.4 / 0.7 | -5.8 / -9.7 | 3792 / 3792 → 3808 / 3808 |
| scalar-once / 100000 / 256 / 16777216 | 17819.040 / 14719.800 | 4.356 / 4.089 | -100.0 / -100.0 | 2.7 / 4.1 | 6647808 / 6647808 → 6152 / 6152 |
| count / 100000 / 256 / 16777216 | 409.805 / 449.885 | 1.021 / 1.029 | -99.7 / -99.7 | -12.5 / -13.7 | 3920 / 3920 → 1048 / 1048 |
| clustered-count / 100000 / 256 / 16777216 | 1714.940 / 1545.602 | 1.094 / 1.118 | -99.9 / -99.9 | -3.3 / 0.1 | 53602928 / 53602928 → 1048 / 1048 |
| max / 100000 / 256 / 16777216 | 39713.100 / 32447.748 | 3.697 / 3.955 | -100.0 / -100.0 | -4.0 / -4.6 | 6643520 / 6643520 → 2328 / 2328 |
| min / 100000 / 256 / 16777216 | 30584.203 / 12765.927 | 3.520 / 3.360 | -100.0 / -100.0 | -3.3 / -1.9 | 3203216 / 3203216 → 2384 / 2384 |
| prefix-max / 100000 / 256 / 16777216 | 5064.318 / 4966.800 | 3.520 / 3.360 | -99.9 / -99.9 | -0.4 / -3.3 | 3763640 / 3763640 → 2448 / 2448 |
| residual-max / 100000 / 256 / 16777216 | 6753.231 / 6522.937 | 2.536 / 2.336 | -99.9 / -100.0 | -1.8 / 0.3 | 564096 / 564096 → 2544 / 2544 |
| aggregate-control / 100000 / 256 / 16777216 | 2.172 / 1.847 | 2.167 / 2.162 | -0.1 / 0.1 | 0.1 / 0.6 | 3792 / 3792 → 3808 / 3808 |

Repeated >10% flags include preparation and are retained for investigation; an execution gain does not erase a preparation tradeoff.

Hashed manifest (`benchmarks/results/m16-qualified-scale-wide-manifest.json`) · Complete summary and samples (`benchmarks/results/m16-qualified-scale-wide-summary.json`)
