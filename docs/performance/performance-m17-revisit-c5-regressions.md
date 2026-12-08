# M17 revisit: gates and regression review

[Implementation and reviewed dispositions](performance-m17-revisit.md).
Both unrounded pairs must pass. A target passes below 2× only in both complete 448 histories.
Every original row is retained. Follow-up populations are additional histories.

| Target | Fixed-history current × | Immediate-history current × | Fixed-history managed ns/op | Fixed-history native ns/op | <2× in both histories |
|---|---:|---:|---:|---:|---|
| M17.12 / already_held_shared_lock | 2.004 / 1.997 | 1.989 / 2.009 | 1.777 / 1.777 | 0.887 / 0.890 | False |
| M17.12 / shared_owner_churn | 57.388 / 58.548 | 55.729 / 55.279 | 509.079 / 519.617 | 8.871 / 8.875 | False |
| M17.12 / database_already_held_shared_lock | 1.752 / 1.800 | 1.846 / 2.004 | 1.555 / 1.599 | 0.888 / 0.888 | False |
| M17.13 / packed_record_header_decode | 2.619 / 2.245 | 2.421 / 2.792 | 0.821 / 0.822 | 0.314 / 0.366 | False |
| M17.13 / exact_span_page_edge_decode | 2.031 / 1.865 | 1.697 / 1.690 | 1.547 / 1.422 | 0.761 / 0.763 | False |

| Population | Cases | <1× | <1.2× | <1.6× | <2× | <5× | Repeated >5% reviews |
|---|---:|---:|---:|---:|---:|---:|---:|
| m17-revisit-c5-layers | 70 | 8 | 13 | 31 | 44 | 70 | 2 |
| m17-revisit-c5-layers-default | 70 | 6 | 12 | 25 | 38 | 68 | 3 |
| m17-revisit-c5-spill | 15 | 1 | 3 | 5 | 7 | 12 | 1 |
| m17-revisit-c5-tiny | 21 | 1 | 1 | 5 | 8 | 8 | 0 |
| m17-revisit-c5-overflow | 6 | 0 | 1 | 2 | 2 | 3 | 0 |
| m17-revisit-c5-rtree-scale | 6 | 0 | 2 | 3 | 5 | 6 | 0 |
| m17-revisit-c5-rtree-zero | 6 | 1 | 2 | 4 | 5 | 5 | 0 |
| m17-revisit-c5-rtree-tiny | 6 | 1 | 1 | 4 | 5 | 5 | 0 |
| m17-revisit-c5-reads | 74 | 14 | 14 | 20 | 24 | 68 | 1 |
| m17-revisit-c5-default | 74 | 13 | 13 | 15 | 17 | 32 | 0 |
| m17-revisit-c5-wal | 12 | 0 | 0 | 11 | 12 | 12 | 0 |
| m17-revisit-c5-qualification | 448 | 78 | 177 | 257 | 345 | 439 | 8 |
| m17-revisit-c5-retained | 120 | 16 | 35 | 55 | 75 | 107 | 15 |
| m17-revisit-c5-default-retained | 68 | 8 | 16 | 28 | 36 | 58 | 19 |
| m17-revisit-c5-startup8 | 8 | 0 | 0 | 1 | 2 | 6 | 2 |
| m17-revisit-c5-UTF-8 | 6 | 0 | 1 | 3 | 4 | 6 | 0 |
| m17-revisit-c5-UTF-16le | 6 | 0 | 1 | 2 | 3 | 5 | 0 |
| m17-revisit-c5-UTF-16be | 6 | 0 | 1 | 2 | 3 | 5 | 0 |
| m17-revisit-c5-front | 22 | 0 | 0 | 4 | 8 | 20 | 1 |
| m17-revisit-c5-front-default | 22 | 0 | 0 | 3 | 9 | 16 | 0 |
| m17-revisit-c5-writes | 44 | 0 | 9 | 41 | 44 | 44 | 3 |
| m17-revisit-c5-fts4 | 4 | 0 | 2 | 2 | 2 | 4 | 1 |
| m17-revisit-c5-fixed | 448 | 79 | 184 | 258 | 340 | 440 | 10 |
| m17-revisit-c5-default-families | 91 | 7 | 8 | 15 | 19 | 42 | 3 |
| m17-revisit-c5-default-foundations | 92 | 30 | 54 | 70 | 75 | 90 | 3 |
| m17-revisit-c5-maintenance-clean | 30 | 0 | 3 | 19 | 26 | 30 | 1 |
| m17-revisit-c5-maintenance | 30 | 0 | 5 | 17 | 26 | 30 | 2 |
| m17-revisit-c5-followup | 448 | 79 | 188 | 255 | 341 | 440 | 11 |
| m17-revisit-c5-common-followup-layers-default | 70 | 7 | 12 | 27 | 38 | 67 | 0 |
| m17-revisit-c5-common-followup-wal | 12 | 0 | 0 | 11 | 12 | 12 | 0 |
| m17-revisit-c5-common-followup-front | 22 | 0 | 0 | 4 | 8 | 20 | 0 |
| m17-revisit-c5-common-followup-front-default | 22 | 0 | 0 | 3 | 8 | 16 | 0 |
| m17-revisit-c5-common-followup-writes | 44 | 0 | 9 | 41 | 44 | 44 | 0 |
| m17-revisit-c5-images | 52 | 10 | 18 | 27 | 33 | 50 | 3 |
| m17-revisit-c5-images-default | 52 | 7 | 17 | 26 | 30 | 49 | 4 |
| m17-revisit-c5-coverage-followup | 16 | 3 | 4 | 7 | 9 | 9 | 0 |

