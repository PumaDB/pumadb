# M21.9–M21.10 regression and threshold review

All original results remain unchanged. Follow-ups diagnose flags; they do not replace primary measurements or restore lost threshold passes. The verified receipt (`benchmarks/results/m21-locality-qualification.json`) includes later flags, common controls and test results.

| Primary repeated flag | Managed change | Disposition |
| --- | ---: | --- |
| m1-codecs-representative / mixed_1_9_byte_encode | -1.5% / +0.2% | Native-denominator flag: managed time -1.5/+0.2%; confirmation -0.2/-0.1%. Original ratio losses retained. |
| m1-codecs-records / record_wide_alternating_nulls_encode_owned | +9.3% / +9.7% | Allocation/timing outlier, not a consistent implementation effect: confirmation +4.0/+26.6%; identical R5 binaries also +28.8/+11.3%. Code and allocation volume unchanged; retain all samples. |
| api / client_data | -5.4% / -4.8% | Native-denominator flag despite faster original managed times; confirmation does not repeat the time or ratio flag. |
| fts-lookup / rare-cold | +11.2% / +6.2% | Full-family confirmation repeated the time flag; isolated same fixtures then -8.4/-0.4%, ratios -18.0/-0.4%. No consistent engine regression established. |
| fts-lookup / rank-cold | -1.1% / +19.2% | Short cold observation varies with both engines: isolated managed +22.4/+6.2%, ratios +9.7/-0.8%; full-family confirmation was +1.9/+32.4%. Retain cold variability; no repeated >10% causal ratio loss. |
| fts-lookup / common-limit-none | +1.7% / +10.0% | Confirmation -14.6/+1.8% managed and -9.1/-1.5% ratio; original losses remain in the primary counts. |
| fts-lookup / common-limit-deleted | +12.4% / +9.6% | Confirmation ratio flag investigated; isolated managed -1.3/-6.0%, ratios +3.0/+1.5%. No consistent regression. |
| fts-lookup / common-desc-none | +3.7% / +7.0% | Confirmation +6.6/+4.2% managed and +1.8/+9.1% ratio does not repeat the screening flag. Same-binary family calibration retains broader short-run variability. |
| fts-lookup / common-desc-column | +6.0% / +18.3% | Isolated +18.8% second managed observation accompanied native change: ratios -0.5/+2.3%, first time -0.5%. No repeated relative slowdown. |
| fts-merge / step-1 / WAL/NORMAL | -18.6% / +8.1% | Variable incremental-merge I/O/native denominator: managed -18.6/+8.1% then -30.1/+0.4%; ratio flags +12.9/+6.7% then +5.2/+7.5%. Identical-binary merge runs also flag. No merge implementation change or repeatable time penalty. |
| fts-merge / step-16 / WAL/NORMAL | +2.2% / +2.9% | Confirmation improves managed -8.5/-7.1% and ratios -7.0/-12.1%; primary flag retained. |
| parity-maintenance / generated_stored_transfer | +7.3% / +7.1% | Full-family ratio flag investigated; isolated managed -15.5/-3.1%, ratios -26.2/-5.1%. Original threshold losses remain. |

## Follow-up and control decisions

