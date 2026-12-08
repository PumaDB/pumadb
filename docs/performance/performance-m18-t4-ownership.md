# M18.9 posting ownership and mutation memory

Two reversed before/after pairs; identical supplemental harnesses. Original qualification controls remain in the separate 448-case inventory.
Ratios are managed/native median elapsed time. These are additional workloads, not substitutes for original fixtures.
Managed retained memory uses untimed forced-GC samples at the row intervals recorded in each report: a lower bound on peak, not an exact allocator high-water mark.
I/O counters measure VFS bytes/calls; native and managed memory allocators and journal policies differ. See raw reports for contracts and samples.

## extensions

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| fts4_large_insert | 3.352 / 3.240 | 3.058 / 3.132 | -0.5 / -2.1 | 2.6613 / 2.6178 → 2.6481 / 2.5620 | 3580408 / 3580408 → 3455504 / 3455504 |
| fts4_large_update | 4.592 / 4.477 | 4.285 / 4.488 | -3.0 / -0.9 | 4.6059 / 4.6116 → 4.4690 / 4.5683 | 5824720 / 5824720 → 5690600 / 5690600 |
| fts4_large_delete | 3.460 / 3.243 | 3.427 / 3.496 | -1.9 / 0.2 | 3.0414 / 2.9967 → 2.9850 / 3.0034 | 3855920 / 3855920 → 3728760 / 3728760 |
| fts5_large_insert | 3.259 / 3.323 | 3.340 / 3.085 | -3.4 / -4.3 | 1.8121 / 1.8179 → 1.7502 / 1.7399 | 2565024 / 2565024 → 2565024 / 2565024 |
| fts5_large_update | 4.453 / 4.354 | 4.108 / 4.101 | -2.2 / -1.3 | 3.4470 / 3.4618 → 3.3726 / 3.4163 | 4705272 / 4705272 → 4705272 / 4705272 |
| fts5_large_delete | 4.051 / 3.992 | 4.157 / 3.972 | -0.2 / -2.7 | 2.2076 / 2.2073 → 2.2030 / 2.1486 | 2796680 / 2796680 → 2795632 / 2795632 |
| contentless_large_insert | 3.507 / 3.934 | 3.757 / 4.287 | -0.8 / 2.5 | 1.6586 / 1.7230 → 1.6457 / 1.7661 | 2547552 / 2547552 → 2547552 / 2547552 |
| contentless_large_update | 3.316 / 3.365 | 3.220 / 3.494 | -2.6 / -0.1 | 2.3547 / 2.2986 → 2.2924 / 2.2955 | 3142696 / 3142696 → 3142696 / 3142696 |
| contentless_large_delete | 1.690 / 1.900 | 1.909 / 1.918 | 18.7 / 1.7 | 0.6945 / 0.8017 → 0.8245 / 0.8150 | 723552 / 723552 → 723552 / 723552 |

