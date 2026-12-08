# M15 default-runtime compilation diagnostic

Two reversed before/after pairs; identical supplemental harnesses. Original qualification controls remain in the separate 448-case inventory.
Ratios are managed/native median elapsed time. These are additional workloads, not substitutes for original fixtures.
Managed retained memory uses untimed forced-GC samples at the row intervals recorded in each report: a lower bound on peak, not an exact allocator high-water mark.
I/O counters measure VFS bytes/calls; native and managed memory allocators and journal policies differ. See raw reports for contracts and samples.

## extensions

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| phrase_cold_limit | 90.782 / 134.132 | 2.570 / 2.433 | -98.6 / -98.5 | 36.3784 / 34.7215 → 0.5111 / 0.5297 | 12081520 / 12081520 → 73768 / 73768 |
| phrase_warm_history | 110.704 / 119.689 | 3.251 / 2.853 | -97.9 / -98.1 | 4.5117 / 4.5200 → 0.0656 / 0.0615 | 119405792 / 119406064 → 687336 / 686696 |
| fts5_large_update | 119.854 / 123.045 | 9.555 / 10.739 | -92.6 / -92.9 | 127.4053 / 130.1817 → 9.4498 / 9.2465 | 96306368 / 96324912 → 5916784 / 5916760 |
| external_large_insert | 110.886 / 119.665 | 6.523 / 5.273 | -95.3 / -94.9 | 69.9693 / 69.4055 → 3.3071 / 3.5490 | 62311504 / 62311704 → 2922296 / 2922360 |
| skewed5_changing | 8.160 / 8.763 | 9.326 / 8.960 | -3.5 / 15.4 | 104.6792 / 89.4724 → 100.9837 / 103.2426 | 291160552 / 291210464 → 180771072 / 180771072 |

