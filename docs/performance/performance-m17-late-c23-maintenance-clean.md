# M17.9–M17.11 maintenance-clean

Two reversed before/after pairs; identical supplemental harnesses. Original qualification controls remain in the separate 448-case inventory.
Ratios are managed/native median elapsed time. These are additional workloads, not substitutes for original fixtures.
Managed retained memory uses untimed forced-GC samples at the row intervals recorded in each report: a lower bound on peak, not an exact allocator high-water mark.
I/O counters measure VFS bytes/calls; native and managed memory allocators and journal policies differ. See raw reports for contracts and samples.

This maintenance population uses native default VFS and managed MacOsVfs without either counting wrapper. It retains the same fixtures, modes, Steps, warmups and sample counts. I/O values are unavailable (-1); separate instrumented histories retain the calls/bytes.

## maintenance

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| backup_same / NORMAL | 1.427 / 0.700 | 1.081 / 0.429 | -22.7 / -37.8 | 0.0861 / 0.0877 → 0.0710 / 0.0852 | 88376 / 88376 → 88376 / 88376 |
| backup_same / FULL | 1.367 / 1.024 | 1.082 / 1.107 | -28.1 / -0.7 | 0.0867 / 0.0838 → 0.0714 / 0.0915 | 88376 / 88376 → 88376 / 88376 |
| backup_same / FULL / fullfsync | 1.140 / 1.201 | 1.030 / 1.045 | -10.2 / -19.0 | 0.1454 / 0.4553 → 0.1477 / 0.1375 | 88376 / 88376 → 88376 / 88376 |
| rebuild_1024_to_4096 / NORMAL | 1.807 / 1.851 | 1.431 / 1.617 | -19.5 / -18.2 | 4.9363 / 7.9614 → 3.9752 / 6.5138 | 430656 / 430656 → 292056 / 292056 |
| rebuild_1024_to_4096 / FULL | 1.592 / 1.750 | 1.557 / 1.450 | -11.9 / -22.4 | 4.9352 / 5.7001 → 4.3499 / 4.4240 | 430656 / 430656 → 292056 / 292056 |
| rebuild_1024_to_4096 / FULL / fullfsync | 1.692 / 1.685 | 1.549 / 1.653 | -1.9 / -5.0 | 29.4971 / 31.1112 → 28.9357 / 29.5641 | 430656 / 430656 → 292056 / 292056 |
| rebuild_4096_to_512 / NORMAL | 2.874 / 2.790 | 1.861 / 1.735 | -33.8 / -37.2 | 10.2180 / 10.2920 → 6.7639 / 6.4584 | 1708160 / 1708160 → 1568264 / 1568264 |
| rebuild_4096_to_512 / FULL | 2.769 / 2.738 | 1.732 / 1.386 | -37.9 / -36.8 | 10.2385 / 10.4343 → 6.3600 / 6.5897 | 1708160 / 1708160 → 1568264 / 1568264 |
| rebuild_4096_to_512 / FULL / fullfsync | 1.409 / 1.414 | 1.150 / 1.185 | -13.3 / -12.8 | 39.1331 / 38.8429 → 33.9421 / 33.8610 | 1708160 / 1708160 → 1568264 / 1568264 |
| rebuild_same / NORMAL | 1.976 / 2.113 | 1.317 / 1.403 | -22.0 / -22.0 | 3.9344 / 4.2478 → 3.0698 / 3.3114 | 447504 / 447504 → 308904 / 308904 |
| rebuild_same / FULL | 2.013 / 2.058 | 1.790 / 1.382 | -8.3 / -22.1 | 4.3871 / 3.9019 → 4.0223 / 3.0390 | 447504 / 447504 → 308904 / 308904 |
| rebuild_same / FULL / fullfsync | 1.859 / 1.798 | 1.727 / 1.708 | -4.4 / -11.9 | 30.8943 / 31.3425 → 29.5298 / 27.6204 | 447504 / 447504 → 308904 / 308904 |

