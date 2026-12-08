# M16 isolated original-warmup FTS4 default-runtime follow-up

Two reversed before/after pairs; identical supplemental harnesses. Original qualification controls remain in the separate 448-case inventory.
Ratios are managed/native median elapsed time. These are additional workloads, not substitutes for original fixtures.
Managed retained memory uses untimed forced-GC samples at the row intervals recorded in each report: a lower bound on peak, not an exact allocator high-water mark.
I/O counters measure VFS bytes/calls; native and managed memory allocators and journal policies differ. See raw reports for contracts and samples.

## extensions

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| fts4_lookup_token19990 | 2.402 / 1.804 | 2.328 / 2.216 | -8.5 / -48.2 | 0.2964 / 0.4929 → 0.2712 / 0.2541 | 142568 / 142568 → 140848 / 140848 |
| fts4_lookup_token199* | 2.749 / 2.048 | 2.645 / 2.910 | -4.5 / -39.2 | 0.3432 / 0.6042 → 0.3295 / 0.3652 | 273648 / 273648 → 271928 / 271928 |

