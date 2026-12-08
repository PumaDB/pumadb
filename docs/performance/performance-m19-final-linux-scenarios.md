# M19.14 Ubuntu 24.04 x64: all 448 performance scenarios

Current production is v315; the frozen matched baseline is v44. Two independent observations per engine use identical frozen benchmark and native inputs. Slowdown is **PumaDB median / SQLite median**. Cumulative counts require both unrounded ratios to be strictly below the threshold. These original-448 runs use the untiered runtime. Follow-ups and default-runtime observations do not replace or modify the primary results.

| Engine | <1× | <1.2× | <1.6× | <2× | <5× |
|---|---:|---:|---:|---:|---:|
| v44 matched baseline | 53 | 103 | 190 | 238 | 427 |
| v315 current | 52 | 101 | 188 | 244 | 430 |

448 measured identities; 0 unavailable. The inventory denominator remains 448.

Measured engine: `0836606c34162a9079ac905675d19cfbe24865078c59b1b1950f5bb389b2a326`.
Reference engine: `ca1435ea12017676e824d76b93816b98979030568bbc82050e2ab0c8a9e456f3`.

Primary comparison (`artifacts/m19-final/linux-v320-evidence/candidate-v315/artifacts/m19-final/qualification/m19-final-v320-comparison.json`) retains all raw timings, ratios, allocations and input hashes. [Qualification record](../testing/m19-three-platform-qualification.md) separately tracks corpus completion. Historical v44 and v37 observations remain in their original artifact directories; current evidence uses the v320 measurement series.

All v315 measurements use the Ubuntu VM with eight vCPUs, 32 GiB RAM and a 640 GiB virtual disk. Both sides run on that same configuration. The host shares CPU and storage with other VMs; these are not bare-metal measurements.

## Regression review

28 identities lose at least one threshold. 26 have repeated >5% increases in managed time or slowdown ratio. All affected complete benchmark families were repeated in alternating before/after then after/before order; primary values remain unchanged.

Follow-ups cover 322 identities, including affected common controls. First-execution follow-ups cover 30 identities in their original runtime.

The final Linux comparison measures all 448 identities. The matched v44
baseline counts are **53 / 103 / 190 / 238 / 427**; v315 counts are
**52 / 101 / 188 / 244 / 430** below 1× / 1.2× / 1.6× / 2× / 5×. There are
28 threshold-losing and 31 threshold-gaining identities. Neither follow-ups nor
identical-build controls change those primary observations.

All 26 primary >5% flags receive complete-family follow-ups: 64 processes cover
322 identities. Four first-use follow-up processes cover 30 identities. The
complete primary, 56 common controls, 98 first-use controls, and both follow-up
populations contain **no repeated >30% increase in managed time or slowdown
ratio**. The established lower-priority Linux threshold is satisfied. Smaller
losses and individual large observations remain explicit below; this is not a
claim of unchanged performance.

Primary prepared SQL point reads are **1.489× / 1.476× SQLite**; the separate
execution-family point reads are **1.294× / 1.401×**. The SQL primary time changes
are +2.2% / −35.0%; the unusually slow second baseline observation is retained
and is not evidence of a 35% code improvement. Untiered common point-read
follow-ups change +1.8% / +0.7%. Default-runtime point-control ratios remain
5.28× / 6.29× and are separate optimization targets outside the original
untiered census.

Primary batched inserts are **1.299× / 1.263× (NORMAL)** and
**1.179× / 1.118× (FULL)**. The primary NORMAL single-commit time flag of
+8.0% / +11.9% becomes +6.5% / −13.9% in the family follow-up. FULL commit
times vary with native timings: the default common follow-up is +32.9% / +8.7%
in managed time but −3.9% / +0.8% in slowdown ratio; its native times increase
from 159.7 / 206.4 ms to 220.8 / 222.5 ms. The untiered SQL follow-up similarly
has +45.4% / +7.5% managed time while its ratios improve −8.5% / −9.3%.
These measurements support an I/O-variation explanation, not a flat wall-time
claim or a proven CPU cause.

The primary changed-rowid indexed-update flag does not repeat (+3.7% / −18.3%
managed time in follow-ups). A different all-values-changed update then shows
+9.2% / +6.5%, despite −3.4% / −4.9% in the primary run. A further unchanged
ten-scenario DML experiment uses four alternating comparison pairs and four
identical-v315 pairs, 16 processes total. The flagged update has **+0.81% median
managed time / −0.26% median ratio**, versus **+0.52% time** with identical
builds. It does not reproduce. Same-rowid and changed-rowid updates retain
smaller +6.6% / +5.8% median time shifts in that experiment, but only +1.8% /
+2.3% median ratio shifts; neither exceeds 5% in every pair. These residuals,
individual losses and identical-build variation remain monitoring targets.

Three primary flags remain above 5% in both follow-up observations. FTS4 rowid
lookup changes +11.7% / +15.7% in managed time, and FTS5 rowid lookup +13.4% /
+9.9%; their primary ratios are 10.286× / 10.506× and 7.995× / 8.375×.
The same-page-size backup ratio rises +6.1% / +18.3%, while managed time
improves −5.0% / −5.1%; the native reference gets faster. No one of these
crosses the repeated Linux 30% threshold. Additional smaller preparation,
RTREE, short-FTS, index-build and native-ratio changes are listed below.

The primary first-use JSONB-extract flag (+30.4% / +15.1%) does not repeat:
−1.5% / +1.7%. Its allocation count is unchanged; one primary observation has
a Gen0 collection, which alone does not establish causation. Additional cold
JSONB aggregation (+31.2% / +12.1%) and tree iteration (+32.7% / +20.6%) remain
targets below the repeated 30% trigger. Their managed times are respectively
5.947 / 5.128 ms and 0.0532 / 0.0491 ms. Derived-query untiered first-use time
changes from 11.682 / 11.636 ms to 11.646 / 11.357 ms (−0.3% / −2.4%);
default-runtime changes are −2.4% / +12.4%. No forced-inlining penalty is
reintroduced, but first-use JIT costs remain material and separate from warmed
throughput.

Both small async runs force suspension and finish with zero outstanding
requests, retained input bytes or rejected requests. Async/synchronous PumaDB
ratios are 6.71 / 7.42 for one prepared read, 1.18 / 1.15 for 128 reads,
1.19 / 1.37 for a 1,024-row query scan, 2.08 / 2.22 for streaming, and
1.21–1.47 for commit/checkpoint cases. These are not SQLite slowdown ratios.

Large pre-existing costs remain: generic shared-owner churn is 54.91× / 56.96×
with its retained contract difference; FTS5 memory deletes are 13.43× / 14.37×
and inserts 12.33× / 12.99×. JSON table-valued preparation, FTS point lookup,
default-runtime short operations and first-use compilation remain future
optimization targets. The M18 numerical goals are still open.

Additional >5% follow-up observations, including protected/common controls,
are retained here even when they were not primary flags:

| Runtime / family / scenario | Managed change % | Ratio change % |
|---|---:|---:|
| untiered / m5-prepare / table_query_24_indexes / held_read / string | +8.87 / +11.34 | +10.26 / +7.05 |
| untiered / m5-prepare / table_query_24_indexes / held_read / preencoded_utf8 | +6.91 / +10.79 | +8.97 / +6.72 |
| untiered / m5-prepare / table_query_24_indexes / autocommit / string | +9.69 / +14.97 | +9.05 / +9.87 |
| untiered / m5-prepare / table_query_24_indexes / autocommit / preencoded_utf8 | +11.81 / +12.39 | +11.48 / +8.84 |
| untiered / m7-dml / indexed_update_all_values_changed / NORMAL | +9.21 / +6.52 | +29.17 / +15.45 |
| untiered / m7-maintenance / create_index_shuffled_keys / NORMAL | +16.56 / +8.92 | +14.39 / +2.86 |
| untiered / sql / batched_insert / NORMAL | +2.84 / -24.98 | +6.29 / +15.90 |
| untiered / sql / single_insert_commits / FULL | +45.38 / +7.51 | -8.53 / -9.27 |
| untiered / queries / correlated_subquery / execute | +1.39 / +69.31 | +5.28 / +68.01 |
| untiered / builtins / jsonb_aggregate / prepare | +5.52 / +5.76 | +6.93 / +3.77 |
| untiered / builtins / pragma_tables / execute | +2.48 / +4.05 | +12.08 / +11.00 |
| untiered / extensions / rtree / point / memory / one batch transaction | +10.34 / +8.01 | +10.56 / +11.68 |
| untiered / extensions / rtree / wal-update-commits / WAL/NORMAL / one commit per operation | -0.52 / -1.71 | +5.30 / +16.61 |
| untiered / extensions / fts4 / update / memory / one batch transaction | +0.40 / -0.78 | +10.22 / +5.96 |
| untiered / extensions / fts4 / wal-update-batch / WAL/NORMAL / one batch transaction | +0.94 / -1.19 | +15.41 / +5.11 |
| untiered / extensions / fts4 / wal-update-commits / WAL/NORMAL / one commit per operation | +1.22 / -2.29 | +29.35 / +13.27 |
| untiered / extensions / fts5 / update / memory / one batch transaction | +0.58 / +0.83 | +7.09 / +7.09 |
| untiered / extensions / fts5 / wal-update-batch / WAL/FULL / one batch transaction | +6.34 / +1.14 | +8.16 / +8.89 |
| untiered / fts-maintenance / wal-update-commits / WAL/FULL | +15.02 / +7.07 | -7.98 / -11.21 |
| untiered / fts-lookup / rare-cold | +10.22 / +8.64 | +9.38 / +11.28 |
| untiered / fts-lookup / common-limit-none | +5.65 / +13.57 | +6.81 / +8.13 |
| untiered / fts-lookup / common-limit-deleted | +6.64 / +6.52 | -21.70 / +23.85 |
| untiered / fts-lookup / common-desc-warm | +6.55 / +2.14 | +6.23 / +5.38 |
| untiered / fts-lookup / common-desc-column | +4.54 / -1.88 | +19.72 / +8.57 |
| untiered / fts-lookup / common-desc-no-index | +10.49 / -1.45 | +8.43 / +7.28 |
| untiered / fts-lookup / cached-rowid | +35.16 / +1.10 | +35.68 / +5.57 |
| untiered / fts-lookup / cached-column | +22.02 / +2.61 | +20.87 / +7.98 |
| default / common-sql / single_insert_commits / FULL | +32.89 / +8.68 | -3.90 / +0.78 |

Supplemental DML medians preserve all four paired observations; identical controls use v315 on both sides.

| Scenario | Comparison time % | Comparison ratio % | Identical time % | Comparison time range % |
|---|---:|---:|---:|---:|
| strict_checked_generated_unique_insert / NORMAL | +3.31 | +3.51 | +0.13 | +0.41 to +9.60 |
| after_insert_trigger_audit / NORMAL | +4.64 | +1.77 | +1.34 | +1.49 to +6.66 |
| indexed_update_same_rowid / NORMAL | +6.64 | +1.85 | -1.63 | +0.25 to +8.64 |
| indexed_update_changed_rowid / NORMAL | +5.79 | +2.29 | -1.06 | -2.71 to +8.21 |
| foreign_key_parent_lookup_insert / NORMAL | +1.44 | +4.25 | +3.94 | -11.40 to +13.19 |
| indexed_update_interior_pages / NORMAL | -0.37 | -1.54 | +1.47 | -2.26 to +4.76 |
| indexed_update_moving_rowids / NORMAL | +0.86 | +1.08 | +0.94 | -0.94 to +8.47 |
| indexed_update_all_values_changed / NORMAL | +0.81 | -0.26 | +0.52 | -4.78 to +2.77 |
| indexed_update_interior_all_values_changed / NORMAL | -0.77 | -2.32 | +0.69 | -3.10 to +6.32 |
| update_with_unaffected_index / NORMAL | +2.54 | +1.75 | +0.40 | -7.56 to +13.74 |

Supplemental raw controls (`artifacts/m19-final/linux-v320-evidence/candidate-v315/artifacts/m19-final/qualification/variance-controls-v401/report.json`) retain engine hashes, unchanged complete fixtures, all individual observations and disk guards.

| Flagged family / scenario | Primary time change % | Follow-up time change % | Follow-up ratio change % |
|---|---:|---:|---:|
| m2-vfs / warm_pread_4096 | 9.9 / 11.4 | -2.4 / -8.2 | -8.0 / -9.4 |
| m3-savepoints / unchanged_savepoint_rollback / NORMAL | 12.5 / 17.9 | -2.8 / 3.4 | -10.9 / -2.7 |
| m3-pager / batch_16_pages / FULL / native-default | 9.0 / 11.4 | 6.0 / -15.1 | -0.6 / -0.7 |
| m5-prepare / table_point_query / held_read / string | 15.6 / 4.2 | 0.4 / 2.4 | 1.6 / -5.5 |
| m5-prepare / named_projection_64 / held_read / string | 6.7 / 9.2 | -0.3 / 0.1 | 0.2 / -1.2 |
| m5-prepare / named_projection_64 / held_read / preencoded_utf8 | 6.1 / 10.6 | 0.5 / 0.0 | 0.7 / -1.5 |
| m5-prepare / first_statement_long_tail / held_read / preencoded_utf8 | 3.8 / 5.9 | 2.8 / 2.8 | 5.7 / -3.4 |
| m7-dml / indexed_update_changed_rowid / NORMAL | 9.3 / 2.5 | 3.7 / -18.3 | 5.2 / -10.4 |
| m7-maintenance / blob_write_32_bytes_in_64k / NORMAL | 10.2 / 54.8 | 3.9 / -9.3 | -3.6 / -10.3 |
| m7-maintenance / add_nullable_column_128_rows / NORMAL | 3.8 / 26.8 | 0.4 / 4.1 | 13.6 / -2.9 |
| sql / single_insert_commits / NORMAL | 8.0 / 11.9 | 6.5 / -13.9 | 3.6 / -1.0 |
| queries / union_all / execute | 14.4 / 3.8 | -3.7 / 0.7 | 1.0 / -1.4 |
| queries / window_rank / execute | 3.4 / -7.0 | -17.1 / -6.2 | -15.2 / -7.4 |
| builtins / json_validate / prepare | 4.3 / 4.9 | 4.9 / 3.0 | 4.5 / 4.3 |
| builtins / json_patch / prepare | 3.6 / 5.0 | 1.5 / 4.2 | 1.2 / 6.2 |
| extensions / fts4 / rowid-point / memory / one batch transaction | 11.2 / 2.9 | 11.7 / 15.7 | 7.5 / 18.1 |
| extensions / fts5 / rowid-point / memory / one batch transaction | 12.3 / 1.8 | 13.4 / 9.9 | 18.2 / 15.4 |
| fts-maintenance / wal-update-commits / WAL/NORMAL | -4.1 / -3.9 | 11.5 / -11.9 | -7.4 / -18.7 |
| fts-lookup / rare-small | 7.1 / 5.5 | 0.7 / -6.5 | 3.2 / -4.6 |
| fts-lookup / detail-none | 5.9 / 0.9 | 8.6 / -0.7 | 6.6 / -1.3 |
| fts-lookup / common-limit-column | 6.0 / -8.9 | 4.6 / 4.5 | -10.1 / 23.3 |
| fts-lookup / common-desc-none | 6.3 / -4.9 | -1.1 / -1.6 | -4.8 / -11.8 |
| fts-merge / step-1 / WAL/NORMAL | -4.7 / 6.1 | -15.3 / -5.5 | -4.0 / -1.4 |
| fts-merge / step-column / WAL/NORMAL | 15.7 / 31.5 | -12.0 / 0.7 | 3.7 / -2.1 |
| fts-merge / default-inserts-full / WAL/FULL | 12.2 / 14.8 | 5.5 / -6.1 | 5.0 / 0.6 |
| parity-maintenance / backup_same_4096 | 7.1 / 6.9 | -5.0 / -5.1 | 6.1 / 18.3 |

## Every original identity


### m1-codecs

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| varint_encode_decode | 0.648 / 0.645 | 0.647 / 0.649 | -0.4 / 0.7 | 18.197 / 18.231 | 11.773 / 11.835 | 0.0 / 0.0 → 0.0 / 0.0 | — |

### m1-codecs-representative

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| original_6_7_byte_encode | 0.520 / 0.524 | 0.521 / 0.521 | -0.0 / -0.1 | 34.020 / 34.124 | 17.711 / 17.790 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| original_6_7_byte_decode | 1.477 / 1.493 | 1.483 / 1.481 | 0.1 / -0.4 | 8.362 / 8.394 | 12.405 / 12.428 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| original_6_7_byte_encode_decode | 0.579 / 0.581 | 0.582 / 0.582 | -0.1 / 0.2 | 40.372 / 40.556 | 23.486 / 23.597 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| mixed_1_9_byte_encode | 1.175 / 1.181 | 1.177 / 1.184 | -0.0 / 0.2 | 19.257 / 19.264 | 22.661 / 22.817 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| mixed_1_9_byte_decode | 1.628 / 1.623 | 1.617 / 1.620 | -0.7 / 0.2 | 6.109 / 6.138 | 9.877 / 9.942 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| mixed_1_9_byte_encode_decode | 1.145 / 1.155 | 1.155 / 1.139 | -0.2 / -0.1 | 23.678 / 24.058 | 27.349 / 27.399 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| packed_record_header_encode | 1.319 / 1.523 | 1.320 / 1.502 | 0.1 / 3.4 | 3.893 / 4.084 | 5.137 / 6.134 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| packed_record_header_decode | 3.501 / 3.500 | 3.486 / 3.513 | -0.5 / 1.0 | 1.667 / 1.676 | 5.811 / 5.888 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| packed_record_header_encode_decode | 1.633 / 1.369 | 1.633 / 1.634 | -0.2 / 0.4 | 3.682 / 3.698 | 6.015 / 6.041 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| exact_span_page_edge_encode | 1.157 / 1.167 | 1.172 / 1.172 | 0.2 / -0.2 | 20.296 / 20.255 | 23.777 / 23.741 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| exact_span_page_edge_decode | 1.888 / 1.886 | 1.870 / 1.871 | -0.7 / -1.0 | 5.434 / 5.433 | 10.163 / 10.164 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| exact_span_page_edge_encode_decode | 1.162 / 1.173 | 1.169 / 1.164 | 0.4 / -1.0 | 24.184 / 24.176 | 28.277 / 28.132 | 0.0 / 0.0 → 0.0 / 0.0 | — |

