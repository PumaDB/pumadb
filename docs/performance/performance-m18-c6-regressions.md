# M18 C6: threshold losses and regression review

[Implementation and complete results](performance-m18-preparation-execution.md).

This review retains every lost pass and every repeated >5% flag from the primary 448.
The machine-readable assessment (`benchmarks/results/m18-c6-qualification.json`)
also retains all 81 protected identities, supplemental flags and cold observations.
It never changes the primary counts: **81 / 179 / 259 / 349 / 441** below **1 / 1.2 / 1.6 / 2 / 5×**.

| Identity | Lost thresholds | Managed time change, % | Ratio change, % | Assessment |
| --- | --- | --- | --- | --- |
| m1-codecs-records :: record_wide_mixed_numeric_encode_owned | <1.0x | 1.88 / 5.18 | 1.73 / 5.41 | Crosses 1x in one observation; raw +1.9/+5.2%. Codec sources unchanged. Retain the loss and the earlier identical-engine codec variability control. |
| m1-codecs-values :: text_utf16be_ascii_to_utf8 | <1.0x | 0.43 / 29.59 | -0.04 / 29.14 | One-process +29.6% outlier; the other changes +0.4%. Unchanged conversion source; the lost pass remains counted. |
| m1-codecs-values :: decimal_exponent_utf8 | <1.2x | 9.95 / -0.50 | 9.78 / 4.02 | One-process increase; the second managed observation improves 0.5%. Unchanged numeric-conversion source; no claimed improvement or restored pass. |
| m1-codecs-comparisons :: mixed_storage_class_compare | None; repeated flag | -0.02 / 0.22 | 9.58 / 7.90 | Managed -0.02/+0.22%; repeated ratio increase comes from native timing. Comparison code unchanged. |
| m4-btree :: rowid_random_seek_owned_native_control | <1.0x | 0.84 / 1.28 | 2.55 / 2.33 | Borderline 1x crossing with +0.8/+1.3% managed time. No storage-source change. Owned-control work and allocation retained. |
| m5-prepare :: named_projection_16 / held_read / preencoded_utf8 | <1.2x | -0.83 / 1.35 | -0.15 / 4.26 | One ratio crosses 1.2x by 0.0045; managed -0.8/+1.3%. Bounded scope metadata adds bytes, recorded rather than hidden. |
| m5-prepare :: named_projection_16 / autocommit / preencoded_utf8 | <1.2x | 0.46 / 3.32 | -0.66 / 4.57 | One ratio crosses 1.2x by 0.0078; managed +0.5/+3.3%. No repeated >5% flag; no claimed restored pass. |
| m7-dml :: indexed_update_interior_all_values_changed / NORMAL | <1.2x | 1.81 / 0.48 | 1.72 / 2.29 | Raw +1.8/+0.5%; corresponding long indexed-write watchlist control +0.4/-0.6%. Both populations retain their original fixture sizes. |
| m7-dml-long :: update_with_unaffected_index / NORMAL | <1.2x | 3.03 / 4.80 | 0.43 / 1.92 | Raw +3.0/+4.8%; exact common-watchlist workload -1.2/-0.7%. No repeated worsening in the independent common control. |
| sql :: batched_insert / NORMAL | <1.2x | 0.05 / 2.53 | 6.61 / 6.81 | Raw +0.1/+2.5%, ratio +6.6/+6.8%; native-time change contributes. Common control +2.5/-3.5%. WAL and commit policy unchanged. |
| queries :: sort_top100 / execute | <2.0x | -1.97 / 4.03 | -0.96 / 4.75 | Raw -2.0/+4.0%; common control -1.7/-1.3%. Threshold crossing remains a loss in the primary population. |
| builtins :: json_operators / prepare | <1.6x | -1.00 / -3.95 | 1.62 / -2.77 | Managed time improves in both observations (-1.0/-4.0%); native timing moves one ratio above 1.6x. |
| builtins :: json_validate / execute | <1.6x | 2.29 / 2.68 | 2.39 / -1.50 | Raw +2.3/+2.7%, with one 1.6x crossing. Original-policy lifecycle follow-up +1.1/+2.6%. No JSON validation implementation change; retain the small positive changes and the lost pass. |
| api :: scalar_callback | <1.6x | -0.16 / -1.19 | 3.46 / -3.41 | Managed time improves in both primary observations; native timing causes the lost pass. Complete API follow-up +3.6/+1.5% managed time. |
| api :: column_metadata | None; repeated flag | 4.05 / 2.39 | 6.51 / 5.15 | Protected API path: primary raw +4.1/+2.4%; complete-family follow-up +0.0/+3.6%. Both remain below 1x; no repeated >5% managed-time increase. |
| api :: client_data | <1.6x | 4.45 / 0.97 | 21.86 / -2.87 | Complete API follow-up +3.4/-0.8%; native timing moves considerably more. Public callback/client-data code unchanged. |
| extensions :: rtree / wal-update-batch / WAL/NORMAL / one batch transaction | <1.6x | 1.11 / 1.29 | -1.84 / 6.71 | Original-policy follow-up -0.7/+3.6%. Default-runtime variability is separately retained and reproduced by identical binaries. |
| fts-lookup :: phrase-cold | None; repeated flag | 6.73 / 9.47 | -3.27 / 9.47 | Primary +6.7/+9.5%; follow-up +1.3/-6.5%. Identical C6 original-policy control +22.5/+8.1%. No stable additional work identified. |
| fts-lookup :: common-limit-segments | <1.6x | 8.33 / 22.84 | 3.52 / 20.11 | Primary +8.3/+22.8%, follow-up +92.0/-2.5%; identical C6 original-policy control -10.9/+16.2%. Short cold queries remain timing-sensitive; no result/cursor work removed and primary loss retained. |
| fts-lookup :: common-desc-column | None; repeated flag | 6.75 / 9.13 | 6.75 / 5.72 | Primary +6.8/+9.1%; follow-up -4.3/-2.6%; identical original-policy control -11.1/-0.5%. Default-runtime history remains separate. |
| fts-merge :: default-inserts-full / WAL/FULL | None; repeated flag | 8.77 / 4.63 | 8.07 / 6.41 | Managed +8.8/+4.6%, ratio +8.1/+6.4%; no merge or synchronization implementation change. FULL native-time variation and all samples retained; no repeated >10% flag. |
| parity-functions :: median_unsorted / execute | <1.2x | 1.82 / 0.16 | 3.61 / 1.77 | Primary +1.8/+0.2%; complete-family follow-up -0.5/+0.7%. Fast median algorithm unchanged. |
| parity-maintenance :: generated_stored_transfer | <1.2x | 7.79 / -3.62 | -6.35 / 21.95 | Opposite-signed primary observations; complete-family follow-up -7.7/+1.1%. No transfer implementation change. |

