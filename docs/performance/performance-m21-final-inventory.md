# M21 final matched performance inventory

Cumulative counts require both unrounded candidate/native ratios strictly below each threshold. Disjoint bands use the worse of the two observations. Same-host baseline/current pairs only; Windows HAS_MOVED remains unavailable in the 448 denominator. Follow-ups never replace primary observations.

See the [qualification and regression decisions](performance-m21-final.md). All five counts are cumulative; the CSV retains every absolute time, ratio and allocation pair.

| Host | Measured / total | Starting <1 / <1.2 / <1.6 / <2 / <5 | Current <1 / <1.2 / <1.6 / <2 / <5 |
| --- | ---: | ---: | ---: |
| macos | 448 / 448 | 71 / 159 / 263 / 333 / 441 | 76 / 166 / 271 / 340 / 441 |
| windows | 447 / 448 | 72 / 112 / 221 / 307 / 442 | 74 / 113 / 223 / 308 / 443 |
| linux | 448 / 448 | 50 / 103 / 195 / 239 / 427 | 54 / 114 / 194 / 237 / 428 |

The macOS numerical gates require at least 241 below 1.2× and 361 below 1.6×.

- <1.2×: 166 / 241 required; shortfall 75.
- <1.6×: 271 / 361 required; shortfall 90.

Machine-readable inventory (`benchmarks/results/m21-final-inventory.json`) and all 1,344 host/scenario identities (`benchmarks/results/m21-final-inventory.csv`).

## macos

| Disjoint band | Starting | Current |
| --- | ---: | ---: |
| <1× | 71 | 76 |
| 1–<1.2× | 88 | 90 |
| 1.2–<1.6× | 104 | 105 |
| 1.6–<2× | 70 | 69 |
| 2–<5× | 108 | 101 |
| ≥5× | 7 | 7 |
| Unavailable | 0 | 0 |

| Group | Measured / population | Starting cumulative counts | Current cumulative counts | Worst current ratio |
| --- | ---: | ---: | ---: | ---: |
| Primitive controls | 69 / 69 | 34 / 57 / 67 / 67 / 69 | 36 / 57 / 67 / 68 / 69 | 2.6820× |
| Storage controls | 37 / 37 | 5 / 20 / 30 / 34 / 36 | 7 / 22 / 29 / 34 / 36 | 56.6697× |
| Shared SQL preparation | 107 / 107 | 4 / 15 / 42 / 64 / 104 | 4 / 18 / 43 / 64 / 104 | 5.4968× |
| Ordinary SQL and DML controls | 35 / 35 | 3 / 20 / 34 / 35 / 35 | 4 / 20 / 35 / 35 / 35 | 1.3754× |
| Query and aggregate execution | 30 / 30 | 7 / 11 / 15 / 22 / 30 | 7 / 11 / 16 / 25 / 30 | 2.5842× |
| JSON and scalar execution | 33 / 33 | 1 / 4 / 19 / 30 / 33 | 0 / 5 / 19 / 30 / 33 | 2.5462× |
| Managed callbacks and API | 14 / 14 | 1 / 5 / 9 / 11 / 14 | 1 / 4 / 9 / 12 / 14 | 2.1421× |
| RTREE | 10 / 10 | 1 / 3 / 3 / 9 / 10 | 2 / 3 / 5 / 9 / 10 | 2.0685× |
| FTS reads | 62 / 62 | 14 / 14 / 18 / 29 / 62 | 14 / 14 / 19 / 31 / 62 | 3.7550× |
| FTS writes and merge | 39 / 39 | 1 / 7 / 16 / 20 / 36 | 0 / 9 / 19 / 20 / 36 | 7.0008× |
| Transfer and maintenance | 12 / 12 | 0 / 3 / 10 / 12 / 12 | 1 / 3 / 10 / 12 / 12 | 1.9489× |

[All scenario times, allocations and both ratios](performance-m21-final-macos-v1-full-scenarios.md).

| Threshold | Gained | Lost |
| --- | ---: | ---: |
| <1× | 8 | 3 |
| <1.2× | 13 | 6 |
| <1.6× | 11 | 3 |
| <2× | 7 | 0 |
| <5× | 0 | 0 |

