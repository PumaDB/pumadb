# Fresh 448-scenario three-platform performance inventory

Five cumulative counts; both unrounded independent ratios must be strictly below the threshold. Slowdown = managed median / native median. Hosts are independent; Windows HAS_MOVED remains unavailable in the 448 denominator. Historical drift is observational, not a matched engine comparison.

The current M19 C143 engine is measured against pinned SQLite 3.54.0 with the established fixtures, warmups, sample counts, result checks and untiered .NET runtime policy. Each host completes two independent runs in opposite family order. No production source, native library or timed benchmark implementation was changed for this run.

| Platform | Measured / population | <1× | <1.2× | <1.6× | <2× | <5× |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| macOS arm64 | 448 / 448 | 75 | 168 | 261 | 331 | 441 |
| Windows x64 | 447 / 448 | 76 | 124 | 218 | 305 | 442 |
| Ubuntu 24 x64 VM | 448 / 448 | 65 | 112 | 199 | 240 | 434 |

Windows measures 447 cases: SQLite win32 does not implement `SQLITE_FCNTL_HAS_MOVED`. Its unavailable control stays in the 448 denominator and never counts as passing.


## Selected usage scenarios

Native slowdown ratios, run 1 / run 2, from the original full inventory. Indexed-update rows use the retained long-batch controls; SQL reads/inserts use their original batches. The table uses the same untiered runtime policy as all 448 rows.

| Scenario | macOS × | Windows × | Ubuntu VM × |
| --- | ---: | ---: | ---: |
| Prepared point lookup | 1.086 / 1.102 | 1.322 / 1.266 | 1.301 / 1.318 |
| Batched insert, WAL/NORMAL | 1.297 / 1.186 | 1.188 / 1.178 | 1.345 / 1.184 |
| Batched insert, WAL/FULL | 1.284 / 1.169 | 1.130 / 1.121 | 1.038 / 1.220 |
| Single insert commit, WAL/NORMAL | 1.310 / 1.263 | 1.817 / 1.885 | 1.593 / 1.491 |
| Single insert commit, WAL/FULL | 1.104 / 1.132 | 1.178 / 1.221 | 1.364 / 1.197 |
| Indexed update, same rowid | 1.125 / 1.108 | 1.717 / 1.722 | 2.311 / 2.633 |
| Indexed update, interior pages | 1.092 / 1.074 | 1.639 / 1.636 | 2.306 / 2.482 |
| Update with unaffected index | 1.277 / 1.264 | 2.388 / 2.402 | 2.170 / 2.564 |
| SQL scan | 0.797 / 0.800 | 1.114 / 1.177 | 0.974 / 0.976 |
| Covering index range | 1.881 / 1.844 | 2.571 / 2.394 | 2.592 / 2.587 |
| SQL join | 2.282 / 2.285 | 3.593 / 3.636 | 3.186 / 3.263 |
| Scalar callback scan | 2.212 / 2.238 | 2.543 / 2.493 | 4.518 / 4.033 |
| FTS5 term | 2.591 / 2.467 | 2.078 / 2.095 | 2.903 / 2.913 |
| FTS5 insert | 6.818 / 7.020 | 7.350 / 7.331 | 11.055 / 11.760 |
| RTREE point | 1.853 / 1.782 | 2.103 / 2.072 | 2.795 / 2.691 |

## Change from the previous complete M18 inventory

Net change in cumulative passing counts. These are separate dated full sweeps; timing drift and implementation effects cannot be separated by this table. Supplemental matched comparisons are reported separately when available.

| Platform | <1× | <1.2× | <1.6× | <2× | <5× |
| --- | ---: | ---: | ---: | ---: | ---: |
| macOS arm64 | -7 | -12 | +2 | -12 | -1 |
| Windows x64 | +0 | -11 | -13 | -15 | +1 |
| Ubuntu 24 x64 VM | -3 | +4 | -2 | -19 | +0 |

## Matched macOS arm64 follow-up

A separate 116-scenario AB/BA comparison reruns archived M18 and current M19 with identical harness bytes and native libraries. It does not replace either observation in the 448-scenario inventory. All matched timings and ratios (`docs/performance/performance-fresh448-20261024-macos-matched-scenarios.md`).

**21 repeated >10% flags remain; 0 are in the protected common SQL/read/write controls measured in this follow-up.** The original historical flags remain in the full-inventory details; use this matched history to assess their reproducibility.

| Matched flag | Current slowdown × | Managed time change % | Ratio change % |
| --- | ---: | ---: | ---: |
| m5-prepare :: table_query_24_indexes / held_read / string | 1.368 / 1.267 | +20.2 / +24.7 | +41.2 / +16.0 |
| m5-prepare :: table_query_24_indexes / autocommit / string | 1.485 / 1.349 | +49.6 / +23.2 | +41.9 / +21.6 |
| m5-prepare :: table_query_24_indexes / autocommit / preencoded_utf8 | 1.257 / 1.287 | +37.3 / +22.7 | +21.8 / +17.4 |
| queries :: aggregate / prepare | 2.704 / 2.659 | +17.2 / +14.5 | +13.4 / +13.0 |
| queries :: sort_top100 / prepare | 1.865 / 1.850 | +18.1 / +16.0 | +17.7 / +20.4 |
| queries :: join / prepare | 4.661 / 4.561 | +17.6 / +17.6 | +11.9 / +17.0 |
| queries :: left_join / prepare | 3.586 / 3.766 | +14.6 / +22.7 | +13.5 / +20.5 |
| queries :: full_join / prepare | 2.812 / 2.700 | +11.5 / +11.5 | +13.7 / +9.2 |
| queries :: distinct_collation / prepare | 1.963 / 1.960 | +9.8 / +22.1 | +24.7 / +22.7 |
| queries :: covering_range / prepare | 2.240 / 2.101 | +35.8 / +26.5 | +38.6 / +23.9 |
| queries :: expression_index / prepare | 2.121 / 2.062 | +37.9 / +17.4 | +16.3 / +14.3 |
| queries :: partial_index / prepare | 2.379 / 2.366 | +21.6 / +20.8 | +23.8 / +22.5 |
| queries :: or_in / prepare | 1.953 / 1.873 | +28.1 / +13.8 | +15.6 / +11.3 |
| queries :: correlated_subquery / prepare | 3.010 / 2.983 | +11.9 / +7.3 | +11.4 / +11.4 |
| queries :: derived_table / prepare | 3.045 / 2.707 | +14.6 / +12.4 | +15.9 / +7.1 |
| queries :: union_all / prepare | 2.878 / 2.846 | +14.5 / +19.5 | +17.3 / +14.3 |
| queries :: intersect / prepare | 1.876 / 1.925 | +15.6 / +17.6 | +18.9 / +21.0 |
| queries :: intersect / execute | 0.522 / 0.545 | +13.6 / +10.9 | +4.8 / +9.9 |
| queries :: recursive_cte / prepare | 2.921 / 3.067 | +20.3 / +17.2 | +9.6 / +16.1 |
| queries :: window_rank / prepare | 1.301 / 1.340 | +15.7 / +23.6 | +17.2 / +19.0 |
| api :: scalar_callback_scan | 2.210 / 2.261 | +41.7 / +29.8 | +40.8 / +38.0 |

