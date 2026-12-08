# M16 retained eight startup controls

Two reversed before/after pairs; identical supplemental harnesses. Original qualification controls remain in the separate 448-case inventory.
Ratios are managed/native median elapsed time. These are additional workloads, not substitutes for original fixtures.
Managed retained memory uses untimed forced-GC samples at the row intervals recorded in each report: a lower bound on peak, not an exact allocator high-water mark.
I/O counters measure VFS bytes/calls; native and managed memory allocators and journal policies differ. See raw reports for contracts and samples.

## extensions

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| phrase_cold_limit | 1.488 / 1.674 | 1.598 / 1.529 | -33.8 / -3.7 | 0.4684 / 0.3065 → 0.3097 / 0.2950 | 72840 / 72840 → 66232 / 66232 |
| phrase_warm_history | 2.818 / 3.080 | 2.810 / 2.976 | -7.3 / -15.2 | 0.0482 / 0.0539 → 0.0425 / 0.0428 | 686560 / 686560 → 584648 / 584648 |
| fts5_large_update | 9.224 / 7.811 | 9.616 / 10.528 | -1.5 / -1.1 | 7.3881 / 7.6465 → 7.2790 / 7.5593 | 5684792 / 5684768 → 5684832 / 5684832 |
| external_large_insert | 5.363 / 5.109 | 5.637 / 4.270 | -10.7 / 4.2 | 2.6761 / 2.5543 → 2.3902 / 2.6604 | 2674480 / 2674480 → 2673968 / 2673968 |
| skewed5_changing | 2.702 / 2.731 | 2.562 / 2.518 | 4.3 / 0.9 | 27.6863 / 27.2959 → 28.8846 / 27.5440 | 13839840 / 13839840 → 13840208 / 13840208 |

## coverage

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| blob_read_64k | 2.076 / 2.120 | 2.107 / 1.732 | 2.9 / 8.5 | — / — → — / — | 4864240 / 4864240 → 4865880 / 4865880 |
| blob_write_64k_NORMAL | 1.770 / 1.768 | 1.545 / 2.215 | -5.6 / -1.0 | — / — → — / — | 5125696 / 5125696 → 5127336 / 5117544 |
| eight_readers_one_writer_NORMAL | 2.944 / 3.514 | 2.537 / 3.703 | -2.5 / 28.5 | — / — → — / — | 6376560 / 6375432 → 6397536 / 6258344 |

