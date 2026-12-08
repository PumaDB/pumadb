# M17.12–M17.14: gates and regression review

[Implementation and reviewed dispositions](performance-m17-qualification.md).
Both unrounded pairs must pass. A target passes below 2× only in both complete 448 histories.
Every original row is retained. Follow-up populations are additional histories.

| Target | Fixed-history current × | Immediate-history current × | Fixed-history managed ns/op | Fixed-history native ns/op | <2× in both histories |
|---|---:|---:|---:|---:|---|
| M17.12 / already_held_shared_lock | 2.003 / 2.003 | 2.008 / 2.003 | 1.778 / 1.778 | 0.888 / 0.888 | False |
| M17.12 / shared_owner_churn | 58.210 / 56.216 | 56.103 / 57.469 | 516.737 / 511.098 | 8.877 / 9.092 | False |
| M17.12 / database_already_held_shared_lock | 2.001 / 2.001 | 1.998 / 2.010 | 1.777 / 1.777 | 0.888 / 0.888 | False |
| M17.13 / packed_record_header_decode | 2.496 / 2.401 | 2.520 / 2.270 | 0.790 / 0.755 | 0.316 / 0.314 | False |
| M17.13 / exact_span_page_edge_decode | 1.656 / 1.743 | 1.927 / 1.760 | 1.225 / 1.286 | 0.740 / 0.737 | True |

| Population | Cases | <1× | <1.2× | <1.6× | <2× | <5× | Repeated >5% reviews |
|---|---:|---:|---:|---:|---:|---:|---:|
| m17-finish-c3-layers | 70 | 9 | 11 | 33 | 45 | 70 | 0 |
| m17-finish-c3-layers-default | 70 | 7 | 12 | 26 | 39 | 68 | 2 |
| m17-finish-c3-spill | 15 | 1 | 2 | 3 | 5 | 12 | 0 |
| m17-finish-c3-tiny | 21 | 1 | 1 | 5 | 8 | 8 | 1 |
| m17-finish-c3-overflow | 6 | 0 | 1 | 2 | 2 | 2 | 0 |
| m17-finish-c3-rtree-scale | 6 | 0 | 2 | 3 | 6 | 6 | 1 |
| m17-finish-c3-rtree-zero | 6 | 1 | 1 | 3 | 4 | 5 | 1 |
| m17-finish-c3-rtree-tiny | 6 | 1 | 2 | 4 | 5 | 5 | 0 |
| m17-finish-c3-reads | 74 | 13 | 14 | 20 | 24 | 69 | 2 |
| m17-finish-c3-default | 74 | 13 | 13 | 15 | 17 | 33 | 1 |
| m17-finish-c3-wal | 12 | 0 | 0 | 10 | 12 | 12 | 0 |
| m17-finish-c3-qualification | 448 | 81 | 174 | 256 | 338 | 440 | 20 |
| m17-finish-c3-retained | 120 | 17 | 31 | 58 | 75 | 107 | 6 |
| m17-finish-c3-default-retained | 68 | 8 | 18 | 33 | 40 | 58 | 9 |
| m17-finish-c3-startup8 | 8 | 0 | 0 | 1 | 4 | 6 | 0 |
| m17-finish-c3-UTF-8 | 6 | 0 | 1 | 3 | 4 | 6 | 0 |
| m17-finish-c3-UTF-16le | 6 | 0 | 1 | 2 | 3 | 5 | 0 |
| m17-finish-c3-UTF-16be | 6 | 0 | 1 | 2 | 3 | 5 | 0 |
| m17-finish-c3-front | 22 | 0 | 0 | 3 | 9 | 20 | 1 |
| m17-finish-c3-front-default | 22 | 0 | 0 | 4 | 9 | 16 | 1 |
| m17-finish-c3-writes | 44 | 0 | 5 | 38 | 41 | 44 | 2 |
| m17-finish-c3-fts4 | 4 | 0 | 2 | 2 | 2 | 4 | 0 |
| m17-finish-c3-fixed | 448 | 82 | 176 | 257 | 342 | 440 | 9 |
| m17-finish-c3-default-families | 91 | 7 | 9 | 15 | 20 | 44 | 3 |
| m17-finish-c3-default-foundations | 92 | 28 | 55 | 70 | 74 | 90 | 4 |
| m17-finish-c3-maintenance-clean | 30 | 0 | 5 | 16 | 26 | 30 | 3 |
| m17-finish-c3-maintenance | 30 | 0 | 4 | 20 | 26 | 30 | 3 |
| m17-finish-c3-followup | 448 | 79 | 185 | 257 | 344 | 440 | 19 |

