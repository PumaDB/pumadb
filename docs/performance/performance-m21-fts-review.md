# M21.6–M21.8 regression and threshold review

The original 448-case results are retained unchanged. Follow-ups diagnose flags; they do not restore lost threshold passes. See the verified receipt (`benchmarks/results/m21-fts-qualification.json`) for all raw hashes, later flags, controls and tests.

| Original repeated flag | Managed-time change | Follow-up |
| --- | ---: | --- |
| m1-codecs-representative / mixed_1_9_byte_decode | +20.2% / +7.1% | Unchanged primitive source and no FTS calls. Preserve the original, confirmation and identical-binary results; no codec speedup is attributed to this change. |
| m1-codecs-representative / packed_record_header_decode | +11.0% / +17.7% | Unchanged primitive source and no FTS calls. Preserve the original, confirmation and identical-binary results; no codec speedup is attributed to this change. |
| m1-codecs-representative / exact_span_page_edge_encode | -0.4% / -0.3% | Unchanged primitive source and no FTS calls. Preserve the original, confirmation and identical-binary results; no codec speedup is attributed to this change. |
| m1-codecs-records / record_wide_constants_encode_owned | +21.9% / +21.6% | Unchanged primitive source and no FTS calls. Preserve the original, confirmation and identical-binary results; no codec speedup is attributed to this change. |
| m1-codecs-values / declared_affinity | -4.7% / -1.5% | Unchanged primitive source and no FTS calls. Preserve the original, confirmation and identical-binary results; no codec speedup is attributed to this change. |
| m1-codecs-values / declared_affinity_numeric | +10.5% / +7.1% | Unchanged primitive source and no FTS calls. Preserve the original, confirmation and identical-binary results; no codec speedup is attributed to this change. |
| sql / single_insert_commits / FULL | -1.6% / -4.6% | The repeated primary flag did not reproduce in the complete original-family repeat. |
| api / client_data | -5.6% / +19.4% | The repeated primary flag did not reproduce in the complete original-family repeat. |
| extensions / fts5 / wal-update-commits / WAL/FULL / one commit per operation | +13.3% / +8.5% | The repeated primary flag did not reproduce in the complete original-family repeat. |
| fts-lookup / rare-cold | +20.4% / +8.6% | Original workload follow-up has no repeated flag; keep the primary result and intermediate flags. |
| fts-lookup / absent-cold | +21.0% / +16.4% | Original workload follow-up has no repeated flag; keep the primary result and intermediate flags. |
| fts-lookup / common-limit | +7.1% / +12.9% | Original workload follow-up has no repeated flag; keep the primary result and intermediate flags. |
| fts-lookup / detail-column | +0.5% / +2.9% | Original workload follow-up has no repeated flag; keep the primary result and intermediate flags. |
| fts-lookup / common-limit-column | +7.3% / +19.7% | Original workload follow-up has no repeated flag; keep the primary result and intermediate flags. |
| fts-lookup / common-limit-desc | +8.5% / +7.3% | Original workload follow-up has no repeated flag; keep the primary result and intermediate flags. |
| fts-lookup / common-desc-no-index | +11.6% / +8.2% | Original workload follow-up has no repeated flag; keep the primary result and intermediate flags. |
| fts-merge / step-column / WAL/NORMAL | +8.1% / -48.0% | The repeated primary flag did not reproduce in the complete original-family repeat. |
| fts-merge / resume-native / WAL/NORMAL | +42.1% / +8.8% | The repeated primary flag did not reproduce in the complete original-family repeat. |
| parity-maintenance / backup_1024_to_4096 | -0.9% / -0.6% | The repeated primary flag did not reproduce in the complete original-family repeat. |
| parity-maintenance / generated_stored_transfer | +3.4% / +11.6% | The repeated primary flag did not reproduce in the complete original-family repeat. |

## Lost primary threshold passes