### m1-codecs-records

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| record_numeric_row_encode_owned | 0.794 / 0.835 | 0.808 / 0.832 | 1.9 / -1.3 | 10.148 / 10.117 | 8.202 / 8.412 | 64.0 / 64.0 → 64.0 / 64.0 | — |
| record_numeric_row_decode_owned | 1.272 / 1.434 | 2.048 / 1.417 | 60.6 / -1.4 | 7.574 / 7.566 | 15.509 / 10.721 | 216.0 / 216.0 → 216.0 / 216.0 | <1.6×, <2× |
| record_text_blob_row_encode_owned | 0.818 / 0.874 | 0.826 / 0.868 | 1.2 / -1.2 | 10.088 / 10.033 | 8.329 / 8.705 | 80.0 / 80.0 → 80.0 / 80.0 | — |
| record_text_blob_row_decode_owned | 1.795 / 1.936 | 2.336 / 1.898 | 31.4 / -1.7 | 10.952 / 10.897 | 25.587 / 20.683 | 280.0 / 280.0 → 280.0 / 280.0 | <2× |
| record_wide_header_encode_owned | 0.878 / 0.925 | 0.887 / 0.913 | 0.0 / -1.8 | 40.406 / 40.371 | 35.848 / 36.853 | 360.0 / 360.0 → 360.0 / 360.0 | — |
| record_wide_header_decode_owned | 1.078 / 1.254 | 1.125 / 1.220 | 5.9 / -3.4 | 125.707 / 127.261 | 141.440 / 155.219 | 4,824.0 / 4,824.0 → 4,824.0 / 4,824.0 | — |
| record_wide_numeric_encode_owned | 0.996 / 1.029 | 0.988 / 1.020 | -0.2 / -1.3 | 65.864 / 66.035 | 65.072 / 67.376 | 456.0 / 456.0 → 456.0 / 456.0 | — |
| record_wide_numeric_decode_owned | 1.386 / 1.506 | 1.452 / 1.485 | 4.8 / -2.3 | 110.191 / 112.735 | 160.012 / 167.403 | 4,600.0 / 4,600.0 → 4,600.0 / 4,600.0 | — |
| record_wide_alternating_nulls_encode_owned | 1.393 / 1.383 | 1.394 / 1.388 | -0.3 / -0.8 | 47.536 / 47.625 | 66.262 / 66.121 | 312.0 / 312.0 → 312.0 / 312.0 | — |
| record_wide_alternating_nulls_decode_owned | 1.063 / 1.078 | 1.129 / 1.064 | 5.7 / -1.4 | 117.168 / 116.857 | 132.334 / 124.371 | 4,600.0 / 4,600.0 → 4,600.0 / 4,600.0 | — |
| record_wide_mixed_numeric_encode_owned | 1.146 / 1.153 | 1.148 / 1.150 | 0.1 / -0.5 | 73.394 / 73.206 | 84.282 / 84.157 | 624.0 / 624.0 → 624.0 / 624.0 | — |
| record_wide_mixed_numeric_decode_owned | 1.195 / 1.185 | 1.234 / 1.190 | 3.8 / -1.0 | 162.591 / 161.509 | 200.571 / 192.204 | 4,600.0 / 4,600.0 → 4,600.0 / 4,600.0 | <1.2× |
| record_wide_all_nulls_encode_owned | 0.791 / 0.781 | 0.784 / 0.787 | -1.0 / 0.4 | 37.643 / 37.642 | 29.514 / 29.631 | 176.0 / 176.0 → 176.0 / 176.0 | — |
| record_wide_all_nulls_decode_owned | 0.798 / 0.800 | 0.857 / 0.792 | 7.6 / -1.3 | 121.710 / 121.512 | 104.318 / 96.180 | 4,600.0 / 4,600.0 → 4,600.0 / 4,600.0 | — |
| record_wide_constants_encode_owned | 1.121 / 1.121 | 1.120 / 1.121 | 0.1 / -0.3 | 61.002 / 60.785 | 68.345 / 68.165 | 176.0 / 176.0 → 176.0 / 176.0 | — |
| record_wide_constants_decode_owned | 1.186 / 1.174 | 1.237 / 1.186 | 3.6 / 0.2 | 113.531 / 113.325 | 140.434 / 134.456 | 4,600.0 / 4,600.0 → 4,600.0 / 4,600.0 | <1.2× |

### m1-codecs-values

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| decimal_affinity_utf8 | 1.202 / 1.207 | 1.213 / 1.197 | 0.1 / -0.2 | 8.124 / 8.201 | 9.851 / 9.817 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| decimal_affinity_utf16le | 1.111 / 1.120 | 1.118 / 1.116 | 0.1 / -0.3 | 11.122 / 11.134 | 12.431 / 12.422 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| integer_affinity_utf8 | 1.130 / 1.133 | 1.123 / 1.125 | 0.1 / -0.6 | 5.683 / 5.668 | 6.383 / 6.375 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| integer_affinity_utf16le | 1.167 / 1.174 | 1.166 / 1.165 | -0.0 / -0.3 | 8.588 / 8.624 | 10.015 / 10.049 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| text_utf8_to_utf16le | 1.115 / 1.355 | 1.121 / 1.114 | 0.0 / -18.2 | 16.683 / 16.657 | 18.707 / 18.559 | 152.0 / 152.0 → 152.0 / 152.0 | — |
| text_utf16le_to_utf8 | 0.675 / 0.670 | 0.678 / 0.670 | 0.4 / -0.2 | 25.113 / 25.108 | 17.033 / 16.829 | 192.0 / 192.0 → 192.0 / 192.0 | — |
| text_utf16le_ascii_to_utf8 | 0.508 / 0.506 | 0.510 / 0.507 | 0.7 / 2.2 | 23.104 / 23.589 | 11.778 / 11.957 | 216.0 / 216.0 → 216.0 / 216.0 | — |
| text_utf16le_short_to_utf8 | 1.078 / 1.079 | 1.080 / 1.074 | 0.2 / -0.6 | 4.819 / 4.820 | 5.205 / 5.178 | 40.0 / 40.0 → 40.0 / 40.0 | — |
| text_utf16le_dense_to_utf8 | 1.031 / 1.034 | 1.026 / 1.033 | -0.4 / -0.1 | 15.919 / 15.822 | 16.330 / 16.345 | 88.0 / 88.0 → 88.0 / 88.0 | — |
| text_utf16be_to_utf8 | 0.876 / 0.881 | 0.894 / 0.874 | 3.8 / -1.2 | 28.102 / 27.630 | 25.127 / 24.159 | 192.0 / 192.0 → 192.0 / 192.0 | — |
| text_utf16be_short_to_utf8 | 0.981 / 0.982 | 0.985 / 0.977 | 2.7 / -0.5 | 5.462 / 5.334 | 5.381 / 5.214 | 40.0 / 40.0 → 40.0 / 40.0 | — |
| text_utf16be_ascii_to_utf8 | 0.650 / 0.645 | 0.645 / 0.641 | 2.6 / -1.0 | 26.220 / 25.340 | 16.903 / 16.248 | 216.0 / 216.0 → 216.0 / 216.0 | — |
| text_utf16be_dense_to_utf8 | 1.271 / 1.262 | 1.266 / 1.272 | -0.4 / 0.5 | 15.969 / 15.985 | 20.220 / 20.339 | 88.0 / 88.0 → 88.0 / 88.0 | — |
| text_utf16be_long_to_utf8 | 0.692 / 0.686 | 0.685 / 0.679 | -1.2 / -1.5 | 595.524 / 597.668 | 407.701 / 406.019 | 3,624.0 / 3,624.0 → 3,624.0 / 3,624.0 | — |
| declared_affinity | 0.579 / 0.582 | 0.579 / 0.581 | -0.3 / -0.8 | 19.948 / 19.840 | 11.552 / 11.520 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| declared_affinity_integer | 0.688 / 0.691 | 0.687 / 0.687 | -0.2 / -2.8 | 2.082 / 2.083 | 1.430 / 1.431 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| declared_affinity_text | 0.869 / 0.870 | 0.871 / 0.869 | 0.3 / -0.0 | 2.470 / 2.470 | 2.153 / 2.146 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| declared_affinity_varchar | 0.769 / 0.768 | 0.771 / 0.777 | -0.0 / 0.7 | 7.932 / 7.930 | 6.113 / 6.160 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| declared_affinity_blob | 0.790 / 0.789 | 0.788 / 0.791 | -0.1 / 0.0 | 2.476 / 2.470 | 1.951 / 1.954 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| declared_affinity_real | 0.783 / 0.789 | 0.775 / 0.782 | 0.0 / -0.8 | 2.770 / 2.745 | 2.148 / 2.147 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| declared_affinity_numeric | 1.161 / 1.171 | 1.169 / 1.166 | 0.2 / -0.7 | 9.034 / 9.037 | 10.560 / 10.534 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| declared_affinity_late_int | 0.487 / 0.491 | 0.490 / 0.489 | 0.1 / -0.4 | 13.036 / 13.031 | 6.393 / 6.373 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| decimal_signed_utf8 | 1.243 / 1.233 | 1.228 / 1.237 | -0.6 / -0.3 | 8.500 / 8.433 | 10.435 / 10.432 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| decimal_whitespace_utf8 | 1.295 / 1.285 | 1.287 / 1.287 | -0.3 / -0.7 | 8.965 / 8.928 | 11.536 / 11.492 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| decimal_exponent_utf8 | 1.030 / 1.174 | 1.179 / 1.179 | -0.1 / -0.2 | 8.608 / 8.608 | 10.148 / 10.147 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| integer_boundary_utf8 | 1.293 / 1.293 | 1.295 / 1.292 | 0.0 / -0.1 | 16.207 / 16.217 | 20.986 / 20.961 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| decimal_long_utf8 | 1.944 / 1.949 | 1.941 / 1.941 | -0.2 / -0.6 | 11.996 / 12.023 | 23.283 / 23.331 | 0.0 / 0.0 → 0.0 / 0.0 | — |

### m1-codecs-comparisons

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| mixed_storage_class_compare | 1.951 / 2.013 | 1.965 / 1.949 | 0.8 / -3.2 | 4.216 / 4.216 | 8.284 / 8.216 | 0.0 / 0.0 → 0.0 / 0.0 | — |

### m1-codecs-checksums

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| wal_checksum_8_little_endian | 1.181 / 1.167 | 1.165 / 1.167 | -1.3 / 0.0 | 3.906 / 3.901 | 4.551 / 4.553 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| wal_checksum_8_big_endian | 1.002 / 1.003 | 0.999 / 1.000 | -0.3 / -0.3 | 3.903 / 3.905 | 3.901 / 3.903 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| wal_checksum_24_little_endian | 1.694 / 1.687 | 1.697 / 1.684 | 2.3 / -0.0 | 5.315 / 5.212 | 9.018 / 8.776 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| wal_checksum_24_big_endian | 1.445 / 1.434 | 1.445 / 1.442 | 0.1 / -0.3 | 5.855 / 5.862 | 8.459 / 8.454 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| wal_checksum_40_little_endian | 1.502 / 1.510 | 1.506 / 1.499 | 0.3 / -0.6 | 7.150 / 7.157 | 10.767 / 10.732 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| wal_checksum_40_big_endian | 1.422 / 1.423 | 1.414 / 1.427 | -0.2 / 0.5 | 7.837 / 7.823 | 11.078 / 11.162 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| wal_checksum_512_little_endian | 1.411 / 1.400 | 1.411 / 1.407 | -0.1 / -0.2 | 13.594 / 13.587 | 19.185 / 19.112 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| wal_checksum_512_big_endian | 1.429 / 1.430 | 1.445 / 1.433 | 0.2 / -0.2 | 18.827 / 18.794 | 27.206 / 26.928 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| wal_checksum_4096_little_endian | 1.376 / 1.369 | 1.374 / 1.366 | -0.1 / -0.5 | 13.360 / 13.413 | 18.363 / 18.316 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| wal_checksum_4096_big_endian | 1.462 / 1.462 | 1.461 / 1.462 | -0.2 / -0.2 | 16.857 / 16.858 | 24.634 / 24.647 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| wal_checksum_65536_little_endian | 1.402 / 1.400 | 1.405 / 1.403 | 0.2 / -0.4 | 13.027 / 13.026 | 18.298 / 18.275 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| wal_checksum_65536_big_endian | 1.463 / 1.459 | 1.462 / 1.463 | 0.1 / -0.2 | 16.652 / 16.625 | 24.340 / 24.324 | 0.0 / 0.0 → 0.0 / 0.0 | — |

### m2-vfs

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| warm_pread_4096 | 1.077 / 1.096 | 1.115 / 1.200 | 9.9 / 11.4 | 22.105 / 23.385 | 24.648 / 28.053 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| warm_pwrite_4096 | 1.017 / 1.081 | 1.080 / 1.081 | 7.3 / 2.2 | 29.879 / 31.500 | 32.277 / 34.040 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| file_length | 1.201 / 1.168 | 1.163 / 1.193 | -1.9 / 3.6 | 15.425 / 16.378 | 17.946 / 19.542 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| shared_lock_unlock | 1.217 / 1.212 | 1.214 / 1.227 | 1.5 / 1.9 | 83.683 / 86.892 | 101.575 / 106.655 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| already_held_shared_lock | 1.803 / 1.806 | 1.792 / 1.801 | -0.2 / -0.3 | 6.539 / 6.502 | 11.721 / 11.708 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| shared_owner_churn | 53.740 / 57.217 | 54.906 / 56.959 | 2.2 / -0.5 | 0.964 / 0.965 | 52.927 / 54.939 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| canonical_path_has_moved | 1.031 / 1.016 | 1.007 / 1.040 | 8.2 / 0.3 | 57.527 / 57.522 | 57.924 / 59.820 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| database_already_held_shared_lock | 1.499 / 1.489 | 1.506 / 1.515 | 0.4 / 1.0 | 6.505 / 6.502 | 9.795 / 9.853 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| database_shared_owner_churn | 1.456 / 1.449 | 1.470 / 1.467 | 1.0 / 1.0 | 0.963 / 0.963 | 1.415 / 1.412 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| database_shared_lock_unlock | 1.197 / 1.182 | 1.198 / 1.210 | 2.8 / 2.6 | 83.866 / 86.821 | 100.509 / 105.016 | 0.0 / 0.0 → 0.0 / 0.0 | <1.2× |

### m3-pager-basic

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| page1_transaction_commits / NORMAL | 1.569 / 1.904 | 1.610 / 1.816 | -10.7 / 13.7 | 10.382 / 9.513 | 16.718 / 17.275 | 85.5 / 85.5 → 85.6 / 85.6 | — |
| page1_transaction_commits / NORMAL / checkpoint inclusive | 1.202 / 1.296 | 1.284 / 1.334 | -9.8 / 12.4 | 18.894 / 19.252 | 24.263 / 25.682 | 100.2 / 100.2 → 100.3 / 100.3 | — |
| page1_transaction_commits / FULL | 1.150 / 1.135 | 1.131 / 1.269 | 20.3 / -0.2 | 651.504 / 415.440 | 736.765 / 527.094 | 85.5 / 85.5 → 85.6 / 85.6 | <1.2× |
| page1_transaction_commits / FULL / checkpoint inclusive | 1.002 / 1.175 | 0.838 / 1.210 | -6.0 / -34.7 | 655.361 / 406.921 | 548.945 / 492.340 | 100.2 / 100.2 → 100.3 / 100.3 | <1.2× |
| resident_page_pin_read_unpin | 2.774 / 2.481 | 2.691 / 2.782 | -0.5 / 3.4 | 2.579 / 2.546 | 6.941 / 7.082 | 24.0 / 24.0 → 24.0 / 24.0 | — |

### m3-savepoints

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| unchanged_savepoint_rollback / NORMAL | 0.315 / 0.375 | 0.377 / 0.380 | 12.5 / 17.9 | 2.485 / 2.333 | 0.936 / 0.886 | 0.0 / 0.0 → 0.0 / 0.0 | — |

### m3-pager

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| hot_16_pages / native-default | 2.044 / 1.954 | 1.934 / 1.967 | -6.2 / -0.6 | 4.299 / 4.300 | 8.316 / 8.459 | 24.0 / 24.0 → 24.0 / 24.0 | — |
| cyclic_64_pages_cache_8 / native-default | 1.234 / 1.333 | 1.223 / 1.208 | -2.9 / -8.6 | 10.921 / 10.861 | 13.357 / 13.121 | 24.0 / 24.0 → 24.0 / 24.0 | — |
| hot_16_pages_copy_range / native-default | 1.073 / 1.065 | 1.049 / 1.016 | -1.5 / -1.0 | 4.315 / 4.431 | 4.524 / 4.503 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| cyclic_64_pages_cache_8_copy_range / native-default | 1.202 / 1.220 | 1.132 / 1.164 | -9.5 / -3.9 | 10.644 / 10.906 | 12.049 / 12.696 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| batch_16_pages / NORMAL / native-default | 1.235 / 1.252 | 1.221 / 1.173 | -4.0 / -5.9 | 14.224 / 14.914 | 17.373 / 17.501 | 478.8 / 478.8 → 478.9 / 478.9 | — |
| growing_wal_300_commits / NORMAL / native-default | 1.565 / 1.452 | 1.501 / 1.546 | -1.4 / 1.2 | 11.009 / 10.287 | 16.523 / 15.900 | 84.9 / 84.9 → 84.9 / 84.9 | — |
| growing_wal_3000_commits / NORMAL / native-default | 1.773 / 1.788 | 1.740 / 1.713 | -1.4 / -1.9 | 60.745 / 61.028 | 105.673 / 104.537 | 80.5 / 80.5 → 80.5 / 80.5 | — |
| batch_16_pages / FULL / native-default | 1.046 / 1.080 | 1.044 / 1.040 | 9.0 / 11.4 | 265.284 / 239.352 | 276.872 / 248.872 | 478.8 / 478.8 → 478.9 / 478.9 | — |
| growing_wal_300_commits / FULL / native-default | 1.248 / 1.108 | 1.127 / 1.190 | 1.6 / -16.5 | 640.589 / 561.901 | 721.821 / 668.467 | 84.9 / 84.9 → 84.9 / 84.9 | — |
| growing_wal_3000_commits / FULL / native-default | 1.266 / 1.203 | 1.183 / 1.142 | 12.8 / 3.0 | 5,091.422 / 5,784.598 | 6,025.663 / 6,603.592 | 80.5 / 80.5 → 80.5 / 80.5 | — |
| batch_16_pages / FULL / conservative-psow-0 | 1.025 / 1.012 | 1.059 / 1.040 | 4.7 / -2.4 | 242.313 / 254.924 | 256.673 / 265.224 | 478.8 / 478.8 → 478.9 / 478.9 | — |
| growing_wal_300_commits / FULL / conservative-psow-0 | 1.051 / 0.975 | 1.040 / 1.034 | 32.2 / -13.4 | 655.878 / 560.798 | 682.282 / 579.605 | 84.9 / 84.9 → 84.9 / 84.9 | — |
| growing_wal_3000_commits / FULL / conservative-psow-0 | 1.023 / 1.154 | 1.051 / 1.131 | -4.7 / 24.5 | 5,520.865 / 5,921.382 | 5,802.783 / 6,698.608 | 80.5 / 80.5 → 80.5 / 80.5 | — |

### m4-btree

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| insert_3000_single_transaction / NORMAL | 1.650 / 1.444 | 1.392 / 1.301 | -11.7 / 6.5 | 3.754 / 3.942 | 5.225 / 5.128 | 85.6 / 85.6 → 85.6 / 85.6 | — |
| insert_3000_single_transaction / FULL | 1.210 / 1.199 | 1.210 / 1.129 | 2.0 / 18.1 | 7.621 / 8.065 | 9.222 / 9.108 | 85.6 / 85.6 → 85.6 / 85.6 | — |
| rowid_random_seek_copy_payload | 1.704 / 1.280 | 1.335 / 1.321 | -21.8 / 5.6 | 9.020 / 8.726 | 12.040 / 11.527 | 96.0 / 96.0 → 96.0 / 96.0 | — |
| cursor_scan_copy_payload | 5.501 / 5.098 | 4.219 / 4.486 | -7.5 / -4.7 | 1.477 / 1.322 | 6.233 / 5.931 | 96.1 / 96.1 → 96.1 / 96.1 | — |
| rowid_random_seek_owned_native_control | 1.623 / 1.190 | 1.194 / 1.187 | -25.6 / 3.6 | 9.935 / 9.809 | 11.859 / 11.639 | 96.0 / 96.0 → 96.0 / 96.0 | — |
| cursor_scan_owned_native_control | 2.379 / 2.613 | 2.487 / 2.315 | -3.8 / -2.0 | 2.499 / 2.611 | 6.213 / 6.043 | 96.1 / 96.1 → 96.1 / 96.1 | — |

