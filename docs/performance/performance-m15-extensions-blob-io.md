# M15 optimized RTREE kernels / BLOB I/O blob-io

Two reversed before/after pairs; identical supplemental harnesses. Original qualification controls remain in the separate 448-case inventory.
Ratios are managed/native median elapsed time. These are additional workloads, not substitutes for original fixtures.
Managed retained memory uses untimed forced-GC samples at the row intervals recorded in each report: a lower bound on peak, not an exact allocator high-water mark.
I/O counters measure VFS bytes/calls; native and managed memory allocators and journal policies differ. See raw reports for contracts and samples.

## coverage

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| blob_read_64k | 1.409 / 1.441 | 1.447 / 1.398 | -2.8 / 3.9 | — / — → — / — | 4854856 / 4854856 → 4854856 / 4854856 |
| blob_write_64k_NORMAL | 1.397 / 1.763 | 1.423 / 1.478 | -0.7 / 2.4 | — / — → — / — | 5116352 / 5116352 → 5116352 / 5116352 |
| blob_write_64k_FULL | 1.594 / 1.528 | 1.816 / 1.634 | -2.4 / -1.9 | — / — → — / — | 5116352 / 5116352 → 5116352 / 5116352 |

