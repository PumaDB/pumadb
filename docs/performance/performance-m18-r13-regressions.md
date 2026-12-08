# M18 R13: threshold losses and regression review

[Implementation and current state](performance-m18-json-search.md).

Every primary loss and repeated >5% elapsed-time or native-ratio flag is retained below.
The machine assessment (`benchmarks/results/m18-r13-qualification.json`) includes all
81 protected identities, full samples, separate supplemental flags and first-use observations.
It never changes the primary counts: **85 / 175 / 260 / 343 / 442** below **1 / 1.2 / 1.6 / 2 / 5×**.

| Identity | Lost thresholds | Managed change % | Ratio change % | Assessment |
| --- | --- | ---: | ---: | --- |
| m1-codecs-values :: text_utf16le_short_to_utf8 | <1.0x | 1.02 / -0.14 | 14.72 / 8.71 | Managed +1.0/−0.1%; the repeated ratio increase comes from faster native timing. Conversion source is unchanged. The 1× loss remains. |
| m1-codecs-values :: text_utf16be_to_utf8 | <1.2x | 1.50 / 1.99 | 3.37 / 3.25 | Managed +1.5/+2.0%; a small crossing of 1.2× with unchanged conversion source. No restored pass claimed. |
| m1-codecs-values :: text_utf16be_short_to_utf8 | <1.0x | -2.43 / -0.83 | 5.83 / 2.52 | Managed improves in both observations; native timing moves one ratio above 1×. This historical protected identity remains in the ledger. |
| m1-codecs-values :: decimal_whitespace_utf8 | <1.2x | -3.87 / 7.87 | -2.10 / 7.44 | Opposite-signed managed changes, unchanged numeric-conversion source. Preserve the 1.2× loss. |
| m2-vfs :: already_held_shared_lock | <2.0x | 0.16 / -0.04 | 0.35 / 0.69 | Managed +0.2/−0.0%; borderline 2× crossing. Lock code and ownership contract are unchanged. |
| m2-vfs :: database_already_held_shared_lock | <2.0x | -12.48 / 14.09 | -12.96 / 14.06 | Opposite-signed changes with unchanged lock code. Retain both samples and the loss; no lock performance gain is claimed. |
| m3-pager :: batch_16_pages / FULL / conservative-psow-0 | <1.0x | -0.31 / 2.34 | 0.58 / 6.56 | Managed −0.3/+2.3%; both ratios are just above 1×. No pager, sync or padding change; retain the protected loss. |
| m3-pager :: growing_wal_3000_commits / FULL / conservative-psow-0 | <1.2x, <1.6x, <2.0x | 2.59 / 281.16 | -51.58 / 274.73 | One-process FULL-I/O outlier (+281% managed), with +2.6% in the other process. Native and managed FULL histories are variable; pager/VFS sources and durability are unchanged. All three lost thresholds remain. |
| m5-prepare :: table_query_24_indexes / held_read / string | <1.2x | 0.65 / 7.95 | 0.59 / 8.65 | One-process +8.0%, other +0.7%; preparation source is unchanged in this batch. Retain the lost 1.2× pass. |
| m6-execution :: prepared_narrow_scan_unordered | <1.2x | -5.65 / 30.82 | -12.07 / 22.78 | One-process +30.8%, other −5.7%; scan source unchanged. Separate common scan has −1.1/+7.7%, not a repeated increase; no restored pass claimed. |
| m7-dml :: strict_checked_generated_unique_insert / NORMAL | <1.2x | -4.28 / 4.52 | -0.10 / 7.85 | Opposite-signed changes with unchanged DML implementation. The 1.2× loss remains. |
| m7-dml :: foreign_key_parent_lookup_insert / NORMAL | <1.0x | -2.61 / 2.89 | -1.97 / 4.95 | Managed −2.6/+2.9%; one ratio reaches 1.003×. Foreign-key implementation is unchanged; retain this protected identity and its loss. |
| m7-dml :: indexed_update_moving_rowids / NORMAL | <1.2x | 6.48 / -0.48 | 3.67 / 0.64 | Managed +6.5/−0.5%, not repeated. Indexed common-write controls remain separate and show no repeated >5% flag. |
| queries :: scan / prepare | <1.6x | 13.71 / 0.97 | 10.34 / 1.89 | Managed +13.7/+1.0%, not repeated; preparation source unchanged. The 1.6× loss is retained. |
| queries :: sort_top100 / execute | <2.0x | 6.01 / 0.18 | 8.00 / 1.32 | Managed +6.0/+0.2%; separate common top-100 control has no repeated >5% flag. Preserve the 2× loss. |
| builtins :: date_format / prepare | <1.6x | 1.50 / -9.20 | 0.52 / 4.43 | Managed +1.5/−9.2%; native movement causes the crossing. No date/preparation implementation change. |
| api :: format_helper | <1.6x | 0.70 / 2.30 | 4.61 / 3.77 | Managed +0.7/+2.3%; small native-relative crossing with unchanged helper code. The lost pass remains. |
| api :: scalar_callback_scan | <1.6x | -0.43 / -0.79 | 4.15 / -0.55 | Managed improves in both primary observations. The register-borrowing pilot was withdrawn; original callback code remains. Native timing causes the crossing. |
| api :: multiple_window_callbacks | None; repeated flag | 5.98 / 13.55 | 6.48 / 11.79 | Repeated +6.0/+13.5%; complete-family follow-up +8.2/+6.9%. Allocation and callback/window sources are unchanged after the pilot rollback. Retain this smaller non-common timing watchpoint; it is not declared fixed or attributed to a proven JIT cause. |
| extensions :: rtree / insert / memory / one batch transaction | <2.0x | 1.54 / 15.17 | 0.22 / 20.46 | One-process +15.2%, other +1.5%. The retained change is ordinary read traversal; insertion/split policy is unchanged. Preserve the 2× loss and surrounding extension controls. |
| extensions :: fts4 / update-changing / memory / one batch transaction | <1.0x | 3.93 / -0.54 | 3.79 / 3.48 | Managed +3.9/−0.5%, crossing 1× in one observation. Keep the protected identity; common/default and identical controls separately expose timing-state variation. |
| extensions :: fts5 / wal-update-commits / WAL/FULL / one commit per operation | <1.6x | 8.14 / -6.59 | 8.09 / 0.72 | Managed +8.1/−6.6%; FULL durability unchanged. Retain the 1.6× loss and the native samples. |
| fts-lookup :: rare-small | None; repeated flag | 5.92 / 53.53 | 5.92 / 26.44 | Short first-row primary flag. Complete 49-case follow-up and identical-R13 histories are retained below; do not replace the primary timing with a favorable rerun. |
| fts-lookup :: detail-column | None; repeated flag | -0.48 / 9.04 | 5.74 / 15.86 | Managed −0.5/+9.0%; repeated ratio increase includes native timing movement. Full lookup and identical controls remain separate. |
| fts-lookup :: common-limit-segments | <1.6x | 9.88 / 0.75 | 7.38 / 5.33 | Managed +9.9/+0.8%; repeated native-relative +7.4/+5.3% loses 1.6×. Keep the short-operation follow-up and identical controls without restoring the pass. |
| fts-merge :: step-16 / WAL/NORMAL | <1.6x | -16.87 / -22.23 | 169.84 / 27.66 | Managed improves 16.9/22.2%; ratio worsens because native execution becomes much faster. Merge source is unchanged. This is a real native-relative lost pass, not a managed CPU regression. |
| fts-merge :: step-tombstones / WAL/NORMAL | None; repeated flag | 5.36 / 6.93 | -3.69 / 6.48 | Managed +5.4/+6.9%; no merge-source change. Complete-family follow-up does not repeat a >5% flag. Both primary samples remain. |
| parity-functions :: median_index_range / execute | <2.0x | 3.97 / -0.82 | 7.10 / 0.54 | Managed +4.0/−0.8%; native timing crosses 2× in one observation. Median/index-range source is unchanged. |
| parity-maintenance :: backup_same_4096 | <1.2x | 6.99 / 4.62 | -1.79 / 20.25 | Managed +7.0/+4.6%, native-relative −1.8/+20.2%. No backup-source change; retain the lost pass and complete maintenance follow-up. |
| parity-maintenance :: vacuum_into_4096 | <2.0x | 3.70 / 59.19 | -4.45 / 21.71 | One-process +59.2% managed, other +3.7%; follow-up +6.2/−13.6%. Maintenance source unchanged; the lost pass and native-relative follow-up flag remain. |
| parity-maintenance :: generated_stored_transfer | <1.2x | 2.94 / 9.88 | 0.66 / 23.67 | Managed +2.9/+9.9%, not repeated >5%; source unchanged. Complete-family follow-up has no repeated >5% flag for this identity. |
| parity-maintenance :: generated_transfer_resident | None; repeated flag | -18.46 / 9.56 | 15.97 / 10.97 | Managed −18.5/+9.6%, follow-up −7.7/+2.6%; repeated ratio increases come from native movement. Transfer source unchanged; retain both histories. |
| parity-maintenance :: generated_transfer_narrow | None; repeated flag | 5.21 / 7.95 | -4.78 / 11.06 | Managed +5.2/+7.9%; unchanged transfer code. Complete-family follow-up does not repeat a >5% flag for this identity. |

