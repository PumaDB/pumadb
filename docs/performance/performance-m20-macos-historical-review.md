# M20 macos: every historical engine change

Historical M19 v315 versus the fresh M20 candidate. These are screening flags, not closely paired causal measurements.
Original observations remain unchanged. Follow-up dispositions are in the [completion performance report](performance-m20-provider-completion.md).

| Scenario | Historical ratio | Current ratio | Managed time change % | Ratio change % | Lost threshold passes | Repeated >5% flag |
| --- | ---: | ---: | ---: | ---: | --- | --- |
| m1-codecs / varint_encode_decode | 0.506 / 0.503 | 0.513 / 0.500 | -9.476 / -3.480 | 1.325 / -0.625 | — | False |
| m1-codecs-representative / original_6_7_byte_encode | 0.505 / 0.510 | 0.497 / 0.502 | -1.592 / -1.212 | -1.593 / -1.524 | — | False |
| m1-codecs-representative / original_6_7_byte_decode | 1.347 / 1.226 | 1.250 / 1.406 | -11.835 / 13.961 | -7.175 / 14.655 | — | False |
| m1-codecs-representative / original_6_7_byte_encode_decode | 0.448 / 0.478 | 0.433 / 0.488 | -3.756 / -1.242 | -3.237 / 2.190 | — | False |
| m1-codecs-representative / mixed_1_9_byte_encode | 0.658 / 0.677 | 0.651 / 0.648 | -4.006 / 0.139 | -1.017 / -4.231 | — | False |
| m1-codecs-representative / mixed_1_9_byte_decode | 1.603 / 1.466 | 1.620 / 1.490 | 0.005 / -1.695 | 1.064 / 1.621 | — | False |
| m1-codecs-representative / mixed_1_9_byte_encode_decode | 0.491 / 0.546 | 0.535 / 0.613 | -0.273 / 10.330 | 8.852 / 12.251 | — | True |
| m1-codecs-representative / packed_record_header_encode | 1.376 / 1.412 | 1.353 / 1.282 | 0.000 / -6.263 | -1.668 / -9.238 | — | False |
| m1-codecs-representative / packed_record_header_decode | 2.669 / 2.481 | 2.759 / 2.426 | -0.034 / -9.756 | 3.360 / -2.226 | — | False |
| m1-codecs-representative / packed_record_header_encode_decode | 1.392 / 1.501 | 1.412 / 1.550 | 9.228 / 1.293 | 1.488 / 3.269 | — | False |
| m1-codecs-representative / exact_span_page_edge_encode | 0.540 / 0.654 | 0.568 / 0.569 | 11.859 / -12.946 | 5.051 / -12.950 | — | False |
| m1-codecs-representative / exact_span_page_edge_decode | 1.885 / 1.697 | 1.680 / 1.711 | -11.587 / 0.283 | -10.892 / 0.815 | — | False |
| m1-codecs-representative / exact_span_page_edge_encode_decode | 0.535 / 0.548 | 0.511 / 0.517 | -0.769 / -0.370 | -4.580 / -5.497 | — | False |
| m1-codecs-records / record_numeric_row_encode_owned | 0.481 / 0.500 | 0.438 / 0.540 | -1.173 / 14.318 | -8.978 / 7.954 | — | False |
| m1-codecs-records / record_numeric_row_decode_owned | 0.698 / 0.636 | 0.652 / 0.709 | -4.456 / -0.084 | -6.577 / 11.353 | — | False |
| m1-codecs-records / record_text_blob_row_encode_owned | 0.477 / 0.495 | 0.502 / 0.505 | -1.960 / 8.944 | 5.206 / 2.166 | — | False |
| m1-codecs-records / record_text_blob_row_decode_owned | 0.435 / 0.435 | 0.438 / 0.450 | 1.301 / -0.056 | 0.590 / 3.574 | — | False |
| m1-codecs-records / record_wide_header_encode_owned | 0.689 / 0.707 | 0.735 / 0.721 | 3.829 / 2.963 | 6.577 / 1.968 | — | False |
| m1-codecs-records / record_wide_header_decode_owned | 0.954 / 0.918 | 0.910 / 0.936 | -0.667 / 0.900 | -4.679 / 1.997 | — | False |
| m1-codecs-records / record_wide_numeric_encode_owned | 0.954 / 0.972 | 1.072 / 1.201 | 3.546 / 15.905 | 12.278 / 23.574 | 1, 1.2 | True |
| m1-codecs-records / record_wide_numeric_decode_owned | 0.950 / 0.954 | 0.957 / 0.953 | 1.105 / 1.127 | 0.734 / -0.172 | — | False |
| m1-codecs-records / record_wide_alternating_nulls_encode_owned | 1.044 / 1.141 | 1.185 / 1.033 | 10.747 / -9.381 | 13.490 / -9.489 | — | False |
| m1-codecs-records / record_wide_alternating_nulls_decode_owned | 0.815 / 0.834 | 0.801 / 0.830 | 0.038 / 1.723 | -1.706 / -0.423 | — | False |
| m1-codecs-records / record_wide_mixed_numeric_encode_owned | 0.969 / 0.948 | 1.020 / 1.025 | 3.534 / 1.785 | 5.250 / 8.153 | 1 | True |
| m1-codecs-records / record_wide_mixed_numeric_decode_owned | 0.994 / 1.001 | 1.007 / 0.998 | 1.231 / 1.537 | 1.257 / -0.204 | — | False |
| m1-codecs-records / record_wide_all_nulls_encode_owned | 0.712 / 0.645 | 0.751 / 0.720 | 4.336 / -1.447 | 5.384 / 11.716 | — | True |
| m1-codecs-records / record_wide_all_nulls_decode_owned | 0.673 / 0.706 | 0.705 / 0.710 | 0.405 / 1.144 | 4.704 / 0.539 | — | False |
| m1-codecs-records / record_wide_constants_encode_owned | 0.785 / 0.903 | 0.741 / 0.777 | -3.622 / -17.418 | -5.617 / -13.881 | — | False |
| m1-codecs-records / record_wide_constants_decode_owned | 0.828 / 0.837 | 0.838 / 0.819 | 0.879 / 0.232 | 1.185 / -2.086 | — | False |
| m1-codecs-values / decimal_affinity_utf8 | 0.884 / 1.046 | 1.007 / 1.070 | -0.178 / -5.473 | 13.842 / 2.227 | — | False |
| m1-codecs-values / decimal_affinity_utf16le | 1.018 / 1.119 | 1.087 / 1.158 | -3.801 / 3.091 | 6.843 / 3.485 | — | False |
| m1-codecs-values / integer_affinity_utf8 | 0.687 / 0.735 | 0.792 / 0.736 | 7.342 / 0.142 | 15.269 / 0.107 | — | False |
| m1-codecs-values / integer_affinity_utf16le | 1.051 / 1.030 | 1.156 / 1.051 | 0.798 / 1.539 | 9.914 / 1.987 | — | False |
| m1-codecs-values / text_utf8_to_utf16le | 1.081 / 1.060 | 1.060 / 1.060 | -1.629 / 1.813 | -1.998 / 0.036 | — | False |
| m1-codecs-values / text_utf16le_to_utf8 | 0.966 / 1.006 | 1.014 / 1.035 | 1.853 / 2.847 | 4.991 / 2.853 | — | False |
| m1-codecs-values / text_utf16le_ascii_to_utf8 | 0.667 / 0.634 | 0.644 / 0.652 | -2.232 / 4.430 | -3.561 / 2.906 | — | False |
| m1-codecs-values / text_utf16le_short_to_utf8 | 1.008 / 0.995 | 1.020 / 1.047 | 0.271 / 0.815 | 1.223 / 5.297 | — | False |
| m1-codecs-values / text_utf16le_dense_to_utf8 | 1.120 / 1.128 | 1.159 / 1.169 | -0.340 / 2.210 | 3.451 / 3.596 | — | False |
| m1-codecs-values / text_utf16be_to_utf8 | 1.266 / 1.235 | 1.305 / 1.271 | 0.322 / -0.617 | 3.116 / 2.886 | — | False |
| m1-codecs-values / text_utf16be_short_to_utf8 | 1.022 / 1.049 | 1.071 / 1.067 | 7.495 / 0.159 | 4.767 / 1.764 | — | False |
| m1-codecs-values / text_utf16be_ascii_to_utf8 | 0.853 / 0.850 | 0.863 / 0.920 | -0.152 / 7.764 | 1.141 / 8.184 | — | False |
| m1-codecs-values / text_utf16be_dense_to_utf8 | 1.243 / 1.393 | 1.264 / 1.318 | 0.611 / 1.242 | 1.696 / -5.379 | — | False |
| m1-codecs-values / text_utf16be_long_to_utf8 | 1.036 / 1.046 | 1.047 / 1.039 | 0.950 / -0.441 | 1.105 / -0.698 | — | False |
| m1-codecs-values / declared_affinity | 0.454 / 0.568 | 0.455 / 0.459 | -0.747 / 1.740 | 0.380 / -19.222 | — | False |
| m1-codecs-values / declared_affinity_integer | 0.700 / 0.777 | 0.875 / 0.729 | 0.000 / 4.122 | 24.991 / -6.232 | — | False |
| m1-codecs-values / declared_affinity_text | 0.917 / 1.000 | 0.917 / 0.917 | 0.009 / -0.017 | 0.017 / -8.350 | — | False |
| m1-codecs-values / declared_affinity_varchar | 0.840 / 0.681 | 0.653 / 0.727 | -1.542 / -0.021 | -22.210 / 6.767 | — | False |
| m1-codecs-values / declared_affinity_blob | 0.999 / 0.769 | 0.998 / 0.769 | -0.010 / -0.009 | -0.057 / -0.009 | — | False |
| m1-codecs-values / declared_affinity_real | 0.786 / 0.786 | 0.786 / 0.786 | -0.009 / 0.009 | -0.009 / 0.009 | — | False |
| m1-codecs-values / declared_affinity_numeric | 0.876 / 0.981 | 0.982 / 0.907 | 0.123 / 12.943 | 12.099 / -7.581 | — | False |
| m1-codecs-values / declared_affinity_late_int | 0.475 / 0.486 | 0.447 / 0.456 | -5.518 / -5.078 | -5.848 / -6.285 | — | False |
| m1-codecs-values / decimal_signed_utf8 | 1.108 / 1.137 | 1.127 / 1.159 | 3.559 / -0.665 | 1.666 / 1.962 | — | False |
| m1-codecs-values / decimal_whitespace_utf8 | 1.224 / 1.269 | 1.279 / 1.181 | 3.633 / -6.248 | 4.527 / -6.964 | — | False |
| m1-codecs-values / decimal_exponent_utf8 | 1.117 / 1.134 | 1.148 / 1.139 | 6.320 / -0.774 | 2.725 / 0.460 | — | False |
| m1-codecs-values / integer_boundary_utf8 | 0.993 / 0.993 | 0.956 / 0.952 | -4.095 / -3.470 | -3.710 / -4.192 | — | False |
| m1-codecs-values / decimal_long_utf8 | 0.694 / 0.713 | 0.711 / 0.710 | 2.563 / -1.290 | 2.371 / -0.358 | — | False |
| m1-codecs-comparisons / mixed_storage_class_compare | 1.061 / 0.994 | 0.997 / 1.004 | -1.400 / -0.567 | -6.029 / 1.026 | — | False |
| m1-codecs-checksums / wal_checksum_8_little_endian | 1.347 / 1.341 | 1.347 / 1.344 | -0.095 / 0.296 | 0.018 / 0.216 | — | False |
| m1-codecs-checksums / wal_checksum_8_big_endian | 1.354 / 1.349 | 1.348 / 1.345 | -0.458 / -0.331 | -0.454 / -0.331 | — | False |
| m1-codecs-checksums / wal_checksum_24_little_endian | 1.112 / 1.106 | 1.096 / 1.108 | -1.025 / 0.130 | -1.448 / 0.181 | — | False |
| m1-codecs-checksums / wal_checksum_24_big_endian | 1.111 / 1.112 | 1.114 / 1.113 | -0.168 / 0.073 | 0.339 / 0.093 | — | False |
| m1-codecs-checksums / wal_checksum_40_little_endian | 1.016 / 1.011 | 1.008 / 1.018 | -0.375 / 0.753 | -0.741 / 0.759 | — | False |
| m1-codecs-checksums / wal_checksum_40_big_endian | 0.990 / 1.003 | 0.994 / 1.006 | 0.061 / 0.382 | 0.416 / 0.350 | — | False |
| m1-codecs-checksums / wal_checksum_512_little_endian | 1.043 / 1.048 | 1.034 / 1.044 | 0.107 / 0.309 | -0.836 / -0.343 | — | False |
| m1-codecs-checksums / wal_checksum_512_big_endian | 0.767 / 0.767 | 0.762 / 0.770 | -0.002 / 0.649 | -0.550 / 0.290 | — | False |
| m1-codecs-checksums / wal_checksum_4096_little_endian | 1.013 / 1.014 | 1.009 / 1.001 | 0.130 / -0.326 | -0.479 / -1.315 | — | False |
| m1-codecs-checksums / wal_checksum_4096_big_endian | 0.741 / 0.746 | 0.742 / 0.748 | -0.116 / 0.640 | 0.153 / 0.270 | — | False |
| m1-codecs-checksums / wal_checksum_65536_little_endian | 1.014 / 1.008 | 1.031 / 1.006 | 2.183 / -0.118 | 1.685 / -0.151 | — | False |
| m1-codecs-checksums / wal_checksum_65536_big_endian | 0.740 / 0.737 | 0.736 / 0.733 | -0.314 / -0.088 | -0.629 / -0.474 | — | False |
| m2-vfs / warm_pread_4096 | 1.061 / 1.030 | 1.022 / 1.009 | -2.997 / -7.177 | -3.642 / -2.051 | — | False |
| m2-vfs / warm_pwrite_4096 | 1.027 / 1.054 | 1.018 / 1.015 | 3.222 / -2.292 | -0.921 / -3.646 | — | False |
| m2-vfs / file_length | 1.039 / 1.062 | 1.061 / 1.055 | -0.243 / -2.756 | 2.148 / -0.649 | — | False |
| m2-vfs / shared_lock_unlock | 1.099 / 1.104 | 1.095 / 1.098 | 1.013 / -9.364 | -0.367 / -0.459 | — | False |
| m2-vfs / already_held_shared_lock | 1.998 / 2.001 | 1.998 / 2.000 | 0.001 / -2.180 | -0.013 / -0.054 | — | False |
| m2-vfs / shared_owner_churn | 56.272 / 59.689 | 56.243 / 52.277 | -0.145 / -8.290 | -0.052 / -12.418 | — | False |
| m2-vfs / canonical_path_has_moved | 1.004 / 1.005 | 1.014 / 1.024 | 0.269 / -2.390 | 1.001 / 1.897 | — | False |
| m2-vfs / database_already_held_shared_lock | 1.994 / 2.007 | 2.007 / 2.002 | 0.367 / -2.424 | 0.650 / -0.245 | — | False |
| m2-vfs / database_shared_owner_churn | 1.737 / 1.762 | 1.797 / 1.613 | 1.056 / -2.163 | 3.450 / -8.472 | — | False |
| m2-vfs / database_shared_lock_unlock | 1.085 / 1.110 | 1.088 / 1.085 | -0.489 / -4.541 | 0.294 / -2.246 | — | False |
| m3-pager-basic / page1_transaction_commits / NORMAL | 1.306 / 1.296 | 1.232 / 1.239 | -17.561 / -8.431 | -5.689 / -4.426 | — | False |
| m3-pager-basic / page1_transaction_commits / NORMAL / checkpoint inclusive | 1.273 / 1.263 | 1.214 / 1.228 | -7.711 / -7.777 | -4.594 / -2.752 | — | False |
| m3-pager-basic / page1_transaction_commits / FULL | 1.287 / 1.125 | 1.275 / 1.179 | 4.980 / -22.872 | -0.957 / 4.813 | — | False |
| m3-pager-basic / page1_transaction_commits / FULL / checkpoint inclusive | 1.208 / 1.246 | 1.407 / 1.201 | 6.264 / -5.930 | 16.493 / -3.599 | — | False |
| m3-pager-basic / resident_page_pin_read_unpin | 1.835 / 1.848 | 1.842 / 1.807 | 0.496 / -12.632 | 0.346 / -2.210 | — | False |
| m3-savepoints / unchanged_savepoint_rollback / NORMAL | 0.248 / 0.252 | 0.236 / 0.233 | -3.963 / -3.074 | -4.793 / -7.314 | — | False |
| m3-pager / hot_16_pages / native-default | 1.875 / 1.865 | 1.897 / 1.865 | 1.314 / -4.303 | 1.217 / 0.015 | — | False |
| m3-pager / cyclic_64_pages_cache_8 / native-default | 1.105 / 1.112 | 1.095 / 1.132 | 1.790 / -2.540 | -0.915 / 1.820 | — | False |
| m3-pager / hot_16_pages_copy_range / native-default | 1.027 / 1.094 | 1.072 / 0.963 | 2.279 / -10.621 | 4.416 / -11.952 | — | False |
| m3-pager / cyclic_64_pages_cache_8_copy_range / native-default | 1.085 / 1.120 | 1.089 / 1.104 | 0.469 / -0.681 | 0.364 / -1.408 | — | False |
| m3-pager / batch_16_pages / NORMAL / native-default | 0.957 / 0.981 | 0.940 / 0.949 | -8.840 / -2.253 | -1.799 / -3.324 | — | False |
| m3-pager / growing_wal_300_commits / NORMAL / native-default | 1.482 / 1.421 | 1.366 / 1.336 | -15.205 / -3.779 | -7.847 / -5.926 | — | False |
| m3-pager / growing_wal_3000_commits / NORMAL / native-default | 1.365 / 1.379 | 1.296 / 1.300 | -4.866 / -5.133 | -5.091 / -5.676 | — | False |
| m3-pager / batch_16_pages / FULL / native-default | 1.045 / 1.006 | 0.997 / 0.995 | -0.282 / -1.575 | -4.545 / -1.085 | — | False |
| m3-pager / growing_wal_300_commits / FULL / native-default | 1.399 / 1.430 | 1.489 / 1.274 | 6.778 / -5.150 | 6.472 / -10.910 | — | False |
| m3-pager / growing_wal_3000_commits / FULL / native-default | 1.341 / 1.321 | 1.085 / 0.817 | -8.639 / -2.304 | -19.080 / -38.117 | — | False |
| m3-pager / batch_16_pages / FULL / conservative-psow-0 | 1.001 / 0.989 | 0.963 / 0.991 | -6.434 / -0.248 | -3.828 / 0.259 | — | False |
| m3-pager / growing_wal_300_commits / FULL / conservative-psow-0 | 1.104 / 1.096 | 1.054 / 1.103 | -8.842 / 2.724 | -4.588 / 0.590 | — | False |
| m3-pager / growing_wal_3000_commits / FULL / conservative-psow-0 | 1.073 / 1.122 | 1.055 / 1.067 | -4.314 / -6.148 | -1.722 / -4.974 | — | False |
| m4-btree / insert_3000_single_transaction / NORMAL | 1.035 / 1.012 | 1.048 / 0.958 | -37.513 / -12.274 | 1.271 / -5.365 | — | False |
| m4-btree / insert_3000_single_transaction / FULL | 0.968 / 0.884 | 0.992 / 0.984 | -13.517 / -3.138 | 2.526 / 11.342 | — | False |
| m4-btree / rowid_random_seek_copy_payload | 1.386 / 1.348 | 1.450 / 1.253 | -3.002 / -3.560 | 4.666 / -7.044 | — | False |
| m4-btree / cursor_scan_copy_payload | 1.668 / 1.793 | 1.492 / 1.575 | -1.937 / -15.647 | -10.524 / -12.193 | — | False |
| m4-btree / rowid_random_seek_owned_native_control | 0.994 / 0.960 | 0.972 / 1.005 | -4.579 / -0.445 | -2.196 / 4.615 | 1 | False |
| m4-btree / cursor_scan_owned_native_control | 0.561 / 0.578 | 0.522 / 0.528 | -1.742 / -1.474 | -7.016 / -8.744 | — | False |
| m4-indexes / integer_index_random_prefix_seek_copy_record | 1.416 / 1.416 | 1.436 / 1.446 | -3.063 / -2.208 | 1.468 / 2.132 | — | False |
| m4-indexes-owned / integer_index_owned_native_control | 1.164 / 1.156 | 1.142 / 1.140 | -2.862 / -3.499 | -1.903 / -1.348 | — | False |
| m5-prepare / aliased_expression / held_read / string | 1.129 / 1.104 | 1.116 / 1.109 | 0.060 / -0.844 | -1.080 / 0.469 | — | False |
| m5-prepare / aliased_expression / held_read / preencoded_utf8 | 1.138 / 1.121 | 1.148 / 1.146 | 1.159 / 2.791 | 0.891 / 2.253 | — | False |
| m5-prepare / aliased_expression / autocommit / string | 1.101 / 1.073 | 1.110 / 1.097 | 0.582 / 2.983 | 0.801 / 2.224 | — | False |
| m5-prepare / aliased_expression / autocommit / preencoded_utf8 | 1.150 / 1.100 | 1.144 / 1.139 | 1.861 / 2.318 | -0.544 / 3.557 | — | False |
| m5-prepare / unaliased_expression / held_read / string | 1.083 / 1.051 | 1.017 / 1.066 | 0.715 / 1.141 | -6.056 / 1.371 | — | False |
| m5-prepare / unaliased_expression / held_read / preencoded_utf8 | 1.108 / 1.097 | 1.127 / 1.117 | 6.461 / 3.569 | 1.676 / 1.772 | — | False |
| m5-prepare / unaliased_expression / autocommit / string | 1.082 / 1.068 | 1.037 / 1.068 | 0.376 / 2.742 | -4.094 / -0.034 | — | False |
| m5-prepare / unaliased_expression / autocommit / preencoded_utf8 | 1.100 / 1.100 | 1.080 / 1.108 | 1.186 / 2.109 | -1.841 / 0.677 | — | False |
| m5-prepare / table_point_query / held_read / string | 1.655 / 1.564 | 1.640 / 1.610 | 1.484 / 3.786 | -0.931 / 2.929 | — | False |
| m5-prepare / table_point_query / held_read / preencoded_utf8 | 1.761 / 1.627 | 1.774 / 1.667 | 1.862 / 1.684 | 0.702 / 2.497 | — | False |
| m5-prepare / table_point_query / autocommit / string | 1.662 / 1.566 | 1.721 / 1.635 | 4.535 / 2.060 | 3.528 / 4.406 | — | False |
| m5-prepare / table_point_query / autocommit / preencoded_utf8 | 1.736 / 1.632 | 1.663 / 1.675 | -3.360 / 4.532 | -4.180 / 2.599 | — | False |
| m5-prepare / wide_projection_16 / held_read / string | 1.358 / 1.287 | 1.359 / 1.329 | 0.608 / 2.071 | 0.093 / 3.247 | — | False |
| m5-prepare / wide_projection_16 / held_read / preencoded_utf8 | 1.358 / 1.342 | 1.382 / 1.312 | 1.748 / -0.730 | 1.805 / -2.226 | — | False |
| m5-prepare / wide_projection_16 / autocommit / string | 1.250 / 1.257 | 1.361 / 1.289 | -4.716 / 5.082 | 8.828 / 2.574 | — | False |
| m5-prepare / wide_projection_16 / autocommit / preencoded_utf8 | 1.408 / 1.317 | 1.362 / 1.303 | -14.670 / 3.056 | -3.271 / -1.082 | — | False |
| m5-prepare / named_projection_16 / held_read / string | 1.289 / 1.217 | 1.324 / 1.281 | -2.718 / 5.892 | 2.739 / 5.308 | — | False |
| m5-prepare / named_projection_16 / held_read / preencoded_utf8 | 1.288 / 1.226 | 1.331 / 1.278 | -1.240 / 5.773 | 3.274 / 4.203 | — | False |
| m5-prepare / named_projection_16 / autocommit / string | 1.301 / 1.236 | 1.305 / 1.262 | -4.394 / 2.326 | 0.296 / 2.115 | — | False |
| m5-prepare / named_projection_16 / autocommit / preencoded_utf8 | 1.299 / 1.246 | 1.284 / 1.270 | -4.698 / 1.490 | -1.153 / 1.938 | — | False |
| m5-prepare / named_projection_64 / held_read / string | 0.637 / 0.571 | 0.597 / 0.601 | -7.699 / 2.212 | -6.234 / 5.128 | — | False |
| m5-prepare / named_projection_64 / held_read / preencoded_utf8 | 0.593 / 0.572 | 0.597 / 0.604 | -5.831 / 3.645 | 0.664 / 5.653 | — | False |
| m5-prepare / named_projection_64 / autocommit / string | 0.617 / 0.564 | 0.602 / 0.606 | -17.090 / 4.101 | -2.362 / 7.370 | — | False |
| m5-prepare / named_projection_64 / autocommit / preencoded_utf8 | 0.627 / 0.571 | 0.600 / 0.605 | -8.058 / 2.743 | -4.206 / 6.042 | — | False |
| m5-prepare / table_query_24_indexes / held_read / string | 1.354 / 1.256 | 1.298 / 1.325 | -3.896 / 2.238 | -4.169 / 5.496 | — | False |
| m5-prepare / table_query_24_indexes / held_read / preencoded_utf8 | 1.381 / 1.234 | 1.306 / 1.304 | -15.890 / 1.251 | -5.404 / 5.622 | — | False |
| m5-prepare / table_query_24_indexes / autocommit / string | 1.371 / 1.259 | 1.311 / 1.350 | -6.081 / -1.227 | -4.377 / 7.295 | — | False |
| m5-prepare / table_query_24_indexes / autocommit / preencoded_utf8 | 1.332 / 1.249 | 1.262 / 1.301 | -7.355 / -0.719 | -5.266 / 4.203 | — | False |
| m5-prepare / first_statement_long_tail / held_read / string | 1.364 / 1.395 | 1.396 / 1.379 | -5.305 / 1.432 | 2.378 / -1.125 | — | False |
| m5-prepare / first_statement_long_tail / held_read / preencoded_utf8 | 1.141 / 1.157 | 1.151 / 1.156 | -5.354 / 1.370 | 0.918 / -0.096 | — | False |
| m5-prepare / first_statement_long_tail / autocommit / string | 1.390 / 1.387 | 1.420 / 1.403 | -5.350 / -0.082 | 2.135 / 1.159 | — | False |
| m5-prepare / first_statement_long_tail / autocommit / preencoded_utf8 | 1.180 / 1.165 | 1.175 / 1.158 | -8.308 / -3.092 | -0.479 / -0.574 | — | False |
| m5-prepare / first_statement_late_unicode_tail / held_read / string | 1.461 / 1.426 | 1.440 / 1.394 | -8.920 / -0.824 | -1.446 / -2.231 | — | False |
| m5-prepare / first_statement_late_unicode_tail / held_read / preencoded_utf8 | 1.185 / 1.162 | 1.159 / 1.172 | -6.725 / 1.394 | -2.179 / 0.829 | — | False |
| m5-prepare / first_statement_late_unicode_tail / autocommit / string | 1.434 / 1.433 | 1.399 / 1.413 | -8.277 / -0.433 | -2.421 / -1.366 | — | False |
| m5-prepare / first_statement_late_unicode_tail / autocommit / preencoded_utf8 | 1.175 / 1.152 | 1.152 / 1.182 | -5.975 / 1.421 | -2.019 / 2.591 | — | False |
| m5-prepare / first_statement_long_tail_read_sql / held_read / string / full SQL materialized | 1.390 / 1.404 | 1.395 / 1.429 | -5.536 / 0.966 | 0.378 / 1.776 | — | False |
| m5-prepare / first_statement_long_tail_read_sql / held_read / preencoded_utf8 / full SQL materialized | 1.172 / 1.162 | 1.190 / 1.197 | -3.853 / 5.118 | 1.457 / 2.985 | — | False |
| m5-prepare / first_statement_long_tail_read_sql / autocommit / string / full SQL materialized | 1.428 / 1.408 | 1.385 / 1.399 | -4.663 / -1.349 | -3.021 / -0.635 | — | False |
| m5-prepare / first_statement_long_tail_read_sql / autocommit / preencoded_utf8 / full SQL materialized | 1.147 / 1.132 | 1.184 / 1.190 | -5.174 / 4.549 | 3.195 / 5.185 | — | False |
| m5-prepare / first_statement_quoted_semicolon_tail / held_read / string | 1.683 / 1.689 | 1.691 / 1.696 | -5.076 / 1.426 | 0.530 / 0.383 | — | False |
| m5-prepare / first_statement_quoted_semicolon_tail / held_read / preencoded_utf8 | 1.387 / 1.377 | 1.345 / 1.368 | -6.943 / 1.366 | -3.072 / -0.628 | — | False |
| m5-prepare / first_statement_quoted_semicolon_tail / autocommit / string | 1.723 / 1.687 | 1.711 / 1.742 | -6.304 / 2.532 | -0.717 / 3.260 | — | False |
| m5-prepare / first_statement_quoted_semicolon_tail / autocommit / preencoded_utf8 | 1.395 / 1.348 | 1.403 / 1.380 | -7.298 / 0.779 | 0.584 / 2.351 | — | False |
| m6-execution / prepared_expression_held_read | 1.215 / 1.292 | 1.229 / 1.226 | -1.131 / 1.659 | 1.210 / -5.071 | — | False |
| m6-execution / prepared_expression_autocommit | 1.173 / 1.287 | 1.220 / 1.254 | -0.547 / -4.141 | 4.020 / -2.506 | — | False |
| m6-execution / prepared_primary_key_lookup | 1.177 / 1.170 | 1.142 / 1.193 | -1.039 / 0.903 | -2.968 / 1.928 | — | False |
| m6-execution / prepared_narrow_scan_ordered | 1.108 / 1.060 | 1.102 / 1.071 | -0.806 / -0.099 | -0.525 / 0.992 | — | False |
| m6-execution / prepared_narrow_scan_unordered | 1.128 / 1.052 | 1.106 / 1.022 | -6.168 / -0.214 | -1.946 / -2.882 | — | False |
| m6-execution / prepared_wide_projection_scan_unordered | 0.604 / 0.617 | 0.625 / 0.592 | 0.707 / 1.810 | 3.484 / -4.162 | — | False |
| m6-execution / sparse_parameter_name_and_index | 0.374 / 0.398 | 0.342 / 0.328 | -0.077 / -0.002 | -8.635 / -17.614 | — | False |
| m7-dml / strict_checked_generated_unique_insert / NORMAL | 1.214 / 1.198 | 1.230 / 1.196 | -1.576 / 0.552 | 1.266 / -0.173 | — | False |
| m7-dml / after_insert_trigger_audit / NORMAL | 1.242 / 1.255 | 1.269 / 1.388 | -0.560 / 6.261 | 2.101 / 10.615 | — | False |
| m7-dml / indexed_update_same_rowid / NORMAL | 1.103 / 1.107 | 1.090 / 1.075 | -1.153 / -2.618 | -1.153 / -2.966 | — | False |
| m7-dml / indexed_update_changed_rowid / NORMAL | 1.249 / 1.245 | 1.197 / 1.223 | -1.750 / -1.621 | -4.182 / -1.752 | — | False |
| m7-dml / foreign_key_parent_lookup_insert / NORMAL | 1.096 / 1.096 | 1.090 / 1.090 | 0.315 / -1.806 | -0.545 / -0.522 | — | False |
| m7-dml / indexed_update_interior_pages / NORMAL | 1.031 / 1.032 | 0.997 / 1.007 | -2.237 / -2.843 | -3.271 / -2.451 | — | False |
| m7-dml / indexed_update_moving_rowids / NORMAL | 1.198 / 1.201 | 1.218 / 1.202 | 0.808 / 0.103 | 1.698 / 0.089 | — | False |
| m7-dml / indexed_update_all_values_changed / NORMAL | 1.197 / 1.167 | 1.162 / 1.151 | -3.666 / 0.249 | -2.934 / -1.365 | — | False |
| m7-dml / indexed_update_interior_all_values_changed / NORMAL | 1.303 / 1.274 | 1.274 / 1.237 | -2.121 / -3.102 | -2.226 / -2.946 | — | False |
| m7-dml / update_with_unaffected_index / NORMAL | 1.339 / 1.344 | 1.342 / 1.337 | 0.000 / 1.323 | 0.176 / -0.574 | — | False |
| m7-dml-long / indexed_update_same_rowid / NORMAL | 1.133 / 1.118 | 1.137 / 1.151 | -3.662 / 0.704 | 0.391 / 2.930 | — | False |
| m7-dml-long / indexed_update_changed_rowid / NORMAL | 1.257 / 1.234 | 1.230 / 1.213 | -1.347 / 0.007 | -2.145 / -1.747 | — | False |
| m7-dml-long / indexed_update_interior_pages / NORMAL | 1.135 / 1.110 | 1.126 / 1.113 | -4.444 / -0.517 | -0.827 / 0.269 | — | False |
| m7-dml-long / indexed_update_moving_rowids / NORMAL | 1.080 / 1.075 | 1.065 / 1.063 | -1.267 / -1.147 | -1.413 / -1.195 | — | False |
| m7-dml-long / indexed_update_all_values_changed / NORMAL | 1.131 / 1.136 | 1.141 / 1.155 | -0.110 / 0.670 | 0.969 / 1.614 | — | False |
| m7-dml-long / indexed_update_interior_all_values_changed / NORMAL | 1.177 / 1.160 | 1.156 / 1.155 | -3.189 / -0.345 | -1.735 / -0.437 | — | False |
| m7-dml-long / update_with_unaffected_index / NORMAL | 1.308 / 1.295 | 1.299 / 1.311 | -0.404 / 0.801 | -0.718 / 1.219 | — | False |
| m7-maintenance / blob_write_32_bytes_in_64k / NORMAL | 0.355 / 0.388 | 0.379 / 0.099 | 3.435 / -1.622 | 6.869 / -74.392 | — | False |
| m7-maintenance / add_nullable_column_128_rows / NORMAL | 1.039 / 1.122 | 1.068 / 1.160 | 2.219 / -0.204 | 2.773 / 3.386 | — | False |
| m7-maintenance / add_nullable_column_1000_rows / NORMAL | 0.909 / 0.994 | 0.872 / 0.929 | 5.669 / -7.983 | -4.035 / -6.528 | — | False |
| m7-maintenance / create_index_with_two_existing_indexes / NORMAL | 1.167 / 1.161 | 1.173 / 1.141 | -5.556 / -2.851 | 0.511 / -1.721 | — | False |
| m7-maintenance / create_index_shuffled_keys / NORMAL | 1.103 / 1.169 | 1.101 / 1.147 | -8.388 / -0.211 | -0.222 / -1.900 | — | False |
| sql / prepare_finalize / NORMAL | 1.196 / 1.171 | 1.174 / 1.219 | 4.284 / -3.307 | -1.822 / 4.051 | 1.2 | False |
| sql / prepared_primary_key_lookup / NORMAL | 1.140 / 1.137 | 1.140 / 1.159 | 1.343 / 1.459 | 0.006 / 1.910 | — | False |
| sql / batched_insert / NORMAL | 1.253 / 1.228 | 1.304 / 1.241 | -3.878 / -3.775 | 4.083 / 1.013 | — | False |
| sql / batched_insert / FULL | 1.228 / 1.207 | 1.209 / 1.238 | -11.448 / -2.695 | -1.514 / 2.559 | — | False |
| sql / single_insert_commits / NORMAL | 1.272 / 1.316 | 1.267 / 1.266 | -10.557 / -5.118 | -0.378 / -3.790 | — | False |
| sql / single_insert_commits / FULL | 1.250 / 1.167 | 1.287 / 1.198 | -7.926 / -4.278 | 2.927 / 2.646 | — | False |
| queries / scan / prepare | 1.665 / 1.730 | 1.711 / 1.707 | -0.310 / -3.620 | 2.737 / -1.286 | — | False |
| queries / scan / execute | 0.818 / 0.829 | 0.796 / 0.728 | 1.099 / -5.185 | -2.716 / -12.116 | — | False |
| queries / aggregate / prepare | 2.653 / 2.771 | 2.587 / 2.750 | -0.389 / -0.832 | -2.500 / -0.731 | — | False |
| queries / aggregate / execute | 1.520 / 1.616 | 1.528 / 1.615 | -0.109 / -2.496 | 0.531 / -0.067 | — | False |
| queries / sort_top100 / prepare | 1.829 / 1.874 | 1.839 / 1.850 | -0.345 / 0.256 | 0.544 / -1.294 | — | False |
| queries / sort_top100 / execute | 1.963 / 1.975 | 1.986 / 2.128 | -1.138 / 10.373 | 1.154 / 7.769 | 2 | False |
| queries / join / prepare | 4.483 / 4.672 | 4.583 / 5.102 | -0.266 / 6.343 | 2.230 / 9.196 | 5 | False |
| queries / join / execute | 2.286 / 2.262 | 2.272 / 2.448 | -0.606 / 8.043 | -0.606 / 8.224 | — | False |
| queries / left_join / prepare | 3.640 / 3.468 | 3.557 / 3.648 | -1.183 / -0.362 | -2.292 / 5.193 | — | False |
| queries / left_join / execute | 2.331 / 2.316 | 2.327 / 2.325 | 1.051 / 0.000 | -0.172 / 0.407 | — | False |
| queries / full_join / prepare | 2.885 / 2.838 | 2.741 / 3.067 | -6.573 / 13.559 | -5.006 / 8.074 | — | False |
| queries / full_join / execute | 1.545 / 1.468 | 1.485 / 1.471 | -3.067 / 0.374 | -3.900 / 0.175 | — | False |
| queries / distinct_collation / prepare | 1.936 / 1.920 | 1.951 / 1.999 | -0.694 / 2.287 | 0.769 / 4.159 | — | False |
| queries / distinct_collation / execute | 0.992 / 0.988 | 0.957 / 0.981 | -3.021 / 0.223 | -3.450 / -0.731 | — | False |
| queries / covering_range / prepare | 2.149 / 2.301 | 2.098 / 2.093 | 0.960 / -12.765 | -2.387 / -9.047 | — | False |
| queries / covering_range / execute | 1.885 / 1.909 | 1.981 / 1.874 | 3.716 / -5.397 | 5.054 / -1.827 | — | False |
| queries / expression_index / prepare | 2.138 / 2.013 | 2.206 / 2.218 | -0.742 / -0.531 | 3.152 / 10.178 | — | False |
| queries / expression_index / execute | 1.828 / 1.730 | 1.928 / 1.901 | 1.792 / 1.814 | 5.477 / 9.858 | — | True |
| queries / partial_index / prepare | 2.310 / 2.418 | 2.487 / 2.418 | 1.393 / 3.678 | 7.669 / -0.008 | — | False |
| queries / partial_index / execute | 1.907 / 2.030 | 2.082 / 2.092 | 0.040 / 1.253 | 9.181 / 3.027 | — | False |
| queries / or_in / prepare | 1.981 / 2.007 | 1.951 / 2.043 | 1.475 / -5.040 | -1.535 / 1.756 | — | False |
| queries / or_in / execute | 2.050 / 2.069 | 2.035 / 2.025 | -0.850 / -12.772 | -0.754 / -2.128 | — | False |
| queries / correlated_subquery / prepare | 3.033 / 3.063 | 2.908 / 3.399 | -1.372 / 2.000 | -4.133 / 10.985 | — | False |
| queries / correlated_subquery / execute | 1.972 / 1.970 | 1.995 / 1.964 | 0.000 / -3.804 | 1.164 / -0.331 | — | False |
| queries / derived_table / prepare | 2.893 / 3.056 | 2.834 / 2.877 | -3.110 / -14.843 | -2.040 / -5.848 | — | False |
| queries / derived_table / execute | 2.193 / 2.124 | 2.229 / 2.209 | -0.863 / -0.094 | 1.604 / 4.025 | — | False |
| queries / union_all / prepare | 2.986 / 2.998 | 2.919 / 2.986 | 1.035 / -11.825 | -2.235 / -0.419 | — | False |
| queries / union_all / execute | 2.827 / 2.837 | 2.722 / 2.749 | 2.154 / -1.215 | -3.711 / -3.124 | — | False |
| queries / intersect / prepare | 2.659 / 2.843 | 2.573 / 2.611 | -1.802 / -10.570 | -3.261 / -8.154 | — | False |
| queries / intersect / execute | 0.472 / 0.477 | 0.487 / 0.475 | 2.075 / -2.128 | 3.084 / -0.541 | — | False |
| queries / cte_materialized / prepare | 2.468 / 2.539 | 2.515 / 2.629 | -1.420 / -0.589 | 1.907 / 3.532 | — | False |
| queries / cte_materialized / execute | 1.584 / 1.580 | 1.683 / 1.725 | 0.365 / -1.866 | 6.264 / 9.184 | 1.6 | True |
| queries / recursive_cte / prepare | 2.862 / 3.102 | 2.935 / 3.137 | 4.092 / 1.647 | 2.540 / 1.130 | — | False |
| queries / recursive_cte / execute | 1.312 / 1.317 | 1.362 / 1.359 | 3.686 / -1.299 | 3.831 / 3.220 | — | False |
| queries / window_rank / prepare | 1.296 / 1.339 | 1.371 / 1.309 | 22.025 / -2.251 | 5.814 / -2.284 | — | False |
| queries / window_rank / execute | 1.404 / 1.388 | 1.356 / 1.366 | -3.051 / -6.113 | -3.429 / -1.612 | — | False |
| queries / window_frame / prepare | 1.464 / 1.468 | 1.484 / 1.461 | 1.543 / -1.805 | 1.351 / -0.487 | — | False |
| queries / window_frame / execute | 1.065 / 1.069 | 1.123 / 1.055 | 8.282 / -5.138 | 5.412 / -1.281 | — | False |
| builtins / core_text / prepare | 2.122 / 2.210 | 2.157 / 2.297 | 2.257 / 1.773 | 1.673 / 3.958 | — | False |
| builtins / core_text / execute | 1.084 / 1.054 | 1.032 / 1.037 | -1.776 / 1.036 | -4.740 / -1.635 | — | False |
| builtins / core_numeric / prepare | 2.229 / 2.246 | 2.211 / 2.191 | 2.894 / -0.233 | -0.816 / -2.428 | — | False |
| builtins / core_numeric / execute | 0.985 / 1.033 | 1.011 / 0.992 | 5.533 / 0.180 | 2.632 / -3.943 | — | False |
| builtins / concat / prepare | 1.911 / 1.931 | 1.900 / 1.884 | 0.423 / 1.708 | -0.596 / -2.423 | — | False |
| builtins / concat / execute | 1.081 / 1.074 | 1.030 / 1.039 | -0.522 / 0.204 | -4.690 / -3.187 | — | False |
| builtins / unicode / prepare | 2.390 / 2.385 | 2.315 / 2.280 | -0.194 / 0.716 | -3.124 / -4.383 | — | False |
| builtins / unicode / execute | 1.465 / 1.460 | 1.397 / 1.398 | -1.189 / 2.594 | -4.667 / -4.288 | — | False |
| builtins / format_integer / prepare | 2.024 / 2.067 | 2.021 / 1.982 | 0.206 / -4.081 | -0.150 / -4.138 | — | False |
| builtins / format_integer / execute | 1.617 / 1.657 | 1.553 / 1.608 | -1.109 / -0.793 | -3.966 / -2.952 | — | False |
| builtins / format_real / prepare | 1.753 / 1.844 | 1.765 / 1.830 | -0.758 / -1.550 | 0.672 / -0.806 | — | False |
| builtins / format_real / execute | 1.929 / 1.973 | 1.957 / 2.026 | -0.160 / 1.858 | 1.472 / 2.712 | 2 | False |
| builtins / date_parse / prepare | 1.744 / 1.815 | 1.798 / 1.797 | 0.374 / -1.645 | 3.060 / -0.992 | — | False |
| builtins / date_parse / execute | 1.570 / 1.615 | 1.565 / 1.678 | 0.681 / 7.448 | -0.357 / 3.886 | — | False |
| builtins / date_format / prepare | 1.627 / 1.729 | 1.690 / 1.870 | 2.371 / 11.296 | 3.873 / 8.186 | — | False |
| builtins / date_format / execute | 1.079 / 1.115 | 1.082 / 1.105 | 0.278 / -0.339 | 0.221 / -0.891 | — | False |
| builtins / date_diff / prepare | 1.835 / 1.896 | 1.826 / 1.821 | 1.762 / -2.325 | -0.453 / -3.938 | — | False |
| builtins / date_diff / execute | 1.235 / 1.233 | 1.213 / 1.205 | -1.595 / 3.721 | -1.786 / -2.255 | — | False |
| builtins / json_text_extract / prepare | 1.882 / 1.911 | 1.824 / 1.870 | -0.680 / -1.497 | -3.074 / -2.196 | — | False |
| builtins / json_text_extract / execute | 1.710 / 1.670 | 1.671 / 1.745 | -0.433 / 4.031 | -2.257 / 4.511 | — | False |
| builtins / jsonb_extract / prepare | 1.884 / 2.042 | 1.951 / 1.937 | 1.354 / -5.215 | 3.572 / -5.128 | — | False |
| builtins / jsonb_extract / execute | 1.478 / 1.441 | 1.475 / 1.510 | 1.590 / 1.381 | -0.173 / 4.760 | — | False |
| builtins / json_operators / prepare | 1.674 / 1.784 | 1.653 / 1.656 | 2.024 / -4.181 | -1.267 / -7.171 | — | False |
| builtins / json_operators / execute | 1.717 / 1.744 | 1.773 / 1.822 | 2.238 / 4.074 | 3.247 / 4.462 | — | False |
| builtins / json_construct / prepare | 1.874 / 1.934 | 1.872 / 1.880 | -0.146 / -1.550 | -0.107 / -2.831 | — | False |
| builtins / json_construct / execute | 1.717 / 1.697 | 1.797 / 1.732 | 5.827 / 1.938 | 4.653 / 2.072 | — | False |
| builtins / jsonb_construct / prepare | 1.884 / 1.957 | 1.875 / 1.881 | 1.775 / -3.366 | -0.431 / -3.871 | — | False |
| builtins / jsonb_construct / execute | 1.308 / 1.301 | 1.208 / 1.219 | -5.764 / -6.415 | -7.609 / -6.262 | — | False |
| builtins / json_validate / prepare | 2.086 / 2.191 | 2.144 / 2.142 | 1.035 / -1.278 | 2.793 / -2.219 | — | False |
| builtins / json_validate / execute | 1.544 / 1.590 | 1.555 / 1.586 | 1.702 / 0.846 | 0.728 / -0.289 | — | False |
| builtins / json5 / prepare | 1.832 / 1.878 | 1.839 / 1.787 | 1.446 / -4.895 | 0.382 / -4.854 | — | False |
| builtins / json5 / execute | 1.198 / 1.258 | 1.202 / 1.248 | -0.762 / 1.802 | 0.356 / -0.827 | — | False |
| builtins / json_mutate / prepare | 2.106 / 2.106 | 2.038 / 2.102 | 3.160 / -1.660 | -3.240 / -0.193 | — | False |
| builtins / json_mutate / execute | 1.887 / 1.869 | 1.892 / 1.935 | 0.400 / 2.468 | 0.282 / 3.535 | — | False |
| builtins / jsonb_mutate / prepare | 2.066 / 2.084 | 2.010 / 2.051 | 1.296 / -3.228 | -2.747 / -1.583 | — | False |
| builtins / jsonb_mutate / execute | 1.768 / 1.800 | 1.795 / 1.787 | 1.071 / 0.542 | 1.560 / -0.743 | — | False |
| builtins / json_patch / prepare | 1.977 / 2.051 | 1.956 / 1.965 | -0.347 / -0.581 | -1.092 / -4.206 | — | False |
| builtins / json_patch / execute | 1.928 / 1.914 | 1.895 / 1.957 | 2.821 / 2.560 | -1.730 / 2.220 | — | False |
| builtins / json_insert_array / prepare | 2.008 / 2.041 | 2.015 / 1.979 | -0.456 / -5.092 | 0.383 / -3.015 | — | False |
| builtins / json_insert_array / execute | 1.782 / 1.815 | 1.833 / 1.817 | 1.479 / 1.487 | 2.874 / 0.116 | — | False |
| builtins / json_pretty / prepare | 2.717 / 2.858 | 2.825 / 2.876 | 0.485 / 3.680 | 3.940 / 0.630 | — | False |
| builtins / json_pretty / execute | 1.984 / 1.997 | 1.983 / 1.998 | -0.609 / 1.153 | -0.014 / 0.054 | — | False |
| builtins / json_aggregate / prepare | 2.429 / 2.206 | 2.445 / 2.511 | 0.217 / -0.164 | 0.646 / 13.834 | — | False |
| builtins / json_aggregate / execute | 1.492 / 1.477 | 1.475 / 1.495 | 0.516 / 0.320 | -1.130 / 1.225 | — | False |
| builtins / jsonb_aggregate / prepare | 2.407 / 2.409 | 2.402 / 2.533 | 1.056 / 2.665 | -0.200 / 5.174 | — | False |
| builtins / jsonb_aggregate / execute | 1.585 / 1.600 | 1.576 / 1.580 | -0.137 / -0.017 | -0.537 / -1.237 | — | False |
| builtins / json_window / prepare | 1.489 / 1.525 | 1.519 / 1.508 | -1.833 / -4.344 | 2.053 / -1.098 | — | False |
| builtins / json_window / execute | 1.268 / 1.226 | 1.268 / 1.268 | -1.381 / 1.876 | -0.034 / 3.439 | — | False |
| builtins / json_each / prepare | 5.666 / 5.841 | 5.471 / 5.523 | -3.182 / 0.288 | -3.441 / -5.457 | — | False |
| builtins / json_each / execute | 2.440 / 2.539 | 2.422 / 2.372 | 0.787 / 2.151 | -0.737 / -6.550 | — | False |
| builtins / json_tree / prepare | 5.793 / 5.634 | 5.702 / 5.560 | -1.467 / 1.178 | -1.561 / -1.324 | — | False |
| builtins / json_tree / execute | 1.571 / 1.569 | 1.505 / 1.504 | -0.024 / 0.714 | -4.169 / -4.155 | — | False |
| builtins / jsonb_each / prepare | 3.926 / 3.973 | 3.645 / 3.962 | 3.837 / 0.147 | -7.161 / -0.260 | — | False |
| builtins / jsonb_each / execute | 2.389 / 2.400 | 2.400 / 2.297 | -2.326 / 1.190 | 0.465 / -4.279 | — | False |
| builtins / jsonb_tree / prepare | 4.005 / 4.018 | 3.933 / 3.930 | -1.959 / -2.410 | -1.787 / -2.182 | — | False |
| builtins / jsonb_tree / execute | 1.767 / 1.733 | 1.521 / 1.750 | 1.887 / 0.962 | -13.898 / 0.962 | — | False |
| builtins / pragma_tables / prepare | 2.485 / 2.396 | 2.335 / 2.348 | -5.061 / -4.296 | -6.046 / -2.018 | — | False |
| builtins / pragma_tables / execute | 1.400 / 1.456 | 1.376 / 1.394 | -1.714 / -2.747 | -1.714 / -4.279 | — | False |
| builtins / pragma_indexes / prepare | 3.215 / 3.212 | 3.206 / 3.191 | -1.040 / -4.988 | -0.276 / -0.656 | — | False |
| builtins / pragma_indexes / execute | 1.442 / 1.438 | 1.488 / 1.593 | 0.000 / 0.535 | 3.200 / 10.759 | — | False |
| api / scalar_callback | 1.652 / 1.748 | 1.699 / 1.706 | -7.918 / 0.738 | 2.889 / -2.410 | — | False |
| api / aggregate_callback | 2.036 / 1.984 | 2.005 / 2.049 | -0.892 / -0.112 | -1.521 / 3.288 | — | False |
| api / window_callback | 1.207 / 1.193 | 1.194 / 1.176 | 0.834 / -0.704 | -1.047 / -1.391 | — | False |
| api / custom_collation_sort | 2.088 / 2.070 | 2.043 / 2.040 | -3.277 / -0.907 | -2.157 / -1.459 | — | False |
| api / bind_and_columns | 0.986 / 1.032 | 1.007 / 1.037 | 0.308 / -1.912 | 2.150 / 0.491 | — | False |
| api / column_metadata | 0.283 / 0.289 | 0.286 / 0.312 | -3.613 / 5.341 | 1.219 / 8.122 | — | False |
| api / trace_scan | 1.176 / 1.177 | 1.164 / 1.153 | 2.733 / -0.097 | -0.993 / -2.050 | — | False |
| api / progress_scan | 1.066 / 1.060 | 1.058 / 1.051 | 3.999 / 0.343 | -0.814 / -0.810 | — | False |
| api / client_data | 1.272 / 1.250 | 1.194 / 1.293 | -1.732 / -3.859 | -6.110 / 3.443 | — | False |
| api / format_helper | 1.533 / 1.472 | 1.495 / 1.534 | 0.396 / -2.352 | -2.478 / 4.239 | — | False |
| api / custom_collation_distinct | 1.737 / 1.726 | 1.759 / 1.751 | 0.317 / 0.459 | 1.279 / 1.427 | — | False |
| api / scalar_callback_scan | 2.261 / 2.301 | 2.284 / 2.333 | 2.377 / -2.204 | 0.990 / 1.355 | — | False |
| api / multiple_window_callbacks | 1.070 / 1.084 | 1.098 / 1.082 | 2.729 / 2.269 | 2.617 / -0.115 | — | False |
| api / custom_collation_partitions | 1.409 / 1.370 | 1.389 / 1.418 | 0.399 / -0.173 | -1.363 / 3.550 | — | False |
| extensions / rtree / range / memory / one batch transaction | 1.780 / 1.729 | 1.672 / 1.773 | -5.766 / 0.034 | -6.084 / 2.546 | — | False |
| extensions / rtree / point / memory / one batch transaction | 1.911 / 1.942 | 1.893 / 1.877 | 0.972 / 1.766 | -0.942 / -3.343 | — | False |
| extensions / rtree / update / memory / one batch transaction | 0.700 / 0.705 | 0.666 / 0.694 | -5.074 / -1.015 | -4.895 / -1.602 | — | False |
| extensions / rtree / update-changing / memory / one batch transaction | 1.651 / 1.688 | 1.608 / 1.667 | -0.183 / -0.853 | -2.577 / -1.232 | — | False |
| extensions / rtree / insert / memory / one batch transaction | 1.724 / 1.757 | 1.697 / 1.773 | -0.317 / 1.530 | -1.583 / 0.869 | — | False |
| extensions / rtree / delete / memory / one batch transaction | 2.048 / 2.169 | 2.022 / 2.086 | 1.190 / -1.604 | -1.290 / -3.818 | — | False |
| extensions / rtree / wal-update-batch / WAL/NORMAL / one batch transaction | 1.638 / 1.637 | 1.595 / 1.761 | -1.190 / 6.976 | -2.622 / 7.572 | — | False |
| extensions / rtree / wal-update-commits / WAL/NORMAL / one commit per operation | 1.068 / 1.069 | 1.060 / 1.035 | 1.430 / -1.539 | -0.706 / -3.194 | — | False |
| extensions / rtree / wal-update-batch / WAL/FULL / one batch transaction | 1.609 / 1.625 | 1.636 / 1.742 | 1.484 / 6.998 | 1.653 / 7.184 | — | False |
| extensions / rtree / wal-update-commits / WAL/FULL / one commit per operation | 1.091 / 1.080 | 1.081 / 1.090 | -3.703 / 2.913 | -0.936 / 0.894 | — | False |
| extensions / fts4 / term / memory / one batch transaction | 2.033 / 1.992 | 1.942 / 2.003 | -1.030 / 0.026 | -4.488 / 0.543 | — | False |
| extensions / fts4 / phrase / memory / one batch transaction | 1.479 / 1.481 | 1.390 / 1.468 | -1.628 / -0.833 | -6.009 / -0.890 | — | False |
| extensions / fts4 / prefix / memory / one batch transaction | 3.274 / 3.276 | 3.216 / 3.287 | 0.072 / -1.867 | -1.756 / 0.325 | — | False |
| extensions / fts4 / update / memory / one batch transaction | 1.220 / 1.206 | 1.157 / 1.224 | -2.583 / 0.931 | -5.156 / 1.474 | — | False |
| extensions / fts4 / prefix-indexed / memory / one batch transaction | 1.965 / 1.982 | 1.966 / 1.965 | -0.320 / -1.488 | 0.073 / -0.831 | — | False |
| extensions / fts4 / update-changing / memory / one batch transaction | 1.013 / 1.034 | 0.993 / 1.008 | -0.459 / -0.751 | -1.960 / -2.531 | — | False |
| extensions / fts4 / insert / memory / one batch transaction | 3.922 / 4.052 | 3.770 / 4.079 | 1.785 / 1.607 | -3.895 / 0.671 | — | False |
| extensions / fts4 / delete / memory / one batch transaction | 3.961 / 3.959 | 3.810 / 3.883 | 1.085 / -0.389 | -3.816 / -1.931 | — | False |
| extensions / fts4 / rowid-point / memory / one batch transaction | 3.644 / 3.609 | 3.641 / 3.740 | 1.686 / 3.380 | -0.105 / 3.631 | — | False |
| extensions / fts4 / snippet / memory / one batch transaction | 2.280 / 2.313 | 2.263 / 2.335 | 3.068 / 2.378 | -0.775 / 0.954 | — | False |
| extensions / fts4 / wal-update-batch / WAL/NORMAL / one batch transaction | 1.004 / 1.043 | 0.968 / 1.004 | 0.521 / -3.259 | -3.624 / -3.680 | — | False |
| extensions / fts4 / wal-update-commits / WAL/NORMAL / one commit per operation | 1.908 / 1.972 | 1.844 / 1.880 | -1.445 / -6.710 | -3.357 / -4.669 | — | False |
| extensions / fts4 / wal-update-batch / WAL/FULL / one batch transaction | 1.010 / 1.154 | 0.981 / 1.016 | 0.413 / -17.298 | -2.815 / -12.018 | — | False |
| extensions / fts4 / wal-update-commits / WAL/FULL / one commit per operation | 1.458 / 1.566 | 1.464 / 1.449 | -1.913 / -8.329 | 0.404 / -7.461 | — | False |
| extensions / fts5 / term / memory / one batch transaction | 2.476 / 2.574 | 2.605 / 2.420 | 3.325 / -2.888 | 5.226 / -5.951 | — | False |
| extensions / fts5 / phrase / memory / one batch transaction | 2.273 / 2.367 | 2.230 / 2.358 | -2.215 / -5.317 | -1.887 / -0.384 | — | False |
| extensions / fts5 / prefix / memory / one batch transaction | 2.776 / 2.803 | 2.756 / 2.670 | -0.510 / -10.958 | -0.706 / -4.737 | — | False |
| extensions / fts5 / update / memory / one batch transaction | 1.239 / 1.263 | 1.197 / 1.209 | -0.714 / -3.121 | -3.333 / -4.256 | — | False |
| extensions / fts5 / prefix-indexed / memory / one batch transaction | 2.668 / 2.676 | 2.692 / 2.763 | 0.016 / -5.058 | 0.903 / 3.257 | — | False |
| extensions / fts5 / update-changing / memory / one batch transaction | 1.124 / 1.167 | 1.133 / 1.152 | 2.958 / -2.183 | 0.858 / -1.224 | — | False |
| extensions / fts5 / insert / memory / one batch transaction | 6.902 / 6.865 | 6.657 / 6.832 | -0.615 / -2.758 | -3.538 / -0.478 | — | False |
| extensions / fts5 / delete / memory / one batch transaction | 5.467 / 6.127 | 6.056 / 6.048 | -2.379 / -4.988 | 10.762 / -1.298 | — | False |
| extensions / fts5 / rowid-point / memory / one batch transaction | 3.081 / 2.977 | 2.901 / 3.016 | -3.945 / 0.619 | -5.818 / 1.325 | — | False |
| extensions / fts5 / rank-top10 / memory / one batch transaction | 1.507 / 1.521 | 1.516 / 1.508 | 0.535 / -1.756 | 0.592 / -0.830 | — | False |
| extensions / fts5 / snippet / memory / one batch transaction | 1.598 / 1.641 | 1.577 / 1.623 | 0.572 / 0.933 | -1.279 / -1.121 | — | False |
| extensions / fts5 / wal-update-batch / WAL/NORMAL / one batch transaction | 1.094 / 1.133 | 1.098 / 1.087 | 1.175 / 1.004 | 0.325 / -4.099 | — | False |
| extensions / fts5 / wal-update-commits / WAL/NORMAL / one commit per operation | 1.346 / 1.347 | 1.355 / 1.320 | -1.708 / 0.050 | 0.653 / -2.013 | — | False |
| extensions / fts5 / wal-update-batch / WAL/FULL / one batch transaction | 1.108 / 1.120 | 1.125 / 1.149 | 3.364 / 4.920 | 1.538 / 2.550 | — | False |
| extensions / fts5 / wal-update-commits / WAL/FULL / one commit per operation | 1.237 / 1.277 | 1.276 / 1.250 | 4.570 / 1.869 | 3.113 / -2.166 | — | False |
| fts-maintenance / delete-batch / memory | 2.259 / 2.266 | 2.204 / 2.209 | -2.579 / -1.869 | -2.417 / -2.532 | — | False |
| fts-maintenance / update-batch / memory | 6.964 / 6.921 | 6.801 / 6.810 | -1.611 / -0.131 | -2.338 / -1.598 | — | False |
| fts-maintenance / insert-commits / memory | 2.054 / 2.213 | 2.112 / 2.148 | 4.090 / -3.523 | 2.817 / -2.923 | — | False |
| fts-maintenance / update-commits / memory | 2.253 / 2.414 | 2.409 / 2.251 | 8.060 / -7.356 | 6.920 / -6.776 | — | False |
| fts-maintenance / delete-commits / memory | 1.915 / 2.009 | 1.993 / 2.108 | 1.313 / 3.912 | 4.067 / 4.924 | — | False |
| fts-maintenance / delete-threshold / memory | 2.932 / 2.963 | 3.117 / 3.016 | 7.153 / 2.719 | 6.297 / 1.803 | — | False |
| fts-maintenance / detail-none / memory | 2.218 / 2.291 | 2.285 / 2.506 | 1.826 / 4.660 | 3.021 / 9.364 | — | False |
| fts-maintenance / detail-column / memory | 2.213 / 3.148 | 2.261 / 2.419 | 1.635 / -24.440 | 2.176 / -23.159 | — | False |
| fts-maintenance / wal-update-batch / WAL/NORMAL | 4.516 / 4.786 | 4.531 / 4.488 | 2.281 / -4.048 | 0.318 / -6.229 | — | False |
| fts-maintenance / wal-update-commits / WAL/NORMAL | 1.585 / 1.574 | 1.526 / 1.508 | -2.129 / -2.008 | -3.690 / -4.149 | — | False |
| fts-maintenance / wal-update-batch / WAL/FULL | 4.183 / 4.268 | 4.188 / 4.211 | 2.084 / -2.145 | 0.133 / -1.341 | — | False |
| fts-maintenance / wal-update-commits / WAL/FULL | 1.454 / 1.450 | 1.410 / 1.456 | -3.944 / -5.110 | -3.033 / 0.449 | — | False |
| fts-lookup / rare-small | 2.121 / 2.344 | 2.112 / 2.564 | 13.805 / -4.267 | -0.423 / 9.409 | — | False |
| fts-lookup / rare-cold | 2.695 / 2.553 | 2.617 / 2.694 | -16.784 / 11.751 | -2.916 / 5.546 | — | False |
| fts-lookup / absent-cold | 1.867 / 2.357 | 2.371 / 2.224 | 19.940 / -23.636 | 26.992 / -5.670 | — | False |
| fts-lookup / rare-warm | 0.287 / 0.291 | 0.267 / 0.273 | -5.062 / -4.110 | -7.008 / -6.348 | — | False |
| fts-lookup / rotating-terms | 1.868 / 1.854 | 1.853 / 1.839 | -0.801 / -0.779 | -0.800 / -0.795 | — | False |
| fts-lookup / common-cold | 3.473 / 3.356 | 3.479 / 3.425 | 0.160 / 0.051 | 0.160 / 2.075 | — | False |
| fts-lookup / common-warm | 2.407 / 2.418 | 2.441 / 2.446 | 0.428 / 1.575 | 1.451 / 1.188 | — | False |
| fts-lookup / phrase-cold | 2.077 / 1.869 | 1.826 / 1.914 | 4.815 / 2.399 | -12.090 / 2.399 | — | False |
| fts-lookup / phrase-warm | 0.162 / 0.158 | 0.157 / 0.157 | -2.079 / 0.086 | -3.184 / -0.633 | — | False |
| fts-lookup / common-large-cold | 3.387 / 3.462 | 3.713 / 3.542 | 1.483 / -1.687 | 9.635 / 2.323 | — | False |
| fts-lookup / common-large-warm | 2.406 / 2.386 | 2.472 / 2.457 | 0.924 / 1.611 | 2.744 / 2.949 | — | False |
| fts-lookup / common-limit | 2.130 / 2.183 | 2.065 / 1.963 | -3.061 / -6.175 | -3.059 / -10.083 | — | False |
| fts-lookup / boolean-cold | 2.025 / 2.179 | 2.192 / 2.230 | 17.284 / -1.912 | 8.261 / 2.352 | — | False |
| fts-lookup / prefix-cold | 2.973 / 2.787 | 3.155 / 2.778 | 6.116 / -0.312 | 6.119 / -0.312 | — | False |
| fts-lookup / prefix-indexed | 3.301 / 3.201 | 3.478 / 3.211 | 0.630 / 3.856 | 5.365 / 0.303 | — | False |
| fts-lookup / rank-cold | 1.672 / 1.779 | 1.686 / 1.894 | -1.530 / 6.459 | 0.814 / 6.459 | — | False |
| fts-lookup / detail-none | 2.212 / 2.375 | 2.350 / 2.262 | 6.215 / -4.737 | 6.215 / -4.740 | — | False |
| fts-lookup / detail-column | 2.129 / 2.207 | 2.029 / 2.006 | -4.696 / 3.021 | -4.693 / -9.095 | — | False |
| fts-lookup / contentless-deleted | 2.394 / 2.547 | 2.476 / 2.294 | 3.440 / -9.931 | 3.437 / -9.928 | — | False |
| fts-lookup / common-limit-warm | 0.154 / 0.158 | 0.154 / 0.157 | 1.528 / -0.597 | -0.009 / -0.608 | — | False |
| fts-lookup / common-limit-none | 1.573 / 1.717 | 1.752 / 1.661 | 22.458 / 10.040 | 11.326 / -3.299 | — | True |
| fts-lookup / common-limit-column | 2.118 / 2.221 | 1.932 / 2.030 | -8.798 / 2.814 | -8.800 / -8.611 | — | False |
| fts-lookup / common-limit-deleted | 2.346 / 2.621 | 2.352 / 2.643 | 4.440 / -3.339 | 0.263 / 0.862 | — | False |
| fts-lookup / common-limit-segments | 1.688 / 1.747 | 1.652 / 1.873 | -2.116 / 9.720 | -2.116 / 7.227 | — | False |
| fts-lookup / common-limit-offset | 2.882 / 2.979 | 2.696 / 2.882 | -0.611 / -0.826 | -6.450 / -3.249 | — | False |
| fts-lookup / common-limit-rowid | 2.031 / 2.200 | 2.110 / 2.031 | 7.470 / -1.515 | 3.888 / -7.671 | — | False |
| fts-lookup / common-limit-desc | 2.229 / 2.000 | 2.223 / 2.055 | -0.289 / 2.727 | -0.291 / 2.729 | — | False |
| fts-lookup / common-desc-warm | 0.340 / 0.327 | 0.319 / 0.316 | -5.860 / -4.678 | -6.114 / -3.360 | — | False |
| fts-lookup / common-desc-none | 1.686 / 1.761 | 1.761 / 1.596 | 4.447 / -7.355 | 4.447 / -9.414 | — | False |
| fts-lookup / common-desc-column | 2.103 / 2.006 | 1.858 / 2.053 | -5.982 / -0.755 | -11.682 / 2.347 | — | False |
| fts-lookup / common-desc-deleted | 2.359 / 2.288 | 2.337 / 2.303 | -0.927 / -2.384 | -0.927 / 0.668 | — | False |
| fts-lookup / common-desc-segments | 1.524 / 1.693 | 1.695 / 1.631 | 15.274 / -0.311 | 11.230 / -3.690 | — | False |
| fts-lookup / common-desc-scan | 2.572 / 2.469 | 2.526 / 2.455 | -1.131 / -1.580 | -1.814 / -0.569 | — | False |
| fts-lookup / common-desc-rowid | 1.306 / 1.301 | 1.491 / 1.278 | 12.582 / -1.789 | 14.214 / -1.789 | — | False |
| fts-lookup / common-rowid-segments | 1.480 / 1.592 | 1.539 / 1.608 | 5.897 / 0.948 | 4.006 / 0.948 | 1.6 | False |
| fts-lookup / common-rowid-multilevel | 1.680 / 1.698 | 1.926 / 1.932 | 20.174 / 22.126 | 14.585 / 13.800 | — | True |
| fts-lookup / common-desc-multilevel | 2.372 / 2.441 | 2.311 / 2.257 | 17.587 / -18.434 | -2.569 / -7.558 | — | False |
| fts-lookup / common-rowid-no-index | 0.696 / 0.707 | 0.707 / 0.710 | 3.234 / 0.943 | 1.638 / 0.407 | — | False |
| fts-lookup / common-desc-no-index | 1.943 / 2.245 | 1.881 / 2.015 | -1.312 / -10.252 | -3.210 / -10.252 | — | False |
| fts-lookup / cached-desc | 0.373 / 0.373 | 0.371 / 0.363 | -0.617 / -0.597 | -0.612 / -2.717 | — | False |
| fts-lookup / cached-asc | 0.545 / 0.540 | 0.541 / 0.534 | 0.174 / 0.034 | -0.820 / -1.156 | — | False |
| fts-lookup / cached-rowid | 0.453 / 0.448 | 0.441 / 0.440 | -2.763 / -0.717 | -2.645 / -1.684 | — | False |
| fts-lookup / cached-desc-rowid | 0.162 / 0.161 | 0.159 / 0.159 | -1.213 / 0.602 | -1.610 / -1.040 | — | False |
| fts-lookup / cached-column | 0.565 / 0.555 | 0.563 / 0.564 | -1.349 / -0.188 | -0.307 / 1.681 | — | False |
| fts-lookup / cached-prefix | 0.310 / 0.297 | 0.304 / 0.302 | -0.251 / 1.536 | -1.756 / 1.669 | — | False |
| fts-lookup / cached-none | 0.312 / 0.302 | 0.314 / 0.298 | -0.451 / -1.827 | 0.671 / -1.509 | — | False |
| fts-lookup / cached-column-detail | 0.574 / 0.573 | 0.582 / 0.565 | -0.901 / -0.823 | 1.320 / -1.342 | — | False |
| fts-lookup / cached-deleted | 0.572 / 0.549 | 0.577 / 0.559 | -1.096 / -0.514 | 0.924 / 1.883 | — | False |
| fts-lookup / cached-desc-scan | 1.668 / 1.661 | 1.661 / 1.650 | 0.997 / 0.699 | -0.442 / -0.628 | — | False |
| fts-merge / step-1 / WAL/NORMAL | 1.524 / 1.417 | 1.073 / 1.543 | -16.526 / 2.333 | -29.554 / 8.853 | — | False |
| fts-merge / step-16 / WAL/NORMAL | 1.362 / 1.430 | 1.224 / 1.359 | 9.326 / -13.295 | -10.124 / -4.958 | — | False |
| fts-merge / complete-16 / WAL/NORMAL | 2.073 / 2.145 | 2.101 / 2.080 | 0.275 / -5.867 | 1.337 / -3.047 | — | False |
| fts-merge / optimize / WAL/NORMAL | 1.639 / 2.204 | 2.011 / 2.110 | -27.462 / -3.060 | 22.671 / -4.257 | — | False |
| fts-merge / step-none / WAL/NORMAL | 1.616 / 1.475 | 1.732 / 1.596 | 11.026 / -13.474 | 7.173 / 8.205 | — | True |
| fts-merge / step-column / WAL/NORMAL | 1.294 / 1.172 | 1.342 / 1.421 | 5.666 / -6.923 | 3.732 / 21.273 | — | False |
| fts-merge / step-tombstones / WAL/NORMAL | 1.573 / 1.815 | 1.594 / 1.649 | 0.140 / -10.922 | 1.332 / -9.156 | — | False |
| fts-merge / resume-native / WAL/NORMAL | 1.256 / 1.152 | 1.346 / 1.116 | -6.071 / -0.560 | 7.178 / -3.179 | — | False |
| fts-merge / default-inserts-normal / WAL/NORMAL | 3.687 / 3.690 | 3.470 / 3.709 | -7.352 / -0.622 | -5.898 / 0.519 | — | False |
| fts-merge / default-inserts-full / WAL/FULL | 2.547 / 2.552 | 2.462 / 2.457 | 1.672 / -0.213 | -3.332 / -3.710 | — | False |
| fts-merge / crisis-inserts / WAL/NORMAL | 3.576 / 3.429 | 4.572 / 4.320 | 24.884 / 24.274 | 27.856 / 25.981 | — | True |
| parity-functions / math_numeric / prepare | 2.211 / 2.202 | 2.227 / 2.153 | -1.271 / -0.279 | 0.705 / -2.227 | — | False |
| parity-functions / math_numeric / execute | 1.162 / 1.126 | 1.074 / 1.138 | -0.533 / -0.482 | -7.573 / 1.047 | — | False |
| parity-functions / math_transcendental / prepare | 2.220 / 2.256 | 2.248 / 2.270 | -0.383 / 0.858 | 1.258 / 0.615 | — | False |
| parity-functions / math_transcendental / execute | 1.459 / 1.409 | 1.327 / 1.346 | -10.346 / 1.347 | -9.032 / -4.460 | — | False |
| parity-functions / median_unsorted / prepare | 3.390 / 3.340 | 3.381 / 3.259 | -2.560 / 0.366 | -0.275 / -2.441 | — | False |
| parity-functions / median_unsorted / execute | 1.132 / 1.177 | 1.130 / 1.098 | -2.711 / -4.146 | -0.212 / -6.649 | — | False |
| parity-functions / median_table_scan / prepare | 2.833 / 2.694 | 2.815 / 2.868 | -0.383 / 0.447 | -0.614 / 6.460 | — | False |
| parity-functions / median_table_scan / execute | 1.428 / 1.384 | 1.405 / 1.357 | -3.327 / 0.818 | -1.560 / -1.997 | — | False |
| parity-functions / median_covering_filtered / prepare | 3.116 / 2.992 | 3.056 / 3.027 | 0.505 / 0.232 | -1.933 / 1.187 | — | False |
| parity-functions / median_covering_filtered / execute | 2.293 / 2.353 | 2.316 / 2.297 | -1.135 / -1.966 | 1.033 / -2.376 | — | False |
| parity-functions / median_distinct / prepare | 3.058 / 3.028 | 3.072 / 3.025 | 0.409 / -2.290 | 0.472 / -0.083 | — | False |
| parity-functions / median_distinct / execute | 1.084 / 1.099 | 1.052 / 1.052 | -3.206 / -0.681 | -2.968 / -4.241 | — | False |
| parity-functions / median_expression / prepare | 3.419 / 3.333 | 3.415 / 3.397 | 0.689 / -3.296 | -0.122 / 1.905 | — | False |
| parity-functions / median_expression / execute | 1.953 / 1.856 | 1.922 / 1.863 | -0.183 / 0.944 | -1.615 / 0.390 | — | False |
| parity-functions / median_index_range / prepare | 3.040 / 2.944 | 2.977 / 2.985 | -2.862 / 0.635 | -2.093 / 1.382 | — | False |
| parity-functions / median_index_range / execute | 2.061 / 1.983 | 1.993 / 2.032 | -2.069 / 1.736 | -3.267 / 2.442 | — | False |
| parity-functions / aggregate_covering_control / prepare | 3.660 / 3.545 | 3.677 / 3.604 | 5.382 / -1.538 | 0.478 / 1.679 | — | False |
| parity-functions / aggregate_covering_control / execute | 1.179 / 1.147 | 1.148 / 1.185 | 0.152 / 0.577 | -2.685 / 3.313 | — | False |
| parity-functions / percentiles_unsorted / prepare | 3.806 / 3.776 | 3.694 / 3.783 | 4.325 / -1.274 | -2.941 / 0.164 | — | False |
| parity-functions / percentiles_unsorted / execute | 0.675 / 0.732 | 0.693 / 0.685 | 2.718 / -2.716 | 2.722 / -6.511 | — | False |
| parity-functions / percentiles_grouped / prepare | 2.785 / 2.823 | 2.815 / 2.790 | 2.828 / -0.156 | 1.059 / -1.158 | — | False |
| parity-functions / percentiles_grouped / execute | 0.824 / 0.851 | 0.828 / 0.823 | 1.055 / 0.687 | 0.455 / -3.323 | — | False |
| parity-functions / median_sliding_32 / prepare | 1.500 / 1.497 | 1.516 / 1.500 | 3.777 / 0.969 | 1.032 / 0.231 | — | False |
| parity-functions / median_sliding_32 / execute | 0.668 / 0.679 | 0.656 / 0.655 | -0.885 / -1.980 | -1.810 / -3.567 | — | False |
| parity-functions / percentiles_sliding_128 / prepare | 1.671 / 1.674 | 1.720 / 1.748 | 2.654 / 3.459 | 2.900 / 4.438 | — | False |
| parity-functions / percentiles_sliding_128 / execute | 0.733 / 0.737 | 0.730 / 0.732 | 0.285 / -1.047 | -0.429 / -0.734 | — | False |
| parity-functions / json_filtered_key / prepare | 5.646 / 5.389 | 5.555 / 5.458 | -2.783 / -1.183 | -1.614 / 1.271 | — | False |
| parity-functions / json_filtered_key / execute | 2.675 / 2.685 | 2.741 / 2.715 | 0.203 / -0.082 | 2.457 / 1.091 | — | False |
| parity-maintenance / backup_same_4096 | 1.270 / 1.029 | 1.121 / 0.746 | -14.846 / -8.756 | -11.773 / -27.486 | — | False |
| parity-maintenance / backup_1024_to_4096 | 2.025 / 2.145 | 2.040 / 2.033 | -6.943 / 2.205 | 0.710 / -5.252 | — | False |
| parity-maintenance / backup_4096_to_512 | 1.782 / 1.828 | 1.695 / 2.092 | -10.596 / 15.357 | -4.866 / 14.465 | 2 | False |
| parity-maintenance / vacuum_into_4096 | 1.762 / 1.492 | 1.603 / 1.574 | 12.074 / -12.676 | -8.980 / 5.535 | — | False |
| parity-maintenance / vacuum_into_1024 | 1.888 / 1.999 | 1.860 / 1.891 | -1.527 / -14.968 | -1.461 / -5.431 | — | False |
| parity-maintenance / generated_stored_transfer | 1.003 / 1.111 | 1.273 / 1.131 | 22.545 / -14.266 | 26.853 / 1.776 | 1.2 | False |
| parity-maintenance / generated_transfer_resident | 1.526 / 1.471 | 1.373 / 1.402 | -17.012 / -15.167 | -10.075 / -4.690 | — | False |
| parity-maintenance / generated_transfer_narrow | 1.312 / 1.270 | 1.296 / 1.294 | -3.547 / -7.141 | -1.160 / 1.886 | — | False |
| parity-maintenance / generated_transfer_no_index | 1.036 / 1.261 | 1.332 / 1.288 | 4.364 / 0.941 | 28.627 / 2.207 | — | False |
| parity-maintenance / generated_transfer_overflow | 1.101 / 1.136 | 1.178 / 1.171 | -1.061 / -2.852 | 6.929 / 3.092 | — | False |
| parity-maintenance / generated_transfer_nonempty | 1.106 / 1.127 | 1.340 / 1.111 | 30.209 / 1.792 | 21.087 / -1.397 | 1.2 | False |
| parity-maintenance / generated_transfer_small_pages | 1.139 / 1.223 | 1.229 / 1.246 | 2.172 / 1.436 | 7.932 / 1.883 | — | False |
