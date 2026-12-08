# M18 final macOS: losses and regression review

[Final implementation and platform evidence](performance-m18.md).

Numerical 241/361 gate remains open. Request GC-history and documented cold-start costs remain explicit exceptions; no follow-up restores a primary pass.

Counts stay **82 / 180 / 259 / 343 / 442**. Every lost threshold and repeated >5% flag follows; full absolute times and native ratios are in the 448-scenario report (`docs/performance/performance-m18-final-macos-full-scenarios.md`).

| Identity | Lost thresholds | Managed change % | Ratio change % | Assessment |
| --- | --- | ---: | ---: | --- |
| m1-codecs-representative :: mixed_1_9_byte_encode_decode | None; flag | 3.10 / 8.82 | 5.81 / 8.68 | Unchanged codec source; full-family follow-up improves both managed observations. Original repeated ratio flag stays recorded. |
| m1-codecs-representative :: exact_span_page_edge_decode | below2.0x | 23.71 / -12.67 | 23.06 / -14.21 | Opposite-signed primary changes; unchanged codec source and both follow-up managed observations improve. Retain the lost 2x pass. |
| m2-vfs :: database_already_held_shared_lock | below2.0x | -12.34 / 0.15 | -12.25 / 0.27 | Unchanged lock source and ownership contract; final second observation is 2.001x with +0.15% managed time. Retain the boundary crossing. |
| m3-pager-basic :: page1_transaction_commits / FULL / checkpoint inclusive | below1.2x | 9.40 / 8.47 | 11.13 / -1.50 | Primary +9.4/+8.5%; follow-up +1.9/+2.3%. Pager, sync and checkpoint source unchanged. WAL companions have no repeated >10% flag. Keep the 1.2x loss. |
| m3-pager :: batch_16_pages / NORMAL / native-default | below1.0x | -0.25 / 17.70 | -1.76 / 10.08 | One-process primary increase; follow-up -1.7/+0.8%. Unchanged storage implementation. Keep the 1x loss. |
| m3-pager :: growing_wal_3000_commits / FULL / native-default | below1.2x, below1.6x, below2.0x | 0.14 / 204.70 | -15.12 / 153.39 | One process has +205% managed time, with large stalls in both native and managed raw samples, no timed GC, identical allocations and WAL sizes. Follow-up improves both managed times. Short transaction-tail and WAL companions remain separate; the three lost passes stay recorded. |
| m3-pager :: batch_16_pages / FULL / conservative-psow-0 | below1.0x | 3.70 / 6.49 | 2.12 / 14.24 | Primary +3.7/+6.5%; follow-up +1.2/-0.3%, unchanged durability/padding. Keep the 1x loss. |
| m4-btree :: insert_3000_single_transaction / NORMAL | below1.0x | 0.65 / -2.64 | 2.65 / -3.86 | Primary +0.65/-2.64%; unchanged B-tree implementation. Preserve the 1x crossing and all common write controls. |
| m5-prepare :: first_statement_long_tail / held_read / preencoded_utf8 | below1.2x | 11.80 / 0.68 | 10.96 / 1.97 | One-process +11.8%, other +0.7%. Repeated default-runtime family has no >10% flag. Original long-tail ownership contract and 1.2x loss remain. |
| m7-dml :: indexed_update_same_rowid / NORMAL | below1.0x | 3.16 / 1.40 | 2.13 / 2.03 | Small +3.2/+1.4% crossing of 1x; ordinary indexed writes have no repeated >5% common-control flag under either runtime. No DML source change. |
| m7-maintenance :: create_index_shuffled_keys / NORMAL | None; flag | 6.53 / 5.54 | 1.61 / 8.50 | Primary +6.5/+5.5%; follow-up -7.8/+73.7% with changing native timing. Storage/index builder source unchanged, and no repeatable >10% change is established. Preserve this smaller watchpoint. |
| sql :: single_insert_commits / FULL | below1.2x | 0.50 / 0.59 | 8.01 / 3.42 | Managed +0.5/+0.6%; faster native timing causes the 1.2x loss. Common FULL writes and WAL tails remain protected. |
| queries :: sort_top100 / execute | below2.0x | 1.71 / -0.34 | 2.84 / 1.57 | Primary +1.7/-0.3%, one final ratio 2.002x. Separate common top-100 has no repeated >5% flag. Retain the lost pass. |
| queries :: partial_index / prepare | below2.0x | 7.61 / -0.41 | 11.74 / -0.14 | One-process +7.6%, other -0.4%; retain the 2x boundary crossing. No repeated slowdown is established. |
| builtins :: format_integer / execute | below1.6x | 4.11 / -1.46 | 2.53 / -3.53 | Opposite-signed small managed changes around 1.6x, unchanged integer formatting. Lost pass retained. |
| builtins :: format_real / execute | below2.0x | 2.42 / -0.51 | 4.12 / -0.22 | Small opposite-signed changes around 2x, unchanged real formatting. Lost pass retained. |
| builtins :: date_parse / execute | below1.6x | -0.76 / 3.88 | 0.36 / 5.07 | Small opposite-signed changes around 1.6x, unchanged date parser. Lost pass retained. |
| builtins :: json_operators / prepare | below1.6x | 2.82 / -1.44 | 1.80 / 2.12 | Small opposite-signed changes around 1.6x. Preparation and JSON execution gains do not restore this pass. |
| api :: scalar_callback | below1.6x | 4.61 / 1.10 | 3.60 / 7.96 | Managed +4.6/+1.1%, native-relative +3.6/+8.0%. Callback source is unchanged after the earlier rejected pilot; keep the 1.6x loss. |
| fts-maintenance :: wal-update-commits / WAL/NORMAL | below1.6x | 2.24 / 1.77 | 1.68 / -0.22 | Managed +2.2/+1.8%; one ratio crosses 1.6x. No durability change; preserve the lost pass and neighboring write controls. |
| fts-lookup :: rare-cold | None; flag | 12.30 / 2.50 | 12.30 / 14.55 | Primary +12.3/+2.5%, follow-up -4.1/+14.0%. Short rare-first-row timings vary; no repeated >10% managed change is established. Ratio flags and original encoded-ownership cold costs remain visible. |
| fts-lookup :: contentless-deleted | None; flag | 5.06 / 10.31 | 5.06 / 10.31 | Primary +5.1/+10.3%; follow-up +1.0/+9.6%, with both native-relative observations improving. Retain the smaller primary watchpoint. |
| fts-merge :: step-1 / WAL/NORMAL | None; flag | 11.36 / -6.65 | 17.79 / 8.70 | Follow-up managed times improve both observations. Same work/geometry as step-16 in this fixture; timing order, I/O and collection history matter. No primary ratio is replaced. |
| fts-merge :: step-16 / WAL/NORMAL | None; flag | 10.85 / 27.10 | 1.10 / 95.14 | Repeated request-level +23/+25% follow-up is real in this history. Final run 6 collects 0.15-0.23 ms where baseline does not; odd/even timing groups differ by about 0.3 ms of measured I/O. This can change the seven-sample median. Independent no-forced-GC I/O diagnostic shows unchanged operation counts and lower non-I/O time. Completion remains unchanged; retain request/GC-history cost as an explicit uncommon exception, not a fixed timing. |
| fts-merge :: optimize / WAL/NORMAL | None; flag | 2.22 / -1.78 | 11.53 / 14.99 | Primary managed +2.2/-1.8%; the >10% ratio flag comes from native improvement. Follow-up +2.4/+0.0%, with both ratios improving. Separate completion diagnostics preserve their own populations. |
| fts-merge :: step-column / WAL/NORMAL | below1.2x | 1.47 / -40.56 | -0.68 / 9.71 | Primary +1.5/-40.6%; follow-up -12.8/-2.9%. Identical-final-binary control itself flags +31.6/+27.9%, and I/O diagnostics expose a run-6 collection boundary. Preserve the lost 1.2x pass. |
| fts-merge :: step-tombstones / WAL/NORMAL | below2.0x | 18.96 / -16.56 | 17.87 / -0.32 | Opposite-signed primary changes; follow-up +1.3/+8.6%. No stable >10% increase. Retain the lost 2x pass. |
| fts-merge :: default-inserts-full / WAL/FULL | None; flag | 1.87 / 6.06 | 6.74 / 6.27 | Primary +1.9/+6.1%, follow-up +3.8/+7.0%; keep this small FULL-commit watchpoint and the native-relative flag. No relaxed sync or merge policy. |
| parity-maintenance :: backup_1024_to_4096 | below2.0x | 11.00 / 1.30 | 4.77 / -5.95 | Primary +11.0/+1.3%, follow-up -11.9/+1.0%, unchanged backup source. Stable-image staging and the lost 2x pass remain. |
| parity-maintenance :: vacuum_into_4096 | None; flag | -4.84 / 3.35 | 9.70 / 6.96 | Primary managed -4.8/+3.4%; ratio-only repeated flag. Follow-up +26.4/+4.0%, no repeated >10% increase. Transfer pilot was rejected and original source restored. |
| parity-maintenance :: generated_transfer_no_index | below1.2x | -3.13 / 0.90 | 26.92 / 14.68 | Primary managed -3.1/+0.9%; faster native timing drives the >10% ratio flag. Follow-up -8.7/+23.4% while both ratios improve. Original implementation and lost 1.2x pass retained. |