### m4-indexes

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| integer_index_random_prefix_seek_copy_record | 1.504 / 1.523 | 1.585 / 1.519 | 3.2 / -0.8 | 0.700 / 0.700 | 1.109 / 1.063 | 32.0 / 32.0 → 32.0 / 32.0 | — |

### m4-indexes-owned

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| integer_index_owned_native_control | 1.387 / 1.408 | 1.365 / 1.403 | 0.1 / 1.0 | 0.792 / 0.784 | 1.081 / 1.100 | 32.0 / 32.0 → 32.0 / 32.0 | — |

### m5-prepare

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| aliased_expression / held_read / string | 1.045 / 1.110 | 1.204 / 1.063 | 6.5 / -4.5 | 2.570 / 2.609 | 3.094 / 2.774 | 1,552.0 / 1,552.0 → 1,552.0 / 1,552.0 | <1.2× |
| aliased_expression / held_read / preencoded_utf8 | 1.066 / 1.123 | 1.212 / 1.143 | 5.5 / 0.7 | 2.518 / 2.617 | 3.051 / 2.991 | 1,640.0 / 1,640.0 → 1,640.0 / 1,640.0 | <1.2× |
| aliased_expression / autocommit / string | 1.001 / 1.028 | 1.103 / 1.026 | 1.4 / -1.5 | 2.534 / 2.600 | 2.795 / 2.668 | 1,552.0 / 1,552.0 → 1,552.0 / 1,552.0 | — |
| aliased_expression / autocommit / preencoded_utf8 | 1.050 / 1.085 | 1.172 / 1.094 | 3.3 / -1.5 | 2.523 / 2.615 | 2.955 / 2.860 | 1,640.0 / 1,640.0 → 1,640.0 / 1,640.0 | — |
| unaliased_expression / held_read / string | 1.022 / 1.093 | 1.240 / 1.077 | 13.0 / -1.6 | 2.349 / 2.373 | 2.913 / 2.557 | 1,512.0 / 1,512.0 → 1,512.0 / 1,512.0 | <1.2× |
| unaliased_expression / held_read / preencoded_utf8 | 1.063 / 1.109 | 1.330 / 1.110 | 17.1 / 0.3 | 2.321 / 2.395 | 3.087 / 2.659 | 1,568.0 / 1,568.0 → 1,568.0 / 1,568.0 | <1.2× |
| unaliased_expression / autocommit / string | 1.022 / 1.034 | 1.244 / 1.049 | 13.2 / 0.9 | 2.366 / 2.380 | 2.943 / 2.496 | 1,512.0 / 1,512.0 → 1,512.0 / 1,512.0 | <1.2× |
| unaliased_expression / autocommit / preencoded_utf8 | 1.065 / 1.097 | 1.272 / 1.101 | 12.2 / 0.7 | 2.366 / 2.414 | 3.009 / 2.657 | 1,568.0 / 1,568.0 → 1,568.0 / 1,568.0 | <1.2× |
| table_point_query / held_read / string | 1.525 / 1.576 | 1.755 / 1.663 | 15.6 / 4.2 | 3.305 / 3.183 | 5.801 / 5.292 | 2,592.0 / 2,592.0 → 2,592.0 / 2,592.0 | <1.6× |
| table_point_query / held_read / preencoded_utf8 | 1.667 / 1.653 | 1.742 / 1.682 | 3.9 / 0.5 | 3.191 / 3.161 | 5.559 / 5.316 | 2,696.0 / 2,696.0 → 2,696.0 / 2,696.0 | — |
| table_point_query / autocommit / string | 1.508 / 1.557 | 1.637 / 1.566 | 5.9 / 0.3 | 3.196 / 3.211 | 5.233 / 5.028 | 2,592.0 / 2,592.0 → 2,592.0 / 2,592.0 | <1.6× |
| table_point_query / autocommit / preencoded_utf8 | 1.618 / 1.659 | 1.695 / 1.637 | 1.7 / -1.7 | 3.161 / 3.197 | 5.359 / 5.233 | 2,696.0 / 2,696.0 → 2,696.0 / 2,696.0 | — |
| wide_projection_16 / held_read / string | 1.461 / 1.454 | 1.573 / 1.460 | 7.3 / 0.1 | 14.857 / 15.003 | 23.371 / 21.910 | 9,656.0 / 9,656.0 → 9,656.0 / 9,656.0 | — |
| wide_projection_16 / held_read / preencoded_utf8 | 1.508 / 1.501 | 1.602 / 1.493 | 6.2 / -0.5 | 14.953 / 15.039 | 23.951 / 22.453 | 10,352.0 / 10,352.0 → 10,352.0 / 10,352.0 | <1.6× |
| wide_projection_16 / autocommit / string | 1.453 / 1.457 | 1.565 / 1.439 | 7.3 / -1.2 | 14.921 / 15.007 | 23.355 / 21.591 | 9,656.0 / 9,656.0 → 9,656.0 / 9,656.0 | — |
| wide_projection_16 / autocommit / preencoded_utf8 | 1.492 / 1.497 | 1.599 / 1.504 | 6.9 / -0.5 | 14.946 / 14.869 | 23.904 / 22.360 | 10,352.0 / 10,352.0 → 10,352.0 / 10,352.0 | — |
| named_projection_16 / held_read / string | 1.450 / 1.461 | 1.569 / 1.449 | 6.2 / -0.8 | 15.505 / 15.823 | 24.331 / 22.929 | 10,312.0 / 10,312.0 → 10,312.0 / 10,312.0 | — |
| named_projection_16 / held_read / preencoded_utf8 | 1.473 / 1.487 | 1.609 / 1.478 | 6.8 / -1.2 | 15.536 / 15.752 | 24.995 / 23.281 | 11,040.0 / 11,040.0 → 11,040.0 / 11,040.0 | <1.6× |
| named_projection_16 / autocommit / string | 1.433 / 1.441 | 1.547 / 1.454 | 7.1 / -1.5 | 15.701 / 15.581 | 24.291 / 22.649 | 10,312.0 / 10,312.0 → 10,312.0 / 10,312.0 | — |
| named_projection_16 / autocommit / preencoded_utf8 | 1.475 / 1.471 | 1.599 / 1.498 | 7.1 / -1.2 | 15.690 / 15.521 | 25.095 / 23.256 | 11,040.0 / 11,040.0 → 11,040.0 / 11,040.0 | — |
| named_projection_64 / held_read / string | 0.739 / 0.755 | 0.796 / 0.796 | 6.7 / 9.2 | 26.581 / 27.759 | 21.162 / 22.090 | 46,104.0 / 46,104.0 → 46,104.0 / 46,104.0 | — |
| named_projection_64 / held_read / preencoded_utf8 | 0.749 / 0.765 | 0.810 / 0.811 | 6.1 / 10.6 | 26.437 / 28.016 | 21.406 / 22.730 | 48,848.0 / 48,848.0 → 48,848.0 / 48,848.0 | — |
| named_projection_64 / autocommit / string | 0.742 / 0.756 | 0.798 / 0.779 | 6.0 / 4.5 | 26.532 / 27.128 | 21.173 / 21.136 | 46,104.0 / 46,104.0 → 46,104.0 / 46,104.0 | — |
| named_projection_64 / autocommit / preencoded_utf8 | 0.744 / 0.754 | 0.814 / 0.763 | 7.9 / 1.7 | 26.541 / 26.806 | 21.596 / 20.463 | 48,848.0 / 48,848.0 → 48,848.0 / 48,848.0 | — |
| table_query_24_indexes / held_read / string | 1.867 / 1.787 | 1.853 / 1.810 | 0.7 / 3.2 | 4.451 / 4.519 | 8.249 / 8.181 | 12,784.0 / 12,784.0 → 12,784.0 / 12,784.0 | — |
| table_query_24_indexes / held_read / preencoded_utf8 | 1.897 / 1.901 | 1.919 / 1.842 | 1.5 / 0.7 | 4.424 / 4.541 | 8.489 / 8.365 | 12,960.0 / 12,960.0 → 12,960.0 / 12,960.0 | — |
| table_query_24_indexes / autocommit / string | 1.835 / 1.798 | 1.831 / 1.906 | 1.5 / 7.0 | 4.488 / 4.542 | 8.220 / 8.655 | 12,784.0 / 12,784.0 → 12,784.0 / 12,784.0 | — |
| table_query_24_indexes / autocommit / preencoded_utf8 | 1.883 / 1.826 | 1.906 / 1.855 | 2.4 / 3.7 | 4.448 / 4.535 | 8.479 / 8.414 | 12,960.0 / 12,960.0 → 12,960.0 / 12,960.0 | — |
| first_statement_long_tail / held_read / string | 1.236 / 1.265 | 1.322 / 1.293 | 7.1 / 4.4 | 0.878 / 0.868 | 1.161 / 1.123 | 1,552.0 / 1,552.0 → 1,552.0 / 1,552.0 | — |
| first_statement_long_tail / held_read / preencoded_utf8 | 1.055 / 1.041 | 1.111 / 1.097 | 3.8 / 5.9 | 0.879 / 0.879 | 0.977 / 0.965 | 1,672.6 / 1,672.6 → 1,672.6 / 1,672.6 | — |
| first_statement_long_tail / autocommit / string | 1.231 / 1.264 | 1.316 / 1.312 | 3.0 / 3.2 | 0.878 / 0.859 | 1.156 / 1.127 | 1,552.0 / 1,552.0 → 1,552.0 / 1,552.0 | — |
| first_statement_long_tail / autocommit / preencoded_utf8 | 1.047 / 1.082 | 1.145 / 1.054 | 5.0 / -0.5 | 0.855 / 0.884 | 0.979 / 0.932 | 1,672.6 / 1,672.6 → 1,672.6 / 1,672.6 | — |
| first_statement_late_unicode_tail / held_read / string | 1.237 / 1.254 | 1.355 / 1.306 | 6.9 / 1.4 | 0.873 / 0.842 | 1.183 / 1.100 | 1,552.0 / 1,552.0 → 1,552.0 / 1,552.0 | — |
| first_statement_late_unicode_tail / held_read / preencoded_utf8 | 1.051 / 1.051 | 1.196 / 1.082 | 8.4 / 2.9 | 0.840 / 0.861 | 1.004 / 0.932 | 1,672.6 / 1,672.6 → 1,672.6 / 1,672.6 | — |
| first_statement_late_unicode_tail / autocommit / string | 1.274 / 1.289 | 1.314 / 1.307 | 4.0 / 0.4 | 0.887 / 0.852 | 1.165 / 1.114 | 1,552.0 / 1,552.0 → 1,552.0 / 1,552.0 | — |
| first_statement_late_unicode_tail / autocommit / preencoded_utf8 | 1.050 / 1.089 | 1.132 / 1.066 | 4.0 / 2.9 | 0.849 / 0.898 | 0.961 / 0.957 | 1,672.6 / 1,672.6 → 1,672.6 / 1,672.6 | — |
| first_statement_long_tail_read_sql / held_read / string / full SQL materialized | 1.261 / 1.290 | 1.379 / 1.285 | 5.2 / 1.5 | 0.846 / 0.871 | 1.167 / 1.119 | 1,552.0 / 1,552.0 → 1,552.0 / 1,552.0 | — |
| first_statement_long_tail_read_sql / held_read / preencoded_utf8 / full SQL materialized | 1.043 / 1.071 | 1.143 / 1.099 | 5.4 / 4.3 | 0.853 / 0.867 | 0.975 / 0.953 | 1,672.6 / 1,672.6 → 1,672.6 / 1,672.6 | — |
| first_statement_long_tail_read_sql / autocommit / string / full SQL materialized | 1.283 / 1.239 | 1.305 / 1.271 | 0.6 / 2.2 | 0.872 / 0.879 | 1.139 / 1.117 | 1,552.0 / 1,552.0 → 1,552.0 / 1,552.0 | — |
| first_statement_long_tail_read_sql / autocommit / preencoded_utf8 / full SQL materialized | 1.066 / 1.076 | 1.140 / 1.092 | 4.8 / 3.4 | 0.864 / 0.881 | 0.985 / 0.962 | 1,672.6 / 1,672.6 → 1,672.6 / 1,672.6 | — |
| first_statement_quoted_semicolon_tail / held_read / string | 1.612 / 1.650 | 1.652 / 1.719 | -2.4 / -1.1 | 0.607 / 0.575 | 1.002 / 0.989 | 1,440.0 / 1,440.0 → 1,440.0 / 1,440.0 | — |
| first_statement_quoted_semicolon_tail / held_read / preencoded_utf8 | 1.313 / 1.427 | 1.483 / 1.383 | 0.7 / 0.2 | 0.583 / 0.610 | 0.864 / 0.844 | 1,560.4 / 1,560.4 → 1,560.4 / 1,560.4 | — |
| first_statement_quoted_semicolon_tail / autocommit / string | 1.589 / 1.757 | 1.662 / 1.638 | -1.9 / -6.7 | 0.604 / 0.588 | 1.003 / 0.963 | 1,440.0 / 1,440.0 → 1,440.0 / 1,440.0 | — |
| first_statement_quoted_semicolon_tail / autocommit / preencoded_utf8 | 1.332 / 1.437 | 1.347 / 1.395 | -0.0 / -2.8 | 0.624 / 0.593 | 0.841 / 0.827 | 1,560.4 / 1,560.4 → 1,560.4 / 1,560.4 | — |

### m6-execution

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| prepared_expression_held_read | 1.696 / 2.721 | 1.689 / 1.622 | 1.8 / -39.1 | 3.196 / 3.289 | 5.399 / 5.334 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| prepared_expression_autocommit | 1.675 / 2.695 | 1.674 / 1.636 | 1.1 / -39.3 | 3.228 / 3.279 | 5.404 / 5.364 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| prepared_primary_key_lookup | 1.353 / 1.355 | 1.294 / 1.401 | -3.8 / -4.3 | 5.276 / 4.876 | 6.827 / 6.831 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| prepared_narrow_scan_ordered | 1.387 / 1.393 | 1.347 / 1.344 | 3.3 / -3.1 | 1.015 / 0.984 | 1.366 / 1.323 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| prepared_narrow_scan_unordered | 1.398 / 1.360 | 1.328 / 1.352 | 1.7 / -2.5 | 1.016 / 0.977 | 1.349 / 1.320 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| prepared_wide_projection_scan_unordered | 0.880 / 0.892 | 0.865 / 0.915 | 0.6 / 1.3 | 3.714 / 3.630 | 3.214 / 3.322 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| sparse_parameter_name_and_index | 0.491 / 0.478 | 0.507 / 0.464 | 7.4 / -6.6 | 0.390 / 0.397 | 0.198 / 0.184 | 0.0 / 0.0 → 0.0 / 0.0 | — |

### m7-dml

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| strict_checked_generated_unique_insert / NORMAL | 2.251 / 2.504 | 2.506 / 2.266 | 5.1 / -6.4 | 1.091 / 1.080 | 2.735 / 2.448 | 51.0 / 51.0 → 51.0 / 51.0 | — |
| after_insert_trigger_audit / NORMAL | 2.697 / 2.893 | 3.191 / 2.697 | 12.7 / 0.6 | 1.968 / 2.096 | 6.279 / 5.651 | 49.9 / 49.9 → 49.9 / 49.9 | — |
| indexed_update_same_rowid / NORMAL | 2.663 / 2.692 | 3.001 / 2.507 | 6.4 / -0.9 | 1.160 / 1.207 | 3.480 / 3.026 | 3.5 / 3.5 → 3.5 / 3.5 | — |
| indexed_update_changed_rowid / NORMAL | 2.687 / 2.583 | 2.922 / 2.718 | 9.3 / 2.5 | 1.472 / 1.492 | 4.301 / 4.054 | 3.4 / 3.4 → 3.4 / 3.4 | — |
| foreign_key_parent_lookup_insert / NORMAL | 2.238 / 2.071 | 2.132 / 1.966 | -7.0 / -5.9 | 0.417 / 0.412 | 0.890 / 0.811 | 36.8 / 36.8 → 36.8 / 36.8 | — |
| indexed_update_interior_pages / NORMAL | 2.165 / 2.231 | 2.188 / 2.096 | 3.0 / -5.3 | 23.189 / 22.871 | 50.728 / 47.932 | 94.8 / 94.8 → 94.8 / 94.8 | — |
| indexed_update_moving_rowids / NORMAL | 2.422 / 2.573 | 2.544 / 2.418 | 2.2 / -2.3 | 31.047 / 31.938 | 78.971 / 77.213 | 182.2 / 182.2 → 182.2 / 182.2 | — |
| indexed_update_all_values_changed / NORMAL | 3.443 / 3.085 | 3.087 / 2.709 | -3.4 / -4.9 | 1.184 / 1.213 | 3.657 / 3.287 | 3.5 / 3.5 → 3.5 / 3.5 | — |
| indexed_update_interior_all_values_changed / NORMAL | 2.783 / 2.889 | 2.799 / 2.760 | 1.8 / -5.3 | 24.467 / 24.321 | 68.470 / 67.131 | 153.0 / 153.0 → 153.0 / 153.0 | — |
| update_with_unaffected_index / NORMAL | 2.865 / 3.063 | 2.885 / 2.977 | -2.0 / 4.0 | 0.724 / 0.654 | 2.088 / 1.947 | 2.8 / 2.8 → 2.8 / 2.8 | — |

### m7-dml-long

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| indexed_update_same_rowid / NORMAL | 2.660 / 2.705 | 2.751 / 2.554 | -1.7 / -4.3 | 127.811 / 136.737 | 351.596 / 349.263 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| indexed_update_changed_rowid / NORMAL | 2.374 / 2.410 | 2.296 / 2.242 | -3.4 / -5.1 | 178.793 / 180.928 | 410.568 / 405.647 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| indexed_update_interior_pages / NORMAL | 2.581 / 2.630 | 2.611 / 2.564 | 0.1 / -2.3 | 180.422 / 182.756 | 471.149 / 468.514 | 97.4 / 97.4 → 97.4 / 97.4 | — |
| indexed_update_moving_rowids / NORMAL | 2.222 / 2.201 | 2.252 / 2.148 | -2.2 / -2.1 | 257.614 / 267.594 | 580.070 / 574.856 | 225.3 / 225.3 → 225.3 / 225.3 | — |
| indexed_update_all_values_changed / NORMAL | 2.651 / 2.672 | 2.698 / 2.612 | -2.2 / -2.9 | 130.337 / 135.399 | 351.607 / 353.600 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| indexed_update_interior_all_values_changed / NORMAL | 2.679 / 2.689 | 2.688 / 2.665 | -0.9 / -1.3 | 181.335 / 183.660 | 487.455 / 489.494 | 104.8 / 104.8 → 104.8 / 104.8 | — |
| update_with_unaffected_index / NORMAL | 2.600 / 3.025 | 2.735 / 2.488 | -5.5 / -18.3 | 64.371 / 71.477 | 176.075 / 177.820 | 0.0 / 0.0 → 0.0 / 0.0 | — |

### m7-maintenance

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| blob_write_32_bytes_in_64k / NORMAL | 2.222 / 1.985 | 2.649 / 2.885 | 10.2 / 54.8 | 0.058 / 0.068 | 0.154 / 0.195 | 9.4 / 9.4 → 9.4 / 9.4 | — |
| add_nullable_column_128_rows / NORMAL | 0.989 / 0.914 | 1.107 / 1.121 | 3.8 / 26.8 | 1.266 / 1.303 | 1.402 / 1.460 | 26,300.0 / 26,300.0 → 26,516.0 / 26,516.0 | <1× |
| add_nullable_column_1000_rows / NORMAL | 0.673 / 0.646 | 0.701 / 0.726 | 0.5 / 12.0 | 1.150 / 1.100 | 0.806 / 0.799 | 26,300.0 / 26,300.0 → 26,516.0 / 26,516.0 | — |
| create_index_with_two_existing_indexes / NORMAL | 1.291 / 1.293 | 1.311 / 1.315 | -6.2 / 11.1 | 0.412 / 0.417 | 0.540 / 0.548 | 213,992.0 / 213,992.0 → 213,992.0 / 213,992.0 | — |
| create_index_shuffled_keys / NORMAL | 1.458 / 1.260 | 1.229 / 1.054 | -5.8 / 6.2 | 0.487 / 0.535 | 0.599 / 0.563 | 214,032.0 / 214,032.0 → 214,032.0 / 214,032.0 | — |