## All repeated >5% observations

These include ratio-only changes. The major column identifies values >10% in both pairs.
First-use observations are listed separately below. Attribution and unresolved status remain in the overview.

| Population / scenario | Managed change % | Ratio change % | Prepare change % | Major fields | Current slowdown × |
|---|---:|---:|---:|---|---:|
| m17-revisit-c5-layers / group-mixed / 1000 / 256 / 16777216 | 0.2 / 0.4 | 1.8 / -0.4 | 20.4 / 5.4 |  | 2.426 / 2.371 |
| m17-revisit-c5-layers / rtree-limit / 10000 / 256 / 16777216 | 7.1 / -3.5 | 12.9 / 5.1 | -1.5 / -3.8 |  | 1.324 / 1.261 |
| m17-revisit-c5-layers-default / numeric-point / 1000 / 256 / 16777216 | 18.0 / 2.4 | 13.0 / 2.8 | 19.1 / 7.4 |  | 2.571 / 2.234 |
| m17-revisit-c5-layers-default / window-control / 1000 / 256 / 16777216 | 21.0 / 17.5 | 22.1 / 17.0 | 6.3 / -1.2 | managedChangePercent, slowdownChangePercent | 1.086 / 1.100 |
| m17-revisit-c5-layers-default / sort-full / 10000 / 256 / 16777216 | 9.0 / 9.1 | 10.3 / 10.0 | 0.1 / 3.6 |  | 1.422 / 1.424 |
| m17-revisit-c5-spill / group-desc / 1000 / 256 / 65536 | -0.2 / -1.3 | 1.3 / -1.6 | 14.6 / 11.4 | prepareChangePercent | 1.531 / 1.556 |
| m17-revisit-c5-reads / count / 10000 / 0 / 16777216 | 2.9 / 22.4 | 6.5 / 9.9 | -2.5 / 2.1 |  | 1.931 / 2.008 |
| m17-revisit-c5-qualification / m1-codecs-representative / original_6_7_byte_decode | 3.5 / 15.0 | 5.8 / 14.1 | — |  | 1.399 / 1.401 |
| m17-revisit-c5-qualification / m1-codecs-representative / exact_span_page_edge_encode | 7.4 / 6.1 | 10.3 / 4.9 | — |  | 0.715 / 0.728 |
| m17-revisit-c5-qualification / m1-codecs-records / record_wide_constants_encode_owned | 0.2 / -0.1 | 6.7 / 7.0 | — |  | 0.897 / 0.956 |
| m17-revisit-c5-qualification / m3-pager / growing_wal_3000_commits / FULL / native-default | 13.3 / 81.5 | 21.4 / -57.0 | — | managedChangePercent | 1.414 / 0.670 |
| m17-revisit-c5-qualification / m6-execution / sparse_parameter_name_and_index | 16.6 / -0.1 | 10.3 / 14.6 | — | slowdownChangePercent | 0.366 / 0.359 |
| m17-revisit-c5-qualification / fts-lookup / common-limit-column | 17.5 / 9.1 | 17.5 / 9.1 | — |  | 2.274 / 2.092 |
| m17-revisit-c5-qualification / fts-lookup / common-limit-deleted | 6.9 / 5.9 | 2.4 / -9.3 | — |  | 2.454 / 2.514 |
| m17-revisit-c5-qualification / fts-merge / step-column / WAL/NORMAL | 24.8 / -40.6 | 36.9 / 16.5 | — | slowdownChangePercent | 1.320 / 1.341 |
| m17-revisit-c5-retained / maintenance / rebuild_same / NORMAL | 1.4 / 2.8 | 5.5 / 5.6 | — |  | 1.526 / 1.683 |
| m17-revisit-c5-retained / extensions / phrase_cold_limit | 238.9 / 115.5 | -10.4 / -4.4 | — | managedChangePercent | 0.969 / 1.111 |
| m17-revisit-c5-retained / extensions / prefix_cold_limit | 17.3 / 55.9 | 6.3 / -9.5 | — | managedChangePercent | 0.733 / 0.649 |
| m17-revisit-c5-retained / extensions / written_native_seek | -64.9 / 5.2 | 29.7 / 8.4 | — |  | 1.362 / 1.343 |
| m17-revisit-c5-retained / extensions / written_native_reverse | -36.6 / 0.5 | 29.2 / 13.4 | — | slowdownChangePercent | 1.281 / 1.479 |
| m17-revisit-c5-retained / extensions / written_managed_no_index_seek | 50.3 / 39.8 | 12.0 / 15.8 | — | managedChangePercent, slowdownChangePercent | 1.108 / 1.117 |
| m17-revisit-c5-retained / extensions / written_managed_no_index_reverse | 54.8 / -28.7 | 9.0 / 76.5 | — |  | 1.192 / 1.157 |
| m17-revisit-c5-retained / extensions / fts5_large_update | -1.9 / -1.3 | 15.8 / 7.8 | — |  | 4.728 / 4.563 |
| m17-revisit-c5-retained / extensions / fts5_large_update_explicit_bounds | -2.3 / -5.6 | 9.5 / 13.2 | — |  | 4.628 / 4.574 |
| m17-revisit-c5-retained / extensions / fts5_large_delete | -1.9 / -3.6 | 9.1 / 5.8 | — |  | 4.123 / 4.244 |
| m17-revisit-c5-retained / extensions / fts4_external_large_insert | 25.8 / 52.2 | 9.1 / 21.9 | — | managedChangePercent | 3.936 / 4.459 |
| m17-revisit-c5-retained / coverage / checkpoint_sql_NORMAL | 10.0 / 8.0 | 12.8 / 31.4 | — | slowdownChangePercent | 7.689 / 7.677 |
| m17-revisit-c5-retained / coverage / checkpoint_sql_FULL | 8.9 / 10.2 | 11.9 / 28.0 | — | slowdownChangePercent | 7.690 / 7.532 |
| m17-revisit-c5-retained / coverage / blob_write_64k_FULL | 11.1 / 5.6 | 12.4 / 1.3 | — |  | 1.679 / 1.440 |
| m17-revisit-c5-retained / merge / request16 | 13.2 / -6.7 | 11.0 / 114.9 | — | slowdownChangePercent | 1.642 / 1.572 |
| m17-revisit-c5-default-retained / extensions / or_cold_limit | 15.2 / 9.3 | 1.3 / 5.5 | — |  | 1.111 / 1.123 |
| m17-revisit-c5-default-retained / extensions / or_warm_history | 12.3 / -0.5 | 20.3 / 7.5 | — |  | 0.892 / 0.824 |
| m17-revisit-c5-default-retained / extensions / not_cold_limit | 40.3 / 9.0 | 16.2 / 11.6 | — | slowdownChangePercent | 1.000 / 1.084 |
| m17-revisit-c5-default-retained / extensions / not_warm_history | 30.5 / 30.1 | 18.2 / 25.8 | — | managedChangePercent, slowdownChangePercent | 0.858 / 0.882 |
| m17-revisit-c5-default-retained / extensions / prefix_cold_limit | 14.7 / 29.1 | 10.6 / 28.1 | — | managedChangePercent, slowdownChangePercent | 0.674 / 0.806 |
| m17-revisit-c5-default-retained / extensions / prefix_warm_history | 6.4 / 13.6 | 3.5 / 17.4 | — |  | 0.201 / 0.215 |
| m17-revisit-c5-default-retained / extensions / phrase_reverse_bound | 8.8 / 26.1 | -5.0 / 50.4 | — |  | 0.980 / 1.490 |
| m17-revisit-c5-default-retained / extensions / written_native_reverse | -9.5 / 12.8 | 11.3 / 28.0 | — | slowdownChangePercent | 1.243 / 1.345 |
| m17-revisit-c5-default-retained / extensions / written_managed_seek | 30.6 / 40.3 | 31.8 / -2.9 | — | managedChangePercent | 1.343 / 1.039 |
| m17-revisit-c5-default-retained / extensions / written_managed_reverse | 12.1 / 29.5 | 17.1 / 2.2 | — | managedChangePercent | 1.113 / 1.044 |
| m17-revisit-c5-default-retained / extensions / written_managed_no_index_reverse | 56.8 / 38.1 | 20.0 / 4.4 | — | managedChangePercent | 1.201 / 1.201 |
| m17-revisit-c5-default-retained / extensions / fts4_large_delete | 1.4 / 19.2 | 13.2 / 22.5 | — | slowdownChangePercent | 4.782 / 4.982 |
| m17-revisit-c5-default-retained / extensions / fts5_large_update | -3.6 / -4.4 | 10.1 / 6.6 | — |  | 3.987 / 4.045 |
| m17-revisit-c5-default-retained / extensions / fts5_large_update_explicit_bounds | -7.3 / -3.2 | 5.8 / 6.2 | — |  | 3.666 / 3.829 |
| m17-revisit-c5-default-retained / extensions / fts5_large_delete | -2.9 / -3.6 | 6.4 / 6.1 | — |  | 3.526 / 3.681 |
| m17-revisit-c5-default-retained / extensions / contentless_large_delete | -10.5 / 4.1 | 26.1 / 9.9 | — |  | 1.247 / 1.350 |
| m17-revisit-c5-default-retained / extensions / fts4_contentless_large_insert | 3.0 / 4.9 | 5.3 / 6.0 | — |  | 3.438 / 3.472 |
| m17-revisit-c5-default-retained / extensions / legacy_contentless_large_insert | -3.0 / -3.4 | 6.7 / 5.4 | — |  | 2.989 / 3.093 |
| m17-revisit-c5-default-retained / coverage / checkpoint_sql_NORMAL | 12.5 / 1.9 | 10.9 / 5.6 | — |  | 6.727 / 8.425 |
| m17-revisit-c5-startup8 / extensions / phrase_cold_limit | 37.2 / 15.0 | -26.0 / 2.8 | — | managedChangePercent | 1.259 / 1.645 |
| m17-revisit-c5-startup8 / coverage / eight_readers_one_writer_NORMAL | -0.5 / 29.5 | 20.7 / 9.2 | — |  | 4.741 / 3.692 |
| m17-revisit-c5-front / between-control / 10000 / 0 / 16777216 | 12.2 / 3.8 | 5.8 / 7.0 | -2.2 / 1.3 |  | 3.826 / 3.987 |
| m17-revisit-c5-writes / fk-composite-parent / Full / False | 9.3 / 5.1 | -7.4 / 2.9 | — / — |  | 1.200 / 1.254 |
| m17-revisit-c5-writes / plain-delete / Full / True | 7.1 / 9.3 | -4.1 / 5.2 | — / — |  | 1.113 / 1.231 |
| m17-revisit-c5-writes / fk-cascade / Full / True | 7.4 / 129.6 | 2.5 / -6.3 | — / — |  | 1.357 / 1.273 |
| m17-revisit-c5-fts4 / fts4 / fts4_request1 / NORMAL | 7.4 / -59.8 | 5.3 / 5.8 | — |  | 1.106 / 1.123 |
| m17-revisit-c5-fixed / m1-codecs-representative / packed_record_header_encode_decode | 10.7 / 7.5 | 3.0 / 7.8 | — |  | 1.539 / 1.565 |
| m17-revisit-c5-fixed / m1-codecs-records / record_wide_alternating_nulls_encode_owned | 28.6 / 20.7 | 30.3 / 25.9 | — | managedChangePercent, slowdownChangePercent | 1.384 / 1.359 |
| m17-revisit-c5-fixed / m1-codecs-values / declared_affinity_numeric | 0.5 / -0.1 | 10.5 / 5.4 | — |  | 1.102 / 1.037 |
| m17-revisit-c5-fixed / queries / scan / execute | 7.1 / 1.4 | 11.5 / 5.1 | — |  | 0.772 / 0.734 |
| m17-revisit-c5-fixed / queries / window_rank / execute | 10.5 / 15.3 | 9.4 / 18.0 | — | managedChangePercent | 1.608 / 1.733 |
| m17-revisit-c5-fixed / api / trace_scan | 2.8 / -2.1 | 7.2 / 7.7 | — |  | 1.150 / 1.114 |
| m17-revisit-c5-fixed / api / progress_scan | 2.2 / -4.4 | 5.2 / 8.4 | — |  | 1.044 / 1.041 |
| m17-revisit-c5-fixed / extensions / fts5 / wal-update-commits / WAL/FULL / one commit per operation | 12.2 / 11.3 | 4.3 / 2.8 | — | managedChangePercent | 1.599 / 1.559 |
| m17-revisit-c5-fixed / fts-lookup / contentless-deleted | 8.9 / 22.0 | 2.9 / 8.5 | — |  | 2.983 / 3.200 |
| m17-revisit-c5-fixed / parity-maintenance / generated_transfer_no_index | -8.5 / 5.9 | 17.2 / 11.0 | — | slowdownChangePercent | 1.309 / 1.543 |
| m17-revisit-c5-default-families / queries / or_in / execute | 29.1 / 1.3 | 37.4 / 7.6 | — |  | 11.892 / 9.055 |
| m17-revisit-c5-default-families / extensions / rtree / wal-update-commits / WAL/NORMAL / one commit per operation | 8.2 / 7.8 | 8.2 / 7.1 | — |  | 2.054 / 2.155 |
| m17-revisit-c5-default-families / extensions / rtree / wal-update-commits / WAL/FULL / one commit per operation | 7.4 / 10.9 | 6.4 / -5.4 | — |  | 1.389 / 1.317 |
| m17-revisit-c5-default-foundations / m1-codecs-representative / mixed_1_9_byte_encode_decode | -1.6 / 7.0 | 5.8 / 18.6 | — |  | 0.548 / 0.591 |
| m17-revisit-c5-default-foundations / m1-codecs-representative / exact_span_page_edge_decode | 6.8 / 6.8 | 9.0 / 9.2 | — |  | 2.051 / 1.911 |
| m17-revisit-c5-default-foundations / m1-codecs-values / declared_affinity_numeric | 0.6 / 18.5 | 13.0 / 25.3 | — | slowdownChangePercent | 1.428 / 1.591 |
| m17-revisit-c5-maintenance-clean / maintenance / rebuild_4096_to_512 / NORMAL | 9.6 / 15.4 | 8.5 / 4.0 | — |  | 1.897 / 1.754 |
| m17-revisit-c5-maintenance / maintenance / backup_same / FULL | 9.5 / 6.4 | 12.3 / 8.6 | — |  | 1.193 / 1.081 |
| m17-revisit-c5-maintenance / index-maintenance / rebuild_1024_to_4096 / NORMAL | 5.1 / 0.9 | 7.4 / 6.7 | — |  | 1.241 / 1.228 |
| m17-revisit-c5-followup / m1-codecs-representative / exact_span_page_edge_decode | 10.7 / 30.5 | 10.5 / 28.0 | — | managedChangePercent, slowdownChangePercent | 1.814 / 2.190 |
| m17-revisit-c5-followup / m1-codecs-records / record_wide_all_nulls_encode_owned | 10.9 / 5.6 | 12.9 / 8.7 | — |  | 0.695 / 0.703 |
| m17-revisit-c5-followup / m1-codecs-values / declared_affinity_numeric | 13.2 / -0.4 | 6.7 / 8.0 | — |  | 1.019 / 0.965 |
| m17-revisit-c5-followup / m3-pager / growing_wal_3000_commits / FULL / native-default | -9.2 / 129.7 | 221.5 / 466.5 | — | slowdownChangePercent | 1.103 / 2.489 |
| m17-revisit-c5-followup / m3-pager / growing_wal_300_commits / FULL / conservative-psow-0 | 8.4 / 13.2 | 2.1 / -5.3 | — |  | 1.123 / 1.032 |
| m17-revisit-c5-followup / m6-execution / prepared_narrow_scan_unordered | -0.9 / 3.8 | 5.7 / 6.8 | — |  | 1.059 / 1.102 |
| m17-revisit-c5-followup / builtins / core_text / prepare | 5.3 / 6.4 | 4.6 / -0.1 | — |  | 2.235 / 2.154 |
| m17-revisit-c5-followup / extensions / rtree / wal-update-commits / WAL/FULL / one commit per operation | 12.0 / 7.2 | -8.8 / 2.6 | — |  | 1.094 / 1.164 |
| m17-revisit-c5-followup / fts-merge / step-16 / WAL/NORMAL | 9.1 / 2.2 | 7.1 / 20.7 | — |  | 1.903 / 1.611 |
| m17-revisit-c5-followup / fts-merge / step-none / WAL/NORMAL | 48.7 / 6.9 | -21.6 / 65.0 | — |  | 1.381 / 2.057 |
| m17-revisit-c5-followup / parity-maintenance / backup_1024_to_4096 | 6.5 / 6.4 | 18.3 / 41.3 | — | slowdownChangePercent | 1.548 / 1.998 |
| m17-revisit-c5-images / extensions / written_native_seek | 64.4 / 17.3 | -10.0 / 3.5 | — | managedChangePercent | 1.169 / 1.205 |
| m17-revisit-c5-images / extensions / written_native_reverse | 33.0 / 1.4 | 16.5 / 11.8 | — | slowdownChangePercent | 1.369 / 1.342 |
| m17-revisit-c5-images / extensions / written_managed_no_index_reverse | 121.8 / 11.9 | -35.3 / 10.5 | — | managedChangePercent | 0.937 / 0.963 |
| m17-revisit-c5-images-default / extensions / and_warm_history | 3.5 / 7.2 | 8.1 / 8.2 | — |  | 0.803 / 0.825 |
| m17-revisit-c5-images-default / extensions / not_cold_limit | 5.8 / 15.3 | 6.3 / 12.0 | — |  | 0.945 / 1.008 |
| m17-revisit-c5-images-default / extensions / clustered3_range | 10.6 / 6.0 | -19.6 / 5.3 | — |  | 1.272 / 1.314 |
| m17-revisit-c5-images-default / extensions / skewed5_point | 6.8 / 7.0 | 7.9 / 8.1 | — |  | 1.316 / 1.341 |