## Matched Windows x64 follow-up

A separate 23-scenario AB/BA comparison reruns archived M18 and current M19 with identical harness bytes and native libraries. It does not replace either observation in the 448-scenario inventory. All matched timings and ratios (`docs/performance/performance-fresh448-20261024-windows-matched-scenarios.md`).

**2 repeated >10% flags remain; 2 are in the protected common SQL/read/write controls measured in this follow-up.** The original historical flags remain in the full-inventory details; use this matched history to assess their reproducibility.

| Matched flag | Current slowdown × | Managed time change % | Ratio change % |
| --- | ---: | ---: | ---: |
| m7-dml :: after_insert_trigger_audit / NORMAL | 1.785 / 1.822 | +10.3 / +10.1 | +5.0 / +11.5 |
| m7-dml :: update_with_unaffected_index / NORMAL | 2.199 / 2.185 | +10.8 / +10.0 | +7.1 / +4.7 |

## Reproduction and evidence

The source manifests, setup corrections and per-host build receipts are retained under `artifacts/full448-20261024/`. Both remote hosts use isolated `~/pumadb/artifacts/full448-20261024/c2/` directories. Their established native SQLite references were hash-verified before being copied. The Windows and Ubuntu production-source maps exactly match macOS C143; all six timed harness DLLs are byte-identical across hosts. SDK 10.0.401, runtime 10.0.12, Release and `DOTNET_TieredCompilation=0` are retained. Full parity suites and default-runtime/async controls were not rerun by this performance-only request.

Run `python3 tools/run-m15-baseline.py --prefix <new-prefix> --archive <verified-frozen-archive> --reuse-archive`, then `python3 tools/report-m15-baseline.py --prefix <new-prefix>`. The runner verifies the engine, source and native hashes before and after timing and refuses to overwrite raw evidence. The platform report verifies every original identity and its operations, SQL, expected results, contract and native plan against the prior inventory where those fields exist. Full per-scenario paired times, samples, allocations and comparison caveats remain in the raw reports.

Machine-readable platform report (`benchmarks/results/fresh448-20261024-platforms.json`).

## macOS arm64

448 scenarios with both ratios and timings (`docs/performance/performance-fresh448-20261024-macos-scenarios.md`); absolute times and historical changes as CSV (`benchmarks/results/fresh448-20261024-macos-times.csv`).

Measured 2026-10-25T02:13:38.233081+00:00 through 2026-10-25T02:17:01.326408+00:00. Engine SHA-256 `d08e91398d049192662f60ec3726d9d37585df313e44f2d3b51da1f7540c819a`. Missing 73 / 100 passes to reach 241 below 1.2× / 361 below 1.6×.

| Group | Population | <1× | <1.2× | <1.6× | <2× | <5× |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Primitive controls | 69 | 35 | 57 | 66 | 67 | 69 |
| Storage controls | 37 | 7 | 21 | 30 | 34 | 36 |
| Shared SQL preparation | 107 | 4 | 18 | 42 | 66 | 104 |
| Ordinary SQL and DML controls | 35 | 6 | 28 | 35 | 35 | 35 |
| Query and aggregate execution | 30 | 6 | 9 | 14 | 19 | 30 |
| JSON and scalar execution | 33 | 0 | 4 | 19 | 29 | 33 |
| Managed callbacks and API | 14 | 2 | 5 | 10 | 12 | 14 |
| RTREE | 10 | 1 | 2 | 3 | 9 | 10 |
| FTS reads | 62 | 14 | 14 | 19 | 28 | 62 |
| FTS writes and merge | 39 | 0 | 8 | 15 | 20 | 36 |
| Transfer and maintenance | 12 | 0 | 2 | 8 | 12 | 12 |

### Common reads and writes

Paired ratios for every common SQL, indexed-write and selected query control. Historical changes compare dated sweeps; they do not isolate an engine change.