### sql

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| prepare_finalize / NORMAL | 1.113 / 1.101 | 0.987 / 1.002 | -2.0 / -4.4 | 6.055 / 5.918 | 5.978 / 5.932 | 1,512.0 / 1,512.0 → 1,512.0 / 1,512.0 | — |
| prepared_primary_key_lookup / NORMAL | 1.449 / 2.219 | 1.489 / 1.476 | 2.2 / -35.0 | 4.776 / 4.794 | 7.112 / 7.077 | 0.2 / 0.2 → 0.2 / 0.2 | — |
| batched_insert / NORMAL | 1.240 / 1.501 | 1.299 / 1.263 | 6.2 / -4.1 | 3.125 / 3.025 | 4.060 / 3.820 | 27.4 / 27.4 → 27.4 / 27.4 | — |
| batched_insert / FULL | 1.043 / 1.429 | 1.179 / 1.118 | -2.6 / -21.5 | 5.739 / 4.641 | 6.765 / 5.190 | 27.4 / 27.4 → 27.4 / 27.4 | — |
| single_insert_commits / NORMAL | 1.434 / 1.603 | 1.570 / 1.394 | 8.0 / 11.9 | 5.181 / 4.962 | 8.133 / 6.918 | 87.5 / 87.5 → 87.6 / 87.6 | — |
| single_insert_commits / FULL | 1.138 / 1.320 | 1.198 / 1.262 | 4.2 / 40.3 | 155.995 / 167.958 | 186.945 / 211.983 | 87.5 / 87.5 → 87.6 / 87.6 | — |

### queries

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| scan / prepare | 2.179 / 2.012 | 2.151 / 2.276 | -4.2 / 5.2 | 1.059 / 1.038 | 2.278 / 2.363 | 2,432.0 / 2,432.0 → 2,432.0 / 2,432.0 | — |
| scan / execute | 0.998 / 1.010 | 1.008 / 1.002 | 1.3 / -0.5 | 4.168 / 4.160 | 4.201 / 4.169 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| aggregate / prepare | 3.537 / 3.342 | 3.503 / 3.722 | -4.7 / 7.2 | 2.057 / 2.022 | 7.208 / 7.524 | 6,880.0 / 6,880.0 → 6,880.0 / 6,880.0 | — |
| aggregate / execute | 1.703 / 1.640 | 1.661 / 1.685 | -0.7 / 0.6 | 1.551 / 1.496 | 2.576 / 2.522 | 26,704.0 / 26,704.0 → 26,704.0 / 26,704.0 | — |
| sort_top100 / prepare | 2.639 / 2.494 | 2.499 / 2.710 | -6.2 / 8.5 | 1.606 / 1.598 | 4.013 / 4.330 | 4,352.0 / 4,352.0 → 4,352.0 / 4,352.0 | — |
| sort_top100 / execute | 2.250 / 2.219 | 2.242 / 2.267 | -0.8 / 0.3 | 2.384 / 2.368 | 5.345 / 5.367 | 23,384.0 / 23,384.0 → 23,384.0 / 23,384.0 | — |
| join / prepare | 5.486 / 5.153 | 5.212 / 5.637 | -6.5 / 7.8 | 2.084 / 2.049 | 10.860 / 11.551 | 12,880.0 / 12,880.0 → 12,880.0 / 12,880.0 | — |
| join / execute | 3.413 / 3.372 | 3.382 / 3.499 | 1.4 / 1.3 | 0.818 / 0.786 | 2.766 / 2.749 | 131,056.0 / 131,056.0 → 131,056.0 / 131,056.0 | — |
| left_join / prepare | 3.949 / 3.891 | 4.099 / 4.206 | 1.6 / 2.5 | 1.716 / 1.696 | 7.032 / 7.132 | 7,472.0 / 7,472.0 → 7,472.0 / 7,472.0 | — |
| left_join / execute | 3.139 / 3.365 | 3.566 / 3.189 | 14.2 / -3.6 | 0.093 / 0.095 | 0.333 / 0.302 | 17,776.0 / 17,776.0 → 17,776.0 / 17,776.0 | — |
| full_join / prepare | 3.097 / 3.051 | 3.118 / 3.234 | -0.0 / 4.9 | 2.136 / 2.151 | 6.659 / 6.955 | 7,448.0 / 7,448.0 → 7,448.0 / 7,448.0 | — |
| full_join / execute | 1.332 / 1.382 | 1.334 / 1.403 | 2.1 / 0.1 | 4.946 / 4.525 | 6.599 / 6.349 | 1,941,616.0 / 1,941,616.0 → 1,941,616.0 / 1,941,616.0 | — |
| distinct_collation / prepare | 2.540 / 2.386 | 2.424 / 2.692 | -7.0 / 8.9 | 1.401 / 1.363 | 3.397 / 3.669 | 3,960.0 / 3,960.0 → 3,960.0 / 3,960.0 | — |
| distinct_collation / execute | 0.998 / 0.988 | 0.992 / 1.062 | -1.5 / 1.0 | 6.815 / 6.435 | 6.759 / 6.836 | 187,352.0 / 187,352.0 → 187,352.0 / 187,352.0 | <1× |
| covering_range / prepare | 2.902 / 2.739 | 2.654 / 2.964 | -6.7 / 8.8 | 2.247 / 2.172 | 5.962 / 6.439 | 5,392.0 / 5,392.0 → 5,392.0 / 5,392.0 | — |
| covering_range / execute | 2.636 / 2.639 | 2.650 / 2.587 | 1.1 / 1.4 | 0.056 / 0.057 | 0.147 / 0.148 | 5,832.0 / 5,832.0 → 5,832.0 / 5,832.0 | — |
| expression_index / prepare | 2.909 / 2.635 | 2.704 / 3.014 | -4.8 / 11.3 | 1.434 / 1.379 | 3.877 / 4.155 | 3,856.0 / 3,856.0 → 3,856.0 / 3,856.0 | — |
| expression_index / execute | 2.447 / 2.381 | 2.521 / 2.465 | 5.5 / 3.0 | 0.160 / 0.158 | 0.402 / 0.390 | 9,704.0 / 9,704.0 → 9,704.0 / 9,704.0 | — |
| partial_index / prepare | 3.022 / 2.813 | 2.906 / 3.102 | -5.4 / 8.4 | 1.632 / 1.596 | 4.743 / 4.952 | 4,568.0 / 4,568.0 → 4,568.0 / 4,568.0 | — |
| partial_index / execute | 2.361 / 2.359 | 2.245 / 2.282 | -4.0 / -2.6 | 0.490 / 0.486 | 1.101 / 1.109 | 4,336.0 / 4,336.0 → 4,336.0 / 4,336.0 | — |
| or_in / prepare | 2.891 / 2.693 | 2.688 / 2.887 | -3.1 / 9.0 | 2.636 / 2.563 | 7.087 / 7.399 | 7,776.0 / 7,776.0 → 7,776.0 / 7,776.0 | — |
| or_in / execute | 2.908 / 2.950 | 2.885 / 2.833 | -1.2 / -4.3 | 0.354 / 0.351 | 1.023 / 0.994 | 29,104.0 / 29,104.0 → 29,104.0 / 29,104.0 | — |
| correlated_subquery / prepare | 3.952 / 3.636 | 3.745 / 3.938 | -3.8 / 6.5 | 2.449 / 2.406 | 9.172 / 9.475 | 9,512.0 / 9,512.0 → 9,512.0 / 9,512.0 | — |
| correlated_subquery / execute | 2.917 / 2.861 | 2.771 / 2.814 | -3.7 / -4.2 | 1.170 / 1.156 | 3.243 / 3.252 | 236,816.0 / 236,816.0 → 236,816.0 / 236,816.0 | — |
| derived_table / prepare | 3.493 / 3.475 | 3.439 / 3.573 | -0.8 / 2.5 | 3.436 / 3.378 | 11.815 / 12.072 | 11,640.0 / 11,640.0 → 11,640.0 / 11,640.0 | — |
| derived_table / execute | 2.557 / 2.532 | 2.442 / 2.468 | -5.6 / -4.2 | 1.027 / 1.026 | 2.508 / 2.533 | 34,992.0 / 34,992.0 → 34,992.0 / 34,992.0 | — |
| union_all / prepare | 3.918 / 3.615 | 3.736 / 4.044 | -6.3 / 8.5 | 1.642 / 1.616 | 6.136 / 6.536 | 8,248.0 / 8,248.0 → 8,248.0 / 8,248.0 | — |
| union_all / execute | 3.784 / 3.805 | 4.463 / 4.036 | 14.4 / 3.8 | 0.069 / 0.070 | 0.307 / 0.282 | 8,616.0 / 8,616.0 → 8,616.0 / 8,616.0 | — |
| intersect / prepare | 3.308 / 3.237 | 3.128 / 3.286 | -4.4 / 2.2 | 2.698 / 2.662 | 8.439 / 8.747 | 11,072.0 / 11,072.0 → 11,072.0 / 11,072.0 | — |
| intersect / execute | 0.780 / 0.765 | 0.754 / 0.762 | 1.4 / -1.6 | 0.753 / 0.719 | 0.568 / 0.548 | 23,040.0 / 23,040.0 → 23,040.0 / 23,040.0 | — |
| cte_materialized / prepare | 2.804 / 2.754 | 2.840 / 2.969 | -1.1 / 4.2 | 5.236 / 5.111 | 14.871 / 15.172 | 18,728.0 / 18,728.0 → 18,728.0 / 18,728.0 | — |
| cte_materialized / execute | 1.434 / 1.349 | 1.268 / 1.319 | -0.7 / -3.4 | 2.333 / 2.179 | 2.958 / 2.873 | 69,552.0 / 69,552.0 → 69,552.0 / 69,552.0 | — |
| recursive_cte / prepare | 4.174 / 4.115 | 3.966 / 4.220 | -2.5 / 4.0 | 2.764 / 2.724 | 10.964 / 11.495 | 14,040.0 / 14,040.0 → 14,040.0 / 14,040.0 | — |
| recursive_cte / execute | 1.650 / 1.733 | 1.684 / 1.795 | -2.6 / -2.7 | 0.675 / 0.640 | 1.137 / 1.149 | 69,616.0 / 69,616.0 → 69,616.0 / 69,616.0 | — |
| window_rank / prepare | 1.767 / 1.763 | 1.663 / 1.864 | -1.6 / 6.8 | 4.309 / 4.141 | 7.165 / 7.717 | 6,720.0 / 6,720.0 → 6,720.0 / 6,720.0 | — |
| window_rank / execute | 1.238 / 1.179 | 1.359 / 1.262 | 3.4 / -7.0 | 6.695 / 6.570 | 9.101 / 8.291 | 1,262,808.0 / 1,262,808.0 → 1,262,808.0 / 1,262,808.0 | — |
| window_frame / prepare | 1.954 / 1.957 | 1.856 / 2.059 | -2.0 / 7.2 | 3.911 / 3.764 | 7.260 / 7.751 | 7,312.0 / 7,312.0 → 7,312.0 / 7,312.0 | <2× |
| window_frame / execute | 1.162 / 1.198 | 1.144 / 1.236 | -3.7 / -5.0 | 0.413 / 0.391 | 0.473 / 0.484 | 54,808.0 / 54,808.0 → 54,808.0 / 54,808.0 | <1.2× |