| Movement | ID / scenario | Starting ratios | Current ratios |
| --- | --- | ---: | ---: |
| gained <1× | S043 / m1-codecs-values / text_utf16be_long_to_utf8 | 1.0322 / 1.0439 | 0.9728 / 0.9741 |
| gained <1× | S046 / m1-codecs-values / declared_affinity_text | 1.0000 / 0.9168 | 0.9168 / 0.9979 |
| gained <1× | S055 / m1-codecs-values / integer_boundary_utf8 | 1.0034 / 0.9748 | 0.9760 / 0.9696 |
| gained <1× | S093 / m3-pager / batch_16_pages / FULL / native-default | 0.9919 / 1.0192 | 0.9800 / 0.9833 |
| gained <1× | S099 / m4-btree / insert_3000_single_transaction / NORMAL | 0.9277 / 1.0089 | 0.9061 / 0.9566 |
| gained <1× | S177 / m7-maintenance / add_nullable_column_1000_rows / NORMAL | 0.9682 / 1.0004 | 0.9577 / 0.8961 |
| gained <1× | S307 / extensions / rtree / wal-update-commits / WAL/FULL / one commit per operation | 1.0969 / 1.0892 | 0.9394 / 0.9562 |
| gained <1× | S437 / parity-maintenance / backup_same_4096 | 0.7297 / 1.2072 | 0.8893 / 0.5446 |
| lost <1× | S030 / m1-codecs-values / decimal_affinity_utf8 | 0.9623 / 0.9968 | 1.0193 / 1.1696 |
| lost <1× | S227 / builtins / core_numeric / execute | 0.9846 / 0.9902 | 0.9824 / 1.0049 |
| lost <1× | S318 / extensions / fts4 / wal-update-batch / WAL/NORMAL / one batch transaction | 0.9824 / 0.9837 | 1.0191 / 0.9730 |
| gained <1.2× | S054 / m1-codecs-values / decimal_exponent_utf8 | 1.2145 / 1.2572 | 1.1216 / 1.1456 |
| gained <1.2× | S082 / m3-pager-basic / page1_transaction_commits / FULL | 1.2550 / 1.2719 | 1.0372 / 1.0189 |
| gained <1.2× | S083 / m3-pager-basic / page1_transaction_commits / FULL / checkpoint inclusive | 1.2304 / 1.1447 | 1.0482 / 1.0395 |
| gained <1.2× | S094 / m3-pager / growing_wal_300_commits / FULL / native-default | 1.1751 / 1.3316 | 1.0893 / 1.0385 |
| gained <1.2× | S138 / m5-prepare / first_statement_long_tail / autocommit / preencoded_utf8 | 1.1432 / 1.2047 | 1.1830 / 1.1238 |
| gained <1.2× | S144 / m5-prepare / first_statement_long_tail_read_sql / held_read / preencoded_utf8 / full SQL materialized | 1.1554 / 1.2089 | 1.1869 / 1.1456 |
| gained <1.2× | S146 / m5-prepare / first_statement_long_tail_read_sql / autocommit / preencoded_utf8 / full SQL materialized | 1.1648 / 1.2115 | 1.1717 / 1.1448 |
| gained <1.2× | S178 / m7-maintenance / create_index_with_two_existing_indexes / NORMAL | 1.2945 / 1.1833 | 1.1794 / 1.1578 |
| gained <1.2× | S185 / sql / single_insert_commits / FULL | 1.2598 / 1.2888 | 1.0639 / 0.9926 |
| gained <1.2× | S325 / extensions / fts5 / update / memory / one batch transaction | 1.1926 / 1.2067 | 1.1800 / 1.1899 |
| gained <1.2× | S336 / extensions / fts5 / wal-update-commits / WAL/FULL / one commit per operation | 1.2169 / 1.2086 | 1.1417 / 1.1443 |
| gained <1.2× | S410 / parity-functions / math_numeric / execute | 1.2360 / 1.1377 | 1.1060 / 1.1292 |
| gained <1.2× | S437 / parity-maintenance / backup_same_4096 | 0.7297 / 1.2072 | 0.8893 / 0.5446 |
| lost <1.2× | S022 / m1-codecs-records / record_wide_alternating_nulls_encode_owned | 1.1916 / 1.0550 | 1.3855 / 1.1238 |
| lost <1.2× | S097 / m3-pager / growing_wal_300_commits / FULL / conservative-psow-0 | 1.0820 / 1.0775 | 1.0762 / 1.2205 |
| lost <1.2× | S153 / m6-execution / prepared_primary_key_lookup | 1.1973 / 1.1879 | 1.2069 / 1.1519 |
| lost <1.2× | S183 / sql / batched_insert / FULL | 1.1867 / 1.1994 | 1.2406 / 1.1308 |
| lost <1.2× | S286 / api / window_callback | 1.1669 / 1.1920 | 1.1997 / 1.2044 |
| lost <1.2× | S446 / parity-maintenance / generated_transfer_overflow | 1.1211 / 1.1469 | 1.1644 / 1.2415 |
| gained <1.6× | S179 / m7-maintenance / create_index_shuffled_keys / NORMAL | 1.1898 / 1.6580 | 1.2093 / 1.2753 |
| gained <1.6× | S186 / queries / scan / prepare | 1.7057 / 1.7089 | 1.5730 / 1.5691 |
| gained <1.6× | S189 / queries / aggregate / execute | 1.6008 / 1.5420 | 1.5307 / 1.4657 |
| gained <1.6× | S304 / extensions / rtree / wal-update-batch / WAL/NORMAL / one batch transaction | 1.6588 / 1.6521 | 1.5817 / 1.5907 |
| gained <1.6× | S306 / extensions / rtree / wal-update-batch / WAL/FULL / one batch transaction | 1.6693 / 1.6782 | 1.5981 / 1.5570 |
| gained <1.6× | S321 / extensions / fts4 / wal-update-commits / WAL/FULL / one commit per operation | 1.4494 / 1.6373 | 1.3663 / 1.3815 |
| gained <1.6× | S383 / fts-lookup / common-rowid-segments | 1.6111 / 1.4709 | 1.5547 / 1.4925 |
| gained <1.6× | S397 / fts-lookup / cached-desc-scan | 1.6378 / 1.6686 | 1.4778 / 1.5061 |
| gained <1.6× | S402 / fts-merge / step-none / WAL/NORMAL | 1.4258 / 1.6625 | 1.5943 / 1.2402 |
| gained <1.6× | S404 / fts-merge / step-tombstones / WAL/NORMAL | 1.6230 / 1.6267 | 1.5989 / 1.0904 |
| gained <1.6× | S438 / parity-maintenance / backup_1024_to_4096 | 1.4080 / 1.9084 | 1.3562 / 1.5300 |
| lost <1.6× | S095 / m3-pager / growing_wal_3000_commits / FULL / native-default | 1.2250 / 1.2718 | 1.8461 / 1.2378 |
| lost <1.6× | S332 / extensions / fts5 / snippet / memory / one batch transaction | 1.5836 / 1.5862 | 1.5712 / 1.6146 |
| lost <1.6× | S440 / parity-maintenance / vacuum_into_4096 | 1.4966 / 1.5699 | 1.5808 / 1.6350 |
| gained <2× | S012 / m1-codecs-representative / exact_span_page_edge_decode | 1.6109 / 2.1690 | 1.7429 / 1.6290 |
| gained <2× | S205 / queries / partial_index / execute | 2.0643 / 2.0318 | 1.9108 / 1.8780 |
| gained <2× | S207 / queries / or_in / execute | 2.0230 / 2.0361 | 1.8925 / 1.9117 |
| gained <2× | S287 / api / custom_collation_sort | 2.0719 / 2.0313 | 1.8933 / 1.9586 |
| gained <2× | S372 / fts-lookup / common-limit-segments | 1.7861 / 2.8946 | 1.6977 / 1.5691 |
| gained <2× | S377 / fts-lookup / common-desc-none | 2.0357 / 1.7311 | 1.9000 / 1.8419 |
| gained <2× | S424 / parity-functions / median_index_range / execute | 2.0028 / 1.9837 | 1.9587 / 1.9335 |

