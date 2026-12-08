# M15.9–M15.12 C19 default-runtime experiment

Two reversed before/after pairs; identical supplemental harnesses. Original qualification controls remain in the separate 448-case inventory.
Ratios are managed/native median elapsed time. These are additional workloads, not substitutes for original fixtures.
Managed retained memory uses untimed forced-GC samples at the row intervals recorded in each report: a lower bound on peak, not an exact allocator high-water mark.
I/O counters measure VFS bytes/calls; native and managed memory allocators and journal policies differ. See raw reports for contracts and samples.

## extensions

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| phrase_cold_limit | 122.762 / 122.081 | 1.742 / 1.857 | -99.0 / -98.9 | 31.2955 / 30.8774 → 0.3230 / 0.3235 | 12081520 / 12081520 → 73768 / 73768 |
| phrase_warm_history | 141.514 / 147.990 | 2.727 / 2.751 | -98.6 / -98.8 | 4.5032 / 5.6692 → 0.0439 / 0.0443 | 119405792 / 119406896 → 686696 / 686696 |
| fts5_large_update | 127.546 / 119.947 | 9.992 / 9.871 | -92.6 / -93.0 | 105.3529 / 110.5910 → 7.7735 / 7.7684 | 96304672 / 96324880 → 5916760 / 5916760 |
| external_large_insert | 112.718 / 138.598 | 6.622 / 6.648 | -95.4 / -95.3 | 59.9660 / 59.8745 → 2.7547 / 2.7857 | 62311704 / 62311704 → 2922360 / 2922360 |
| skewed5_changing | 7.235 / 7.221 | 11.397 / 8.926 | 58.8 / 26.8 | 76.8858 / 75.9682 → 122.1074 / 96.3512 | 291160744 / 291160744 → 180964960 / 180720840 |

## coverage

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| blob_read_64k | 1.917 / 1.929 | 1.967 / 2.084 | -0.7 / -2.4 | — / — → — / — | 4864232 / 4864232 → 4864232 / 4864232 |
| blob_write_64k_NORMAL | 1.701 / 2.163 | 2.025 / 2.119 | -11.8 / 5.1 | — / — → — / — | 5102968 / 5125688 → 5115896 / 5115896 |
| eight_readers_one_writer_NORMAL | 2.494 / 2.644 | 3.682 / 3.621 | 33.9 / 39.9 | — / — → — / — | 6121112 / 6375360 → 6237216 / 6237216 |