| Scenario | Slowdown × | Historical slowdown × | Managed time change % | Ratio change % |
| --- | ---: | ---: | ---: | ---: |
| m6-execution :: prepared_expression_held_read | 1.088 / 1.125 | 1.097 / 1.157 | -0.1 / -2.7 | -0.8 / -2.8 |
| m6-execution :: prepared_expression_autocommit | 1.197 / 1.169 | 1.146 / 1.124 | +3.7 / +3.3 | +4.4 / +4.1 |
| m6-execution :: prepared_primary_key_lookup | 1.085 / 1.131 | 1.093 / 1.076 | +0.8 / +2.3 | -0.7 / +5.2 |
| m6-execution :: prepared_narrow_scan_ordered | 1.031 / 1.026 | 0.949 / 1.049 | +5.1 / +3.9 | +8.6 / -2.2 |
| m6-execution :: prepared_narrow_scan_unordered | 1.065 / 1.054 | 1.001 / 1.063 | +6.4 / +3.5 | +6.5 / -0.9 |
| m6-execution :: prepared_wide_projection_scan_unordered | 0.635 / 0.611 | 0.603 / 0.610 | +6.7 / +4.9 | +5.4 / +0.2 |
| m6-execution :: sparse_parameter_name_and_index | 0.442 / 0.356 | 0.437 / 0.341 | +4.1 / +4.1 | +1.3 / +4.5 |
| m7-dml :: strict_checked_generated_unique_insert / NORMAL | 1.206 / 1.179 | 1.144 / 1.156 | +4.0 / +1.9 | +5.4 / +2.0 |
| m7-dml :: after_insert_trigger_audit / NORMAL | 1.199 / 1.149 | 1.100 / 1.117 | +7.0 / +8.4 | +9.0 / +2.9 |
| m7-dml :: indexed_update_same_rowid / NORMAL | 1.065 / 1.048 | 1.015 / 1.004 | +0.7 / +3.9 | +5.0 / +4.3 |
| m7-dml :: indexed_update_changed_rowid / NORMAL | 1.206 / 1.164 | 1.161 / 1.182 | +1.0 / -0.8 | +3.8 / -1.5 |
| m7-dml :: foreign_key_parent_lookup_insert / NORMAL | 1.037 / 1.004 | 0.971 / 0.972 | +5.3 / +7.5 | +6.8 / +3.3 |
| m7-dml :: indexed_update_interior_pages / NORMAL | 0.963 / 0.951 | 0.947 / 0.930 | +2.3 / +2.6 | +1.7 / +2.2 |
| m7-dml :: indexed_update_moving_rowids / NORMAL | 1.146 / 1.152 | 1.148 / 1.120 | -0.6 / +2.9 | -0.2 / +2.9 |
| m7-dml :: indexed_update_all_values_changed / NORMAL | 1.115 / 1.131 | 1.057 / 1.058 | +4.5 / +12.2 | +5.5 / +6.9 |
| m7-dml :: indexed_update_interior_all_values_changed / NORMAL | 1.198 / 1.181 | 1.167 / 1.172 | +2.9 / +2.4 | +2.7 / +0.7 |
| m7-dml :: update_with_unaffected_index / NORMAL | 1.300 / 1.263 | 1.228 / 1.214 | +0.5 / +4.0 | +5.9 / +4.0 |
| m7-dml-long :: indexed_update_same_rowid / NORMAL | 1.125 / 1.108 | 1.044 / 1.063 | +5.5 / +1.5 | +7.7 / +4.2 |
| m7-dml-long :: indexed_update_changed_rowid / NORMAL | 1.195 / 1.189 | 1.157 / 1.171 | +5.2 / +1.4 | +3.3 / +1.6 |
| m7-dml-long :: indexed_update_interior_pages / NORMAL | 1.092 / 1.074 | 1.029 / 1.044 | +5.0 / +1.8 | +6.2 / +2.9 |
| m7-dml-long :: indexed_update_moving_rowids / NORMAL | 1.054 / 1.031 | 1.005 / 1.022 | +4.4 / +2.3 | +4.9 / +0.9 |
| m7-dml-long :: indexed_update_all_values_changed / NORMAL | 1.129 / 1.116 | 1.036 / 1.097 | +7.0 / +0.8 | +9.0 / +1.7 |
| m7-dml-long :: indexed_update_interior_all_values_changed / NORMAL | 1.123 / 1.113 | 1.056 / 1.088 | +7.3 / +2.7 | +6.4 / +2.4 |
| m7-dml-long :: update_with_unaffected_index / NORMAL | 1.277 / 1.264 | 1.164 / 1.139 | +6.5 / +7.5 | +9.6 / +11.0 |
| sql :: prepare_finalize / NORMAL | 1.095 / 1.115 | 1.087 / 1.035 | -7.1 / +4.5 | +0.7 / +7.8 |
| sql :: prepared_primary_key_lookup / NORMAL | 1.086 / 1.102 | 1.058 / 1.078 | +2.1 / +2.8 | +2.6 / +2.2 |
| sql :: batched_insert / NORMAL | 1.297 / 1.186 | 1.082 / 1.031 | +16.1 / +5.9 | +19.9 / +15.0 |
| sql :: batched_insert / FULL | 1.284 / 1.169 | 1.090 / 1.111 | +20.5 / -2.9 | +17.7 / +5.2 |
| sql :: single_insert_commits / NORMAL | 1.310 / 1.263 | 1.439 / 1.453 | -9.6 / -15.8 | -8.9 / -13.1 |
| sql :: single_insert_commits / FULL | 1.104 / 1.132 | 1.235 / 1.186 | -4.6 / -9.8 | -10.6 / -4.5 |
| queries :: scan / execute | 0.797 / 0.800 | 0.788 / 0.726 | -0.8 / +6.1 | +1.1 / +10.2 |
| queries :: join / execute | 2.282 / 2.285 | 2.218 / 2.242 | +2.6 / +2.0 | +2.9 / +1.9 |
| queries :: covering_range / execute | 1.881 / 1.844 | 1.797 / 1.720 | +5.3 / +4.6 | +4.6 / +7.2 |
| queries :: expression_index / execute | 1.822 / 1.782 | 1.816 / 1.744 | +24.9 / +3.1 | +0.3 / +2.2 |
| queries :: partial_index / execute | 2.038 / 1.986 | 1.913 / 2.110 | +1.1 / -3.0 | +6.5 / -5.9 |

### Largest remaining slowdowns

| Scenario | Slowdown × | Comparison caveat |
| --- | ---: | --- |
| m2-vfs :: shared_owner_churn | 55.284 / 57.621 | generic range-lock diagnostic; database_* controls represent the production database-lock path |
| extensions :: fts5 / insert / memory / one batch transaction | 6.818 / 7.020 | — |
| fts-maintenance :: update-batch / memory | 6.684 / 6.657 | — |
| extensions :: fts5 / delete / memory / one batch transaction | 6.184 / 6.189 | — |
| builtins :: json_tree / prepare | 5.572 / 5.265 | — |
| builtins :: json_each / prepare | 5.358 / 5.499 | — |
| parity-functions :: json_filtered_key / prepare | 4.559 / 5.324 | — |
| queries :: join / prepare | 4.457 / 4.791 | — |
| fts-merge :: crisis-inserts / WAL/NORMAL | 4.479 / 4.689 | — |
| fts-maintenance :: wal-update-batch / WAL/NORMAL | 4.449 / 4.352 | — |
| fts-maintenance :: wal-update-batch / WAL/FULL | 4.148 / 4.075 | — |
| extensions :: fts4 / insert / memory / one batch transaction | 3.980 / 4.030 | — |

### Historical slowdown flags

40 scenarios exceed +10% in both raw managed observations or both native-ratio observations; 1 are common controls. These are investigation targets, not matched-comparison findings. All flags remain visible, including cases where only the native denominator changed.