## windows

| Disjoint band | Starting | Current |
| --- | ---: | ---: |
| <1× | 72 | 74 |
| 1–<1.2× | 40 | 39 |
| 1.2–<1.6× | 109 | 110 |
| 1.6–<2× | 86 | 85 |
| 2–<5× | 135 | 135 |
| ≥5× | 5 | 4 |
| Unavailable | 1 | 1 |

| Group | Measured / population | Starting cumulative counts | Current cumulative counts | Worst current ratio |
| --- | ---: | ---: | ---: | ---: |
| Primitive controls | 69 / 69 | 42 / 50 / 61 / 62 / 69 | 42 / 50 / 61 / 62 / 69 | 4.7021× |
| Storage controls | 36 / 37 | 1 / 17 / 25 / 29 / 36 | 2 / 17 / 27 / 28 / 36 | 4.7024× |
| Shared SQL preparation | 107 / 107 | 4 / 7 / 41 / 65 / 107 | 4 / 8 / 40 / 66 / 107 | 4.0354× |
| Ordinary SQL and DML controls | 35 / 35 | 2 / 4 / 16 / 33 / 35 | 2 / 5 / 15 / 32 / 35 | 2.7135× |
| Query and aggregate execution | 30 / 30 | 6 / 10 / 15 / 16 / 30 | 6 / 9 / 15 / 17 / 30 | 3.5819× |
| JSON and scalar execution | 33 / 33 | 0 / 0 / 7 / 18 / 33 | 0 / 0 / 9 / 18 / 33 | 3.7105× |
| Managed callbacks and API | 14 / 14 | 1 / 2 / 6 / 8 / 14 | 1 / 3 / 6 / 8 / 14 | 2.4576× |
| RTREE | 10 / 10 | 1 / 1 / 2 / 6 / 10 | 1 / 1 / 2 / 6 / 10 | 2.5226× |
| FTS reads | 62 / 62 | 14 / 14 / 25 / 41 / 61 | 14 / 14 / 25 / 40 / 61 | 5.6723× |
| FTS writes and merge | 39 / 39 | 0 / 1 / 16 / 17 / 35 | 0 / 0 / 16 / 19 / 36 | 7.3754× |
| Transfer and maintenance | 12 / 12 | 1 / 6 / 7 / 12 / 12 | 2 / 6 / 7 / 12 / 12 | 1.8171× |

