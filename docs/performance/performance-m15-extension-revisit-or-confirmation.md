# M15.9–M15.12 revisit: isolated cold OR diagnostic

Two reversed before/after pairs; identical supplemental harnesses. Original qualification controls remain in the separate 448-case inventory.
Ratios are managed/native median elapsed time. These are additional workloads, not substitutes for original fixtures.
Managed retained memory uses untimed forced-GC samples at the row intervals recorded in each report: a lower bound on peak, not an exact allocator high-water mark.
I/O counters measure VFS bytes/calls; native and managed memory allocators and journal policies differ. See raw reports for contracts and samples.

## extensions

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| or_cold_limit | 1.127 / 1.350 | 1.216 / 1.182 | -65.0 / -8.7 | 0.6662 / 0.2517 → 0.2327 / 0.2301 | 73584 / 73584 → 73592 / 73592 |

