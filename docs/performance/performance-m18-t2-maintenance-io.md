# M18.8 maintenance allocation and I/O attribution

Two reversed before/after pairs; identical supplemental harnesses. Original qualification controls remain in the separate 448-case inventory.
Ratios are managed/native median elapsed time. These are additional workloads, not substitutes for original fixtures.
Managed retained memory uses untimed forced-GC samples at the row intervals recorded in each report: a lower bound on peak, not an exact allocator high-water mark.
I/O counters measure VFS bytes/calls; native and managed memory allocators and journal policies differ. See raw reports for contracts and samples.

## maintenance

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| backup_same / NORMAL | 1.105 / 1.057 | 0.936 / 1.086 | -11.5 / 12.5 | 0.0708 / 0.0768 → 0.0700 / 0.0788 | 88416 / 88416 → 88416 / 88416 |
| backup_same / FULL | 1.106 / 1.159 | 1.409 / 1.076 | 15.4 / 12.3 | 0.0721 / 0.0752 → 0.0728 / 0.1099 | 88416 / 88416 → 88416 / 88416 |
| backup_same / FULL / fullfsync | 1.019 / 0.988 | 1.090 / 1.025 | -6.1 / -12.2 | 0.1500 / 0.1505 → 0.1357 / 0.1263 | 88416 / 88416 → 88416 / 88416 |
| rebuild_1024_to_4096 / NORMAL | 1.294 / 1.314 | 1.305 / 1.296 | 0.7 / 1.3 | 5.0637 / 5.2178 → 5.1014 / 5.2849 | 292232 / 292232 → 292232 / 292232 |
| rebuild_1024_to_4096 / FULL | 1.321 / 1.298 | 1.508 / 1.493 | -28.9 / -22.5 | 5.8050 / 5.8328 → 4.1268 / 4.5180 | 292232 / 292232 → 292232 / 292232 |
| rebuild_1024_to_4096 / FULL / fullfsync | 1.639 / 1.593 | 1.585 / 1.552 | -2.2 / -7.4 | 29.5212 / 28.8125 → 28.8752 / 26.6835 | 292232 / 292232 → 292232 / 292232 |
| rebuild_4096_to_512 / NORMAL | 1.756 / 1.810 | 1.713 / 1.700 | -0.2 / -5.4 | 6.3867 / 6.6530 → 6.3713 / 6.2968 | 1568440 / 1568440 → 1568440 / 1568440 |
| rebuild_4096_to_512 / FULL | 1.822 / 1.758 | 1.693 / 1.782 | -4.6 / -1.1 | 6.6207 / 6.4895 → 6.3133 / 6.4155 | 1568440 / 1568440 → 1568440 / 1568440 |
| rebuild_4096_to_512 / FULL / fullfsync | 1.182 / 1.192 | 1.176 / 1.176 | -0.4 / -8.7 | 33.5247 / 33.6232 → 33.3935 / 30.6998 | 1568440 / 1568440 → 1568440 / 1568440 |
| rebuild_same / NORMAL | 1.478 / 1.871 | 1.750 / 1.511 | 12.7 / 0.5 | 3.1019 / 3.5863 → 3.4962 / 3.6039 | 309080 / 309080 → 309080 / 309080 |
| rebuild_same / FULL | 1.607 / 1.959 | 1.588 / 1.698 | 3.3 / -9.2 | 3.2347 / 3.9007 → 3.3422 / 3.5407 | 309080 / 309080 → 309080 / 309080 |
| rebuild_same / FULL / fullfsync | 1.661 / 1.680 | 1.724 / 1.615 | -1.8 / -8.3 | 28.3102 / 28.4490 → 27.7930 / 26.0801 | 309080 / 309080 → 309080 / 309080 |

Complete and Step timings remain separate; phase medians must not be summed. Backup LastStep includes remaining copies, conversion, publication and commit; the exclusive conversion probe is reported separately. For VACUUM there is one Step, so FirstStep and LastStep both cover the rebuild.

| Scenario | Native complete, ms | Managed complete, ms | Managed initialization, ms | Managed first Step, ms | Managed last Step, ms |
| --- | ---: | ---: | ---: | ---: | ---: |
| backup_same / NORMAL | 2.0008 / 1.9790 | 1.8725 / 2.1496 | 0.0055 / 0.0057 | 0.0700 / 0.0788 | 1.1205 / 1.1386 |
| backup_same / FULL | 1.9642 / 2.4018 | 2.7669 / 2.5854 | 0.0059 / 0.0058 | 0.0728 / 0.1099 | 1.3382 / 1.3124 |
| backup_same / FULL / fullfsync | 7.2030 / 7.5932 | 7.8505 / 7.7809 | 0.0139 / 0.0127 | 0.1357 / 0.1263 | 6.5650 / 6.3022 |
| rebuild_1024_to_4096 / NORMAL | 3.9098 / 4.0784 | 5.1016 / 5.2849 | 0.0000 / 0.0000 | 5.1014 / 5.2849 | 5.1014 / 5.2849 |
| rebuild_1024_to_4096 / FULL | 2.7373 / 3.0262 | 4.1269 / 4.5182 | 0.0000 / 0.0000 | 4.1268 / 4.5180 | 4.1268 / 4.5180 |
| rebuild_1024_to_4096 / FULL / fullfsync | 18.2129 / 17.1942 | 28.8753 / 26.6836 | 0.0000 / 0.0000 | 28.8752 / 26.6835 | 28.8752 / 26.6835 |
| rebuild_4096_to_512 / NORMAL | 3.7204 / 3.7045 | 6.3714 / 6.2970 | 0.0000 / 0.0000 | 6.3713 / 6.2968 | 6.3713 / 6.2968 |
| rebuild_4096_to_512 / FULL | 3.7294 / 3.6008 | 6.3134 / 6.4156 | 0.0000 / 0.0000 | 6.3133 / 6.4155 | 6.3133 / 6.4155 |
| rebuild_4096_to_512 / FULL / fullfsync | 28.3974 / 26.1037 | 33.3981 / 30.6999 | 0.0000 / 0.0000 | 33.3935 / 30.6998 | 33.3935 / 30.6998 |
| rebuild_same / NORMAL | 1.9982 / 2.3845 | 3.4963 / 3.6040 | 0.0000 / 0.0000 | 3.4962 / 3.6039 | 3.4962 / 3.6039 |
| rebuild_same / FULL | 2.1044 / 2.0847 | 3.3423 / 3.5407 | 0.0000 / 0.0000 | 3.3422 / 3.5407 | 3.3422 / 3.5407 |
| rebuild_same / FULL / fullfsync | 16.1249 / 16.1522 | 27.7931 / 26.0802 | 0.0000 / 0.0000 | 27.7930 / 26.0801 | 27.7930 / 26.0801 |