## Newly crossing below 2×

| Population / scenario | Before × | Current × |
|---|---:|---:|
| m17-revisit-c5-layers / record-set-limit / 1000 / 256 / 16777216 | 1.920 / 1.946 | 2.011 / 1.955 |
| m17-revisit-c5-rtree-scale / rtree-empty / 100000 / 0 / 16777216 | 1.891 / 1.764 | 2.176 / 1.667 |
| m17-revisit-c5-reads / count / 10000 / 0 / 16777216 | 1.813 / 1.827 | 1.931 / 2.008 |
| m17-revisit-c5-qualification / m2-vfs / already_held_shared_lock | 1.994 / 1.997 | 1.989 / 2.009 |
| m17-revisit-c5-qualification / extensions / fts4 / wal-update-commits / WAL/NORMAL / one commit per operation | 1.960 / 2.000 | 1.989 / 2.045 |
| m17-revisit-c5-qualification / fts-lookup / common-limit-column | 1.935 / 1.917 | 2.274 / 2.092 |
| m17-revisit-c5-qualification / parity-functions / median_index_range / execute | 1.976 / 1.991 | 1.919 / 2.016 |
| m17-revisit-c5-retained / extensions / prefix_cold_complete | 1.815 / 1.829 | 1.748 / 2.028 |
| m17-revisit-c5-default-retained / extensions / or_cold_complete | 1.528 / 1.470 | 2.274 / 1.491 |
| m17-revisit-c5-default-retained / extensions / not_cold_complete | 1.622 / 1.547 | 2.263 / 1.450 |
| m17-revisit-c5-default-retained / extensions / prefix_cold_complete | 1.526 / 1.578 | 2.206 / 1.536 |
| m17-revisit-c5-front-default / json-multiple-consumers / 10000 / 0 / 16777216 | 1.906 / 1.892 | 1.906 / 2.061 |
| m17-revisit-c5-default-families / queries / intersect / execute | 1.738 / 1.763 | 2.300 / 1.776 |
| m17-revisit-c5-default-families / api / client_data | 1.901 / 1.855 | 2.024 / 1.847 |
| m17-revisit-c5-default-foundations / m1-codecs-representative / exact_span_page_edge_decode | 1.882 / 1.751 | 2.051 / 1.911 |
| m17-revisit-c5-followup / m1-codecs-representative / exact_span_page_edge_decode | 1.643 / 1.710 | 1.814 / 2.190 |
| m17-revisit-c5-followup / m2-vfs / database_already_held_shared_lock | 1.995 / 1.998 | 2.012 / 1.996 |
| m17-revisit-c5-followup / m3-pager / growing_wal_3000_commits / FULL / native-default | 0.343 / 0.439 | 1.103 / 2.489 |
| m17-revisit-c5-followup / fts-merge / step-none / WAL/NORMAL | 1.763 / 1.246 | 1.381 / 2.057 |
| m17-revisit-c5-followup / parity-functions / median_index_range / execute | 1.945 / 1.901 | 2.030 / 1.960 |
| m17-revisit-c5-common-followup-layers-default / rtree-empty / 10000 / 256 / 16777216 | 1.959 / 1.711 | 1.996 / 2.286 |
| m17-revisit-c5-common-followup-front / json-tree-changing / 10000 / 0 / 16777216 | 1.983 / 1.999 | 1.969 / 2.005 |
| m17-revisit-c5-common-followup-front-default / point-control / 10000 / 0 / 16777216 | 1.905 / 1.964 | 1.905 / 2.026 |
| m17-revisit-c5-images-default / extensions / or_cold_complete | 1.474 / 1.570 | 1.474 / 2.050 |

