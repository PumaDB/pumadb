# M15 BLOB and merge diagnostic follow-up

Two reversed before/after pairs; identical supplemental harnesses. Original qualification controls remain in the separate 448-case inventory.
Ratios are managed/native median elapsed time. These are additional workloads, not substitutes for original fixtures.
Managed retained memory uses untimed forced-GC samples at the row intervals recorded in each report: a lower bound on peak, not an exact allocator high-water mark.
I/O counters measure VFS bytes/calls; native and managed memory allocators and journal policies differ. See raw reports for contracts and samples.

## coverage

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| blob_write_64k_NORMAL | 1.394 / 1.287 | 1.569 / 1.671 | 12.5 / 11.9 | — / — → — / — | 5074328 / 5074328 → 5074328 / 5074328 |

## merge

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| request1 | 1.552 / 1.549 | 1.424 / 1.076 | -1.0 / -1.9 | 1.1389 / 1.1617 → 1.1279 / 1.1395 | 309040 / 309040 → 291152 / 291152 |
| request16 | 1.700 / 1.609 | 1.626 / 1.820 | 3.5 / 5.7 | 1.0948 / 1.1055 → 1.1334 / 1.1687 | 309040 / 309040 → 291152 / 291152 |
| complete16 | 1.991 / 2.201 | 2.436 / 2.532 | 13.0 / 11.7 | 0.3859 / 0.3793 → 0.4089 / 0.4040 | 7878608 / 7878608 → 9406440 / 9406440 |
| complete16_no_geometry_probes | 2.303 / 2.332 | 2.530 / 2.503 | 8.5 / 5.6 | 0.4348 / 0.4529 → 0.4644 / 0.4532 | 7887968 / 7887968 → 9415800 / 9415800 |
| optimize | 2.501 / 2.615 | 2.525 / 2.581 | -0.3 / -2.1 | 5.8733 / 5.9083 → 5.8538 / 5.7848 | 6337808 / 6337808 → 5904488 / 5904488 |
| native_resume | 2.796 / 2.700 | 2.842 / 2.924 | 3.5 / 4.5 | 0.3277 / 0.3361 → 0.4200 / 0.4317 | 10454112 / 10454112 → 9189864 / 9189864 |

