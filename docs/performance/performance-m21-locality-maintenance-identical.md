# M21.10 identical-binary maintenance calibration

Two reversed before/after pairs; identical supplemental harnesses. Original qualification controls remain in the separate 448-case inventory.
Ratios are managed/native median elapsed time. These are additional workloads, not substitutes for original fixtures.
Managed retained memory uses untimed forced-GC samples at the row intervals recorded in each report: a lower bound on peak, not an exact allocator high-water mark.
I/O counters measure VFS bytes/calls; native and managed memory allocators and journal policies differ. See raw reports for contracts and samples.

This maintenance population uses native default VFS and managed MacOsVfs without either counting wrapper. It retains the same fixtures, modes, Steps, warmups and sample counts. I/O values are unavailable (-1); separate instrumented histories retain the calls/bytes.

## index-maintenance

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| backup_same / NORMAL | 1.561 / 1.251 | 1.518 / 1.351 | 4.5 / 15.0 | 0.0809 / 0.1949 → 1.1075 / 0.0804 | 196496 / 196496 → 196496 / 196496 |
| backup_same / FULL | 1.453 / 1.457 | 1.513 / 1.478 | 1.7 / 2.8 | 0.0849 / 0.0870 → 0.0812 / 0.0812 | 196496 / 196496 → 196496 / 196496 |
| backup_same / FULL / fullfsync | 1.306 / 1.288 | 1.299 / 1.232 | -0.1 / -9.6 | 0.1064 / 0.1106 → 0.1076 / 0.1055 | 196496 / 196496 → 196496 / 196496 |
| rebuild_1024_to_4096 / NORMAL | 1.140 / 1.107 | 1.141 / 1.086 | 1.2 / -3.1 | 23.0213 / 22.7435 → 23.2923 / 22.0331 | 2277496 / 2277496 → 2277496 / 2277496 |
| rebuild_1024_to_4096 / FULL | 1.118 / 1.066 | 1.108 / 1.156 | 1.0 / 6.9 | 23.4065 / 22.4500 → 23.6457 / 24.0021 | 2277496 / 2277496 → 2277496 / 2277496 |
| rebuild_1024_to_4096 / FULL / fullfsync | 1.396 / 1.345 | 1.410 / 1.395 | 4.0 / 5.7 | 47.8748 / 45.9757 → 49.8096 / 48.5753 | 2277496 / 2277496 → 2277496 / 2277496 |
| rebuild_4096_to_512 / NORMAL | 1.647 / 1.666 | 1.624 / 1.695 | -1.6 / 1.3 | 38.2269 / 37.8372 → 37.6187 / 38.3269 | 6502184 / 6502184 → 6502184 / 6502184 |
| rebuild_4096_to_512 / FULL | 1.681 / 1.655 | 1.659 / 1.747 | -3.3 / 2.7 | 38.1129 / 36.8587 → 36.8493 / 37.8497 | 6498064 / 6498064 → 6498064 / 6498064 |
| rebuild_4096_to_512 / FULL / fullfsync | 1.441 / 1.444 | 1.426 / 1.418 | -1.3 / 0.4 | 64.6463 / 64.2432 → 63.8055 / 64.4722 | 6498488 / 6498488 → 6498488 / 6498488 |
| rebuild_same / NORMAL | 1.442 / 1.506 | 1.368 / 1.541 | 12.3 / 3.1 | 15.0886 / 15.2148 → 16.9415 / 15.6926 | 4204128 / 4204128 → 4204128 / 4204128 |
| rebuild_same / FULL | 1.390 / 1.431 | 1.422 / 1.452 | 3.4 / 3.1 | 14.8696 / 14.9902 → 15.3738 / 15.4622 | 4204128 / 4204128 → 4204128 / 4204128 |
| rebuild_same / FULL / fullfsync | 1.314 / 1.314 | 1.294 / 1.284 | -0.7 / 1.1 | 43.1730 / 43.3589 → 42.8633 / 43.8422 | 4204128 / 4204128 → 4204128 / 4204128 |
| backup_1024_to_4096 / NORMAL | 2.505 / 2.504 | 2.456 / 2.445 | -1.5 / -1.3 | 0.0115 / 0.0110 → 0.0110 / 0.0116 | 4098392 / 4098392 → 4098392 / 4098392 |
| backup_1024_to_4096 / FULL | 2.384 / 2.524 | 2.377 / 2.235 | -2.1 / -0.7 | 0.0118 / 0.0110 → 0.0110 / 0.0116 | 4098392 / 4098392 → 4098392 / 4098392 |
| backup_1024_to_4096 / FULL / fullfsync | 1.272 / 1.262 | 1.274 / 1.172 | -3.3 / -2.3 | 0.0165 / 0.0172 → 0.0167 / 0.0135 | 4098392 / 4098392 → 4098392 / 4098392 |
| backup_4096_to_512 / NORMAL | 2.613 / 2.417 | 2.440 / 2.398 | -0.9 / 1.5 | 0.0910 / 0.0932 → 0.0877 / 0.0852 | 6120976 / 6120976 → 6120976 / 6120976 |
| backup_4096_to_512 / FULL | 2.651 / 2.745 | 2.590 / 2.761 | -1.3 / 1.2 | 0.0903 / 0.0850 → 0.0835 / 0.0837 | 6120552 / 6120552 → 6120552 / 6120552 |
| backup_4096_to_512 / FULL / fullfsync | 1.380 / 1.377 | 1.377 / 1.380 | -0.3 / 0.3 | 0.1014 / 0.1045 → 0.1141 / 0.1037 | 6120552 / 6120552 → 6120552 / 6120552 |

