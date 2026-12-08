# M21.10 backup and rebuild completion controls

Two reversed before/after pairs; identical supplemental harnesses. Original qualification controls remain in the separate 448-case inventory.
Ratios are managed/native median elapsed time. These are additional workloads, not substitutes for original fixtures.
Managed retained memory uses untimed forced-GC samples at the row intervals recorded in each report: a lower bound on peak, not an exact allocator high-water mark.
I/O counters measure VFS bytes/calls; native and managed memory allocators and journal policies differ. See raw reports for contracts and samples.

This maintenance population uses native default VFS and managed MacOsVfs without either counting wrapper. It retains the same fixtures, modes, Steps, warmups and sample counts. I/O values are unavailable (-1); separate instrumented histories retain the calls/bytes.

## index-maintenance

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| backup_same / NORMAL | 1.283 / 1.101 | 1.513 / 1.148 | 4.5 / 5.0 | 0.0828 / 0.0802 → 0.0787 / 0.0798 | 196496 / 196496 → 196496 / 196496 |
| backup_same / FULL | 1.375 / 1.135 | 1.496 / 1.205 | 18.5 / 1.9 | 0.0807 / 0.0816 → 0.0813 / 0.0829 | 196496 / 196496 → 196496 / 196496 |
| backup_same / FULL / fullfsync | 1.230 / 1.225 | 1.225 / 1.238 | -0.4 / -4.8 | 0.1458 / 0.1112 → 0.1170 / 0.1126 | 196496 / 196496 → 196496 / 196496 |
| rebuild_1024_to_4096 / NORMAL | 1.143 / 1.210 | 1.095 / 1.231 | -3.5 / 2.1 | 23.6929 / 24.0888 → 22.8532 / 24.5990 | 2277496 / 2277496 → 2277496 / 2277496 |
| rebuild_1024_to_4096 / FULL | 1.130 / 1.135 | 1.183 / 1.150 | 2.2 / 4.7 | 23.3499 / 23.7619 → 23.8680 / 24.8797 | 2277496 / 2277496 → 2277496 / 2277496 |
| rebuild_1024_to_4096 / FULL / fullfsync | 1.360 / 1.387 | 1.386 / 1.396 | 3.1 / 1.3 | 46.8987 / 48.2518 → 48.3334 / 48.8959 | 2277496 / 2277496 → 2277496 / 2277496 |
| rebuild_4096_to_512 / NORMAL | 1.700 / 1.715 | 1.664 / 1.692 | -2.6 / 0.6 | 37.3708 / 37.0497 → 36.4067 / 37.2579 | 6502184 / 6502184 → 6502184 / 6502184 |
| rebuild_4096_to_512 / FULL | 1.710 / 1.627 | 1.672 / 1.658 | -2.8 / 1.5 | 37.6512 / 36.6126 → 36.5810 / 37.1477 | 6498064 / 6498064 → 6498064 / 6498064 |
| rebuild_4096_to_512 / FULL / fullfsync | 1.466 / 1.429 | 1.433 / 1.439 | 0.6 / 4.2 | 63.8165 / 63.8958 → 64.2030 / 66.6087 | 6498488 / 6498488 → 6498488 / 6498488 |
| rebuild_same / NORMAL | 1.386 / 1.570 | 1.522 / 1.707 | 11.4 / 5.8 | 14.7087 / 17.2258 → 16.3919 / 18.2183 | 4204128 / 4204128 → 4204128 / 4204128 |
| rebuild_same / FULL | 1.251 / 1.227 | 1.337 / 1.270 | 16.9 / -10.4 | 15.7026 / 18.1001 → 18.3579 / 16.2185 | 4204128 / 4204128 → 4204128 / 4204128 |
| rebuild_same / FULL / fullfsync | 1.263 / 1.259 | 1.318 / 1.307 | 1.7 / 1.0 | 42.7909 / 43.8990 → 43.5100 / 44.3167 | 4204128 / 4204128 → 4204128 / 4204128 |
| backup_1024_to_4096 / NORMAL | 2.413 / 2.166 | 2.269 / 2.187 | 2.4 / -2.2 | 0.0111 / 0.0119 → 0.0110 / 0.0110 | 4098392 / 4098392 → 4098392 / 4098392 |
| backup_1024_to_4096 / FULL | 2.425 / 2.288 | 1.883 / 1.838 | 13.3 / 7.4 | 0.0109 / 0.0118 → 0.0115 / 0.0112 | 4098392 / 4098392 → 4098392 / 4098392 |
| backup_1024_to_4096 / FULL / fullfsync | 1.286 / 1.289 | 1.286 / 1.329 | -4.8 / 0.3 | 0.0172 / 0.0172 → 0.0150 / 0.0167 | 4098392 / 4098392 → 4098392 / 4098392 |
| backup_4096_to_512 / NORMAL | 2.408 / 2.450 | 2.246 / 2.258 | 2.0 / 2.2 | 0.0860 / 0.0900 → 0.0832 / 0.0827 | 6120976 / 6120976 → 6120976 / 6120976 |
| backup_4096_to_512 / FULL | 2.679 / 2.367 | 2.179 / 2.144 | 6.9 / 0.2 | 0.0842 / 0.0863 → 0.0852 / 0.0901 | 6120552 / 6120552 → 6120552 / 6120552 |
| backup_4096_to_512 / FULL / fullfsync | 1.351 / 1.370 | 1.391 / 1.391 | -1.7 / 1.4 | 0.1170 / 0.1047 → 0.1095 / 0.1136 | 6120552 / 6120552 → 6120552 / 6120552 |

