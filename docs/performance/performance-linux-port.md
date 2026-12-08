# Linux port: performance and regression evidence

The Linux x64 port is measured against the pinned, unmodified SQLite 3.54.0 on the
same Ubuntu host. This establishes a first Linux baseline; comparisons with the
Windows or macOS machines do not establish a regression or improvement. The
overall <1.2× goal remains open. Implementation and validation details are in
[the Linux guide](../testing/linux-development.md) and [VFS source comparison](../design/linux-vfs.md).

## Host and method

Two Intel Xeon E5-2630 v2 CPUs / 24 logical processors, Ubuntu 20.04.3, kernel
5.4.0-216-generic, local ext4, .NET SDK 10.0.401/runtime 10.0.12. Native references
use Ubuntu Clang 10.0.0 with `-O3 -DNDEBUG -fPIC` and recorded retained-extension
flags. The Focal compiler/development files are installed in a user-local sysroot.
The CPU governor reports `powersave`; no affinity or governor changes were made.
Ubuntu 20.04 remains outside .NET 10’s supported Ubuntu release matrix.

The two sweeps reverse family order, with tiered compilation disabled, paired
native/managed sampling and result checks inside each harness. Builds, tests and
profiling finished before timing. All **448 identities** have measurements in
both runs, including Linux `HAS_MOVED`; **56 raw reports** pass identity, hash,
checksum and ratio validation. Production source hashes, including the native C
bridge, match the local candidate. Slowdown is managed median / native median.

## Cumulative thresholds

| Threshold | Scenarios below threshold in both runs |
| --- | ---: |
| <1.0× | 72 / 448 |
| <1.2× | 119 / 448 |
| <1.6× | 203 / 448 |
| <2.0× | 258 / 448 |
| <5.0× | 433 / 448 |

Counts overlap, use unrounded ratios and include labelled ownership/diagnostic
controls without frequency weighting. **190** scenarios do not meet <2× in both
runs; **15** do not meet <5×. The full ledger retains individual native/managed
batch times, allocations, contracts and both ratios.

## Common SQL and write scenarios

| Scenario | Linux slowdown range |
| --- | ---: |
| m7-dml: strict_checked_generated_unique_insert / NORMAL | 1.711–1.816× |
| m7-dml: after_insert_trigger_audit / NORMAL | 2.003–2.198× |
| m7-dml: indexed_update_same_rowid / NORMAL | 2.071–2.361× |
| m7-dml: indexed_update_changed_rowid / NORMAL | 2.118–2.379× |
| m7-dml: foreign_key_parent_lookup_insert / NORMAL | 1.501–1.555× |
| m7-dml: indexed_update_interior_pages / NORMAL | 1.714–1.852× |
| m7-dml: indexed_update_moving_rowids / NORMAL | 2.147–2.357× |
| m7-dml: indexed_update_all_values_changed / NORMAL | 2.371–2.517× |
| m7-dml: indexed_update_interior_all_values_changed / NORMAL | 2.437–2.609× |
| m7-dml: update_with_unaffected_index / NORMAL | 2.179–2.261× |
| m7-dml-long: indexed_update_same_rowid / NORMAL | 2.021–2.051× |
| m7-dml-long: indexed_update_changed_rowid / NORMAL | 1.922–1.965× |
| m7-dml-long: indexed_update_interior_pages / NORMAL | 2.092–2.106× |
| m7-dml-long: indexed_update_moving_rowids / NORMAL | 1.957–1.983× |
| m7-dml-long: indexed_update_all_values_changed / NORMAL | 2.022–2.064× |
| m7-dml-long: indexed_update_interior_all_values_changed / NORMAL | 2.176–2.200× |
| m7-dml-long: update_with_unaffected_index / NORMAL | 2.012–2.076× |
| sql: prepare_finalize / NORMAL | 0.907–0.918× |
| sql: prepared_primary_key_lookup / NORMAL | 1.321–1.329× |
| sql: batched_insert / NORMAL | 1.403–1.434× |
| sql: batched_insert / FULL | 1.299–1.343× |
| sql: single_insert_commits / NORMAL | 1.436–1.439× |
| sql: single_insert_commits / FULL | 1.148–1.178× |

Point lookup is **1.321–1.330×**; batched NORMAL/FULL inserts are
**1.403–1.435× / 1.299–1.343×**. Single-insert NORMAL/FULL commits are
**1.436–1.439× / 1.148–1.178×**. Short indexed/constraint/trigger DML spans
**1.501–2.609×**, and the longer indexed-update controls span **1.922–2.200×**.
These are current Linux gaps, not evidence of a change from an earlier Linux port.