### builtins

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| core_text / prepare | 2.628 / 2.779 | 2.745 / 2.715 | 4.6 / 0.6 | 1.697 / 1.701 | 4.657 / 4.618 | 6,280.0 / 6,280.0 → 6,280.0 / 6,280.0 | — |
| core_text / execute | 1.541 / 1.480 | 1.570 / 1.649 | 1.1 / 8.0 | 10.519 / 10.639 | 16.515 / 17.547 | 196,608.0 / 196,608.0 → 196,608.0 / 196,608.0 | <1.6× |
| core_numeric / prepare | 2.629 / 2.779 | 2.816 / 2.897 | 4.0 / 6.3 | 1.940 / 1.933 | 5.464 / 5.599 | 6,264.0 / 6,264.0 → 6,264.0 / 6,264.0 | — |
| core_numeric / execute | 1.229 / 1.321 | 1.244 / 1.312 | -0.6 / -1.8 | 11.713 / 11.084 | 14.571 / 14.545 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| concat / prepare | 2.264 / 2.451 | 2.299 / 2.504 | 1.8 / 2.5 | 1.286 / 1.270 | 2.956 / 3.179 | 3,704.0 / 3,704.0 → 3,704.0 / 3,704.0 | — |
| concat / execute | 1.745 / 1.851 | 1.943 / 1.935 | 2.0 / 3.4 | 5.500 / 5.495 | 10.685 / 10.633 | 212,992.0 / 212,992.0 → 212,992.0 / 212,992.0 | — |
| unicode / prepare | 3.111 / 3.239 | 3.337 / 3.351 | 5.5 / 4.1 | 1.690 / 1.687 | 5.638 / 5.653 | 6,552.0 / 6,552.0 → 6,552.0 / 6,552.0 | — |
| unicode / execute | 2.304 / 2.255 | 2.318 / 2.298 | 1.2 / 1.4 | 7.233 / 7.187 | 16.764 / 16.513 | 328,096.0 / 328,096.0 → 328,096.0 / 328,096.0 | — |
| format_integer / prepare | 2.304 / 2.518 | 2.436 / 2.544 | 3.3 / 0.5 | 1.167 / 1.155 | 2.845 / 2.938 | 3,592.0 / 3,592.0 → 3,592.0 / 3,592.0 | — |
| format_integer / execute | 2.054 / 2.118 | 2.242 / 2.133 | 11.1 / 0.2 | 7.768 / 7.385 | 17.418 / 15.750 | 163,840.0 / 163,840.0 → 163,840.0 / 163,840.0 | — |
| format_real / prepare | 2.248 / 2.408 | 2.354 / 2.385 | 3.1 / -1.1 | 1.470 / 1.452 | 3.460 / 3.462 | 3,880.0 / 3,880.0 → 3,880.0 / 3,880.0 | — |
| format_real / execute | 2.393 / 2.634 | 2.749 / 2.486 | 5.9 / -0.6 | 7.621 / 7.944 | 20.948 / 19.751 | 110,024.0 / 110,024.0 → 110,024.0 / 110,024.0 | — |
| date_parse / prepare | 2.274 / 2.518 | 2.348 / 2.389 | 2.5 / -2.6 | 1.802 / 1.778 | 4.230 / 4.247 | 5,776.0 / 5,776.0 → 5,776.0 / 5,776.0 | — |
| date_parse / execute | 1.933 / 2.133 | 1.946 / 1.967 | 1.8 / -8.0 | 12.430 / 12.233 | 24.194 / 24.057 | 393,216.0 / 393,216.0 → 393,216.0 / 393,216.0 | — |
| date_format / prepare | 2.166 / 2.325 | 2.171 / 2.234 | 2.8 / -4.4 | 1.541 / 1.516 | 3.346 / 3.386 | 4,536.0 / 4,536.0 → 4,536.0 / 4,536.0 | — |
| date_format / execute | 1.323 / 1.460 | 1.357 / 1.404 | 4.9 / -4.2 | 21.874 / 20.931 | 29.694 / 29.376 | 390,480.0 / 390,480.0 → 390,480.0 / 390,480.0 | — |
| date_diff / prepare | 2.298 / 2.477 | 2.361 / 2.496 | 3.1 / -0.7 | 1.538 / 1.488 | 3.632 / 3.714 | 5,200.0 / 5,200.0 → 5,200.0 / 5,200.0 | — |
| date_diff / execute | 2.073 / 2.042 | 2.038 / 2.044 | -0.8 / 0.6 | 3.737 / 3.747 | 7.618 / 7.661 | 632.0 / 632.0 → 632.0 / 632.0 | — |
| json_text_extract / prepare | 2.462 / 2.665 | 2.542 / 2.704 | 3.6 / 0.2 | 1.352 / 1.306 | 3.438 / 3.533 | 3,992.0 / 3,992.0 → 3,992.0 / 3,992.0 | — |
| json_text_extract / execute | 2.368 / 2.495 | 2.589 / 2.447 | 1.0 / -0.2 | 14.527 / 15.278 | 37.615 / 37.392 | 467,440.0 / 467,440.0 → 467,440.0 / 467,440.0 | — |
| jsonb_extract / prepare | 2.513 / 2.739 | 2.563 / 2.607 | 2.7 / -2.6 | 1.327 / 1.306 | 3.401 / 3.405 | 4,016.0 / 4,016.0 → 4,016.0 / 4,016.0 | — |
| jsonb_extract / execute | 2.097 / 2.261 | 2.330 / 2.173 | 3.5 / 3.9 | 8.260 / 8.910 | 19.248 / 19.365 | 278,528.0 / 278,528.0 → 278,528.0 / 278,528.0 | — |
| json_operators / prepare | 2.129 / 2.248 | 2.097 / 2.186 | -1.6 / -2.4 | 1.237 / 1.210 | 2.593 / 2.645 | 3,944.0 / 3,944.0 → 3,944.0 / 3,944.0 | — |
| json_operators / execute | 2.321 / 2.553 | 2.592 / 2.479 | 2.1 / 0.4 | 16.692 / 17.340 | 43.264 / 42.978 | 1,171,952.0 / 1,171,952.0 → 1,171,952.0 / 1,171,952.0 | — |
| json_construct / prepare | 2.310 / 2.517 | 2.398 / 2.494 | 2.3 / 0.6 | 1.474 / 1.440 | 3.534 / 3.591 | 5,024.0 / 5,024.0 → 5,024.0 / 5,024.0 | — |
| json_construct / execute | 2.436 / 2.416 | 2.437 / 2.443 | 1.2 / 0.5 | 7.282 / 7.203 | 17.748 / 17.596 | 819,200.0 / 819,200.0 → 819,200.0 / 819,200.0 | — |
| jsonb_construct / prepare | 2.387 / 2.500 | 2.378 / 2.526 | -1.7 / 1.1 | 1.477 / 1.461 | 3.513 / 3.689 | 4,384.0 / 4,384.0 → 4,384.0 / 4,384.0 | — |
| jsonb_construct / execute | 1.417 / 1.627 | 1.688 / 1.463 | 7.6 / -2.8 | 12.607 / 13.171 | 21.278 / 19.271 | 819,200.0 / 819,200.0 → 819,200.0 / 819,200.0 | — |
| json_validate / prepare | 2.366 / 2.497 | 2.516 / 2.635 | 4.3 / 4.9 | 1.442 / 1.431 | 3.628 / 3.771 | 4,376.0 / 4,376.0 → 4,376.0 / 4,376.0 | — |
| json_validate / execute | 1.955 / 2.065 | 2.069 / 2.084 | 1.0 / 0.4 | 18.287 / 18.093 | 37.835 / 37.710 | 664,048.0 / 664,048.0 → 664,048.0 / 664,048.0 | — |
| json5 / prepare | 2.320 / 2.532 | 2.464 / 2.462 | 4.4 / 0.1 | 1.478 / 1.501 | 3.642 / 3.695 | 4,880.0 / 4,880.0 → 4,880.0 / 4,880.0 | — |
| json5 / execute | 2.011 / 2.009 | 1.982 / 1.741 | -0.6 / -1.8 | 3.903 / 4.433 | 7.736 / 7.717 | 592.0 / 592.0 → 592.0 / 592.0 | — |
| json_mutate / prepare | 2.503 / 2.765 | 2.582 / 2.694 | 0.7 / -0.4 | 1.460 / 1.460 | 3.770 / 3.933 | 4,688.0 / 4,688.0 → 4,688.0 / 4,688.0 | — |
| json_mutate / execute | 2.255 / 2.478 | 2.472 / 2.393 | -0.6 / -1.5 | 28.511 / 29.265 | 70.472 / 70.028 | 2,007,536.0 / 2,007,536.0 → 2,007,536.0 / 2,007,536.0 | — |
| jsonb_mutate / prepare | 2.456 / 2.755 | 2.598 / 2.612 | 2.5 / -2.6 | 1.478 / 1.495 | 3.840 / 3.904 | 4,760.0 / 4,760.0 → 4,760.0 / 4,760.0 | — |
| jsonb_mutate / execute | 2.180 / 2.337 | 2.333 / 2.206 | 0.3 / -1.3 | 15.059 / 15.811 | 35.136 / 34.886 | 1,064,960.0 / 1,064,960.0 → 1,064,960.0 / 1,064,960.0 | — |
| json_patch / prepare | 2.373 / 2.556 | 2.505 / 2.702 | 3.6 / 5.0 | 1.102 / 1.088 | 2.760 / 2.940 | 3,496.0 / 3,496.0 → 3,496.0 / 3,496.0 | — |
| json_patch / execute | 2.808 / 2.984 | 2.943 / 3.013 | 6.0 / 0.8 | 18.301 / 17.057 | 53.858 / 51.392 | 1,270,520.0 / 1,270,520.0 → 1,270,520.0 / 1,270,520.0 | — |
| json_insert_array / prepare | 2.485 / 2.708 | 2.559 / 2.543 | 7.3 / -3.8 | 1.530 / 1.452 | 3.917 / 3.691 | 4,616.0 / 4,616.0 → 4,616.0 / 4,616.0 | — |
| json_insert_array / execute | 2.206 / 2.447 | 2.488 / 2.341 | 3.5 / -0.5 | 26.343 / 27.125 | 65.530 / 63.506 | 1,789,640.0 / 1,789,640.0 → 1,789,640.0 / 1,789,640.0 | — |
| json_pretty / prepare | 4.026 / 3.963 | 3.963 / 3.975 | 1.0 / 2.2 | 1.435 / 1.411 | 5.689 / 5.607 | 4,784.0 / 4,784.0 → 4,784.0 / 4,784.0 | — |
| json_pretty / execute | 2.856 / 2.913 | 3.025 / 2.844 | 1.4 / -0.0 | 1.941 / 2.030 | 5.870 / 5.774 | 121,416.0 / 121,416.0 → 121,416.0 / 121,416.0 | — |
| json_aggregate / prepare | 3.044 / 3.140 | 3.183 / 3.143 | 4.0 / 3.6 | 2.647 / 2.651 | 8.427 / 8.330 | 7,624.0 / 7,624.0 → 7,624.0 / 7,624.0 | — |
| json_aggregate / execute | 1.807 / 1.904 | 1.785 / 1.764 | -4.5 / -3.2 | 19.055 / 19.724 | 34.013 / 34.796 | 2,029,584.0 / 2,029,584.0 → 2,029,584.0 / 2,029,584.0 | — |
| jsonb_aggregate / prepare | 3.076 / 3.143 | 3.149 / 3.055 | 0.6 / -1.7 | 2.609 / 2.644 | 8.217 / 8.076 | 7,656.0 / 7,656.0 → 7,656.0 / 7,656.0 | — |
| jsonb_aggregate / execute | 1.937 / 2.048 | 1.922 / 1.864 | -4.0 / -6.5 | 19.888 / 20.357 | 38.226 / 37.936 | 2,078,720.0 / 2,078,720.0 → 2,078,720.0 / 2,078,720.0 | — |
| json_window / prepare | 2.010 / 2.033 | 1.991 / 2.069 | 0.8 / 0.5 | 3.632 / 3.493 | 7.231 / 7.225 | 6,496.0 / 6,496.0 → 6,496.0 / 6,496.0 | — |
| json_window / execute | 1.466 / 1.554 | 1.596 / 1.476 | -5.5 / 0.4 | 0.623 / 0.682 | 0.994 / 1.006 | 67,880.0 / 67,880.0 → 67,880.0 / 67,880.0 | — |
| json_each / prepare | 7.248 / 7.534 | 7.066 / 7.031 | -3.2 / -2.8 | 1.988 / 1.991 | 14.050 / 13.998 | 13,296.0 / 13,296.0 → 13,296.0 / 13,296.0 | — |
| json_each / execute | 4.140 / 4.089 | 4.031 / 3.989 | -4.9 / -4.3 | 0.674 / 0.681 | 2.719 / 2.718 | 55,672.0 / 55,672.0 → 55,672.0 / 55,672.0 | — |
| json_tree / prepare | 6.799 / 7.155 | 6.701 / 6.642 | -1.9 / -3.6 | 1.982 / 1.985 | 13.284 / 13.184 | 12,832.0 / 12,832.0 → 12,832.0 / 12,832.0 | — |
| json_tree / execute | 2.092 / 2.102 | 2.039 / 2.039 | -4.4 / -3.2 | 0.972 / 0.971 | 1.982 / 1.980 | 71,256.0 / 71,256.0 → 71,256.0 / 71,256.0 | — |
| jsonb_each / prepare | 5.648 / 5.891 | 5.612 / 5.686 | 0.4 / -2.6 | 1.188 / 1.163 | 6.666 / 6.613 | 6,520.0 / 6,520.0 → 6,520.0 / 6,520.0 | — |
| jsonb_each / execute | 8.172 / 4.938 | 4.891 / 4.863 | -42.4 / 0.8 | 0.013 / 0.013 | 0.063 / 0.064 | 3,752.0 / 3,752.0 → 3,752.0 / 3,752.0 | — |
| jsonb_tree / prepare | 5.667 / 5.934 | 5.637 / 5.600 | -0.8 / -4.9 | 1.171 / 1.160 | 6.601 / 6.499 | 6,520.0 / 6,520.0 → 6,520.0 / 6,520.0 | — |
| jsonb_tree / execute | 3.274 / 3.263 | 2.770 / 3.281 | -4.0 / 1.9 | 0.027 / 0.023 | 0.074 / 0.076 | 4,096.0 / 4,096.0 → 4,096.0 / 4,096.0 | — |
| pragma_tables / prepare | 3.604 / 3.663 | 3.432 / 3.534 | -3.6 / 0.8 | 1.738 / 1.759 | 5.964 / 6.218 | 6,032.0 / 6,032.0 → 6,032.0 / 6,032.0 | — |
| pragma_tables / execute | 3.171 / 3.331 | 2.863 / 3.239 | -7.0 / -6.2 | 0.061 / 0.054 | 0.176 / 0.175 | 6,576.0 / 6,576.0 → 6,576.0 / 6,576.0 | — |
| pragma_indexes / prepare | 4.712 / 4.695 | 4.435 / 4.659 | -3.4 / 1.0 | 1.821 / 1.786 | 8.076 / 8.319 | 7,576.0 / 7,576.0 → 7,576.0 / 7,576.0 | — |
| pragma_indexes / execute | 3.455 / 3.483 | 2.931 / 3.186 | -3.0 / 10.9 | 0.064 / 0.063 | 0.186 / 0.200 | 7,680.0 / 7,680.0 → 7,680.0 / 7,680.0 | — |

### api

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| scalar_callback | 2.675 / 2.700 | 2.507 / 2.539 | -4.8 / -5.2 | 1.972 / 1.962 | 4.945 / 4.981 | 0.2 / 0.2 → 0.2 / 0.2 | — |
| aggregate_callback | 2.866 / 2.853 | 2.764 / 2.791 | -0.9 / -3.7 | 4.287 / 4.254 | 11.850 / 11.873 | 3,819.0 / 3,819.0 → 3,819.0 / 3,819.0 | — |
| window_callback | 1.367 / 1.289 | 1.206 / 1.200 | -7.4 / -3.0 | 16.923 / 16.978 | 20.409 / 20.372 | 691,094.8 / 691,094.8 → 691,094.8 / 691,094.8 | — |
| custom_collation_sort | 2.479 / 2.339 | 2.343 / 2.215 | -5.8 / -7.3 | 16.923 / 17.877 | 39.645 / 39.593 | 39,421.9 / 39,421.9 → 39,421.9 / 39,421.9 | — |
| bind_and_columns | 1.738 / 1.705 | 1.600 / 1.607 | -2.3 / -3.5 | 4.080 / 4.030 | 6.528 / 6.476 | 64.1 / 64.1 → 64.1 / 64.1 | — |
| column_metadata | 0.489 / 0.488 | 0.486 / 0.472 | 2.4 / -0.7 | 2.378 / 2.381 | 1.157 / 1.123 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| trace_scan | 1.577 / 1.591 | 1.560 / 1.586 | -0.1 / -0.4 | 2.481 / 2.455 | 3.869 / 3.893 | 49.6 / 49.6 → 49.6 / 49.6 | — |
| progress_scan | 1.393 / 1.340 | 1.390 / 1.390 | 0.1 / 1.1 | 2.426 / 2.419 | 3.372 / 3.363 | 145.6 / 145.6 → 145.6 / 145.6 | — |
| client_data | 1.849 / 1.853 | 1.895 / 1.902 | 2.4 / 1.4 | 1.041 / 1.036 | 1.972 / 1.972 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| format_helper | 2.611 / 2.591 | 2.370 / 2.714 | -1.6 / 13.5 | 2.219 / 2.218 | 5.259 / 6.019 | 216.0 / 216.0 → 216.0 / 216.0 | — |
| custom_collation_distinct | 2.027 / 1.987 | 1.968 / 1.950 | -2.0 / -2.4 | 3.956 / 3.958 | 7.787 / 7.717 | 139,420.0 / 139,420.0 → 139,420.0 / 139,420.0 | — |
| scalar_callback_scan | 4.276 / 4.272 | 4.238 / 4.218 | -1.6 / -0.7 | 10.279 / 10.404 | 43.558 / 43.882 | 21.7 / 21.7 → 21.7 / 21.7 | — |
| multiple_window_callbacks | 1.247 / 1.181 | 1.060 / 1.091 | -15.7 / -4.7 | 35.958 / 35.464 | 38.101 / 38.685 | 1,249,918.8 / 1,249,918.8 → 1,249,918.8 / 1,249,918.8 | — |
| custom_collation_partitions | 1.758 / 1.590 | 1.498 / 1.524 | -16.5 / -1.1 | 11.829 / 11.924 | 17.717 / 18.171 | 1,223,733.6 / 1,223,733.6 → 1,223,733.6 / 1,223,733.6 | — |

### extensions

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| rtree / range / memory / one batch transaction | 2.054 / 2.027 | 2.081 / 2.154 | 2.0 / 2.6 | 9.732 / 9.393 | 20.251 / 20.231 | 3,730.7 / 3,730.7 → 3,730.7 / 3,730.7 | — |
| rtree / point / memory / one batch transaction | 3.063 / 3.088 | 3.110 / 3.461 | 4.0 / 6.6 | 24.219 / 22.811 | 75.309 / 78.943 | 2,864.2 / 2,864.2 → 2,864.2 / 2,864.2 | — |
| rtree / update / memory / one batch transaction | 1.494 / 1.539 | 1.498 / 1.585 | 2.1 / -0.3 | 2.474 / 2.351 | 3.705 / 3.727 | 3,046.2 / 3,046.2 → 3,046.2 / 3,046.2 | — |
| rtree / update-changing / memory / one batch transaction | 4.251 / 4.395 | 3.996 / 4.435 | -3.5 / -1.9 | 2.557 / 2.387 | 10.216 / 10.587 | 3,858.9 / 3,858.9 → 3,858.9 / 3,858.9 | — |
| rtree / insert / memory / one batch transaction | 3.489 / 3.665 | 3.422 / 3.613 | -2.1 / -3.1 | 1.302 / 1.283 | 4.456 / 4.636 | 1,630.7 / 1,630.7 → 1,630.7 / 1,630.7 | — |
| rtree / delete / memory / one batch transaction | 5.206 / 5.329 | 4.961 / 5.272 | -3.7 / -0.4 | 1.770 / 1.771 | 8.779 / 9.338 | 3,443.8 / 3,443.8 → 3,443.8 / 3,443.8 | — |
| rtree / wal-update-batch / WAL/NORMAL / one batch transaction | 3.525 / 3.457 | 3.387 / 3.488 | -4.1 / 0.2 | 3.024 / 3.182 | 10.242 / 11.101 | 3,858.9 / 3,858.9 → 3,858.9 / 3,858.9 | — |
| rtree / wal-update-commits / WAL/NORMAL / one commit per operation | 1.973 / 2.290 | 1.948 / 2.206 | -2.1 / 0.4 | 2.004 / 1.803 | 3.905 / 3.978 | 5,113.9 / 5,113.9 → 5,113.9 / 5,113.9 | — |
| rtree / wal-update-batch / WAL/FULL / one batch transaction | 2.817 / 3.056 | 2.919 / 2.860 | -5.3 / 3.4 | 4.271 / 4.587 | 12.468 / 13.117 | 3,858.9 / 3,858.9 → 3,858.9 / 3,858.9 | — |
| rtree / wal-update-commits / WAL/FULL / one commit per operation | 1.106 / 1.143 | 1.142 / 1.107 | -3.2 / 37.2 | 61.525 / 79.824 | 70.281 / 88.376 | 5,113.9 / 5,113.9 → 5,113.9 / 5,113.9 | — |
| fts4 / term / memory / one batch transaction | 2.357 / 2.363 | 2.313 / 2.336 | -2.4 / -2.8 | 18.345 / 18.187 | 42.425 / 42.485 | 5,998.4 / 5,998.4 → 5,998.4 / 5,998.4 | — |
| fts4 / phrase / memory / one batch transaction | 1.984 / 1.893 | 1.908 / 1.942 | -4.4 / 1.2 | 49.872 / 49.735 | 95.148 / 96.575 | 62,255.5 / 62,255.5 → 62,255.5 / 62,255.5 | — |
| fts4 / prefix / memory / one batch transaction | 3.913 / 3.901 | 3.842 / 3.989 | -2.1 / 0.0 | 20.443 / 20.083 | 78.537 / 80.101 | 80,273.2 / 80,273.2 → 80,273.2 / 80,273.2 | — |
| fts4 / update / memory / one batch transaction | 2.574 / 2.613 | 2.620 / 2.922 | 0.4 / 0.8 | 6.650 / 6.052 | 17.422 / 17.683 | 9,925.2 / 9,925.2 → 9,925.2 / 9,925.2 | — |
| fts4 / prefix-indexed / memory / one batch transaction | 2.358 / 2.377 | 2.305 / 2.354 | -2.7 / -2.0 | 18.590 / 18.395 | 42.853 / 43.310 | 6,112.9 / 6,112.9 → 6,112.9 / 6,112.9 | — |
| fts4 / update-changing / memory / one batch transaction | 2.447 / 2.492 | 2.447 / 2.722 | -1.2 / -0.5 | 7.440 / 6.785 | 18.207 / 18.466 | 9,883.1 / 9,883.1 → 9,883.1 / 9,883.1 | — |
| fts4 / insert / memory / one batch transaction | 6.522 / 6.643 | 6.506 / 7.190 | -0.8 / -1.4 | 1.036 / 0.950 | 6.739 / 6.828 | 4,472.3 / 4,472.3 → 4,472.3 / 4,472.3 | — |
| fts4 / delete / memory / one batch transaction | 8.192 / 8.108 | 8.093 / 9.062 | -0.9 / 1.2 | 1.580 / 1.428 | 12.787 / 12.938 | 6,811.2 / 6,811.2 → 6,811.2 / 6,811.2 | — |
| fts4 / rowid-point / memory / one batch transaction | 9.120 / 9.512 | 10.286 / 10.506 | 11.2 / 2.9 | 9.234 / 9.018 | 94.983 / 94.747 | 3,536.2 / 3,536.2 → 3,536.2 / 3,536.2 | — |
| fts4 / snippet / memory / one batch transaction | 4.874 / 4.866 | 4.470 / 4.799 | -8.1 / -5.8 | 17.136 / 16.265 | 76.590 / 78.054 | 1,001,844.2 / 1,001,844.2 → 1,001,844.2 / 1,001,844.2 | — |
| fts4 / wal-update-batch / WAL/NORMAL / one batch transaction | 2.241 / 2.355 | 2.397 / 2.302 | 2.0 / -1.4 | 7.924 / 8.116 | 18.994 / 18.684 | 9,883.1 / 9,883.1 → 9,883.1 / 9,883.1 | — |
| fts4 / wal-update-commits / WAL/NORMAL / one commit per operation | 3.630 / 3.927 | 3.318 / 3.494 | -0.4 / -1.5 | 3.912 / 3.707 | 12.981 / 12.950 | 58,915.7 / 58,915.7 → 58,915.7 / 58,915.7 | — |
| fts4 / wal-update-batch / WAL/FULL / one batch transaction | 2.088 / 1.951 | 1.995 / 1.951 | -4.0 / -7.9 | 10.981 / 10.854 | 21.904 / 21.177 | 9,883.1 / 9,883.1 → 9,883.1 / 9,883.1 | — |
| fts4 / wal-update-commits / WAL/FULL / one commit per operation | 1.375 / 1.387 | 1.257 / 1.261 | 2.2 / -16.4 | 81.680 / 76.623 | 102.706 / 96.638 | 58,915.7 / 58,915.7 → 58,915.7 / 58,915.7 | — |
| fts5 / term / memory / one batch transaction | 3.233 / 3.237 | 3.224 / 3.223 | -0.4 / 0.5 | 16.769 / 16.727 | 54.059 / 53.911 | 8,644.1 / 8,644.1 → 8,644.1 / 8,644.1 | — |
| fts5 / phrase / memory / one batch transaction | 2.686 / 2.680 | 2.716 / 2.727 | 2.7 / 1.6 | 37.950 / 37.290 | 103.071 / 101.681 | 60,196.1 / 60,196.1 → 60,196.1 / 60,196.1 | — |
| fts5 / prefix / memory / one batch transaction | 3.296 / 3.411 | 3.237 / 3.309 | -0.6 / -2.2 | 26.408 / 26.206 | 85.482 / 86.716 | 80,020.1 / 80,020.1 → 80,020.1 / 80,020.1 | — |
| fts5 / update / memory / one batch transaction | 2.859 / 2.931 | 2.845 / 3.079 | 0.0 / -1.2 | 6.291 / 5.818 | 17.896 / 17.915 | 9,575.4 / 9,575.4 → 9,575.4 / 9,575.4 | — |
| fts5 / prefix-indexed / memory / one batch transaction | 3.448 / 3.717 | 3.679 / 3.666 | -0.2 / -0.5 | 16.726 / 16.699 | 61.540 / 61.222 | 9,228.1 / 9,228.1 → 9,228.1 / 9,228.1 | — |
| fts5 / update-changing / memory / one batch transaction | 2.962 / 2.964 | 2.888 / 3.103 | -2.4 / -1.3 | 6.466 / 6.063 | 18.674 / 18.816 | 9,533.2 / 9,533.2 → 9,533.2 / 9,533.2 | — |
| fts5 / insert / memory / one batch transaction | 12.093 / 12.411 | 12.329 / 12.993 | 0.1 / 1.0 | 0.593 / 0.579 | 7.315 / 7.517 | 4,554.9 / 4,554.9 → 4,554.9 / 4,554.9 | — |
| fts5 / delete / memory / one batch transaction | 13.932 / 13.811 | 13.430 / 14.374 | -3.0 / -0.8 | 0.964 / 0.915 | 12.940 / 13.145 | 6,744.3 / 6,744.3 → 6,744.3 / 6,744.3 | — |
| fts5 / rowid-point / memory / one batch transaction | 7.107 / 7.636 | 7.995 / 8.375 | 12.3 / 1.8 | 12.298 / 11.416 | 98.322 / 95.611 | 3,472.2 / 3,472.2 → 3,472.2 / 3,472.2 | — |
| fts5 / rank-top10 / memory / one batch transaction | 3.030 / 3.140 | 2.947 / 3.052 | -2.7 / -3.6 | 28.827 / 28.358 | 84.961 / 86.544 | 282,693.4 / 282,693.4 → 282,693.4 / 282,693.4 | — |
| fts5 / snippet / memory / one batch transaction | 2.944 / 2.851 | 2.738 / 2.775 | -6.8 / -2.2 | 34.131 / 34.382 | 93.449 / 95.427 | 1,419,895.7 / 1,419,895.7 → 1,419,895.7 / 1,419,895.7 | — |
| fts5 / wal-update-batch / WAL/NORMAL / one batch transaction | 2.553 / 2.760 | 2.275 / 2.687 | -1.7 / -0.7 | 8.255 / 7.109 | 18.781 / 19.101 | 9,533.2 / 9,533.2 → 9,533.2 / 9,533.2 | — |
| fts5 / wal-update-commits / WAL/NORMAL / one commit per operation | 2.165 / 2.702 | 2.348 / 2.234 | 1.5 / -2.8 | 4.308 / 4.368 | 10.115 / 9.761 | 35,845.1 / 35,845.1 → 35,845.1 / 35,845.1 | — |
| fts5 / wal-update-batch / WAL/FULL / one batch transaction | 2.084 / 2.180 | 2.102 / 2.175 | -3.4 / -6.5 | 9.661 / 9.857 | 20.309 / 21.438 | 9,533.2 / 9,533.2 → 9,533.2 / 9,533.2 | — |
| fts5 / wal-update-commits / WAL/FULL / one commit per operation | 1.178 / 1.237 | 1.166 / 1.232 | -8.1 / 1.0 | 70.568 / 75.990 | 82.252 / 93.590 | 35,845.1 / 35,845.1 → 35,845.1 / 35,845.1 | — |

