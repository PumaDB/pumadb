# M17.3–M17.5 query and JSON work attribution

These are instrumented process totals: fixture reads, cold execution, warmups, all measured batches, preparations, reset and disposal are included. They are not per-query counts, native VM-step equivalents, allocator high-water marks or acceptance timings. Conditional instrumentation and argument evaluation are absent from ordinary Release IL. Gauge columns are maxima; all other counters accumulate.

| Scenario | Numeric attempts / fallbacks / operations | Record decodes / fields | Decoded TEXT/BLOB bytes / deferred logical bytes | Cursor seeks / same-leaf set reuse |
| --- | ---: | ---: | ---: | ---: |
| join | 0 / 0 / 0 | 62,654 / 114,830 | 309 / 0 | 10,537 / 0 |
| left_join | 0 / 0 / 0 | 3,778 / 7,574 | 309 / 0 | 41 / 0 |
| sort_top100 | 0 / 0 / 0 | 165,894 / 497,694 | 309 / 0 | 81 / 0 |
| covering_range | 0 / 0 / 0 | 2,598 / 7,806 | 309 / 0 | 81 / 0 |
| or_in | 0 / 0 / 0 | 15,882 / 47,496 | 309 / 0 | 243 / 0 |
| correlated_subquery | 0 / 0 / 0 | 173,108 / 519,336 | 309 / 0 | 2,665 / 0 |
| derived_table | 0 / 0 / 0 | 165,894 / 497,694 | 309 / 0 | 81 / 0 |
| union_all | 0 / 0 / 0 | 5,028 / 5,052 | 309 / 0 | 162 / 0 |
| json_each | 0 / 0 / 0 | 5,190 / 5,214 | 204,932 / 0 | 81 / 0 |
| json_patch | 0 / 0 / 0 | 165,894 / 165,918 | 6,808,052 / 0 | 81 / 0 |
| pragma_tables | 0 / 0 / 0 | 6 / 30 | 326 / 0 | 0 / 0 |
| median_covering_filtered | 0 / 0 / 0 | 657,414 / 1,972,254 | 326 / 0 | 321 / 0 |
| median_index_range | 0 / 0 / 0 | 41,671 / 125,025 | 326 / 0 | 641 / 0 |

Decoded byte counts cover materialized TEXT/BLOB payloads; numeric decoding is represented by field counts. Deferred logical bytes count each metadata consumer; repeated length/typeof uses may count the same field again. Complete record header/payload-bound validation still occurs. Overflow payload acquisition is independent of avoiding materialization.

| Scenario | General projected rows / hash admissions | Sort admissions / comparisons / resident peak B |
| --- | ---: | ---: |
| join | 20,992 / 0 | 0 / 0 / 0 |
| left_join | 2,624 / 0 | 0 / 0 / 0 |
| sort_top100 | 0 / 0 | 34,749 / 601,425 / 16,000 |
| covering_range | 2,511 / 0 | 0 / 0 / 0 |
| or_in | 15,633 / 15,876 | 0 / 0 / 0 |
| correlated_subquery | 5,248 / 0 | 0 / 0 / 0 |
| derived_table | 5,184 / 0 | 0 / 0 / 0 |
| union_all | 5,022 / 0 | 0 / 0 / 0 |
| json_each | 15,552 / 0 | 0 / 0 / 0 |
| json_patch | 0 / 0 | 0 / 0 / 0 |
| pragma_tables | 243 / 0 | 243 / 243 / 909 |
| median_covering_filtered | 321 / 0 | 0 / 0 / 0 |
| median_index_range | 641 / 0 | 0 / 0 / 0 |

OwnedRows counts the general query projection branch, not every row allocation. Bounded top-K uses its separate admission path; a zero OwnedRows counter does not imply zero owned sort outputs. Admissions include replacements across all executions; resident peak is a gauge, not a cumulative allocation count.

## Write, JSON and FTS attribution

