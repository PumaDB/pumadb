# M16 pager and WAL work attribution

These are separate instrumented managed runs of identical harnesses on frozen C24 and the current candidate. VFS calls and requested bytes are not kernel syscall counts or native I/O counts. Phase clocks include instrumentation and a single process order; they are not acceptance timings. Native ratios and commit distributions remain in the reversed original qualification.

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
| growing_wal_300_commits / Normal | beginWrite | 824 → 824 | 0.925 → 1.033 |
| growing_wal_300_commits / Normal | readCopyDispose | 7,200 → 7,200 | 0.027 → 0.032 |
| growing_wal_300_commits / Normal | writePage | 192 → 192 | 0.023 → 0.024 |
| growing_wal_300_commits / Normal | commit | 17,096 → 17,096 | 1.747 → 1.921 |
| growing_wal_3000_commits / Normal | beginWrite | 824 → 824 | 9.327 → 9.361 |
| growing_wal_3000_commits / Normal | readCopyDispose | 72,000 → 72,000 | 0.237 → 0.273 |
| growing_wal_3000_commits / Normal | writePage | 192 → 192 | 0.210 → 0.210 |
| growing_wal_3000_commits / Normal | commit | 168,296 → 168,296 | 19.148 → 19.034 |
| batch_16_pages / Normal | beginWrite | 824 → 824 | 0.229 → 0.258 |
| batch_16_pages / Normal | readCopyDispose | 24,576 → 24,576 | 0.086 → 0.086 |
| batch_16_pages / Normal | writePage | 1,208 → 1,208 | 0.095 → 0.094 |
| batch_16_pages / Normal | commit | 3,880 → 3,880 | 3.198 → 3.355 |
| page1_transaction_commits / Normal | beginWrite | 824 → 824 | 0.940 → 0.929 |
| page1_transaction_commits / Normal | readCopyDispose | 7,200 → 7,200 | 0.027 → 0.030 |
| page1_transaction_commits / Normal | writePage | 192 → 192 | 0.022 → 0.023 |
| page1_transaction_commits / Normal | commit | 17,096 → 17,096 | 1.769 → 1.739 |
| growing_wal_300_commits / Full | beginWrite | 824 → 824 | 1.271 → 1.101 |
| growing_wal_300_commits / Full | readCopyDispose | 7,200 → 7,200 | 0.050 → 0.044 |
| growing_wal_300_commits / Full | writePage | 192 → 192 | 0.028 → 0.026 |
| growing_wal_300_commits / Full | commit | 17,096 → 17,096 | 10.388 → 10.140 |
| growing_wal_3000_commits / Full | beginWrite | 824 → 824 | 11.550 → 11.458 |
| growing_wal_3000_commits / Full | readCopyDispose | 72,000 → 72,000 | 0.405 → 0.444 |
| growing_wal_3000_commits / Full | writePage | 192 → 192 | 0.266 → 0.295 |
| growing_wal_3000_commits / Full | commit | 168,336 → 168,336 | 126.770 → 109.350 |
| batch_16_pages / Full | beginWrite | 824 → 824 | 0.291 → 0.259 |
| batch_16_pages / Full | readCopyDispose | 24,576 → 24,576 | 0.098 → 0.094 |
| batch_16_pages / Full | writePage | 1,208 → 1,208 | 0.104 → 0.100 |
| batch_16_pages / Full | commit | 3,880 → 3,880 | 6.832 → 5.981 |
| page1_transaction_commits / Full | beginWrite | 824 → 824 | 1.075 → 1.171 |
| page1_transaction_commits / Full | readCopyDispose | 7,200 → 7,200 | 0.042 → 0.046 |
| page1_transaction_commits / Full | writePage | 192 → 192 | 0.026 → 0.030 |
| page1_transaction_commits / Full | commit | 17,096 → 17,096 | 10.026 → 10.119 |

The read-copy-dispose phase deliberately exercises the public page lease/copy contract. It does not imply that internal B-tree mutation makes a full page copy per field. Transaction counts and page counts above explain the cumulative phase allocations. Checkpoint and rollback remain separate from foreground commit clocks; full fault/native coexistence tests cover publication, read marks and ownership.

Raw before/after manifest (`benchmarks/results/m16-tail-c10-pager-phases-manifest.json`)

## Native commit ratios and separate tail diagnostics

Batch ratios below come from the original reversed paired qualification. Each raw process also records 128 individually timed transactions after the indicated growing-WAL history, native first and then managed. Those p95 observations are separate diagnostics, not percentiles inferred from batch averages. FULL/native-default and FULL/conservative-PSOW=0 remain distinct contracts.

| Workload / durability / native reference | Before batch × | Current batch × | Current native / managed p95, µs (two pairs each) | Current p95 slowdown × | Current B/transaction |
| --- | ---: | ---: | ---: | ---: | ---: |
| batch_16_pages / NORMAL / native-default | 0.995 / 0.964 | 0.973 / 0.976 | 65.0 / 66.0 / 61.8 / 63.3 | 0.951 / 0.959 | 476.4 / 476.4 |
| growing_wal_300_commits / NORMAL / native-default | 1.726 / 1.657 | 1.719 / 1.669 | 6.0 / 6.0 / 9.9 / 9.3 | 1.650 / 1.550 | 84.4 / 84.4 |
| growing_wal_3000_commits / NORMAL / native-default | 1.645 / 1.616 | 1.631 / 1.657 | 7.0 / 7.0 / 11.0 / 11.3 | 1.571 / 1.614 | 80.4 / 80.4 |
| batch_16_pages / FULL / native-default | 0.994 / 1.022 | 1.029 / 0.950 | 109.0 / 108.0 / 119.0 / 111.6 | 1.092 / 1.033 | 476.4 / 476.4 |
| growing_wal_300_commits / FULL / native-default | 1.253 / 1.297 | 1.276 / 1.305 | 33.0 / 36.0 / 47.0 / 49.9 | 1.424 / 1.386 | 84.4 / 84.4 |
| growing_wal_3000_commits / FULL / native-default | 0.512 / 0.468 | 1.088 / 1.061 | 46.0 / 40.0 / 51.7 / 49.0 | 1.124 / 1.225 | 80.5 / 80.5 |
| batch_16_pages / FULL / conservative-psow-0 | 0.981 / 0.967 | 0.993 / 1.006 | 115.0 / 119.0 / 117.7 / 117.6 | 1.023 / 0.988 | 476.4 / 476.4 |
| growing_wal_300_commits / FULL / conservative-psow-0 | 1.171 / 1.105 | 1.109 / 1.117 | 43.0 / 45.0 / 46.5 / 48.8 | 1.081 / 1.084 | 84.4 / 84.4 |
| growing_wal_3000_commits / FULL / conservative-psow-0 | 1.102 / 1.081 | 1.132 / 1.071 | 54.0 / 98.0 / 51.2 / 51.7 | 0.948 / 0.528 | 80.5 / 80.5 |

[Original full matrix](performance-m16-tail-c10-qualification-scenarios.md)
