# M21.10 maintenance confirmation

Two reversed before/after pairs; identical supplemental harnesses. Original qualification controls remain in the separate 448-case inventory.
Ratios are managed/native median elapsed time. These are additional workloads, not substitutes for original fixtures.
Managed retained memory uses untimed forced-GC samples at the row intervals recorded in each report: a lower bound on peak, not an exact allocator high-water mark.
I/O counters measure VFS bytes/calls; native and managed memory allocators and journal policies differ. See raw reports for contracts and samples.

This maintenance population uses native default VFS and managed MacOsVfs without either counting wrapper. It retains the same fixtures, modes, Steps, warmups and sample counts. I/O values are unavailable (-1); separate instrumented histories retain the calls/bytes.

## index-maintenance

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| backup_same / NORMAL | 1.255 / 1.366 | 1.350 / 1.501 | -12.7 / 11.5 | 0.0835 / 0.0804 → 0.0815 / 0.0816 | 196496 / 196496 → 196496 / 196496 |
| backup_same / FULL | 1.243 / 1.439 | 1.333 / 1.462 | -6.1 / -0.2 | 0.0804 / 0.0807 → 0.0797 / 0.0807 | 196496 / 196496 → 196496 / 196496 |
| backup_same / FULL / fullfsync | 1.240 / 1.223 | 1.241 / 1.237 | -0.1 / -5.0 | 0.1074 / 0.1040 → 0.1085 / 0.1048 | 196496 / 196496 → 196496 / 196496 |
| rebuild_1024_to_4096 / NORMAL | 1.104 / 1.106 | 1.103 / 1.111 | 0.1 / 1.3 | 22.8574 / 23.0580 → 22.8883 / 23.3690 | 2277496 / 2277496 → 2277496 / 2277496 |
| rebuild_1024_to_4096 / FULL | 1.121 / 1.140 | 1.123 / 1.104 | -0.4 / -0.8 | 23.3799 / 23.5673 → 23.2773 / 23.3785 | 2277496 / 2277496 → 2277496 / 2277496 |
| rebuild_1024_to_4096 / FULL / fullfsync | 1.417 / 1.421 | 1.381 / 1.426 | -2.9 / -0.8 | 48.2434 / 48.8134 → 46.8466 / 48.4242 | 2277496 / 2277496 → 2277496 / 2277496 |
| rebuild_4096_to_512 / NORMAL | 1.660 / 1.650 | 1.656 / 1.627 | -0.8 / -0.7 | 38.1180 / 37.9205 → 37.8155 / 37.6450 | 6502184 / 6502184 → 6502184 / 6502184 |
| rebuild_4096_to_512 / FULL | 1.723 / 1.720 | 1.749 / 1.666 | 1.1 / -2.1 | 36.9502 / 37.1445 → 37.3633 / 36.3640 | 6498064 / 6498064 → 6498064 / 6498064 |
| rebuild_4096_to_512 / FULL / fullfsync | 1.401 / 1.430 | 1.410 / 1.385 | -1.5 / -2.8 | 65.0064 / 66.3334 → 64.0127 / 64.4480 | 6498488 / 6498488 → 6498488 / 6498488 |
| rebuild_same / NORMAL | 1.418 / 1.485 | 1.445 / 1.601 | 1.6 / -0.7 | 14.8367 / 15.1068 → 15.0780 / 15.0030 | 4204128 / 4204128 → 4204128 / 4204128 |
| rebuild_same / FULL | 1.419 / 1.391 | 1.570 / 1.350 | 4.9 / -1.0 | 15.1659 / 15.1370 → 15.9066 / 14.9843 | 4204128 / 4204128 → 4204128 / 4204128 |
| rebuild_same / FULL / fullfsync | 1.255 / 1.298 | 1.318 / 1.303 | -0.0 / -2.2 | 43.7639 / 43.6866 → 43.7470 / 42.7286 | 4204128 / 4204128 → 4204128 / 4204128 |
| backup_1024_to_4096 / NORMAL | 2.346 / 2.227 | 2.471 / 2.411 | -2.6 / -0.4 | 0.0119 / 0.0113 → 0.0110 / 0.0110 | 4098392 / 4098392 → 4098392 / 4098392 |
| backup_1024_to_4096 / FULL | 2.372 / 2.103 | 2.298 / 2.388 | -3.7 / -11.5 | 0.0107 / 0.0132 → 0.0127 / 0.0115 | 4098392 / 4098392 → 4098392 / 4098392 |
| backup_1024_to_4096 / FULL / fullfsync | 1.242 / 1.298 | 1.304 / 1.316 | -2.8 / -0.5 | 0.0168 / 0.0151 → 0.0170 / 0.0170 | 4098392 / 4098392 → 4098392 / 4098392 |
| backup_4096_to_512 / NORMAL | 2.390 / 2.177 | 2.465 / 2.430 | -0.8 / -9.3 | 0.0845 / 0.4171 → 0.0835 / 0.0856 | 6120976 / 6120976 → 6120976 / 6120976 |
| backup_4096_to_512 / FULL | 2.676 / 2.198 | 2.710 / 2.655 | 0.7 / -7.5 | 0.0835 / 0.0895 → 0.0962 / 0.0844 | 6120552 / 6120552 → 6120552 / 6120552 |
| backup_4096_to_512 / FULL / fullfsync | 1.415 / 1.451 | 1.345 / 1.354 | -2.5 / -2.1 | 0.1020 / 0.0991 → 0.1025 / 0.1051 | 6120552 / 6120552 → 6120552 / 6120552 |

