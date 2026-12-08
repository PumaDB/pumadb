# M18 Ubuntu regression review

[Final report](performance-m18.md). Original counts remain **68 / 108 / 201 / 259 / 434**, with all 448 identities present.

Linux investigation threshold is repeated >30% raw or native-relative slowdown. Smaller increases are published, not declared fixed. No follow-up replaces an original threshold result.

The full matrix has no repeated >30% raw-time or ratio flag. The following table retains every lost threshold and repeated >5% flag, including smaller storage, indexed-write and FTS increases. These are not waived by improvements elsewhere.

| Identity | Lost thresholds | Managed change % | Native-ratio change % | Assessment |
| --- | --- | ---: | ---: | --- |
| m1-codecs-records :: record_numeric_row_decode_owned | below1.6x | +0.99 / -0.19 | +1.01 / +1.32 | Lost threshold pass retained. Neither raw time nor ratio increases >5% in both observations. |
| m1-codecs-values :: text_utf8_to_utf16le | below1.2x | +21.84 / +0.21 | +22.00 / +0.94 | Lost threshold pass retained. Neither raw time nor ratio increases >5% in both observations. |
| m1-codecs-values :: text_utf16be_short_to_utf8 | below1.0x | +0.35 / +2.31 | +0.10 / +2.17 | Lost threshold pass retained. Neither raw time nor ratio increases >5% in both observations. |
| m2-vfs :: canonical_path_has_moved | below1.2x | -0.43 / +8.37 | +0.20 / +12.09 | Lost threshold pass retained. Neither raw time nor ratio increases >5% in both observations. |
| m3-pager-basic :: page1_transaction_commits / NORMAL | None; flag | +6.65 / +15.34 | +32.02 / +2.84 | Smaller repeated managed increase remains a watchpoint; below the Linux 30% investigation threshold. No fix or causal claim is made. |
| m3-pager-basic :: page1_transaction_commits / FULL | below1.2x | -4.97 / -38.42 | +7.92 / +16.03 | Repeated ratio increase without a repeated >5% managed increase; native timing contributes. Keep both raw times and the flag. |
| m3-savepoints :: unchanged_savepoint_rollback / NORMAL | None; flag | +6.94 / +15.89 | +1.43 / +24.02 | Smaller repeated managed increase remains a watchpoint; below the Linux 30% investigation threshold. No fix or causal claim is made. |
| m3-pager :: growing_wal_3000_commits / FULL / native-default | None; flag | -0.13 / +19.46 | +8.98 / +12.57 | Repeated ratio increase without a repeated >5% managed increase; native timing contributes. Keep both raw times and the flag. |
| m3-pager :: batch_16_pages / FULL / conservative-psow-0 | None; flag | +5.64 / +13.29 | +0.43 / -1.60 | Smaller repeated managed increase remains a watchpoint; below the Linux 30% investigation threshold. No fix or causal claim is made. |
| m3-pager :: growing_wal_3000_commits / FULL / conservative-psow-0 | None; flag | +6.25 / +5.01 | -0.61 / -8.01 | Smaller repeated managed increase remains a watchpoint; below the Linux 30% investigation threshold. No fix or causal claim is made. |
| m4-btree :: insert_3000_single_transaction / NORMAL | None; flag | +12.15 / +6.90 | -11.34 / +1.84 | Smaller repeated managed increase remains a watchpoint; below the Linux 30% investigation threshold. No fix or causal claim is made. |
| m4-btree :: insert_3000_single_transaction / FULL | None; flag | +24.86 / +10.29 | +0.84 / +6.92 | Smaller repeated managed increase remains a watchpoint; below the Linux 30% investigation threshold. No fix or causal claim is made. |
| m4-btree :: cursor_scan_owned_native_control | None; flag | +3.96 / +26.07 | +10.61 / +37.51 | Repeated ratio increase without a repeated >5% managed increase; native timing contributes. Keep both raw times and the flag. |
| m5-prepare :: first_statement_late_unicode_tail / autocommit / preencoded_utf8 | below1.0x | +0.12 / -0.19 | +1.66 / +2.39 | Lost threshold pass retained. Neither raw time nor ratio increases >5% in both observations. |
| m7-dml :: strict_checked_generated_unique_insert / NORMAL | None; flag | +2.44 / +15.91 | +5.65 / +12.92 | Repeated ratio increase without a repeated >5% managed increase; native timing contributes. Keep both raw times and the flag. |
| m7-dml :: indexed_update_changed_rowid / NORMAL | None; flag | +6.36 / +18.06 | +4.75 / +11.04 | Smaller repeated managed increase remains a watchpoint; below the Linux 30% investigation threshold. No fix or causal claim is made. |
| m7-dml-long :: indexed_update_moving_rowids / NORMAL | below2.0x | -0.54 / +0.62 | +0.92 / +4.35 | Lost threshold pass retained. Neither raw time nor ratio increases >5% in both observations. |
| m7-maintenance :: add_nullable_column_1000_rows / NORMAL | None; flag | +0.75 / -12.75 | +5.83 / +5.86 | Repeated ratio increase without a repeated >5% managed increase; native timing contributes. Keep both raw times and the flag. |
| sql :: batched_insert / FULL | below1.2x | +21.61 / -15.66 | +24.48 / -4.71 | Lost threshold pass retained. Neither raw time nor ratio increases >5% in both observations. |
| sql :: single_insert_commits / NORMAL | None; flag | +3.67 / -15.16 | +7.42 / +8.39 | Repeated ratio increase without a repeated >5% managed increase; native timing contributes. Keep both raw times and the flag. |
| queries :: full_join / execute | None; flag | +5.35 / +8.92 | +3.54 / +5.32 | Smaller repeated managed increase remains a watchpoint; below the Linux 30% investigation threshold. No fix or causal claim is made. |
| queries :: distinct_collation / execute | below1.2x | +28.46 / -1.89 | +29.11 / -1.93 | Lost threshold pass retained. Neither raw time nor ratio increases >5% in both observations. |
| queries :: intersect / execute | None; flag | +0.44 / +2.05 | +6.05 / +5.19 | Repeated ratio increase without a repeated >5% managed increase; native timing contributes. Keep both raw times and the flag. |
| builtins :: concat / prepare | below2.0x | -4.40 / +6.35 | -3.93 / +7.05 | Lost threshold pass retained. Neither raw time nor ratio increases >5% in both observations. |
| builtins :: date_diff / prepare | below2.0x | -2.94 / +6.64 | -1.01 / +8.98 | Lost threshold pass retained. Neither raw time nor ratio increases >5% in both observations. |
| builtins :: json_patch / prepare | below2.0x | -3.40 / +3.51 | -3.78 / +4.58 | Lost threshold pass retained. Neither raw time nor ratio increases >5% in both observations. |
| api :: format_helper | None; flag | +2.10 / -1.57 | +11.32 / +5.53 | Repeated ratio increase without a repeated >5% managed increase; native timing contributes. Keep both raw times and the flag. |
| api :: custom_collation_partitions | None; flag | +4.50 / +5.00 | +14.18 / +14.63 | Repeated ratio increase without a repeated >5% managed increase; native timing contributes. Keep both raw times and the flag. |
| extensions :: fts4 / wal-update-commits / WAL/FULL / one commit per operation | None; flag | +22.72 / +8.20 | -0.68 / -3.31 | Smaller repeated managed increase remains a watchpoint; below the Linux 30% investigation threshold. No fix or causal claim is made. |
| fts-maintenance :: wal-update-commits / WAL/FULL | None; flag | -1.22 / +12.14 | +16.95 / +11.22 | Repeated ratio increase without a repeated >5% managed increase; native timing contributes. Keep both raw times and the flag. |
| fts-lookup :: absent-cold | None; flag | -5.56 / +0.81 | +5.63 / +16.22 | Repeated ratio increase without a repeated >5% managed increase; native timing contributes. Keep both raw times and the flag. |
| fts-lookup :: phrase-warm | None; flag | -0.38 / +2.17 | +6.67 / +7.31 | Repeated ratio increase without a repeated >5% managed increase; native timing contributes. Keep both raw times and the flag. |
| fts-lookup :: boolean-cold | None; flag | -21.03 / -0.61 | +7.56 / +5.90 | Repeated ratio increase without a repeated >5% managed increase; native timing contributes. Keep both raw times and the flag. |
| fts-lookup :: detail-column | None; flag | -5.91 / -1.47 | +14.07 / +6.28 | Repeated ratio increase without a repeated >5% managed increase; native timing contributes. Keep both raw times and the flag. |
| fts-lookup :: contentless-deleted | None; flag | +2.67 / +4.75 | +16.22 / +16.63 | Repeated ratio increase without a repeated >5% managed increase; native timing contributes. Keep both raw times and the flag. |
| fts-lookup :: common-rowid-segments | None; flag | -6.68 / -4.76 | +9.59 / +8.48 | Repeated ratio increase without a repeated >5% managed increase; native timing contributes. Keep both raw times and the flag. |
| fts-lookup :: common-rowid-multilevel | None; flag | +5.03 / +5.99 | +25.75 / +8.62 | Smaller repeated managed increase remains a watchpoint; below the Linux 30% investigation threshold. No fix or causal claim is made. |
| fts-merge :: step-none / WAL/NORMAL | None; flag | +3.88 / +4.34 | +6.75 / +9.69 | Repeated ratio increase without a repeated >5% managed increase; native timing contributes. Keep both raw times and the flag. |
| fts-merge :: default-inserts-full / WAL/FULL | below1.6x | -11.68 / +1.66 | -4.94 / +21.59 | Lost threshold pass retained. Neither raw time nor ratio increases >5% in both observations. |
| parity-functions :: median_expression / execute | below1.6x | +1.49 / +6.79 | -0.82 / +6.43 | Lost threshold pass retained. Neither raw time nor ratio increases >5% in both observations. |

## Separate common-operation histories

Both complete 28-case watchlists have no repeated >30% flag. Their smaller repeated >5% flags follow; they are kept separate from the original 448 population.

| Runtime | Identity | Managed change % | Native-ratio change % |
| --- | --- | ---: | ---: |
| common-default | sql :: prepared_primary_key_lookup / NORMAL | +10.45 / +34.45 | +15.47 / +35.00 |
| common-default | sql :: batched_insert / FULL | +10.53 / +40.52 | -0.14 / +59.13 |

Every original absolute time and ratio (`docs/performance/performance-m18-final-linux-full-scenarios.md`), all threshold movements (`benchmarks/results/m18-final-linux-full-ledger.json`), [WAL companion evidence](performance-m18-final-linux-wal.md), and machine review (`benchmarks/results/m18-final-linux-qualification.json`).
