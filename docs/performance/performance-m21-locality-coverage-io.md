# M21.10 BLOB I/O attribution

Two reversed before/after pairs; identical supplemental harnesses. Original qualification controls remain in the separate 448-case inventory.
Ratios are managed/native median elapsed time. These are additional workloads, not substitutes for original fixtures.
Managed retained memory uses untimed forced-GC samples at the row intervals recorded in each report: a lower bound on peak, not an exact allocator high-water mark.
I/O counters measure VFS bytes/calls; native and managed memory allocators and journal policies differ. See raw reports for contracts and samples.

## coverage

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| blob_read_64k | 1.486 / 1.517 | 1.449 / 1.545 | 1.2 / -7.5 | — / — → — / — | 4813136 / 4813136 → 4804688 / 4804688 |
| blob_write_64k_NORMAL | 1.714 / 1.828 | 1.731 / 1.720 | 2.4 / -3.8 | — / — → — / — | 5139720 / 5139720 → 5128808 / 5128808 |
| blob_write_64k_FULL | 1.754 / 2.095 | 2.048 / 1.709 | 2.2 / -6.9 | — / — → — / — | 5137256 / 5137256 → 5128808 / 5128808 |