- **28 common engine controls:** Untiered: no repeated >5% time or ratio flags. Initial default changed-rowid and FTS5-term flags do not repeat in the complete 28-case confirmation; that confirmation has no repeated flags. Point/scan/index/update/commit controls remain protected.
- **Default RTREE runtime history:** Original three-warmup insert/delete flags are retained. Identical R5 binaries reproduce +16/+5% insert, +10/+15% delete and +47/+77% NORMAL batch time changes. Disassembly captures tier transitions. Separate 30-warmup, seven-sample original RTREE fixtures have no repeated >5% flag across all ten cases. This diagnoses history sensitivity and does not substitute for original timings.
- **API and multiple windows:** All 14 original API identities and separate first-operation/sustained histories measured. Scalar sustained ratios +16.7/+13.1% accompany smaller +6.3/+3.7% managed changes; setup has zero per-call context allocation in instrumented phases. Callback/window implementation and original allocations unchanged; no new dispatch or borrowing path.
- **13 provider controls under both runtime policies:** Original untiered reused-point ratio +5.0/+5.6% accompanies +3.2/-0.2% managed; confirmation does not repeat. The default one-row NORMAL transaction time flag (+9.1/+27.6%) is not consistent in confirmation (+0.3/+15.8%). Identical default binaries move the same transaction -10.1/-15.8%; tier/history dominates the short batch. FULL one-row confirmation ratios +12.5/+17.6% have +3.3/+7.3% managed time; original observations do not repeat that ratio flag. No new allocation or changed production path is involved. Preserve all 13 rows and same-binary flags; no provider gain claimed.
- **Later provider flags:** Default confirmation open-memory +5.1/+8.6% time does not repeat in original (+1.4/-5.1%) and the unchanged-binary untiered open-memory timing ranges across 6.46–7.27 us. Identical default reused-point ratio flags +16.2/+5.9% with -0.3/+8.0% time corroborate native/runtime variability. A protected-path causal slowdown is not established.
- **18 complete maintenance controls:** Initial same-page rebuild NORMAL +11.4/+5.8% and differing-page FULL backup +13.3/+7.4% time flags do not repeat in confirmation. Same-page FULL backup original ratio flag also does not repeat. Confirmation flags same-page NORMAL and 1024-to-4096 NORMAL ratios +7.5/+9.9% and +5.3/+8.3%, with mixed or faster managed time. Identical-binary calibration has no repeated >5% flags. Keep all three histories, terminal Steps, native output contracts and allocations; no maintenance speed claim.
- **Complete BLOB transfer tails:** All three 4 MiB transfers retain seven samples, p50/p95/p99, GC pauses and separately instrumented I/O. First/current transfer ratios vary in both directions; read median time +4.7/+10.8%, NORMAL +2.7/+9.9%, FULL +0.8/-0.8% do not establish a consistent causal penalty. Per-fixture read/write/sync counts and bytes are identical before/after. Overflow pre-validation explains the existing extra read work versus SQLite; no transfer speedup claimed.
- **Default full extension confirmation:** All 39 extension cases rerun in original order. Prior FTS5 term/phrase/prefix/prefix-indexed flags reverse: managed -18.0/-12.4%, -11.6/-6.5%, -10.9/-9.0%, -17.9/-12.3%. New RTREE point/update flags (+64.9/+31.8%, +36.0/+62.2%) move between fixtures; identical-binary point/update already move +141/-0.5% and +78/-3.9%. Changing-update remains +12.5/+19.5% short-history versus +31.4/-0.4% identical and +1.0/-1.2% in the sustained comparison. NORMAL per-op commits +26.0/+7.9% short-history contrast -2.8/+1.7% sustained. These are retained runtime-history limitations, not improvements or substituted primary results. The no-regression conclusion is limited to no established causal steady/common-path slowdown; transitional default timing still warrants future work.
- **Later codec flags:** Numeric/constants owned-record ratio flags have no repeated managed-time flag. Decimal whitespace +7.9/+12.4% managed remains a small control excursion, with unchanged codec path; identical R5 calibration also flags decimal affinity and wide alternating owned encoding. No repeated >10% managed or ratio flag survives both observations for whitespace. No codec speedup claimed.
- **Later FTS lookup flags:** Isolated deleted/segment/rowid cases remove repeated flags; common-desc-column ratios -0.5/+2.3%. detail-none retains +10.9/+7.2% ratio with -1.4/+7.2% managed time, while full-family ratio was +0.3/+0.2%; no stable causal penalty. Same-binary calibration reproduces large lookup variation, including common-desc-multilevel +17.4/+18.1% managed.
- **Later transfer flags:** Isolated differing-page backups have no repeated flag. No-index transfer retains +6.0/+11.5% ratio despite +3.3/-7.9% managed time; this is denominator movement rather than added managed work. No backup/transfer implementation changes.

Original and confirmation rows, including unfavorable native-denominator and same-binary observations, remain in the receipt. A missing repeated flag is not proof that every individual run improved.


## Lost threshold passes

| Threshold | Identity | Before → after |
| --- | --- | --- |
| <1× | m1-codecs-values / text_utf16le_short_to_utf8 | 0.9370× / 0.9762× → 1.0226× / 0.9445× |
| <1× | m1-codecs-values / declared_affinity_text | 0.9164× / 0.9135× → 0.9168× / 1.0997× |
| <1× | m3-pager / batch_16_pages / FULL / conservative-psow-0 | 0.9876× / 0.9906× → 1.0111× / 1.0010× |
| <1× | builtins / core_numeric / execute | 0.9771× / 0.9912× → 0.9923× / 1.0103× |
| <1.2× | m1-codecs-records / record_wide_alternating_nulls_encode_owned | 1.1114× / 1.0167× → 1.2251× / 1.0994× |
| <1.2× | m1-codecs-values / decimal_exponent_utf8 | 1.0609× / 1.1371× → 1.2169× / 1.1253× |
| <1.2× | m5-prepare / first_statement_long_tail / held_read / preencoded_utf8 | 1.1746× / 1.1849× → 1.2090× / 1.1668× |
| <1.2× | m5-prepare / first_statement_long_tail_read_sql / autocommit / preencoded_utf8 / full SQL materialized | 1.1949× / 1.1885× → 1.2209× / 1.2063× |
| <1.2× | m7-dml / indexed_update_moving_rowids / NORMAL | 1.1978× / 1.1689× → 1.1952× / 1.2062× |
| <1.6× | m1-codecs-representative / mixed_1_9_byte_decode | 1.4640× / 1.3863× → 1.4138× / 1.6014× |
| <1.6× | m3-pager-basic / page1_transaction_commits / NORMAL / checkpoint inclusive | 1.5726× / 1.5653× → 1.5448× / 1.6089× |
| <1.6× | queries / scan / prepare | 1.5797× / 1.5508× → 1.5943× / 1.6246× |
| <2× | builtins / format_real / execute | 1.9589× / 1.9700× → 2.0038× / 2.0436× |
| <2× | fts-maintenance / insert-commits / memory | 1.9906× / 1.9925× → 2.0455× / 2.0118× |
| <2× | fts-lookup / common-limit-rowid | 1.9067× / 1.9548× → 2.1750× / 2.0067× |
| <2× | parity-functions / median_index_range / execute | 1.9889× / 1.9452× → 2.1017× / 1.8808× |

