# M17 final pager and WAL attribution

These are separate instrumented managed runs of identical harnesses on immediate C23 and the current candidate. VFS calls and requested bytes are not kernel syscall counts or native I/O counts. Phase clocks include instrumentation and a single process order; they are not acceptance timings. Native ratios and commit distributions remain in the reversed original qualification.

| Workload / durability | Commits / pages each | WAL bytes before → current | Identity checks | SHM lock / unlock calls | WAL gathered writes / sync calls |
| --- | ---: | ---: | ---: | ---: | ---: |
| growing_wal_300_commits / Normal | 300 / 1 | 1,236,032 → 1,236,032 | 600 | 901 / 901 | 300 / 1 |
| growing_wal_3000_commits / Normal | 3000 / 1 | 12,360,032 → 12,360,032 | 6,000 | 9,001 / 9,001 | 3,000 / 1 |
| batch_16_pages / Normal | 64 / 16 | 4,218,912 → 4,218,912 | 128 | 193 / 193 | 1,024 / 1 |
| page1_transaction_commits / Normal | 300 / 1 | 1,236,032 → 1,236,032 | 600 | 901 / 901 | 300 / 1 |
| growing_wal_300_commits / Full | 300 / 1 | 2,472,032 → 2,472,032 | 600 | 901 / 901 | 600 / 301 |
| growing_wal_3000_commits / Full | 3000 / 1 | 24,720,032 → 24,720,032 | 6,000 | 9,001 / 9,001 | 6,000 / 3,001 |
| batch_16_pages / Full | 64 / 16 | 4,482,592 → 4,482,592 | 128 | 193 / 193 | 1,088 / 65 |
| page1_transaction_commits / Full | 300 / 1 | 2,472,032 → 2,472,032 | 600 | 901 / 901 | 600 / 301 |

All foreground and checkpoint VFS counts/bytes match the control.

NORMAL and FULL retain their distinct sync/padding policies. Entry and pre-publication identity checks guard different external-change windows. Gathered writes, retained descriptors and resident-page reuse already operate here; removing these checks is not justified by their count alone.

| Workload / durability | Phase | Allocation before → current, B | Instrumented phase total before → current, ms |
| --- | --- | ---: | ---: |
| growing_wal_300_commits / Normal | beginWrite | 824 → 824 | 1.083 → 1.036 |
| growing_wal_300_commits / Normal | readCopyDispose | 7,200 → 7,200 | 0.031 → 0.032 |
| growing_wal_300_commits / Normal | writePage | 192 → 192 | 0.025 → 0.024 |
| growing_wal_300_commits / Normal | commit | 17,096 → 17,096 | 2.016 → 2.001 |
| growing_wal_3000_commits / Normal | beginWrite | 824 → 824 | 9.435 → 9.240 |
| growing_wal_3000_commits / Normal | readCopyDispose | 72,000 → 72,000 | 0.255 → 0.277 |
| growing_wal_3000_commits / Normal | writePage | 192 → 192 | 0.214 → 0.208 |
| growing_wal_3000_commits / Normal | commit | 168,296 → 168,296 | 19.279 → 19.235 |
| batch_16_pages / Normal | beginWrite | 824 → 824 | 0.256 → 0.225 |
| batch_16_pages / Normal | readCopyDispose | 24,576 → 24,576 | 0.085 → 0.085 |
| batch_16_pages / Normal | writePage | 1,208 → 1,208 | 0.095 → 0.087 |
| batch_16_pages / Normal | commit | 3,880 → 3,880 | 3.343 → 3.227 |
| page1_transaction_commits / Normal | beginWrite | 824 → 824 | 1.103 → 0.934 |
| page1_transaction_commits / Normal | readCopyDispose | 7,200 → 7,200 | 0.031 → 0.030 |
| page1_transaction_commits / Normal | writePage | 192 → 192 | 0.022 → 0.021 |
| page1_transaction_commits / Normal | commit | 17,096 → 17,096 | 1.999 → 1.769 |
| growing_wal_300_commits / Full | beginWrite | 824 → 824 | 1.280 → 1.134 |
| growing_wal_300_commits / Full | readCopyDispose | 7,200 → 7,200 | 0.052 → 0.046 |
| growing_wal_300_commits / Full | writePage | 192 → 192 | 0.030 → 0.025 |
| growing_wal_300_commits / Full | commit | 17,096 → 17,096 | 11.570 → 11.404 |
| growing_wal_3000_commits / Full | beginWrite | 824 → 824 | 11.381 → 11.907 |
| growing_wal_3000_commits / Full | readCopyDispose | 72,000 → 72,000 | 0.408 → 0.455 |
| growing_wal_3000_commits / Full | writePage | 192 → 192 | 0.273 → 0.264 |
| growing_wal_3000_commits / Full | commit | 168,336 → 168,336 | 123.656 → 114.422 |
| batch_16_pages / Full | beginWrite | 824 → 824 | 0.313 → 0.242 |
| batch_16_pages / Full | readCopyDispose | 24,576 → 24,576 | 0.114 → 0.085 |
| batch_16_pages / Full | writePage | 1,208 → 1,208 | 0.122 → 0.091 |
| batch_16_pages / Full | commit | 3,880 → 3,880 | 6.922 → 6.042 |
| page1_transaction_commits / Full | beginWrite | 824 → 824 | 1.177 → 1.069 |
| page1_transaction_commits / Full | readCopyDispose | 7,200 → 7,200 | 0.044 → 0.041 |
| page1_transaction_commits / Full | writePage | 192 → 192 | 0.030 → 0.025 |
| page1_transaction_commits / Full | commit | 17,096 → 17,096 | 12.004 → 10.752 |

