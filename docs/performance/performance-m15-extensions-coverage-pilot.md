# M15.9–M15.12 supplemental pilot (partial coverage)

Two reversed before/after pairs; identical supplemental harnesses. Original qualification controls remain in the separate 448-case inventory.
Ratios are managed/native median elapsed time. These are additional workloads, not substitutes for original fixtures.
Managed retained memory uses untimed forced-GC samples at the row intervals recorded in each report: a lower bound on peak, not an exact allocator high-water mark.
I/O counters measure VFS bytes/calls; native and managed memory allocators and journal policies differ. See raw reports for contracts and samples.

## coverage

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| large_sort_budget16777216 | 0.988 / 0.947 | 0.941 / 1.062 | -2.6 / 8.6 | 12.7428 / 12.2094 → 12.2287 / 13.6987 | 11117104 / 11117104 → 11117104 / 11117104 |
| cold_open_schema_close | 0.881 / 0.929 | 0.875 / 0.812 | 0.4 / -9.6 | — / — → — / — | 8769368 / 8769368 → 8769368 / 8769368 |
| blob_read_64k | 1.335 / 1.519 | 1.575 / 1.385 | -8.2 / 8.6 | — / — → — / — | 4890544 / 4890544 → 4890544 / 4890544 |
| blob_write_64k_NORMAL | 1.455 / 1.455 | 1.671 / 1.342 | -4.8 / -2.9 | — / — → — / — | 5115896 / 5115896 → 5115896 / 5115896 |
| eight_readers_one_writer_NORMAL | 2.169 / 2.346 | 2.344 / 1.920 | -4.9 / 3.9 | — / — → — / — | 6237464 / 6237464 → 6237464 / 6237464 |

## merge

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| request1 | 1.486 / 1.559 | 1.397 / 1.632 | -2.0 / -0.5 | 1.1430 / 1.1865 → 1.1202 / 1.1800 | 309040 / 309040 → 291152 / 291152 |
| request16 | 1.719 / 1.387 | 1.600 / 1.520 | -0.1 / -2.3 | 1.1175 / 1.0940 → 1.1165 / 1.0689 | 309040 / 309040 → 291152 / 291152 |
| complete16 | 2.239 / 2.240 | 2.591 / 2.564 | 14.4 / 13.7 | 0.3815 / 0.3912 → 0.4385 / 0.4390 | 7878608 / 7878608 → 10389560 / 10389560 |
| optimize | 2.482 / 2.393 | 2.483 / 2.559 | 1.7 / 2.3 | 5.7978 / 5.8536 → 5.8939 / 5.9904 | 6337808 / 6337808 → 5904488 / 5904488 |
| native_resume | 2.800 / 2.713 | 2.785 / 2.787 | -1.8 / 3.8 | 0.4013 / 0.3304 → 0.3054 / 0.4136 | 10454112 / 10454112 → 10173016 / 10173016 |