| Scenario | Current slowdown × | Managed time change % | Native time change % | Ratio change % |
| --- | ---: | ---: | ---: | ---: |
| m1-codecs-values :: declared_affinity_numeric | 1.041 / 1.064 | +12.4 / +15.1 | +5.3 / +5.9 | +6.7 / +8.7 |
| m1-codecs-values :: decimal_exponent_utf8 | 1.273 / 1.233 | +16.1 / +12.2 | +8.7 / +2.2 | +6.8 / +9.8 |
| m5-prepare :: aliased_expression / held_read / preencoded_utf8 | 1.158 / 1.167 | +13.2 / +17.9 | +9.9 / +9.8 | +3.0 / +7.3 |
| m5-prepare :: table_query_24_indexes / held_read / string | 1.345 / 1.304 | +11.6 / +21.8 | -8.1 / -3.8 | +21.5 / +26.7 |
| m5-prepare :: table_query_24_indexes / held_read / preencoded_utf8 | 1.326 / 1.270 | +23.4 / +18.9 | -2.2 / -1.1 | +26.1 / +20.3 |
| m5-prepare :: table_query_24_indexes / autocommit / string | 1.319 / 1.283 | +16.3 / +13.3 | -4.7 / -1.4 | +22.0 / +14.8 |
| m5-prepare :: table_query_24_indexes / autocommit / preencoded_utf8 | 1.340 / 1.302 | +10.5 / +21.4 | -7.6 / +0.4 | +19.6 / +20.9 |
| m7-maintenance :: blob_write_32_bytes_in_64k / NORMAL | 0.333 / 0.398 | +3.8 / +14.0 | -75.1 / -9.8 | +317.5 / +26.3 |
| sql :: batched_insert / NORMAL | 1.297 / 1.186 | +16.1 / +5.9 | -3.2 / -7.9 | +19.9 / +15.0 |
| queries :: aggregate / prepare | 2.671 / 2.688 | +15.4 / +14.2 | +2.7 / +1.5 | +12.4 / +12.5 |
| queries :: sort_top100 / prepare | 1.886 / 1.821 | +11.2 / +16.6 | -9.5 / -1.3 | +22.9 / +18.2 |
| queries :: join / prepare | 4.457 / 4.791 | +12.1 / +21.4 | +3.2 / +1.4 | +8.6 / +19.7 |
| queries :: left_join / prepare | 3.466 / 3.465 | +12.1 / +14.8 | +1.5 / +2.1 | +10.4 / +12.5 |
| queries :: distinct_collation / prepare | 1.959 / 1.960 | +25.2 / +23.8 | +4.6 / +1.6 | +19.7 / +21.8 |
| queries :: covering_range / prepare | 2.066 / 2.012 | +15.6 / +24.6 | -10.0 / +4.1 | +28.4 / +19.7 |
| queries :: expression_index / prepare | 2.057 / 2.182 | +14.6 / +20.1 | +4.5 / -2.1 | +9.6 / +22.6 |
| queries :: partial_index / prepare | 2.454 / 2.267 | +11.2 / +16.0 | +0.4 / +0.1 | +10.7 / +15.9 |
| queries :: or_in / prepare | 1.889 / 1.937 | +31.1 / +20.7 | +17.7 / +3.7 | +11.4 / +16.3 |
| queries :: derived_table / prepare | 2.837 / 2.810 | +13.7 / +12.4 | +9.1 / +0.9 | +4.3 / +11.5 |
| queries :: union_all / prepare | 2.767 / 2.793 | +10.6 / +13.3 | -2.1 / -1.8 | +13.0 / +15.4 |
| queries :: intersect / prepare | 1.831 / 1.811 | +20.8 / +12.8 | +6.6 / -1.8 | +13.4 / +14.9 |
| queries :: recursive_cte / prepare | 3.012 / 2.864 | +23.1 / +12.6 | +11.0 / -0.4 | +10.9 / +13.0 |
| queries :: window_rank / prepare | 1.312 / 1.383 | +20.3 / +26.1 | +3.5 / +3.3 | +16.3 / +22.0 |
| builtins :: json_each / prepare | 5.358 / 5.499 | +15.2 / +11.9 | +1.5 / -1.3 | +13.5 / +13.3 |
| builtins :: json_tree / prepare | 5.572 / 5.265 | +19.0 / +11.3 | +2.1 / +1.6 | +16.6 / +9.6 |
| api :: scalar_callback_scan | 2.212 / 2.238 | +40.3 / +42.1 | -1.9 / -0.9 | +43.0 / +43.5 |
| extensions :: rtree / delete / memory / one batch transaction | 2.085 / 1.962 | +12.4 / +10.1 | +0.8 / +4.6 | +11.5 / +5.3 |
| extensions :: fts5 / delete / memory / one batch transaction | 6.184 / 6.189 | +10.8 / +10.5 | +1.5 / +1.0 | +9.2 / +9.4 |
| fts-lookup :: phrase-warm | 0.174 / 0.169 | +12.0 / +9.3 | -0.7 / -0.9 | +12.8 / +10.3 |
| fts-lookup :: detail-none | 2.618 / 2.395 | +20.3 / +19.8 | +6.2 / +25.0 | +13.2 / -4.2 |
| fts-merge :: step-none / WAL/NORMAL | 1.308 / 1.539 | +87.4 / +16.5 | +144.0 / +41.4 | -23.2 / -17.6 |
| fts-merge :: step-column / WAL/NORMAL | 1.579 / 1.354 | +25.6 / +22.3 | -25.3 / +10.9 | +68.1 / +10.3 |
| parity-functions :: median_unsorted / prepare | 3.021 / 3.211 | +21.9 / +17.8 | +7.1 / -0.8 | +13.8 / +18.8 |
| parity-functions :: median_covering_filtered / prepare | 2.812 / 2.879 | +12.2 / +13.8 | +0.8 / +3.2 | +11.3 / +10.3 |
| parity-functions :: median_distinct / prepare | 2.888 / 2.932 | +29.4 / +37.3 | +7.7 / +13.3 | +20.2 / +21.1 |
| parity-functions :: median_expression / prepare | 3.061 / 3.290 | +18.9 / +19.3 | +6.3 / +0.8 | +11.8 / +18.3 |
| parity-functions :: aggregate_covering_control / prepare | 3.212 / 3.428 | +13.6 / +10.3 | +7.3 / -1.7 | +5.9 / +12.2 |
| parity-functions :: percentiles_unsorted / prepare | 3.376 / 3.542 | +15.5 / +15.1 | +8.6 / +2.2 | +6.4 / +12.6 |
| parity-functions :: median_sliding_32 / execute | 0.724 / 0.697 | +10.6 / +11.6 | -3.5 / +4.8 | +14.7 / +6.5 |
| parity-maintenance :: generated_transfer_small_pages | 1.447 / 1.534 | +22.2 / +11.0 | +19.9 / -11.0 | +1.9 / +24.7 |

## Windows x64

447 scenarios with both ratios and timings (`docs/performance/performance-fresh448-20261024-windows-scenarios.md`); absolute times and historical changes as CSV (`benchmarks/results/fresh448-20261024-windows-times.csv`).

Measured 2026-10-25T02:17:14.595062+00:00 through 2026-10-25T02:24:06.587082+00:00. Engine SHA-256 `e14c6c7b4f00cbd5137dfa0a5e59acd4a0a4247c155246bf4e97016216138d66`. Missing 117 / 143 passes to reach 241 below 1.2× / 361 below 1.6×.

| Group | Population | <1× | <1.2× | <1.6× | <2× | <5× |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Primitive controls | 69 | 42 | 53 | 61 | 62 | 69 |
| Storage controls | 37 | 3 | 17 | 26 | 29 | 36 |
| Shared SQL preparation | 107 | 4 | 10 | 37 | 65 | 107 |
| Ordinary SQL and DML controls | 35 | 4 | 7 | 18 | 32 | 35 |
| Query and aggregate execution | 30 | 6 | 11 | 15 | 17 | 30 |
| JSON and scalar execution | 33 | 0 | 1 | 7 | 18 | 33 |
| Managed callbacks and API | 14 | 1 | 3 | 7 | 8 | 14 |
| RTREE | 10 | 1 | 1 | 2 | 7 | 10 |
| FTS reads | 62 | 14 | 14 | 21 | 37 | 61 |
| FTS writes and merge | 39 | 0 | 2 | 16 | 18 | 35 |
| Transfer and maintenance | 12 | 1 | 5 | 8 | 12 | 12 |

### Common reads and writes

Paired ratios for every common SQL, indexed-write and selected query control. Historical changes compare dated sweeps; they do not isolate an engine change.