[All scenario times, allocations and both ratios](performance-m21-final-windows-v2-full-scenarios.md).

| Threshold | Gained | Lost |
| --- | ---: | ---: |
| <1× | 4 | 2 |
| <1.2× | 3 | 2 |
| <1.6× | 8 | 6 |
| <2× | 6 | 5 |
| <5× | 1 | 0 |

| Movement | ID / scenario | Starting ratios | Current ratios |
| --- | --- | ---: | ---: |
| gained <1× | S033 / m1-codecs-values / integer_affinity_utf16le | 1.0079 / 1.0022 | 0.9716 / 0.9863 |
| gained <1× | S104 / m4-btree / cursor_scan_owned_native_control | 0.7299 / 1.0340 | 0.7197 / 0.7266 |
| gained <1× | S156 / m6-execution / prepared_wide_projection_scan_unordered | 1.0229 / 0.9785 | 0.9685 / 0.9673 |
| gained <1× | S445 / parity-maintenance / generated_transfer_no_index | 0.9905 / 1.0076 | 0.9134 / 0.9206 |
| lost <1× | S053 / m1-codecs-values / decimal_whitespace_utf8 | 0.9946 / 0.9888 | 0.9837 / 1.0251 |
| lost <1× | S175 / m7-maintenance / blob_write_32_bytes_in_64k / NORMAL | 0.9517 / 0.8935 | 0.9091 / 1.0311 |
| gained <1.2× | S112 / m5-prepare / unaliased_expression / held_read / preencoded_utf8 | 1.2224 / 1.1522 | 1.1825 / 1.1727 |
| gained <1.2× | S185 / sql / single_insert_commits / FULL | 1.1693 / 1.2078 | 1.1740 / 1.1813 |
| gained <1.2× | S286 / api / window_callback | 1.2741 / 1.1921 | 1.1988 / 1.1879 |
| lost <1.2× | S187 / queries / scan / execute | 1.1681 / 1.1569 | 1.1643 / 1.2780 |
| lost <1.2× | S318 / extensions / fts4 / wal-update-batch / WAL/NORMAL / one batch transaction | 1.1905 / 1.1779 | 1.2083 / 1.1948 |
| gained <1.6× | S098 / m3-pager / growing_wal_3000_commits / FULL / conservative-psow-0 | 1.2587 / 1.6492 | 1.2600 / 1.2113 |
| gained <1.6× | S105 / m4-indexes / integer_index_random_prefix_seek_copy_record | 1.2287 / 1.8563 | 1.1615 / 1.2935 |
| gained <1.6× | S171 / m7-dml-long / indexed_update_moving_rowids / NORMAL | 1.4981 / 1.6445 | 1.4922 / 1.5117 |
| gained <1.6× | S229 / builtins / concat / execute | 1.4929 / 1.6124 | 1.5991 / 1.5692 |
| gained <1.6× | S283 / builtins / pragma_indexes / execute | 1.6506 / 1.5774 | 1.5235 / 1.5238 |
| gained <1.6× | S384 / fts-lookup / common-rowid-multilevel | 1.5869 / 1.6009 | 1.5899 / 1.5962 |
| gained <1.6× | S397 / fts-lookup / cached-desc-scan | 1.8235 / 1.7333 | 1.5056 / 1.4866 |
| gained <1.6× | S404 / fts-merge / step-tombstones / WAL/NORMAL | 1.5374 / 1.7468 | 1.4125 / 1.4645 |
| lost <1.6× | S178 / m7-maintenance / create_index_with_two_existing_indexes / NORMAL | 1.5631 / 1.5890 | 1.6455 / 1.5488 |
| lost <1.6× | S179 / m7-maintenance / create_index_shuffled_keys / NORMAL | 1.5147 / 1.5039 | 1.4818 / 1.6239 |
| lost <1.6× | S335 / extensions / fts5 / wal-update-batch / WAL/FULL / one batch transaction | 1.2466 / 1.2340 | 1.2618 / 1.6339 |
| lost <1.6× | S353 / fts-lookup / rotating-terms | 1.5983 / 1.5263 | 1.6017 / 1.5220 |
| lost <1.6× | S379 / fts-lookup / common-desc-deleted | 1.5821 / 1.5596 | 1.6285 / 1.6053 |
| lost <1.6× | S433 / parity-functions / percentiles_sliding_128 / prepare | 1.5975 / 1.5740 | 1.6031 / 1.5770 |
| gained <2× | S189 / queries / aggregate / execute | 2.1938 / 1.8843 | 1.8624 / 1.8789 |
| gained <2× | S190 / queries / sort_top100 / prepare | 2.0178 / 2.0082 | 1.8983 / 1.9248 |
| gained <2× | S216 / queries / cte_materialized / prepare | 2.0442 / 2.0565 | 1.9328 / 1.9520 |
| gained <2× | S339 / fts-maintenance / insert-commits / memory | 2.2914 / 1.7820 | 1.7256 / 1.7372 |
| gained <2× | S371 / fts-lookup / common-limit-deleted | 2.0050 / 1.8822 | 1.9499 / 1.8673 |
| gained <2× | S407 / fts-merge / default-inserts-full / WAL/FULL | 2.0773 / 1.9163 | 1.7276 / 1.8287 |
| lost <2× | S084 / m3-pager-basic / resident_page_pin_read_unpin | 1.9298 / 1.9021 | 1.9620 / 2.3773 |
| lost <2× | S115 / m5-prepare / table_point_query / held_read / string | 1.9049 / 1.6673 | 1.8555 / 2.0250 |
| lost <2× | S158 / m7-dml / strict_checked_generated_unique_insert / NORMAL | 1.9780 / 1.9721 | 2.0774 / 1.9510 |
| lost <2× | S355 / fts-lookup / common-warm | 1.8477 / 1.8003 | 1.7260 / 2.0351 |
| lost <2× | S359 / fts-lookup / common-large-warm | 1.8464 / 1.8486 | 1.7359 / 2.1037 |
| gained <5× | S408 / fts-merge / crisis-inserts / WAL/NORMAL | 4.9124 / 5.0597 | 4.7584 / 4.2910 |