Complete and Step timings remain separate; phase medians must not be summed. Backup LastStep includes remaining copies, conversion, publication and commit; the exclusive conversion probe is reported separately. For VACUUM there is one Step, so FirstStep and LastStep both cover the rebuild.

| Scenario | Native complete, ms | Managed complete, ms | Managed initialization, ms | Managed first Step, ms | Managed last Step, ms |
| --- | ---: | ---: | ---: | ---: | ---: |
| backup_same / NORMAL | 1.8001 / 4.5382 | 1.9463 / 1.9470 | 0.0054 / 0.0052 | 0.0710 / 0.0852 | 1.1240 / 1.1152 |
| backup_same / FULL | 2.0277 / 4.8369 | 2.1944 / 5.3527 | 0.0061 / 0.0076 | 0.0714 / 0.0915 | 1.2944 / 1.3012 |
| backup_same / FULL / fullfsync | 8.1328 / 7.9932 | 8.3742 / 8.3489 | 0.0170 / 0.0173 | 0.1477 / 0.1375 | 6.8600 / 6.9881 |
| rebuild_1024_to_4096 / NORMAL | 2.7774 / 4.0286 | 3.9753 / 6.5139 | 0.0000 / 0.0000 | 3.9752 / 6.5138 | 3.9752 / 6.5138 |
| rebuild_1024_to_4096 / FULL | 2.7940 / 3.0515 | 4.3499 / 4.4240 | 0.0000 / 0.0000 | 4.3499 / 4.4240 | 4.3499 / 4.4240 |
| rebuild_1024_to_4096 / FULL / fullfsync | 18.6815 / 17.8893 | 28.9358 / 29.5642 | 0.0000 / 0.0000 | 28.9357 / 29.5641 | 28.9357 / 29.5641 |
| rebuild_4096_to_512 / NORMAL | 3.6344 / 3.7233 | 6.7639 / 6.4585 | 0.0000 / 0.0000 | 6.7639 / 6.4584 | 6.7639 / 6.4584 |
| rebuild_4096_to_512 / FULL | 3.6716 / 4.7535 | 6.3601 / 6.5898 | 0.0000 / 0.0000 | 6.3600 / 6.5897 | 6.3600 / 6.5897 |
| rebuild_4096_to_512 / FULL / fullfsync | 29.5177 / 28.5701 | 33.9422 / 33.8610 | 0.0000 / 0.0000 | 33.9421 / 33.8610 | 33.9421 / 33.8610 |
| rebuild_same / NORMAL | 2.3308 / 2.3611 | 3.0699 / 3.3115 | 0.0000 / 0.0000 | 3.0698 / 3.3114 | 3.0698 / 3.3114 |
| rebuild_same / FULL | 2.2471 / 2.1993 | 4.0224 / 3.0390 | 0.0000 / 0.0000 | 4.0223 / 3.0390 | 4.0223 / 3.0390 |
| rebuild_same / FULL / fullfsync | 17.1012 / 16.1677 | 29.5299 / 27.6205 | 0.0000 / 0.0000 | 29.5298 / 27.6204 | 29.5298 / 27.6204 |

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