## All repeated >5% observations

These include ratio-only changes. The major column identifies values >10% in both pairs.
First-use observations are listed separately below. Attribution and unresolved status remain in the overview.

| Population / scenario | Managed change % | Ratio change % | Prepare change % | Major fields | Current slowdown × |
|---|---:|---:|---:|---|---:|
| m17-finish-c3-layers-default / numeric-long / 1000 / 256 / 16777216 | 3.7 / 4.3 | 6.2 / 5.3 | -45.1 / -0.9 |  | 1.343 / 1.372 |
| m17-finish-c3-layers-default / numeric-long / 10000 / 256 / 16777216 | 2.0 / 5.2 | 6.5 / 5.6 | 1.0 / 0.2 |  | 1.582 / 1.587 |
| m17-finish-c3-tiny / group-high / 1000 / 256 / 1024 | 0.9 / 0.9 | 0.8 / 0.9 | 10.7 / 16.5 | prepareChangePercent | 63.184 / 62.927 |
| m17-finish-c3-rtree-scale / rtree-limit / 100000 / 0 / 16777216 | 7.1 / 7.4 | -2.6 / 7.4 | -0.5 / 1.6 |  | 1.091 / 1.087 |
| m17-finish-c3-rtree-zero / rtree-empty / 10000 / 0 / 16777216 | 6.7 / 2.4 | 11.9 / 5.2 | -2.2 / 1.7 |  | 2.192 / 1.933 |
| m17-finish-c3-reads / left-join / 10000 / 0 / 16777216 | 0.8 / 2.5 | 1.7 / 3.0 | 22.9 / 11.4 | prepareChangePercent | 0.825 / 0.845 |
| m17-finish-c3-reads / early-offset-join / 10000 / 0 / 16777216 | 12.2 / 6.4 | 9.1 / 4.8 | 3.5 / 2.2 |  | 0.008 / 0.008 |
| m17-finish-c3-default / max / 1000 / 0 / 16777216 | 12.6 / 2.3 | 9.6 / 8.1 | 44.0 / -2.2 |  | 18.485 / 17.251 |
| m17-finish-c3-qualification / m1-codecs-records / record_wide_alternating_nulls_encode_owned | 15.7 / 15.2 | 35.1 / 16.7 | — | managedChangePercent, slowdownChangePercent | 1.211 / 1.300 |
| m17-finish-c3-qualification / m1-codecs-values / decimal_exponent_utf8 | 5.8 / -3.8 | 5.8 / 12.0 | — |  | 1.239 / 1.146 |
| m17-finish-c3-qualification / m1-codecs-comparisons / mixed_storage_class_compare | -1.0 / 3.3 | 7.4 / 9.5 | — |  | 1.084 / 1.054 |
| m17-finish-c3-qualification / m6-execution / prepared_wide_projection_scan_unordered | 6.6 / 6.7 | -0.5 / 4.1 | — |  | 0.603 / 0.610 |
| m17-finish-c3-qualification / m7-maintenance / create_index_shuffled_keys / NORMAL | 70.4 / 100.2 | -4.1 / 2.0 | — | managedChangePercent | 1.004 / 1.079 |
| m17-finish-c3-qualification / api / scalar_callback_scan | -0.5 / 0.6 | 7.5 / 6.4 | — |  | 1.622 / 1.628 |
| m17-finish-c3-qualification / extensions / fts5 / wal-update-commits / WAL/FULL / one commit per operation | 6.4 / 5.6 | -1.7 / 3.6 | — |  | 1.466 / 1.503 |
| m17-finish-c3-qualification / fts-maintenance / wal-update-commits / WAL/FULL | 5.2 / 8.0 | 4.3 / -0.6 | — |  | 1.700 / 1.747 |
| m17-finish-c3-qualification / fts-lookup / absent-cold | 10.0 / 29.0 | 10.0 / 21.4 | — | managedChangePercent, slowdownChangePercent | 2.681 / 3.241 |
| m17-finish-c3-qualification / fts-lookup / rank-cold | 24.2 / 12.8 | 16.2 / 18.3 | — | managedChangePercent, slowdownChangePercent | 1.947 / 2.090 |
| m17-finish-c3-qualification / fts-lookup / common-limit-column | 19.2 / 26.0 | 29.1 / 7.3 | — | managedChangePercent | 2.458 / 2.137 |
| m17-finish-c3-qualification / fts-lookup / common-desc-multilevel | 8.5 / 22.5 | -1.7 / 14.3 | — |  | 2.550 / 2.793 |
| m17-finish-c3-qualification / fts-merge / step-1 / WAL/NORMAL | 16.9 / 20.7 | 59.8 / 32.2 | — | managedChangePercent, slowdownChangePercent | 1.492 / 1.737 |
| m17-finish-c3-qualification / fts-merge / step-column / WAL/NORMAL | 6.9 / 34.4 | 24.4 / 74.0 | — | slowdownChangePercent | 1.605 / 1.957 |
| m17-finish-c3-qualification / fts-merge / step-tombstones / WAL/NORMAL | -28.7 / -1.2 | 32.5 / 16.4 | — | slowdownChangePercent | 1.918 / 1.903 |
| m17-finish-c3-qualification / fts-merge / default-inserts-full / WAL/FULL | 0.9 / -1.8 | 8.2 / 6.4 | — |  | 3.504 / 3.454 |
| m17-finish-c3-qualification / parity-functions / percentiles_sliding_128 / execute | 8.1 / 5.5 | 8.1 / 7.8 | — |  | 0.813 / 0.791 |
| m17-finish-c3-qualification / parity-maintenance / backup_1024_to_4096 | 7.9 / 17.4 | 56.5 / 8.0 | — |  | 2.135 / 2.134 |
| m17-finish-c3-qualification / parity-maintenance / vacuum_into_1024 | 16.2 / 7.1 | 7.4 / -2.9 | — |  | 1.965 / 1.847 |
| m17-finish-c3-qualification / parity-maintenance / generated_transfer_no_index | 11.5 / 14.7 | 14.7 / 6.8 | — | managedChangePercent | 1.252 / 1.339 |
| m17-finish-c3-retained / extensions / or_warm_history | 5.4 / 15.3 | 9.5 / 5.2 | — |  | 0.989 / 0.863 |
| m17-finish-c3-retained / extensions / not_warm_history | -19.1 / 3.6 | 5.6 / 16.7 | — |  | 0.897 / 0.962 |
| m17-finish-c3-retained / extensions / prefix_cold_complete | 3.7 / 15.3 | 12.9 / 12.4 | — | slowdownChangePercent | 1.876 / 1.941 |
| m17-finish-c3-retained / extensions / written_native_reverse | 67.7 / 110.0 | -3.3 / -10.9 | — | managedChangePercent | 1.232 / 1.127 |
| m17-finish-c3-retained / extensions / written_managed_no_index_seek | 159.3 / 67.6 | 4.2 / 9.2 | — | managedChangePercent | 1.094 / 1.067 |
| m17-finish-c3-retained / extensions / written_managed_no_index_reverse | 163.8 / 78.3 | 6.2 / 7.5 | — | managedChangePercent | 1.092 / 1.167 |
| m17-finish-c3-default-retained / extensions / phrase_cold_limit | 34.7 / 50.6 | -15.8 / -28.7 | — | managedChangePercent | 1.179 / 1.227 |
| m17-finish-c3-default-retained / extensions / phrase_cold_complete | 9.5 / 9.4 | -8.1 / 39.4 | — |  | 7.710 / 9.180 |
| m17-finish-c3-default-retained / extensions / or_warm_history | -10.9 / 2.8 | 22.9 / 10.1 | — | slowdownChangePercent | 0.776 / 0.723 |
| m17-finish-c3-default-retained / extensions / not_cold_limit | -17.5 / 15.9 | 74.1 / 14.6 | — | slowdownChangePercent | 1.124 / 0.825 |
| m17-finish-c3-default-retained / extensions / not_warm_history | -13.4 / 10.3 | 29.2 / 8.1 | — |  | 0.791 / 0.741 |
| m17-finish-c3-default-retained / extensions / written_native_reverse | -18.6 / -31.8 | 13.2 / 25.6 | — | slowdownChangePercent | 1.234 / 1.193 |
| m17-finish-c3-default-retained / extensions / contentless_large_delete | 39.0 / 0.4 | 40.6 / 10.6 | — | slowdownChangePercent | 1.657 / 1.357 |
| m17-finish-c3-default-retained / extensions / fts4_external_large_insert | 24.0 / 20.3 | 22.1 / 29.2 | — | managedChangePercent, slowdownChangePercent | 3.431 / 3.663 |
| m17-finish-c3-default-retained / extensions / skewed5_changing | 6.2 / 9.8 | -4.8 / -3.1 | — |  | 1.098 / 1.093 |
| m17-finish-c3-front / short-control / 1000 / 0 / 16777216 | 44.0 / 6.0 | 34.1 / -2.3 | -1.6 / 0.0 |  | 1.986 / 1.429 |
| m17-finish-c3-front-default / json-each-changing / 10000 / 0 / 16777216 | -0.9 / -0.1 | -3.0 / -1.0 | 11.4 / 11.9 | prepareChangePercent | 1.663 / 1.656 |
| m17-finish-c3-writes / indexed-changing / Full / True | 2561.5 / 9.4 | -17.0 / 2.9 | — / — |  | 1.008 / 1.262 |
| m17-finish-c3-writes / trigger-audit / Full / True | 139.3 / 9.3 | -23.3 / 4.3 | — / — |  | 0.926 / 1.269 |
| m17-finish-c3-fixed / m1-codecs-representative / mixed_1_9_byte_decode | 5.7 / 7.7 | 6.2 / 7.9 | — |  | 1.629 / 1.635 |
| m17-finish-c3-fixed / m1-codecs-records / record_numeric_row_encode_owned | 1.9 / 6.1 | 5.2 / 5.2 | — |  | 0.538 / 0.503 |
| m17-finish-c3-fixed / m1-codecs-records / record_wide_alternating_nulls_encode_owned | 18.2 / 8.4 | 18.7 / 6.3 | — |  | 1.335 / 1.123 |
| m17-finish-c3-fixed / m3-pager / growing_wal_3000_commits / FULL / native-default | 188.2 / -1.1 | 89.0 / 249.9 | — | slowdownChangePercent | 2.977 / 1.188 |
| m17-finish-c3-fixed / m6-execution / sparse_parameter_name_and_index | 0.1 / 0.1 | 11.7 / 7.4 | — |  | 0.382 / 0.368 |
| m17-finish-c3-fixed / queries / scan / execute | 2.4 / 6.9 | 5.7 / 8.2 | — |  | 0.725 / 0.745 |
| m17-finish-c3-fixed / queries / window_rank / execute | 9.1 / 8.3 | 10.4 / 10.1 | — | slowdownChangePercent | 1.663 / 1.683 |
| m17-finish-c3-fixed / fts-lookup / common-rowid-multilevel | 12.6 / 5.1 | 12.6 / -6.1 | — |  | 1.978 / 1.770 |
| m17-finish-c3-fixed / parity-functions / percentiles_sliding_128 / execute | 6.9 / 10.3 | 7.7 / 55.7 | — |  | 0.799 / 0.787 |
| m17-finish-c3-default-families / api / window_callback | 118.2 / 37.3 | 118.0 / 34.6 | — | managedChangePercent, slowdownChangePercent | 4.845 / 2.180 |
| m17-finish-c3-default-families / extensions / rtree / range / memory / one batch transaction | 5.5 / 8.0 | 6.3 / 7.6 | — |  | 6.104 / 6.211 |
| m17-finish-c3-default-families / extensions / fts4 / prefix-indexed / memory / one batch transaction | 5.2 / 7.1 | 3.4 / 10.1 | — |  | 1.462 / 1.504 |
| m17-finish-c3-default-foundations / m1-codecs-representative / packed_record_header_encode_decode | 24.9 / 24.5 | 16.2 / 27.3 | — | managedChangePercent, slowdownChangePercent | 0.907 / 1.033 |
| m17-finish-c3-default-foundations / m1-codecs-representative / exact_span_page_edge_encode | 1.3 / 1.5 | 6.0 / 11.3 | — |  | 0.531 / 0.596 |
| m17-finish-c3-default-foundations / m3-pager / batch_16_pages / NORMAL / native-default | 6.2 / 4.0 | 12.0 / 9.1 | — |  | 1.502 / 1.395 |
| m17-finish-c3-default-foundations / m3-pager / growing_wal_300_commits / NORMAL / native-default | 5.8 / 8.1 | 4.9 / 8.2 | — |  | 2.287 / 2.419 |
| m17-finish-c3-maintenance-clean / maintenance / rebuild_4096_to_512 / NORMAL | 5.2 / 5.2 | 15.8 / 4.7 | — |  | 1.766 / 1.810 |
| m17-finish-c3-maintenance-clean / index-maintenance / backup_same / FULL / fullfsync | 5.2 / 5.1 | 5.4 / 5.3 | — |  | 1.305 / 1.303 |
| m17-finish-c3-maintenance-clean / index-maintenance / rebuild_same / NORMAL | 6.1 / 7.4 | -17.4 / -6.1 | — |  | 1.332 / 1.424 |
| m17-finish-c3-maintenance / maintenance / backup_same / NORMAL | 2.1 / 38.7 | 9.2 / 19.3 | — |  | 1.017 / 0.528 |
| m17-finish-c3-maintenance / maintenance / backup_same / FULL | 6.6 / 9.1 | 15.8 / -13.4 | — |  | 1.274 / 1.000 |
| m17-finish-c3-maintenance / maintenance / rebuild_4096_to_512 / NORMAL | 6.3 / -1.2 | 6.6 / 8.2 | — |  | 1.795 / 1.621 |
| m17-finish-c3-followup / m1-codecs-representative / exact_span_page_edge_encode | 15.5 / 12.2 | 14.9 / 17.4 | — | managedChangePercent, slowdownChangePercent | 0.757 / 0.655 |
| m17-finish-c3-followup / m1-codecs-values / decimal_affinity_utf16le | -1.7 / 8.4 | 6.8 / 11.2 | — |  | 1.082 / 1.118 |
| m17-finish-c3-followup / m1-codecs-values / decimal_whitespace_utf8 | 7.2 / -4.8 | 5.6 / 6.7 | — |  | 1.224 / 1.128 |
| m17-finish-c3-followup / m1-codecs-values / integer_boundary_utf8 | 8.2 / 5.9 | 8.2 / 6.4 | — |  | 1.038 / 1.025 |
| m17-finish-c3-followup / m5-prepare / table_query_24_indexes / held_read / string | 6.7 / -2.1 | 7.5 / 7.2 | — |  | 1.147 / 1.130 |
| m17-finish-c3-followup / m6-execution / prepared_narrow_scan_ordered | 5.0 / 12.5 | 16.2 / -1.8 | — |  | 1.074 / 1.017 |
| m17-finish-c3-followup / m6-execution / prepared_narrow_scan_unordered | 6.9 / 5.7 | 15.5 / 1.6 | — |  | 1.099 / 0.987 |
| m17-finish-c3-followup / m6-execution / prepared_wide_projection_scan_unordered | 4.5 / 13.2 | 6.8 / 7.5 | — |  | 0.634 / 0.645 |
| m17-finish-c3-followup / fts-lookup / phrase-cold | 10.0 / 18.1 | 6.0 / 2.8 | — |  | 2.050 / 2.065 |
| m17-finish-c3-followup / fts-lookup / boolean-cold | 13.6 / 18.8 | -3.2 / 14.0 | — | managedChangePercent | 2.322 / 2.736 |
| m17-finish-c3-followup / fts-lookup / prefix-cold | 12.7 / 11.2 | 7.8 / 6.4 | — | managedChangePercent | 3.404 / 3.317 |
| m17-finish-c3-followup / fts-lookup / rank-cold | 7.8 / 13.9 | 7.8 / 21.7 | — |  | 1.872 / 1.916 |
| m17-finish-c3-followup / fts-merge / step-1 / WAL/NORMAL | -49.2 / 9.1 | 11.4 / 19.6 | — | slowdownChangePercent | 1.164 / 1.295 |
| m17-finish-c3-followup / fts-merge / step-16 / WAL/NORMAL | 22.3 / -44.9 | 21.8 / 16.3 | — | slowdownChangePercent | 1.810 / 1.340 |
| m17-finish-c3-followup / fts-merge / step-column / WAL/NORMAL | 15.5 / -30.8 | 24.4 / 53.8 | — | slowdownChangePercent | 1.654 / 1.731 |
| m17-finish-c3-followup / fts-merge / resume-native / WAL/NORMAL | -7.0 / 12.8 | 44.9 / 88.1 | — | slowdownChangePercent | 1.608 / 1.790 |
| m17-finish-c3-followup / parity-maintenance / vacuum_into_1024 | 9.1 / 5.0 | -8.7 / -6.0 | — |  | 1.747 / 1.795 |
| m17-finish-c3-followup / parity-maintenance / generated_stored_transfer | 4.0 / 0.2 | 11.8 / 16.0 | — | slowdownChangePercent | 1.240 / 1.268 |
| m17-finish-c3-followup / parity-maintenance / generated_transfer_narrow | 3.9 / 21.8 | 12.4 / 20.2 | — | slowdownChangePercent | 1.301 / 1.451 |