Complete and Step timings remain separate; phase medians must not be summed. Backup LastStep includes remaining copies, conversion, publication and commit; the exclusive conversion probe is reported separately. For VACUUM there is one Step, so FirstStep and LastStep both cover the rebuild.

| Scenario | Native complete, ms | Managed complete, ms | Managed initialization, ms | Managed first Step, ms | Managed last Step, ms |
| --- | ---: | ---: | ---: | ---: | ---: |
| backup_same / NORMAL | 7.7390 / 8.1604 | 10.4447 / 12.2469 | 0.0107 / 0.0107 | 0.0815 / 0.0816 | 5.2403 / 5.2087 |
| backup_same / FULL | 7.9861 / 7.6850 | 10.6422 / 11.2360 | 0.0113 / 0.0118 | 0.0797 / 0.0807 | 5.9682 / 5.9742 |
| backup_same / FULL / fullfsync | 14.9531 / 14.9651 | 18.5580 / 18.5126 | 0.0215 / 0.0184 | 0.1085 / 0.1048 | 12.5747 / 12.4281 |
| rebuild_1024_to_4096 / NORMAL | 20.7592 / 21.0374 | 22.8886 / 23.3692 | 0.0000 / 0.0000 | 22.8883 / 23.3690 | 22.8883 / 23.3690 |
| rebuild_1024_to_4096 / FULL | 20.7371 / 21.1852 | 23.2776 / 23.3788 | 0.0000 / 0.0000 | 23.2773 / 23.3785 | 23.2773 / 23.3785 |
| rebuild_1024_to_4096 / FULL / fullfsync | 33.9195 / 33.9570 | 46.8468 / 48.4249 | 0.0000 / 0.0000 | 46.8466 / 48.4242 | 46.8466 / 48.4242 |
| rebuild_4096_to_512 / NORMAL | 22.8288 / 23.1350 | 37.8158 / 37.6454 | 0.0000 / 0.0000 | 37.8155 / 37.6450 | 37.8155 / 37.6450 |
| rebuild_4096_to_512 / FULL | 21.3678 / 21.8245 | 37.3636 / 36.3645 | 0.0000 / 0.0000 | 37.3633 / 36.3640 | 37.3633 / 36.3640 |
| rebuild_4096_to_512 / FULL / fullfsync | 45.4021 / 46.5212 | 64.0133 / 64.4484 | 0.0000 / 0.0000 | 64.0127 / 64.4480 | 64.0127 / 64.4480 |
| rebuild_same / NORMAL | 10.4319 / 9.3702 | 15.0784 / 15.0032 | 0.0000 / 0.0000 | 15.0780 / 15.0030 | 15.0780 / 15.0030 |
| rebuild_same / FULL | 10.1320 / 11.0961 | 15.9070 / 14.9845 | 0.0000 / 0.0000 | 15.9066 / 14.9843 | 15.9066 / 14.9843 |
| rebuild_same / FULL / fullfsync | 33.1958 / 32.7845 | 43.7474 / 42.7292 | 0.0000 / 0.0000 | 43.7470 / 42.7286 | 43.7470 / 42.7286 |
| backup_1024_to_4096 / NORMAL | 12.5095 / 12.6240 | 30.9064 / 30.4355 | 1.3715 / 0.6664 | 0.0110 / 0.0110 | 12.6405 / 12.7123 |
| backup_1024_to_4096 / FULL | 13.3327 / 13.2126 | 30.6328 / 31.5513 | 0.7288 / 1.7122 | 0.0127 / 0.0115 | 13.4115 / 13.4340 |
| backup_1024_to_4096 / FULL / fullfsync | 36.8677 / 37.7356 | 48.0907 / 49.6597 | 4.3810 / 4.7368 | 0.0170 / 0.0170 | 21.1757 / 21.5605 |
| backup_4096_to_512 / NORMAL | 15.4177 / 15.8375 | 37.9990 / 38.4799 | 0.7962 / 0.7036 | 0.0835 / 0.0856 | 31.7776 / 31.9148 |
| backup_4096_to_512 / FULL | 14.7456 / 14.8723 | 39.9677 / 39.4911 | 0.7820 / 0.6844 | 0.0962 / 0.0844 | 33.1876 / 33.1598 |
| backup_4096_to_512 / FULL / fullfsync | 40.9739 / 40.8788 | 55.1048 / 55.3651 | 5.2842 / 4.6846 | 0.1025 / 0.1051 | 44.1501 / 44.3134 |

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

