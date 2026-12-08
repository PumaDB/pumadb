# M15 default-runtime exploratory diagnostics

Two reversed before/after pairs; identical supplemental harnesses. Original qualification controls remain in the separate 448-case inventory.
Ratios are managed/native median elapsed time. These are additional workloads, not substitutes for original fixtures.
Managed retained memory uses untimed forced-GC samples at the row intervals recorded in each report: a lower bound on peak, not an exact allocator high-water mark.
I/O counters measure VFS bytes/calls; native and managed memory allocators and journal policies differ. See raw reports for contracts and samples.

## extensions

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| phrase_cold_limit | 116.616 / 119.739 | 1.900 / 1.656 | -98.8 / -99.0 | 30.6646 / 30.5285 → 0.3517 / 0.3135 | 12081520 / 12081520 → 73768 / 73768 |
| phrase_warm_history | 118.816 / 112.870 | 2.935 / 2.703 | -98.3 / -98.4 | 4.1571 / 4.0376 → 0.0463 / 0.0427 | 119406384 / 119405744 → 687336 / 687336 |
| fts5_large_update | 135.901 / 124.582 | 9.809 / 9.908 | -92.9 / -93.0 | 107.3619 / 111.2515 → 7.5728 / 7.8172 | 96324880 / 96324520 → 5916760 / 5916760 |
| external_large_insert | 138.675 / 126.616 | 5.831 / 5.183 | -95.1 / -95.1 | 59.3529 / 59.1295 → 2.9040 / 2.8714 | 62311704 / 62311504 → 2922296 / 2922360 |
| skewed5_changing | 7.507 / 6.355 | 7.925 / 7.987 | 21.1 / 22.6 | 79.2783 / 77.1199 → 95.9865 / 94.5644 | 291210464 / 291210272 → 180720840 / 180720840 |

## coverage

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| blob_read_64k | 1.687 / 1.738 | 2.119 / 2.072 | -15.0 / 0.2 | — / — → — / — | 4864232 / 4864232 → 4864232 / 4864232 |
| blob_write_64k_NORMAL | 2.219 / 1.627 | 1.721 / 2.183 | -5.4 / 3.3 | — / — → — / — | 5125688 / 5115896 → 5125688 / 5115896 |
| eight_readers_one_writer_NORMAL | 3.015 / 3.620 | 3.319 / 3.372 | -6.6 / -6.3 | — / — → — / — | 6375360 / 6237216 → 6375360 / 6237216 |