## Linux VFS boundary

| Scenario | Slowdown range |
| --- | ---: |
| warm_pread_4096 | 1.086–1.088× |
| warm_pwrite_4096 | 1.050–1.054× |
| file_length | 1.178–1.180× |
| shared_lock_unlock | 1.199–1.202× |
| already_held_shared_lock | 1.200–1.203× |
| shared_owner_churn | 37.005–37.718× |
| canonical_path_has_moved | 1.018–1.027× |
| database_already_held_shared_lock | 1.002–1.003× |
| database_shared_owner_churn | 1.356–1.395× |
| database_shared_lock_unlock | 1.158–1.164× |

Warm reads/writes and metadata checks are close to native timing. The production
database shared-lock paths retain the macOS optimizations: already-held calls
are approximately 1.003×, acquisition/release 1.158–1.164× and shared-owner churn
1.356–1.395×.

The generic shared-owner churn control remains **37.005–37.718×**. It explicitly
requests the pending-byte range and must observe an external pending owner.
SQLite’s database-level SHARED operation can reuse another reader’s process lock.
PumaDB’s `database_*` controls implement that reuse too. The generic control is
retained as a contract-difference diagnostic, not an estimate of SQL lock cost.

## Complete family overview

| Family | Cases | Slowdown range across both runs | <2× in both |
| --- | ---: | ---: | ---: |
| m1-codecs | 1 | 0.668–0.669× | 1 |
| m1-codecs-representative | 12 | 0.586–2.598× | 11 |
| m1-codecs-records | 16 | 0.675–1.802× | 16 |
| m1-codecs-values | 27 | 0.431–1.989× | 27 |
| m1-codecs-comparisons | 1 | 1.541–1.558× | 1 |
| m1-codecs-checksums | 12 | 1.000–1.484× | 12 |
| m2-vfs | 10 | 1.002–37.718× | 9 |
| m3-pager-basic | 5 | 1.003–2.658× | 4 |
| m3-savepoints | 1 | 0.382–0.388× | 1 |
| m3-pager | 13 | 0.986–1.879× | 13 |
| m4-btree | 6 | 1.146–5.513× | 4 |
| m4-indexes | 1 | 1.356–1.384× | 1 |
| m4-indexes-owned | 1 | 1.295–1.300× | 1 |
| m5-prepare | 44 | 0.647–1.571× | 44 |
| m6-execution | 7 | 0.547–1.442× | 7 |
| m7-dml | 10 | 1.501–2.609× | 3 |
| m7-dml-long | 7 | 1.922–2.200× | 2 |
| m7-maintenance | 5 | 0.600–2.388× | 4 |
| sql | 6 | 0.907–1.439× | 6 |
| queries | 38 | 0.458–3.777× | 15 |
| builtins | 60 | 1.301–5.280× | 14 |
| api | 14 | 0.489–2.860× | 8 |
| extensions | 39 | 1.116–11.305× | 6 |
| fts-maintenance | 12 | 1.576–7.182× | 1 |
| fts-lookup | 49 | 0.201–3.664× | 22 |
| fts-merge | 11 | 1.731–6.154× | 4 |
| parity-functions | 28 | 0.597–4.930× | 13 |
| parity-maintenance | 12 | 1.408–2.321× | 8 |

## Largest remaining gaps

| Family / scenario | Slowdown range |
| --- | ---: |
| m2-vfs: shared_owner_churn | 37.005–37.718× |
| extensions: fts5 / delete / memory / one batch transaction | 11.304–11.305× |
| extensions: fts5 / insert / memory / one batch transaction | 9.998–10.863× |
| extensions: fts4 / rowid-point / memory / one batch transaction | 9.047–9.373× |
| extensions: fts5 / rowid-point / memory / one batch transaction | 7.066–7.312× |
| fts-maintenance: update-batch / memory | 6.981–7.182× |
| extensions: fts4 / delete / memory / one batch transaction | 7.055–7.072× |
| fts-maintenance: wal-update-batch / WAL/NORMAL | 6.078–6.405× |
| extensions: fts4 / insert / memory / one batch transaction | 6.298–6.378× |
| fts-merge: crisis-inserts / WAL/NORMAL | 5.856–6.154× |
| m4-btree: cursor_scan_copy_payload | 5.327–5.513× |
| fts-merge: default-inserts-normal / WAL/NORMAL | 5.247–5.430× |
| fts-maintenance: wal-update-batch / WAL/FULL | 5.330–5.419× |
| builtins: json_each / prepare | 4.951–5.280× |
| builtins: json_tree / prepare | 4.754–5.015× |

