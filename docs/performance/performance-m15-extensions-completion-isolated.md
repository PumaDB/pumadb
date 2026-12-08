# M15 RTREE isolated original-warmup diagnostic

Two reversed before/after pairs; identical supplemental harnesses. Original qualification controls remain in the separate 448-case inventory.
Ratios are managed/native median elapsed time. These are additional workloads, not substitutes for original fixtures.
Managed retained memory uses untimed forced-GC samples at the row intervals recorded in each report: a lower bound on peak, not an exact allocator high-water mark.
I/O counters measure VFS bytes/calls; native and managed memory allocators and journal policies differ. See raw reports for contracts and samples.

## extensions

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| skewed5_changing | 7.586 / 7.653 | 5.867 / 8.878 | -12.5 / 19.5 | 86.3794 / 90.2680 → 75.5746 / 107.9079 | 290902416 / 290812856 → 180761336 / 180721896 |

