# M15 final writer-layout and BLOB regression follow-up

Two reversed before/after pairs; identical supplemental harnesses. Original qualification controls remain in the separate 448-case inventory.
Ratios are managed/native median elapsed time. These are additional workloads, not substitutes for original fixtures.
Managed retained memory uses untimed forced-GC samples at the row intervals recorded in each report: a lower bound on peak, not an exact allocator high-water mark.
I/O counters measure VFS bytes/calls; native and managed memory allocators and journal policies differ. See raw reports for contracts and samples.

## extensions

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| written_native_seek | 1.403 / 1.280 | 1.330 / 1.341 | 103.7 / 7.6 | 0.2618 / 0.2275 → 0.5345 / 0.2447 | 61632 / 61632 → 61608 / 61608 |
| written_native_reverse | 1.352 / 1.298 | 1.308 / 1.065 | 10.2 / 24.6 | 0.2603 / 0.2360 → 0.2858 / 0.2976 | 63160 / 63160 → 63136 / 63136 |
| written_managed_seek | 1.236 / 1.221 | 1.393 / 1.202 | -27.6 / -34.6 | 0.9236 / 0.7186 → 0.6684 / 0.4693 | 174296 / 174296 → 101408 / 101408 |
| written_managed_reverse | 1.179 / 1.191 | 1.426 / 1.068 | -19.6 / -14.1 | 0.8423 / 0.5167 → 0.6740 / 0.4439 | 189328 / 189328 → 116440 / 116440 |
| written_managed_no_index_seek | 1.448 / 1.250 | 1.353 / 1.293 | -21.0 / -11.0 | 0.9264 / 0.7819 → 0.7308 / 0.6935 | 174296 / 174296 → 174272 / 174272 |
| written_managed_no_index_reverse | 1.235 / 1.241 | 1.069 / 1.039 | -26.3 / -20.3 | 0.6726 / 0.6174 → 0.4928 / 0.4915 | 189328 / 189328 → 189304 / 189304 |

## coverage

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| blob_read_64k | 1.505 / 1.562 | 1.592 / 1.462 | 15.6 / 7.4 | — / — → — / — | 4854440 / 4854440 → 4854448 / 4854448 |
| blob_write_64k_NORMAL | 1.632 / 1.509 | 1.498 / 1.516 | -6.1 / 8.4 | — / — → — / — | 5112896 / 5112896 → 5112904 / 5112904 |
| blob_write_64k_FULL | 1.495 / 1.669 | 1.756 / 1.502 | 4.9 / 4.4 | — / — → — / — | 5112896 / 5112896 → 5112904 / 5112904 |

