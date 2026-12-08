# M15 RTREE longer runtime-history diagnostic

Two reversed before/after pairs; identical supplemental harnesses. Original qualification controls remain in the separate 448-case inventory.
Ratios are managed/native median elapsed time. These are additional workloads, not substitutes for original fixtures.
Managed retained memory uses untimed forced-GC samples at the row intervals recorded in each report: a lower bound on peak, not an exact allocator high-water mark.
I/O counters measure VFS bytes/calls; native and managed memory allocators and journal policies differ. See raw reports for contracts and samples.

## extensions

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| skewed5_changing | 6.443 / 6.784 | 5.006 / 5.391 | -26.0 / -21.4 | 78.8847 / 77.4341 → 58.3598 / 60.8769 | 290882368 / 290883088 → 180772096 / 180772096 |

