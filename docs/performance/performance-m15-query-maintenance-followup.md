# M15.5–M15.8 supplemental query and maintenance diagnostics

Two reversed before/after pairs; identical supplemental harnesses. Original qualification controls remain in the separate 448-case inventory.
Ratios are managed/native median elapsed time. These are additional workloads, not substitutes for original fixtures.
Managed retained memory is an untimed forced-GC sample at first row and each 1,024 rows: a lower bound on peak, not an exact allocator high-water mark.
I/O counters measure VFS bytes/calls; native and managed memory allocators and journal policies differ. See raw reports for contracts and samples.

## maintenance

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| backup_same / NORMAL | 1.396 / 1.318 | 1.505 / 1.345 | -2.5 / 2.2 | 0.0835 / 0.0763 → 0.0717 / 0.0793 | 88416 / 88416 → 88416 / 88416 |
| backup_same / FULL | 1.293 / 1.336 | 1.322 / 1.374 | 0.8 / 6.5 | 0.0766 / 0.0687 → 0.0745 / 0.0821 | 88416 / 88416 → 88416 / 88416 |
| backup_same / FULL / fullfsync | 1.063 / 1.186 | 1.155 / 1.153 | 8.4 / -14.0 | 0.1318 / 0.1542 → 0.1475 / 0.1250 | 88416 / 88416 → 88416 / 88416 |
| rebuild_1024_to_4096 / NORMAL | 2.246 / 2.016 | 1.857 / 1.823 | -20.8 / -7.2 | 6.4241 / 5.6064 → 5.0855 / 5.2038 | 9144632 / 9144632 → 430808 / 430808 |
| rebuild_1024_to_4096 / FULL | 1.804 / 1.776 | 1.901 / 1.915 | -5.4 / -1.5 | 5.5387 / 5.3769 → 5.2422 / 5.2957 | 9144632 / 9144632 → 430808 / 430808 |
| rebuild_1024_to_4096 / FULL / fullfsync | 1.774 / 1.708 | 1.702 / 1.736 | 0.2 / -6.2 | 30.8174 / 31.7946 → 30.8728 / 29.8389 | 9144632 / 9144632 → 430808 / 430808 |
| rebuild_4096_to_512 / NORMAL | 2.896 / 2.928 | 2.754 / 2.724 | -8.0 / -5.9 | 11.1101 / 11.0620 → 10.2264 / 10.4127 | 8108456 / 8108456 → 1708312 / 1708312 |
| rebuild_4096_to_512 / FULL | 2.804 / 2.878 | 2.704 / 2.677 | -6.8 / -4.7 | 11.2441 / 11.3259 → 10.4777 / 10.7902 | 8108456 / 8108456 → 1708312 / 1708312 |
| rebuild_4096_to_512 / FULL / fullfsync | 1.406 / 1.427 | 1.410 / 1.380 | 0.0 / -4.0 | 38.9473 / 38.5210 → 38.9541 / 36.9633 | 8108456 / 8108456 → 1708312 / 1708312 |
| rebuild_same / NORMAL | 3.158 / 3.233 | 2.321 / 1.858 | -31.4 / -36.6 | 6.6837 / 6.7578 → 4.5845 / 4.2877 | 8043736 / 8043736 → 447656 / 447656 |
| rebuild_same / FULL | 3.013 / 2.829 | 1.992 / 2.254 | -44.7 / -44.4 | 6.8715 / 7.2445 → 3.7992 / 4.0313 | 8043736 / 8043736 → 447656 / 447656 |
| rebuild_same / FULL / fullfsync | 2.476 / 2.464 | 1.801 / 1.848 | -27.8 / -26.4 | 40.7509 / 40.6149 → 29.4327 / 29.9087 | 8043736 / 8043736 → 447656 / 447656 |

| Scenario | Native / managed writes, B (pair 1) | Native / managed WAL writes, B | Native / managed sync calls |
| --- | ---: | ---: | ---: |
| backup_same / NORMAL | 1215400 / 2395048 | 1215400 / 1215400 | 0 / 0 |
| backup_same / FULL | 1215400 / 2399168 | 1215400 / 1219520 | 1 / 1 |
| backup_same / FULL / fullfsync | 1215400 / 2399168 | 1215400 / 1219520 | 1 / 1 |
| rebuild_1024_to_4096 / NORMAL | 1208844 / 3611592 | 0 / 1215432 | 2 / 4 |
| rebuild_1024_to_4096 / FULL | 1208844 / 3615712 | 0 / 1219552 | 3 / 5 |
| rebuild_1024_to_4096 / FULL / fullfsync | 1208844 / 3615712 | 0 / 1219552 | 3 / 5 |
| rebuild_4096_to_512 / NORMAL | 1179160 / 3591592 | 0 / 1232296 | 3 / 4 |
| rebuild_4096_to_512 / FULL | 1179160 / 3592664 | 0 / 1233368 | 5 / 5 |
| rebuild_4096_to_512 / FULL / fullfsync | 1179160 / 3592664 | 0 / 1233368 | 5 / 5 |
| rebuild_same / NORMAL | 1208844 / 3611592 | 0 / 1215432 | 2 / 4 |
| rebuild_same / FULL | 1208844 / 3615712 | 0 / 1219552 | 3 / 5 |
| rebuild_same / FULL / fullfsync | 1208844 / 3615712 | 0 / 1219552 | 3 / 5 |