| Scenario | Slowdown × | Historical slowdown × | Managed time change % | Ratio change % |
| --- | ---: | ---: | ---: | ---: |
| m6-execution :: prepared_expression_held_read | 2.413 / 1.458 | 1.555 / 1.582 | +47.1 / -0.1 | +55.1 / -7.9 |
| m6-execution :: prepared_expression_autocommit | 1.679 / 1.224 | 1.646 / 1.653 | +38.6 / -0.2 | +2.0 / -26.0 |
| m6-execution :: prepared_primary_key_lookup | 1.283 / 1.259 | 1.396 / 1.374 | -11.1 / -9.5 | -8.0 / -8.3 |
| m6-execution :: prepared_narrow_scan_ordered | 1.189 / 1.180 | 1.169 / 1.117 | -1.4 / -4.1 | +1.8 / +5.6 |
| m6-execution :: prepared_narrow_scan_unordered | 1.198 / 1.206 | 1.221 / 1.175 | -3.3 / -0.3 | -1.9 / +2.7 |
| m6-execution :: prepared_wide_projection_scan_unordered | 0.917 / 0.950 | 0.993 / 0.928 | -0.4 / -1.4 | -7.6 / +2.3 |
| m6-execution :: sparse_parameter_name_and_index | 0.449 / 0.449 | 0.449 / 0.450 | -1.5 / -1.8 | +0.0 / -0.3 |
| m7-dml :: strict_checked_generated_unique_insert / NORMAL | 1.848 / 1.845 | 1.758 / 1.750 | +4.2 / +8.6 | +5.1 / +5.4 |
| m7-dml :: after_insert_trigger_audit / NORMAL | 1.792 / 1.835 | 1.652 / 1.625 | +8.3 / +13.0 | +8.5 / +12.9 |
| m7-dml :: indexed_update_same_rowid / NORMAL | 1.689 / 1.722 | 1.624 / 1.626 | +2.7 / +7.1 | +4.0 / +5.9 |
| m7-dml :: indexed_update_changed_rowid / NORMAL | 1.702 / 1.746 | 1.724 / 1.698 | -2.1 / +3.1 | -1.3 / +2.8 |
| m7-dml :: foreign_key_parent_lookup_insert / NORMAL | 1.532 / 1.620 | 1.463 / 1.491 | +4.8 / +12.3 | +4.8 / +8.6 |
| m7-dml :: indexed_update_interior_pages / NORMAL | 1.303 / 1.292 | 1.283 / 1.283 | +2.0 / +1.7 | +1.5 / +0.7 |
| m7-dml :: indexed_update_moving_rowids / NORMAL | 1.543 / 1.548 | 1.545 / 1.549 | +1.1 / +2.8 | -0.1 / -0.0 |
| m7-dml :: indexed_update_all_values_changed / NORMAL | 1.832 / 1.794 | 1.745 / 1.725 | +5.4 / +2.4 | +5.0 / +4.0 |
| m7-dml :: indexed_update_interior_all_values_changed / NORMAL | 1.724 / 1.728 | 1.711 / 1.731 | +2.2 / +1.3 | +0.8 / -0.1 |
| m7-dml :: update_with_unaffected_index / NORMAL | 2.251 / 2.242 | 2.028 / 2.045 | +11.1 / +11.9 | +11.0 / +9.6 |
| m7-dml-long :: indexed_update_same_rowid / NORMAL | 1.717 / 1.722 | 1.732 / 1.672 | -0.8 / +0.6 | -0.9 / +3.0 |
| m7-dml-long :: indexed_update_changed_rowid / NORMAL | 1.713 / 1.721 | 1.669 / 1.667 | +1.9 / +2.0 | +2.6 / +3.3 |
| m7-dml-long :: indexed_update_interior_pages / NORMAL | 1.639 / 1.636 | 1.530 / 1.553 | +6.3 / +4.7 | +7.1 / +5.4 |
| m7-dml-long :: indexed_update_moving_rowids / NORMAL | 1.427 / 1.445 | 1.391 / 1.410 | +1.6 / +1.6 | +2.6 / +2.5 |
| m7-dml-long :: indexed_update_all_values_changed / NORMAL | 1.709 / 1.735 | 1.688 / 1.767 | -1.4 / +0.1 | +1.2 / -1.8 |
| m7-dml-long :: indexed_update_interior_all_values_changed / NORMAL | 1.663 / 1.663 | 1.589 / 1.583 | +3.4 / +3.3 | +4.7 / +5.1 |
| m7-dml-long :: update_with_unaffected_index / NORMAL | 2.388 / 2.402 | 2.304 / 2.197 | +3.0 / +5.1 | +3.7 / +9.3 |
| sql :: prepare_finalize / NORMAL | 1.298 / 1.187 | 1.076 / 1.035 | +22.7 / +12.7 | +20.7 / +14.7 |
| sql :: prepared_primary_key_lookup / NORMAL | 1.322 / 1.266 | 1.252 / 1.212 | +2.4 / -0.7 | +5.6 / +4.4 |
| sql :: batched_insert / NORMAL | 1.188 / 1.178 | 1.197 / 1.181 | +15.3 / +9.8 | -0.7 / -0.2 |
| sql :: batched_insert / FULL | 1.130 / 1.121 | 1.162 / 1.141 | -7.8 / +17.3 | -2.8 / -1.8 |
| sql :: single_insert_commits / NORMAL | 1.817 / 1.885 | 1.790 / 1.827 | +0.7 / +8.5 | +1.5 / +3.2 |
| sql :: single_insert_commits / FULL | 1.178 / 1.221 | 1.196 / 1.160 | +2.3 / +8.0 | -1.6 / +5.2 |
| queries :: scan / execute | 1.114 / 1.177 | 0.922 / 0.904 | +20.6 / +31.4 | +20.8 / +30.2 |
| queries :: join / execute | 3.593 / 3.636 | 3.294 / 3.501 | +1.8 / +2.1 | +9.1 / +3.8 |
| queries :: covering_range / execute | 2.571 / 2.394 | 2.340 / 2.330 | +8.8 / +5.9 | +9.9 / +2.8 |
| queries :: expression_index / execute | 2.318 / 2.326 | 2.005 / 2.221 | +12.1 / +8.4 | +15.6 / +4.7 |
| queries :: partial_index / execute | 2.341 / 2.449 | 2.340 / 2.205 | +0.9 / +6.2 | +0.0 / +11.1 |

### Largest remaining slowdowns

| Scenario | Slowdown × | Comparison caveat |
| --- | ---: | --- |
| extensions :: fts5 / insert / memory / one batch transaction | 7.350 / 7.331 | — |
| extensions :: fts5 / delete / memory / one batch transaction | 5.458 / 6.543 | — |
| fts-maintenance :: update-batch / memory | 5.938 / 5.345 | — |
| extensions :: fts4 / rowid-point / memory / one batch transaction | 5.119 / 5.506 | — |
| fts-merge :: crisis-inserts / WAL/NORMAL | 4.908 / 5.281 | — |
| fts-merge :: default-inserts-normal / WAL/NORMAL | 4.301 / 4.905 | — |
| m1-codecs-checksums :: wal_checksum_8_big_endian | 4.704 / 4.709 | — |
| m2-vfs :: already_held_shared_lock | 4.702 / 4.703 | generic range-lock diagnostic; database_* controls represent the production database-lock path |
| m1-codecs-checksums :: wal_checksum_8_little_endian | 4.659 / 4.662 | — |
| extensions :: fts4 / insert / memory / one batch transaction | 4.365 / 4.428 | — |
| extensions :: fts4 / delete / memory / one batch transaction | 4.193 / 4.146 | — |
| extensions :: fts5 / rowid-point / memory / one batch transaction | 3.310 / 4.141 | — |