77/81 historically faster-than-native controls remain below 1× in both final observations. No lost pass is silently removed.

| Separate history | Cases | Repeated >5% flags | Repeated >10% flags |
| --- | ---: | ---: | ---: |
| review (`docs/performance/performance-m18-final-macos-review-scenarios.md`) | 164 | 11 | 3 |
| identical (`docs/performance/performance-m18-final-macos-identical-scenarios.md`) | 36 | 3 | 3 |
| default (`docs/performance/performance-m18-final-macos-default-scenarios.md`) | 169 | 3 | 0 |
| common-untiered (`docs/performance/performance-m18-final-macos-common-untiered-scenarios.md`) | 28 | 0 | 0 |
| common-default (`docs/performance/performance-m18-final-macos-common-default-scenarios.md`) | 28 | 0 | 0 |
| cold-untiered (`docs/performance/performance-m18-final-macos-cold-untiered-scenarios.md`) | 126 | 2 | 0 |
| cold-default (`docs/performance/performance-m18-final-macos-cold-default-scenarios.md`) | 126 | 7 | 5 |
| lifecycle-untiered (`docs/performance/performance-m18-final-macos-lifecycle-untiered-scenarios.md`) | 40 | 1 | 0 |
| lifecycle-default (`docs/performance/performance-m18-final-macos-lifecycle-default-scenarios.md`) | 40 | 2 | 0 |

Follow-up `resume-native` and generated-small-page flags do not repeat their primary histories. Identical-engine controls themselves flag step-column, native-resume ratios and nonempty transfers. These establish substantial timing variability, not a universal waiver. Complete merging and all common-operation gates remain separate.

Original first-use observations, JIT/GC diagnostics and clean-process controls remain in the machine review (`benchmarks/results/m18-final-macos-qualification.json`). JSON5 has the same compiled method/IL count and no consistent clean-process increase. Array insertion moves a Gen0 boundary despite allocating less; default JSONB aggregation and long-JSON preparation retain their documented GC-boundary costs. Tiny preparation changes are not replaced by throughput gains. The earlier uncommon dense-position/phrase compilation cost and smaller multiple-window watchpoint also remain in the [R13 review](performance-m18-r13-regressions.md).