**76/81 historical faster-than-native identities** remain below 1× in both primary observations.
The other five are short opposite-endian conversion, two FULL pager controls,
foreign-key insert and FTS4 changed update. Their rows and raw samples remain protected;
the native-default growing-WAL case was already above 1× in the fresh matched baseline.

## Separate follow-up populations

These flags are observations, not automatic waivers. Identical-engine rows explicitly
compare R13 with itself. No follow-up restores a lost primary threshold pass.

| History | Cases | Repeated >5% flags | Repeated >10% flags |
| --- | ---: | ---: | ---: |
| common-untiered (`docs/performance/performance-m18-r13-common-untiered-scenarios.md`) | 28 | 1 | 1 |
| common-default (`docs/performance/performance-m18-r13-common-default-scenarios.md`) | 28 | 1 | 1 |
| default (`docs/performance/performance-m18-r13-default-scenarios.md`) | 228 | 10 | 3 |
| common-review-untiered (`docs/performance/performance-m18-r13-common-review-untiered-scenarios.md`) | 2 | 0 | 0 |
| common-identical-untiered (`docs/performance/performance-m18-r13-common-identical-untiered-scenarios.md`) | 2 | 0 | 0 |
| common-review-default (`docs/performance/performance-m18-r13-common-review-default-scenarios.md`) | 7 | 0 | 0 |
| common-identical-default (`docs/performance/performance-m18-r13-common-identical-default-scenarios.md`) | 7 | 2 | 2 |
| review (`docs/performance/performance-m18-r13-review-scenarios.md`) | 86 | 9 | 1 |
| default-review (`docs/performance/performance-m18-r13-default-review-scenarios.md`) | 39 | 3 | 1 |
| default-identical (`docs/performance/performance-m18-r13-default-identical-scenarios.md`) | 39 | 3 | 0 |
| lookup-identical (`docs/performance/performance-m18-r13-lookup-identical-scenarios.md`) | 49 | 1 | 1 |
| cold-untiered (`docs/performance/performance-m18-r13-cold-untiered-scenarios.md`) | 126 | 1 | 1 |
| cold-default (`docs/performance/performance-m18-r13-cold-default-scenarios.md`) | 126 | 4 | 3 |
| lifecycle-untiered (`docs/performance/performance-m18-r13-lifecycle-untiered-scenarios.md`) | 40 | 0 | 0 |
| lifecycle-default (`docs/performance/performance-m18-r13-lifecycle-default-scenarios.md`) | 40 | 0 | 0 |
| lifecycle-repeat-untiered (`docs/performance/performance-m18-r13-lifecycle-repeat-untiered-scenarios.md`) | 40 | 3 | 0 |
| lifecycle-repeat-default (`docs/performance/performance-m18-r13-lifecycle-repeat-default-scenarios.md`) | 40 | 2 | 0 |
| lifecycle-identical-untiered (`docs/performance/performance-m18-r13-lifecycle-identical-untiered-scenarios.md`) | 40 | 0 | 0 |
| lifecycle-identical-default (`docs/performance/performance-m18-r13-lifecycle-identical-default-scenarios.md`) | 40 | 12 | 10 |

