# M20 linux: every historical engine change

Historical M19 v315 versus the fresh M20 candidate. These are screening flags, not closely paired causal measurements.
Original observations remain unchanged. Follow-up dispositions are in the [completion performance report](performance-m20-provider-completion.md).

| Scenario | Historical ratio | Current ratio | Managed time change % | Ratio change % | Lost threshold passes | Repeated >5% flag |
| --- | ---: | ---: | ---: | ---: | --- | --- |
| m1-codecs / varint_encode_decode | 0.647 / 0.649 | 0.650 / 0.655 | 0.238 / 0.920 | 0.395 / 0.878 | — | False |
| m1-codecs-representative / original_6_7_byte_encode | 0.521 / 0.521 | 0.524 / 0.520 | 0.449 / -0.262 | 0.645 / -0.241 | — | False |
| m1-codecs-representative / original_6_7_byte_decode | 1.483 / 1.481 | 1.481 / 1.474 | -0.209 / -0.284 | -0.175 / -0.433 | — | False |
| m1-codecs-representative / original_6_7_byte_encode_decode | 0.582 / 0.582 | 0.582 / 0.580 | 0.135 / -0.385 | 0.019 / -0.266 | — | False |
| m1-codecs-representative / mixed_1_9_byte_encode | 1.177 / 1.184 | 1.178 / 1.182 | 0.126 / -0.228 | 0.068 / -0.197 | — | False |
| m1-codecs-representative / mixed_1_9_byte_decode | 1.617 / 1.620 | 1.619 / 1.623 | 0.109 / -0.272 | 0.150 / 0.189 | — | False |
| m1-codecs-representative / mixed_1_9_byte_encode_decode | 1.155 / 1.139 | 1.144 / 1.153 | 0.023 / -0.176 | -0.920 / 1.284 | — | False |
| m1-codecs-representative / packed_record_header_encode | 1.320 / 1.502 | 1.543 / 1.328 | 19.426 / -15.759 | 16.939 / -11.597 | — | False |
| m1-codecs-representative / packed_record_header_decode | 3.486 / 3.513 | 3.515 / 3.487 | 0.819 / -1.337 | 0.840 / -0.753 | — | False |
| m1-codecs-representative / packed_record_header_encode_decode | 1.633 / 1.634 | 1.636 / 1.377 | 0.189 / 0.061 | 0.160 / -15.717 | — | False |
| m1-codecs-representative / exact_span_page_edge_encode | 1.172 / 1.172 | 1.172 / 1.160 | -0.069 / -0.022 | 0.007 / -0.991 | — | False |
| m1-codecs-representative / exact_span_page_edge_decode | 1.870 / 1.871 | 1.875 / 1.880 | -0.029 / 0.394 | 0.235 / 0.499 | — | False |
| m1-codecs-representative / exact_span_page_edge_encode_decode | 1.169 / 1.164 | 1.166 / 1.173 | -0.337 / 0.947 | -0.296 / 0.770 | — | False |
| m1-codecs-records / record_numeric_row_encode_owned | 0.808 / 0.832 | 0.832 / 0.652 | 2.803 / 2.154 | 2.989 / -21.590 | — | False |
| m1-codecs-records / record_numeric_row_decode_owned | 2.048 / 1.417 | 1.414 / 1.401 | -30.919 / -0.257 | -30.930 / -1.116 | — | False |
| m1-codecs-records / record_text_blob_row_encode_owned | 0.826 / 0.868 | 0.860 / 0.601 | 3.769 / 0.410 | 4.132 / -30.715 | — | False |
| m1-codecs-records / record_text_blob_row_decode_owned | 2.336 / 1.898 | 1.929 / 1.895 | -18.174 / 0.242 | -17.454 / -0.168 | — | False |
| m1-codecs-records / record_wide_header_encode_owned | 0.887 / 0.913 | 0.912 / 0.754 | 2.674 / 0.631 | 2.793 / -17.395 | — | False |
| m1-codecs-records / record_wide_header_decode_owned | 1.125 / 1.220 | 1.097 / 1.091 | 11.714 / 1.163 | -2.491 / -10.529 | — | False |
| m1-codecs-records / record_wide_numeric_encode_owned | 0.988 / 1.020 | 1.021 / 0.991 | 3.140 / 0.112 | 3.312 / -2.896 | — | False |
| m1-codecs-records / record_wide_numeric_decode_owned | 1.452 / 1.485 | 1.485 / 1.475 | 6.100 / 0.511 | 2.249 / -0.643 | — | False |
| m1-codecs-records / record_wide_alternating_nulls_encode_owned | 1.394 / 1.388 | 1.393 / 1.338 | -0.055 / 0.045 | -0.078 / -3.646 | — | False |
| m1-codecs-records / record_wide_alternating_nulls_decode_owned | 1.129 / 1.064 | 1.062 / 1.062 | -5.996 / -0.013 | -5.931 / -0.213 | — | False |
| m1-codecs-records / record_wide_mixed_numeric_encode_owned | 1.148 / 1.150 | 1.146 / 1.069 | -0.255 / -0.186 | -0.192 / -7.003 | — | False |
| m1-codecs-records / record_wide_mixed_numeric_decode_owned | 1.234 / 1.190 | 1.193 / 1.172 | -4.125 / -0.290 | -3.295 / -1.476 | — | False |
| m1-codecs-records / record_wide_all_nulls_encode_owned | 0.784 / 0.787 | 0.783 / 0.753 | 0.259 / -0.532 | -0.190 / -4.288 | — | False |
| m1-codecs-records / record_wide_all_nulls_decode_owned | 0.857 / 0.792 | 0.789 / 0.797 | -8.018 / 0.837 | -7.941 / 0.703 | — | False |
| m1-codecs-records / record_wide_constants_encode_owned | 1.120 / 1.121 | 1.117 / 1.048 | -0.522 / 0.361 | -0.288 / -6.579 | — | False |
| m1-codecs-records / record_wide_constants_decode_owned | 1.237 / 1.186 | 1.181 / 1.187 | -4.424 / 0.700 | -4.539 / 0.024 | — | False |
| m1-codecs-values / decimal_affinity_utf8 | 1.213 / 1.197 | 1.208 / 1.206 | -0.296 / 0.020 | -0.407 / 0.741 | — | False |
| m1-codecs-values / decimal_affinity_utf16le | 1.118 / 1.116 | 1.117 / 1.115 | 0.121 / 0.303 | -0.092 / -0.092 | — | False |
| m1-codecs-values / integer_affinity_utf8 | 1.123 / 1.125 | 0.929 / 1.123 | -0.088 / -0.010 | -17.305 / -0.108 | — | False |
| m1-codecs-values / integer_affinity_utf16le | 1.166 / 1.165 | 1.165 / 1.170 | -0.010 / 0.003 | -0.062 / 0.436 | — | False |
| m1-codecs-values / text_utf8_to_utf16le | 1.121 / 1.114 | 1.113 / 1.111 | -0.759 / 0.136 | -0.752 / -0.309 | — | False |
| m1-codecs-values / text_utf16le_to_utf8 | 0.678 / 0.670 | 0.668 / 0.678 | -1.421 / 1.613 | -1.494 / 1.207 | — | False |
| m1-codecs-values / text_utf16le_ascii_to_utf8 | 0.510 / 0.507 | 0.504 / 0.509 | -1.390 / -1.829 | -1.225 / 0.413 | — | False |
| m1-codecs-values / text_utf16le_short_to_utf8 | 1.080 / 1.074 | 1.067 / 1.076 | -1.082 / 0.347 | -1.205 / 0.131 | — | False |
| m1-codecs-values / text_utf16le_dense_to_utf8 | 1.026 / 1.033 | 1.025 / 1.036 | -0.451 / 0.891 | -0.106 / 0.318 | — | False |
| m1-codecs-values / text_utf16be_to_utf8 | 0.894 / 0.874 | 0.874 / 0.876 | -3.816 / 0.488 | -2.223 / 0.161 | — | False |
| m1-codecs-values / text_utf16be_short_to_utf8 | 0.985 / 0.977 | 0.982 / 0.978 | -2.574 / 0.980 | -0.352 / 0.046 | — | False |
| m1-codecs-values / text_utf16be_ascii_to_utf8 | 0.645 / 0.641 | 0.643 / 0.645 | -3.599 / 1.025 | -0.295 / 0.637 | — | False |
| m1-codecs-values / text_utf16be_dense_to_utf8 | 1.266 / 1.272 | 1.259 / 1.266 | -0.607 / -0.274 | -0.605 / -0.478 | — | False |
| m1-codecs-values / text_utf16be_long_to_utf8 | 0.685 / 0.679 | 0.678 / 0.680 | -0.603 / 0.387 | -0.989 / 0.137 | — | False |
| m1-codecs-values / declared_affinity | 0.579 / 0.581 | 0.589 / 0.580 | 2.081 / 0.204 | 1.705 / -0.090 | — | False |
| m1-codecs-values / declared_affinity_integer | 0.687 / 0.687 | 0.687 / 0.690 | 0.057 / 0.489 | -0.017 / 0.508 | — | False |
| m1-codecs-values / declared_affinity_text | 0.871 / 0.869 | 0.868 / 0.867 | -0.311 / 0.041 | -0.346 / -0.166 | — | False |
| m1-codecs-values / declared_affinity_varchar | 0.771 / 0.777 | 0.771 / 0.767 | 0.004 / -0.761 | -0.033 / -1.200 | — | False |
| m1-codecs-values / declared_affinity_blob | 0.788 / 0.791 | 0.791 / 0.789 | 0.086 / -0.324 | 0.327 / -0.345 | — | False |
| m1-codecs-values / declared_affinity_real | 0.775 / 0.782 | 0.775 / 0.778 | 0.029 / 0.008 | -0.115 / -0.540 | — | False |
| m1-codecs-values / declared_affinity_numeric | 1.169 / 1.166 | 1.166 / 1.163 | -0.221 / 0.290 | -0.222 / -0.218 | — | False |
| m1-codecs-values / declared_affinity_late_int | 0.490 / 0.489 | 0.489 / 0.487 | -0.166 / 0.015 | -0.323 / -0.411 | — | False |
| m1-codecs-values / decimal_signed_utf8 | 1.228 / 1.237 | 1.227 / 1.230 | -0.120 / -0.044 | -0.021 / -0.561 | — | False |
| m1-codecs-values / decimal_whitespace_utf8 | 1.287 / 1.287 | 1.289 / 1.292 | -0.339 / 1.183 | 0.169 / 0.416 | — | False |
| m1-codecs-values / decimal_exponent_utf8 | 1.179 / 1.179 | 1.179 / 1.182 | -0.021 / 0.151 | 0.045 / 0.256 | — | False |
| m1-codecs-values / integer_boundary_utf8 | 1.295 / 1.292 | 1.290 / 1.288 | -0.012 / 0.540 | -0.377 / -0.323 | — | False |
| m1-codecs-values / decimal_long_utf8 | 1.941 / 1.941 | 1.940 / 1.949 | -0.012 / 0.137 | -0.067 / 0.411 | — | False |
| m1-codecs-comparisons / mixed_storage_class_compare | 1.965 / 1.949 | 1.957 / 1.964 | -0.667 / 0.580 | -0.377 / 0.747 | — | False |
| m1-codecs-checksums / wal_checksum_8_little_endian | 1.165 / 1.167 | 1.168 / 1.161 | 0.214 / 0.036 | 0.226 / -0.529 | — | False |
| m1-codecs-checksums / wal_checksum_8_big_endian | 0.999 / 1.000 | 0.992 / 0.983 | 0.097 / -0.017 | -0.768 / -1.679 | — | False |
| m1-codecs-checksums / wal_checksum_24_little_endian | 1.697 / 1.684 | 1.689 / 1.694 | -2.647 / 0.389 | -0.439 / 0.591 | — | False |
| m1-codecs-checksums / wal_checksum_24_big_endian | 1.445 / 1.442 | 1.445 / 1.437 | -0.042 / -0.004 | 0.010 / -0.376 | — | False |
| m1-codecs-checksums / wal_checksum_40_little_endian | 1.506 / 1.499 | 1.500 / 1.503 | -0.338 / 0.088 | -0.375 / 0.252 | — | False |
| m1-codecs-checksums / wal_checksum_40_big_endian | 1.414 / 1.427 | 1.417 / 1.416 | -0.135 / -0.916 | 0.238 / -0.732 | — | False |
| m1-codecs-checksums / wal_checksum_512_little_endian | 1.411 / 1.407 | 1.409 / 1.409 | -0.320 / 0.967 | -0.197 / 0.153 | — | False |
| m1-codecs-checksums / wal_checksum_512_big_endian | 1.445 / 1.433 | 1.429 / 1.435 | -1.085 / 0.255 | -1.097 / 0.130 | — | False |
| m1-codecs-checksums / wal_checksum_4096_little_endian | 1.374 / 1.366 | 1.370 / 1.370 | -0.215 / 0.145 | -0.341 / 0.311 | — | False |
| m1-codecs-checksums / wal_checksum_4096_big_endian | 1.461 / 1.462 | 1.463 / 1.462 | 0.545 / 0.418 | 0.142 / 0.015 | — | False |
| m1-codecs-checksums / wal_checksum_65536_little_endian | 1.405 / 1.403 | 1.406 / 1.401 | 0.275 / 0.293 | 0.061 / -0.153 | — | False |
| m1-codecs-checksums / wal_checksum_65536_big_endian | 1.462 / 1.463 | 1.465 / 1.463 | 0.122 / 0.479 | 0.197 / 0.028 | — | False |
| m2-vfs / warm_pread_4096 | 1.115 / 1.200 | 1.171 / 1.127 | 1.470 / -13.919 | 5.062 / -6.025 | — | False |
| m2-vfs / warm_pwrite_4096 | 1.080 / 1.081 | 1.077 / 1.059 | -3.705 / -10.943 | -0.300 / -2.011 | — | False |
| m2-vfs / file_length | 1.163 / 1.193 | 1.131 / 1.149 | -5.077 / -11.052 | -2.826 / -3.692 | — | False |
| m2-vfs / shared_lock_unlock | 1.214 / 1.227 | 1.238 / 1.227 | -0.809 / -5.139 | 2.027 / 0.001 | — | False |
| m2-vfs / already_held_shared_lock | 1.792 / 1.801 | 1.809 / 1.813 | 0.370 / 0.668 | 0.924 / 0.676 | — | False |
| m2-vfs / shared_owner_churn | 54.906 / 56.959 | 56.229 / 56.835 | -1.631 / -4.108 | 2.409 / -0.218 | — | False |
| m2-vfs / canonical_path_has_moved | 1.007 / 1.040 | 0.975 / 1.023 | -37.844 / -40.071 | -3.124 / -1.629 | — | False |
| m2-vfs / database_already_held_shared_lock | 1.506 / 1.515 | 1.500 / 1.502 | -0.421 / -0.697 | -0.363 / -0.881 | — | False |
| m2-vfs / database_shared_owner_churn | 1.470 / 1.467 | 1.465 / 1.482 | -4.112 / -2.973 | -0.371 / 1.060 | — | False |
| m2-vfs / database_shared_lock_unlock | 1.198 / 1.210 | 1.220 / 1.211 | -2.150 / -2.797 | 1.795 / 0.109 | — | False |
| m3-pager-basic / page1_transaction_commits / NORMAL | 1.610 / 1.816 | 1.400 / 1.846 | -4.886 / -11.779 | -13.057 / 1.636 | — | False |
| m3-pager-basic / page1_transaction_commits / NORMAL / checkpoint inclusive | 1.284 / 1.334 | 1.152 / 1.239 | 4.325 / -15.075 | -10.318 / -7.150 | — | False |
| m3-pager-basic / page1_transaction_commits / FULL | 1.131 / 1.269 | 1.103 / 1.180 | 8.592 / -0.435 | -2.471 / -6.995 | — | False |
| m3-pager-basic / page1_transaction_commits / FULL / checkpoint inclusive | 0.838 / 1.210 | 0.991 / 1.235 | 2.647 / -4.273 | 18.353 / 2.073 | — | False |
| m3-pager-basic / resident_page_pin_read_unpin | 2.691 / 2.782 | 2.847 / 2.741 | 0.784 / -1.861 | 5.770 / -1.486 | — | False |
| m3-savepoints / unchanged_savepoint_rollback / NORMAL | 0.377 / 0.380 | 0.347 / 0.426 | -9.777 / -5.661 | -7.779 / 12.148 | — | False |
| m3-pager / hot_16_pages / native-default | 1.934 / 1.967 | 2.014 / 1.942 | 2.703 / 0.771 | 4.144 / -1.271 | 2 | False |
| m3-pager / cyclic_64_pages_cache_8 / native-default | 1.223 / 1.208 | 1.179 / 1.306 | -11.028 / 3.313 | -3.579 / 8.094 | — | False |
| m3-pager / hot_16_pages_copy_range / native-default | 1.049 / 1.016 | 1.049 / 1.055 | -1.636 / 3.138 | 0.081 / 3.834 | — | False |
| m3-pager / cyclic_64_pages_cache_8_copy_range / native-default | 1.132 / 1.164 | 1.149 / 1.254 | -4.575 / 2.561 | 1.469 / 7.741 | 1.2 | False |
| m3-pager / batch_16_pages / NORMAL / native-default | 1.221 / 1.173 | 1.198 / 1.221 | 1.688 / 6.269 | -1.907 / 4.063 | — | False |
| m3-pager / growing_wal_300_commits / NORMAL / native-default | 1.501 / 1.546 | 1.324 / 1.524 | -6.220 / -0.394 | -11.762 / -1.387 | — | False |
| m3-pager / growing_wal_3000_commits / NORMAL / native-default | 1.740 / 1.713 | 1.639 / 1.683 | -5.854 / -7.844 | -5.803 / -1.735 | — | False |
| m3-pager / batch_16_pages / FULL / native-default | 1.044 / 1.040 | 1.020 / 1.033 | -1.160 / 10.621 | -2.295 / -0.680 | — | False |
| m3-pager / growing_wal_300_commits / FULL / native-default | 1.127 / 1.190 | 1.116 / 1.139 | -12.433 / 6.209 | -0.965 / -4.296 | — | False |
| m3-pager / growing_wal_3000_commits / FULL / native-default | 1.183 / 1.142 | 1.005 / 1.217 | -1.606 / 1.630 | -15.099 / 6.631 | 1.2 | False |
| m3-pager / batch_16_pages / FULL / conservative-psow-0 | 1.059 / 1.040 | 1.043 / 1.051 | -16.572 / 6.375 | -1.529 / 1.066 | — | False |
| m3-pager / growing_wal_300_commits / FULL / conservative-psow-0 | 1.040 / 1.034 | 1.240 / 1.077 | -31.740 / 28.164 | 19.169 / 4.211 | 1.2 | False |
| m3-pager / growing_wal_3000_commits / FULL / conservative-psow-0 | 1.051 / 1.131 | 1.007 / 1.159 | -13.142 / -4.092 | -4.203 / 2.495 | — | False |
| m4-btree / insert_3000_single_transaction / NORMAL | 1.392 / 1.301 | 1.508 / 1.123 | -8.961 / 1.580 | 8.370 / -13.684 | — | False |
| m4-btree / insert_3000_single_transaction / FULL | 1.210 / 1.129 | 1.181 / 1.164 | -9.122 / 8.601 | -2.381 / 3.050 | — | False |
| m4-btree / rowid_random_seek_copy_payload | 1.335 / 1.321 | 1.353 / 1.364 | -1.720 / 7.741 | 1.363 / 3.260 | — | False |
| m4-btree / cursor_scan_copy_payload | 4.219 / 4.486 | 4.962 / 5.086 | 2.888 / -0.927 | 17.607 / 13.368 | 5 | True |
| m4-btree / rowid_random_seek_owned_native_control | 1.194 / 1.187 | 1.187 / 1.268 | -3.988 / 3.922 | -0.537 / 6.899 | 1.2 | False |
| m4-btree / cursor_scan_owned_native_control | 2.487 / 2.315 | 2.491 / 2.765 | -0.468 / 1.152 | 0.169 / 19.465 | — | False |
| m4-indexes / integer_index_random_prefix_seek_copy_record | 1.585 / 1.519 | 2.192 / 1.539 | 38.600 / 1.010 | 38.290 / 1.342 | 1.6, 2 | False |
| m4-indexes-owned / integer_index_owned_native_control | 1.365 / 1.403 | 1.355 / 1.393 | -1.479 / -2.793 | -0.757 / -0.718 | — | False |
| m5-prepare / aliased_expression / held_read / string | 1.204 / 1.063 | 1.064 / 1.043 | -9.674 / 3.527 | -11.566 / -1.934 | — | False |
| m5-prepare / aliased_expression / held_read / preencoded_utf8 | 1.212 / 1.143 | 1.135 / 1.146 | -3.424 / 7.029 | -6.289 / 0.235 | — | False |
| m5-prepare / aliased_expression / autocommit / string | 1.103 / 1.026 | 1.026 / 0.982 | -3.915 / -0.210 | -7.002 / -4.335 | — | False |
| m5-prepare / aliased_expression / autocommit / preencoded_utf8 | 1.172 / 1.094 | 1.082 / 1.003 | -3.803 / -4.898 | -7.645 / -8.312 | — | False |
| m5-prepare / unaliased_expression / held_read / string | 1.240 / 1.077 | 1.070 / 0.992 | -12.173 / -2.201 | -13.682 / -7.940 | — | False |
| m5-prepare / unaliased_expression / held_read / preencoded_utf8 | 1.330 / 1.110 | 1.118 / 1.032 | -10.512 / -2.751 | -15.926 / -7.036 | — | False |
| m5-prepare / unaliased_expression / autocommit / string | 1.244 / 1.049 | 1.034 / 0.986 | -15.149 / -1.189 | -16.847 / -6.011 | — | False |
| m5-prepare / unaliased_expression / autocommit / preencoded_utf8 | 1.272 / 1.101 | 1.121 / 1.023 | -10.598 / -4.020 | -11.822 / -7.050 | — | False |
| m5-prepare / table_point_query / held_read / string | 1.755 / 1.663 | 1.603 / 1.546 | -11.820 / -5.375 | -8.675 / -7.013 | — | False |
| m5-prepare / table_point_query / held_read / preencoded_utf8 | 1.742 / 1.682 | 1.681 / 1.599 | -3.004 / -2.409 | -3.482 / -4.884 | — | False |
| m5-prepare / table_point_query / autocommit / string | 1.637 / 1.566 | 1.583 / 1.507 | -3.603 / -3.033 | -3.297 / -3.758 | — | False |
| m5-prepare / table_point_query / autocommit / preencoded_utf8 | 1.695 / 1.637 | 1.675 / 1.564 | 0.126 / -2.405 | -1.223 / -4.427 | — | False |
| m5-prepare / wide_projection_16 / held_read / string | 1.573 / 1.460 | 1.467 / 1.481 | -5.536 / -0.807 | -6.746 / 1.424 | — | False |
| m5-prepare / wide_projection_16 / held_read / preencoded_utf8 | 1.602 / 1.493 | 1.495 / 1.515 | -5.200 / -0.778 | -6.663 / 1.504 | — | False |
| m5-prepare / wide_projection_16 / autocommit / string | 1.565 / 1.439 | 1.454 / 1.484 | -6.046 / 0.975 | -7.127 / 3.120 | — | False |
| m5-prepare / wide_projection_16 / autocommit / preencoded_utf8 | 1.599 / 1.504 | 1.498 / 1.512 | -5.167 / -0.323 | -6.327 / 0.573 | — | False |
| m5-prepare / named_projection_16 / held_read / string | 1.569 / 1.449 | 1.458 / 1.458 | -5.059 / -0.971 | -7.062 / 0.604 | — | False |
| m5-prepare / named_projection_16 / held_read / preencoded_utf8 | 1.609 / 1.478 | 1.478 / 1.483 | -5.557 / -0.698 | -8.128 / 0.351 | — | False |
| m5-prepare / named_projection_16 / autocommit / string | 1.547 / 1.454 | 1.452 / 1.416 | -4.759 / -0.366 | -6.158 / -2.562 | — | False |
| m5-prepare / named_projection_16 / autocommit / preencoded_utf8 | 1.599 / 1.498 | 1.466 / 1.454 | -6.087 / -0.546 | -8.322 / -2.932 | — | False |
| m5-prepare / named_projection_64 / held_read / string | 0.796 / 0.796 | 0.755 / 0.739 | -3.727 / -9.760 | -5.220 / -7.121 | — | False |
| m5-prepare / named_projection_64 / held_read / preencoded_utf8 | 0.810 / 0.811 | 0.768 / 0.745 | -3.668 / -11.738 | -5.144 / -8.141 | — | False |
| m5-prepare / named_projection_64 / autocommit / string | 0.798 / 0.779 | 0.752 / 0.736 | -4.689 / -6.014 | -5.802 / -5.517 | — | False |
| m5-prepare / named_projection_64 / autocommit / preencoded_utf8 | 0.814 / 0.763 | 0.761 / 0.744 | -5.241 / -1.806 | -6.495 / -2.595 | — | False |
| m5-prepare / table_query_24_indexes / held_read / string | 1.853 / 1.810 | 1.802 / 2.071 | 0.414 / 9.884 | -2.750 / 14.403 | 2 | False |
| m5-prepare / table_query_24_indexes / held_read / preencoded_utf8 | 1.919 / 1.842 | 1.854 / 2.107 | -0.195 / 10.621 | -3.373 / 14.397 | 2 | False |
| m5-prepare / table_query_24_indexes / autocommit / string | 1.831 / 1.906 | 1.791 / 2.036 | -0.409 / 2.684 | -2.183 / 6.849 | 2 | False |
| m5-prepare / table_query_24_indexes / autocommit / preencoded_utf8 | 1.906 / 1.855 | 1.849 / 2.105 | -0.299 / 8.630 | -2.983 / 13.478 | 2 | False |
| m5-prepare / first_statement_long_tail / held_read / string | 1.322 / 1.293 | 1.329 / 1.199 | -3.283 / -4.565 | 0.535 / -7.303 | — | False |
| m5-prepare / first_statement_long_tail / held_read / preencoded_utf8 | 1.111 / 1.097 | 1.091 / 1.047 | -1.669 / -4.815 | -1.775 / -4.635 | — | False |
| m5-prepare / first_statement_long_tail / autocommit / string | 1.316 / 1.312 | 1.238 / 1.217 | -3.437 / -3.616 | -5.923 / -7.270 | — | False |
| m5-prepare / first_statement_long_tail / autocommit / preencoded_utf8 | 1.145 / 1.054 | 1.019 / 1.023 | -6.891 / -2.540 | -10.984 / -2.906 | — | False |
| m5-prepare / first_statement_late_unicode_tail / held_read / string | 1.355 / 1.306 | 1.274 / 1.226 | -6.625 / -1.043 | -6.007 / -6.138 | — | False |
| m5-prepare / first_statement_late_unicode_tail / held_read / preencoded_utf8 | 1.196 / 1.082 | 1.128 / 1.023 | -1.971 / -1.228 | -5.695 / -5.517 | — | False |
| m5-prepare / first_statement_late_unicode_tail / autocommit / string | 1.314 / 1.307 | 1.352 / 1.226 | -0.137 / -2.386 | 2.876 / -6.206 | — | False |
| m5-prepare / first_statement_late_unicode_tail / autocommit / preencoded_utf8 | 1.132 / 1.066 | 1.067 / 1.036 | -1.819 / -3.210 | -5.702 / -2.793 | — | False |
| m5-prepare / first_statement_long_tail_read_sql / held_read / string / full SQL materialized | 1.379 / 1.285 | 1.332 / 1.236 | -3.250 / -1.744 | -3.423 / -3.825 | — | False |
| m5-prepare / first_statement_long_tail_read_sql / held_read / preencoded_utf8 / full SQL materialized | 1.143 / 1.099 | 1.124 / 1.049 | -2.267 / -2.335 | -1.679 / -4.539 | — | False |
| m5-prepare / first_statement_long_tail_read_sql / autocommit / string / full SQL materialized | 1.305 / 1.271 | 1.272 / 1.214 | 2.973 / -2.406 | -2.528 / -4.451 | — | False |
| m5-prepare / first_statement_long_tail_read_sql / autocommit / preencoded_utf8 / full SQL materialized | 1.140 / 1.092 | 1.079 / 1.054 | -1.601 / -3.609 | -5.310 / -3.479 | — | False |
| m5-prepare / first_statement_quoted_semicolon_tail / held_read / string | 1.652 / 1.719 | 1.672 / 1.541 | -1.518 / 0.668 | 1.223 / -10.326 | — | False |
| m5-prepare / first_statement_quoted_semicolon_tail / held_read / preencoded_utf8 | 1.483 / 1.383 | 1.425 / 1.265 | -3.022 / -1.745 | -3.924 / -8.596 | — | False |
| m5-prepare / first_statement_quoted_semicolon_tail / autocommit / string | 1.662 / 1.638 | 1.715 / 1.479 | 0.054 / -0.195 | 3.168 / -9.752 | — | False |
| m5-prepare / first_statement_quoted_semicolon_tail / autocommit / preencoded_utf8 | 1.347 / 1.395 | 1.411 / 1.224 | -0.604 / -3.768 | 4.814 / -12.254 | — | False |
| m6-execution / prepared_expression_held_read | 1.689 / 1.622 | 1.754 / 1.686 | 0.201 / -1.100 | 3.829 / 3.996 | — | False |
| m6-execution / prepared_expression_autocommit | 1.674 / 1.636 | 1.731 / 1.666 | -0.174 / -0.842 | 3.375 / 1.835 | — | False |
| m6-execution / prepared_primary_key_lookup | 1.294 / 1.401 | 1.513 / 1.354 | 4.136 / 2.368 | 16.960 / -3.330 | — | False |
| m6-execution / prepared_narrow_scan_ordered | 1.347 / 1.344 | 1.393 / 1.353 | -2.663 / -0.951 | 3.422 / 0.661 | — | False |
| m6-execution / prepared_narrow_scan_unordered | 1.328 / 1.352 | 1.369 / 1.364 | -1.619 / -0.335 | 3.128 / 0.906 | — | False |
| m6-execution / prepared_wide_projection_scan_unordered | 0.865 / 0.915 | 0.873 / 0.859 | -1.028 / -4.976 | 0.857 / -6.133 | — | False |
| m6-execution / sparse_parameter_name_and_index | 0.507 / 0.464 | 0.523 / 0.555 | -0.461 / 9.116 | 3.105 / 19.793 | — | False |
| m7-dml / strict_checked_generated_unique_insert / NORMAL | 2.506 / 2.266 | 2.392 / 2.148 | -1.378 / 4.252 | -4.553 / -5.188 | — | False |
| m7-dml / after_insert_trigger_audit / NORMAL | 3.191 / 2.697 | 2.684 / 2.574 | -8.569 / 8.551 | -15.887 / -4.560 | — | False |
| m7-dml / indexed_update_same_rowid / NORMAL | 3.001 / 2.507 | 2.511 / 2.804 | -6.130 / 15.768 | -16.307 / 11.869 | — | False |
| m7-dml / indexed_update_changed_rowid / NORMAL | 2.922 / 2.718 | 2.488 / 2.725 | -7.410 / -0.359 | -14.854 / 0.261 | — | False |
| m7-dml / foreign_key_parent_lookup_insert / NORMAL | 2.132 / 1.966 | 1.964 / 1.890 | -4.222 / 18.685 | -7.910 / -3.856 | — | False |
| m7-dml / indexed_update_interior_pages / NORMAL | 2.188 / 2.096 | 2.133 / 2.052 | -2.246 / 1.540 | -2.494 / -2.113 | — | False |
| m7-dml / indexed_update_moving_rowids / NORMAL | 2.544 / 2.418 | 2.500 / 2.440 | 0.950 / 1.131 | -1.730 / 0.937 | — | False |
| m7-dml / indexed_update_all_values_changed / NORMAL | 3.087 / 2.709 | 2.648 / 3.203 | -3.428 / 22.762 | -14.227 / 18.259 | — | False |
| m7-dml / indexed_update_interior_all_values_changed / NORMAL | 2.799 / 2.760 | 2.867 / 2.747 | 0.562 / 1.017 | 2.461 / -0.474 | — | False |
| m7-dml / update_with_unaffected_index / NORMAL | 2.885 / 2.977 | 3.038 / 2.625 | 6.725 / 20.992 | 5.309 / -11.811 | — | True |
| m7-dml-long / indexed_update_same_rowid / NORMAL | 2.751 / 2.554 | 2.637 / 2.749 | 2.112 / 0.910 | -4.133 / 7.641 | — | False |
| m7-dml-long / indexed_update_changed_rowid / NORMAL | 2.296 / 2.242 | 2.329 / 2.307 | 2.114 / 1.782 | 1.409 / 2.918 | — | False |
| m7-dml-long / indexed_update_interior_pages / NORMAL | 2.611 / 2.564 | 2.556 / 2.609 | -0.793 / -0.011 | -2.132 / 1.762 | — | False |
| m7-dml-long / indexed_update_moving_rowids / NORMAL | 2.252 / 2.148 | 2.230 / 2.247 | 2.339 / 1.023 | -0.982 / 4.576 | — | False |
| m7-dml-long / indexed_update_all_values_changed / NORMAL | 2.698 / 2.612 | 2.686 / 2.729 | 2.046 / 0.225 | -0.422 / 4.492 | — | False |
| m7-dml-long / indexed_update_interior_all_values_changed / NORMAL | 2.688 / 2.665 | 2.643 / 2.654 | -0.180 / -1.759 | -1.675 / -0.414 | — | False |
| m7-dml-long / update_with_unaffected_index / NORMAL | 2.735 / 2.488 | 2.822 / 2.809 | 14.379 / 1.796 | 3.154 / 12.904 | — | False |
| m7-maintenance / blob_write_32_bytes_in_64k / NORMAL | 2.649 / 2.885 | 2.289 / 2.193 | -28.967 / -24.446 | -13.590 / -24.002 | — | False |
| m7-maintenance / add_nullable_column_128_rows / NORMAL | 1.107 / 1.121 | 1.096 / 0.855 | -7.402 / -7.261 | -0.969 / -23.707 | — | False |
| m7-maintenance / add_nullable_column_1000_rows / NORMAL | 0.701 / 0.726 | 0.751 / 0.718 | 3.280 / -0.014 | 7.117 / -1.122 | — | False |
| m7-maintenance / create_index_with_two_existing_indexes / NORMAL | 1.311 / 1.315 | 1.413 / 1.307 | 2.271 / 2.937 | 7.744 / -0.574 | — | False |
| m7-maintenance / create_index_shuffled_keys / NORMAL | 1.229 / 1.054 | 1.295 / 1.318 | -0.729 / 13.920 | 5.385 / 25.001 | — | True |
| sql / prepare_finalize / NORMAL | 0.987 / 1.002 | 1.065 / 0.978 | 0.935 / -1.381 | 7.862 / -2.463 | — | False |
| sql / prepared_primary_key_lookup / NORMAL | 1.489 / 1.476 | 1.452 / 1.529 | 2.150 / 0.675 | -2.479 / 3.566 | — | False |
| sql / batched_insert / NORMAL | 1.299 / 1.263 | 1.295 / 1.243 | -25.631 / -5.691 | -0.352 / -1.542 | — | False |
| sql / batched_insert / FULL | 1.179 / 1.118 | 1.136 / 1.130 | -8.672 / 18.691 | -3.668 / 1.053 | — | False |
| sql / single_insert_commits / NORMAL | 1.570 / 1.394 | 1.443 / 1.281 | -20.238 / 5.072 | -8.061 / -8.111 | — | False |
| sql / single_insert_commits / FULL | 1.198 / 1.262 | 1.071 / 1.103 | 50.212 / 24.043 | -10.602 / -12.644 | — | True |
| queries / scan / prepare | 2.151 / 2.276 | 2.112 / 2.163 | 4.271 / -2.776 | -1.811 / -4.945 | — | False |
| queries / scan / execute | 1.008 / 1.002 | 0.989 / 0.994 | -1.909 / -0.873 | -1.850 / -0.837 | — | False |
| queries / aggregate / prepare | 3.503 / 3.722 | 3.478 / 3.546 | 1.933 / -2.036 | -0.731 / -4.713 | — | False |
| queries / aggregate / execute | 1.661 / 1.685 | 1.649 / 1.700 | -2.038 / 1.174 | -0.713 / 0.864 | — | False |
| queries / sort_top100 / prepare | 2.499 / 2.710 | 2.501 / 2.554 | 3.356 / -4.568 | 0.060 / -5.724 | — | False |
| queries / sort_top100 / execute | 2.242 / 2.267 | 2.210 / 2.248 | -0.268 / -0.045 | -1.433 / -0.807 | — | False |
| queries / join / prepare | 5.212 / 5.637 | 5.326 / 5.292 | 3.431 / -4.040 | 2.200 / -6.116 | — | False |
| queries / join / execute | 3.382 / 3.499 | 3.283 / 3.296 | -3.322 / -2.085 | -2.919 / -5.802 | — | False |
| queries / left_join / prepare | 4.099 / 4.206 | 4.048 / 4.084 | 0.321 / -1.663 | -1.256 / -2.911 | — | False |
| queries / left_join / execute | 3.566 / 3.189 | 3.271 / 3.014 | -4.263 / -2.481 | -8.289 / -5.472 | — | False |
| queries / full_join / prepare | 3.118 / 3.234 | 3.097 / 3.232 | 3.121 / 0.358 | -0.669 / -0.065 | — | False |
| queries / full_join / execute | 1.334 / 1.403 | 1.376 / 1.442 | 0.433 / 8.375 | 3.093 / 2.791 | — | False |
| queries / distinct_collation / prepare | 2.424 / 2.692 | 2.483 / 2.616 | 4.851 / -0.147 | 2.425 / -2.836 | — | False |
| queries / distinct_collation / execute | 0.992 / 1.062 | 1.013 / 1.015 | 1.027 / 0.468 | 2.180 / -4.430 | — | False |
| queries / covering_range / prepare | 2.654 / 2.964 | 2.668 / 2.773 | 1.704 / -2.244 | 0.563 / -6.435 | — | False |
| queries / covering_range / execute | 2.650 / 2.587 | 2.695 / 2.663 | 0.408 / 4.198 | 1.690 / 2.936 | — | False |
| queries / expression_index / prepare | 2.704 / 3.014 | 2.787 / 2.739 | 4.604 / -4.108 | 3.072 / -9.112 | — | False |
| queries / expression_index / execute | 2.521 / 2.465 | 2.552 / 2.698 | -0.821 / 5.822 | 1.210 / 9.490 | — | False |
| queries / partial_index / prepare | 2.906 / 3.102 | 2.970 / 2.968 | 2.709 / -2.148 | 2.221 / -4.324 | — | False |
| queries / partial_index / execute | 2.245 / 2.282 | 2.296 / 2.381 | 4.088 / 2.499 | 2.253 / 4.324 | — | False |
| queries / or_in / prepare | 2.688 / 2.887 | 2.788 / 2.821 | 0.566 / -1.674 | 3.701 / -2.292 | — | False |
| queries / or_in / execute | 2.885 / 2.833 | 2.944 / 2.920 | 1.447 / 5.192 | 2.052 / 3.076 | — | False |
| queries / correlated_subquery / prepare | 3.745 / 3.938 | 3.755 / 3.823 | -0.216 / -1.593 | 0.267 / -2.928 | — | False |
| queries / correlated_subquery / execute | 2.771 / 2.814 | 2.884 / 2.720 | 2.301 / -2.638 | 4.107 / -3.332 | — | False |
| queries / derived_table / prepare | 3.439 / 3.573 | 3.489 / 3.452 | 1.770 / -0.622 | 1.477 / -3.390 | — | False |
| queries / derived_table / execute | 2.442 / 2.468 | 2.481 / 2.475 | 3.087 / 0.036 | 1.603 / 0.299 | — | False |
| queries / union_all / prepare | 3.736 / 4.044 | 3.818 / 3.947 | 4.451 / -1.781 | 2.198 / -2.397 | — | False |
| queries / union_all / execute | 4.463 / 4.036 | 3.865 / 3.881 | -9.622 / -2.449 | -13.403 / -3.827 | — | False |
| queries / intersect / prepare | 3.128 / 3.286 | 3.225 / 3.226 | 2.505 / -2.033 | 3.101 / -1.823 | — | False |
| queries / intersect / execute | 0.754 / 0.762 | 0.796 / 0.920 | 2.272 / 22.299 | 5.608 / 20.671 | — | True |
| queries / cte_materialized / prepare | 2.840 / 2.969 | 2.844 / 2.788 | 2.421 / -1.704 | 0.142 / -6.067 | — | False |
| queries / cte_materialized / execute | 1.268 / 1.319 | 1.269 / 1.307 | -1.234 / 2.318 | 0.036 / -0.898 | — | False |
| queries / recursive_cte / prepare | 3.966 / 4.220 | 3.941 / 3.886 | -0.296 / -4.291 | -0.644 / -7.928 | — | False |
| queries / recursive_cte / execute | 1.684 / 1.795 | 1.904 / 1.686 | 13.873 / 0.618 | 13.070 / -6.071 | — | False |
| queries / window_rank / prepare | 1.663 / 1.864 | 1.648 / 1.721 | 2.678 / -1.670 | -0.902 / -7.656 | — | False |
| queries / window_rank / execute | 1.359 / 1.262 | 1.071 / 1.128 | -11.972 / -3.553 | -21.228 / -10.655 | — | False |
| queries / window_frame / prepare | 1.856 / 2.059 | 1.762 / 1.798 | 0.003 / -5.554 | -5.067 / -12.654 | — | False |
| queries / window_frame / execute | 1.144 / 1.236 | 1.221 / 1.230 | 7.930 / 2.647 | 6.690 / -0.482 | — | False |
| builtins / core_text / prepare | 2.745 / 2.715 | 2.817 / 2.643 | 2.120 / -2.027 | 2.658 / -2.651 | — | False |
| builtins / core_text / execute | 1.570 / 1.649 | 1.590 / 1.527 | 20.122 / -7.974 | 1.265 / -7.388 | — | False |
| builtins / core_numeric / prepare | 2.816 / 2.897 | 2.939 / 2.894 | 2.725 / -2.104 | 4.360 / -0.119 | — | False |
| builtins / core_numeric / execute | 1.244 / 1.312 | 1.412 / 1.287 | 7.333 / -0.470 | 13.474 / -1.907 | — | False |
| builtins / concat / prepare | 2.299 / 2.504 | 2.341 / 2.430 | -0.565 / -4.388 | 1.819 / -2.928 | — | False |
| builtins / concat / execute | 1.943 / 1.935 | 2.111 / 2.583 | 20.822 / 32.212 | 8.677 / 33.473 | 2 | True |
| builtins / unicode / prepare | 3.337 / 3.351 | 3.334 / 3.423 | 0.443 / 3.090 | -0.071 / 2.164 | — | False |
| builtins / unicode / execute | 2.318 / 2.298 | 2.582 / 2.216 | 10.612 / -3.179 | 11.429 / -3.548 | — | False |
| builtins / format_integer / prepare | 2.436 / 2.544 | 2.347 / 2.406 | -1.772 / -3.373 | -3.653 / -5.436 | — | False |
| builtins / format_integer / execute | 2.242 / 2.133 | 2.559 / 2.242 | 8.603 / 4.374 | 14.096 / 5.136 | — | True |
| builtins / format_real / prepare | 2.354 / 2.385 | 2.309 / 2.349 | -2.390 / -0.436 | -1.876 / -1.522 | — | False |
| builtins / format_real / execute | 2.749 / 2.486 | 2.895 / 2.646 | 5.192 / 0.863 | 5.306 / 6.446 | — | True |
| builtins / date_parse / prepare | 2.348 / 2.389 | 2.456 / 2.382 | 2.766 / 1.257 | 4.618 / -0.263 | — | False |
| builtins / date_parse / execute | 1.946 / 1.967 | 2.288 / 2.007 | 16.230 / 2.311 | 17.556 / 2.061 | 2 | False |
| builtins / date_format / prepare | 2.171 / 2.234 | 2.239 / 2.249 | -0.275 / -0.292 | 3.125 / 0.697 | — | False |
| builtins / date_format / execute | 1.357 / 1.404 | 1.522 / 1.379 | 11.565 / 1.130 | 12.149 / -1.767 | — | False |
| builtins / date_diff / prepare | 2.361 / 2.496 | 2.448 / 2.464 | 2.431 / 1.037 | 3.678 / -1.299 | — | False |
| builtins / date_diff / execute | 2.038 / 2.044 | 2.710 / 2.066 | 31.273 / -0.751 | 32.967 / 1.067 | — | False |
| builtins / json_text_extract / prepare | 2.542 / 2.704 | 2.560 / 2.590 | 0.529 / -1.868 | 0.701 / -4.214 | — | False |
| builtins / json_text_extract / execute | 2.589 / 2.447 | 2.593 / 2.456 | 3.391 / 2.410 | 0.133 / 0.358 | — | False |
| builtins / jsonb_extract / prepare | 2.563 / 2.607 | 2.549 / 2.580 | -0.706 / -1.219 | -0.548 / -1.014 | — | False |
| builtins / jsonb_extract / execute | 2.330 / 2.173 | 2.406 / 2.269 | 3.094 / -3.083 | 3.251 / 4.402 | — | False |
| builtins / json_operators / prepare | 2.097 / 2.186 | 2.109 / 2.109 | 0.833 / -1.811 | 0.581 / -3.501 | — | False |
| builtins / json_operators / execute | 2.592 / 2.479 | 2.740 / 2.533 | 5.739 / 3.689 | 5.726 / 2.194 | — | False |
| builtins / json_construct / prepare | 2.398 / 2.494 | 2.373 / 2.372 | -0.546 / -3.160 | -1.030 / -4.864 | — | False |
| builtins / json_construct / execute | 2.437 / 2.443 | 2.759 / 2.435 | 13.034 / -0.097 | 13.197 / -0.332 | — | False |
| builtins / jsonb_construct / prepare | 2.378 / 2.526 | 2.388 / 2.462 | 0.421 / -2.252 | 0.381 / -2.499 | — | False |
| builtins / jsonb_construct / execute | 1.688 / 1.463 | 1.796 / 1.589 | 3.043 / 0.395 | 6.401 / 8.622 | — | True |
| builtins / json_validate / prepare | 2.516 / 2.635 | 2.469 / 2.609 | -1.634 / -1.032 | -1.866 / -0.990 | — | False |
| builtins / json_validate / execute | 2.069 / 2.084 | 2.130 / 2.087 | 1.913 / 1.438 | 2.942 / 0.122 | — | False |
| builtins / json5 / prepare | 2.464 / 2.462 | 2.384 / 2.425 | -2.664 / -3.021 | -3.246 / -1.505 | — | False |
| builtins / json5 / execute | 1.982 / 1.741 | 2.568 / 1.940 | 29.505 / -0.282 | 29.565 / 11.461 | 2 | True |
| builtins / json_mutate / prepare | 2.582 / 2.694 | 2.573 / 2.618 | 1.573 / -2.154 | -0.359 / -2.793 | — | False |
| builtins / json_mutate / execute | 2.472 / 2.393 | 2.558 / 2.358 | 6.486 / 2.589 | 3.499 / -1.464 | — | False |
| builtins / jsonb_mutate / prepare | 2.598 / 2.612 | 2.578 / 2.532 | -0.245 / -1.908 | -0.802 / -3.050 | — | False |
| builtins / jsonb_mutate / execute | 2.333 / 2.206 | 2.604 / 2.365 | 12.457 / 2.076 | 11.601 / 7.189 | — | True |
| builtins / json_patch / prepare | 2.505 / 2.702 | 2.334 / 2.500 | -2.337 / -4.894 | -6.803 / -7.454 | — | False |
| builtins / json_patch / execute | 2.943 / 3.013 | 3.123 / 3.032 | -0.902 / 0.684 | 6.136 / 0.638 | — | False |
| builtins / json_insert_array / prepare | 2.559 / 2.543 | 2.516 / 2.531 | -6.206 / -0.518 | -1.697 / -0.470 | — | False |
| builtins / json_insert_array / execute | 2.488 / 2.341 | 2.532 / 2.287 | 3.562 / 1.678 | 1.792 / -2.328 | — | False |
| builtins / json_pretty / prepare | 3.963 / 3.975 | 4.229 / 4.075 | 4.339 / 2.206 | 6.710 / 2.519 | — | False |
| builtins / json_pretty / execute | 3.025 / 2.844 | 3.222 / 3.096 | 5.463 / 3.490 | 6.506 / 8.856 | — | True |
| builtins / json_aggregate / prepare | 3.183 / 3.143 | 3.394 / 3.232 | 1.948 / -0.184 | 6.608 / 2.831 | — | False |
| builtins / json_aggregate / execute | 1.785 / 1.764 | 1.923 / 1.893 | 5.699 / 1.946 | 7.742 / 7.309 | — | True |
| builtins / jsonb_aggregate / prepare | 3.149 / 3.055 | 3.328 / 3.178 | 3.143 / 3.271 | 5.666 / 4.043 | — | False |
| builtins / jsonb_aggregate / execute | 1.922 / 1.864 | 2.049 / 2.004 | 4.438 / 3.684 | 6.587 / 7.546 | 2 | True |
| builtins / json_window / prepare | 1.991 / 2.069 | 2.121 / 2.157 | 2.033 / 3.398 | 6.514 / 4.266 | — | False |
| builtins / json_window / execute | 1.596 / 1.476 | 2.072 / 1.509 | 28.594 / -0.318 | 29.887 / 2.201 | 1.6, 2 | False |
| builtins / json_each / prepare | 7.066 / 7.031 | 7.297 / 7.035 | 3.517 / 2.752 | 3.267 / 0.053 | — | False |
| builtins / json_each / execute | 4.031 / 3.989 | 4.212 / 4.080 | 5.094 / 1.939 | 4.490 / 2.284 | — | False |
| builtins / json_tree / prepare | 6.701 / 6.642 | 7.008 / 6.819 | 3.941 / 4.227 | 4.590 / 2.670 | — | False |
| builtins / json_tree / execute | 2.039 / 2.039 | 2.491 / 2.128 | 22.117 / 3.853 | 22.167 / 4.348 | — | False |
| builtins / jsonb_each / prepare | 5.612 / 5.686 | 5.888 / 5.746 | 2.490 / 2.218 | 4.902 / 1.071 | — | False |
| builtins / jsonb_each / execute | 4.891 / 4.863 | 5.273 / 5.127 | 6.973 / 1.413 | 7.809 / 5.437 | 5 | True |
| builtins / jsonb_tree / prepare | 5.637 / 5.600 | 5.851 / 5.737 | 3.500 / 3.811 | 3.792 / 2.434 | — | False |
| builtins / jsonb_tree / execute | 2.770 / 3.281 | 3.674 / 2.853 | 11.946 / -0.264 | 32.659 / -13.060 | — | False |
| builtins / pragma_tables / prepare | 3.432 / 3.534 | 3.725 / 3.596 | 6.020 / -2.007 | 8.537 / 1.770 | — | False |
| builtins / pragma_tables / execute | 2.863 / 3.239 | 2.941 / 3.058 | 2.560 / 2.119 | 2.727 / -5.588 | — | False |
| builtins / pragma_indexes / prepare | 4.435 / 4.659 | 4.719 / 4.685 | 5.457 / -0.155 | 6.397 / 0.549 | — | False |
| builtins / pragma_indexes / execute | 2.931 / 3.186 | 3.771 / 3.045 | 4.185 / -2.449 | 28.663 / -4.427 | — | False |
| api / scalar_callback | 2.507 / 2.539 | 2.519 / 2.487 | 0.669 / -1.088 | 0.461 / -2.019 | — | False |
| api / aggregate_callback | 2.764 / 2.791 | 2.640 / 2.776 | 0.153 / 0.823 | -4.489 / -0.558 | — | False |
| api / window_callback | 1.206 / 1.200 | 1.245 / 1.241 | -0.214 / -0.503 | 3.222 / 3.390 | — | False |
| api / custom_collation_sort | 2.343 / 2.215 | 2.328 / 2.318 | 1.341 / 0.470 | -0.632 / 4.650 | — | False |
| api / bind_and_columns | 1.600 / 1.607 | 1.625 / 1.663 | -0.695 / 0.747 | 1.599 / 3.452 | — | False |
| api / column_metadata | 0.486 / 0.472 | 0.480 / 0.505 | -3.017 / 4.442 | -1.391 / 7.028 | — | False |
| api / trace_scan | 1.560 / 1.586 | 1.586 / 1.570 | 0.494 / -0.899 | 1.669 / -0.998 | — | False |
| api / progress_scan | 1.390 / 1.390 | 1.371 / 1.406 | -0.439 / 1.287 | -1.372 / 1.159 | — | False |
| api / client_data | 1.895 / 1.902 | 1.905 / 1.890 | 0.203 / -0.299 | 0.507 / -0.649 | — | False |
| api / format_helper | 2.370 / 2.714 | 2.506 / 2.552 | 0.553 / -12.377 | 5.763 / -5.954 | — | False |
| api / custom_collation_distinct | 1.968 / 1.950 | 1.987 / 1.993 | 0.952 / 1.836 | 0.965 / 2.188 | — | False |
| api / scalar_callback_scan | 4.238 / 4.218 | 4.115 / 4.261 | -0.562 / 0.447 | -2.888 / 1.025 | — | False |
| api / multiple_window_callbacks | 1.060 / 1.091 | 1.117 / 1.105 | 1.146 / -1.458 | 5.404 / 1.267 | — | False |
| api / custom_collation_partitions | 1.498 / 1.524 | 1.644 / 1.569 | 5.421 / -2.704 | 9.751 / 2.932 | 1.6 | False |
| extensions / rtree / range / memory / one batch transaction | 2.081 / 2.154 | 2.114 / 2.101 | 0.306 / -0.136 | 1.589 / -2.470 | — | False |
| extensions / rtree / point / memory / one batch transaction | 3.110 / 3.461 | 3.351 / 3.233 | 7.223 / -1.794 | 7.781 / -6.579 | — | False |
| extensions / rtree / update / memory / one batch transaction | 1.498 / 1.585 | 1.616 / 1.551 | 2.548 / 0.901 | 7.915 / -2.167 | 1.6 | False |
| extensions / rtree / update-changing / memory / one batch transaction | 3.996 / 4.435 | 4.489 / 4.119 | 5.001 / -1.897 | 12.347 / -7.112 | — | False |
| extensions / rtree / insert / memory / one batch transaction | 3.422 / 3.613 | 3.545 / 3.394 | 3.954 / -3.682 | 3.615 / -6.055 | — | False |
| extensions / rtree / delete / memory / one batch transaction | 4.961 / 5.272 | 5.267 / 5.087 | 3.957 / -5.164 | 6.179 / -3.502 | — | False |
| extensions / rtree / wal-update-batch / WAL/NORMAL / one batch transaction | 3.387 / 3.488 | 3.748 / 3.990 | 5.145 / -7.002 | 10.639 / 14.374 | — | True |
| extensions / rtree / wal-update-commits / WAL/NORMAL / one commit per operation | 1.948 / 2.206 | 2.015 / 1.870 | -1.455 / -1.790 | 3.437 / -15.218 | — | False |
| extensions / rtree / wal-update-batch / WAL/FULL / one batch transaction | 2.919 / 2.860 | 3.034 / 2.778 | 6.437 / -2.903 | 3.956 / -2.865 | — | False |
| extensions / rtree / wal-update-commits / WAL/FULL / one commit per operation | 1.142 / 1.107 | 1.189 / 1.094 | -11.677 / -12.091 | 4.108 / -1.205 | — | False |
| extensions / fts4 / term / memory / one batch transaction | 2.313 / 2.336 | 2.347 / 2.289 | 1.063 / 0.032 | 1.502 / -1.994 | — | False |
| extensions / fts4 / phrase / memory / one batch transaction | 1.908 / 1.942 | 1.917 / 1.908 | 1.020 / -0.557 | 0.455 / -1.728 | — | False |
| extensions / fts4 / prefix / memory / one batch transaction | 3.842 / 3.989 | 3.918 / 3.896 | 1.660 / -0.204 | 1.995 / -2.312 | — | False |
| extensions / fts4 / update / memory / one batch transaction | 2.620 / 2.922 | 2.902 / 2.685 | 3.477 / 0.360 | 10.754 / -8.115 | — | False |
| extensions / fts4 / prefix-indexed / memory / one batch transaction | 2.305 / 2.354 | 2.340 / 2.295 | 0.900 / -0.597 | 1.516 / -2.506 | — | False |
| extensions / fts4 / update-changing / memory / one batch transaction | 2.447 / 2.722 | 2.747 / 2.517 | 3.953 / 0.369 | 12.268 / -7.533 | — | False |
| extensions / fts4 / insert / memory / one batch transaction | 6.506 / 7.190 | 6.913 / 6.483 | 0.788 / -1.150 | 6.252 / -9.843 | — | False |
| extensions / fts4 / delete / memory / one batch transaction | 8.093 / 9.062 | 8.614 / 8.282 | 2.286 / 0.690 | 6.437 / -8.607 | — | False |
| extensions / fts4 / rowid-point / memory / one batch transaction | 10.286 / 10.506 | 10.310 / 10.241 | 3.327 / 1.539 | 0.230 / -2.524 | — | False |
| extensions / fts4 / snippet / memory / one batch transaction | 4.470 / 4.799 | 4.583 / 4.611 | 5.554 / 2.224 | 2.537 / -3.903 | — | False |
| extensions / fts4 / wal-update-batch / WAL/NORMAL / one batch transaction | 2.397 / 2.302 | 2.389 / 2.242 | -0.291 / -0.049 | -0.350 / -2.602 | — | False |
| extensions / fts4 / wal-update-commits / WAL/NORMAL / one commit per operation | 3.318 / 3.494 | 3.932 / 3.657 | -0.924 / -0.655 | 18.510 / 4.667 | — | False |
| extensions / fts4 / wal-update-batch / WAL/FULL / one batch transaction | 1.995 / 1.951 | 2.214 / 2.048 | 12.576 / 7.056 | 11.002 / 4.986 | 2 | True |
| extensions / fts4 / wal-update-commits / WAL/FULL / one commit per operation | 1.257 / 1.261 | 1.303 / 1.399 | 11.994 / 12.571 | 3.596 / 10.926 | — | True |
| extensions / fts5 / term / memory / one batch transaction | 3.224 / 3.223 | 3.269 / 3.264 | 0.224 / 1.406 | 1.411 / 1.260 | — | False |
| extensions / fts5 / phrase / memory / one batch transaction | 2.716 / 2.727 | 2.721 / 2.684 | -1.831 / -1.076 | 0.200 / -1.578 | — | False |
| extensions / fts5 / prefix / memory / one batch transaction | 3.237 / 3.309 | 3.343 / 3.297 | 0.980 / -0.362 | 3.282 / -0.369 | — | False |
| extensions / fts5 / update / memory / one batch transaction | 2.845 / 3.079 | 3.019 / 2.849 | 1.517 / 0.797 | 6.116 / -7.479 | — | False |
| extensions / fts5 / prefix-indexed / memory / one batch transaction | 3.679 / 3.666 | 3.610 / 3.577 | -3.051 / -1.757 | -1.882 / -2.432 | — | False |
| extensions / fts5 / update-changing / memory / one batch transaction | 2.888 / 3.103 | 3.055 / 2.881 | 1.905 / 0.354 | 5.767 / -7.151 | — | False |
| extensions / fts5 / insert / memory / one batch transaction | 12.329 / 12.993 | 12.554 / 12.153 | 0.703 / -3.966 | 1.819 / -6.469 | — | False |
| extensions / fts5 / delete / memory / one batch transaction | 13.430 / 14.374 | 14.693 / 13.896 | 2.901 / 1.512 | 9.397 / -3.329 | — | False |
| extensions / fts5 / rowid-point / memory / one batch transaction | 7.995 / 8.375 | 8.701 / 7.859 | 1.634 / 1.278 | 8.828 / -6.158 | — | False |
| extensions / fts5 / rank-top10 / memory / one batch transaction | 2.947 / 3.052 | 2.633 / 3.127 | 3.232 / 4.536 | -10.661 / 2.455 | — | False |
| extensions / fts5 / snippet / memory / one batch transaction | 2.738 / 2.775 | 2.861 / 2.845 | 4.858 / 1.965 | 4.493 / 2.491 | — | False |
| extensions / fts5 / wal-update-batch / WAL/NORMAL / one batch transaction | 2.275 / 2.687 | 2.872 / 2.540 | 2.907 / -0.041 | 26.258 / -5.454 | — | False |
| extensions / fts5 / wal-update-commits / WAL/NORMAL / one commit per operation | 2.348 / 2.234 | 2.684 / 3.004 | -2.735 / 1.034 | 14.301 / 34.459 | — | True |
| extensions / fts5 / wal-update-batch / WAL/FULL / one batch transaction | 2.102 / 2.175 | 2.291 / 2.118 | 12.053 / 2.272 | 8.994 / -2.601 | — | False |
| extensions / fts5 / wal-update-commits / WAL/FULL / one commit per operation | 1.166 / 1.232 | 1.196 / 1.253 | 28.703 / -0.818 | 2.621 / 1.768 | — | False |
| fts-maintenance / delete-batch / memory | 4.852 / 5.008 | 5.626 / 4.848 | 20.131 / 2.185 | 15.950 / -3.185 | — | False |
| fts-maintenance / update-batch / memory | 8.843 / 9.150 | 8.484 / 8.678 | -1.213 / 1.332 | -4.057 / -5.160 | — | False |
| fts-maintenance / insert-commits / memory | 4.045 / 4.162 | 4.094 / 3.933 | 1.645 / -2.494 | 1.202 / -5.523 | — | False |
| fts-maintenance / update-commits / memory | 4.808 / 4.506 | 4.836 / 4.807 | 1.460 / 11.000 | 0.593 / 6.697 | — | False |
| fts-maintenance / delete-commits / memory | 4.074 / 4.170 | 4.193 / 4.068 | 2.150 / 2.108 | 2.924 / -2.452 | — | False |
| fts-maintenance / delete-threshold / memory | 4.424 / 4.706 | 4.599 / 4.662 | 5.477 / 4.170 | 3.957 / -0.930 | — | False |
| fts-maintenance / detail-none / memory | 4.776 / 4.940 | 4.395 / 4.972 | -7.658 / 5.048 | -7.982 / 0.659 | — | False |
| fts-maintenance / detail-column / memory | 4.442 / 4.890 | 4.870 / 4.822 | 9.342 / 1.430 | 9.654 / -1.402 | — | False |
| fts-maintenance / wal-update-batch / WAL/NORMAL | 5.279 / 6.202 | 4.717 / 4.972 | 8.710 / -10.940 | -10.640 / -19.839 | — | False |
| fts-maintenance / wal-update-commits / WAL/NORMAL | 2.604 / 2.881 | 2.987 / 2.852 | 4.658 / 10.233 | 14.704 / -1.005 | — | False |
| fts-maintenance / wal-update-batch / WAL/FULL | 3.566 / 3.850 | 3.439 / 3.432 | 4.472 / 11.892 | -3.558 / -10.855 | — | False |
| fts-maintenance / wal-update-commits / WAL/FULL | 1.288 / 1.348 | 1.234 / 1.369 | 30.411 / 3.524 | -4.166 / 1.601 | — | False |
| fts-lookup / rare-small | 2.889 / 2.800 | 2.864 / 2.934 | -2.322 / 2.904 | -0.890 / 4.790 | — | False |
| fts-lookup / rare-cold | 2.686 / 2.434 | 2.521 / 3.088 | -4.537 / 7.756 | -6.128 / 26.867 | — | False |
| fts-lookup / absent-cold | 2.459 / 2.512 | 2.452 / 2.711 | 0.036 / 8.610 | -0.287 / 7.930 | — | False |
| fts-lookup / rare-warm | 0.521 / 0.524 | 0.478 / 0.511 | -9.458 / 0.055 | -8.296 / -2.343 | — | False |
| fts-lookup / rotating-terms | 1.982 / 2.122 | 1.933 / 2.083 | -2.493 / -0.190 | -2.484 / -1.819 | — | False |
| fts-lookup / common-cold | 3.267 / 3.344 | 3.299 / 3.232 | -3.091 / 1.408 | 0.990 / -3.352 | — | False |
| fts-lookup / common-warm | 2.247 / 2.268 | 2.297 / 2.282 | 0.738 / -0.122 | 2.212 / 0.615 | — | False |
| fts-lookup / phrase-cold | 2.269 / 2.238 | 2.044 / 2.431 | 0.051 / 10.925 | -9.906 / 8.621 | — | False |
| fts-lookup / phrase-warm | 0.323 / 0.351 | 0.332 / 0.351 | 2.433 / 0.919 | 2.647 / -0.178 | — | False |
| fts-lookup / common-large-cold | 3.546 / 3.544 | 3.612 / 3.437 | 7.269 / 1.456 | 1.882 / -3.013 | — | False |
| fts-lookup / common-large-warm | 2.294 / 2.301 | 2.301 / 2.260 | -0.194 / -0.157 | 0.305 / -1.774 | — | False |
| fts-lookup / common-limit | 2.201 / 2.359 | 2.315 / 2.782 | -0.826 / 19.643 | 5.166 / 17.924 | — | True |
| fts-lookup / boolean-cold | 2.226 / 2.514 | 2.212 / 2.408 | -6.004 / 1.184 | -0.643 / -4.212 | — | False |
| fts-lookup / prefix-cold | 2.942 / 3.075 | 3.039 / 3.079 | 4.559 / 3.915 | 3.296 / 0.139 | — | False |
| fts-lookup / prefix-indexed | 3.231 / 3.392 | 3.386 / 3.373 | -3.843 / 2.072 | 4.817 / -0.577 | — | False |
| fts-lookup / rank-cold | 1.993 / 2.000 | 1.920 / 2.056 | -3.512 / -0.966 | -3.669 / 2.820 | 2 | False |
| fts-lookup / detail-none | 2.508 / 2.607 | 2.331 / 2.549 | -6.148 / -0.101 | -7.039 / -2.238 | — | False |
| fts-lookup / detail-column | 2.710 / 2.498 | 2.472 / 2.625 | -13.995 / 6.194 | -8.766 / 5.073 | — | False |
| fts-lookup / contentless-deleted | 2.510 / 2.609 | 2.432 / 2.633 | -4.525 / 2.391 | -3.109 / 0.914 | — | False |
| fts-lookup / common-limit-warm | 0.275 / 0.289 | 0.259 / 0.276 | -5.255 / -1.053 | -5.860 / -4.512 | — | False |
| fts-lookup / common-limit-none | 1.936 / 2.079 | 1.887 / 1.516 | 2.238 / 1.983 | -2.509 / -27.088 | — | False |
| fts-lookup / common-limit-column | 2.416 / 2.286 | 2.377 / 2.457 | 4.394 / 6.586 | -1.618 / 7.486 | — | False |
| fts-lookup / common-limit-deleted | 2.267 / 2.792 | 2.378 / 2.828 | -0.989 / 4.722 | 4.892 / 1.318 | — | False |
| fts-lookup / common-limit-segments | 1.872 / 1.881 | 1.819 / 1.893 | 2.639 / 1.828 | -2.821 / 0.625 | — | False |
| fts-lookup / common-limit-offset | 2.779 / 2.823 | 2.803 / 2.715 | -0.667 / 4.079 | 0.862 / -3.810 | — | False |
| fts-lookup / common-limit-rowid | 2.309 / 2.318 | 2.682 / 2.434 | 12.886 / 5.571 | 16.129 / 5.033 | — | True |
| fts-lookup / common-limit-desc | 1.668 / 2.245 | 2.173 / 2.423 | -4.573 / 12.062 | 30.308 / 7.920 | — | True |
| fts-lookup / common-desc-warm | 0.503 / 0.545 | 0.479 / 0.517 | -4.745 / -1.250 | -4.874 / -5.036 | — | False |
| fts-lookup / common-desc-none | 1.839 / 1.923 | 1.766 / 2.024 | -0.552 / 9.341 | -3.979 / 5.243 | 2 | False |
| fts-lookup / common-desc-column | 2.017 / 2.185 | 2.207 / 2.156 | 3.794 / 0.507 | 9.404 / -1.326 | — | False |
| fts-lookup / common-desc-deleted | 2.576 / 2.359 | 2.188 / 2.444 | -7.146 / 7.673 | -15.075 / 3.603 | — | False |
| fts-lookup / common-desc-segments | 1.810 / 1.843 | 1.666 / 1.932 | 4.915 / 9.347 | -7.925 / 4.806 | — | False |
| fts-lookup / common-desc-scan | 3.142 / 3.170 | 3.098 / 3.115 | -0.941 / -1.433 | -1.412 / -1.752 | — | False |
| fts-lookup / common-desc-rowid | 1.596 / 1.510 | 1.625 / 1.680 | -1.191 / 4.625 | 1.772 / 11.283 | 1.6 | False |
| fts-lookup / common-rowid-segments | 1.809 / 1.856 | 1.890 / 2.001 | 6.851 / 11.245 | 4.473 / 7.809 | 2 | True |
| fts-lookup / common-rowid-multilevel | 2.212 / 2.259 | 2.153 / 2.266 | -1.030 / 0.387 | -2.697 / 0.284 | — | False |
| fts-lookup / common-desc-multilevel | 2.634 / 2.700 | 2.705 / 2.783 | 4.896 / 4.450 | 2.697 / 3.086 | — | False |
| fts-lookup / common-rowid-no-index | 0.783 / 0.812 | 0.815 / 0.819 | 6.529 / 3.047 | 4.196 / 0.931 | — | False |
| fts-lookup / common-desc-no-index | 2.203 / 2.384 | 2.194 / 2.136 | 6.569 / 6.300 | -0.419 / -10.425 | — | True |
| fts-lookup / cached-desc | 0.469 / 0.486 | 0.463 / 0.477 | 0.648 / -2.215 | -1.256 / -1.903 | — | False |
| fts-lookup / cached-asc | 0.686 / 0.737 | 0.679 / 0.703 | 1.047 / -0.749 | -0.906 / -4.588 | — | False |
| fts-lookup / cached-rowid | 0.607 / 0.642 | 0.605 / 0.626 | 0.208 / -1.705 | -0.341 / -2.499 | — | False |
| fts-lookup / cached-desc-rowid | 0.251 / 0.261 | 0.251 / 0.256 | -0.442 / -2.360 | 0.094 / -2.023 | — | False |
| fts-lookup / cached-column | 0.571 / 0.606 | 0.526 / 0.534 | -8.708 / -9.514 | -7.762 / -11.859 | — | False |
| fts-lookup / cached-prefix | 0.408 / 0.435 | 0.407 / 0.412 | -1.857 / -2.875 | -0.097 / -5.130 | — | False |
| fts-lookup / cached-none | 0.421 / 0.440 | 0.422 / 0.431 | -1.983 / -0.182 | 0.317 / -1.974 | — | False |
| fts-lookup / cached-column-detail | 0.586 / 0.627 | 0.531 / 0.542 | -10.317 / -13.980 | -9.484 / -13.457 | — | False |
| fts-lookup / cached-deleted | 0.463 / 0.489 | 0.461 / 0.466 | -2.290 / -2.538 | -0.574 / -4.661 | — | False |
| fts-lookup / cached-desc-scan | 2.120 / 2.132 | 2.137 / 2.117 | 0.206 / 0.108 | 0.801 / -0.690 | — | False |
| fts-merge / step-1 / WAL/NORMAL | 1.415 / 1.572 | 1.473 / 1.504 | -5.276 / 9.327 | 4.060 / -4.327 | — | False |
| fts-merge / step-16 / WAL/NORMAL | 1.695 / 1.318 | 1.425 / 1.514 | -1.466 / -16.781 | -15.882 / 14.871 | — | False |
| fts-merge / complete-16 / WAL/NORMAL | 2.745 / 2.550 | 2.929 / 2.895 | 1.157 / -6.921 | 6.706 / 13.542 | — | True |
| fts-merge / optimize / WAL/NORMAL | 2.708 / 2.516 | 2.618 / 2.501 | 1.425 / -13.327 | -3.317 / -0.578 | — | False |
| fts-merge / step-none / WAL/NORMAL | 1.587 / 1.456 | 1.540 / 1.522 | 7.107 / -23.641 | -2.929 / 4.491 | — | False |
| fts-merge / step-column / WAL/NORMAL | 1.521 / 1.423 | 1.336 / 1.587 | -12.368 / -16.964 | -12.150 / 11.504 | — | False |
| fts-merge / step-tombstones / WAL/NORMAL | 1.537 / 1.699 | 1.883 / 1.774 | 7.139 / -6.581 | 22.459 / 4.393 | — | False |
| fts-merge / resume-native / WAL/NORMAL | 1.615 / 1.632 | 1.384 / 1.640 | 7.129 / -10.172 | -14.283 / 0.512 | — | False |
| fts-merge / default-inserts-normal / WAL/NORMAL | 4.634 / 4.485 | 4.546 / 4.951 | 2.437 / 5.765 | -1.895 / 10.389 | — | False |
| fts-merge / default-inserts-full / WAL/FULL | 1.717 / 1.537 | 1.423 / 1.517 | 4.681 / -12.902 | -17.142 / -1.350 | — | False |
| fts-merge / crisis-inserts / WAL/NORMAL | 5.211 / 5.625 | 5.607 / 5.838 | -3.529 / -0.060 | 7.602 / 3.798 | — | False |
| parity-functions / math_numeric / prepare | 2.572 / 2.630 | 2.649 / 2.570 | 0.906 / -4.398 | 3.008 / -2.279 | — | False |
| parity-functions / math_numeric / execute | 1.198 / 1.197 | 1.200 / 1.175 | -0.440 / -0.024 | 0.097 / -1.765 | — | False |
| parity-functions / math_transcendental / prepare | 2.579 / 2.572 | 2.647 / 2.546 | 2.409 / -2.617 | 2.655 / -1.003 | — | False |
| parity-functions / math_transcendental / execute | 1.382 / 1.379 | 1.428 / 1.442 | 4.262 / 3.804 | 3.303 / 4.586 | — | False |
| parity-functions / median_unsorted / prepare | 3.978 / 3.913 | 4.125 / 4.025 | 3.011 / 1.937 | 3.715 / 2.860 | — | False |
| parity-functions / median_unsorted / execute | 1.191 / 1.179 | 1.195 / 1.184 | 1.764 / 1.911 | 0.340 / 0.382 | — | False |
| parity-functions / median_table_scan / prepare | 3.128 / 3.033 | 3.149 / 3.055 | -0.384 / -0.864 | 0.663 / 0.736 | — | False |
| parity-functions / median_table_scan / execute | 1.644 / 1.606 | 1.635 / 1.599 | -0.866 / 1.918 | -0.498 / -0.450 | — | False |
| parity-functions / median_covering_filtered / prepare | 3.459 / 3.323 | 3.558 / 3.544 | 1.171 / 2.065 | 2.855 / 6.657 | — | False |
| parity-functions / median_covering_filtered / execute | 2.659 / 2.686 | 2.647 / 2.658 | -0.142 / -0.973 | -0.450 / -1.044 | — | False |
| parity-functions / median_distinct / prepare | 3.623 / 3.599 | 3.725 / 3.722 | -1.246 / -1.414 | 2.811 / 3.409 | — | False |
| parity-functions / median_distinct / execute | 0.903 / 0.915 | 0.900 / 0.837 | 0.421 / -0.788 | -0.366 / -8.595 | — | False |
| parity-functions / median_expression / prepare | 4.562 / 4.430 | 4.504 / 4.620 | -2.414 / -0.873 | -1.270 / 4.291 | — | False |
| parity-functions / median_expression / execute | 1.697 / 1.627 | 1.609 / 1.580 | -1.864 / -2.356 | -5.185 / -2.858 | — | False |
| parity-functions / median_index_range / prepare | 3.187 / 3.121 | 3.432 / 3.312 | 1.050 / 0.654 | 7.688 / 6.114 | — | True |
| parity-functions / median_index_range / execute | 3.561 / 2.878 | 2.763 / 2.784 | -28.987 / -1.643 | -22.398 / -3.272 | — | False |
| parity-functions / aggregate_covering_control / prepare | 4.659 / 4.688 | 4.588 / 4.744 | -1.915 / -1.176 | -1.522 / 1.188 | — | False |
| parity-functions / aggregate_covering_control / execute | 0.950 / 0.874 | 0.945 / 0.886 | -0.022 / 1.947 | -0.555 / 1.450 | — | False |
| parity-functions / percentiles_unsorted / prepare | 4.662 / 4.644 | 4.627 / 4.708 | -0.099 / -1.934 | -0.747 / 1.364 | — | False |
| parity-functions / percentiles_unsorted / execute | 0.603 / 0.605 | 0.603 / 0.609 | -0.075 / 1.529 | 0.087 / 0.809 | — | False |
| parity-functions / percentiles_grouped / prepare | 3.534 / 3.494 | 3.506 / 3.659 | 0.537 / 1.426 | -0.783 / 4.719 | — | False |
| parity-functions / percentiles_grouped / execute | 0.739 / 0.729 | 0.712 / 0.749 | 1.180 / 1.598 | -3.632 / 2.770 | — | False |
| parity-functions / median_sliding_32 / prepare | 1.990 / 1.983 | 2.009 / 2.078 | -0.805 / 0.614 | 0.924 / 4.773 | 2 | False |
| parity-functions / median_sliding_32 / execute | 0.881 / 0.893 | 0.950 / 0.897 | 8.134 / -1.987 | 7.793 / 0.448 | — | False |
| parity-functions / percentiles_sliding_128 / prepare | 2.243 / 2.311 | 2.328 / 2.325 | -0.105 / -2.075 | 3.778 / 0.586 | — | False |
| parity-functions / percentiles_sliding_128 / execute | 0.841 / 0.850 | 0.893 / 0.863 | 5.651 / 0.615 | 6.128 / 1.566 | — | False |
| parity-functions / json_filtered_key / prepare | 6.340 / 6.592 | 6.580 / 6.849 | 1.904 / -1.845 | 3.796 / 3.890 | — | False |
| parity-functions / json_filtered_key / execute | 4.866 / 4.872 | 4.770 / 4.948 | -0.693 / 0.029 | -1.969 / 1.558 | — | False |
| parity-maintenance / backup_same_4096 | 1.189 / 1.071 | 1.139 / 1.234 | 0.013 / -11.300 | -4.232 / 15.207 | 1.2 | False |
| parity-maintenance / backup_1024_to_4096 | 1.125 / 1.082 | 1.187 / 1.144 | 19.946 / -11.012 | 5.561 / 5.757 | — | True |
| parity-maintenance / backup_4096_to_512 | 1.770 / 1.468 | 1.796 / 1.462 | 0.823 / -9.472 | 1.447 / -0.384 | — | False |
| parity-maintenance / vacuum_into_4096 | 2.233 / 2.179 | 2.118 / 2.131 | 0.814 / -16.502 | -5.116 / -2.207 | — | False |
| parity-maintenance / vacuum_into_1024 | 1.921 / 1.844 | 1.965 / 1.907 | 1.953 / -14.261 | 2.269 / 3.442 | — | False |
| parity-maintenance / generated_stored_transfer | 1.642 / 1.559 | 1.536 / 1.554 | 3.200 / -7.955 | -6.475 / -0.319 | — | False |
| parity-maintenance / generated_transfer_resident | 2.686 / 2.467 | 2.578 / 2.718 | -4.859 / -3.776 | -4.029 / 10.154 | — | False |
| parity-maintenance / generated_transfer_narrow | 2.442 / 2.196 | 2.137 / 2.035 | -12.869 / -1.460 | -12.487 / -7.305 | — | False |
| parity-maintenance / generated_transfer_no_index | 1.552 / 1.459 | 1.518 / 1.500 | 2.793 / -10.260 | -2.173 / 2.808 | — | False |
| parity-maintenance / generated_transfer_overflow | 1.696 / 1.783 | 1.661 / 1.800 | 4.990 / -11.922 | -2.040 / 0.956 | — | False |
| parity-maintenance / generated_transfer_nonempty | 1.453 / 1.340 | 1.302 / 1.376 | -0.417 / -8.601 | -10.432 / 2.673 | — | False |
| parity-maintenance / generated_transfer_small_pages | 1.973 / 1.903 | 1.925 / 1.820 | -3.971 / -12.341 | -2.427 / -4.353 | — | False |
