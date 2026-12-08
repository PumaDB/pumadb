# M15 C19 isolated RTREE default-runtime longer warmup diagnostic

Two reversed before/after pairs; identical supplemental harnesses. Original qualification controls remain in the separate 448-case inventory.
Ratios are managed/native median elapsed time. These are additional workloads, not substitutes for original fixtures.
Managed retained memory uses untimed forced-GC samples at the row intervals recorded in each report: a lower bound on peak, not an exact allocator high-water mark.
I/O counters measure VFS bytes/calls; native and managed memory allocators and journal policies differ. See raw reports for contracts and samples.

## extensions

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| skewed5_changing | 6.516 / 6.127 | 4.322 / 5.761 | -24.5 / -20.0 | 67.3199 / 66.1852 → 50.8360 / 52.9190 | 290883216 / 290932936 → 180772096 / 180816216 |

