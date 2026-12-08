# M15 C19 isolated RTREE default-runtime original warmup diagnostic

Two reversed before/after pairs; identical supplemental harnesses. Original qualification controls remain in the separate 448-case inventory.
Ratios are managed/native median elapsed time. These are additional workloads, not substitutes for original fixtures.
Managed retained memory uses untimed forced-GC samples at the row intervals recorded in each report: a lower bound on peak, not an exact allocator high-water mark.
I/O counters measure VFS bytes/calls; native and managed memory allocators and journal policies differ. See raw reports for contracts and samples.

## extensions

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| skewed5_changing | 9.816 / 7.540 | 6.878 / 13.676 | -11.4 / 80.1 | 94.9263 / 85.5706 → 84.1343 / 154.1509 | 290813816 / 290905736 → 180721896 / 180720936 |