### Historical slowdown flags

54 scenarios exceed +10% in both raw managed observations or both native-ratio observations; 3 are common controls. These are investigation targets, not matched-comparison findings. All flags remain visible, including cases where only the native denominator changed.

| Scenario | Current slowdown × | Managed time change % | Native time change % | Ratio change % |
| --- | ---: | ---: | ---: | ---: |
| m5-prepare :: aliased_expression / held_read / string | 1.164 / 1.140 | +13.6 / +9.8 | +1.7 / -1.5 | +11.7 / +11.5 |
| m5-prepare :: unaliased_expression / held_read / string | 1.076 / 1.058 | +14.5 / +10.7 | +0.9 / -0.4 | +13.5 / +11.2 |
| m5-prepare :: unaliased_expression / autocommit / string | 1.084 / 1.087 | +12.7 / +9.6 | +2.2 / -1.6 | +10.3 / +11.4 |
| m5-prepare :: table_query_24_indexes / held_read / string | 1.530 / 1.631 | +22.4 / +59.1 | +0.8 / +8.5 | +21.4 / +46.6 |
| m5-prepare :: table_query_24_indexes / held_read / preencoded_utf8 | 1.519 / 1.439 | +35.6 / +32.0 | -1.0 / -0.9 | +37.0 / +33.2 |
| m5-prepare :: table_query_24_indexes / autocommit / string | 1.451 / 1.503 | +15.8 / +20.5 | -1.9 / -0.6 | +18.1 / +21.2 |
| m7-dml :: update_with_unaffected_index / NORMAL | 2.251 / 2.242 | +11.1 / +11.9 | +0.1 / +2.1 | +11.0 / +9.6 |
| sql :: prepare_finalize / NORMAL | 1.298 / 1.187 | +22.7 / +12.7 | +1.7 / -1.8 | +20.7 / +14.7 |
| queries :: scan / execute | 1.114 / 1.177 | +20.6 / +31.4 | -0.1 / +0.9 | +20.8 / +30.2 |
| queries :: aggregate / prepare | 2.518 / 2.528 | +11.9 / +12.6 | -1.2 / -0.9 | +13.2 / +13.6 |
| queries :: sort_top100 / prepare | 1.928 / 1.933 | +15.9 / +16.0 | -2.1 / -2.3 | +18.4 / +18.7 |
| queries :: join / prepare | 3.715 / 3.712 | +25.2 / +19.9 | +0.6 / -0.5 | +24.5 / +20.5 |
| queries :: left_join / prepare | 2.636 / 2.626 | +12.5 / +12.8 | +1.4 / +1.8 | +10.9 / +10.8 |
| queries :: full_join / prepare | 2.109 / 2.151 | +10.9 / +13.7 | -0.3 / +0.2 | +11.3 / +13.5 |
| queries :: distinct_collation / prepare | 1.978 / 1.984 | +19.0 / +19.6 | +0.1 / +1.4 | +18.9 / +17.9 |
| queries :: covering_range / prepare | 2.120 / 2.133 | +18.8 / +18.8 | +0.6 / +0.5 | +18.1 / +18.2 |
| queries :: expression_index / prepare | 2.179 / 2.145 | +12.6 / +13.8 | -0.8 / +1.2 | +13.5 / +12.4 |
| queries :: partial_index / prepare | 2.319 / 2.301 | +17.0 / +16.6 | +0.0 / +0.6 | +17.0 / +15.9 |
| queries :: or_in / prepare | 1.940 / 1.932 | +14.6 / +12.7 | -1.4 / -0.5 | +16.2 / +13.3 |
| queries :: union_all / prepare | 2.671 / 2.733 | +15.3 / +14.5 | +0.8 / -1.6 | +14.4 / +16.4 |
| queries :: intersect / prepare | 1.754 / 1.738 | +15.2 / +13.1 | -1.3 / +0.2 | +16.8 / +12.8 |
| queries :: intersect / execute | 0.535 / 0.541 | +44.5 / +40.6 | -3.7 / -0.1 | +49.9 / +40.7 |
| queries :: recursive_cte / prepare | 2.560 / 2.593 | +10.6 / +11.6 | -0.5 / +0.1 | +11.2 / +11.5 |
| queries :: window_rank / prepare | 1.287 / 1.306 | +16.8 / +16.8 | -0.8 / -0.9 | +17.7 / +17.8 |
| builtins :: date_diff / execute | 1.711 / 1.874 | +11.9 / +11.1 | +2.2 / -1.2 | +9.4 / +12.4 |
| builtins :: json_aggregate / prepare | 2.160 / 2.164 | +13.3 / +9.8 | +1.9 / -0.6 | +11.2 / +10.4 |
| builtins :: jsonb_aggregate / prepare | 2.293 / 2.298 | +12.5 / +12.3 | +2.5 / -0.7 | +9.8 / +13.2 |
| builtins :: json_each / prepare | 4.124 / 4.107 | +12.4 / +16.7 | -0.9 / -0.1 | +13.4 / +16.8 |
| builtins :: json_tree / prepare | 3.948 / 3.983 | +13.1 / +11.4 | +2.9 / -0.6 | +9.9 / +12.0 |
| builtins :: pragma_tables / prepare | 2.242 / 2.285 | +12.3 / +12.4 | +2.6 / -0.7 | +9.5 / +13.2 |
| api :: scalar_callback_scan | 2.543 / 2.493 | +38.3 / +37.1 | -2.5 / +1.1 | +41.8 / +35.7 |
| extensions :: rtree / update-changing / memory / one batch transaction | 1.816 / 1.801 | +10.8 / +8.4 | -2.6 / -1.9 | +13.7 / +10.5 |
| extensions :: rtree / delete / memory / one batch transaction | 2.147 / 2.078 | +11.8 / +8.2 | -3.8 / -5.1 | +16.2 / +14.1 |
| extensions :: fts4 / term / memory / one batch transaction | 1.761 / 1.781 | +12.3 / +14.0 | +0.1 / -0.2 | +12.2 / +14.2 |
| extensions :: fts4 / prefix-indexed / memory / one batch transaction | 1.753 / 1.756 | +12.9 / +13.6 | -0.4 / -6.6 | +13.4 / +21.7 |
| extensions :: fts5 / term / memory / one batch transaction | 2.078 / 2.095 | +11.7 / +12.8 | -14.4 / -1.9 | +30.5 / +15.1 |
| extensions :: fts5 / prefix / memory / one batch transaction | 2.089 / 2.167 | +7.0 / +9.4 | -19.5 / -3.4 | +33.0 / +13.2 |
| extensions :: fts5 / prefix-indexed / memory / one batch transaction | 2.268 / 2.289 | +15.9 / +14.9 | -13.8 / -3.5 | +34.4 / +19.2 |
| extensions :: fts5 / snippet / memory / one batch transaction | 1.819 / 1.804 | +4.9 / +3.6 | -8.8 / -7.9 | +15.0 / +12.5 |
| fts-lookup :: common-warm | 1.872 / 1.744 | +14.4 / +10.9 | -8.2 / -6.2 | +24.6 / +18.2 |
| fts-lookup :: common-large-warm | 1.849 / 1.810 | +10.5 / +12.1 | -12.6 / -3.2 | +26.5 / +15.9 |
| fts-lookup :: rank-cold | 2.110 / 2.150 | +8.1 / +8.7 | -2.5 / -6.5 | +10.9 / +16.3 |
| fts-merge :: step-none / WAL/NORMAL | 1.798 / 1.379 | +24.1 / +12.0 | -1.2 / +21.0 | +25.6 / -7.5 |
| parity-functions :: median_unsorted / prepare | 2.911 / 2.867 | +21.6 / +20.3 | -1.1 / -0.2 | +22.9 / +20.6 |
| parity-functions :: median_covering_filtered / prepare | 2.589 / 2.585 | +16.3 / +13.8 | +0.5 / -0.4 | +15.7 / +14.2 |
| parity-functions :: median_distinct / prepare | 2.606 / 2.638 | +26.0 / +23.8 | +1.5 / -0.8 | +24.1 / +24.8 |
| parity-functions :: median_expression / prepare | 2.959 / 2.985 | +20.3 / +20.3 | +1.3 / +0.2 | +18.8 / +20.0 |
| parity-functions :: median_index_range / prepare | 2.605 / 2.596 | +12.3 / +10.3 | +1.1 / -0.5 | +11.1 / +10.9 |
| parity-functions :: aggregate_covering_control / prepare | 3.166 / 3.117 | +20.1 / +17.4 | +0.1 / +0.3 | +20.0 / +17.0 |
| parity-functions :: percentiles_unsorted / prepare | 3.177 / 3.186 | +18.5 / +16.6 | +0.0 / +0.3 | +18.5 / +16.2 |
| parity-functions :: percentiles_grouped / prepare | 2.496 / 2.521 | +13.7 / +14.2 | +1.1 / +1.0 | +12.5 / +13.0 |
| parity-functions :: median_sliding_32 / prepare | 1.411 / 1.393 | +11.1 / +11.2 | -0.1 / -0.1 | +11.2 / +11.3 |
| parity-functions :: json_filtered_key / prepare | 3.705 / 3.750 | +14.1 / +15.1 | +0.9 / -0.6 | +13.1 / +15.8 |
| parity-maintenance :: generated_transfer_resident | 1.597 / 1.530 | +8.4 / +3.7 | -20.7 / -22.9 | +36.7 / +34.4 |