### fts-maintenance

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| delete-batch / memory | 5.001 / 4.913 | 4.852 / 5.008 | -0.6 / -1.0 | 3.343 / 3.174 | 16.218 / 15.896 | 4,860.0 / 4,860.0 → 4,860.0 / 4,860.0 | — |
| update-batch / memory | 8.862 / 8.802 | 8.843 / 9.150 | 3.1 / -1.6 | 5.285 / 4.861 | 46.734 / 44.475 | 13,126.9 / 13,126.9 → 13,126.9 / 13,126.9 | — |
| insert-commits / memory | 4.608 / 4.069 | 4.045 / 4.162 | -12.0 / -0.1 | 4.012 / 3.914 | 16.229 / 16.292 | 44,249.9 / 44,249.9 → 44,249.9 / 44,249.9 | — |
| update-commits / memory | 4.902 / 4.789 | 4.808 / 4.506 | -1.6 / -9.2 | 4.970 / 4.794 | 23.892 / 21.602 | 54,299.9 / 54,299.9 → 54,299.9 / 54,299.9 | — |
| delete-commits / memory | 4.184 / 4.087 | 4.074 / 4.170 | -3.0 / -0.4 | 2.644 / 2.545 | 10.770 / 10.613 | 12,635.8 / 12,635.8 → 12,635.8 / 12,635.8 | — |
| delete-threshold / memory | 4.937 / 4.426 | 4.424 / 4.706 | -8.6 / 4.4 | 5.518 / 5.319 | 24.407 / 25.031 | 9,575.9 / 9,575.9 → 9,575.9 / 9,575.9 | — |
| detail-none / memory | 4.434 / 4.798 | 4.776 / 4.940 | 7.5 / -0.6 | 4.911 / 4.743 | 23.453 / 23.428 | 53,403.2 / 53,403.2 → 53,403.2 / 53,403.2 | — |
| detail-column / memory | 4.501 / 4.806 | 4.442 / 4.890 | -1.1 / -0.6 | 4.980 / 4.848 | 22.117 / 23.707 | 54,299.9 / 54,299.9 → 54,299.9 / 54,299.9 | — |
| wal-update-batch / WAL/NORMAL | 5.472 / 5.329 | 5.279 / 6.202 | -5.2 / 12.1 | 5.009 / 4.957 | 26.443 / 30.749 | 13,226.8 / 13,226.8 → 13,226.8 / 13,226.8 | — |
| wal-update-commits / WAL/NORMAL | 2.327 / 2.584 | 2.604 / 2.881 | -4.1 / -3.9 | 6.372 / 5.236 | 16.595 / 15.083 | 44,971.2 / 44,971.2 → 44,971.2 / 44,971.2 | — |
| wal-update-batch / WAL/FULL | 3.505 / 3.355 | 3.566 / 3.850 | -2.7 / -3.6 | 8.494 / 7.865 | 30.291 / 30.284 | 13,226.8 / 13,226.8 → 13,226.8 / 13,226.8 | — |
| wal-update-commits / WAL/FULL | 1.261 / 1.235 | 1.288 / 1.348 | -16.7 / -5.5 | 68.407 / 74.529 | 88.089 / 100.444 | 44,971.2 / 44,971.2 → 44,971.2 / 44,971.2 | — |

### fts-lookup

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| rare-small | 2.730 / 2.534 | 2.889 / 2.800 | 7.1 / 5.5 | 0.094 / 0.091 | 0.271 / 0.255 | 37,160.0 / 37,160.0 → 37,160.0 / 37,160.0 | — |
| rare-cold | 2.799 / 2.288 | 2.686 / 2.434 | -2.8 / 2.5 | 0.117 / 0.129 | 0.315 / 0.315 | 52,176.0 / 52,176.0 → 52,176.0 / 52,176.0 | — |
| absent-cold | 2.581 / 2.591 | 2.459 / 2.512 | -7.3 / -7.9 | 0.113 / 0.111 | 0.278 / 0.278 | 44,696.0 / 44,696.0 → 44,696.0 / 44,696.0 | — |
| rare-warm | 0.507 / 0.510 | 0.521 / 0.524 | 3.1 / -5.9 | 43.155 / 39.514 | 22.484 / 20.695 | 5,558.7 / 5,558.7 → 5,558.7 / 5,558.7 | — |
| rotating-terms | 1.950 / 1.996 | 1.982 / 2.122 | -0.2 / -2.3 | 44.298 / 41.160 | 87.810 / 87.330 | 27,079.8 / 27,079.8 → 27,079.8 / 27,079.8 | <2× |
| common-cold | 4.070 / 3.346 | 3.267 / 3.344 | -16.9 / -2.7 | 1.637 / 1.591 | 5.347 / 5.320 | 1,223,872.0 / 1,223,872.0 → 1,223,872.0 / 1,223,872.0 | — |
| common-warm | 3.143 / 2.273 | 2.247 / 2.268 | -28.9 / -0.3 | 72.603 / 71.869 | 163.143 / 162.970 | 29,534.2 / 29,534.2 → 29,534.2 / 29,534.2 | — |
| phrase-cold | 2.220 / 2.054 | 2.269 / 2.238 | 0.0 / -0.7 | 0.172 / 0.176 | 0.391 / 0.394 | 76,824.0 / 76,824.0 → 76,824.0 / 76,824.0 | — |
| phrase-warm | 0.335 / 0.332 | 0.323 / 0.351 | -4.1 / -1.5 | 83.033 / 77.418 | 26.822 / 27.209 | 7,129.1 / 7,129.1 → 7,129.1 / 7,129.1 | — |
| common-large-cold | 4.308 / 3.583 | 3.546 / 3.544 | -19.3 / -2.8 | 4.394 / 4.448 | 15.581 / 15.762 | 2,739,704.0 / 2,739,704.0 → 2,739,704.0 / 2,739,704.0 | — |
| common-large-warm | 3.110 / 2.306 | 2.294 / 2.301 | -27.1 / -0.4 | 211.468 / 210.924 | 485.122 / 485.375 | 59,850.9 / 59,850.9 → 59,850.9 / 59,850.9 | — |
| common-limit | 2.384 / 2.420 | 2.201 / 2.359 | 0.0 / -5.1 | 0.165 / 0.157 | 0.363 / 0.370 | 52,648.0 / 52,648.0 → 52,648.0 / 52,648.0 | — |
| boolean-cold | 2.263 / 2.559 | 2.226 / 2.514 | -0.8 / -7.1 | 0.174 / 0.161 | 0.386 / 0.405 | 79,424.0 / 79,424.0 → 79,424.0 / 79,424.0 | — |
| prefix-cold | 3.099 / 3.101 | 2.942 / 3.075 | -7.1 / -6.4 | 0.138 / 0.135 | 0.406 / 0.416 | 140,848.0 / 140,848.0 → 140,848.0 / 140,848.0 | — |
| prefix-indexed | 4.008 / 3.385 | 3.231 / 3.392 | -15.7 / -3.2 | 1.685 / 1.566 | 5.444 / 5.314 | 1,226,312.0 / 1,226,312.0 → 1,226,312.0 / 1,226,312.0 | — |
| rank-cold | 1.934 / 1.847 | 1.993 / 2.000 | 7.0 / -0.7 | 0.290 / 0.295 | 0.578 / 0.590 | 99,520.0 / 99,520.0 → 99,520.0 / 99,520.0 | — |
| detail-none | 2.053 / 2.235 | 2.508 / 2.607 | 5.9 / 0.9 | 0.117 / 0.114 | 0.293 / 0.296 | 50,080.0 / 50,080.0 → 50,080.0 / 50,080.0 | — |
| detail-column | 2.583 / 2.521 | 2.710 / 2.498 | 8.7 / -6.4 | 0.120 / 0.112 | 0.324 / 0.279 | 45,944.0 / 45,944.0 → 45,944.0 / 45,944.0 | — |
| contentless-deleted | 2.389 / 2.603 | 2.510 / 2.609 | 5.9 / -7.0 | 0.122 / 0.114 | 0.307 / 0.297 | 61,000.0 / 61,000.0 → 61,000.0 / 61,000.0 | — |
| common-limit-warm | 0.270 / 0.282 | 0.275 / 0.289 | 2.1 / -5.0 | 61.183 / 56.675 | 16.819 / 16.403 | 6,286.4 / 6,286.4 → 6,286.4 / 6,286.4 | — |
| common-limit-none | 1.960 / 1.931 | 1.936 / 2.079 | 2.1 / -8.0 | 0.205 / 0.192 | 0.398 / 0.398 | 73,592.0 / 73,592.0 → 73,592.0 / 73,592.0 | <2× |
| common-limit-column | 2.209 / 2.166 | 2.416 / 2.286 | 6.0 / -8.9 | 0.151 / 0.152 | 0.364 / 0.348 | 52,488.0 / 52,488.0 → 52,488.0 / 52,488.0 | — |
| common-limit-deleted | 2.474 / 2.271 | 2.267 / 2.792 | -3.4 / 2.8 | 0.174 / 0.154 | 0.394 / 0.430 | 79,336.0 / 79,336.0 → 79,336.0 / 79,336.0 | — |
| common-limit-segments | 1.643 / 1.822 | 1.872 / 1.881 | 3.0 / -4.2 | 0.287 / 0.282 | 0.538 / 0.530 | 99,376.0 / 99,376.0 → 99,376.0 / 99,376.0 | — |
| common-limit-offset | 2.723 / 2.821 | 2.779 / 2.823 | 3.8 / -4.3 | 3.455 / 3.284 | 9.602 / 9.270 | 1,958,472.0 / 1,958,472.0 → 1,958,472.0 / 1,958,472.0 | — |
| common-limit-rowid | 2.310 / 2.237 | 2.309 / 2.318 | 0.5 / -4.7 | 0.182 / 0.176 | 0.421 / 0.407 | 66,560.0 / 66,560.0 → 66,560.0 / 66,560.0 | — |
| common-limit-desc | 2.082 / 2.072 | 1.668 / 2.245 | 10.0 / -7.0 | 0.282 / 0.193 | 0.470 / 0.434 | 89,904.0 / 89,904.0 → 89,904.0 / 89,904.0 | — |
| common-desc-warm | 0.493 / 0.505 | 0.503 / 0.545 | 4.0 / 1.8 | 93.603 / 87.003 | 47.126 / 47.408 | 32,537.4 / 32,537.4 → 32,537.4 / 32,537.4 | — |
| common-desc-none | 1.710 / 1.683 | 1.839 / 1.923 | 6.3 / -4.9 | 0.266 / 0.255 | 0.489 / 0.490 | 127,576.0 / 127,576.0 → 127,576.0 / 127,576.0 | — |
| common-desc-column | 2.201 / 2.315 | 2.017 / 2.185 | -3.9 / -10.6 | 0.208 / 0.199 | 0.419 / 0.434 | 91,184.0 / 91,184.0 → 91,184.0 / 91,184.0 | — |
| common-desc-deleted | 2.062 / 2.401 | 2.576 / 2.359 | 9.4 / -3.8 | 0.199 / 0.205 | 0.514 / 0.485 | 116,056.0 / 116,056.0 → 116,056.0 / 116,056.0 | — |
| common-desc-segments | 1.799 / 1.814 | 1.810 / 1.843 | -6.7 / -9.1 | 0.346 / 0.339 | 0.627 / 0.625 | 160,448.0 / 160,448.0 → 160,448.0 / 160,448.0 | — |
| common-desc-scan | 3.560 / 3.152 | 3.142 / 3.170 | -9.7 / 0.5 | 8.211 / 8.170 | 25.801 / 25.901 | 6,172,264.0 / 6,172,264.0 → 6,172,264.0 / 6,172,264.0 | — |
| common-desc-rowid | 1.588 / 1.684 | 1.596 / 1.510 | 4.5 / -3.9 | 0.352 / 0.378 | 0.562 / 0.571 | 114,760.0 / 114,760.0 → 114,760.0 / 114,760.0 | — |
| common-rowid-segments | 1.773 / 1.767 | 1.809 / 1.856 | 5.4 / -3.9 | 0.341 / 0.327 | 0.616 / 0.607 | 135,920.0 / 135,920.0 → 135,920.0 / 135,920.0 | — |
| common-rowid-multilevel | 2.261 / 2.216 | 2.212 / 2.259 | 0.1 / -6.4 | 0.228 / 0.229 | 0.505 / 0.516 | 45,640.0 / 45,640.0 → 45,640.0 / 45,640.0 | — |
| common-desc-multilevel | 2.469 / 2.627 | 2.634 / 2.700 | -1.6 / -13.5 | 0.185 / 0.184 | 0.486 / 0.497 | 46,040.0 / 46,040.0 → 46,040.0 / 46,040.0 | — |
| common-rowid-no-index | 0.801 / 0.810 | 0.783 / 0.812 | 0.6 / -3.1 | 1.730 / 1.771 | 1.354 / 1.437 | 251,848.0 / 251,848.0 → 251,848.0 / 251,848.0 | — |
| common-desc-no-index | 2.395 / 2.157 | 2.203 / 2.384 | 4.3 / -8.3 | 0.343 / 0.306 | 0.755 / 0.729 | 275,192.0 / 275,192.0 → 275,192.0 / 275,192.0 | — |
| cached-desc | 0.506 / 0.482 | 0.469 / 0.486 | -7.9 / -2.3 | 105.602 / 104.283 | 49.524 / 50.711 | 10,583.8 / 10,583.8 → 10,583.8 / 10,583.8 | — |
| cached-asc | 0.739 / 0.691 | 0.686 / 0.737 | -8.7 / -2.7 | 67.834 / 63.921 | 46.512 / 47.124 | 10,510.5 / 10,510.5 → 10,510.5 / 10,510.5 | — |
| cached-rowid | 0.815 / 0.622 | 0.607 / 0.642 | -25.5 / -2.0 | 82.047 / 78.829 | 49.785 / 50.628 | 10,614.5 / 10,614.5 → 10,614.5 / 10,614.5 | — |
| cached-desc-rowid | 0.333 / 0.266 | 0.251 / 0.261 | -24.4 / -3.4 | 215.156 / 211.339 | 54.040 / 55.188 | 10,687.8 / 10,687.8 → 10,687.8 / 10,687.8 | — |
| cached-column | 0.629 / 0.530 | 0.571 / 0.606 | -9.3 / 7.5 | 108.331 / 103.095 | 61.828 / 62.489 | 11,215.9 / 11,215.9 → 11,215.9 / 11,215.9 | — |
| cached-prefix | 0.439 / 0.414 | 0.408 / 0.435 | -5.2 / 0.7 | 137.836 / 130.310 | 56.196 / 56.653 | 11,600.6 / 11,600.6 → 11,600.6 / 11,600.6 | — |
| cached-none | 0.463 / 0.428 | 0.421 / 0.440 | -5.8 / 0.5 | 113.958 / 107.938 | 47.939 / 47.502 | 10,271.9 / 10,271.9 → 10,271.9 / 10,271.9 | — |
| cached-column-detail | 0.650 / 0.543 | 0.586 / 0.627 | -9.4 / 16.0 | 107.253 / 104.829 | 62.900 / 65.710 | 11,211.5 / 11,211.5 → 11,211.5 / 11,211.5 | — |
| cached-deleted | 0.492 / 0.475 | 0.463 / 0.489 | -5.6 / -0.5 | 111.953 / 105.657 | 51.870 / 51.640 | 10,262.4 / 10,262.4 → 10,262.4 / 10,262.4 | — |
| cached-desc-scan | 2.635 / 2.102 | 2.120 / 2.132 | -19.7 / -0.1 | 386.918 / 385.916 | 820.123 / 822.620 | 3,420,518.1 / 3,420,518.1 → 3,420,518.1 / 3,420,518.1 | — |

