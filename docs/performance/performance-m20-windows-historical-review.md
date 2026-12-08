# M20 windows: every historical engine change

Historical M19 v315 versus the fresh M20 candidate. These are screening flags, not closely paired causal measurements.
Original observations remain unchanged. Follow-up dispositions are in the [completion performance report](performance-m20-provider-completion.md).

| Scenario | Historical ratio | Current ratio | Managed time change % | Ratio change % | Lost threshold passes | Repeated >5% flag |
| --- | ---: | ---: | ---: | ---: | --- | --- |
| m1-codecs / varint_encode_decode | 0.864 / 0.877 | 0.880 / 0.882 | -0.434 / 0.579 | 1.901 / 0.561 | — | False |
| m1-codecs-representative / original_6_7_byte_encode | 0.558 / 0.557 | 0.558 / 0.558 | 0.029 / -0.002 | -0.017 / 0.169 | — | False |
| m1-codecs-representative / original_6_7_byte_decode | 1.337 / 1.338 | 1.338 / 1.337 | 0.206 / -0.083 | 0.134 / -0.078 | — | False |
| m1-codecs-representative / original_6_7_byte_encode_decode | 0.807 / 0.805 | 0.805 / 0.804 | -0.175 / 0.037 | -0.175 / -0.046 | — | False |
| m1-codecs-representative / mixed_1_9_byte_encode | 0.682 / 0.684 | 0.682 / 0.682 | -0.002 / -0.400 | 0.090 / -0.256 | — | False |
| m1-codecs-representative / mixed_1_9_byte_decode | 1.438 / 1.437 | 1.438 / 1.420 | -0.032 / 0.640 | -0.028 / -1.184 | — | False |
| m1-codecs-representative / mixed_1_9_byte_encode_decode | 0.759 / 0.760 | 0.759 / 0.759 | 0.033 / -0.077 | 0.007 / -0.035 | — | False |
| m1-codecs-representative / packed_record_header_encode | 1.075 / 1.075 | 1.075 / 1.076 | 0.121 / -0.247 | -0.009 / 0.155 | — | False |
| m1-codecs-representative / packed_record_header_decode | 2.294 / 2.306 | 2.296 / 2.301 | -0.026 / -0.144 | 0.092 / -0.226 | — | False |
| m1-codecs-representative / packed_record_header_encode_decode | 1.658 / 1.650 | 1.654 / 1.654 | 0.022 / 0.111 | -0.213 / 0.229 | — | False |
| m1-codecs-representative / exact_span_page_edge_encode | 0.640 / 0.641 | 0.639 / 0.639 | -0.074 / -0.233 | -0.123 / -0.196 | — | False |
| m1-codecs-representative / exact_span_page_edge_decode | 1.484 / 1.485 | 1.491 / 1.487 | 0.464 / 0.113 | 0.490 / 0.152 | — | False |
| m1-codecs-representative / exact_span_page_edge_encode_decode | 0.791 / 0.794 | 0.791 / 0.794 | 0.074 / 0.111 | -0.030 / 0.015 | — | False |
| m1-codecs-records / record_numeric_row_encode_owned | 0.528 / 0.538 | 0.532 / 0.535 | -0.935 / -1.443 | 0.668 / -0.564 | — | False |
| m1-codecs-records / record_numeric_row_decode_owned | 0.664 / 0.660 | 0.664 / 0.677 | -0.660 / 2.215 | 0.035 / 2.604 | — | False |
| m1-codecs-records / record_text_blob_row_encode_owned | 0.604 / 0.578 | 0.577 / 0.581 | -4.988 / 0.249 | -4.602 / 0.496 | — | False |
| m1-codecs-records / record_text_blob_row_decode_owned | 0.427 / 0.428 | 0.426 / 0.430 | 0.027 / 1.193 | -0.327 / 0.521 | — | False |
| m1-codecs-records / record_wide_header_encode_owned | 0.782 / 0.861 | 0.745 / 0.847 | 0.440 / -0.922 | -4.712 / -1.641 | — | False |
| m1-codecs-records / record_wide_header_decode_owned | 0.762 / 0.767 | 0.762 / 0.777 | -1.067 / 0.900 | 0.026 / 1.237 | — | False |
| m1-codecs-records / record_wide_numeric_encode_owned | 1.245 / 1.247 | 1.249 / 1.246 | -0.657 / 0.087 | 0.293 / -0.111 | — | False |
| m1-codecs-records / record_wide_numeric_decode_owned | 1.238 / 1.254 | 1.268 / 1.256 | 1.362 / -0.255 | 2.375 / 0.130 | — | False |
| m1-codecs-records / record_wide_alternating_nulls_encode_owned | 1.143 / 1.132 | 1.087 / 1.088 | -3.941 / -2.308 | -4.977 / -3.830 | — | False |
| m1-codecs-records / record_wide_alternating_nulls_decode_owned | 0.339 / 0.346 | 0.336 / 0.334 | 2.205 / -0.597 | -0.697 / -3.444 | — | False |
| m1-codecs-records / record_wide_mixed_numeric_encode_owned | 0.976 / 0.941 | 0.935 / 0.890 | -4.644 / -0.956 | -4.217 / -5.478 | — | False |
| m1-codecs-records / record_wide_mixed_numeric_decode_owned | 0.662 / 0.694 | 0.676 / 0.662 | 2.542 / -3.665 | 2.202 / -4.665 | — | False |
| m1-codecs-records / record_wide_all_nulls_encode_owned | 0.755 / 0.738 | 0.765 / 0.809 | -0.106 / 7.715 | 1.308 / 9.592 | — | False |
| m1-codecs-records / record_wide_all_nulls_decode_owned | 0.690 / 0.692 | 0.692 / 0.690 | 0.736 / 0.101 | 0.252 / -0.260 | — | False |
| m1-codecs-records / record_wide_constants_encode_owned | 0.712 / 0.705 | 0.716 / 0.714 | -0.015 / 0.403 | 0.496 / 1.336 | — | False |
| m1-codecs-records / record_wide_constants_decode_owned | 1.254 / 1.267 | 1.262 / 1.176 | 0.754 / -7.286 | 0.645 / -7.208 | — | False |
| m1-codecs-values / decimal_affinity_utf8 | 0.966 / 0.949 | 0.962 / 0.946 | -0.152 / 0.212 | -0.380 / -0.267 | — | False |
| m1-codecs-values / decimal_affinity_utf16le | 0.903 / 0.889 | 0.912 / 0.893 | 1.225 / -0.020 | 0.980 / 0.463 | — | False |
| m1-codecs-values / integer_affinity_utf8 | 0.925 / 0.909 | 0.909 / 0.896 | -1.864 / 0.056 | -1.744 / -1.354 | — | False |
| m1-codecs-values / integer_affinity_utf16le | 0.967 / 0.967 | 1.007 / 1.008 | 1.822 / 4.273 | 4.156 / 4.199 | 1 | False |
| m1-codecs-values / text_utf8_to_utf16le | 1.130 / 1.151 | 1.174 / 1.126 | 4.229 / -1.646 | 3.878 / -2.130 | — | False |
| m1-codecs-values / text_utf16le_to_utf8 | 0.604 / 0.668 | 0.609 / 0.605 | 1.320 / -0.658 | 0.909 / -9.420 | — | False |
| m1-codecs-values / text_utf16le_ascii_to_utf8 | 0.492 / 0.494 | 0.498 / 0.495 | 1.149 / 0.125 | 1.117 / 0.115 | — | False |
| m1-codecs-values / text_utf16le_short_to_utf8 | 0.959 / 0.933 | 0.952 / 0.958 | 0.799 / 0.942 | -0.777 / 2.630 | — | False |
| m1-codecs-values / text_utf16le_dense_to_utf8 | 1.035 / 1.045 | 1.070 / 1.047 | 2.846 / -0.533 | 3.392 / 0.208 | — | False |
| m1-codecs-values / text_utf16be_to_utf8 | 0.991 / 0.889 | 0.997 / 0.892 | 0.180 / 0.271 | 0.595 / 0.253 | — | False |
| m1-codecs-values / text_utf16be_short_to_utf8 | 0.975 / 0.922 | 0.934 / 0.935 | -0.468 / -0.479 | -4.286 / 1.388 | — | False |
| m1-codecs-values / text_utf16be_ascii_to_utf8 | 0.703 / 0.699 | 0.659 / 0.553 | 1.371 / 1.231 | -6.276 / -20.887 | — | False |
| m1-codecs-values / text_utf16be_dense_to_utf8 | 1.331 / 1.350 | 1.358 / 1.341 | 1.396 / 0.215 | 1.967 / -0.633 | — | False |
| m1-codecs-values / text_utf16be_long_to_utf8 | 0.740 / 0.741 | 0.737 / 0.736 | 1.390 / -0.655 | -0.456 / -0.667 | — | False |
| m1-codecs-values / declared_affinity | 0.465 / 0.464 | 0.467 / 0.467 | 0.205 / 0.552 | 0.382 / 0.587 | — | False |
| m1-codecs-values / declared_affinity_integer | 0.477 / 0.480 | 0.444 / 0.482 | -7.695 / 0.038 | -6.869 / 0.349 | — | False |
| m1-codecs-values / declared_affinity_text | 0.622 / 0.622 | 0.624 / 0.622 | 5.265 / 0.013 | 0.330 / 0.005 | — | False |
| m1-codecs-values / declared_affinity_varchar | 0.589 / 0.603 | 0.602 / 0.590 | 2.024 / -2.090 | 2.188 / -2.058 | — | False |
| m1-codecs-values / declared_affinity_blob | 0.562 / 0.571 | 0.539 / 0.535 | -5.558 / -5.352 | -4.124 / -6.306 | — | False |
| m1-codecs-values / declared_affinity_real | 0.499 / 0.499 | 0.470 / 0.499 | 0.000 / 0.000 | -5.847 / 0.039 | — | False |
| m1-codecs-values / declared_affinity_numeric | 0.817 / 0.825 | 0.794 / 0.826 | -0.663 / 0.202 | -2.778 / 0.194 | — | False |
| m1-codecs-values / declared_affinity_late_int | 0.436 / 0.435 | 0.436 / 0.437 | 0.196 / 0.009 | 0.053 / 0.439 | — | False |
| m1-codecs-values / decimal_signed_utf8 | 1.000 / 0.962 | 1.001 / 0.990 | 0.048 / 1.438 | 0.101 / 2.817 | — | False |
| m1-codecs-values / decimal_whitespace_utf8 | 1.023 / 0.994 | 1.026 / 0.999 | 0.346 / 0.463 | 0.230 / 0.488 | — | False |
| m1-codecs-values / decimal_exponent_utf8 | 0.965 / 0.949 | 0.970 / 0.950 | -0.106 / -0.009 | 0.546 / 0.147 | — | False |
| m1-codecs-values / integer_boundary_utf8 | 1.018 / 1.076 | 1.088 / 1.074 | 1.583 / 0.085 | 6.856 / -0.192 | — | False |
| m1-codecs-values / decimal_long_utf8 | 1.408 / 1.413 | 1.407 / 1.396 | -0.047 / -0.081 | -0.080 / -1.263 | — | False |
| m1-codecs-comparisons / mixed_storage_class_compare | 1.449 / 1.447 | 1.446 / 1.482 | -0.123 / 2.270 | -0.217 / 2.406 | — | False |
| m1-codecs-checksums / wal_checksum_8_little_endian | 4.652 / 4.659 | 4.683 / 4.677 | 0.688 / 0.371 | 0.659 / 0.371 | — | False |
| m1-codecs-checksums / wal_checksum_8_big_endian | 4.682 / 4.693 | 4.716 / 4.704 | 0.503 / 0.168 | 0.737 / 0.246 | — | False |
| m1-codecs-checksums / wal_checksum_24_little_endian | 3.791 / 3.790 | 3.789 / 3.781 | -0.104 / -0.244 | -0.055 / -0.244 | — | False |
| m1-codecs-checksums / wal_checksum_24_big_endian | 3.765 / 3.764 | 3.180 / 3.186 | -0.113 / 0.023 | -15.537 / -15.337 | — | False |
| m1-codecs-checksums / wal_checksum_40_little_endian | 2.783 / 2.783 | 2.775 / 2.781 | -0.286 / -0.102 | -0.306 / -0.098 | — | False |
| m1-codecs-checksums / wal_checksum_40_big_endian | 3.145 / 3.145 | 2.768 / 2.784 | -0.038 / 0.150 | -11.993 / -11.487 | — | False |
| m1-codecs-checksums / wal_checksum_512_little_endian | 1.304 / 1.304 | 1.303 / 1.303 | -0.055 / -0.068 | -0.059 / -0.080 | — | False |
| m1-codecs-checksums / wal_checksum_512_big_endian | 1.237 / 1.238 | 1.262 / 1.264 | -0.079 / -0.008 | 2.027 / 2.054 | — | False |
| m1-codecs-checksums / wal_checksum_4096_little_endian | 0.979 / 0.981 | 0.979 / 0.978 | 0.091 / -0.227 | 0.003 / -0.305 | — | False |
| m1-codecs-checksums / wal_checksum_4096_big_endian | 1.075 / 1.072 | 1.075 / 1.108 | -0.031 / 3.323 | -0.041 / 3.382 | — | False |
| m1-codecs-checksums / wal_checksum_65536_little_endian | 0.949 / 0.959 | 0.950 / 0.978 | 0.143 / 1.977 | 0.137 / 1.985 | — | False |
| m1-codecs-checksums / wal_checksum_65536_big_endian | 1.082 / 1.081 | 1.081 / 1.081 | -0.055 / -0.096 | -0.050 / -0.054 | — | False |
| m2-vfs / warm_pread_4096 | 1.024 / 1.031 | 1.038 / 1.022 | 1.818 / -0.328 | 1.421 / -0.867 | — | False |
| m2-vfs / warm_pwrite_4096 | 1.013 / 1.005 | 1.032 / 1.031 | 0.640 / 2.310 | 1.828 / 2.641 | — | False |
| m2-vfs / file_length | 1.037 / 1.029 | 1.036 / 1.034 | -0.362 / -0.101 | -0.045 / 0.482 | — | False |
| m2-vfs / shared_lock_unlock | 1.108 / 1.100 | 1.116 / 1.111 | -0.059 / 0.556 | 0.744 / 1.062 | — | False |
| m2-vfs / already_held_shared_lock | 4.696 / 4.599 | 4.799 / 4.596 | 2.135 / 0.048 | 2.201 / -0.065 | — | False |
| m2-vfs / shared_owner_churn | 1.135 / 1.144 | 1.138 / 1.145 | 0.242 / 0.747 | 0.271 / 0.071 | — | False |
| m2-vfs / database_already_held_shared_lock | 3.322 / 3.408 | 3.308 / 3.356 | -0.430 / -1.495 | -0.435 / -1.543 | — | False |
| m2-vfs / database_shared_owner_churn | 1.097 / 1.147 | 1.113 / 1.131 | 0.936 / -3.611 | 1.466 / -1.441 | — | False |
| m2-vfs / database_shared_lock_unlock | 1.127 / 1.095 | 1.117 / 1.139 | -1.943 / 0.135 | -0.820 / 4.009 | — | False |
| m3-pager-basic / page1_transaction_commits / NORMAL | 3.353 / 3.319 | 3.262 / 3.328 | 2.439 / 2.003 | -2.738 / 0.275 | — | False |
| m3-pager-basic / page1_transaction_commits / NORMAL / checkpoint inclusive | 2.826 / 2.775 | 2.645 / 2.778 | 4.855 / 4.250 | -6.391 / 0.108 | — | False |
| m3-pager-basic / page1_transaction_commits / FULL | 1.294 / 1.308 | 1.275 / 1.263 | 1.825 / 0.024 | -1.430 / -3.448 | — | False |
| m3-pager-basic / page1_transaction_commits / FULL / checkpoint inclusive | 1.285 / 1.259 | 1.338 / 1.289 | 4.100 / -0.684 | 4.082 / 2.384 | — | False |
| m3-pager-basic / resident_page_pin_read_unpin | 1.880 / 1.883 | 1.970 / 1.929 | 3.040 / 1.836 | 4.826 / 2.438 | — | False |
| m3-savepoints / unchanged_savepoint_rollback / NORMAL | 0.309 / 0.306 | 0.305 / 0.309 | 0.640 / 1.373 | -1.336 / 0.819 | — | False |
| m3-pager / hot_16_pages / native-default | 1.896 / 1.828 | 1.867 / 1.809 | -1.256 / 0.137 | -1.527 / -1.027 | — | False |
| m3-pager / cyclic_64_pages_cache_8 / native-default | 1.040 / 1.039 | 1.044 / 1.049 | 0.460 / 0.558 | 0.361 / 0.959 | — | False |
| m3-pager / hot_16_pages_copy_range / native-default | 1.271 / 1.286 | 1.270 / 1.253 | -0.424 / -1.119 | -0.123 / -2.541 | — | False |
| m3-pager / cyclic_64_pages_cache_8_copy_range / native-default | 1.027 / 1.035 | 1.030 / 1.037 | 0.107 / 2.657 | 0.221 / 0.164 | — | False |
| m3-pager / batch_16_pages / NORMAL / native-default | 1.196 / 1.128 | 1.178 / 1.178 | 2.280 / 4.487 | -1.439 / 4.365 | — | False |
| m3-pager / growing_wal_300_commits / NORMAL / native-default | 2.994 / 2.869 | 3.022 / 2.832 | 0.707 / -0.279 | 0.936 / -1.268 | — | False |
| m3-pager / growing_wal_3000_commits / NORMAL / native-default | 3.201 / 3.191 | 3.149 / 3.142 | 0.304 / 0.997 | -1.601 / -1.520 | — | False |
| m3-pager / batch_16_pages / FULL / native-default | 1.096 / 1.104 | 1.125 / 1.149 | 0.041 / 4.842 | 2.650 / 4.111 | — | False |
| m3-pager / growing_wal_300_commits / FULL / native-default | 1.274 / 1.303 | 1.238 / 1.251 | 0.111 / 1.563 | -2.788 / -3.998 | — | False |
| m3-pager / growing_wal_3000_commits / FULL / native-default | 0.421 / 1.278 | 1.273 / 1.277 | -0.268 / 1.129 | 202.506 / -0.113 | — | False |
| m3-pager / batch_16_pages / FULL / conservative-psow-0 | 1.154 / 1.120 | 1.140 / 1.124 | 0.673 / -0.364 | -1.206 / 0.328 | — | False |
| m3-pager / growing_wal_300_commits / FULL / conservative-psow-0 | 1.262 / 1.266 | 1.258 / 1.270 | 0.887 / 0.578 | -0.279 / 0.285 | — | False |
| m3-pager / growing_wal_3000_commits / FULL / conservative-psow-0 | 1.243 / 1.239 | 1.256 / 1.248 | -0.030 / -0.027 | 1.081 / 0.735 | — | False |
| m4-btree / insert_3000_single_transaction / NORMAL | 1.112 / 1.063 | 1.138 / 1.214 | -1.770 / 2.363 | 2.346 / 14.121 | 1.2 | False |
| m4-btree / insert_3000_single_transaction / FULL | 1.175 / 0.923 | 1.082 / 1.152 | -13.938 / 3.243 | -7.901 / 24.800 | — | False |
| m4-btree / rowid_random_seek_copy_payload | 1.536 / 1.494 | 1.538 / 1.522 | 0.518 / 0.561 | 0.101 / 1.861 | — | False |
| m4-btree / cursor_scan_copy_payload | 2.550 / 2.174 | 2.232 / 2.215 | -13.147 / 0.177 | -12.482 / 1.907 | — | False |
| m4-btree / rowid_random_seek_owned_native_control | 1.089 / 1.129 | 1.105 / 1.080 | 1.496 / -3.906 | 1.511 / -4.329 | — | False |
| m4-btree / cursor_scan_owned_native_control | 0.691 / 0.708 | 0.709 / 0.722 | 1.804 / 0.162 | 2.608 / 1.964 | — | False |
| m4-indexes / integer_index_random_prefix_seek_copy_record | 1.208 / 1.214 | 1.228 / 1.234 | 3.721 / 0.526 | 1.717 / 1.670 | — | False |
| m4-indexes-owned / integer_index_owned_native_control | 0.953 / 1.875 | 0.983 / 0.963 | 2.746 / -47.476 | 3.200 / -48.660 | — | False |
| m5-prepare / aliased_expression / held_read / string | 1.363 / 1.172 | 1.199 / 1.205 | -10.929 / 4.667 | -12.037 / 2.798 | — | False |
| m5-prepare / aliased_expression / held_read / preencoded_utf8 | 1.324 / 1.243 | 1.247 / 1.238 | -5.295 / 2.048 | -5.880 / -0.445 | — | False |
| m5-prepare / aliased_expression / autocommit / string | 1.241 / 1.207 | 1.194 / 1.190 | -4.375 / 0.575 | -3.807 / -1.422 | — | False |
| m5-prepare / aliased_expression / autocommit / preencoded_utf8 | 1.303 / 1.224 | 1.228 / 1.250 | -5.557 / 4.894 | -5.717 / 2.182 | — | False |
| m5-prepare / unaliased_expression / held_read / string | 1.176 / 1.141 | 1.144 / 1.148 | -2.533 / 2.466 | -2.736 / 0.683 | — | False |
| m5-prepare / unaliased_expression / held_read / preencoded_utf8 | 1.257 / 1.162 | 1.179 / 1.203 | -5.963 / 3.830 | -6.228 / 3.522 | — | False |
| m5-prepare / unaliased_expression / autocommit / string | 1.181 / 1.106 | 1.144 / 1.154 | -2.904 / 4.381 | -3.121 / 4.334 | — | False |
| m5-prepare / unaliased_expression / autocommit / preencoded_utf8 | 1.214 / 1.170 | 1.178 / 1.212 | -2.751 / 4.421 | -2.952 / 3.633 | — | False |
| m5-prepare / table_point_query / held_read / string | 2.087 / 1.950 | 1.977 / 1.987 | -6.768 / 2.040 | -5.301 / 1.913 | — | False |
| m5-prepare / table_point_query / held_read / preencoded_utf8 | 2.105 / 1.958 | 1.925 / 2.046 | -8.862 / 0.240 | -8.544 / 4.490 | — | False |
| m5-prepare / table_point_query / autocommit / string | 1.892 / 1.977 | 2.390 / 1.982 | 25.995 / -0.416 | 26.343 / 0.284 | 2 | False |
| m5-prepare / table_point_query / autocommit / preencoded_utf8 | 2.075 / 1.925 | 2.067 / 2.080 | -1.534 / 7.815 | -0.370 / 8.044 | — | False |
| m5-prepare / wide_projection_16 / held_read / string | 1.398 / 1.395 | 1.418 / 1.388 | 1.056 / -0.775 | 1.435 / -0.505 | — | False |
| m5-prepare / wide_projection_16 / held_read / preencoded_utf8 | 1.444 / 1.408 | 1.422 / 1.414 | -1.457 / -0.207 | -1.577 / 0.431 | — | False |
| m5-prepare / wide_projection_16 / autocommit / string | 1.406 / 1.396 | 1.421 / 1.400 | -0.031 / 0.115 | 1.017 / 0.287 | — | False |
| m5-prepare / wide_projection_16 / autocommit / preencoded_utf8 | 1.413 / 1.244 | 1.429 / 1.405 | -0.921 / 0.640 | 1.130 / 12.964 | — | False |
| m5-prepare / named_projection_16 / held_read / string | 1.375 / 1.361 | 1.374 / 1.349 | -0.138 / -0.307 | -0.064 / -0.831 | — | False |
| m5-prepare / named_projection_16 / held_read / preencoded_utf8 | 1.384 / 1.384 | 1.392 / 1.375 | 0.331 / -0.197 | 0.613 / -0.642 | — | False |
| m5-prepare / named_projection_16 / autocommit / string | 1.369 / 1.378 | 1.348 / 1.350 | -1.132 / -0.978 | -1.517 / -2.084 | — | False |
| m5-prepare / named_projection_16 / autocommit / preencoded_utf8 | 1.377 / 1.399 | 1.385 / 1.369 | 0.281 / -2.006 | 0.594 / -2.189 | — | False |
| m5-prepare / named_projection_64 / held_read / string | 0.627 / 0.626 | 0.629 / 0.623 | -1.020 / -0.821 | 0.345 / -0.432 | — | False |
| m5-prepare / named_projection_64 / held_read / preencoded_utf8 | 0.655 / 0.634 | 0.638 / 0.632 | -3.611 / -0.814 | -2.638 / -0.271 | — | False |
| m5-prepare / named_projection_64 / autocommit / string | 0.634 / 0.628 | 0.635 / 0.626 | -0.509 / -0.917 | 0.050 / -0.327 | — | False |
| m5-prepare / named_projection_64 / autocommit / preencoded_utf8 | 0.636 / 0.635 | 0.644 / 0.640 | 0.242 / -0.750 | 1.290 / 0.756 | — | False |
| m5-prepare / table_query_24_indexes / held_read / string | 1.377 / 1.400 | 1.365 / 1.382 | -0.904 / -0.301 | -0.889 / -1.250 | — | False |
| m5-prepare / table_query_24_indexes / held_read / preencoded_utf8 | 1.503 / 1.155 | 1.912 / 1.353 | 23.745 / -10.094 | 27.212 / 17.156 | 1.6 | True |
| m5-prepare / table_query_24_indexes / autocommit / string | 1.394 / 1.539 | 1.485 / 1.535 | 7.531 / -2.449 | 6.539 / -0.271 | — | False |
| m5-prepare / table_query_24_indexes / autocommit / preencoded_utf8 | 1.537 / 1.573 | 1.426 / 1.510 | -7.639 / -2.319 | -7.217 / -4.054 | — | False |
| m5-prepare / first_statement_long_tail / held_read / string | 1.372 / 1.334 | 1.347 / 1.351 | -3.182 / 2.185 | -1.839 / 1.251 | — | False |
| m5-prepare / first_statement_long_tail / held_read / preencoded_utf8 | 1.397 / 1.329 | 1.352 / 1.358 | -3.426 / 3.760 | -3.230 / 2.224 | — | False |
| m5-prepare / first_statement_long_tail / autocommit / string | 1.527 / 1.446 | 1.454 / 1.493 | -3.819 / 2.809 | -4.752 / 3.270 | — | False |
| m5-prepare / first_statement_long_tail / autocommit / preencoded_utf8 | 1.399 / 1.338 | 1.343 / 1.345 | -3.286 / 2.452 | -3.989 / 0.515 | — | False |
| m5-prepare / first_statement_late_unicode_tail / held_read / string | 1.521 / 1.450 | 1.471 / 1.519 | -3.016 / 2.592 | -3.291 / 4.794 | — | False |
| m5-prepare / first_statement_late_unicode_tail / held_read / preencoded_utf8 | 1.384 / 1.338 | 1.331 / 1.400 | -4.119 / 2.549 | -3.808 / 4.629 | — | False |
| m5-prepare / first_statement_late_unicode_tail / autocommit / string | 1.536 / 1.451 | 1.511 / 1.511 | -1.916 / 3.495 | -1.594 / 4.128 | — | False |
| m5-prepare / first_statement_late_unicode_tail / autocommit / preencoded_utf8 | 1.397 / 1.328 | 1.345 / 1.369 | -3.435 / 1.886 | -3.788 / 3.094 | — | False |
| m5-prepare / first_statement_long_tail_read_sql / held_read / string / full SQL materialized | 1.498 / 1.443 | 1.477 / 1.516 | -3.024 / 3.942 | -1.404 / 5.086 | — | False |
| m5-prepare / first_statement_long_tail_read_sql / held_read / preencoded_utf8 / full SQL materialized | 1.390 / 1.346 | 1.357 / 1.394 | -3.030 / 3.019 | -2.358 / 3.609 | — | False |
| m5-prepare / first_statement_long_tail_read_sql / autocommit / string / full SQL materialized | 1.501 / 1.456 | 1.460 / 1.470 | -4.427 / 2.438 | -2.674 / 0.956 | — | False |
| m5-prepare / first_statement_long_tail_read_sql / autocommit / preencoded_utf8 / full SQL materialized | 1.374 / 1.331 | 1.336 / 1.402 | -4.240 / 6.047 | -2.805 / 5.322 | — | False |
| m5-prepare / first_statement_quoted_semicolon_tail / held_read / string | 1.849 / 1.744 | 1.806 / 1.645 | -3.607 / 1.813 | -2.359 / -5.694 | — | False |
| m5-prepare / first_statement_quoted_semicolon_tail / held_read / preencoded_utf8 | 1.684 / 1.635 | 1.673 / 1.675 | -1.753 / -0.813 | -0.682 / 2.478 | — | False |
| m5-prepare / first_statement_quoted_semicolon_tail / autocommit / string | 1.894 / 1.772 | 1.843 / 1.862 | -3.043 / 0.621 | -2.658 / 5.068 | — | False |
| m5-prepare / first_statement_quoted_semicolon_tail / autocommit / preencoded_utf8 | 1.679 / 1.647 | 1.674 / 1.666 | -1.556 / -2.789 | -0.310 / 1.187 | — | False |
| m6-execution / prepared_expression_held_read | 1.722 / 1.656 | 1.759 / 1.750 | 1.162 / 0.604 | 2.129 / 5.646 | — | False |
| m6-execution / prepared_expression_autocommit | 1.741 / 1.683 | 1.721 / 1.716 | -0.530 / -0.482 | -1.146 / 1.990 | — | False |
| m6-execution / prepared_primary_key_lookup | 1.482 / 1.488 | 1.478 / 1.470 | -0.069 / 0.322 | -0.312 / -1.198 | — | False |
| m6-execution / prepared_narrow_scan_ordered | 1.226 / 1.212 | 1.241 / 1.226 | 0.479 / 1.652 | 1.187 / 1.125 | — | False |
| m6-execution / prepared_narrow_scan_unordered | 1.241 / 1.199 | 1.220 / 1.232 | 0.775 / 0.000 | -1.727 / 2.817 | — | False |
| m6-execution / prepared_wide_projection_scan_unordered | 0.973 / 0.842 | 0.957 / 0.938 | -1.571 / -0.235 | -1.604 / 11.407 | — | False |
| m6-execution / sparse_parameter_name_and_index | 0.500 / 0.500 | 0.497 / 0.500 | 0.000 / 0.000 | -0.525 / 0.000 | — | False |
| m7-dml / strict_checked_generated_unique_insert / NORMAL | 1.999 / 1.993 | 1.996 / 2.039 | 0.075 / 2.290 | -0.134 / 2.290 | 2 | False |
| m7-dml / after_insert_trigger_audit / NORMAL | 1.916 / 1.914 | 1.897 / 1.898 | -0.982 / -0.196 | -1.010 / -0.855 | — | False |
| m7-dml / indexed_update_same_rowid / NORMAL | 1.802 / 1.893 | 1.827 / 1.456 | -0.190 / 0.156 | 1.414 / -23.082 | — | False |
| m7-dml / indexed_update_changed_rowid / NORMAL | 1.754 / 1.864 | 1.869 / 1.855 | 3.877 / 0.611 | 6.573 / -0.500 | — | False |
| m7-dml / foreign_key_parent_lookup_insert / NORMAL | 1.701 / 1.772 | 1.745 / 1.731 | 3.556 / 0.345 | 2.621 / -2.300 | — | False |
| m7-dml / indexed_update_interior_pages / NORMAL | 1.409 / 1.429 | 1.406 / 1.220 | -0.300 / 1.136 | -0.263 / -14.618 | — | False |
| m7-dml / indexed_update_moving_rowids / NORMAL | 1.606 / 1.649 | 1.626 / 1.392 | 0.285 / 1.280 | 1.210 / -15.591 | — | False |
| m7-dml / indexed_update_all_values_changed / NORMAL | 1.972 / 2.016 | 1.980 / 1.572 | -0.165 / 2.242 | 0.407 / -22.021 | — | False |
| m7-dml / indexed_update_interior_all_values_changed / NORMAL | 1.838 / 1.880 | 1.826 / 1.599 | -0.233 / 1.002 | -0.702 / -14.915 | — | False |
| m7-dml / update_with_unaffected_index / NORMAL | 2.356 / 2.432 | 2.437 / 2.505 | 0.472 / 2.989 | 3.427 / 2.989 | — | False |
| m7-dml-long / indexed_update_same_rowid / NORMAL | 1.870 / 1.857 | 1.941 / 1.886 | 3.265 / -0.046 | 3.793 / 1.604 | — | False |
| m7-dml-long / indexed_update_changed_rowid / NORMAL | 1.848 / 1.842 | 1.873 / 1.865 | 2.222 / 2.834 | 1.395 / 1.265 | — | False |
| m7-dml-long / indexed_update_interior_pages / NORMAL | 1.743 / 1.686 | 1.723 / 1.710 | -1.120 / 1.058 | -1.120 / 1.447 | — | False |
| m7-dml-long / indexed_update_moving_rowids / NORMAL | 1.539 / 1.501 | 1.494 / 1.512 | -1.028 / 0.975 | -2.922 / 0.752 | — | False |
| m7-dml-long / indexed_update_all_values_changed / NORMAL | 1.897 / 1.862 | 1.944 / 1.903 | 2.383 / 0.550 | 2.474 / 2.176 | — | False |
| m7-dml-long / indexed_update_interior_all_values_changed / NORMAL | 1.750 / 1.740 | 1.769 / 1.723 | 1.053 / -0.533 | 1.098 / -0.949 | — | False |
| m7-dml-long / update_with_unaffected_index / NORMAL | 2.693 / 2.601 | 2.696 / 2.718 | 1.173 / 1.149 | 0.144 / 4.518 | — | False |
| m7-maintenance / blob_write_32_bytes_in_64k / NORMAL | 0.975 / 1.015 | 0.920 / 0.963 | -4.153 / -4.878 | -5.623 / -5.172 | — | False |
| m7-maintenance / add_nullable_column_128_rows / NORMAL | 1.341 / 1.312 | 1.254 / 1.231 | -6.214 / -2.820 | -6.522 / -6.240 | — | False |
| m7-maintenance / add_nullable_column_1000_rows / NORMAL | 0.968 / 1.003 | 1.041 / 0.953 | 4.695 / 1.538 | 7.617 / -4.979 | — | False |
| m7-maintenance / create_index_with_two_existing_indexes / NORMAL | 1.500 / 1.560 | 1.521 / 1.549 | 0.286 / 3.238 | 1.417 / -0.739 | — | False |
| m7-maintenance / create_index_shuffled_keys / NORMAL | 1.475 / 1.463 | 1.491 / 1.468 | 0.473 / 1.884 | 1.107 / 0.324 | — | False |
| sql / prepare_finalize / NORMAL | 1.174 / 1.179 | 1.216 / 1.172 | 0.771 / -0.699 | 3.547 / -0.557 | 1.2 | False |
| sql / prepared_primary_key_lookup / NORMAL | 1.343 / 1.338 | 1.347 / 1.347 | -0.853 / -0.559 | 0.237 / 0.659 | — | False |
| sql / batched_insert / NORMAL | 1.126 / 1.182 | 1.212 / 1.198 | 11.334 / 3.810 | 7.620 / 1.328 | 1.2 | False |
| sql / batched_insert / FULL | 1.214 / 1.152 | 1.109 / 1.170 | 1.087 / 3.286 | -8.592 / 1.510 | — | False |
| sql / single_insert_commits / NORMAL | 1.898 / 1.894 | 1.780 / 1.916 | 0.121 / 6.772 | -6.223 / 1.167 | — | False |
| sql / single_insert_commits / FULL | 1.236 / 1.164 | 1.199 / 1.191 | -2.796 / 4.734 | -3.029 / 2.302 | — | False |
| queries / scan / prepare | 2.134 / 2.100 | 2.150 / 2.137 | -1.250 / 0.072 | 0.747 / 1.775 | — | False |
| queries / scan / execute | 1.161 / 1.154 | 1.238 / 1.147 | 6.806 / -0.006 | 6.671 / -0.625 | 1.2 | False |
| queries / aggregate / prepare | 2.504 / 2.624 | 2.588 / 2.548 | 3.772 / -2.764 | 3.332 / -2.901 | — | False |
| queries / aggregate / execute | 1.831 / 1.880 | 1.887 / 1.913 | -1.169 / -0.563 | 3.103 / 1.735 | — | False |
| queries / sort_top100 / prepare | 1.955 / 2.010 | 2.001 / 1.971 | 1.365 / -1.117 | 2.354 / -1.917 | — | False |
| queries / sort_top100 / execute | 2.268 / 2.219 | 2.235 / 2.264 | 0.435 / 0.134 | -1.451 / 2.059 | — | False |
| queries / join / prepare | 3.664 / 3.655 | 3.683 / 3.682 | 1.413 / 0.164 | 0.525 / 0.735 | — | False |
| queries / join / execute | 3.758 / 3.764 | 3.721 / 3.902 | -0.829 / 2.157 | -0.991 / 3.665 | — | False |
| queries / left_join / prepare | 2.689 / 2.729 | 2.757 / 2.736 | 2.529 / 0.581 | 2.506 / 0.272 | — | False |
| queries / left_join / execute | 3.096 / 3.119 | 3.217 / 3.200 | 1.173 / 1.911 | 3.916 / 2.590 | — | False |
| queries / full_join / prepare | 2.148 / 2.188 | 2.144 / 2.134 | 1.407 / -0.718 | -0.192 / -2.465 | — | False |
| queries / full_join / execute | 1.145 / 1.166 | 1.151 / 1.155 | 0.930 / 1.243 | 0.470 / -0.925 | — | False |
| queries / distinct_collation / prepare | 2.041 / 2.073 | 2.102 / 2.054 | 2.471 / -0.673 | 2.972 / -0.914 | — | False |
| queries / distinct_collation / execute | 0.932 / 0.924 | 0.920 / 0.933 | -1.019 / 1.984 | -1.301 / 0.963 | — | False |
| queries / covering_range / prepare | 2.210 / 2.233 | 2.263 / 2.215 | 1.985 / -1.682 | 2.402 / -0.770 | — | False |
| queries / covering_range / execute | 2.418 / 2.472 | 2.392 / 2.365 | 0.422 / -1.867 | -1.092 / -4.321 | — | False |
| queries / expression_index / prepare | 2.220 / 2.231 | 2.255 / 2.237 | 0.800 / -0.590 | 1.573 / 0.259 | — | False |
| queries / expression_index / execute | 2.259 / 2.249 | 2.295 / 2.312 | 1.078 / 1.382 | 1.608 / 2.803 | — | False |
| queries / partial_index / prepare | 2.372 / 2.402 | 2.399 / 2.390 | 1.521 / 0.309 | 1.121 / -0.534 | — | False |
| queries / partial_index / execute | 2.404 / 2.560 | 2.374 / 2.370 | -0.416 / -7.144 | -1.257 / -7.423 | — | False |
| queries / or_in / prepare | 1.995 / 2.059 | 1.996 / 1.979 | 0.354 / -3.068 | 0.042 / -3.890 | — | False |
| queries / or_in / execute | 2.610 / 2.573 | 2.626 / 2.606 | 0.953 / 1.272 | 0.630 / 1.272 | — | False |
| queries / correlated_subquery / prepare | 2.760 / 2.765 | 2.729 / 2.792 | 0.420 / 0.949 | -1.121 / 0.967 | — | False |
| queries / correlated_subquery / execute | 2.241 / 2.332 | 2.330 / 2.374 | 1.595 / 2.266 | 3.962 / 1.799 | — | False |
| queries / derived_table / prepare | 2.587 / 2.560 | 2.619 / 2.566 | -0.005 / 0.302 | 1.238 / 0.205 | — | False |
| queries / derived_table / execute | 3.083 / 2.555 | 2.651 / 2.607 | -14.531 / -0.918 | -13.994 / 2.023 | — | False |
| queries / union_all / prepare | 2.827 / 2.817 | 2.839 / 2.815 | 0.392 / -0.174 | 0.417 / -0.076 | — | False |
| queries / union_all / execute | 3.508 / 3.492 | 3.437 / 3.543 | -1.636 / -1.375 | -2.037 / 1.466 | — | False |
| queries / intersect / prepare | 2.340 / 2.402 | 2.382 / 2.350 | 0.956 / -2.640 | 1.790 / -2.175 | — | False |
| queries / intersect / execute | 0.483 / 0.478 | 0.475 / 0.482 | -1.126 / 0.499 | -1.561 / 0.946 | — | False |
| queries / cte_materialized / prepare | 2.043 / 2.151 | 2.026 / 1.986 | 0.705 / -6.826 | -0.813 / -7.678 | — | False |
| queries / cte_materialized / execute | 1.895 / 2.233 | 1.934 / 1.885 | 0.578 / -17.147 | 2.058 / -15.568 | — | False |
| queries / recursive_cte / prepare | 2.606 / 2.674 | 2.633 / 2.634 | 0.099 / -0.972 | 1.044 / -1.488 | — | False |
| queries / recursive_cte / execute | 1.307 / 1.331 | 1.356 / 1.357 | 3.170 / 2.868 | 3.771 / 1.987 | — | False |
| queries / window_rank / prepare | 1.290 / 1.324 | 1.314 / 1.344 | -1.329 / 1.375 | 1.853 / 1.464 | — | False |
| queries / window_rank / execute | 1.345 / 1.357 | 1.333 / 1.333 | 0.667 / -1.549 | -0.874 / -1.800 | — | False |
| queries / window_frame / prepare | 1.413 / 1.409 | 1.443 / 1.487 | 4.583 / 6.084 | 2.115 / 5.541 | — | False |
| queries / window_frame / execute | 1.067 / 1.027 | 1.099 / 1.126 | 2.281 / 9.825 | 3.009 / 9.568 | — | False |
| builtins / core_text / prepare | 2.098 / 1.960 | 1.808 / 2.026 | -5.652 / 1.182 | -13.818 / 3.362 | — | False |
| builtins / core_text / execute | 1.607 / 1.544 | 1.521 / 1.641 | -5.450 / 6.779 | -5.374 / 6.311 | — | False |
| builtins / core_numeric / prepare | 2.056 / 1.984 | 1.854 / 2.040 | -1.810 / 2.528 | -9.826 / 2.854 | — | False |
| builtins / core_numeric / execute | 1.249 / 1.233 | 1.145 / 1.217 | -3.257 / -1.221 | -8.271 / -1.293 | — | False |
| builtins / concat / prepare | 1.846 / 1.797 | 1.744 / 1.809 | -0.255 / -0.103 | -5.536 / 0.671 | — | False |
| builtins / concat / execute | 1.567 / 1.617 | 1.644 / 1.692 | 2.670 / 4.591 | 4.887 / 4.617 | — | False |
| builtins / unicode / prepare | 2.055 / 1.995 | 1.914 / 2.035 | 1.162 / 2.279 | -6.832 / 2.014 | — | False |
| builtins / unicode / execute | 1.781 / 1.823 | 1.684 / 1.960 | 0.201 / 8.051 | -5.470 / 7.539 | — | False |
| builtins / format_integer / prepare | 1.888 / 1.855 | 1.741 / 1.859 | -0.337 / 0.194 | -7.783 / 0.227 | — | False |
| builtins / format_integer / execute | 2.029 / 2.017 | 2.049 / 2.175 | 1.257 / 7.086 | 0.981 / 7.842 | — | False |
| builtins / format_real / prepare | 1.781 / 1.745 | 1.615 / 1.763 | -0.685 / 0.495 | -9.323 / 1.058 | — | False |
| builtins / format_real / execute | 2.171 / 2.170 | 2.154 / 2.187 | -0.149 / -0.341 | -0.795 / 0.776 | — | False |
| builtins / date_parse / prepare | 1.739 / 1.673 | 1.547 / 1.695 | -2.976 / 0.846 | -11.049 / 1.302 | — | False |
| builtins / date_parse / execute | 1.865 / 1.880 | 1.785 / 1.809 | -3.405 / -3.516 | -4.259 / -3.763 | — | False |
| builtins / date_format / prepare | 1.708 / 1.664 | 1.558 / 1.725 | -1.137 / 0.855 | -8.798 / 3.665 | — | False |
| builtins / date_format / execute | 1.218 / 1.222 | 1.211 / 1.215 | 1.454 / 1.327 | -0.597 / -0.568 | — | False |
| builtins / date_diff / prepare | 1.746 / 1.702 | 1.617 / 1.702 | 0.529 / -0.532 | -7.429 / 0.047 | — | False |
| builtins / date_diff / execute | 1.895 / 1.909 | 3.083 / 1.896 | 61.521 / -0.036 | 62.710 / -0.689 | 2 | False |
| builtins / json_text_extract / prepare | 1.827 / 1.780 | 1.665 / 1.798 | -1.746 / 0.394 | -8.867 / 1.047 | — | False |
| builtins / json_text_extract / execute | 2.241 / 2.279 | 2.270 / 2.236 | 0.684 / -1.786 | 1.269 / -1.883 | — | False |
| builtins / jsonb_extract / prepare | 1.856 / 1.829 | 1.701 / 1.860 | -0.848 / 0.198 | -8.370 / 1.670 | — | False |
| builtins / jsonb_extract / execute | 2.126 / 2.180 | 2.105 / 2.095 | -1.665 / -4.290 | -0.990 / -3.928 | — | False |
| builtins / json_operators / prepare | 1.642 / 1.605 | 1.489 / 1.631 | -1.346 / 0.095 | -9.337 / 1.614 | — | False |
| builtins / json_operators / execute | 2.215 / 2.223 | 2.246 / 2.200 | 1.722 / -1.221 | 1.382 / -1.010 | — | False |
| builtins / json_construct / prepare | 1.860 / 1.837 | 1.739 / 1.851 | -0.740 / -0.947 | -6.528 / 0.756 | — | False |
| builtins / json_construct / execute | 2.168 / 2.046 | 2.145 / 2.055 | -0.849 / -0.162 | -1.042 / 0.408 | — | False |
| builtins / jsonb_construct / prepare | 1.814 / 1.732 | 1.710 / 1.804 | -0.430 / 0.070 | -5.702 / 4.117 | — | False |
| builtins / jsonb_construct / execute | 1.520 / 1.555 | 1.659 / 1.627 | -0.694 / -2.145 | 9.138 / 4.674 | 1.6 | False |
| builtins / json_validate / prepare | 1.945 / 1.856 | 1.742 / 1.951 | -1.810 / 1.833 | -10.469 / 5.095 | — | False |
| builtins / json_validate / execute | 1.955 / 1.954 | 1.952 / 1.935 | -1.340 / -0.166 | -0.127 / -0.975 | — | False |
| builtins / json5 / prepare | 1.767 / 1.710 | 1.655 / 1.762 | 1.653 / 0.846 | -6.328 / 3.043 | — | False |
| builtins / json5 / execute | 1.710 / 1.745 | 1.710 / 1.727 | -0.360 / 0.434 | -0.032 / -1.070 | — | False |
| builtins / json_mutate / prepare | 1.952 / 1.893 | 1.770 / 1.942 | -1.371 / 0.295 | -9.290 / 2.611 | — | False |
| builtins / json_mutate / execute | 2.340 / 2.312 | 2.344 / 2.302 | -0.219 / -0.478 | 0.156 / -0.412 | — | False |
| builtins / jsonb_mutate / prepare | 1.928 / 1.857 | 1.766 / 1.893 | -1.046 / 0.117 | -8.368 / 1.906 | — | False |
| builtins / jsonb_mutate / execute | 2.239 / 2.208 | 2.261 / 2.166 | 0.971 / -0.452 | 1.012 / -1.920 | — | False |
| builtins / json_patch / prepare | 1.936 / 1.857 | 1.745 / 1.908 | -1.998 / 0.770 | -9.886 / 2.727 | — | False |
| builtins / json_patch / execute | 2.500 / 2.417 | 2.447 / 2.436 | -2.224 / 0.020 | -2.104 / 0.781 | — | False |
| builtins / json_insert_array / prepare | 1.824 / 1.787 | 1.691 / 1.852 | -0.189 / 1.793 | -7.286 / 3.628 | — | False |
| builtins / json_insert_array / execute | 2.181 / 2.218 | 2.231 / 2.166 | 2.025 / -2.859 | 2.327 / -2.325 | — | False |
| builtins / json_pretty / prepare | 2.610 / 2.467 | 2.449 / 2.632 | 0.760 / 3.111 | -6.177 / 6.714 | — | False |
| builtins / json_pretty / execute | 2.511 / 2.491 | 2.534 / 2.531 | 0.999 / 1.124 | 0.921 / 1.593 | — | False |
| builtins / json_aggregate / prepare | 2.296 / 2.187 | 2.139 / 2.333 | -2.312 / 3.458 | -6.845 / 6.682 | — | False |
| builtins / json_aggregate / execute | 1.761 / 1.903 | 1.730 / 1.729 | -1.108 / -10.167 | -1.763 / -9.115 | — | False |
| builtins / jsonb_aggregate / prepare | 2.361 / 2.297 | 2.270 / 2.371 | 1.142 / 0.834 | -3.830 / 3.228 | — | False |
| builtins / jsonb_aggregate / execute | 1.879 / 1.896 | 1.849 / 1.848 | -1.004 / -2.602 | -1.604 / -2.536 | — | False |
| builtins / json_window / prepare | 1.419 / 1.371 | 1.381 / 1.440 | -0.453 / 2.062 | -2.671 / 5.005 | — | False |
| builtins / json_window / execute | 1.344 / 1.376 | 1.357 / 1.431 | 1.174 / 0.948 | 0.975 / 4.011 | — | False |
| builtins / json_each / prepare | 4.264 / 4.184 | 3.975 / 4.392 | 1.689 / 3.849 | -6.775 / 4.970 | — | False |
| builtins / json_each / execute | 3.498 / 3.453 | 3.569 / 3.618 | 1.881 / 4.856 | 2.026 / 4.757 | — | False |
| builtins / json_tree / prepare | 4.151 / 4.091 | 3.965 / 4.328 | 4.018 / 4.324 | -4.467 / 5.784 | — | False |
| builtins / json_tree / execute | 1.914 / 1.960 | 1.879 / 2.064 | -1.446 / 2.079 | -1.824 / 5.288 | 2 | False |
| builtins / jsonb_each / prepare | 3.443 / 3.421 | 3.237 / 3.451 | 2.539 / -1.811 | -6.001 / 0.857 | — | False |
| builtins / jsonb_each / execute | 3.763 / 3.675 | 3.872 / 3.872 | 5.594 / 2.721 | 2.887 / 5.355 | — | False |
| builtins / jsonb_tree / prepare | 3.424 / 3.416 | 3.178 / 3.429 | 2.189 / -1.738 | -7.191 / 0.383 | — | False |
| builtins / jsonb_tree / execute | 2.723 / 2.708 | 2.844 / 2.721 | 2.825 / 5.114 | 4.431 / 0.476 | — | False |
| builtins / pragma_tables / prepare | 2.325 / 2.314 | 2.163 / 2.356 | 1.678 / 0.572 | -6.976 / 1.803 | — | False |
| builtins / pragma_tables / execute | 1.491 / 1.573 | 1.575 / 1.549 | 6.202 / 0.743 | 5.591 / -1.559 | — | False |
| builtins / pragma_indexes / prepare | 2.965 / 2.884 | 2.771 / 2.966 | 2.211 / 1.129 | -6.530 / 2.815 | — | False |
| builtins / pragma_indexes / execute | 1.691 / 1.671 | 1.695 / 1.699 | 1.434 / -2.422 | 0.219 / 1.693 | — | False |
| api / scalar_callback | 2.493 / 2.433 | 2.422 / 2.404 | 0.074 / -0.815 | -2.846 / -1.191 | — | False |
| api / aggregate_callback | 2.440 / 2.428 | 2.428 / 2.437 | -0.650 / -0.616 | -0.477 / 0.368 | — | False |
| api / window_callback | 1.214 / 1.206 | 1.245 / 1.208 | 2.013 / 0.960 | 2.579 / 0.112 | — | False |
| api / custom_collation_sort | 2.162 / 2.145 | 2.274 / 2.162 | 4.347 / 0.440 | 5.205 / 0.768 | — | False |
| api / bind_and_columns | 1.672 / 1.659 | 1.628 / 1.676 | -0.411 / 0.294 | -2.678 / 0.989 | — | False |
| api / column_metadata | 0.481 / 0.478 | 0.484 / 0.487 | -1.123 / 2.025 | 0.689 / 1.994 | — | False |
| api / trace_scan | 1.481 / 1.442 | 1.444 / 1.362 | -2.157 / -0.774 | -2.515 / -5.507 | — | False |
| api / progress_scan | 1.254 / 1.261 | 1.262 / 1.207 | 0.494 / 0.288 | 0.671 / -4.301 | — | False |
| api / client_data | 2.024 / 2.015 | 2.061 / 2.012 | 1.830 / -0.120 | 1.830 / -0.150 | — | False |
| api / format_helper | 2.066 / 2.144 | 2.108 / 2.050 | 0.780 / 4.493 | 2.032 / -4.415 | — | False |
| api / custom_collation_distinct | 1.874 / 1.843 | 1.817 / 1.785 | -2.090 / -1.740 | -3.034 / -3.172 | — | False |
| api / scalar_callback_scan | 2.902 / 2.529 | 2.492 / 2.542 | -10.562 / -0.317 | -14.121 / 0.520 | — | False |
| api / multiple_window_callbacks | 1.077 / 1.083 | 1.110 / 1.042 | 2.986 / -2.938 | 2.978 / -3.869 | — | False |
| api / custom_collation_partitions | 1.537 / 1.495 | 1.486 / 1.394 | 1.269 / -1.681 | -3.302 / -6.731 | — | False |
| extensions / rtree / range / memory / one batch transaction | 1.780 / 1.755 | 1.919 / 1.819 | 5.327 / 0.144 | 7.787 / 3.648 | — | False |
| extensions / rtree / point / memory / one batch transaction | 2.078 / 2.078 | 2.132 / 2.144 | -0.117 / -1.212 | 2.583 / 3.197 | — | False |
| extensions / rtree / update / memory / one batch transaction | 0.807 / 0.738 | 0.772 / 0.771 | -6.275 / 3.025 | -4.316 / 4.547 | — | False |
| extensions / rtree / update-changing / memory / one batch transaction | 1.825 / 1.788 | 1.868 / 1.779 | 2.891 / -0.849 | 2.332 / -0.468 | — | False |
| extensions / rtree / insert / memory / one batch transaction | 1.999 / 1.915 | 1.937 / 1.938 | -1.134 / 1.948 | -3.109 / 1.184 | — | False |
| extensions / rtree / delete / memory / one batch transaction | 2.176 / 2.124 | 2.195 / 2.139 | 1.969 / 0.811 | 0.893 / 0.688 | — | False |
| extensions / rtree / wal-update-batch / WAL/NORMAL / one batch transaction | 1.903 / 1.829 | 1.854 / 1.867 | -3.883 / 1.268 | -2.589 / 2.100 | — | False |
| extensions / rtree / wal-update-commits / WAL/NORMAL / one commit per operation | 2.565 / 2.408 | 2.535 / 2.576 | 0.726 / 1.728 | -1.194 / 6.982 | — | False |
| extensions / rtree / wal-update-batch / WAL/FULL / one batch transaction | 1.729 / 1.650 | 1.625 / 1.724 | -2.764 / 5.147 | -6.002 / 4.467 | — | False |
| extensions / rtree / wal-update-commits / WAL/FULL / one commit per operation | 1.235 / 1.234 | 1.253 / 1.204 | 1.226 / -0.589 | 1.441 / -2.438 | — | False |
| extensions / fts4 / term / memory / one batch transaction | 1.783 / 1.789 | 1.985 / 1.808 | 10.798 / 0.387 | 11.365 / 1.077 | — | False |
| extensions / fts4 / phrase / memory / one batch transaction | 1.293 / 1.287 | 1.398 / 1.300 | 7.152 / 0.846 | 8.137 / 1.041 | — | False |
| extensions / fts4 / prefix / memory / one batch transaction | 2.913 / 2.923 | 3.139 / 2.955 | 6.605 / 0.861 | 7.752 / 1.091 | — | False |
| extensions / fts4 / update / memory / one batch transaction | 1.400 / 1.355 | 1.407 / 1.387 | -0.176 / 0.524 | 0.485 / 2.323 | — | False |
| extensions / fts4 / prefix-indexed / memory / one batch transaction | 1.802 / 1.796 | 1.999 / 1.799 | 10.777 / 0.121 | 10.942 / 0.144 | — | False |
| extensions / fts4 / update-changing / memory / one batch transaction | 1.175 / 1.182 | 1.187 / 1.188 | -0.912 / 0.110 | 1.026 / 0.546 | — | False |
| extensions / fts4 / insert / memory / one batch transaction | 4.486 / 4.353 | 4.504 / 4.478 | -1.225 / 0.776 | 0.404 / 2.867 | — | False |
| extensions / fts4 / delete / memory / one batch transaction | 4.071 / 4.027 | 4.046 / 4.010 | -1.698 / 0.312 | -0.613 / -0.421 | — | False |
| extensions / fts4 / rowid-point / memory / one batch transaction | 5.423 / 5.612 | 5.339 / 5.490 | -1.059 / -1.425 | -1.546 / -2.181 | — | False |
| extensions / fts4 / snippet / memory / one batch transaction | 2.857 / 2.831 | 2.816 / 2.828 | -1.260 / -0.332 | -1.442 / -0.123 | — | False |
| extensions / fts4 / wal-update-batch / WAL/NORMAL / one batch transaction | 1.149 / 1.208 | 1.170 / 1.190 | -0.624 / 0.366 | 1.806 / -1.540 | — | False |
| extensions / fts4 / wal-update-commits / WAL/NORMAL / one commit per operation | 3.330 / 3.406 | 3.183 / 3.443 | 0.185 / -2.631 | -4.392 / 1.068 | — | False |
| extensions / fts4 / wal-update-batch / WAL/FULL / one batch transaction | 1.143 / 1.145 | 1.174 / 1.169 | -1.115 / 1.404 | 2.707 / 2.086 | — | False |
| extensions / fts4 / wal-update-commits / WAL/FULL / one commit per operation | 1.398 / 1.377 | 1.382 / 1.364 | 0.313 / -1.994 | -1.148 / -0.991 | — | False |
| extensions / fts5 / term / memory / one batch transaction | 2.068 / 2.079 | 2.272 / 2.137 | 10.200 / 2.468 | 9.858 / 2.813 | — | False |
| extensions / fts5 / phrase / memory / one batch transaction | 1.807 / 1.801 | 1.939 / 1.844 | 7.523 / 1.051 | 7.271 / 2.397 | — | False |
| extensions / fts5 / prefix / memory / one batch transaction | 2.071 / 2.102 | 2.217 / 2.122 | 6.968 / 0.384 | 7.037 / 0.949 | — | False |
| extensions / fts5 / update / memory / one batch transaction | 1.303 / 1.317 | 1.324 / 1.309 | -1.280 / -0.125 | 1.574 / -0.604 | — | False |
| extensions / fts5 / prefix-indexed / memory / one batch transaction | 2.271 / 2.261 | 2.485 / 2.284 | 9.163 / 0.843 | 9.435 / 1.027 | — | False |
| extensions / fts5 / update-changing / memory / one batch transaction | 1.270 / 1.253 | 1.201 / 1.212 | -2.449 / 0.584 | -5.424 / -3.247 | — | False |
| extensions / fts5 / insert / memory / one batch transaction | 6.965 / 7.332 | 7.007 / 6.588 | -1.499 / 1.727 | 0.602 / -10.138 | — | False |
| extensions / fts5 / delete / memory / one batch transaction | 6.190 / 6.182 | 6.159 / 6.194 | -0.404 / 1.928 | -0.505 / 0.198 | — | False |
| extensions / fts5 / rowid-point / memory / one batch transaction | 4.274 / 4.324 | 4.257 / 4.263 | -0.825 / -0.968 | -0.391 / -1.393 | — | False |
| extensions / fts5 / rank-top10 / memory / one batch transaction | 1.819 / 1.820 | 1.843 / 1.835 | -0.279 / 0.588 | 1.331 / 0.833 | — | False |
| extensions / fts5 / snippet / memory / one batch transaction | 1.778 / 1.754 | 1.755 / 1.754 | -0.410 / 1.587 | -1.268 / 0.033 | — | False |
| extensions / fts5 / wal-update-batch / WAL/NORMAL / one batch transaction | 1.228 / 1.247 | 1.239 / 1.198 | 1.755 / -1.022 | 0.933 / -3.989 | — | False |
| extensions / fts5 / wal-update-commits / WAL/NORMAL / one commit per operation | 2.525 / 2.653 | 2.433 / 2.525 | 3.352 / -1.376 | -3.645 / -4.802 | — | False |
| extensions / fts5 / wal-update-batch / WAL/FULL / one batch transaction | 1.213 / 1.233 | 1.176 / 1.190 | 0.665 / -0.652 | -3.009 / -3.494 | — | False |
| extensions / fts5 / wal-update-commits / WAL/FULL / one commit per operation | 1.267 / 1.300 | 1.324 / 1.282 | 1.366 / 0.869 | 4.537 / -1.398 | — | False |
| fts-maintenance / delete-batch / memory | 2.298 / 2.074 | 2.414 / 2.304 | 4.872 / 0.588 | 5.057 / 11.054 | — | True |
| fts-maintenance / update-batch / memory | 5.740 / 5.883 | 5.352 / 5.999 | -4.852 / -0.916 | -6.755 / 1.979 | — | False |
| fts-maintenance / insert-commits / memory | 2.383 / 2.238 | 2.337 / 1.784 | -2.292 / -21.053 | -1.914 / -20.288 | — | False |
| fts-maintenance / update-commits / memory | 2.312 / 2.753 | 2.763 / 2.334 | 19.400 / -16.719 | 19.474 / -15.202 | — | False |
| fts-maintenance / delete-commits / memory | 2.140 / 2.118 | 2.114 / 2.151 | -1.622 / 0.806 | -1.232 / 1.548 | — | False |
| fts-maintenance / delete-threshold / memory | 2.949 / 2.447 | 2.908 / 3.002 | -0.897 / 16.928 | -1.389 / 22.667 | — | False |
| fts-maintenance / detail-none / memory | 2.628 / 2.376 | 2.561 / 2.613 | 3.680 / 12.754 | -2.547 / 9.977 | — | False |
| fts-maintenance / detail-column / memory | 2.679 / 2.788 | 2.758 / 2.543 | 4.194 / -7.340 | 2.973 / -8.774 | — | False |
| fts-maintenance / wal-update-batch / WAL/NORMAL | 4.553 / 3.471 | 3.681 / 4.903 | -17.368 / 33.614 | -19.141 / 41.246 | — | False |
| fts-maintenance / wal-update-commits / WAL/NORMAL | 2.864 / 2.789 | 2.496 / 2.560 | -6.331 / -5.051 | -12.863 / -8.192 | — | False |
| fts-maintenance / wal-update-batch / WAL/FULL | 3.238 / 3.282 | 3.062 / 4.020 | -6.259 / 21.277 | -5.427 / 22.488 | — | False |
| fts-maintenance / wal-update-commits / WAL/FULL | 1.334 / 1.285 | 1.318 / 1.256 | -0.540 / -1.345 | -1.187 / -2.252 | — | False |
| fts-lookup / rare-small | 2.735 / 2.528 | 2.638 / 2.487 | -2.424 / -3.017 | -3.536 / -1.627 | — | False |
| fts-lookup / rare-cold | 2.389 / 2.465 | 2.505 / 2.402 | 3.391 / 10.317 | 4.847 / -2.549 | — | False |
| fts-lookup / absent-cold | 2.439 / 2.381 | 2.564 / 2.327 | 7.804 / 9.288 | 5.136 / -2.241 | — | True |
| fts-lookup / rare-warm | 0.319 / 0.318 | 0.308 / 0.285 | -3.832 / -1.604 | -3.417 / -10.465 | — | False |
| fts-lookup / rotating-terms | 1.607 / 1.599 | 1.618 / 1.472 | 0.148 / 0.161 | 0.651 / -7.975 | — | False |
| fts-lookup / common-cold | 2.628 / 2.586 | 2.593 / 2.597 | -0.307 / 1.487 | -1.331 / 0.413 | — | False |
| fts-lookup / common-warm | 1.826 / 1.832 | 1.840 / 1.860 | 0.491 / 0.684 | 0.744 / 1.537 | — | False |
| fts-lookup / phrase-cold | 1.876 / 1.858 | 1.895 / 1.764 | 5.513 / -0.904 | 1.017 / -5.074 | — | False |
| fts-lookup / phrase-warm | 0.187 / 0.187 | 0.185 / 0.181 | -1.435 / 1.226 | -1.066 / -3.659 | — | False |
| fts-lookup / common-large-cold | 2.619 / 2.599 | 2.647 / 2.655 | 0.906 / 3.369 | 1.034 / 2.165 | — | False |
| fts-lookup / common-large-warm | 1.852 / 1.912 | 1.876 / 1.838 | 1.549 / -2.924 | 1.283 / -3.893 | — | False |
| fts-lookup / common-limit | 2.087 / 2.054 | 2.042 / 2.028 | -2.636 / 2.621 | -2.161 / -1.245 | — | False |
| fts-lookup / boolean-cold | 2.153 / 2.099 | 2.128 / 2.018 | -3.197 / 0.331 | -1.156 / -3.849 | — | False |
| fts-lookup / prefix-cold | 2.599 / 2.659 | 2.636 / 2.592 | -2.183 / 0.208 | 1.413 / -2.490 | — | False |
| fts-lookup / prefix-indexed | 2.600 / 2.579 | 2.581 / 2.724 | 2.885 / 4.699 | -0.753 / 5.606 | — | False |
| fts-lookup / rank-cold | 1.959 / 2.052 | 1.913 / 1.947 | -2.840 / -4.367 | -2.307 / -5.101 | — | False |
| fts-lookup / detail-none | 2.489 / 2.383 | 2.505 / 2.521 | 0.897 / 8.412 | 0.648 / 5.762 | — | False |
| fts-lookup / detail-column | 2.555 / 2.374 | 2.395 / 2.440 | -4.869 / -0.204 | -6.268 / 2.789 | — | False |
| fts-lookup / contentless-deleted | 2.449 / 2.482 | 2.353 / 2.394 | -5.000 / -2.208 | -3.910 / -3.529 | — | False |
| fts-lookup / common-limit-warm | 0.183 / 0.186 | 0.189 / 0.190 | 1.868 / 1.241 | 3.077 / 2.447 | — | False |
| fts-lookup / common-limit-none | 1.644 / 1.531 | 1.687 / 1.533 | 2.833 / -0.867 | 2.601 / 0.130 | — | False |
| fts-lookup / common-limit-column | 1.916 / 1.879 | 1.852 / 1.729 | -4.072 / -4.369 | -3.331 / -8.024 | — | False |
| fts-lookup / common-limit-deleted | 1.986 / 1.985 | 1.953 / 1.910 | -3.267 / -4.481 | -1.641 / -3.748 | — | False |
| fts-lookup / common-limit-segments | 1.330 / 1.510 | 1.528 / 1.285 | -0.915 / 7.951 | 14.885 / -14.863 | — | False |
| fts-lookup / common-limit-offset | 1.885 / 1.864 | 1.858 / 1.956 | -0.619 / 6.045 | -1.457 / 4.955 | — | False |
| fts-lookup / common-limit-rowid | 1.943 / 2.036 | 2.010 / 2.018 | 1.593 / 2.258 | 3.402 / -0.875 | — | False |
| fts-lookup / common-limit-desc | 1.777 / 1.803 | 1.720 / 1.734 | -1.471 / -1.657 | -3.230 / -3.867 | — | False |
| fts-lookup / common-desc-warm | 0.303 / 0.304 | 0.290 / 0.294 | -3.628 / -1.905 | -4.054 / -3.291 | — | False |
| fts-lookup / common-desc-none | 1.300 / 1.273 | 1.345 / 1.224 | -1.200 / -0.644 | 3.495 / -3.798 | — | False |
| fts-lookup / common-desc-column | 1.554 / 1.563 | 1.480 / 1.359 | -4.398 / 0.059 | -4.741 / -13.079 | — | False |
| fts-lookup / common-desc-deleted | 1.685 / 1.697 | 1.657 / 1.552 | -0.104 / -0.733 | -1.651 / -8.531 | — | False |
| fts-lookup / common-desc-segments | 1.428 / 1.409 | 1.392 / 1.396 | -3.596 / 0.544 | -2.497 / -0.911 | — | False |
| fts-lookup / common-desc-scan | 2.911 / 2.647 | 2.601 / 2.744 | -9.285 / 0.615 | -10.644 / 3.674 | — | False |
| fts-lookup / common-desc-rowid | 1.260 / 1.238 | 1.316 / 1.213 | 1.754 / -0.995 | 4.447 / -2.021 | — | False |
| fts-lookup / common-rowid-segments | 1.512 / 1.463 | 1.407 / 1.406 | -4.727 / -2.905 | -6.923 / -3.893 | — | False |
| fts-lookup / common-rowid-multilevel | 1.703 / 1.670 | 1.651 / 1.594 | -0.810 / 0.778 | -3.039 / -4.546 | — | False |
| fts-lookup / common-desc-multilevel | 1.930 / 1.891 | 1.886 / 1.850 | -1.247 / -1.452 | -2.292 / -2.145 | — | False |
| fts-lookup / common-rowid-no-index | 0.747 / 0.730 | 0.712 / 0.719 | -4.994 / -1.009 | -4.655 / -1.552 | — | False |
| fts-lookup / common-desc-no-index | 1.621 / 1.544 | 1.568 / 1.520 | -3.809 / 0.648 | -3.260 / -1.569 | — | False |
| fts-lookup / cached-desc | 0.364 / 0.375 | 0.364 / 0.365 | -0.591 / -1.284 | 0.102 / -2.617 | — | False |
| fts-lookup / cached-asc | 0.616 / 0.635 | 0.618 / 0.624 | -0.784 / -2.910 | 0.244 / -1.789 | — | False |
| fts-lookup / cached-rowid | 0.556 / 0.582 | 0.557 / 0.560 | 0.039 / -4.591 | 0.202 / -3.759 | — | False |
| fts-lookup / cached-desc-rowid | 0.161 / 0.170 | 0.165 / 0.160 | 0.434 / -3.692 | 2.445 / -6.371 | — | False |
| fts-lookup / cached-column | 0.393 / 0.403 | 0.378 / 0.381 | -0.630 / -0.611 | -3.801 / -5.479 | — | False |
| fts-lookup / cached-prefix | 0.261 / 0.267 | 0.251 / 0.251 | -0.846 / -1.350 | -3.920 / -5.688 | — | False |
| fts-lookup / cached-none | 0.253 / 0.254 | 0.252 / 0.238 | -0.102 / -2.777 | -0.524 / -6.244 | — | False |
| fts-lookup / cached-column-detail | 0.391 / 0.393 | 0.376 / 0.342 | -1.213 / -1.088 | -3.946 / -12.743 | — | False |
| fts-lookup / cached-deleted | 0.390 / 0.397 | 0.364 / 0.378 | -1.838 / -0.368 | -6.736 / -4.785 | — | False |
| fts-lookup / cached-desc-scan | 1.763 / 1.769 | 1.724 / 1.765 | 0.409 / -0.796 | -2.176 / -0.235 | — | False |
| fts-merge / step-1 / WAL/NORMAL | 1.427 / 1.573 | 1.459 / 1.535 | -4.897 / -8.903 | 2.196 / -2.388 | — | False |
| fts-merge / step-16 / WAL/NORMAL | 1.349 / 1.523 | 1.276 / 1.424 | -7.077 / 5.345 | -5.447 / -6.480 | — | False |
| fts-merge / complete-16 / WAL/NORMAL | 2.426 / 2.237 | 2.391 / 2.429 | 4.047 / 3.923 | -1.448 / 8.594 | — | False |
| fts-merge / optimize / WAL/NORMAL | 1.983 / 2.173 | 2.062 / 2.302 | -3.687 / 2.024 | 4.004 / 5.952 | — | False |
| fts-merge / step-none / WAL/NORMAL | 1.534 / 1.813 | 1.471 / 1.423 | -3.202 / -14.327 | -4.101 / -21.485 | — | False |
| fts-merge / step-column / WAL/NORMAL | 1.275 / 1.303 | 1.545 / 1.277 | 9.241 / -2.365 | 21.145 / -1.958 | — | False |
| fts-merge / step-tombstones / WAL/NORMAL | 1.348 / 1.599 | 1.659 / 1.771 | 12.954 / 9.980 | 23.057 / 10.725 | 1.6 | True |
| fts-merge / resume-native / WAL/NORMAL | 1.575 / 1.344 | 1.610 / 1.479 | 1.408 / 1.852 | 2.202 / 10.046 | 1.6 | False |
| fts-merge / default-inserts-normal / WAL/NORMAL | 4.392 / 4.541 | 4.953 / 4.869 | 20.751 / 12.996 | 12.772 / 7.222 | — | True |
| fts-merge / default-inserts-full / WAL/FULL | 1.848 / 1.847 | 1.805 / 1.875 | -6.091 / 2.015 | -2.326 / 1.511 | — | False |
| fts-merge / crisis-inserts / WAL/NORMAL | 4.616 / 4.805 | 4.705 / 4.874 | -0.667 / 0.226 | 1.912 / 1.435 | — | False |
| parity-functions / math_numeric / prepare | 1.944 / 1.977 | 1.932 / 1.949 | -0.626 / -1.333 | -0.609 / -1.414 | — | False |
| parity-functions / math_numeric / execute | 1.524 / 1.312 | 1.461 / 1.463 | -4.589 / 0.075 | -4.101 / 11.474 | — | False |
| parity-functions / math_transcendental / prepare | 1.957 / 2.024 | 1.955 / 1.982 | -1.095 / -2.661 | -0.104 / -2.045 | — | False |
| parity-functions / math_transcendental / execute | 1.877 / 1.556 | 1.749 / 1.772 | -7.760 / 0.874 | -6.775 / 13.929 | — | False |
| parity-functions / median_unsorted / prepare | 2.867 / 2.913 | 2.981 / 2.930 | 3.127 / -1.426 | 3.982 / 0.589 | — | False |
| parity-functions / median_unsorted / execute | 1.439 / 1.517 | 1.468 / 1.458 | 2.123 / -3.456 | 2.050 / -3.849 | — | False |
| parity-functions / median_table_scan / prepare | 2.529 / 2.624 | 2.653 / 2.594 | 2.133 / -2.231 | 4.874 / -1.149 | — | False |
| parity-functions / median_table_scan / execute | 1.265 / 1.296 | 1.259 / 1.276 | -0.755 / -1.152 | -0.487 / -1.540 | — | False |
| parity-functions / median_covering_filtered / prepare | 2.662 / 2.684 | 2.718 / 2.710 | 0.207 / -1.877 | 2.091 / 0.958 | — | False |
| parity-functions / median_covering_filtered / execute | 2.582 / 2.638 | 2.670 / 2.529 | 1.496 / 0.630 | 3.399 / -4.131 | — | False |
| parity-functions / median_distinct / prepare | 2.629 / 2.699 | 2.710 / 2.659 | 1.279 / -2.811 | 3.079 / -1.501 | — | False |
| parity-functions / median_distinct / execute | 0.856 / 0.845 | 0.854 / 0.876 | 1.666 / 1.807 | -0.180 / 3.653 | — | False |
| parity-functions / median_expression / prepare | 3.088 / 3.158 | 3.129 / 3.106 | 0.767 / -1.733 | 1.337 / -1.661 | — | False |
| parity-functions / median_expression / execute | 2.358 / 2.356 | 2.493 / 2.395 | 5.540 / 1.281 | 5.724 / 1.691 | — | False |
| parity-functions / median_index_range / prepare | 2.590 / 2.631 | 2.644 / 2.602 | 0.105 / -2.248 | 2.077 / -1.108 | — | False |
| parity-functions / median_index_range / execute | 2.391 / 2.379 | 2.391 / 2.404 | 2.290 / 0.210 | 0.015 / 1.050 | — | False |
| parity-functions / aggregate_covering_control / prepare | 3.187 / 3.225 | 3.244 / 3.240 | 2.180 / -0.606 | 1.784 / 0.453 | — | False |
| parity-functions / aggregate_covering_control / execute | 1.469 / 1.474 | 1.474 / 1.409 | -0.337 / -1.398 | 0.322 / -4.379 | — | False |
| parity-functions / percentiles_unsorted / prepare | 3.259 / 3.316 | 3.317 / 3.257 | 2.609 / -0.957 | 1.782 / -1.784 | — | False |
| parity-functions / percentiles_unsorted / execute | 0.801 / 0.827 | 0.809 / 0.786 | 1.149 / -2.784 | 1.059 / -4.922 | — | False |
| parity-functions / percentiles_grouped / prepare | 2.554 / 2.583 | 2.590 / 2.553 | -0.447 / -1.709 | 1.412 / -1.179 | — | False |
| parity-functions / percentiles_grouped / execute | 1.104 / 1.027 | 1.067 / 1.081 | -3.602 / -0.954 | -3.334 / 5.275 | — | False |
| parity-functions / median_sliding_32 / prepare | 1.410 / 1.448 | 1.412 / 1.444 | -0.561 / -2.694 | 0.149 / -0.312 | — | False |
| parity-functions / median_sliding_32 / execute | 0.757 / 0.752 | 0.763 / 0.754 | 0.385 / -2.886 | 0.784 / 0.265 | — | False |
| parity-functions / percentiles_sliding_128 / prepare | 1.600 / 1.603 | 1.598 / 1.558 | -1.539 / -1.857 | -0.120 / -2.787 | — | False |
| parity-functions / percentiles_sliding_128 / execute | 0.735 / 0.740 | 0.736 / 0.742 | 0.509 / -1.395 | 0.230 / 0.219 | — | False |
| parity-functions / json_filtered_key / prepare | 3.968 / 3.957 | 3.975 / 3.865 | 1.187 / -1.735 | 0.199 / -2.325 | — | False |
| parity-functions / json_filtered_key / execute | 4.057 / 3.839 | 4.020 / 4.021 | -0.764 / 0.038 | -0.904 / 4.758 | — | False |
| parity-maintenance / backup_same_4096 | 1.122 / 1.168 | 1.139 / 1.155 | 4.657 / -0.292 | 1.474 / -1.154 | — | False |
| parity-maintenance / backup_1024_to_4096 | 1.701 / 1.700 | 1.762 / 1.667 | 6.888 / -0.742 | 3.575 / -1.933 | — | False |
| parity-maintenance / backup_4096_to_512 | 1.775 / 1.791 | 1.900 / 1.777 | 8.479 / 0.645 | 7.086 / -0.831 | — | False |
| parity-maintenance / vacuum_into_4096 | 1.549 / 1.637 | 1.735 / 1.644 | 9.151 / -1.068 | 12.022 / 0.447 | — | False |
| parity-maintenance / vacuum_into_1024 | 1.838 / 1.830 | 1.877 / 1.820 | 7.478 / 2.006 | 2.126 / -0.558 | — | False |
| parity-maintenance / generated_stored_transfer | 1.004 / 1.021 | 1.012 / 1.013 | -0.336 / 1.633 | 0.839 / -0.780 | — | False |
| parity-maintenance / generated_transfer_resident | 1.586 / 1.752 | 1.709 / 1.608 | 1.847 / -1.622 | 7.788 / -8.236 | — | False |
| parity-maintenance / generated_transfer_narrow | 1.090 / 1.683 | 1.102 / 1.111 | -0.762 / -19.842 | 1.143 / -33.958 | — | False |
| parity-maintenance / generated_transfer_no_index | 0.959 / 0.922 | 0.901 / 0.960 | -0.830 / 2.431 | -6.032 / 4.112 | — | False |
| parity-maintenance / generated_transfer_overflow | 1.146 / 1.098 | 1.124 / 1.112 | -0.976 / 3.670 | -1.972 / 1.297 | — | False |
| parity-maintenance / generated_transfer_nonempty | 0.994 / 0.873 | 0.817 / 0.915 | -5.123 / -0.583 | -17.839 / 4.876 | — | False |
| parity-maintenance / generated_transfer_small_pages | 1.165 / 1.147 | 1.187 / 1.125 | -2.389 / 1.282 | 1.898 / -1.887 | — | False |