## Gained threshold passes

| Threshold | Identity | Before → after |
| --- | --- | --- |
| <1× | m1-codecs-records / record_wide_mixed_numeric_encode_owned | 1.0365× / 0.9767× → 0.9996× / 0.9709× |
| <1× | m3-pager / batch_16_pages / NORMAL / native-default | 0.9714× / 1.0008× → 0.9841× / 0.9898× |
| <1× | m4-btree / insert_3000_single_transaction / NORMAL | 1.0179× / 0.9758× → 0.9983× / 0.8656× |
| <1× | parity-maintenance / backup_same_4096 | 0.4602× / 1.0994× → 0.4583× / 0.5134× |
| <1× | parity-maintenance / generated_transfer_no_index | 1.0073× / 1.0407× → 0.9968× / 0.9673× |
| <1.2× | m1-codecs-values / text_utf16be_to_utf8 | 1.1889× / 1.2277× → 1.1883× / 1.1957× |
| <1.2× | m5-prepare / first_statement_late_unicode_tail / held_read / preencoded_utf8 | 1.2007× / 1.1690× → 1.1859× / 1.1700× |
| <1.2× | m7-maintenance / create_index_with_two_existing_indexes / NORMAL | 1.1738× / 1.2218× → 1.1657× / 1.1854× |
| <1.2× | sql / batched_insert / FULL | 1.2227× / 1.2028× → 1.1319× / 1.1872× |
| <1.2× | parity-maintenance / generated_transfer_overflow | 1.2510× / 1.1012× → 1.1709× / 1.1303× |
| <1.6× | m4-btree / cursor_scan_copy_payload | 1.6550× / 1.6141× → 1.5634× / 1.4285× |
| <1.6× | queries / cte_materialized / execute | 1.6200× / 1.5789× → 1.5739× / 1.5744× |
| <1.6× | extensions / rtree / wal-update-batch / WAL/NORMAL / one batch transaction | 1.6561× / 1.6111× → 1.5879× / 1.5965× |
| <1.6× | fts-merge / step-none / WAL/NORMAL | 1.6289× / 1.4254× → 1.5934× / 1.4215× |
| <1.6× | fts-merge / step-tombstones / WAL/NORMAL | 1.6237× / 1.6837× → 1.5566× / 1.5031× |
| <1.6× | parity-maintenance / backup_4096_to_512 | 1.3799× / 1.8496× → 1.2900× / 1.3510× |
| <2× | builtins / jsonb_extract / prepare | 2.0062× / 1.9773× → 1.9465× / 1.9852× |
| <2× | parity-maintenance / backup_1024_to_4096 | 1.5229× / 2.1779× → 1.9654× / 1.5254× |

## Original scenario groups

Each sequence is cumulative: <1× / <1.2× / <1.6× / <2× / <5×. Both unrounded ratios must pass.

| Group | Scenarios | Before | Current | Worst current ratio |
| --- | ---: | --- | --- | ---: |
| Primitive controls | 69 | 40 / 58 / 67 / 68 / 69 | 39 / 57 / 66 / 68 / 69 | 2.479× |
| Storage controls | 37 | 5 / 20 / 26 / 33 / 36 | 6 / 20 / 26 / 33 / 36 | 56.976× |
| Shared SQL preparation | 107 | 4 / 16 / 43 / 63 / 104 | 4 / 15 / 42 / 64 / 104 | 5.212× |
| Ordinary SQL and DML controls | 35 | 4 / 21 / 35 / 35 / 35 | 4 / 22 / 35 / 35 / 35 | 1.462× |
| Query and aggregate execution | 30 | 7 / 11 / 16 / 25 / 30 | 7 / 11 / 17 / 24 / 30 | 2.507× |
| JSON and scalar execution | 33 | 1 / 5 / 19 / 30 / 33 | 0 / 5 / 19 / 29 / 33 | 2.619× |
| Managed callbacks and API | 14 | 1 / 4 / 9 / 12 / 14 | 1 / 4 / 9 / 12 / 14 | 2.091× |
| RTREE | 10 | 1 / 3 / 3 / 9 / 10 | 1 / 3 / 4 / 9 / 10 | 2.048× |
| FTS reads | 62 | 14 / 14 / 18 / 31 / 62 | 14 / 14 / 18 / 30 / 62 | 4.041× |
| FTS writes and merge | 39 | 0 / 7 / 16 / 22 / 36 | 0 / 7 / 18 / 21 / 36 | 7.052× |
| Transfer and maintenance | 12 | 0 / 4 / 8 / 11 / 12 | 2 / 5 / 9 / 12 / 12 | 1.965× |

See the [implementation and limitation report](performance-m21-locality.md) for first-use, memory, callback, storage and provider interpretation.