Linux follow-up profiling should prioritize FTS4/FTS5 inserts/deletes and rowid
access, contentless updates/merge work, indexed DML, JSON virtual-table preparation,
and owned B-tree cursor materialization. Compare those paths with `fts3_write.c`,
`fts5_index.c`, `vdbe.c`, `btree.c` and `json.c`; retain common-operation controls.
The copied-payload B-tree control has a different ownership boundary from its
native caller-buffer reference; its separately measured owned-native control
remains in the ledger. Per-inode lock coordination is a separate future contention
target. These measurements locate gaps; dedicated Linux work-count and profiling
comparisons are still needed before assigning individual causes or selecting fixes.
Supported Ubuntu releases, newer native compiler sensitivity, additional CPUs and
repeated controlled-host measurements belong to M12/M13 qualification.

## macOS regression protection

An isolated build of pre-port `53ca657b` and the final candidate ran 16 common SQL
and indexed-DML controls twice, alternating before/after order. Source/harness
changes affect host selection and native plumbing; the macOS adapter and shared
query/storage algorithms were preserved.

| macOS control | Before slowdown range | After slowdown range | Managed median change |
| --- | ---: | ---: | ---: |
| prepare_finalize / NORMAL | 1.063–1.085× | 1.051–1.080× | -0.3% |
| prepared_primary_key_lookup / NORMAL | 1.029–1.085× | 1.041–1.118× | +5.5% |
| batched_insert / NORMAL | 1.128–1.141× | 1.042–1.122× | -0.5% |
| batched_insert / FULL | 1.122–1.199× | 1.034–1.119× | -5.4% |
| single_insert_commits / NORMAL | 1.422–1.468× | 1.422–1.452× | -1.1% |
| single_insert_commits / FULL | 1.236–1.297× | 1.257–1.333× | -9.0% |
| strict_checked_generated_unique_insert / NORMAL | 1.101–1.127× | 1.143–1.148× | -3.5% |
| after_insert_trigger_audit / NORMAL | 1.080–1.094× | 1.100–1.139× | -0.2% |
| indexed_update_same_rowid / NORMAL | 0.976–0.984× | 0.998–1.006× | +3.0% |
| indexed_update_changed_rowid / NORMAL | 1.105–1.142× | 1.137–1.140× | +2.4% |
| foreign_key_parent_lookup_insert / NORMAL | 0.967–0.969× | 0.949–0.949× | -1.4% |
| indexed_update_interior_pages / NORMAL | 0.889–0.907× | 0.907–0.908× | +1.5% |
| indexed_update_moving_rowids / NORMAL | 1.113–1.130× | 1.134–1.151× | +1.6% |
| indexed_update_all_values_changed / NORMAL | 1.038–1.056× | 1.062–1.083× | +2.1% |
| indexed_update_interior_all_values_changed / NORMAL | 1.144–1.162× | 1.188–1.211× | +1.9% |
| update_with_unaffected_index / NORMAL | 1.166–1.222× | 1.226–1.234× | +2.3% |

Change compares the means of the two per-run managed medians. The largest
increase is **5.5%** for point lookup; indexed DML ranges **−3.5% to +3.0%**.
No measured common-operation increase exceeds 10%. Raw sample dispersion and
native timing shifts are retained; this narrow check does not close global M17
regression or <1.2× qualification. Windows timings were not rerun during this port.

## Evidence

- [All 448 scenarios](performance-linux-port-20261021-c1-scenarios.md)
- Validated summary (`benchmarks/results/linux-port-20261021-c1-summary.json`) and immutable run manifest (`benchmarks/results/linux-port-20261021-c1-manifest.json`)
- Linux host and toolchain (`benchmarks/results/linux-port-20261021/host.json`)
- Linux tests, deployment/profiling checks and binary hashes (`benchmarks/results/linux-port-20261021/linux-validation.json`)
- macOS tests (`benchmarks/results/linux-port-20261021/macos-validation.json`) and paired common-operation controls (`benchmarks/results/linux-port-20261021/macos-controls/comparison.json`)

Linux passes 4,036 engine tests and 13,611 parity tests, with nine Windows-only
engine skips and the unchanged 188 feature exclusions. macOS passes 4,033 engine
and 13,611 parity tests. Three explicit experiments remain outside the executed
engine population. Both Linux deployment modes execute the real engine in
WAL/NORMAL and WAL/FULL; warnings are treated as errors. These checks prepare M12
and preserve its broader durability/reliability gates.