## linux

| Disjoint band | Starting | Current |
| --- | ---: | ---: |
| <1× | 50 | 54 |
| 1–<1.2× | 53 | 60 |
| 1.2–<1.6× | 92 | 80 |
| 1.6–<2× | 44 | 43 |
| 2–<5× | 188 | 191 |
| ≥5× | 21 | 20 |
| Unavailable | 0 | 0 |

| Group | Measured / population | Starting cumulative counts | Current cumulative counts | Worst current ratio |
| --- | ---: | ---: | ---: | ---: |
| Primitive controls | 69 / 69 | 20 / 39 / 61 / 68 / 69 | 22 / 42 / 62 / 67 / 69 | 3.5023× |
| Storage controls | 37 / 37 | 1 / 12 / 28 / 33 / 36 | 1 / 15 / 29 / 31 / 35 | 56.6782× |
| Shared SQL preparation | 107 / 107 | 4 / 18 / 34 / 41 / 101 | 4 / 18 / 35 / 42 / 101 | 6.6167× |
| Ordinary SQL and DML controls | 35 / 35 | 4 / 5 / 15 / 17 / 35 | 3 / 7 / 15 / 18 / 35 | 3.2928× |
| Query and aggregate execution | 30 / 30 | 6 / 9 / 15 / 18 / 30 | 9 / 12 / 14 / 18 / 30 | 4.0118× |
| JSON and scalar execution | 33 / 33 | 0 / 0 / 7 / 11 / 31 | 0 / 0 / 4 / 11 / 33 | 4.7778× |
| Managed callbacks and API | 14 / 14 | 1 / 2 / 6 / 8 / 13 | 1 / 2 / 5 / 8 / 14 | 4.1432× |
| RTREE | 10 / 10 | 0 / 1 / 2 / 2 / 9 | 0 / 1 / 2 / 2 / 10 | 4.9674× |
| FTS reads | 62 / 62 | 14 / 14 / 14 / 22 / 60 | 14 / 14 / 15 / 22 / 60 | 10.2295× |
| FTS writes and merge | 39 / 39 | 0 / 1 / 8 / 10 / 31 | 0 / 1 / 8 / 10 / 29 | 14.5263× |
| Transfer and maintenance | 12 / 12 | 0 / 2 / 5 / 9 / 12 | 0 / 2 / 5 / 8 / 12 | 2.9219× |