The read-copy-dispose phase deliberately exercises the public page lease/copy contract. It does not imply that internal B-tree mutation makes a full page copy per field. Transaction counts and page counts above explain the cumulative phase allocations. Checkpoint and rollback remain separate from foreground commit clocks; full fault/native coexistence tests cover publication, read marks and ownership.

Raw before/after manifest (`benchmarks/results/m17-finish-c3-pager-manifest.json`)

## Native commit ratios and separate tail diagnostics

Batch ratios below come from the original reversed paired qualification. Each raw process also records 128 individually timed transactions after the indicated growing-WAL history, native first and then managed. Those p95 observations are separate diagnostics, not percentiles inferred from batch averages. FULL/native-default and FULL/conservative-PSOW=0 remain distinct contracts.

| Workload / durability / native reference | Before batch × | Current batch × | Current native / managed p95, µs (two pairs each) | Current p95 slowdown × | Current B/transaction |
| --- | ---: | ---: | ---: | ---: | ---: |
| batch_16_pages / NORMAL / native-default | 0.985 / 0.993 | 0.968 / 0.979 | 67.0 / 62.0 / 60.0 / 62.6 | 0.896 / 1.010 | 476.4 / 476.4 |
| growing_wal_300_commits / NORMAL / native-default | 1.705 / 1.696 | 1.719 / 1.720 | 6.0 / 6.0 / 9.7 / 9.3 | 1.617 / 1.550 | 84.4 / 84.4 |
| growing_wal_3000_commits / NORMAL / native-default | 1.660 / 1.695 | 1.644 / 1.646 | 7.0 / 7.0 / 10.9 / 11.2 | 1.557 / 1.600 | 80.4 / 80.4 |
| batch_16_pages / FULL / native-default | 1.010 / 1.008 | 0.984 / 0.987 | 108.0 / 104.0 / 102.9 / 108.1 | 0.953 / 1.039 | 476.4 / 476.4 |
| growing_wal_300_commits / FULL / native-default | 1.167 / 1.111 | 1.123 / 1.210 | 40.0 / 38.0 / 42.7 / 43.8 | 1.068 / 1.153 | 84.4 / 84.4 |
| growing_wal_3000_commits / FULL / native-default | 1.237 / 1.178 | 1.606 / 1.226 | 38.0 / 38.0 / 51.5 / 52.7 | 1.355 / 1.387 | 80.5 / 80.5 |
| batch_16_pages / FULL / conservative-psow-0 | 1.015 / 0.967 | 0.989 / 0.990 | 109.0 / 104.0 / 105.0 / 111.7 | 0.963 / 1.074 | 476.4 / 476.4 |
| growing_wal_300_commits / FULL / conservative-psow-0 | 1.104 / 1.153 | 1.133 / 1.124 | 37.0 / 39.0 / 41.4 / 46.2 | 1.119 / 1.185 | 84.4 / 84.4 |
| growing_wal_3000_commits / FULL / conservative-psow-0 | 2.496 / 1.170 | 1.082 / 1.115 | 40.0 / 40.0 / 47.1 / 47.2 | 1.177 / 1.180 | 80.5 / 80.5 |

Original full matrix (`docs/performance/performance-m17-finish-c3-qualification-scenarios.md`)