## Newly crossing below 2×

| Population / scenario | Before × | Current × |
|---|---:|---:|
| m17-finish-c3-layers / record-set-limit / 1000 / 256 / 16777216 | 1.893 / 1.971 | 2.025 / 1.871 |
| m17-finish-c3-spill / sort-mixed / 1000 / 256 / 65536 | 1.907 / 1.946 | 1.922 / 2.143 |
| m17-finish-c3-spill / sort-offset / 1000 / 256 / 65536 | 1.914 / 1.913 | 1.904 / 2.074 |
| m17-finish-c3-rtree-zero / rtree-empty / 10000 / 0 / 16777216 | 1.959 / 1.838 | 2.192 / 1.933 |
| m17-finish-c3-reads / topk-control / 1000 / 0 / 16777216 | 1.931 / 1.899 | 1.896 / 2.008 |
| m17-finish-c3-qualification / m2-vfs / database_already_held_shared_lock | 1.995 / 1.993 | 1.998 / 2.010 |
| m17-finish-c3-qualification / queries / or_in / execute | 1.964 / 1.964 | 1.955 / 2.005 |
| m17-finish-c3-qualification / extensions / fts4 / wal-update-commits / WAL/NORMAL / one commit per operation | 1.982 / 1.990 | 1.972 / 2.030 |
| m17-finish-c3-qualification / fts-lookup / rank-cold | 1.675 / 1.767 | 1.947 / 2.090 |
| m17-finish-c3-qualification / fts-lookup / common-limit-column | 1.904 / 1.991 | 2.458 / 2.137 |
| m17-finish-c3-qualification / parity-maintenance / backup_1024_to_4096 | 1.364 / 1.976 | 2.135 / 2.134 |
| m17-finish-c3-qualification / parity-maintenance / backup_4096_to_512 | 1.817 / 1.766 | 1.892 / 2.110 |
| m17-finish-c3-retained / coverage / eight_readers_one_writer_NORMAL | 1.815 / 1.677 | 2.326 / 1.534 |
| m17-finish-c3-front-default / json-multiple-consumers / 10000 / 0 / 16777216 | 1.990 / 1.933 | 1.871 / 2.030 |
| m17-finish-c3-writes / indexed-changing / Full / False | 1.234 / 1.472 | 1.230 / 4.523 |
| m17-finish-c3-writes / indexed-delete / Full / False | 1.167 / 1.346 | 1.215 / 2.867 |
| m17-finish-c3-writes / generated-expression-partial / Full / False | 1.253 / 1.441 | 1.270 / 3.407 |
| m17-finish-c3-fixed / m3-pager / growing_wal_3000_commits / FULL / native-default | 1.575 / 0.340 | 2.977 / 1.188 |
| m17-finish-c3-fixed / fts-lookup / common-desc-none | 1.882 / 1.952 | 2.070 / 1.825 |
| m17-finish-c3-default-families / api / progress_scan | 1.868 / 1.971 | 2.546 / 1.835 |
| m17-finish-c3-default-families / api / multiple_window_callbacks | 1.630 / 1.667 | 3.957 / 1.665 |
| m17-finish-c3-default-foundations / m1-codecs-comparisons / mixed_storage_class_compare | 1.801 / 1.772 | 1.762 / 2.495 |
| m17-finish-c3-maintenance-clean / index-maintenance / backup_1024_to_4096 / FULL | 1.813 / 1.979 | 1.884 / 2.408 |
| m17-finish-c3-followup / queries / or_in / execute | 1.996 / 1.969 | 2.014 / 2.003 |
| m17-finish-c3-followup / builtins / jsonb_mutate / prepare | 1.913 / 1.991 | 2.023 / 2.016 |

