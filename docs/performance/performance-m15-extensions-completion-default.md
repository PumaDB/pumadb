# M15 final default-runtime controls

Two reversed before/after pairs; identical supplemental harnesses. Original qualification controls remain in the separate 448-case inventory.
Ratios are managed/native median elapsed time. These are additional workloads, not substitutes for original fixtures.
Managed retained memory uses untimed forced-GC samples at the row intervals recorded in each report: a lower bound on peak, not an exact allocator high-water mark.
I/O counters measure VFS bytes/calls; native and managed memory allocators and journal policies differ. See raw reports for contracts and samples.

## extensions

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| phrase_cold_limit | 98.397 / 132.290 | 1.823 / 2.013 | -98.9 / -98.9 | 32.0654 / 35.7004 → 0.3467 / 0.3844 | 12081520 / 12081520 → 73768 / 73768 |
| phrase_warm_history | 136.896 / 148.582 | 2.187 / 2.926 | -98.0 / -98.3 | 4.1851 / 4.4568 → 0.0604 / 0.0530 | 119405792 / 119406256 → 687336 / 686696 |
| fts5_large_update | 146.208 / 134.248 | 8.673 / 11.039 | -93.2 / -92.8 | 112.8727 / 128.8780 → 7.7190 / 9.2619 | 96325744 / 96324896 → 5916760 / 5916760 |
| external_large_insert | 105.686 / 112.090 | 5.988 / 5.174 | -95.3 / -94.9 | 62.0379 / 67.8145 → 2.9222 / 3.4716 | 62311704 / 62311704 → 2922360 / 2922360 |
| skewed5_changing | 7.441 / 7.985 | 7.787 / 10.943 | 27.5 / 18.8 | 78.3465 / 89.4592 → 99.8790 / 106.2391 | 291160744 / 291210464 → 180720840 / 180751640 |

## coverage

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| blob_read_64k | 2.114 / 1.701 | 1.764 / 1.778 | 4.7 / -6.0 | — / — → — / — | 4864232 / 4864232 → 4864240 / 4864240 |
| blob_write_64k_NORMAL | 2.221 / 1.918 | 1.754 / 1.677 | 5.2 / -0.7 | — / — → — / — | 5125688 / 5102968 → 5115904 / 5125696 |
| eight_readers_one_writer_NORMAL | 3.640 / 2.730 | 4.723 / 3.307 | 15.4 / 13.6 | — / — → — / — | 6375360 / 6120864 → 6237368 / 6375432 |