## Ubuntu 24 x64 VM

448 scenarios with both ratios and timings (`docs/performance/performance-fresh448-20261024-linux-scenarios.md`); absolute times and historical changes as CSV (`benchmarks/results/fresh448-20261024-linux-times.csv`).

Measured 2026-10-25T02:17:51.219445+00:00 through 2026-10-25T02:42:37.566867+00:00. Engine SHA-256 `61a6fe68020744ac75f0222f7ddec5a2c858f3e40cd1a8f0638ae13dafedf9d5`. Missing 129 / 162 passes to reach 241 below 1.2× / 361 below 1.6×.

| Group | Population | <1× | <1.2× | <1.6× | <2× | <5× |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Primitive controls | 69 | 22 | 42 | 61 | 67 | 69 |
| Storage controls | 37 | 1 | 12 | 30 | 33 | 36 |
| Shared SQL preparation | 107 | 14 | 21 | 40 | 46 | 103 |
| Ordinary SQL and DML controls | 35 | 4 | 6 | 15 | 19 | 35 |
| Query and aggregate execution | 30 | 8 | 12 | 16 | 18 | 30 |
| JSON and scalar execution | 33 | 0 | 0 | 6 | 11 | 33 |
| Managed callbacks and API | 14 | 1 | 2 | 7 | 8 | 14 |
| RTREE | 10 | 0 | 1 | 2 | 2 | 10 |
| FTS reads | 62 | 14 | 14 | 14 | 20 | 60 |
| FTS writes and merge | 39 | 1 | 2 | 7 | 10 | 32 |
| Transfer and maintenance | 12 | 0 | 0 | 1 | 6 | 12 |

### Common reads and writes

Paired ratios for every common SQL, indexed-write and selected query control. Historical changes compare dated sweeps; they do not isolate an engine change.