Complete and Step timings remain separate; phase medians must not be summed. Backup LastStep includes remaining copies, conversion, publication and commit; the exclusive conversion probe is reported separately. For VACUUM there is one Step, so FirstStep and LastStep both cover the rebuild.

| Scenario | Native complete, ms | Managed complete, ms | Managed initialization, ms | Managed first Step, ms | Managed last Step, ms |
| --- | ---: | ---: | ---: | ---: | ---: |
| backup_same / NORMAL | 7.7985 / 10.4744 | 11.7970 / 12.0205 | 0.0105 / 0.0121 | 0.0787 / 0.0798 | 5.3051 / 5.3086 |
| backup_same / FULL | 8.5294 / 11.8945 | 12.7590 / 14.3347 | 0.0127 / 0.0122 | 0.0813 / 0.0829 | 5.9734 / 6.1150 |
| backup_same / FULL / fullfsync | 15.9582 / 15.0195 | 19.5442 / 18.5972 | 0.0258 / 0.0210 | 0.1170 / 0.1126 | 13.5454 / 12.6067 |
| rebuild_1024_to_4096 / NORMAL | 20.8697 / 19.9756 | 22.8540 / 24.5992 | 0.0000 / 0.0000 | 22.8532 / 24.5990 | 22.8532 / 24.5990 |
| rebuild_1024_to_4096 / FULL | 20.1809 / 21.6408 | 23.8687 / 24.8802 | 0.0000 / 0.0000 | 23.8680 / 24.8797 | 23.8680 / 24.8797 |
| rebuild_1024_to_4096 / FULL / fullfsync | 34.8827 / 35.0192 | 48.3340 / 48.8965 | 0.0000 / 0.0000 | 48.3334 / 48.8959 | 48.3334 / 48.8959 |
| rebuild_4096_to_512 / NORMAL | 21.8855 / 22.0193 | 36.4070 / 37.2585 | 0.0000 / 0.0000 | 36.4067 / 37.2579 | 36.4067 / 37.2579 |
| rebuild_4096_to_512 / FULL | 21.8822 / 22.4097 | 36.5813 / 37.1482 | 0.0000 / 0.0000 | 36.5810 / 37.1477 | 36.5810 / 37.1477 |
| rebuild_4096_to_512 / FULL / fullfsync | 44.7995 / 46.3029 | 64.2035 / 66.6092 | 0.0000 / 0.0000 | 64.2030 / 66.6087 | 64.2030 / 66.6087 |
| rebuild_same / NORMAL | 10.7710 / 10.6730 | 16.3925 / 18.2188 | 0.0000 / 0.0000 | 16.3919 / 18.2183 | 16.3919 / 18.2183 |
| rebuild_same / FULL | 13.7312 / 12.7705 | 18.3580 / 16.2188 | 0.0000 / 0.0000 | 18.3579 / 16.2185 | 18.3579 / 16.2185 |
| rebuild_same / FULL / fullfsync | 33.0013 / 33.9178 | 43.5110 / 44.3175 | 0.0000 / 0.0000 | 43.5100 / 44.3167 | 43.5100 / 44.3167 |
| backup_1024_to_4096 / NORMAL | 13.3223 / 13.3076 | 30.2336 / 29.1032 | 0.2308 / 0.2260 | 0.0110 / 0.0110 | 13.0146 / 12.6491 |
| backup_1024_to_4096 / FULL | 18.2174 / 18.2301 | 34.3082 / 33.4982 | 0.2367 / 0.2425 | 0.0115 / 0.0112 | 13.3831 / 13.5065 |
| backup_1024_to_4096 / FULL / fullfsync | 36.9065 / 36.9396 | 47.4739 / 49.0804 | 4.3541 / 4.2497 | 0.0150 / 0.0167 | 22.8327 / 22.4509 |
| backup_4096_to_512 / NORMAL | 17.2384 / 17.0127 | 38.7186 / 38.4116 | 0.2327 / 0.2289 | 0.0832 / 0.0827 | 32.1634 / 32.2810 |
| backup_4096_to_512 / FULL | 19.2338 / 19.5764 | 41.9119 / 41.9667 | 0.2275 / 0.2484 | 0.0852 / 0.0901 | 32.7553 / 33.3995 |
| backup_4096_to_512 / FULL / fullfsync | 40.0078 / 39.8375 | 55.6559 / 55.4301 | 4.3075 / 4.3782 | 0.1095 / 0.1136 | 45.2360 / 44.9513 |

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

