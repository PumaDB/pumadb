# M21.4–M21.5 regression and threshold review

Every original flag and lost pass remains in the primary 448-case result. Follow-ups explain variability; they do not replace counts. See the verified receipt (`benchmarks/results/m21-execution-json-qualification.json`) for raw times, ratios, all later flags, cold controls and test hashes.

| Original repeated flag | Primary managed-time change | Original-order repeat | Disposition |
| --- | --- | --- | --- |
| m1-codecs-representative / exact_span_page_edge_encode_decode | +6.2% / +6.1% | +0.1% / +1.8% | Original-family repeated flag did not reproduce in the unchanged-workload repeat. |
| m3-pager / growing_wal_3000_commits / FULL / native-default | +1.6% / -0.9% | -28.1% / -1.3% | Original-family repeated flag did not reproduce in the unchanged-workload repeat. |
| m4-btree / insert_3000_single_transaction / NORMAL | +5.0% / +16.6% | +7.0% / -5.5% | Original-family repeated flag did not reproduce in the unchanged-workload repeat. |
| m6-execution / sparse_parameter_name_and_index | +13.6% / +7.4% | -2.1% / -0.1% | Original-family repeated flag did not reproduce in the unchanged-workload repeat. |
| builtins / json_tree / prepare | +7.2% / +5.2% | +1.5% / +0.8% | Original-family repeated flag did not reproduce in the unchanged-workload repeat. |
| api / client_data | +7.0% / +3.7% | -0.9% / +4.9% | Original-family repeated flag did not reproduce in the unchanged-workload repeat. |
| fts-lookup / rare-small | +6.1% / +47.9% | -25.1% / +22.6% | Original-family repeated flag did not reproduce in the unchanged-workload repeat. |
| fts-lookup / rare-cold | +31.6% / +14.2% | -19.5% / +3.2% | Retained family-history/denominator flag; isolated unchanged-workload follow-up has no repeated flag. No primary count is replaced. |
| fts-lookup / common-desc-deleted | +8.4% / +10.3% | +0.5% / -9.8% | Original-family repeated flag did not reproduce in the unchanged-workload repeat. |
| fts-merge / step-none / WAL/NORMAL | +9.8% / +2.2% | +5.7% / -5.1% | Original-family repeated flag did not reproduce in the unchanged-workload repeat. |
| parity-maintenance / backup_same_4096 | +18.3% / +18.7% | +10.0% / -0.8% | Retained family-history/denominator flag; isolated unchanged-workload follow-up has no repeated flag. No primary count is replaced. |
| parity-maintenance / backup_1024_to_4096 | +1.0% / +2.6% | -22.0% / +4.1% | Original-family repeated flag did not reproduce in the unchanged-workload repeat. |
| parity-maintenance / generated_transfer_no_index | +12.5% / +10.1% | +11.3% / +12.8% | Retained family-history/denominator flag; isolated unchanged-workload follow-up has no repeated flag. No primary count is replaced. |

| Lost threshold | Identity | Primary before → after (two ratios) |
| --- | --- | --- |
| <1× | m1-codecs-checksums / wal_checksum_40_big_endian | 0.9892× / 0.9985× → 1.0230× / 0.9924× |
| <1× | m3-pager / batch_16_pages / NORMAL / native-default | 0.9755× / 0.9871× → 1.0036× / 0.9886× |
| <1× | m4-btree / insert_3000_single_transaction / NORMAL | 0.9434× / 0.9166× → 1.0294× / 1.1513× |
| <1× | builtins / core_numeric / execute | 0.9711× / 0.9864× → 0.9780× / 1.0243× |
| <1× | parity-maintenance / generated_transfer_no_index | 0.9302× / 0.8908× → 1.2616× / 1.1602× |
| <1.2× | m1-codecs-records / record_wide_alternating_nulls_encode_owned | 1.1271× / 1.0704× → 1.1210× / 1.3287× |
| <1.2× | m1-codecs-values / text_utf16be_to_utf8 | 1.1842× / 1.1812× → 1.2216× / 1.2041× |
| <1.2× | m5-prepare / first_statement_late_unicode_tail / held_read / preencoded_utf8 | 1.1881× / 1.1816× → 1.2086× / 1.1518× |
| <1.2× | parity-maintenance / generated_transfer_no_index | 0.9302× / 0.8908× → 1.2616× / 1.1602× |
| <1.2× | parity-maintenance / generated_transfer_small_pages | 1.1985× / 1.1760× → 1.1936× / 1.2661× |
| <1.6× | queries / scan / prepare | 1.5447× / 1.5527× → 1.6087× / 1.5904× |
| <1.6× | fts-merge / step-tombstones / WAL/NORMAL | 1.5442× / 1.5553× → 1.6415× / 1.4426× |
| <2× | builtins / format_integer / prepare | 1.9976× / 1.9983× → 2.0379× / 2.0508× |