## index-maintenance

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| backup_same / NORMAL | 1.609 / 1.157 | 1.376 / 1.183 | -0.1 / -0.4 | 0.0970 / 0.0969 → 0.0887 / 0.0903 | 194400 / 194400 → 194400 / 194400 |
| backup_same / FULL | 1.312 / 1.142 | 1.315 / 1.250 | 0.5 / 1.8 | 0.0804 / 0.0845 → 0.0800 / 0.0887 | 194400 / 194400 → 194400 / 194400 |
| backup_same / FULL / fullfsync | 1.232 / 1.374 | 1.285 / 1.221 | 4.8 / -5.0 | 0.1165 / 0.1170 → 0.1114 / 0.1170 | 194400 / 194400 → 194400 / 194400 |
| rebuild_1024_to_4096 / NORMAL | 1.374 / 1.282 | 1.130 / 1.257 | -16.4 / -8.2 | 25.7964 / 25.2392 → 21.5770 / 23.1607 | 9124032 / 9124032 → 2266304 / 2266304 |
| rebuild_1024_to_4096 / FULL | 1.272 / 1.268 | 1.071 / 1.155 | -15.3 / -8.7 | 25.5465 / 25.4680 → 21.6414 / 23.2441 | 9124032 / 9124032 → 2266304 / 2266304 |
| rebuild_1024_to_4096 / FULL / fullfsync | 1.521 / 1.469 | 1.399 / 1.401 | -13.0 / -8.3 | 55.2612 / 52.6198 → 48.0753 / 48.2598 | 9124032 / 9124032 → 2266304 / 2266304 |
| rebuild_4096_to_512 / NORMAL | 2.167 / 2.211 | 1.647 / 1.653 | -23.1 / -24.1 | 48.7744 / 48.9989 → 37.5110 / 37.1942 | 10938704 / 10938704 → 6487920 / 6487920 |
| rebuild_4096_to_512 / FULL | 2.193 / 2.157 | 1.588 / 1.612 | -28.2 / -24.8 | 50.5562 / 48.4715 → 36.2897 / 36.4287 | 10934304 / 10934304 → 6483800 / 6483800 |
| rebuild_4096_to_512 / FULL / fullfsync | 1.863 / 1.667 | 1.377 / 1.377 | -24.5 / -16.1 | 86.5022 / 77.5719 → 65.2930 / 65.1183 | 10934304 / 10934304 → 6484224 / 6484224 |
| rebuild_same / NORMAL | 1.812 / 1.977 | 1.177 / 1.629 | -20.6 / -12.3 | 18.9948 / 20.2818 → 15.0888 / 17.7935 | 11047592 / 11047592 → 4189864 / 4189864 |
| rebuild_same / FULL | 1.672 / 1.368 | 1.381 / 1.350 | -20.3 / -3.7 | 18.5098 / 18.3176 → 14.7609 / 17.6341 | 11047592 / 11047592 → 4189864 / 4189864 |
| rebuild_same / FULL / fullfsync | 1.420 / 1.387 | 1.284 / 1.257 | -9.4 / -9.2 | 48.8307 / 48.2279 → 44.2550 / 43.7872 | 11047592 / 11047592 → 4189864 / 4189864 |
| backup_1024_to_4096 / NORMAL | 2.685 / 2.375 | 2.412 / 2.214 | -8.7 / -7.4 | 0.0106 / 0.0107 → 0.0110 / 0.0114 | 10956768 / 10956768 → 4094792 / 4094792 |
| backup_1024_to_4096 / FULL | 2.445 / 2.039 | 2.327 / 2.036 | -6.2 / -10.8 | 0.0101 / 0.0100 → 0.0105 / 0.0106 | 10949144 / 10949144 → 4094792 / 4094792 |
| backup_1024_to_4096 / FULL / fullfsync | 1.439 / 1.292 | 1.226 / 1.243 | -11.8 / -4.7 | 0.0152 / 0.0160 → 0.0159 / 0.0161 | 10948400 / 10948400 → 4094792 / 4094792 |
| backup_4096_to_512 / NORMAL | 2.595 / 2.463 | 2.367 / 2.442 | -8.9 / -7.8 | 0.0897 / 0.0947 → 0.0909 / 0.1007 | 10571320 / 10571320 → 6116952 / 6116952 |
| backup_4096_to_512 / FULL | 2.552 / 2.313 | 2.654 / 2.283 | -4.0 / -2.6 | 0.0915 / 0.0928 → 0.0891 / 0.0975 | 10566920 / 10566920 → 6117376 / 6117376 |
| backup_4096_to_512 / FULL / fullfsync | 1.469 / 1.479 | 1.380 / 1.351 | -8.4 / -6.3 | 0.1143 / 0.1185 → 0.1162 / 0.1135 | 10566920 / 10566920 → 6116952 / 6116952 |