## Cold execution observations

Two first-execution observations per complete history are not a steady-state confidence interval.

| Population / scenario | Managed change % |
|---|---:|
| m17-revisit-c5-layers / numeric-long / 1000 / 256 / 16777216 | 6.6 / 5.7 |
| m17-revisit-c5-layers-default / group-mixed / 1000 / 256 / 16777216 | 36.9 / 6.8 |
| m17-revisit-c5-layers-default / sort-descending / 1000 / 256 / 16777216 | 7.9 / 5.5 |
| m17-revisit-c5-layers-default / sort-offset / 1000 / 256 / 16777216 | 8.1 / 7.3 |
| m17-revisit-c5-spill / group-range / 1000 / 256 / 65536 | 11.7 / 7.6 |
| m17-revisit-c5-spill / sort-hidden / 1000 / 256 / 65536 | 10.0 / 8.4 |
| m17-revisit-c5-default / min / 1000 / 0 / 16777216 | 21.4 / 24.7 |
| m17-revisit-c5-common-followup-layers-default / record-projection / 1000 / 256 / 16777216 | 29.2 / 148.8 |
| m17-revisit-c5-common-followup-layers-default / rtree-selective / 10000 / 256 / 16777216 | 6.8 / 52.6 |

Raw rows, hashes and review ledger (`benchmarks/results/m17-revisit-c5-regression-dispositions.json`).
