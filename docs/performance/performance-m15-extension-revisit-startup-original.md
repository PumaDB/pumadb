# M15.9–M15.12 revisit: original eight-case default-runtime cohort

Two reversed before/after pairs; identical supplemental harnesses. Original qualification controls remain in the separate 448-case inventory.
Ratios are managed/native median elapsed time. These are additional workloads, not substitutes for original fixtures.
Managed retained memory uses untimed forced-GC samples at the row intervals recorded in each report: a lower bound on peak, not an exact allocator high-water mark.
I/O counters measure VFS bytes/calls; native and managed memory allocators and journal policies differ. See raw reports for contracts and samples.

## extensions

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| phrase_cold_limit | 127.460 / 88.600 | 1.715 / 1.735 | -98.9 / -99.1 | 30.4545 / 34.5463 → 0.3368 / 0.3104 | 12081520 / 12081520 → 72840 / 72840 |
| phrase_warm_history | 163.325 / 104.477 | 2.991 / 2.935 | -98.6 / -98.0 | 5.2294 / 3.7382 → 0.0511 / 0.0496 | 119406256 / 119405744 → 686560 / 686560 |
| fts5_large_update | 132.169 / 131.900 | 8.526 / 9.987 | -93.3 / -93.2 | 109.7001 / 113.1704 → 7.3917 / 7.7100 | 96325016 / 96324472 → 5684768 / 5684768 |
| external_large_insert | 126.197 / 128.115 | 4.877 / 5.849 | -95.7 / -95.9 | 58.6816 / 59.8297 → 2.4969 / 2.4742 | 62311728 / 62311504 → 2674480 / 2674480 |
| skewed5_changing | 6.771 / 7.127 | 2.532 / 2.606 | -63.8 / -63.3 | 78.8742 / 79.1413 → 28.5882 / 29.0286 | 291160744 / 291210272 → 13839840 / 13839840 |

## coverage

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| blob_read_64k | 2.011 / 2.106 | 2.033 / 2.116 | 3.4 / -3.6 | — / — → — / — | 4864232 / 4864232 → 4864240 / 4864240 |
| blob_write_64k_NORMAL | 2.073 / 2.037 | 2.077 / 2.343 | -1.5 / 5.8 | — / — → — / — | 5125688 / 5125688 → 5125696 / 5125696 |
| eight_readers_one_writer_NORMAL | 3.299 / 3.820 | 4.069 / 2.916 | -0.1 / 4.0 | — / — → — / — | 6375360 / 6375360 → 6375432 / 6375432 |

