# M15 final coverage and merge probe pilot

Two reversed before/after pairs; identical supplemental harnesses. Original qualification controls remain in the separate 448-case inventory.
Ratios are managed/native median elapsed time. These are additional workloads, not substitutes for original fixtures.
Managed retained memory uses untimed forced-GC samples at the row intervals recorded in each report: a lower bound on peak, not an exact allocator high-water mark.
I/O counters measure VFS bytes/calls; native and managed memory allocators and journal policies differ. See raw reports for contracts and samples.

## extensions

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| fts4_contentless_large_insert | 136.224 / 125.250 | 116.164 / 124.284 | -12.1 / -5.2 | 84.1862 / 78.9076 → 73.9965 / 74.8187 | 70438424 / 70438424 → 63435096 / 63435096 |
| fts4_external_large_insert | 114.310 / 110.071 | 106.872 / 107.021 | -10.4 / -6.2 | 82.3030 / 80.5723 → 73.7419 / 75.5570 | 70833504 / 70833504 → 63830688 / 63830688 |

## merge

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| request1 | 1.717 / 1.313 | 1.472 / 1.289 | 5.8 / 4.3 | 1.1589 / 1.1228 → 1.2259 / 1.1708 | 309040 / 309040 → 291152 / 291152 |
| request16 | 1.188 / 1.410 | 1.497 / 1.676 | 3.3 / 9.9 | 1.1272 / 1.1269 → 1.1646 / 1.2387 | 309040 / 309040 → 291152 / 291152 |
| complete16 | 2.283 / 2.235 | 2.549 / 2.552 | 12.6 / 14.8 | 0.3901 / 0.3786 → 0.4410 / 0.4797 | 7878608 / 7878608 → 10389560 / 10389560 |
| complete16_no_geometry_probes | 2.331 / 2.270 | 2.669 / 2.515 | 11.9 / 13.6 | 0.4263 / 0.4385 → 0.4594 / 0.4496 | 7887968 / 7887968 → 10398920 / 10398920 |
| optimize | 2.654 / 2.420 | 2.495 / 2.484 | 0.5 / -7.4 | 5.9717 / 6.2563 → 6.0043 / 5.7937 | 6337808 / 6337808 → 5904488 / 5904488 |
| native_resume | 2.792 / 2.794 | 2.803 / 2.772 | -0.2 / -0.1 | 0.3425 / 0.3223 → 0.3558 / 0.3099 | 10454112 / 10454112 → 10173016 / 10173016 |