| Threshold | Identity | Before → after (two ratios) |
| --- | --- | --- |
| <1× | m1-codecs-values / declared_affinity_numeric | 0.9376× / 0.7984× → 0.9822× / 1.0190× |
| <1× | m1-codecs-checksums / wal_checksum_40_big_endian | 0.9910× / 0.9878× → 1.0022× / 0.9993× |
| <1.2× | m1-codecs-values / text_utf16be_to_utf8 | 1.1835× / 1.1814× → 1.1779× / 1.2026× |
| <1.2× | m5-prepare / aliased_expression / held_read / preencoded_utf8 | 1.1536× / 1.1855× → 1.2258× / 1.1719× |
| <1.2× | m5-prepare / first_statement_long_tail / held_read / preencoded_utf8 | 1.1595× / 1.1728× → 1.2079× / 1.1806× |
| <1.2× | m5-prepare / first_statement_long_tail / autocommit / preencoded_utf8 | 1.1797× / 1.1787× → 1.2099× / 1.1674× |
| <1.2× | m5-prepare / first_statement_long_tail_read_sql / held_read / preencoded_utf8 / full SQL materialized | 1.1907× / 1.1836× → 1.2270× / 1.2027× |
| <1.2× | m5-prepare / first_statement_long_tail_read_sql / autocommit / preencoded_utf8 / full SQL materialized | 1.1894× / 1.1819× → 1.2348× / 1.2033× |
| <1.2× | sql / prepare_finalize / NORMAL | 1.1849× / 1.1573× → 1.1701× / 1.2103× |
| <1.2× | sql / batched_insert / FULL | 1.1526× / 1.1695× → 1.2007× / 1.2486× |
| <1.2× | parity-maintenance / generated_stored_transfer | 1.1640× / 1.1010× → 1.2604× / 1.3344× |
| <1.2× | parity-maintenance / generated_transfer_overflow | 1.1166× / 1.1046× → 1.0471× / 1.2122× |
| <1.6× | m1-codecs-representative / mixed_1_9_byte_decode | 1.3587× / 1.4570× → 1.5397× / 1.6097× |
| <1.6× | m5-prepare / table_point_query / held_read / string | 1.5735× / 1.5811× → 1.6559× / 1.6261× |
| <1.6× | builtins / format_integer / execute | 1.5836× / 1.5248× → 1.6466× / 1.5899× |
| <1.6× | fts-merge / step-none / WAL/NORMAL | 1.4973× / 1.5697× → 1.6197× / 1.6020× |
| <2× | m1-codecs-representative / exact_span_page_edge_decode | 1.9137× / 1.7428× → 1.9012× / 2.2218× |
| <2× | builtins / jsonb_construct / prepare | 1.9017× / 1.8550× → 2.0041× / 1.8926× |
| <2× | builtins / json_patch / prepare | 1.9965× / 1.9531× → 1.9406× / 2.0124× |
| <2× | fts-lookup / common-limit-column | 1.9458× / 1.9218× → 2.0875× / 2.0346× |
| <2× | parity-maintenance / backup_1024_to_4096 | 1.8351× / 1.5461× → 2.0430× / 2.0848× |

## Gained primary threshold passes

| Threshold | Identity | Before → after (two ratios) |
| --- | --- | --- |
| <1× | m1-codecs-records / record_wide_mixed_numeric_encode_owned | 1.0355× / 0.9467× → 0.9872× / 0.9394× |
| <1× | m3-pager / batch_16_pages / FULL / conservative-psow-0 | 1.0084× / 0.9696× → 0.9785× / 0.9747× |
| <1× | m4-btree / rowid_random_seek_owned_native_control | 0.9533× / 1.0095× → 0.9951× / 0.9896× |
| <1× | m7-maintenance / add_nullable_column_1000_rows / NORMAL | 1.0157× / 0.9456× → 0.9794× / 0.9533× |
| <1.2× | m1-codecs-records / record_wide_alternating_nulls_encode_owned | 1.0397× / 1.2925× → 1.0169× / 1.0992× |
| <1.2× | m1-codecs-values / decimal_exponent_utf8 | 1.2274× / 1.2129× → 1.1905× / 1.1557× |
| <1.2× | m5-prepare / aliased_expression / autocommit / preencoded_utf8 | 1.1638× / 1.2308× → 1.1931× / 1.1615× |
| <1.2× | parity-maintenance / backup_same_4096 | 1.3386× / 1.1935× → 1.0650× / 1.0779× |
| <1.2× | parity-maintenance / generated_transfer_no_index | 0.9071× / 1.2048× → 1.0375× / 0.8886× |
| <1.6× | builtins / json_validate / execute | 1.6009× / 1.5571× → 1.5827× / 1.5896× |
| <2× | builtins / format_integer / prepare | 2.0326× / 1.9971× → 1.9751× / 1.9977× |
| <2× | builtins / format_real / execute | 2.0732× / 2.0120× → 1.9397× / 1.9329× |
| <2× | fts-lookup / phrase-cold | 2.2407× / 1.8148× → 1.8000× / 1.8286× |
| <2× | fts-merge / optimize / WAL/NORMAL | 2.0304× / 1.9817× → 1.9497× / 1.8805× |

Later codec, backup, merge and provider flags remain in the receipt and are discussed in the [implementation report](performance-m21-fts.md). No numerical result is silently waived or replaced.