### fts-merge

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| step-1 / WAL/NORMAL | 1.340 / 1.371 | 1.415 / 1.572 | -4.7 / 6.1 | 4.217 / 3.443 | 5.967 / 5.412 | 283,904.0 / 283,904.0 → 283,912.0 / 283,912.0 | — |
| step-16 / WAL/NORMAL | 1.315 / 1.382 | 1.695 / 1.318 | -12.0 / 19.7 | 3.294 / 4.710 | 5.581 / 6.207 | 283,904.0 / 283,904.0 → 283,912.0 / 283,912.0 | <1.6× |
| complete-16 / WAL/NORMAL | 2.699 / 3.119 | 2.745 / 2.550 | -2.9 / 1.6 | 14.548 / 16.021 | 39.929 / 40.848 | 9,324,224.0 / 9,324,224.0 → 9,324,232.0 / 9,324,232.0 | — |
| optimize / WAL/NORMAL | 2.663 / 2.810 | 2.708 / 2.516 | -11.6 / 10.6 | 8.651 / 10.562 | 23.424 / 26.570 | 4,329,888.0 / 4,329,888.0 → 4,329,896.0 / 4,329,896.0 | — |
| step-none / WAL/NORMAL | 1.658 / 1.481 | 1.587 / 1.456 | -7.9 / 27.6 | 2.974 / 4.128 | 4.719 / 6.012 | 159,376.0 / 159,376.0 → 159,384.0 / 159,384.0 | — |
| step-column / WAL/NORMAL | 1.400 / 1.426 | 1.521 / 1.423 | 15.7 / 31.5 | 3.978 / 4.547 | 6.051 / 6.473 | 283,904.0 / 283,904.0 → 283,912.0 / 283,912.0 | — |
| step-tombstones / WAL/NORMAL | 1.561 / 1.758 | 1.537 / 1.699 | 1.0 / 18.1 | 4.236 / 3.997 | 6.512 / 6.791 | 508,512.0 / 508,512.0 → 508,520.0 / 508,520.0 | — |
| resume-native / WAL/NORMAL | 1.583 / 1.518 | 1.615 / 1.632 | 3.6 / 18.9 | 4.053 / 3.882 | 6.544 / 6.334 | 483,040.0 / 483,040.0 → 483,048.0 / 483,048.0 | <1.6× |
| default-inserts-normal / WAL/NORMAL | 4.913 / 5.018 | 4.634 / 4.485 | -0.5 / -3.1 | 23.895 / 24.296 | 110.724 / 108.958 | 122,844.6 / 122,843.7 → 122,843.6 / 122,843.6 | — |
| default-inserts-full / WAL/FULL | 1.711 / 1.672 | 1.717 / 1.537 | 12.2 / 14.8 | 306.497 / 341.856 | 526.279 / 525.556 | 122,850.8 / 122,847.2 → 122,843.9 / 122,848.5 | — |
| crisis-inserts / WAL/NORMAL | 5.795 / 5.841 | 5.211 / 5.625 | 2.0 / 0.0 | 14.461 / 14.440 | 75.359 / 81.217 | 312,030.5 / 312,030.5 → 312,030.8 / 312,030.8 | — |

### parity-functions

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| math_numeric / prepare | 2.673 / 2.707 | 2.572 / 2.630 | -1.0 / -0.7 | 2.411 / 2.366 | 6.202 / 6.221 | 7,424.0 / 7,424.0 → 7,424.0 / 7,424.0 | — |
| math_numeric / execute | 1.194 / 1.228 | 1.198 / 1.197 | 0.3 / -1.3 | 10.534 / 10.490 | 12.625 / 12.553 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| math_transcendental / prepare | 2.609 / 2.682 | 2.579 / 2.572 | 1.5 / -2.9 | 2.123 / 2.128 | 5.476 / 5.475 | 7,056.0 / 7,056.0 → 7,056.0 / 7,056.0 | — |
| math_transcendental / execute | 1.426 / 1.413 | 1.382 / 1.379 | -4.5 / -3.3 | 9.379 / 9.400 | 12.963 / 12.960 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| median_unsorted / prepare | 4.172 / 4.115 | 3.978 / 3.913 | -3.1 / -5.0 | 1.252 / 1.248 | 4.979 / 4.884 | 4,200.0 / 4,200.0 → 4,200.0 / 4,200.0 | — |
| median_unsorted / execute | 1.201 / 1.206 | 1.191 / 1.179 | -0.8 / -1.5 | 3.376 / 3.408 | 4.020 / 4.018 | 54,848.0 / 54,848.0 → 54,848.0 / 54,848.0 | — |
| median_table_scan / prepare | 3.195 / 3.268 | 3.128 / 3.033 | 2.0 / -5.8 | 1.125 / 1.114 | 3.519 / 3.379 | 3,440.0 / 3,440.0 → 3,440.0 / 3,440.0 | — |
| median_table_scan / execute | 1.537 / 1.577 | 1.644 / 1.606 | 5.0 / 1.9 | 3.946 / 3.922 | 6.486 / 6.298 | 54,904.0 / 54,904.0 → 54,904.0 / 54,904.0 | <1.6× |
| median_covering_filtered / prepare | 3.543 / 3.510 | 3.459 / 3.323 | -0.4 / -4.8 | 1.655 / 1.679 | 5.723 / 5.579 | 4,616.0 / 4,616.0 → 4,616.0 / 4,616.0 | — |
| median_covering_filtered / execute | 2.676 / 2.643 | 2.659 / 2.686 | -0.5 / 0.3 | 3.881 / 3.866 | 10.320 / 10.384 | 12,000.0 / 12,000.0 → 12,000.0 / 12,000.0 | — |
| median_distinct / prepare | 3.754 / 3.771 | 3.623 / 3.599 | -0.3 / 0.9 | 1.442 / 1.456 | 5.224 / 5.239 | 4,320.0 / 4,320.0 → 4,320.0 / 4,320.0 | — |
| median_distinct / execute | 0.900 / 0.849 | 0.903 / 0.915 | -0.1 / -1.2 | 24.050 / 24.073 | 21.716 / 22.032 | 324,616.0 / 324,616.0 → 324,616.0 / 324,616.0 | — |
| median_expression / prepare | 4.586 / 4.541 | 4.562 / 4.430 | 0.7 / 0.7 | 1.760 / 1.783 | 8.028 / 7.900 | 6,528.0 / 6,528.0 → 6,528.0 / 6,528.0 | — |
| median_expression / execute | 1.601 / 1.585 | 1.697 / 1.627 | 6.5 / 2.1 | 8.656 / 8.598 | 14.691 / 13.988 | 108,360.0 / 108,360.0 → 108,360.0 / 108,360.0 | — |
| median_index_range / prepare | 3.411 / 3.291 | 3.187 / 3.121 | 0.2 / -1.0 | 1.679 / 1.675 | 5.352 / 5.229 | 4,384.0 / 4,384.0 → 4,384.0 / 4,384.0 | — |
| median_index_range / execute | 2.789 / 2.773 | 3.561 / 2.878 | 41.9 / 4.9 | 0.339 / 0.309 | 1.208 / 0.889 | 6,008.0 / 6,008.0 → 6,008.0 / 6,008.0 | — |
| aggregate_covering_control / prepare | 4.740 / 4.782 | 4.659 / 4.688 | 2.0 / -0.1 | 1.553 / 1.532 | 7.237 / 7.184 | 6,624.0 / 6,624.0 → 6,624.0 / 6,624.0 | — |
| aggregate_covering_control / execute | 0.845 / 0.852 | 0.950 / 0.874 | 11.1 / 2.5 | 8.259 / 8.267 | 7.847 / 7.222 | 4,216.0 / 4,216.0 → 4,216.0 / 4,216.0 | — |
| percentiles_unsorted / prepare | 4.801 / 4.783 | 4.662 / 4.644 | 0.8 / -0.1 | 1.855 / 1.866 | 8.646 / 8.665 | 7,128.0 / 7,128.0 → 7,128.0 / 7,128.0 | — |
| percentiles_unsorted / execute | 0.606 / 0.609 | 0.603 / 0.605 | 0.1 / -0.8 | 10.187 / 10.144 | 6.138 / 6.133 | 159,312.0 / 159,312.0 → 159,312.0 / 159,312.0 | — |
| percentiles_grouped / prepare | 3.669 / 3.552 | 3.534 / 3.494 | -1.7 / -0.2 | 2.097 / 2.105 | 7.412 / 7.356 | 6,608.0 / 6,608.0 → 6,608.0 / 6,608.0 | — |
| percentiles_grouped / execute | 0.758 / 0.754 | 0.739 / 0.729 | -1.1 / -2.4 | 4.931 / 4.938 | 3.643 / 3.598 | 31,904.0 / 31,904.0 → 31,904.0 / 31,904.0 | — |
| median_sliding_32 / prepare | 2.089 / 2.050 | 1.990 / 1.983 | 0.2 / -4.1 | 3.351 / 3.277 | 6.670 / 6.500 | 6,720.0 / 6,720.0 → 6,720.0 / 6,720.0 | — |
| median_sliding_32 / execute | 0.880 / 0.898 | 0.881 / 0.893 | 2.2 / 2.0 | 20.081 / 20.064 | 17.698 / 17.909 | 185,936.0 / 185,936.0 → 185,936.0 / 185,936.0 | — |
| percentiles_sliding_128 / prepare | 2.320 / 2.225 | 2.243 / 2.311 | -0.4 / 2.3 | 4.383 / 4.321 | 9.834 / 9.988 | 9,552.0 / 9,552.0 → 9,552.0 / 9,552.0 | — |
| percentiles_sliding_128 / execute | 0.850 / 0.862 | 0.841 / 0.850 | 0.9 / 1.6 | 31.403 / 31.281 | 26.413 / 26.579 | 261,200.0 / 261,200.0 → 261,200.0 / 261,200.0 | — |
| json_filtered_key / prepare | 7.273 / 6.914 | 6.340 / 6.592 | -4.7 / -2.4 | 1.849 / 1.821 | 11.721 / 12.002 | 11,656.0 / 11,656.0 → 11,656.0 / 11,656.0 | — |
| json_filtered_key / execute | 4.802 / 4.785 | 4.866 / 4.872 | 3.6 / 3.2 | 12.619 / 12.582 | 61.400 / 61.301 | 1,045,352.0 / 1,045,352.0 → 1,045,352.0 / 1,045,352.0 | — |

### parity-maintenance

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| backup_same_4096 | 1.062 / 0.865 | 1.189 / 1.071 | 7.1 / 6.9 | 7.950 / 9.241 | 9.452 / 9.899 | 622,904.0 / 622,904.0 → 622,920.0 / 622,920.0 | — |
| backup_1024_to_4096 | 1.177 / 1.114 | 1.125 / 1.082 | -6.6 / -0.7 | 25.572 / 28.485 | 28.759 / 30.813 | 1,563,048.0 / 1,563,048.0 → 1,563,056.0 / 1,563,056.0 | — |
| backup_4096_to_512 | 1.624 / 1.567 | 1.770 / 1.468 | -4.0 / -6.9 | 18.843 / 20.458 | 33.359 / 30.035 | 2,197,720.0 / 2,197,720.0 → 2,197,728.0 / 2,197,728.0 | — |
| vacuum_into_4096 | 2.144 / 2.200 | 2.233 / 2.179 | -1.5 / 1.3 | 14.621 / 15.661 | 32.645 / 34.120 | 909,192.0 / 909,192.0 → 909,208.0 / 909,208.0 | — |
| vacuum_into_1024 | 1.996 / 1.901 | 1.921 / 1.844 | -0.7 / 9.0 | 28.387 / 29.239 | 54.540 / 53.910 | 1,523,800.0 / 1,523,800.0 → 1,523,816.0 / 1,523,816.0 | — |
| generated_stored_transfer | 1.518 / 1.523 | 1.642 / 1.559 | -4.7 / 0.8 | 32.681 / 25.456 | 53.672 / 39.689 | 7,913,744.0 / 7,913,744.0 → 7,913,744.0 / 7,913,744.0 | <1.6× |
| generated_transfer_resident | 2.804 / 2.581 | 2.686 / 2.467 | 3.5 / 2.7 | 0.994 / 1.079 | 2.669 / 2.661 | 894,104.0 / 894,104.0 → 894,104.0 / 894,104.0 | — |
| generated_transfer_narrow | 2.220 / 2.180 | 2.442 / 2.196 | 11.8 / 0.8 | 4.269 / 4.250 | 10.422 / 9.331 | 984,280.0 / 984,280.0 → 984,280.0 / 984,280.0 | — |
| generated_transfer_no_index | 1.554 / 1.492 | 1.552 / 1.459 | -4.2 / 3.9 | 31.174 / 24.406 | 48.371 / 35.608 | 7,795,696.0 / 7,795,696.0 → 7,795,696.0 / 7,795,696.0 | — |
| generated_transfer_overflow | 1.679 / 1.750 | 1.696 / 1.783 | -3.5 / 4.4 | 40.981 / 30.489 | 69.508 / 54.370 | 16,619,624.0 / 16,619,624.0 → 16,619,624.0 / 16,619,624.0 | — |
| generated_transfer_nonempty | 1.363 / 1.368 | 1.453 / 1.340 | 1.4 / -1.3 | 22.108 / 19.178 | 32.130 / 25.706 | 5,476,752.0 / 5,476,752.0 → 5,476,752.0 / 5,476,752.0 | — |
| generated_transfer_small_pages | 1.869 / 1.918 | 1.973 / 1.903 | 1.8 / 1.9 | 28.001 / 29.235 | 55.242 / 55.633 | 6,866,464.0 / 6,866,464.0 → 6,866,464.0 / 6,866,464.0 | — |

## Separate common-path controls

Each runtime has 28 identities and two observations. These do not change the original-448 counts.

### default

| Family / identity | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms |
|---|---:|---:|---:|---:|---:|
| sql / /prepare_finalize//NORMAL | 5.883 / 5.741 | 5.895 / 5.914 | -0.7 / -0.9 | 5.554 / 5.645 | 32.738 / 33.381 |
| sql / /prepared_primary_key_lookup//NORMAL | 5.181 / 5.358 | 4.874 / 5.296 | -3.9 / 1.7 | 5.034 / 5.019 | 24.534 / 26.584 |
| sql / /batched_insert//NORMAL | 2.593 / 3.060 | 2.911 / 3.253 | -35.9 / -1.5 | 2.047 / 2.222 | 5.959 / 7.226 |
| sql / /batched_insert//FULL | 1.624 / 1.765 | 1.734 / 1.865 | -10.9 / -3.2 | 4.052 / 3.514 | 7.026 / 6.553 |
| sql / /single_insert_commits//NORMAL | 1.994 / 2.299 | 2.249 / 2.447 | -7.2 / -3.6 | 4.123 / 3.607 | 9.270 / 8.824 |
| sql / /single_insert_commits//FULL | 1.107 / 1.350 | 1.246 / 1.227 | -25.8 / -15.6 | 167.698 / 126.564 | 208.870 / 155.249 |
| indexed-writes / /indexed_update_same_rowid//NORMAL | 1.351 / 1.315 | 1.243 / 1.320 | 1.2 / -5.1 | 142.625 / 134.626 | 177.283 / 177.675 |
| indexed-writes / /indexed_update_changed_rowid//NORMAL | 1.485 / 1.386 | 1.362 / 1.493 | 0.6 / -0.6 | 193.871 / 178.410 | 264.017 / 266.434 |
| indexed-writes / /indexed_update_interior_pages//NORMAL | 1.793 / 1.674 | 1.653 / 1.662 | -2.7 / -4.2 | 189.605 / 181.977 | 313.422 / 302.453 |
| indexed-writes / /indexed_update_moving_rowids//NORMAL | 1.752 / 1.687 | 1.672 / 1.571 | -2.3 / -6.8 | 269.179 / 268.062 | 449.953 / 421.217 |
| indexed-writes / /indexed_update_all_values_changed//NORMAL | 1.341 / 1.305 | 1.336 / 1.337 | 9.3 / -2.5 | 141.839 / 134.850 | 189.484 / 180.242 |
| indexed-writes / /indexed_update_interior_all_values_changed//NORMAL | 1.831 / 1.676 | 1.691 / 1.720 | -2.4 / -1.6 | 190.878 / 183.315 | 322.795 / 315.279 |
| indexed-writes / /update_with_unaffected_index//NORMAL | 1.455 / 1.417 | 1.437 / 1.431 | -0.7 / 7.3 | 68.083 / 71.987 | 97.868 / 103.011 |
| query-scan / /scan/prepare/ | 8.654 / 8.307 | 8.271 / 8.174 | -0.4 / 0.0 | 1.082 / 1.091 | 8.950 / 8.915 |
| query-scan / /scan/execute/ | 2.584 / 2.618 | 2.635 / 2.617 | 1.1 / 0.1 | 4.149 / 4.154 | 10.934 / 10.869 |
| query-aggregate / /aggregate/prepare/ | 14.851 / 12.683 | 13.040 / 12.998 | -13.5 / 5.8 | 2.044 / 2.160 | 26.655 / 28.071 |
| query-aggregate / /aggregate/execute/ | 7.344 / 6.470 | 6.626 / 6.553 | -10.7 / 2.2 | 1.508 / 1.562 | 9.988 / 10.239 |
| query-sort_top100 / /sort_top100/prepare/ | 11.757 / 12.013 | 12.292 / 12.196 | 4.1 / 0.8 | 1.616 / 1.607 | 19.864 / 19.596 |
| query-sort_top100 / /sort_top100/execute/ | 5.102 / 5.223 | 5.157 / 5.222 | 0.9 / 0.6 | 2.403 / 2.414 | 12.390 / 12.608 |
| query-join / /join/prepare/ | 19.105 / 19.336 | 18.544 / 18.196 | -1.0 / -2.9 | 2.160 / 2.171 | 40.064 / 39.498 |
| query-join / /join/execute/ | 18.561 / 18.647 | 17.593 / 18.547 | -5.6 / 3.2 | 0.800 / 0.838 | 14.073 / 15.546 |
| fts / fts4/term//memory | 1.981 / 2.043 | 3.126 / 1.920 | 60.0 / -5.7 | 18.569 / 18.660 | 58.048 / 35.825 |
| fts / fts4/update-changing//memory | 3.238 / 2.890 | 2.874 / 3.043 | -8.1 / 7.0 | 7.068 / 7.541 | 20.310 / 22.945 |
| fts / fts5/term//memory | 3.006 / 2.960 | 4.030 / 2.879 | 37.8 / 0.2 | 17.061 / 17.263 | 68.754 / 49.700 |
| fts / fts5/update-changing//memory | 2.969 / 2.870 | 2.591 / 2.733 | -11.9 / -4.4 | 6.219 / 6.535 | 16.115 / 17.862 |
| rtree / rtree/range//memory | 3.375 / 3.418 | 3.180 / 3.203 | -4.0 / -3.5 | 9.813 / 9.829 | 31.205 / 31.478 |
| rtree / rtree/point//memory | 2.213 / 2.237 | 2.296 / 2.354 | 1.0 / 7.4 | 23.988 / 24.250 | 55.083 / 57.082 |
| rtree / rtree/update-changing//memory | 4.288 / 4.361 | 4.317 / 4.313 | -0.9 / 2.1 | 2.521 / 2.518 | 10.885 / 10.862 |
### untiered

