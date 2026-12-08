# M21.10 complete BLOB transfers and latency tails

Two reversed before/after pairs; identical supplemental harnesses. Original qualification controls remain in the separate 448-case inventory.
Ratios are managed/native median elapsed time. These are additional workloads, not substitutes for original fixtures.
Managed retained memory uses untimed forced-GC samples at the row intervals recorded in each report: a lower bound on peak, not an exact allocator high-water mark.
I/O counters measure VFS bytes/calls; native and managed memory allocators and journal policies differ. See raw reports for contracts and samples.

## coverage

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| blob_read_64k | 1.549 / 1.543 | 1.466 / 1.381 | 4.7 / 10.8 | — / — → — / — | 4812720 / 4812720 → 4804272 / 4804272 |
| blob_write_64k_NORMAL | 1.663 / 1.664 | 1.717 / 1.412 | 2.7 / 9.9 | — / — → — / — | 5139800 / 5139800 → 5131352 / 5131352 |
| blob_write_64k_FULL | 1.689 / 1.709 | 1.775 / 1.396 | 0.8 / -0.8 | — / — → — / — | 5136800 / 5136800 → 5128352 / 5128352 |