| Scenario | Source pages | Native output pages | Managed output pages | Native WAL length, B | Managed WAL length, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| backup_same / NORMAL | 295 / 295 | 295 / 295 | 295 / 295 | 1227792 / 1227792 | 1227792 / 1227792 |
| backup_same / FULL | 295 / 295 | 295 / 295 | 295 / 295 | 1227792 / 1227792 | 1240152 / 1240152 |
| backup_same / FULL / fullfsync | 295 / 295 | 295 / 295 | 295 / 295 | 1227792 / 1227792 | 1240152 / 1240152 |
| rebuild_1024_to_4096 / NORMAL | 2042 / 2042 | 295 / 295 | 295 / 295 | 0 / 0 | 0 / 0 |
| rebuild_1024_to_4096 / FULL | 2042 / 2042 | 295 / 295 | 295 / 295 | 0 / 0 | 0 / 0 |
| rebuild_1024_to_4096 / FULL / fullfsync | 2042 / 2042 | 295 / 295 | 295 / 295 | 0 / 0 | 0 / 0 |
| rebuild_4096_to_512 / NORMAL | 295 / 295 | 2300 / 2300 | 2299 / 2299 | 0 / 0 | 0 / 0 |
| rebuild_4096_to_512 / FULL | 295 / 295 | 2300 / 2300 | 2299 / 2299 | 0 / 0 | 0 / 0 |
| rebuild_4096_to_512 / FULL / fullfsync | 295 / 295 | 2300 / 2300 | 2299 / 2299 | 0 / 0 | 0 / 0 |
| rebuild_same / NORMAL | 295 / 295 | 295 / 295 | 295 / 295 | 0 / 0 | 0 / 0 |
| rebuild_same / FULL | 295 / 295 | 295 / 295 | 295 / 295 | 0 / 0 | 0 / 0 |
| rebuild_same / FULL / fullfsync | 295 / 295 | 295 / 295 | 295 / 295 | 0 / 0 | 0 / 0 |

| Scenario | Native / managed read calls (pair 1) | Native / managed write calls | Native / managed writes, B | Native / managed WAL writes, B | Native / managed sync calls |
| --- | ---: | ---: | ---: | ---: | ---: |
| backup_same / NORMAL | 294 / 585 | 590 / 343 | 1215400 / 2395048 | 1215400 / 1215400 | 0 / 0 |
| backup_same / FULL | 294 / 585 | 590 / 344 | 1215400 / 2399168 | 1215400 / 1219520 | 1 / 1 |
| backup_same / FULL / fullfsync | 294 / 585 | 590 / 344 | 1215400 / 2399168 | 1215400 / 1219520 | 1 / 1 |
| rebuild_1024_to_4096 / NORMAL | 2044 / 2355 | 297 / 366 | 1208844 / 3611592 | 0 / 1215432 | 2 / 4 |
| rebuild_1024_to_4096 / FULL | 2044 / 2356 | 297 / 368 | 1208844 / 3615712 | 0 / 1219552 | 3 / 5 |
| rebuild_1024_to_4096 / FULL / fullfsync | 2044 / 2356 | 297 / 368 | 1208844 / 3615712 | 0 / 1219552 | 3 / 5 |
| rebuild_4096_to_512 / NORMAL | 299 / 2610 | 2305 / 2596 | 1179160 / 3591592 | 0 / 1232296 | 3 / 4 |
| rebuild_4096_to_512 / FULL | 299 / 2611 | 2305 / 2599 | 1179160 / 3592664 | 0 / 1233368 | 5 / 5 |
| rebuild_4096_to_512 / FULL / fullfsync | 299 / 2611 | 2305 / 2599 | 1179160 / 3592664 | 0 / 1233368 | 5 / 5 |
| rebuild_same / NORMAL | 297 / 607 | 297 / 366 | 1208844 / 3611592 | 0 / 1215432 | 2 / 4 |
| rebuild_same / FULL | 297 / 608 | 297 / 368 | 1208844 / 3615712 | 0 / 1219552 | 3 / 5 |
| rebuild_same / FULL / fullfsync | 297 / 608 | 297 / 368 | 1208844 / 3615712 | 0 / 1219552 | 3 / 5 |