## Cold execution observations

Two first-execution observations per complete history are not a steady-state confidence interval.

| Population / scenario | Managed change % |
|---|---:|
| m17-finish-c3-layers / group-low / 10000 / 256 / 16777216 | 5.8 / 8.2 |
| m17-finish-c3-layers-default / numeric-sparse / 1000 / 256 / 16777216 | 6.4 / 33.2 |
| m17-finish-c3-layers-default / group-mixed / 1000 / 256 / 16777216 | 7.4 / 5.2 |
| m17-finish-c3-layers-default / sort-ties / 1000 / 256 / 16777216 | 6.0 / 5.9 |
| m17-finish-c3-layers-default / group-desc / 10000 / 256 / 16777216 | 13.9 / 25.9 |
| m17-finish-c3-spill / sort-offset / 1000 / 256 / 65536 | 12.4 / 26.6 |
| m17-finish-c3-tiny / sort-descending / 1000 / 256 / 1024 | 28.0 / 26.5 |
| m17-finish-c3-reads / between / 1000 / 0 / 16777216 | 32.4 / 40.6 |
| m17-finish-c3-reads / early-offset-join / 1000 / 0 / 16777216 | 58.3 / 28.0 |
| m17-finish-c3-reads / mixed-distinct / 1000 / 0 / 16777216 | 34.7 / 18.8 |
| m17-finish-c3-reads / indexed-join / 10000 / 0 / 16777216 | 5.0 / 5.8 |
| m17-finish-c3-reads / recursive-control / 10000 / 0 / 16777216 | 7.0 / 5.6 |
| m17-finish-c3-default / partial-not-null / 1000 / 0 / 16777216 | 20.4 / 12.1 |
| m17-finish-c3-default / max / 1000 / 0 / 16777216 | 22.9 / 15.5 |
| m17-finish-c3-default / check-affected / 10000 / 0 / 16777216 | 14.5 / 7.7 |

Raw rows, hashes and review ledger (`benchmarks/results/m17-finish-c3-regression-dispositions.json`).