| Scenario | JSON parsed bytes / cache hits / copied buffer bytes | FK child entries | Pending posting bytes | FTS4 selected segments / estimated input bytes |
| --- | ---: | ---: | ---: | ---: |
| join | 0 / 0 / 0 | 0 | 0 | 0 / 0 |
| left_join | 0 / 0 / 0 | 0 | 0 | 0 / 0 |
| sort_top100 | 0 / 0 / 0 | 0 | 0 | 0 / 0 |
| covering_range | 0 / 0 / 0 | 0 | 0 | 0 / 0 |
| or_in | 0 / 0 / 0 | 0 | 0 | 0 / 0 |
| correlated_subquery | 0 / 0 / 0 | 0 | 0 | 0 / 0 |
| derived_table | 0 / 0 / 0 | 0 | 0 | 0 / 0 |
| union_all | 0 / 0 / 0 | 0 | 0 | 0 / 0 |
| json_each | 204,606 / 0 / 251,343 | 0 | 0 | 0 / 0 |
| json_patch | 6,809,913 / 165,807 / 13,284,972 | 0 | 0 | 0 / 0 |
| pragma_tables | 0 / 0 / 0 | 0 | 0 | 0 / 0 |
| median_covering_filtered | 0 / 0 / 0 | 0 | 0 | 0 / 0 |
| median_index_range | 0 / 0 / 0 | 0 | 0 | 0 / 0 |

JSON copied bytes count requested byte-buffer copies in the JSON builder (including capacity growth and header compaction), binary edits/patches/nodes, unescape compaction and aggregate output. They exclude scalar byte writes, encoding conversion, input ownership outside JSON and copies of member-reference structs. Same-buffer compaction requests are counted even when the runtime can elide them. This is a logical copy count, not measured memory-bus traffic; “—” means the older instrumented engine did not record it.

| Scenario | Synthetic schema-table parses / metadata-cache hits |
| --- | ---: |
| join | 0 / 0 |
| left_join | 0 / 0 |
| sort_top100 | 0 / 0 |
| covering_range | 0 / 0 |
| or_in | 0 / 0 |
| correlated_subquery | 0 / 0 |
| derived_table | 0 / 0 |
| union_all | 0 / 0 |
| json_each | 0 / 0 |
| json_patch | 0 / 0 |
| pragma_tables | 1 / 80 |
| median_covering_filtered | 0 / 0 |
| median_index_range | 0 / 0 |

The cached object contains the fixed sqlite_schema table definition, not enumeration results. The normal schema refresh still runs before lookup and invalidates this metadata owner.

| Scenario | CHECK evaluations / owned keys | WAL frames / merge output bytes |
| --- | ---: | ---: |
| join | 0 / 0 | 0 / 0 |
| left_join | 0 / 0 | 0 / 0 |
| sort_top100 | 0 / 0 | 0 / 0 |
| covering_range | 0 / 0 | 0 / 0 |
| or_in | 0 / 243 | 0 / 0 |
| correlated_subquery | 0 / 0 | 0 / 0 |
| derived_table | 0 / 0 | 0 / 0 |
| union_all | 0 / 0 | 0 / 0 |
| json_each | 0 / 0 | 0 / 0 |
| json_patch | 0 / 0 | 0 / 0 |
| pragma_tables | 0 / 0 | 0 / 0 |
| median_covering_filtered | 0 / 0 | 0 / 0 |
| median_index_range | 0 / 0 | 0 / 0 |

## Preparation attribution

These are inclusive process totals over all preparation calls, including fixture SQL and nested preparations. They are not exclusive phase costs or per-operation allocation. The normal final reports retain clean fresh-prepare timings. Page-copy/undo and commit phases are measured separately in the pager profile.

