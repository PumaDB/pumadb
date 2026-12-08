# M15.9–M15.12 BETWEEN and external-insert cause investigation

Two reversed before/after pairs; identical supplemental harnesses. Original qualification controls remain in the separate 448-case inventory.
Ratios are managed/native median elapsed time. These are additional workloads, not substitutes for original fixtures.
Managed retained memory uses untimed forced-GC samples at the row intervals recorded in each report: a lower bound on peak, not an exact allocator high-water mark.
I/O counters measure VFS bytes/calls; native and managed memory allocators and journal policies differ. See raw reports for contracts and samples.

## extensions

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| fts4_large_update | 40.299 / 41.842 | 4.521 / 5.171 | -88.9 / -86.9 | 41.5884 / 42.0928 → 4.6292 / 5.5173 | 23144752 / 23144752 → 6896320 / 6896320 |
| fts4_large_update_explicit_bounds | 4.792 / 5.237 | 4.546 / 4.524 | -11.9 / -11.6 | 5.4730 / 5.2734 → 4.8237 / 4.6600 | 6896576 / 6896576 → 6896576 / 6896576 |
| fts5_large_update | 51.678 / 52.570 | 5.482 / 5.328 | -89.4 / -89.3 | 40.8259 / 40.0060 → 4.3146 / 4.2677 | 21597888 / 21597888 → 5954912 / 5954912 |
| fts5_large_update_explicit_bounds | 5.805 / 5.613 | 5.126 / 5.768 | 6.8 / 0.1 | 4.2489 / 4.2768 → 4.5364 / 4.2797 | 5955168 / 5955168 → 5955168 / 5955168 |
| contentless_large_update | 15.074 / 14.986 | 3.693 / 3.621 | -75.8 / -75.8 | 10.1445 / 9.8910 → 2.4596 / 2.3934 | 14498432 / 14498432 → 3911064 / 3911064 |
| contentless_large_update_explicit_bounds | 3.853 / 3.770 | 3.613 / 3.674 | -4.8 / -0.2 | 2.5739 / 2.4847 → 2.4497 / 2.4801 | 3911320 / 3911320 → 3911320 / 3911320 |
| external_large_insert | 157.919 / 130.285 | 4.428 / 4.416 | -97.4 / -97.4 | 70.9055 / 71.2660 → 1.8774 / 1.8814 | 62498128 / 62498128 → 2941656 / 2941656 |

