# M18 m18-final-linux WAL companion checks

Two reversed before/after pairs; identical supplemental harnesses. Original qualification controls remain in the separate 448-case inventory.
Ratios are managed/native median elapsed time. These are additional workloads, not substitutes for original fixtures.
Managed retained memory uses untimed forced-GC samples at the row intervals recorded in each report: a lower bound on peak, not an exact allocator high-water mark.
I/O counters measure VFS bytes/calls; native and managed memory allocators and journal policies differ. See raw reports for contracts and samples.

## coverage

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| checkpoint_sql_NORMAL | 0.764 / 0.854 | 0.819 / 0.686 | -4.6 / -12.2 | 25.7272 / 26.7741 → 24.5565 / 23.5092 | 2899720 / 2899720 → 2899720 / 2899720 |
| checkpoint_sql_FULL | 0.902 / 0.917 | 0.863 / 0.866 | -9.6 / -1.2 | 30.5174 / 27.7776 → 27.5817 / 27.4546 | 2899720 / 2899720 → 2899720 / 2899720 |
| blob_write_64k_NORMAL | 0.976 / 1.003 | 0.892 / 0.903 | -5.6 / -4.2 | — / — → — / — | 5592448 / 5592448 → 5592448 / 5592448 |
| blob_write_64k_FULL | 0.959 / 0.921 | 0.945 / 0.936 | -3.4 / 8.3 | — / — → — / — | 5590456 / 5590456 → 5590456 / 5590456 |
| eight_readers_one_writer_NORMAL | 0.689 / 0.586 | 0.789 / 0.590 | 7.1 / -4.9 | — / — → — / — | 6265456 / 6265456 → 6270720 / 6270720 |
| eight_readers_one_writer_FULL | 1.192 / 1.241 | 1.074 / 1.216 | 5.2 / -6.5 | — / — → — / — | 6264960 / 6264960 → 6270224 / 6270224 |