Complete and Step timings remain separate; phase medians must not be summed. Backup LastStep includes remaining copies, conversion, publication and commit; the exclusive conversion probe is reported separately. For VACUUM there is one Step, so FirstStep and LastStep both cover the rebuild.

| Scenario | Native complete, ms | Managed complete, ms | Managed initialization, ms | Managed first Step, ms | Managed last Step, ms |
| --- | ---: | ---: | ---: | ---: | ---: |
| backup_same / NORMAL | 8.1137 / 9.2438 | 11.1642 / 10.9327 | 0.0092 / 0.0088 | 0.0887 / 0.0903 | 5.1982 / 5.0262 |
| backup_same / FULL | 8.1276 / 11.6534 | 10.6868 / 14.5626 | 0.0117 / 0.0107 | 0.0800 / 0.0887 | 5.7991 / 5.7622 |
| backup_same / FULL / fullfsync | 15.9668 / 16.0352 | 20.5233 / 19.5752 | 0.0162 / 0.0156 | 0.1114 / 0.1170 | 14.5009 / 13.6562 |
| rebuild_1024_to_4096 / NORMAL | 19.0970 / 18.4272 | 21.5772 / 23.1610 | 0.0000 / 0.0000 | 21.5770 / 23.1607 | 21.5770 / 23.1607 |
| rebuild_1024_to_4096 / FULL | 20.2115 / 20.1275 | 21.6415 / 23.2444 | 0.0000 / 0.0000 | 21.6414 / 23.2441 | 21.6414 / 23.2441 |
| rebuild_1024_to_4096 / FULL / fullfsync | 34.3599 / 34.4377 | 48.0754 / 48.2601 | 0.0000 / 0.0000 | 48.0753 / 48.2598 | 48.0753 / 48.2598 |
| rebuild_4096_to_512 / NORMAL | 22.7739 / 22.5033 | 37.5113 / 37.1944 | 0.0000 / 0.0000 | 37.5110 / 37.1942 | 37.5110 / 37.1942 |
| rebuild_4096_to_512 / FULL | 22.8577 / 22.5917 | 36.2899 / 36.4290 | 0.0000 / 0.0000 | 36.2897 / 36.4287 | 36.2897 / 36.4287 |
| rebuild_4096_to_512 / FULL / fullfsync | 47.4152 / 47.2929 | 65.2931 / 65.1186 | 0.0000 / 0.0000 | 65.2930 / 65.1183 | 65.2930 / 65.1183 |
| rebuild_same / NORMAL | 12.8176 / 10.9212 | 15.0890 / 17.7939 | 0.0000 / 0.0000 | 15.0888 / 17.7935 | 15.0888 / 17.7935 |
| rebuild_same / FULL | 10.6882 / 13.0670 | 14.7611 / 17.6343 | 0.0000 / 0.0000 | 14.7609 / 17.6341 | 14.7609 / 17.6341 |
| rebuild_same / FULL / fullfsync | 34.4640 / 34.8263 | 44.2551 / 43.7875 | 0.0000 / 0.0000 | 44.2550 / 43.7872 | 44.2550 / 43.7872 |
| backup_1024_to_4096 / NORMAL | 12.1454 / 13.2485 | 29.2966 / 29.3361 | 0.2216 / 0.2337 | 0.0110 / 0.0114 | 12.4007 / 12.4047 |
| backup_1024_to_4096 / FULL | 12.9699 / 15.3872 | 30.1768 / 31.3314 | 0.2227 / 0.2366 | 0.0105 / 0.0106 | 12.9619 / 13.0319 |
| backup_1024_to_4096 / FULL / fullfsync | 39.7411 / 38.9599 | 48.7044 / 48.4360 | 5.2854 / 4.8980 | 0.0159 / 0.0161 | 21.7542 / 22.1017 |
| backup_4096_to_512 / NORMAL | 15.1135 / 15.3496 | 35.7709 / 37.4765 | 0.2245 / 0.2327 | 0.0909 / 0.1007 | 30.7951 / 31.3537 |
| backup_4096_to_512 / FULL | 14.4033 / 17.8210 | 38.2250 / 40.6869 | 0.2311 / 0.2290 | 0.0891 / 0.0975 | 31.7835 / 32.1985 |
| backup_4096_to_512 / FULL / fullfsync | 39.9460 / 41.0045 | 55.1268 / 55.4107 | 4.6445 / 5.3296 | 0.1162 / 0.1135 | 44.4340 / 45.0515 |

