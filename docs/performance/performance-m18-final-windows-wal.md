# M18 m18-final-windows WAL companion checks

Two reversed before/after pairs; identical supplemental harnesses. Original qualification controls remain in the separate 448-case inventory.
Ratios are managed/native median elapsed time. These are additional workloads, not substitutes for original fixtures.
Managed retained memory uses untimed forced-GC samples at the row intervals recorded in each report: a lower bound on peak, not an exact allocator high-water mark.
I/O counters measure VFS bytes/calls; native and managed memory allocators and journal policies differ. See raw reports for contracts and samples.

## coverage

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| checkpoint_sql_NORMAL | 1.930 / 2.085 | 1.923 / 1.944 | 2.7 / -1.4 | 7.7900 / 7.9216 → 8.0010 / 7.8128 | 2900528 / 2900528 → 2900528 / 2900528 |
| checkpoint_sql_FULL | 1.837 / 1.838 | 1.942 / 1.905 | -3.4 / -2.6 | 7.8795 / 7.9332 → 7.6095 / 7.7256 | 2900528 / 2900528 → 2900528 / 2900528 |
| blob_write_64k_NORMAL | 1.686 / 1.568 | 1.606 / 1.602 | -7.2 / -0.3 | — / — → — / — | 5072800 / 5072800 → 5072800 / 5072800 |
| blob_write_64k_FULL | 1.537 / 1.555 | 1.554 / 1.615 | -1.0 / 2.6 | — / — → — / — | 5072800 / 5072800 → 5072800 / 5072800 |
| eight_readers_one_writer_NORMAL | 1.909 / 1.863 | 1.626 / 1.402 | -14.2 / -20.7 | — / — → — / — | 6294832 / 6294832 → 6300096 / 6300096 |
| eight_readers_one_writer_FULL | 1.241 / 1.246 | 1.225 / 1.252 | 0.5 / -0.5 | — / — → — / — | 6294832 / 6294832 → 6300096 / 6300096 |

