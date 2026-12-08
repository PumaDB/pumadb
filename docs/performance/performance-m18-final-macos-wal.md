# M18 final macOS WAL companion checks

Two reversed before/after pairs; identical supplemental harnesses. Original qualification controls remain in the separate 448-case inventory.
Ratios are managed/native median elapsed time. These are additional workloads, not substitutes for original fixtures.
Managed retained memory uses untimed forced-GC samples at the row intervals recorded in each report: a lower bound on peak, not an exact allocator high-water mark.
I/O counters measure VFS bytes/calls; native and managed memory allocators and journal policies differ. See raw reports for contracts and samples.

## coverage

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| checkpoint_sql_NORMAL | 5.894 / 6.349 | 5.731 / 6.351 | 1.2 / 1.5 | 8.4870 / 9.0537 → 8.5904 / 9.1900 | 2910136 / 2910136 → 2910136 / 2910136 |
| checkpoint_sql_FULL | 5.675 / 6.487 | 5.673 / 6.363 | -0.2 / 0.8 | 8.5863 / 9.1925 → 8.5714 / 9.2652 | 2910136 / 2910136 → 2910136 / 2910136 |
| blob_write_64k_NORMAL | 1.226 / 1.455 | 1.332 / 1.229 | 1.3 / 15.1 | — / — → — / — | 5181040 / 5181040 → 5181040 / 5181040 |
| blob_write_64k_FULL | 1.458 / 1.436 | 1.381 / 1.490 | -1.7 / 5.6 | — / — → — / — | 5181040 / 5181040 → 5181040 / 5181040 |
| eight_readers_one_writer_NORMAL | 3.436 / 1.489 | 2.319 / 1.792 | 8.8 / -2.7 | — / — → — / — | 6272376 / 6272376 → 6277640 / 6277640 |
| eight_readers_one_writer_FULL | 1.162 / 1.178 | 1.211 / 1.202 | 1.7 / 0.7 | — / — → — / — | 6275144 / 6275144 → 6280408 / 6280432 |

