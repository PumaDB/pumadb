# M15 final original default-runtime cohort follow-up

Two reversed before/after pairs; identical supplemental harnesses. Original qualification controls remain in the separate 448-case inventory.
Ratios are managed/native median elapsed time. These are additional workloads, not substitutes for original fixtures.
Managed retained memory uses untimed forced-GC samples at the row intervals recorded in each report: a lower bound on peak, not an exact allocator high-water mark.
I/O counters measure VFS bytes/calls; native and managed memory allocators and journal policies differ. See raw reports for contracts and samples.

## extensions

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| phrase_cold_limit | 118.380 / 120.348 | 1.322 / 1.665 | -98.3 / -98.9 | 30.7739 / 30.6839 → 0.5342 / 0.3200 | 12081520 / 12081520 → 73768 / 73768 |
| phrase_warm_history | 172.741 / 135.068 | 2.890 / 3.503 | -98.6 / -97.7 | 5.0929 / 3.7681 → 0.0491 / 0.0552 | 119406256 / 119405744 → 687336 / 687336 |
| fts5_large_update | 123.191 / 131.509 | 9.566 / 10.101 | -93.0 / -92.7 | 109.8862 / 108.3632 → 7.6818 / 7.8989 | 96324640 / 96324504 → 5916760 / 5916760 |
| external_large_insert | 125.526 / 118.435 | 6.763 / 5.742 | -95.3 / -95.3 | 58.1186 / 59.0992 → 2.7594 / 2.7675 | 62311528 / 62311504 → 2922296 / 2922360 |
| skewed5_changing | 7.704 / 7.765 | 8.718 / 7.995 | 17.8 / 23.0 | 79.0842 / 77.7082 → 93.1231 / 95.5826 | 291160552 / 291210272 → 180720840 / 180720840 |

## coverage

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| blob_read_64k | 1.939 / 2.004 | 1.936 / 1.979 | -1.5 / 3.2 | — / — → — / — | 4864232 / 4864232 → 4864240 / 4864240 |
| blob_write_64k_NORMAL | 1.959 / 1.660 | 1.773 / 1.660 | 3.5 / -1.0 | — / — → — / — | 5125688 / 5125688 → 5125696 / 5125696 |
| eight_readers_one_writer_NORMAL | 3.334 / 3.089 | 4.047 / 2.963 | 29.2 / -0.7 | — / — → — / — | 6375360 / 6375360 → 6375432 / 6375432 |