| Family / identity | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms |
|---|---:|---:|---:|---:|---:|
| sql / /prepare_finalize//NORMAL | 1.032 / 0.971 | 1.018 / 1.166 | -2.0 / 7.0 | 6.017 / 5.400 | 6.123 / 6.299 |
| sql / /prepared_primary_key_lookup//NORMAL | 1.464 / 1.458 | 1.482 / 1.557 | 2.2 / 4.8 | 4.844 / 4.739 | 7.181 / 7.379 |
| sql / /batched_insert//NORMAL | 1.189 / 1.238 | 1.398 / 1.408 | -6.0 / 23.7 | 3.258 / 2.777 | 4.555 / 3.911 |
| sql / /batched_insert//FULL | 1.286 / 1.240 | 1.240 / 1.302 | -2.9 / 39.3 | 6.425 / 5.649 | 7.965 / 7.353 |
| sql / /single_insert_commits//NORMAL | 1.433 / 1.432 | 1.384 / 1.589 | -22.3 / 16.3 | 4.718 / 4.339 | 6.529 / 6.893 |
| sql / /single_insert_commits//FULL | 1.082 / 1.096 | 1.134 / 1.175 | 19.8 / -13.4 | 208.578 / 174.067 | 236.504 / 204.601 |
| indexed-writes / /indexed_update_same_rowid//NORMAL | 2.833 / 2.799 | 2.711 / 2.737 | -5.6 / -3.7 | 129.713 / 128.296 | 351.674 / 351.092 |
| indexed-writes / /indexed_update_changed_rowid//NORMAL | 2.377 / 2.419 | 2.328 / 2.320 | -0.9 / -2.3 | 180.555 / 181.504 | 420.349 / 421.041 |
| indexed-writes / /indexed_update_interior_pages//NORMAL | 2.643 / 2.668 | 2.600 / 2.598 | -1.3 / -2.9 | 180.152 / 179.626 | 468.309 / 466.625 |
| indexed-writes / /indexed_update_moving_rowids//NORMAL | 2.261 / 2.249 | 2.234 / 2.259 | -1.2 / -1.2 | 262.373 / 259.449 | 586.195 / 585.972 |
| indexed-writes / /indexed_update_all_values_changed//NORMAL | 2.872 / 2.804 | 2.712 / 2.733 | -7.4 / -3.9 | 129.150 / 129.031 | 350.314 / 352.685 |
| indexed-writes / /indexed_update_interior_all_values_changed//NORMAL | 2.720 / 2.727 | 2.671 / 2.669 | -1.7 / -2.6 | 181.116 / 180.477 | 483.757 / 481.753 |
| indexed-writes / /update_with_unaffected_index//NORMAL | 3.075 / 3.207 | 2.893 / 3.093 | -6.9 / -9.8 | 68.089 / 63.957 | 196.985 / 197.812 |
| query-scan / /scan/prepare/ | 2.123 / 2.100 | 2.180 / 2.000 | 2.7 / -1.4 | 1.105 / 1.114 | 2.408 / 2.228 |
| query-scan / /scan/execute/ | 1.013 / 1.000 | 1.015 / 0.979 | 0.3 / 1.7 | 4.153 / 4.315 | 4.214 / 4.223 |
| query-aggregate / /aggregate/prepare/ | 3.709 / 3.215 | 3.475 / 3.553 | -2.8 / 7.4 | 2.120 / 2.068 | 7.367 / 7.346 |
| query-aggregate / /aggregate/execute/ | 2.395 / 1.660 | 1.652 / 1.678 | -30.1 / -0.7 | 1.525 / 1.503 | 2.519 / 2.523 |
| query-sort_top100 / /sort_top100/prepare/ | 3.846 / 3.778 | 3.876 / 3.602 | 0.1 / -6.6 | 1.598 / 1.641 | 6.193 / 5.908 |
| query-sort_top100 / /sort_top100/execute/ | 2.235 / 2.237 | 2.274 / 2.233 | 1.2 / -0.3 | 2.368 / 2.415 | 5.384 / 5.394 |
| query-join / /join/prepare/ | 5.049 / 4.882 | 4.744 / 5.051 | -3.1 / 1.7 | 2.153 / 2.117 | 10.213 / 10.693 |
| query-join / /join/execute/ | 3.323 / 3.297 | 3.284 / 3.374 | 1.0 / 2.4 | 0.817 / 0.806 | 2.682 / 2.718 |
| fts / fts4/term//memory | 2.349 / 2.344 | 2.320 / 2.332 | 0.4 / -0.4 | 18.497 / 18.431 | 42.909 / 42.987 |
| fts / fts4/update-changing//memory | 2.636 / 2.476 | 2.368 / 2.365 | -1.7 / -3.8 | 7.518 / 7.469 | 17.801 / 17.662 |
| fts / fts5/term//memory | 3.242 / 3.267 | 3.137 / 3.203 | -2.0 / -3.2 | 16.815 / 16.694 | 52.745 / 53.462 |
| fts / fts5/update-changing//memory | 3.080 / 2.953 | 2.881 / 2.812 | 1.0 / -8.1 | 6.550 / 6.471 | 18.870 / 18.200 |
| rtree / rtree/range//memory | 2.028 / 2.027 | 2.017 / 2.068 | -0.0 / 1.3 | 9.716 / 9.687 | 19.596 / 20.035 |
| rtree / rtree/point//memory | 3.104 / 2.954 | 3.209 / 3.035 | 3.5 / 5.0 | 23.903 / 24.432 | 76.697 / 74.161 |
| rtree / rtree/update-changing//memory | 4.257 / 4.231 | 4.239 / 4.033 | 0.0 / -5.0 | 2.487 / 2.475 | 10.542 / 9.982 |

### Common-path follow-ups

| Runtime / family / scenario | Before × | v315 × | Managed change % | Ratio change % |
|---|---:|---:|---:|---:|
| default / common-sql / prepare_finalize / NORMAL | 5.763 / 5.772 | 5.969 / 6.074 | -4.9 / -0.4 | 3.6 / 5.2 |
| default / common-sql / prepared_primary_key_lookup / NORMAL | 7.426 / 6.396 | 5.282 / 6.291 | -25.7 / 0.3 | -28.9 / -1.6 |
| default / common-sql / batched_insert / NORMAL | 3.378 / 3.287 | 2.539 / 3.794 | -22.7 / 23.0 | -24.8 / 15.4 |
| default / common-sql / batched_insert / FULL | 2.317 / 2.353 | 1.695 / 1.969 | -27.9 / -15.2 | -26.8 / -16.3 |
| default / common-sql / single_insert_commits / NORMAL | 2.164 / 2.136 | 2.017 / 1.866 | -5.7 / -17.2 | -6.8 / -12.6 |
| default / common-sql / single_insert_commits / FULL | 1.105 / 1.063 | 1.062 / 1.071 | 32.9 / 8.7 | -3.9 / 0.8 |
| untiered / common-sql / prepare_finalize / NORMAL | 1.047 / 1.018 | 1.047 / 0.984 | 0.3 / -5.9 | -0.1 / -3.3 |
| untiered / common-sql / prepared_primary_key_lookup / NORMAL | 1.527 / 1.459 | 1.562 / 1.475 | 1.8 / 0.7 | 2.3 / 1.1 |
| untiered / common-sql / batched_insert / NORMAL | 1.346 / 1.325 | 1.240 / 1.320 | 12.7 / -23.4 | -7.8 / -0.3 |
| untiered / common-sql / batched_insert / FULL | 1.297 / 1.309 | 1.172 / 1.149 | 33.6 / -9.1 | -9.6 / -12.2 |
| untiered / common-sql / single_insert_commits / NORMAL | 1.466 / 1.461 | 1.399 / 1.523 | 9.5 / -15.4 | -4.6 / 4.2 |
| untiered / common-sql / single_insert_commits / FULL | 1.175 / 1.228 | 1.238 / 1.093 | -30.2 / -0.0 | 5.4 / -11.0 |

## First execution after preparation

These 49 identities per runtime measure first complete step/consume/reset after preparation and plan extraction. They include first-use JIT work; they are not cold-process startup or first-prepare measurements. They remain separate from warmed throughput.

| Runtime / family / workload | Before × | v315 × | Managed change % |
|---|---:|---:|---:|
| default / queries / scan | 48.132 / 49.936 | 51.080 / 50.162 | 1.7 / -0.2 |
| default / queries / aggregate | 229.912 / 265.279 | 277.396 / 269.008 | -2.1 / -0.8 |
| default / queries / sort_top100 | 49.462 / 45.513 | 52.126 / 53.096 | -0.8 / 0.8 |
| default / queries / join | 134.122 / 119.869 | 121.061 / 106.884 | -7.5 / -1.3 |
| default / queries / left_join | 49.028 / 44.938 | 48.070 / 48.013 | -10.4 / 7.0 |
| default / queries / full_join | 12.254 / 11.070 | 10.671 / 11.987 | -12.3 / 4.5 |
| default / queries / distinct_collation | 9.839 / 7.283 | 6.961 / 7.963 | -22.4 / 20.1 |
| default / queries / covering_range | 12.130 / 21.286 | 22.271 / 24.580 | 63.3 / 6.5 |
| default / queries / expression_index | 7.720 / 3.518 | 3.488 / 1.749 | -47.9 / 2.8 |
| default / queries / partial_index | 13.128 / 8.546 | 7.742 / 8.900 | -37.5 / 7.3 |
| default / queries / or_in | 74.829 / 90.675 | 89.458 / 56.926 | -9.9 / 4.3 |
| default / queries / correlated_subquery | 14.917 / 12.772 | 12.428 / 13.453 | -13.8 / -2.9 |
| default / queries / derived_table | 32.626 / 26.672 | 32.765 / 28.695 | -2.4 / 12.4 |
| default / queries / union_all | 64.817 / 82.949 | 85.215 / 71.163 | -0.2 / -1.4 |
| default / queries / intersect | 39.029 / 41.058 | 41.950 / 40.382 | -0.1 / 0.5 |
| default / queries / cte_materialized | 29.345 / 30.742 | 20.848 / 26.544 | -3.8 / 2.8 |
| default / queries / recursive_cte | 207.433 / 205.356 | 211.519 / 198.103 | 2.0 / -1.7 |
| default / queries / window_rank | 18.996 / 18.695 | 18.141 / 19.116 | 7.0 / 1.2 |
| default / queries / window_frame | 89.444 / 101.990 | 98.835 / 103.438 | -1.7 / -3.6 |
| default / builtins / core_text | 19.514 / 19.206 | 20.421 / 19.412 | -0.0 / -2.4 |
| default / builtins / core_numeric | 22.300 / 22.899 | 23.791 / 22.628 | 7.5 / -2.8 |
| default / builtins / concat | 3.735 / 3.407 | 3.638 / 3.538 | -11.3 / -0.1 |
| default / builtins / unicode | 10.323 / 10.192 | 11.080 / 10.547 | 3.2 / -2.1 |
| default / builtins / format_integer | 23.209 / 24.148 | 13.226 / 21.703 | 10.0 / 1.1 |
| default / builtins / format_real | 14.109 / 17.828 | 16.807 / 17.257 | -3.5 / -11.0 |
| default / builtins / date_parse | 9.598 / 8.539 | 9.919 / 8.792 | 4.5 / 5.4 |
| default / builtins / date_format | 5.131 / 4.606 | 4.505 / 4.344 | -5.6 / -9.5 |
| default / builtins / date_diff | 5.713 / 5.930 | 4.959 / 5.974 | -6.4 / 26.2 |
| default / builtins / json_text_extract | 21.108 / 20.764 | 20.110 / 21.421 | 1.9 / -1.8 |
| default / builtins / jsonb_extract | 1.996 / 2.232 | 2.515 / 2.172 | 30.4 / 15.1 |
| default / builtins / json_operators | 3.001 / 2.828 | 2.931 / 3.036 | 9.0 / -0.2 |
| default / builtins / json_construct | 6.615 / 6.026 | 6.396 / 6.015 | 2.8 / -5.1 |
| default / builtins / jsonb_construct | 7.893 / 7.610 | 8.016 / 8.337 | -8.1 / -1.4 |
| default / builtins / json_validate | 3.169 / 3.418 | 2.918 / 3.207 | -4.4 / -2.9 |
| default / builtins / json5 | 2.656 / 2.558 | 2.521 / 3.680 | -4.7 / 34.6 |
| default / builtins / json_mutate | 4.096 / 3.777 | 3.522 / 3.651 | -4.6 / -8.9 |
| default / builtins / jsonb_mutate | 1.773 / 1.794 | 1.808 / 1.796 | -0.3 / 14.1 |
| default / builtins / json_patch | 5.670 / 4.887 | 3.904 / 4.868 | -12.6 / -7.2 |
| default / builtins / json_insert_array | 1.961 / 1.684 | 1.564 / 1.603 | -11.0 / 8.9 |
| default / builtins / json_pretty | 98.984 / 104.637 | 105.905 / 103.279 | -1.1 / -5.8 |
| default / builtins / json_aggregate | 29.843 / 30.348 | 31.704 / 31.182 | 2.9 / -4.0 |
| default / builtins / jsonb_aggregate | 1.491 / 1.670 | 1.645 / 1.601 | -9.5 / 7.3 |
| default / builtins / json_window | 260.092 / 324.128 | 332.362 / 305.310 | 1.3 / -2.0 |
| default / builtins / json_each | 126.917 / 106.482 | 127.557 / 125.818 | 4.6 / -1.7 |
| default / builtins / json_tree | 22.465 / 21.121 | 21.554 / 20.758 | -10.7 / -2.7 |
| default / builtins / jsonb_each | 20.793 / 11.725 | 19.356 / 19.788 | -5.4 / -4.5 |
| default / builtins / jsonb_tree | 1.524 / 1.981 | 2.044 / 1.990 | -16.6 / -1.0 |
| default / builtins / pragma_tables | 410.497 / 530.755 | 538.433 / 547.417 | 1.1 / -4.2 |
| default / builtins / pragma_indexes | 109.021 / 188.808 | 179.994 / 178.361 | 3.0 / -5.8 |
| untiered / queries / scan | 110.398 / 112.796 | 113.459 / 113.141 | -0.8 / -0.1 |
| untiered / queries / aggregate | 508.730 / 508.083 | 454.414 / 489.975 | -7.8 / -7.5 |
| untiered / queries / sort_top100 | 85.180 / 79.359 | 83.125 / 88.894 | 2.3 / -1.1 |
| untiered / queries / join | 328.994 / 328.808 | 339.987 / 319.135 | 1.1 / -1.5 |
| untiered / queries / left_join | 88.543 / 99.820 | 75.626 / 86.284 | -1.9 / -7.1 |
| untiered / queries / full_join | 19.073 / 20.617 | 29.598 / 18.757 | 52.6 / 3.2 |
| untiered / queries / distinct_collation | 13.913 / 14.128 | 14.070 / 13.881 | 5.7 / -1.4 |
| untiered / queries / covering_range | 2.839 / 3.700 | 2.388 / 2.919 | 12.9 / -19.4 |
| untiered / queries / expression_index | 2.813 / 2.739 | 2.763 / 4.367 | 2.3 / 57.7 |
| untiered / queries / partial_index | 18.413 / 19.502 | 17.839 / 19.476 | 5.7 / -1.6 |
| untiered / queries / or_in | 273.513 / 217.459 | 251.703 / 254.339 | 1.5 / -3.6 |
| untiered / queries / correlated_subquery | 21.122 / 21.061 | 55.701 / 19.328 | 163.2 / -3.1 |
| untiered / queries / derived_table | 71.275 / 72.365 | 58.790 / 60.155 | -0.3 / -2.4 |
| untiered / queries / union_all | 157.350 / 157.738 | 88.153 / 164.386 | 1.4 / 0.9 |
| untiered / queries / intersect | 95.230 / 96.877 | 86.888 / 97.969 | 3.8 / -0.1 |
| untiered / queries / cte_materialized | 58.511 / 58.917 | 59.539 / 57.146 | 1.2 / -3.8 |
| untiered / queries / recursive_cte | 607.652 / 610.895 | 530.974 / 547.988 | -2.5 / -2.8 |
| untiered / queries / window_rank | 36.609 / 37.654 | 32.622 / 33.318 | -2.4 / -3.5 |
| untiered / queries / window_frame | 304.461 / 268.483 | 311.619 / 315.466 | -2.7 / -1.7 |
| untiered / builtins / core_text | 43.419 / 42.559 | 43.495 / 42.646 | -2.4 / -1.4 |
| untiered / builtins / core_numeric | 46.311 / 44.690 | 44.187 / 46.516 | -1.8 / -0.5 |
| untiered / builtins / concat | 6.288 / 6.485 | 5.407 / 5.433 | -0.7 / -12.9 |
| untiered / builtins / unicode | 18.339 / 19.607 | 20.027 / 20.014 | -6.8 / -0.2 |
| untiered / builtins / format_integer | 24.770 / 23.887 | 23.001 / 24.510 | -3.6 / -0.6 |
| untiered / builtins / format_real | 14.914 / 15.928 | 15.796 / 16.989 | -8.2 / 6.5 |
| untiered / builtins / date_parse | 17.765 / 18.400 | 17.373 / 15.588 | -6.2 / -1.6 |
| untiered / builtins / date_format | 5.048 / 5.206 | 5.312 / 5.766 | -6.9 / 5.8 |
| untiered / builtins / date_diff | 10.168 / 10.043 | 10.819 / 9.344 | 5.5 / -5.8 |
| untiered / builtins / json_text_extract | 31.886 / 35.097 | 32.983 / 33.418 | -3.3 / -0.4 |
| untiered / builtins / jsonb_extract | 3.246 / 3.206 | 2.993 / 3.239 | -4.1 / -4.7 |
| untiered / builtins / json_operators | 6.565 / 7.327 | 7.387 / 7.658 | 5.3 / 9.5 |
| untiered / builtins / json_construct | 13.729 / 11.858 | 12.398 / 11.159 | -6.6 / 3.6 |
| untiered / builtins / jsonb_construct | 9.745 / 9.572 | 8.791 / 9.685 | -7.7 / 3.1 |
| untiered / builtins / json_validate | 5.246 / 5.411 | 4.566 / 4.485 | -10.0 / -1.0 |
| untiered / builtins / json5 | 3.795 / 3.051 | 3.339 / 3.394 | -8.7 / -11.4 |
| untiered / builtins / json_mutate | 9.385 / 9.820 | 9.253 / 9.135 | -3.6 / -1.9 |
| untiered / builtins / jsonb_mutate | 2.268 / 2.327 | 2.531 / 2.480 | 12.4 / 2.5 |
| untiered / builtins / json_patch | 12.552 / 12.505 | 12.516 / 11.918 | -1.2 / 2.9 |
| untiered / builtins / json_insert_array | 1.937 / 2.311 | 2.083 / 2.382 | 2.1 / 0.6 |
| untiered / builtins / json_pretty | 292.198 / 302.104 | 267.421 / 271.977 | -13.0 / -11.9 |
| untiered / builtins / json_aggregate | 42.257 / 44.701 | 40.593 / 43.141 | -2.9 / -2.0 |
| untiered / builtins / jsonb_aggregate | 2.027 / 2.374 | 1.894 / 2.079 | -17.1 / 4.7 |
| untiered / builtins / json_window | 591.857 / 773.262 | 857.383 / 868.911 | -3.6 / -2.9 |
| untiered / builtins / json_each | 306.473 / 344.576 | 320.717 / 334.617 | -1.1 / -2.4 |
| untiered / builtins / json_tree | 33.077 / 28.905 | 30.660 / 28.244 | -11.2 / 10.5 |
| untiered / builtins / jsonb_each | 12.389 / 19.364 | 16.211 / 14.781 | 10.0 / -16.6 |
| untiered / builtins / jsonb_tree | 1.574 / 1.578 | 1.527 / 2.693 | -1.6 / 71.4 |
| untiered / builtins / pragma_tables | 1,136.233 / 1,824.946 | 1,751.692 / 1,774.315 | -3.8 / 0.4 |
| untiered / builtins / pragma_indexes | 298.296 / 375.883 | 359.197 / 359.021 | -8.2 / -1.5 |

### First-execution follow-ups

| Originally flagged workload | Primary time change % | Follow-up time change % | Follow-up × |
|---|---:|---:|---:|
| default / jsonb_extract | 30.4 / 15.1 | -1.5 / 1.7 | 2.401 / 2.159 |

## Async verification

These ratios divide async time by **managed synchronous** time, not SQLite time. They are outside the 448 inventory.

| Scenario | Async / managed sync × |
|---|---:|
| prepared-read-1 | 6.708 / 7.416 |
| prepared-read-128 | 1.181 / 1.149 |
| query-scan-1024 | 1.190 / 1.369 |
| stream-scan-1024 | 2.081 / 2.218 |
| cpu-aggregate-65536 | 0.962 / 1.010 |
| blob-read-1MiB | 1.422 / 1.639 |
| commit-checkpoint-normal | 1.292 / 1.472 |
| commit-checkpoint-full | 1.209 / 1.412 |

Forced suspension was observed in both runs. Invocation latency was 31.3 / 18.4 µs. Outstanding requests, retained input bytes and rejected requests all ended at zero.