Of the 81 protected historical <1× identities, 78 remain below 1× in both primary observations.
The three remaining identities are short opposite-endian UTF-16 conversion (already above 1× in the fresh anchor),
ASCII opposite-endian conversion (one-process outlier), and the owned rowid-seek control (+0.8/+1.3% raw).
All 81 remain protected; the 28 common-operation control has no repeated >5% raw or ratio flag.

Complete-family follow-ups and identical-binary controls remain separate:

- common-untiered (`docs/performance/performance-m18-c6-common-untiered-scenarios.md`): 28 cases, 0 repeated >5% flags retained.
- common-default (`docs/performance/performance-m18-c6-common-default-scenarios.md`): 28 cases, 1 repeated >5% flags retained.
- default (`docs/performance/performance-m18-c6-default-scenarios.md`): 295 cases, 8 repeated >5% flags retained.
- review-untiered (`docs/performance/performance-m18-c6-review-untiered-scenarios.md`): 148 cases, 7 repeated >5% flags retained.
- review-default (`docs/performance/performance-m18-c6-review-default-scenarios.md`): 88 cases, 6 repeated >5% flags retained.
- fts-identical-default (`docs/performance/performance-m18-c6-fts-identical-default-scenarios.md`): 4 cases, 1 repeated >5% flags retained.
- extensions-identical-default (`docs/performance/performance-m18-c6-extensions-identical-default-scenarios.md`): 88 cases, 6 repeated >5% flags retained.
- lookup-identical-untiered (`docs/performance/performance-m18-c6-lookup-identical-untiered-scenarios.md`): 49 cases, 4 repeated >5% flags retained.
- lifecycle-untiered (`docs/performance/performance-m18-c6-lifecycle-untiered-scenarios.md`): 126 cases, 0 repeated >5% flags retained.
- lifecycle-default (`docs/performance/performance-m18-c6-lifecycle-default-scenarios.md`): 126 cases, 2 repeated >5% flags retained.
- lifecycle-repeat-untiered (`docs/performance/performance-m18-c6-lifecycle-repeat-untiered-scenarios.md`): 126 cases, 2 repeated >5% flags retained.
- lifecycle-repeat-default (`docs/performance/performance-m18-c6-lifecycle-repeat-default-scenarios.md`): 126 cases, 17 repeated >5% flags retained.
- lifecycle-identical-default (`docs/performance/performance-m18-c6-lifecycle-identical-default-scenarios.md`): 126 cases, 2 repeated >5% flags retained.
- virtual-lifecycle-untiered (`docs/performance/performance-m18-c6-virtual-lifecycle-untiered-scenarios.md`): 24 cases, 0 repeated >5% flags retained.
- virtual-lifecycle-default (`docs/performance/performance-m18-c6-virtual-lifecycle-default-scenarios.md`): 24 cases, 0 repeated >5% flags retained.

The original-policy follow-up newly flags FTS `detail-column` (+12.7/+14.4%);
the identical C6 original-policy control itself changes +11.2/+10.0% on the same 40–47 µs operation.
Different-page backup ratios rise +14.6/+11.6% while managed time rises +4.3/+5.7%; the backup code is unchanged.
FULL write and maintenance ratio flags retain their native timing and durability contracts.

Default-runtime RTREE delete and batch-update flags reproduce as opposite timing states in identical binaries.
The identical FTS common control shows +62.8/+122.8% update changes; identical full-family FTS controls
also flag cold and warm phrases. These are observed runtime-history effects, not evidence of a particular JIT event.
Cold JSONB aggregation has unchanged execution allocation but a different GC boundary; the isolated
natural-GC control changes first execution −3.3/+0.2%. See the main report for absolute times and limitations.
