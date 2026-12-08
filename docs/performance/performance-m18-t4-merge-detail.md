# M18.9 merge completion and request tails

Two reversed before/after pairs; identical supplemental harnesses. Original qualification controls remain in the separate 448-case inventory.
Ratios are managed/native median elapsed time. These are additional workloads, not substitutes for original fixtures.
Managed retained memory uses untimed forced-GC samples at the row intervals recorded in each report: a lower bound on peak, not an exact allocator high-water mark.
I/O counters measure VFS bytes/calls; native and managed memory allocators and journal policies differ. See raw reports for contracts and samples.

## merge

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| request1 | 1.439 / 1.483 | 1.446 / 1.542 | -9.7 / 4.8 | 1.1351 / 1.0971 → 1.0251 / 1.1503 | 265088 / 265088 → 264040 / 264040 |
| request16 | 1.222 / 1.433 | 1.014 / 1.521 | -9.1 / 1.1 | 1.1390 / 1.0358 → 1.0358 / 1.0477 | 265088 / 265088 → 264040 / 264040 |
| complete16 | 2.039 / 2.157 | 2.094 / 2.111 | -3.5 / -1.6 | 0.4070 / 0.4180 → 0.4028 / 0.4033 | 8536216 / 8536216 → 8527296 / 8527296 |
| complete16_no_geometry_probes | 2.158 / 2.151 | 1.928 / 2.186 | -2.6 / -2.2 | 0.4710 / 0.4960 → 0.4775 / 0.4880 | 8545576 / 8545576 → 8536656 / 8536656 |
| optimize | 2.297 / 2.376 | 2.313 / 2.152 | -3.5 / -3.0 | 5.3143 / 5.3593 → 5.1273 / 5.1960 | 5732080 / 5732080 → 5731032 / 5731032 |
| native_resume | 2.552 / 2.499 | 2.538 / 2.502 | -0.3 / -1.0 | 0.3722 / 0.4046 → 0.4091 / 0.3608 | 8340056 / 8340056 → 8332184 / 8332184 |

## fts4

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| fts4_request1 / NORMAL | 1.126 / 1.090 | 1.091 / 1.089 | 45.9 / -4.5 | — / — → — / — | 960568 / 960568 → 960568 / 960568 |
| fts4_request16 / NORMAL | 1.103 / 1.169 | 1.210 / 1.148 | 10.9 / -1.1 | — / — → — / — | 3415048 / 3415048 → 3415048 / 3415048 |
| fts4_complete16 / NORMAL | 3.120 / 3.193 | 3.136 / 3.102 | -1.5 / -0.9 | — / — → — / — | 13057328 / 13057328 → 13057328 / 13057328 |
| fts4_optimize / NORMAL | 3.001 / 2.772 | 2.959 / 2.932 | -2.3 / -3.8 | — / — → — / — | 9527640 / 9527640 → 9527640 / 9527640 |