Complete and Step timings remain separate; phase medians must not be summed. Backup LastStep includes remaining copies, conversion, publication and commit; the exclusive conversion probe is reported separately. For VACUUM there is one Step, so FirstStep and LastStep both cover the rebuild.

| Scenario | Native complete, ms | Managed complete, ms | Managed initialization, ms | Managed first Step, ms | Managed last Step, ms |
| --- | ---: | ---: | ---: | ---: | ---: |
| backup_same / NORMAL | 8.4382 / 9.1762 | 12.8069 / 12.3952 | 0.0118 / 0.0107 | 1.1075 / 0.0804 | 5.3055 / 5.2992 |
| backup_same / FULL | 7.6355 / 8.2811 | 11.5497 / 12.2367 | 0.0124 / 0.0115 | 0.0812 / 0.0812 | 5.9627 / 6.1154 |
| backup_same / FULL / fullfsync | 15.0272 / 15.0524 | 19.5140 / 18.5499 | 0.0199 / 0.0200 | 0.1076 / 0.1055 | 13.1273 / 12.4682 |
| rebuild_1024_to_4096 / NORMAL | 20.4089 / 20.2978 | 23.2927 / 22.0334 | 0.0000 / 0.0000 | 23.2923 / 22.0331 | 23.2923 / 22.0331 |
| rebuild_1024_to_4096 / FULL | 21.3358 / 20.7685 | 23.6461 / 24.0023 | 0.0000 / 0.0000 | 23.6457 / 24.0021 | 23.6457 / 24.0021 |
| rebuild_1024_to_4096 / FULL / fullfsync | 35.3351 / 34.8222 | 49.8100 / 48.5757 | 0.0000 / 0.0000 | 49.8096 / 48.5753 | 49.8096 / 48.5753 |
| rebuild_4096_to_512 / NORMAL | 23.1580 / 22.6097 | 37.6190 / 38.3272 | 0.0000 / 0.0000 | 37.6187 / 38.3269 | 37.6187 / 38.3269 |
| rebuild_4096_to_512 / FULL | 22.2100 / 21.6695 | 36.8496 / 37.8502 | 0.0000 / 0.0000 | 36.8493 / 37.8497 | 36.8493 / 37.8497 |
| rebuild_4096_to_512 / FULL / fullfsync | 44.7447 / 45.4554 | 63.8058 / 64.4728 | 0.0000 / 0.0000 | 63.8055 / 64.4722 | 63.8055 / 64.4722 |
| rebuild_same / NORMAL | 12.3821 / 10.1834 | 16.9418 / 15.6928 | 0.0000 / 0.0000 | 16.9415 / 15.6926 | 16.9415 / 15.6926 |
| rebuild_same / FULL | 10.8092 / 10.6475 | 15.3741 / 15.4627 | 0.0000 / 0.0000 | 15.3738 / 15.4622 | 15.3738 / 15.4622 |
| rebuild_same / FULL / fullfsync | 33.1147 / 34.1450 | 42.8637 / 43.8427 | 0.0000 / 0.0000 | 42.8633 / 43.8422 | 42.8633 / 43.8422 |
| backup_1024_to_4096 / NORMAL | 12.5021 / 12.7000 | 30.7112 / 31.0471 | 0.8547 / 0.6077 | 0.0110 / 0.0116 | 12.8947 / 12.8391 |
| backup_1024_to_4096 / FULL | 12.8610 / 14.3052 | 30.5667 / 31.9671 | 0.5081 / 0.6589 | 0.0110 / 0.0116 | 13.3501 / 13.5477 |
| backup_1024_to_4096 / FULL / fullfsync | 37.0418 / 39.9159 | 47.1834 / 46.7679 | 4.3746 / 4.8428 | 0.0167 / 0.0135 | 20.9515 / 21.2941 |
| backup_4096_to_512 / NORMAL | 16.0257 / 15.9982 | 39.0996 / 38.3576 | 0.6680 / 0.6675 | 0.0877 / 0.0852 | 31.8500 / 31.8494 |
| backup_4096_to_512 / FULL | 15.0137 / 14.3695 | 38.8822 / 39.6701 | 0.5499 / 0.5594 | 0.0835 / 0.0837 | 32.7082 / 33.0602 |
| backup_4096_to_512 / FULL / fullfsync | 39.9422 / 40.0217 | 54.9973 / 55.2254 | 4.4032 / 4.8273 | 0.1141 / 0.1037 | 43.7177 / 44.2410 |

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