| Scenario | Preparations | Metadata rows / query-tree visits / access candidates |
| --- | ---: | ---: |
| join | 2,502 | 2,501 / 2,501 / 10,004 |
| left_join | 2,502 | 2,501 / 2,501 / 5,002 |
| sort_top100 | 2,502 | 2,501 / 2,501 / 2,501 |
| covering_range | 2,502 | 2,501 / 2,501 / 2,501 |
| or_in | 2,502 | 2,501 / 2,501 / 7,503 |
| correlated_subquery | 2,502 | 5,002 / 5,002 / 5,002 |
| derived_table | 2,502 | 5,002 / 5,002 / 5,002 |
| union_all | 2,502 | 5,002 / 5,002 / 5,002 |
| json_each | 2,502 | 2,501 / 2,501 / 5,002 |
| json_patch | 2,502 | 0 / 0 / 0 |
| pragma_tables | 2,502 | 2,501 / 2,501 / 2,501 |
| median_covering_filtered | 2,502 | 2,501 / 2,501 / 2,501 |
| median_index_range | 2,502 | 2,501 / 2,501 / 2,501 |

| Scenario | Phase | Visits | Instrumented ms | Instrumented allocated B |
| --- | --- | ---: | ---: | ---: |
| join | command-ast | 2,502 | 12.936 | 3,762,616 |
| join | input | 2,502 | 1.784 | 402,224 |
| join | loop-planning | 2,501 | 35.352 | 20,353,376 |
| join | name-resolution | 2,501 | 22.582 | 3,423,712 |
| join | program-finalize | 2,502 | 0.058 | 140,112 |
| join | query-binding | 2,502 | 10.514 | 1,520,736 |
| join | resolve-and-optimize | 2,502 | 2.701 | 0 |
| join | schema | 2,502 | 42.921 | 392,224 |
| join | statement-ownership | 2,502 | 1.346 | 600,504 |
| join | tokenize-grammar-parameters | 2,502 | 21.512 | 3,991,200 |
| left_join | command-ast | 2,502 | 13.895 | 3,462,496 |
| left_join | input | 2,502 | 1.458 | 402,224 |
| left_join | loop-planning | 2,501 | 2.090 | 180,312 |
| left_join | name-resolution | 2,501 | 22.252 | 3,523,752 |
| left_join | program-finalize | 2,502 | 0.054 | 140,112 |
| left_join | query-binding | 2,502 | 31.133 | 7,264,000 |
| left_join | resolve-and-optimize | 2,502 | 2.644 | 0 |
| left_join | schema | 2,502 | 37.584 | 392,224 |
| left_join | statement-ownership | 2,502 | 1.309 | 600,504 |
| left_join | tokenize-grammar-parameters | 2,502 | 17.447 | 3,871,152 |
| sort_top100 | command-ast | 2,502 | 12.921 | 2,222,000 |
| sort_top100 | input | 2,502 | 1.305 | 402,224 |
| sort_top100 | loop-planning | 2,501 | 1.665 | 180,160 |
| sort_top100 | name-resolution | 2,501 | 17.032 | 1,521,880 |
| sort_top100 | program-finalize | 2,502 | 0.044 | 140,112 |
| sort_top100 | query-binding | 2,502 | 25.675 | 5,086,112 |
| sort_top100 | resolve-and-optimize | 2,502 | 2.641 | 0 |
| sort_top100 | schema | 2,502 | 37.410 | 392,224 |
| sort_top100 | statement-ownership | 2,502 | 1.329 | 600,504 |
| sort_top100 | tokenize-grammar-parameters | 2,502 | 15.703 | 1,650,264 |
| covering_range | command-ast | 2,502 | 14.884 | 2,644,176 |
| covering_range | input | 2,502 | 1.292 | 402,224 |
| covering_range | loop-planning | 2,501 | 1.708 | 180,160 |
| covering_range | name-resolution | 2,501 | 18.407 | 1,421,840 |
| covering_range | program-finalize | 2,502 | 0.044 | 140,112 |
| covering_range | query-binding | 2,502 | 29.583 | 6,565,688 |
| covering_range | resolve-and-optimize | 2,502 | 2.631 | 0 |
| covering_range | schema | 2,502 | 37.067 | 392,224 |
| covering_range | statement-ownership | 2,502 | 1.305 | 600,504 |
| covering_range | tokenize-grammar-parameters | 2,502 | 16.034 | 2,110,448 |
| or_in | command-ast | 2,502 | 13.681 | 2,284,056 |
| or_in | input | 2,502 | 1.359 | 402,224 |
| or_in | loop-planning | 2,501 | 1.697 | 120,136 |
| or_in | name-resolution | 2,501 | 17.060 | 661,536 |
| or_in | program-finalize | 2,502 | 0.050 | 140,112 |
| or_in | query-binding | 2,502 | 35.250 | 12,928,168 |
| or_in | resolve-and-optimize | 2,502 | 2.697 | 0 |
| or_in | schema | 2,502 | 37.216 | 392,224 |
| or_in | statement-ownership | 2,502 | 1.292 | 600,504 |
| or_in | tokenize-grammar-parameters | 2,502 | 16.250 | 3,711,088 |
| correlated_subquery | command-ast | 2,502 | 12.160 | 3,662,128 |
| correlated_subquery | input | 2,502 | 1.287 | 402,224 |
| correlated_subquery | loop-planning | 2,501 | 0.331 | 120,136 |
| correlated_subquery | name-resolution | 2,501 | 32.753 | 5,795,296 |
| correlated_subquery | program-finalize | 2,502 | 0.056 | 140,112 |
| correlated_subquery | query-binding | 2,502 | 35.184 | 11,070,032 |
| correlated_subquery | resolve-and-optimize | 2,502 | 2.623 | 0 |
| correlated_subquery | schema | 2,502 | 37.344 | 392,224 |
| correlated_subquery | statement-ownership | 2,502 | 1.383 | 600,504 |
| correlated_subquery | tokenize-grammar-parameters | 2,502 | 16.579 | 3,671,072 |
| derived_table | command-ast | 2,502 | 14.203 | 4,783,048 |
| derived_table | input | 2,502 | 1.290 | 402,224 |
| derived_table | loop-planning | 2,501 | 6.628 | 3,241,664 |
| derived_table | name-resolution | 2,501 | 30.631 | 5,541,768 |
| derived_table | program-finalize | 2,502 | 0.055 | 140,112 |
| derived_table | query-binding | 2,502 | 31.333 | 9,227,792 |
| derived_table | resolve-and-optimize | 2,502 | 2.630 | 0 |
| derived_table | schema | 2,502 | 37.180 | 392,224 |
| derived_table | statement-ownership | 2,502 | 1.317 | 600,504 |
| derived_table | tokenize-grammar-parameters | 2,502 | 17.366 | 5,951,984 |
| union_all | command-ast | 2,502 | 13.964 | 4,723,024 |
| union_all | input | 2,502 | 1.272 | 402,224 |
| union_all | loop-planning | 2,501 | 1.889 | 180,072 |
| union_all | name-resolution | 2,501 | 22.014 | 2,823,472 |
| union_all | program-finalize | 2,502 | 0.050 | 140,112 |
| union_all | query-binding | 2,502 | 31.953 | 9,548,904 |
| union_all | resolve-and-optimize | 2,502 | 2.653 | 0 |
| union_all | schema | 2,502 | 37.111 | 392,224 |
| union_all | statement-ownership | 2,502 | 1.342 | 600,504 |
| union_all | tokenize-grammar-parameters | 2,502 | 16.101 | 2,210,488 |
| json_each | command-ast | 2,502 | 13.537 | 4,322,864 |
| json_each | input | 2,502 | 1.316 | 402,224 |
| json_each | loop-planning | 2,501 | 41.453 | 14,110,872 |
| json_each | name-resolution | 2,501 | 30.440 | 6,826,144 |
| json_each | program-finalize | 2,502 | 0.056 | 140,112 |
| json_each | query-binding | 2,502 | 8.875 | 3,021,336 |
| json_each | resolve-and-optimize | 2,502 | 2.707 | 0 |
| json_each | schema | 2,502 | 37.571 | 393,336 |
| json_each | statement-ownership | 2,502 | 1.299 | 600,504 |
| json_each | tokenize-grammar-parameters | 2,502 | 17.012 | 5,651,864 |
| json_patch | command-ast | 2,502 | 11.543 | 2,461,672 |
| json_patch | input | 2,502 | 1.279 | 402,224 |
| json_patch | loop-planning | 2,501 | 1.732 | 120,136 |
| json_patch | name-resolution | 2,501 | 22.471 | 440,088 |
| json_patch | program-finalize | 2,502 | 0.046 | 140,112 |
| json_patch | query-binding | 2,502 | 14.704 | 3,121,472 |
| json_patch | resolve-and-optimize | 2,502 | 2.711 | 0 |
| json_patch | schema | 2,502 | 37.249 | 393,336 |
| json_patch | statement-ownership | 2,502 | 1.304 | 600,504 |
| json_patch | tokenize-grammar-parameters | 2,502 | 15.459 | 1,730,296 |
| pragma_tables | command-ast | 2,502 | 12.468 | 2,781,776 |
| pragma_tables | input | 2,502 | 1.296 | 402,224 |
| pragma_tables | loop-planning | 2,501 | 1.729 | 180,160 |
| pragma_tables | name-resolution | 2,501 | 23.350 | 1,969,872 |
| pragma_tables | program-finalize | 2,502 | 0.052 | 140,112 |
| pragma_tables | query-binding | 2,502 | 29.823 | 8,223,648 |
| pragma_tables | resolve-and-optimize | 2,502 | 2.663 | 0 |
| pragma_tables | schema | 2,502 | 37.582 | 387,144 |
| pragma_tables | statement-ownership | 2,502 | 1.299 | 600,504 |
| pragma_tables | tokenize-grammar-parameters | 2,502 | 16.670 | 2,970,792 |
| median_covering_filtered | command-ast | 2,502 | 11.174 | 2,203,576 |
| median_covering_filtered | input | 2,502 | 1.298 | 402,224 |
| median_covering_filtered | loop-planning | 2,501 | 1.731 | 120,136 |
| median_covering_filtered | name-resolution | 2,501 | 25.339 | 900,272 |
| median_covering_filtered | program-finalize | 2,502 | 0.060 | 140,112 |
| median_covering_filtered | query-binding | 2,502 | 37.976 | 7,084,976 |
| median_covering_filtered | resolve-and-optimize | 2,502 | 2.696 | 0 |
| median_covering_filtered | schema | 2,502 | 37.228 | 387,144 |
| median_covering_filtered | statement-ownership | 2,502 | 1.596 | 600,504 |
| median_covering_filtered | tokenize-grammar-parameters | 2,502 | 16.398 | 1,570,232 |
| median_index_range | command-ast | 2,502 | 11.244 | 2,003,496 |
| median_index_range | input | 2,502 | 1.334 | 402,224 |
| median_index_range | loop-planning | 2,501 | 1.723 | 120,136 |
| median_index_range | name-resolution | 2,501 | 25.442 | 1,000,312 |
| median_index_range | program-finalize | 2,502 | 0.064 | 140,112 |
| median_index_range | query-binding | 2,502 | 31.933 | 6,606,136 |
| median_index_range | resolve-and-optimize | 2,502 | 2.708 | 0 |
| median_index_range | schema | 2,502 | 37.549 | 393,336 |
| median_index_range | statement-ownership | 2,502 | 1.325 | 600,504 |
| median_index_range | tokenize-grammar-parameters | 2,502 | 16.418 | 1,570,232 |

Native cold VM steps remain in raw query reports and have a different scope.

Hashed work manifest (`benchmarks/results/m17-mid-c21-attribution-mid-manifest.json`)