The separate 52 identical-native-image controls (`docs/performance/performance-m18-r13-images.md`)
have no repeated >5% managed-time flag. Four native-ratio flags remain:
`or_cold_limit`, `phrase_offset`, `fts4_lookup_al*` and `fts5_large_update`.
The first two exceed 10% in both ratios, while managed changes are +7.8/−9.2%
and −0.05/−0.97%. Faster native samples drive these flags; no primary pass is restored.

## First-use and admission flags

The original 63-workload cold histories, all 20 extension workloads and their repeats
are retained in the machine assessment. The following table shows repeated >5%
**managed-time** flags from the primary 20-workload history. Ratio-only flags remain
in the assessment as well. Preparation and first complete execution are separate;
later admission is charged to the consumer setup that requests it.

| Runtime | Workload | Phase | C6 ms | R13 ms | Managed change % |
| --- | --- | --- | ---: | ---: | ---: |
| untiered | json_long_edits | firstPrepare | 0.0186 / 0.0214 | 0.2697 / 0.2282 | 1350.0 / 966.4 |
| untiered | fts4_prefix_phrase | cold | 4.1274 / 4.1036 | 4.6095 / 4.3935 | 11.7 / 7.1 |
| untiered | fts5_later_aux | admission | 0.2487 / 0.2726 | 0.2660 / 0.3213 | 7.0 / 17.9 |
| untiered | fts5_dense_complete | cold | 1.1500 / 1.3255 | 1.4447 / 1.6412 | 25.6 / 23.8 |
| default | json_long_edits | cold | 2.6983 / 2.8353 | 3.0265 / 3.0289 | 12.2 / 6.8 |
| default | fts5_reverse | firstPrepare | 0.1313 / 0.2157 | 0.1517 / 0.2334 | 15.5 / 8.2 |
| default | fts5_later_rank | firstPrepare | 0.9136 / 0.7944 | 0.9657 / 0.8795 | 5.7 / 10.7 |
| default | fts5_dense_complete | firstPrepare | 0.1186 / 0.1101 | 0.1267 / 0.1270 | 6.8 / 15.3 |
| default | fts5_later_dense_aux | firstPrepare | 0.0878 / 0.0667 | 0.1006 / 0.0770 | 14.6 / 15.4 |

Interpretation, isolated controls, JIT attribution and remaining limits are in the
[completion report](performance-m18-json-search.md#regression-and-first-use-review).