| Scenario | Slowdown × | Historical slowdown × | Managed time change % | Ratio change % |
| --- | ---: | ---: | ---: | ---: |
| m6-execution :: prepared_expression_held_read | 1.604 / 1.528 | 1.588 / 1.580 | -0.1 / +3.8 | +1.0 / -3.3 |
| m6-execution :: prepared_expression_autocommit | 1.633 / 1.553 | 1.610 / 1.598 | +0.2 / +3.1 | +1.4 / -2.9 |
| m6-execution :: prepared_primary_key_lookup | 1.417 / 1.253 | 1.312 / 1.309 | +7.0 / +9.3 | +8.0 / -4.3 |
| m6-execution :: prepared_narrow_scan_ordered | 1.313 / 1.329 | 1.292 / 1.287 | +1.1 / +6.2 | +1.6 / +3.3 |
| m6-execution :: prepared_narrow_scan_unordered | 1.325 / 1.366 | 1.286 / 1.277 | +2.4 / +7.1 | +3.0 / +7.0 |
| m6-execution :: prepared_wide_projection_scan_unordered | 0.860 / 0.859 | 0.851 / 0.849 | +0.1 / +3.3 | +1.1 / +1.2 |
| m6-execution :: sparse_parameter_name_and_index | 0.492 / 0.502 | 0.489 / 0.509 | +0.0 / +8.8 | +0.6 / -1.4 |
| m7-dml :: strict_checked_generated_unique_insert / NORMAL | 2.021 / 2.236 | 2.004 / 2.409 | -2.5 / -7.6 | +0.9 / -7.2 |
| m7-dml :: after_insert_trigger_audit / NORMAL | 2.558 / 2.592 | 2.269 / 2.584 | +3.0 / -10.0 | +12.7 / +0.3 |
| m7-dml :: indexed_update_same_rowid / NORMAL | 2.413 / 2.367 | 2.328 / 2.301 | -9.1 / -4.1 | +3.6 / +2.9 |
| m7-dml :: indexed_update_changed_rowid / NORMAL | 2.256 / 2.272 | 2.277 / 2.498 | -14.9 / -18.3 | -0.9 / -9.0 |
| m7-dml :: foreign_key_parent_lookup_insert / NORMAL | 1.576 / 1.633 | 1.484 / 1.803 | -8.7 / -16.7 | +6.2 / -9.4 |
| m7-dml :: indexed_update_interior_pages / NORMAL | 1.917 / 1.939 | 1.843 / 1.844 | +2.1 / +3.9 | +4.0 / +5.2 |
| m7-dml :: indexed_update_moving_rowids / NORMAL | 2.275 / 2.251 | 2.229 / 2.274 | -1.1 / -0.7 | +2.1 / -1.0 |
| m7-dml :: indexed_update_all_values_changed / NORMAL | 2.737 / 2.523 | 2.476 / 2.747 | -2.6 / -13.3 | +10.6 / -8.1 |
| m7-dml :: indexed_update_interior_all_values_changed / NORMAL | 2.634 / 2.618 | 2.607 / 2.573 | -0.6 / +0.1 | +1.0 / +1.7 |
| m7-dml :: update_with_unaffected_index / NORMAL | 2.956 / 2.551 | 2.406 / 2.608 | +2.4 / -9.5 | +22.9 / -2.2 |
| m7-dml-long :: indexed_update_same_rowid / NORMAL | 2.311 / 2.633 | 2.187 / 2.206 | +5.5 / +16.3 | +5.7 / +19.3 |
| m7-dml-long :: indexed_update_changed_rowid / NORMAL | 2.091 / 2.164 | 2.048 / 2.008 | +2.1 / +6.5 | +2.1 / +7.8 |
| m7-dml-long :: indexed_update_interior_pages / NORMAL | 2.306 / 2.482 | 2.280 / 2.275 | +1.3 / +7.1 | +1.1 / +9.1 |
| m7-dml-long :: indexed_update_moving_rowids / NORMAL | 1.965 / 2.132 | 2.005 / 2.077 | -1.6 / +4.1 | -2.0 / +2.6 |
| m7-dml-long :: indexed_update_all_values_changed / NORMAL | 2.245 / 2.583 | 2.220 / 2.206 | +4.6 / +17.2 | +1.1 / +17.1 |
| m7-dml-long :: indexed_update_interior_all_values_changed / NORMAL | 2.362 / 2.563 | 2.358 / 2.358 | +0.6 / +6.9 | +0.2 / +8.7 |
| m7-dml-long :: update_with_unaffected_index / NORMAL | 2.170 / 2.564 | 2.043 / 2.329 | +6.3 / +16.4 | +6.2 / +10.1 |
| sql :: prepare_finalize / NORMAL | 0.916 / 0.908 | 0.883 / 0.842 | +7.8 / +9.1 | +3.7 / +7.9 |
| sql :: prepared_primary_key_lookup / NORMAL | 1.301 / 1.318 | 1.323 / 1.276 | +2.8 / +3.2 | -1.7 / +3.3 |
| sql :: batched_insert / NORMAL | 1.345 / 1.184 | 1.199 / 1.118 | -17.5 / +15.1 | +12.2 / +5.9 |
| sql :: batched_insert / FULL | 1.038 / 1.220 | 1.286 / 1.136 | -30.1 / -17.8 | -19.3 / +7.5 |
| sql :: single_insert_commits / NORMAL | 1.593 / 1.491 | 1.507 / 1.560 | -17.8 / -10.7 | +5.7 / -4.4 |
| sql :: single_insert_commits / FULL | 1.364 / 1.197 | 1.082 / 1.253 | -51.1 / +32.6 | +26.1 / -4.5 |
| queries :: scan / execute | 0.974 / 0.976 | 0.978 / 0.986 | -0.4 / -0.8 | -0.5 / -1.0 |
| queries :: join / execute | 3.186 / 3.263 | 3.126 / 3.114 | +2.1 / +4.5 | +1.9 / +4.8 |
| queries :: covering_range / execute | 2.592 / 2.587 | 2.510 / 2.433 | +2.9 / +3.0 | +3.3 / +6.3 |
| queries :: expression_index / execute | 2.186 / 2.511 | 2.441 / 2.194 | +1.0 / +5.2 | -10.4 / +14.4 |
| queries :: partial_index / execute | 2.284 / 2.304 | 2.326 / 2.280 | -1.8 / +0.5 | -1.8 / +1.1 |

### Largest remaining slowdowns

| Scenario | Slowdown × | Comparison caveat |
| --- | ---: | --- |
| m2-vfs :: shared_owner_churn | 54.841 / 52.655 | generic range-lock diagnostic; database_* controls represent the production database-lock path |
| extensions :: fts5 / delete / memory / one batch transaction | 12.769 / 13.030 | — |
| extensions :: fts5 / insert / memory / one batch transaction | 11.055 / 11.760 | — |
| extensions :: fts4 / rowid-point / memory / one batch transaction | 9.335 / 9.304 | — |
| fts-maintenance :: update-batch / memory | 7.840 / 8.002 | — |
| extensions :: fts4 / delete / memory / one batch transaction | 7.744 / 7.788 | — |
| extensions :: fts5 / rowid-point / memory / one batch transaction | 7.070 / 7.038 | — |
| builtins :: json_each / prepare | 6.149 / 6.223 | — |
| extensions :: fts4 / insert / memory / one batch transaction | 6.138 / 6.162 | — |
| builtins :: json_tree / prepare | 6.033 / 6.127 | — |
| fts-maintenance :: wal-update-batch / WAL/NORMAL | 6.118 / 5.616 | — |
| fts-merge :: crisis-inserts / WAL/NORMAL | 6.032 / 5.968 | — |

### Historical slowdown flags

12 scenarios exceed +30% in both raw managed observations or both native-ratio observations; 0 are common controls. These are investigation targets, not matched-comparison findings. All flags remain visible, including cases where only the native denominator changed.

| Scenario | Current slowdown × | Managed time change % | Native time change % | Ratio change % |
| --- | ---: | ---: | ---: | ---: |
| queries :: join / prepare | 5.177 / 4.982 | +38.6 / +34.8 | -2.4 / -0.6 | +42.0 / +35.6 |
| queries :: left_join / prepare | 3.713 / 3.675 | +30.8 / +29.2 | -3.6 / -3.1 | +35.7 / +33.4 |
| queries :: distinct_collation / prepare | 2.341 / 2.318 | +44.0 / +37.9 | +1.7 / +0.9 | +41.6 / +36.7 |
| queries :: covering_range / prepare | 2.675 / 2.541 | +36.1 / +35.1 | -0.9 / +1.0 | +37.3 / +33.7 |
| queries :: partial_index / prepare | 2.720 / 2.665 | +36.1 / +33.6 | -2.5 / -1.9 | +39.6 / +36.1 |
| queries :: union_all / prepare | 3.551 / 3.481 | +39.3 / +32.5 | +0.0 / -1.9 | +39.3 / +35.0 |
| queries :: intersect / prepare | 2.175 / 2.194 | +37.9 / +37.9 | +1.6 / +3.7 | +35.7 / +33.0 |
| queries :: intersect / execute | 0.884 / 0.861 | +76.1 / +69.6 | +0.0 / -0.5 | +76.1 / +70.5 |
| api :: scalar_callback_scan | 4.518 / 4.033 | +73.2 / +51.4 | +0.5 / -1.5 | +72.3 / +53.8 |
| parity-functions :: median_unsorted / prepare | 3.921 / 3.929 | +30.1 / +28.8 | -1.6 / -2.6 | +32.2 / +32.2 |
| parity-functions :: median_distinct / prepare | 3.682 / 3.494 | +35.5 / +41.4 | -3.4 / +0.1 | +40.3 / +41.2 |
| parity-functions :: median_expression / prepare | 4.365 / 4.236 | +21.3 / +27.9 | -7.0 / -6.9 | +30.5 / +37.4 |