[All scenario times, allocations and both ratios](performance-m21-final-linux-v1-full-scenarios.md).

| Threshold | Gained | Lost |
| --- | ---: | ---: |
| <1× | 5 | 1 |
| <1.2× | 12 | 1 |
| <1.6× | 6 | 7 |
| <2× | 3 | 5 |
| <5× | 4 | 3 |

| Movement | ID / scenario | Starting ratios | Current ratios |
| --- | --- | ---: | ---: |
| gained <1× | S020 / m1-codecs-records / record_wide_numeric_encode_owned | 1.0571 / 0.9990 | 0.9882 / 0.9839 |
| gained <1× | S040 / m1-codecs-values / text_utf16be_short_to_utf8 | 0.9864 / 1.0114 | 0.9848 / 0.9812 |
| gained <1× | S187 / queries / scan / execute | 0.9872 / 1.0051 | 0.9985 / 0.9971 |
| gained <1× | S199 / queries / distinct_collation / execute | 1.2328 / 1.0122 | 0.9519 / 0.9396 |
| gained <1× | S432 / parity-functions / median_sliding_32 / execute | 0.9079 / 1.0005 | 0.8566 / 0.9205 |
| lost <1× | S176 / m7-maintenance / add_nullable_column_128_rows / NORMAL | 0.9895 / 0.8311 | 1.0245 / 0.8856 |
| gained <1.2× | S019 / m1-codecs-records / record_wide_header_decode_owned | 1.2622 / 1.0893 | 1.0989 / 1.0749 |
| gained <1.2× | S025 / m1-codecs-records / record_wide_mixed_numeric_decode_owned | 1.2104 / 1.1839 | 1.1990 / 1.1918 |
| gained <1.2× | S029 / m1-codecs-records / record_wide_constants_decode_owned | 1.2043 / 1.1919 | 1.1845 / 1.1830 |
| gained <1.2× | S082 / m3-pager-basic / page1_transaction_commits / FULL | 1.1953 / 1.2359 | 1.0125 / 1.0405 |
| gained <1.2× | S083 / m3-pager-basic / page1_transaction_commits / FULL / checkpoint inclusive | 1.0492 / 1.2923 | 1.1885 / 1.0598 |
| gained <1.2× | S103 / m4-btree / rowid_random_seek_owned_native_control | 1.2532 / 1.3522 | 1.1641 / 1.0866 |
| gained <1.2× | S183 / sql / batched_insert / FULL | 0.9917 / 1.2857 | 1.1910 / 1.1961 |
| gained <1.2× | S185 / sql / single_insert_commits / FULL | 1.1268 / 1.2552 | 1.0301 / 1.0079 |
| gained <1.2× | S199 / queries / distinct_collation / execute | 1.2328 / 1.0122 | 0.9519 / 0.9396 |
| gained <1.2× | S221 / queries / window_rank / execute | 1.2686 / 1.1954 | 1.1403 / 1.1638 |
| gained <1.2× | S223 / queries / window_frame / execute | 1.2866 / 1.1989 | 1.1540 / 1.1229 |
| gained <1.2× | S336 / extensions / fts5 / wal-update-commits / WAL/FULL / one commit per operation | 1.1822 / 1.2153 | 1.1345 / 1.1466 |
| lost <1.2× | S403 / fts-merge / step-column / WAL/NORMAL | 1.0462 / 1.0273 | 1.5147 / 1.3720 |
| gained <1.6× | S010 / m1-codecs-representative / packed_record_header_encode_decode | 1.3714 / 1.6227 | 1.3717 / 1.3537 |
| gained <1.6× | S091 / m3-pager / growing_wal_300_commits / NORMAL / native-default | 1.6870 / 1.5745 | 1.5606 / 1.5515 |
| gained <1.6× | S115 / m5-prepare / table_point_query / held_read / string | 1.6018 / 1.5677 | 1.5676 / 1.5477 |
| gained <1.6× | S288 / api / bind_and_columns | 1.6280 / 1.5940 | 1.5307 / 1.5241 |
| gained <1.6× | S382 / fts-lookup / common-desc-rowid | 1.6594 / 1.5637 | 1.5715 / 1.5365 |
| gained <1.6× | S407 / fts-merge / default-inserts-full / WAL/FULL | 1.6124 / 1.3624 | 1.5860 / 1.3354 |
| lost <1.6× | S225 / builtins / core_text / execute | 1.5427 / 1.5121 | 1.5049 / 1.8745 |
| lost <1.6× | S227 / builtins / core_numeric / execute | 1.3792 / 1.2771 | 1.4058 / 1.6629 |
| lost <1.6× | S251 / builtins / jsonb_construct / execute | 1.4617 / 1.5149 | 1.4903 / 1.7215 |
| lost <1.6× | S290 / api / trace_scan | 1.5363 / 1.5758 | 1.5962 / 1.6028 |
| lost <1.6× | S297 / api / custom_collation_partitions | 1.5824 / 1.5399 | 1.6184 / 1.4865 |
| lost <1.6× | S405 / fts-merge / resume-native / WAL/NORMAL | 1.1641 / 1.5201 | 1.6035 / 1.3425 |
| lost <1.6× | S416 / parity-functions / median_table_scan / execute | 1.5360 / 1.5006 | 1.5188 / 1.6424 |
| gained <2× | S162 / m7-dml / foreign_key_parent_lookup_insert / NORMAL | 2.1646 / 2.2722 | 1.9520 / 1.9447 |
| gained <2× | S222 / queries / window_frame / prepare | 2.1321 / 2.1956 | 1.9786 / 1.9443 |
| gained <2× | S275 / builtins / json_tree / execute | 2.0692 / 2.0324 | 1.9238 / 1.8378 |
| lost <2× | S017 / m1-codecs-records / record_text_blob_row_decode_owned | 1.9492 / 1.8165 | 1.9246 / 2.0300 |
| lost <2× | S080 / m3-pager-basic / page1_transaction_commits / NORMAL | 1.7825 / 1.7812 | 1.6666 / 2.0920 |
| lost <2× | S086 / m3-pager / hot_16_pages / native-default | 1.9594 / 1.9667 | 2.0052 / 1.9665 |
| lost <2× | S237 / builtins / date_parse / execute | 1.9557 / 1.9788 | 1.9959 / 2.1928 |
| lost <2× | S441 / parity-maintenance / vacuum_into_1024 | 1.9322 / 1.8127 | 1.8545 / 2.0017 |
| gained <5× | S277 / builtins / jsonb_each / execute | 5.0159 / 4.6569 | 4.7402 / 4.7778 |
| gained <5× | S295 / api / scalar_callback_scan | 6.5718 / 4.1798 | 3.8927 / 3.8678 |
| gained <5× | S303 / extensions / rtree / delete / memory / one batch transaction | 5.0548 / 5.2371 | 4.9321 / 4.9674 |
| gained <5× | S436 / parity-functions / json_filtered_key / execute | 4.8046 / 5.0699 | 4.4891 / 4.5237 |
| lost <5× | S102 / m4-btree / cursor_scan_copy_payload | 4.1236 / 4.3280 | 5.9663 / 4.4747 |
| lost <5× | S340 / fts-maintenance / update-commits / memory | 4.4105 / 4.9024 | 5.1798 / 4.8806 |
| lost <5× | S406 / fts-merge / default-inserts-normal / WAL/NORMAL | 4.9084 / 4.9262 | 4.8977 / 5.0209 |