| Gained threshold | Identity | Primary before → after (two ratios) |
| --- | --- | --- |
| <1× | m1-codecs-values / text_utf16le_short_to_utf8 | 1.0058× / 0.9790× → 0.9935× / 0.9940× |
| <1× | m1-codecs-values / declared_affinity_text | 0.7334× / 1.0002× → 0.9501× / 0.9166× |
| <1× | m4-btree / insert_3000_single_transaction / FULL | 0.9871× / 1.0033× → 0.9368× / 0.9795× |
| <1× | m7-dml / indexed_update_interior_pages / NORMAL | 1.0326× / 0.9997× → 0.9993× / 0.9789× |
| <1× | extensions / fts4 / wal-update-batch / WAL/NORMAL / one batch transaction | 1.0184× / 1.0354× → 0.9904× / 0.9934× |
| <1.2× | m1-codecs-records / record_wide_numeric_encode_owned | 1.2056× / 1.1838× → 1.1939× / 1.1914× |
| <1.2× | m1-codecs-values / decimal_whitespace_utf8 | 1.1904× / 1.2524× → 1.1831× / 1.1802× |
| <1.2× | m5-prepare / aliased_expression / held_read / string | 1.2369× / 1.1494× → 1.1061× / 1.0767× |
| <1.2× | m5-prepare / aliased_expression / held_read / preencoded_utf8 | 1.2630× / 1.1167× → 1.1696× / 1.1774× |
| <1.2× | m5-prepare / first_statement_long_tail / held_read / preencoded_utf8 | 1.2039× / 1.2074× → 1.1979× / 1.1616× |
| <1.2× | m6-execution / prepared_expression_autocommit | 1.1655× / 1.2024× → 1.1852× / 1.1821× |
| <1.2× | m7-dml / indexed_update_moving_rowids / NORMAL | 1.1838× / 1.2003× → 1.1547× / 1.1619× |
| <1.2× | m7-maintenance / create_index_with_two_existing_indexes / NORMAL | 1.0641× / 1.2104× → 1.1711× / 1.1729× |
| <1.2× | sql / batched_insert / FULL | 1.2232× / 1.2012× → 1.1924× / 1.1769× |
| <1.2× | builtins / json5 / execute | 1.2772× / 1.2736× → 1.1909× / 1.1995× |
| <1.2× | extensions / fts4 / update / memory / one batch transaction | 1.2140× / 1.2058× → 1.1793× / 1.1961× |
| <1.2× | extensions / fts5 / update-changing / memory / one batch transaction | 1.2036× / 1.1559× → 1.1418× / 1.1263× |
| <1.2× | extensions / fts5 / wal-update-batch / WAL/NORMAL / one batch transaction | 1.2548× / 1.1313× → 1.1616× / 1.1286× |
| <1.2× | parity-maintenance / generated_stored_transfer | 1.2278× / 1.1671× → 1.1037× / 0.9889× |
| <1.6× | m1-codecs-representative / mixed_1_9_byte_decode | 1.3473× / 1.6165× → 1.3890× / 1.5619× |
| <1.6× | m4-btree / cursor_scan_copy_payload | 1.7221× / 1.5649× → 1.5732× / 1.4778× |
| <1.6× | extensions / fts5 / rank-top10 / memory / one batch transaction | 1.6398× / 1.6472× → 1.4862× / 1.4867× |
| <1.6× | fts-lookup / cached-desc-scan | 1.6212× / 1.6381× → 1.4848× / 1.4937× |
| <1.6× | parity-functions / median_sliding_32 / prepare | 1.6651× / 1.4490× → 1.5223× / 1.4538× |
| <2× | queries / sort_top100 / execute | 1.9920× / 2.0484× → 1.8808× / 1.8076× |
| <2× | queries / partial_index / execute | 2.0089× / 1.9944× → 1.8575× / 1.8374× |
| <2× | queries / correlated_subquery / execute | 1.9888× / 2.0387× → 1.9374× / 1.9117× |
| <2× | extensions / rtree / point / memory / one batch transaction | 1.9615× / 2.0416× → 1.9090× / 1.9137× |
| <2× | extensions / fts4 / prefix-indexed / memory / one batch transaction | 1.9229× / 2.0110× → 1.8314× / 1.8027× |
| <2× | fts-lookup / common-rowid-multilevel | 1.8625× / 2.0768× → 1.7366× / 1.6780× |
| <2× | parity-functions / median_expression / execute | 2.0036× / 1.9338× → 1.9561× / 1.8738× |
| <2× | parity-functions / median_index_range / execute | 1.8470× / 2.0055× → 1.9253× / 1.9643× |

The later codec flags are retained in the receipt. Their primitive paths execute no modified row/JSON code; their Core/Values/Storage sources are byte-identical. Several flags move to different identities on confirmation. No codec gain or loss is attributed to this implementation. Default window/FTS and long JSON histories, including same-binary outliers, are discussed in the [implementation report](performance-m21-execution-json.md).