| Scenario | Source pages | Native output pages | Managed output pages | Native WAL length, B | Managed WAL length, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| backup_same / NORMAL | 1373 / 1373 | 1373 / 1373 | 1373 / 1373 | 5669152 / 5669152 | 5669152 / 5669152 |
| backup_same / FULL | 1373 / 1373 | 1373 / 1373 | 1373 / 1373 | 5669152 / 5669152 | 5681512 / 5681512 |
| backup_same / FULL / fullfsync | 1373 / 1373 | 1373 / 1373 | 1373 / 1373 | 5669152 / 5669152 | 5681512 / 5681512 |
| rebuild_1024_to_4096 / NORMAL | 9716 / 9716 | 1331 / 1331 | 1339 / 1339 | 0 / 0 | 0 / 0 |
| rebuild_1024_to_4096 / FULL | 9716 / 9716 | 1331 / 1331 | 1339 / 1339 | 0 / 0 | 0 / 0 |
| rebuild_1024_to_4096 / FULL / fullfsync | 9716 / 9716 | 1331 / 1331 | 1339 / 1339 | 0 / 0 | 0 / 0 |
| rebuild_4096_to_512 / NORMAL | 1373 / 1373 | 11063 / 11063 | 11072 / 11072 | 0 / 0 | 0 / 0 |
| rebuild_4096_to_512 / FULL | 1373 / 1373 | 11063 / 11063 | 11072 / 11072 | 0 / 0 | 0 / 0 |
| rebuild_4096_to_512 / FULL / fullfsync | 1373 / 1373 | 11063 / 11063 | 11072 / 11072 | 0 / 0 | 0 / 0 |
| rebuild_same / NORMAL | 1373 / 1373 | 1331 / 1331 | 1339 / 1339 | 0 / 0 | 0 / 0 |
| rebuild_same / FULL | 1373 / 1373 | 1331 / 1331 | 1339 / 1339 | 0 / 0 | 0 / 0 |
| rebuild_same / FULL / fullfsync | 1373 / 1373 | 1331 / 1331 | 1339 / 1339 | 0 / 0 | 0 / 0 |
| backup_1024_to_4096 / NORMAL | 9716 / 9716 | 9716 / 9716 | 1339 / 1339 | 0 / 0 | 5529072 / 5529072 |
| backup_1024_to_4096 / FULL | 9716 / 9716 | 9716 / 9716 | 1339 / 1339 | 0 / 0 | 5541432 / 5541432 |
| backup_1024_to_4096 / FULL / fullfsync | 9716 / 9716 | 9716 / 9716 | 1339 / 1339 | 0 / 0 | 5541432 / 5541432 |
| backup_4096_to_512 / NORMAL | 1373 / 1373 | 1373 / 1373 | 11072 / 11072 | 0 / 0 | 5936232 / 5936232 |
| backup_4096_to_512 / FULL | 1373 / 1373 | 1373 / 1373 | 11072 / 11072 | 0 / 0 | 5943736 / 5943736 |
| backup_4096_to_512 / FULL / fullfsync | 1373 / 1373 | 1373 / 1373 | 11072 / 11072 | 0 / 0 | 5943736 / 5943736 |

