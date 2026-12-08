# M8 optimization: indexed access, execution ownership and windows

This follow-up starts from the previous optimization's final engine (`000daa43`),
not from the original M8 implementation. Development and measurements remain local
to macOS arm64, Apple M4 Max, .NET 10 Release with tiered compilation disabled.
SQLite 3.54.0, source ID `be8d059e9a49`, remains the native reference. Production
query execution stays managed. The common-workload 1.2× objective remains open.

The [previous optimization](performance-m8-optimization.md) and
[original implementation report](performance-m8.md) retain their original baselines
and results. Ratios here mean **managed median time / native median time**.
Managed-time changes compare the two managed engines directly; a change in the
native denominator alone is not an engine improvement.

## Source comparisons and retained changes

| SQLite behavior | Managed change | Conditions and remaining limits |
| --- | --- | --- |
| [wherecode.c `disableTerm`](../../vendor/sqlite/source/src/wherecode.c) marks constraints already enforced by a loop; all required child terms must be satisfied. | [QueryResiduals](../../src/PumaDB/Api/Database.QueryResiduals.cs) tracks original AST terms and removes only proven equality, range, scalar-list IN, IS NULL and complete BETWEEN predicates. | Affinity-changing comparisons, partial BETWEEN proofs, OR unions, automatic/virtual indexes, LIKE-derived ranges, tuple terms and subquery IN retain residuals. Outer-join post-filters still run after null extension. |
| Native SeekGT/SeekLT and range termination enforce strict bounds and reject NULL range values. | [Planner/access iteration](../../src/PumaDB/Api/Database.Planner.cs) uses exclusive prefix seeks and handles NULLs before table access. Decoded index cells supply prefix comparison instead of decoding the same record again. | Ascending/descending indexes, duplicate keys, storage classes and collations retain differential coverage. IS TRUE/FALSE uses truth semantics, so it is excluded from equality seeking. |
| [expr.c indexed-expression lookup](../../vendor/sqlite/source/src/expr.c) and covering-index analysis avoid unnecessary table reads. | Proven predicates can remove the last table-column dependency and make expression-index access covering. The `v%17=3` fixture returns rowids directly from its index. | This is dependency elimination, not general expression-cell substitution. Selecting the original value or a computed expression, or retaining an unproven residual, can still require the table. Recompute liveness only for non-covering candidate indexes. |
| VDBE OpenRead cursors and seek registers survive nested-loop iterations. | [QueryAccessFrame](../../src/PumaDB/Api/Database.QueryAccessFrame.cs) pools cursors, keys and decode scratch within one execution; key operands bind to the actual left/outer scope. | Frames are rented exclusively with a stack per access path, returned in `finally`, and cleared on return/reset. They do not pin pages or retain borrowed records. Interleaved statements have independent execution contexts. |
| [select.c](../../vendor/sqlite/source/src/select.c) consumes input registers and owns materialized results. | Pure bound join consumers reuse private input/join rows, then copy projected results. Correlated access can reuse its private value cells. Metadata and row layouts are allocated only where consumed. | Aggregates, functions, virtual modules and retaining consumers keep their ownership paths unless separately proven safe. Stored result arrays, null-extension semantics, spill data and aggregate representative rows remain owned. |
| GROUP BY uses current/previous key registers; `pushOntoSorter` tests the cutoff before building a result record. | Ordered aggregation reuses two key arrays. Pure top-N projection borrows registers/key scratch until heap admission, then creates owned arrays. | Unordered grouping still owns sorter keys. Expressions are evaluated with the same contracts; this does not skip volatile/erroring calls. A growing heap falls back to bounded external runs. |
| [window.c `row_numberStepFunc`](../../vendor/sqlite/source/src/window.c) is a counter; final SELECT ordering follows window evaluation. | `row_number()` bypasses peer/frame bookkeeping. Window output uses bounded top-N sorting only when the known input count exceeds LIMIT+OFFSET. | Full partitions and other annotations are computed first. Small compatible-lookahead frames keep ordinary sorting. ROWS/RANGE/GROUPS, exclusions, DISTINCT, offsets and spill behavior remain covered. |

The partial-index benchmark continues to choose the covering `t_k_v` range in
both engines. Its improvement comes from execution work, not forcing a different
index. General expression-index substitution and a narrower residual-first index
decoder remain future work.

## Correctness and regression investigation

The final engine passes **1,764/1,764 tests, zero skips**, and the Release solution
build has **zero warnings and errors**. New tests in
[QueryAccessResidualTests](../../tests/PumaDB.Tests/QueryAccessResidualTests.cs) cover
range endpoints, NULL/mixed storage classes, three collations, partial BETWEEN
proofs, expression-index covering and non-covering access, outer joins, correlated
scope, interleaved statements, early reset, one-page caches and retained results.
[QuerySpillTests](../../tests/PumaDB.Tests/QuerySpillTests.cs) adds window LIMIT/offset,
full-partition annotations, peer behavior and small/large-budget comparisons.
The existing corruption, durability, callback, parameter and spill-failure suites
remain enabled.

Two regressions were detected while progressing:

- The first complete control sweep found 24-index preparation **31–41% slower**.
  Recomputing required columns for every already-covering candidate was redundant.
  The final checkpoint limits this analysis to non-covering candidates; the final
  control and repeat tables below retain the evidence for the fix.
- Applying a heap to a small window whose input already fits LIMIT added work.
  Window output now checks its known input count before enabling the heap.

A setup experiment also produced a +10.4% join timing in one comparison. Three
additional process-order-alternating pairs measured −3.5%, −1.2% and +1.4%; the
original and repeat reports are retained. A 5.5–6.5% window-ranking drift between
those checkpoints motivated the direct window source comparison and the final
window changes. These diagnostic comparisons do not replace the final paired
measurements.

<!-- GENERATED MEASUREMENTS FOLLOW -->

## Final query execution

The primary and opposite-process-order repeat use the same final engine and
unchanged harnesses. All 19 query checksums and row counts match native SQLite.
All samples, SQL and chosen plans remain in the linked raw reports.

| Scenario | Starting engine / native | Final / native | Final repeat / native | Managed time change | Repeat change |
| --- | ---: | ---: | ---: | ---: | ---: |
| scan | 0.70× | 0.72× | 0.71× | +2.6% | +2.5% |
| aggregate | 4.33× | 4.42× | 4.60× | -0.2% | +1.1% |
| sort_top100 | 2.75× | 2.54× | 2.70× | -7.3% | -5.9% |
| join | 3.71× | 2.80× | 2.77× | -25.6% | -24.6% |
| left_join | 5.74× | 4.47× | 4.36× | -23.8% | -22.4% |
| full_join | 1.77× | 1.59× | 1.60× | -7.9% | -7.4% |
| distinct_collation | 1.01× | 1.00× | 1.02× | +0.7% | +2.2% |
| covering_range | 2.68× | 2.18× | 2.20× | -18.1% | -22.0% |
| expression_index | 4.22× | 2.21× | 2.08× | -47.6% | -50.1% |
| partial_index | 7.95× | 5.59× | 5.75× | -29.5% | -24.9% |
| or_in | 3.62× | 3.49× | 3.33× | -4.8% | -6.7% |
| correlated_subquery | 6.17× | 4.86× | 4.91× | -21.4% | -18.7% |
| derived_table | 5.23× | 5.23× | 5.39× | -1.9% | +4.0% |
| union_all | 3.41× | 2.95× | 2.92× | -11.8% | -10.5% |
| intersect | 0.56× | 0.54× | 0.53× | -3.7% | -7.8% |
| cte_materialized | 4.22× | 4.07× | 4.32× | -3.8% | +2.1% |
| recursive_cte | 1.58× | 1.52× | 1.54× | -5.5% | -2.8% |
| window_rank | 3.76× | 3.58× | 3.45× | -4.9% | -9.5% |
| window_frame | 2.12× | 2.17× | 2.21× | -0.1% | +2.8% |

## Preparation, measured separately

The primary and opposite-process-order repeat use the same final engine and
unchanged harnesses. All 19 query checksums and row counts match native SQLite.
All samples, SQL and chosen plans remain in the linked raw reports.

| Scenario | Starting engine / native | Final / native | Final repeat / native | Managed time change | Repeat change |
| --- | ---: | ---: | ---: | ---: | ---: |
| scan | 1.69× | 1.75× | 1.62× | +3.4% | -1.3% |
| aggregate | 3.44× | 3.38× | 3.38× | -0.8% | +3.2% |
| sort_top100 | 2.51× | 2.48× | 2.45× | +0.1% | +0.5% |
| join | 13.88× | 14.55× | 14.56× | -0.0% | -1.7% |
| left_join | 5.59× | 5.36× | 5.31× | -0.6% | -3.9% |
| full_join | 4.30× | 4.29× | 4.17× | -0.5% | -4.5% |
| distinct_collation | 2.54× | 2.56× | 2.66× | +2.1% | -5.2% |
| covering_range | 4.30× | 4.21× | 4.17× | +2.6% | -8.5% |
| expression_index | 4.38× | 4.38× | 4.22× | +0.5% | -3.4% |
| partial_index | 4.39× | 4.61× | 4.68× | +2.5% | +4.7% |
| or_in | 3.93× | 4.33× | 4.34× | +7.8% | +7.6% |
| correlated_subquery | 4.81× | 4.88× | 4.87× | +0.4% | -4.4% |
| derived_table | 3.73× | 3.86× | 3.85× | +2.1% | +3.2% |
| union_all | 5.49× | 5.24× | 5.34× | -1.5% | -2.4% |
| intersect | 3.52× | 3.49× | 3.45× | -3.0% | -0.4% |
| cte_materialized | 4.03× | 4.42× | 4.25× | +3.2% | +1.5% |
| recursive_cte | 3.74× | 3.96× | 4.05× | +1.4% | +1.6% |
| window_rank | 1.52× | 1.53× | 1.56× | -0.3% | +7.0% |
| window_frame | 1.77× | 1.89× | 1.85× | +5.0% | +4.9% |

No M8 query exceeds a +10% managed-time increase in either phase of either
final pair. Small timing increases remain, including scan execution at about
+2.5%; the data do not establish zero regression at every scale. Aggregation
and derived/CTE aggregation allocate much less, but their execution-time changes
are small or variable. Their native ratios remain well above the target.

## Allocation per prepared execution

Managed GC allocation is separate from native allocation and peak working memory.

| Scenario | Starting bytes | Final bytes | Change |
| --- | ---: | ---: | ---: |
| scan | 0 | 0 | 0 bytes |
| aggregate | 363,424 | 248,240 | -31.7% |
| sort_top100 | 518,592 | 169,016 | -67.4% |
| join | 584,960 | 284,360 | -51.4% |
| left_join | 97,992 | 78,952 | -19.4% |
| full_join | 1,989,264 | 1,970,224 | -1.0% |
| distinct_collation | 193,792 | 193,624 | -0.1% |
| covering_range | 7,688 | 7,528 | -2.1% |
| expression_index | 14,016 | 13,768 | -1.8% |
| partial_index | 53,616 | 51,312 | -4.3% |
| or_in | 47,464 | 46,952 | -1.1% |
| correlated_subquery | 554,352 | 479,824 | -13.4% |
| derived_table | 293,256 | 177,744 | -39.4% |
| union_all | 10,264 | 9,744 | -5.1% |
| intersect | 14,864 | 14,344 | -3.5% |
| cte_materialized | 348,008 | 231,792 | -33.4% |
| recursive_cte | 77,128 | 76,488 | -0.8% |
| window_rank | 3,328,144 | 3,127,888 | -6.0% |
| window_frame | 112,136 | 112,248 | +0.1% |

## Tracked implementation checkpoints

Checkpoint ratios have independent native denominators. Use the final managed-time
comparisons above to assess the net improvement. Every checkpoint retains all 19
queries and both prepare/execute phases.

| Checkpoint | Change | Expression index | Partial fixture | Join | Correlated | Top 100 | Window rank |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Stage 1 (`benchmarks/results/m8-opt2-stage1-queries.json`) | Proven residuals and expression-index covering | 2.40× | 6.10× | 3.52× | 5.47× | 2.95× | 3.88× |
| Stage 2 (`benchmarks/results/m8-opt2-stage2-queries.json`) | Exclusive seeks, decoded prefixes, bound keys and cursor frames | 2.12× | 5.65× | 3.06× | 5.08× | 2.91× | 3.68× |
| Stage 3 (`benchmarks/results/m8-opt2-stage3-queries.json`) | Group registers and delayed top-N ownership | 2.16× | 5.52× | 2.99× | 4.92× | 2.59× | 3.75× |
| Stage 4 (`benchmarks/results/m8-opt2-stage4-queries.json`) | Pure join input/row reuse | 2.03× | 5.50× | 2.85× | 4.89× | 2.59× | 3.61× |
| Stage 5 (`benchmarks/results/m8-opt2-stage5-queries.json`) | Lazy metadata/layout and pooled private values | 2.21× | 5.61× | 3.23× | 4.97× | 2.68× | 3.92× |
| Stage 6 (`benchmarks/results/m8-opt2-stage6-queries.json`) | Window row-number counter and bounded final sort | 1.95× | 5.66× | 2.87× | 4.85× | 2.67× | 3.45× |
| Stage 7 (`benchmarks/results/m8-opt2-final-primary-current-queries.json`) | Gate candidate liveness work and avoid unnecessary small-window heaps | 2.21× | 5.59× | 2.80× | 4.86× | 2.54× | 3.58× |

## Earlier-layer regression flags and repeats

Both complete 179-scenario sweeps are retained: the stage-6 candidate and the
final stage-7 engine. The following table includes every final primary or repeat
increase above 10%, preserving each original result instead of replacing it.

| Control | Final / native | Primary change | Repeat / native | Repeat change |
| --- | ---: | ---: | ---: | ---: |
| exact_span_page_edge_decode / exact_span_page_edge / decode | 1.98× | -2.3% | 2.21× | +11.5% |
| hot_16_pages / native-default | 2.01× | +10.7% | 2.02× | +0.9% |
| cursor_scan_owned_native_control | 0.68× | +14.3% | 0.63× | +3.2% |
| table_query_24_indexes / held_read / preencoded_utf8 | 1.63× | +10.0% | 1.60× | +9.5% |

The owned hot-page read repeats at +0.9%, and the native-owned scan diagnostic
at +3.2%. The page-edge varint repeat alone rose 11.5%; two additional focused
pairs measured +2.2% and +0.7% (1.88× and 1.90× native). No production primitive
or B-tree code changed. These results do not identify a persistent added slowdown;
the raw outliers, checksums, zero-allocation data and process-order manifests remain.
Native-owned controls are diagnostics with a different ownership contract and do
not replace the original B-tree ratios.

The 24-index preparation fix reduces the stage-6 31–41% regression to −1.7% through
+10.0% in the final primary run and +2.0% through +9.5% in the repeat. Allocation
is 72 bytes per prepare above the starting engine (down from 840 additional bytes
before the fix). This residual preparation cost is disclosed, not called parity.

Stage-6 declared INTEGER/NUMERIC affinity timing flags did not recur in the final
sweep/repeat. Existing M1–M7 target gaps remain; stable controls do not close them.

## Complete final M1–M7 control matrix

All 179 primary scenarios are listed below. Durability, input representation and
reference contracts are part of scenario identity. Targeted repeats are linked
with their groups; raw reports retain samples and GC/I/O diagnostics.

### M1 original varints

Current (`benchmarks/results/m8-opt2-verified-current-m1-codecs.json`) · Baseline (`benchmarks/results/m8-opt2-verified-baseline-m1-codecs.json`)
· Repeat current (`benchmarks/results/m8-opt2-repeat-current-m1-codecs.json`) · Repeat baseline (`benchmarks/results/m8-opt2-repeat-baseline-m1-codecs.json`)

| Scenario | Starting / native | Final / native | Managed time change |
| --- | ---: | ---: | ---: |
| varint_encode_decode | 0.54× | 0.52× | +0.7% |

### M1 bounded varints

Current (`benchmarks/results/m8-opt2-verified-current-m1-codecs-representative.json`) · Baseline (`benchmarks/results/m8-opt2-verified-baseline-m1-codecs-representative.json`)
· Repeat current (`benchmarks/results/m8-opt2-repeat-current-m1-codecs-representative.json`) · Repeat baseline (`benchmarks/results/m8-opt2-repeat-baseline-m1-codecs-representative.json`)

| Scenario | Starting / native | Final / native | Managed time change |
| --- | ---: | ---: | ---: |
| original_6_7_byte_encode / original_6_7_byte / encode | 0.43× | 0.50× | -0.5% |
| original_6_7_byte_decode / original_6_7_byte / decode | 1.43× | 1.45× | +3.9% |
| original_6_7_byte_encode_decode / original_6_7_byte / encode_decode | 0.49× | 0.52× | +1.7% |
| mixed_1_9_byte_encode / mixed_1_9_byte / encode | 0.70× | 0.68× | +1.5% |
| mixed_1_9_byte_decode / mixed_1_9_byte / decode | 1.50× | 1.60× | +7.8% |
| mixed_1_9_byte_encode_decode / mixed_1_9_byte / encode_decode | 0.57× | 0.54× | -2.2% |
| packed_record_header_encode / packed_record_header / encode | 1.54× | 1.53× | -0.4% |
| packed_record_header_decode / packed_record_header / decode | 2.77× | 2.55× | -8.0% |
| packed_record_header_encode_decode / packed_record_header / encode_decode | 1.52× | 1.70× | +0.9% |
| exact_span_page_edge_encode / exact_span_page_edge / encode | 0.71× | 0.69× | +3.5% |
| exact_span_page_edge_decode / exact_span_page_edge / decode | 2.01× | 1.98× | -2.3% |
| exact_span_page_edge_encode_decode / exact_span_page_edge / encode_decode | 0.56× | 0.59× | -0.0% |

### M1 owned records

Current (`benchmarks/results/m8-opt2-verified-current-m1-codecs-records.json`) · Baseline (`benchmarks/results/m8-opt2-verified-baseline-m1-codecs-records.json`)
· Repeat current (`benchmarks/results/m8-opt2-repeat-current-m1-codecs-records.json`) · Repeat baseline (`benchmarks/results/m8-opt2-repeat-baseline-m1-codecs-records.json`)

| Scenario | Starting / native | Final / native | Managed time change |
| --- | ---: | ---: | ---: |
| record_numeric_row_encode_owned / numeric_row / encode_owned | 0.58× | 0.58× | +1.7% |
| record_numeric_row_decode_owned / numeric_row / decode_owned | 0.72× | 0.73× | +6.5% |
| record_text_blob_row_encode_owned / text_blob_row / encode_owned | 0.52× | 0.52× | +0.9% |
| record_text_blob_row_decode_owned / text_blob_row / decode_owned | 0.47× | 0.50× | +4.7% |
| record_wide_header_encode_owned / wide_header / encode_owned | 0.81× | 0.82× | +2.0% |
| record_wide_header_decode_owned / wide_header / decode_owned | 0.95× | 0.93× | +1.0% |
| record_wide_numeric_encode_owned / wide_numeric / encode_owned | 2.17× | 1.98× | -2.6% |
| record_wide_numeric_decode_owned / wide_numeric / decode_owned | 0.98× | 0.99× | +1.4% |
| record_wide_alternating_nulls_encode_owned / wide_alternating_nulls / encode_owned | 2.09× | 2.11× | +3.1% |
| record_wide_alternating_nulls_decode_owned / wide_alternating_nulls / decode_owned | 0.83× | 0.84× | +1.4% |
| record_wide_mixed_numeric_encode_owned / wide_mixed_numeric / encode_owned | 1.85× | 1.80× | +2.3% |
| record_wide_mixed_numeric_decode_owned / wide_mixed_numeric / decode_owned | 1.03× | 1.01× | -1.1% |
| record_wide_all_nulls_encode_owned / wide_all_nulls / encode_owned | 0.80× | 0.77× | +1.2% |
| record_wide_all_nulls_decode_owned / wide_all_nulls / decode_owned | 0.70× | 0.68× | +0.1% |
| record_wide_constants_encode_owned / wide_constants / encode_owned | 1.89× | 1.81× | +0.2% |
| record_wide_constants_decode_owned / wide_constants / decode_owned | 0.85× | 0.84× | +0.2% |

### M1 affinity/text

Current (`benchmarks/results/m8-opt2-verified-current-m1-codecs-values.json`) · Baseline (`benchmarks/results/m8-opt2-verified-baseline-m1-codecs-values.json`)
· Repeat current (`benchmarks/results/m8-opt2-repeat-current-m1-codecs-values.json`) · Repeat baseline (`benchmarks/results/m8-opt2-repeat-baseline-m1-codecs-values.json`)

| Scenario | Starting / native | Final / native | Managed time change |
| --- | ---: | ---: | ---: |
| decimal_affinity_utf8 | 0.92× | 0.98× | +6.2% |
| decimal_affinity_utf16le | 1.07× | 1.10× | +3.1% |
| integer_affinity_utf8 | 0.71× | 0.76× | +5.5% |
| integer_affinity_utf16le | 1.05× | 1.11× | +1.7% |
| text_utf8_to_utf16le | 1.02× | 1.04× | +0.6% |
| text_utf16le_to_utf8 | 0.96× | 0.97× | +0.6% |
| text_utf16le_ascii_to_utf8 | 0.62× | 0.62× | +1.3% |
| text_utf16le_short_to_utf8 | 1.71× | 1.61× | -5.0% |
| text_utf16le_dense_to_utf8 | 1.12× | 1.11× | +1.7% |
| text_utf16be_to_utf8 | 1.23× | 1.22× | +0.1% |
| text_utf16be_short_to_utf8 | 1.63× | 1.60× | +5.6% |
| text_utf16be_ascii_to_utf8 | 0.84× | 0.83× | +0.1% |
| text_utf16be_dense_to_utf8 | 1.23× | 1.32× | +0.6% |
| text_utf16be_long_to_utf8 | 1.04× | 1.04× | -0.0% |
| declared_affinity | 0.65× | 0.46× | -7.3% |
| declared_affinity_integer | 0.89× | 0.70× | -12.5% |
| declared_affinity_text | 1.00× | 0.91× | -7.8% |
| declared_affinity_varchar | 0.83× | 0.70× | -2.6% |
| declared_affinity_blob | 0.86× | 0.76× | -7.9% |
| declared_affinity_real | 0.79× | 0.79× | +0.0% |
| declared_affinity_numeric | 1.11× | 0.93× | -11.6% |
| declared_affinity_late_int | 0.46× | 0.45× | -4.5% |
| decimal_signed_utf8 | 1.11× | 1.13× | +2.0% |
| decimal_whitespace_utf8 | 1.21× | 1.10× | -5.0% |
| decimal_exponent_utf8 | 1.14× | 1.19× | -1.6% |
| integer_boundary_utf8 | 0.98× | 0.99× | +0.9% |
| decimal_long_utf8 | 0.73× | 0.71× | -2.7% |

### M1 comparisons

Current (`benchmarks/results/m8-opt2-verified-current-m1-codecs-comparisons.json`) · Baseline (`benchmarks/results/m8-opt2-verified-baseline-m1-codecs-comparisons.json`)
· Repeat current (`benchmarks/results/m8-opt2-repeat-current-m1-codecs-comparisons.json`) · Repeat baseline (`benchmarks/results/m8-opt2-repeat-baseline-m1-codecs-comparisons.json`)

| Scenario | Starting / native | Final / native | Managed time change |
| --- | ---: | ---: | ---: |
| mixed_storage_class_compare | 1.24× | 1.20× | +1.5% |

### M1 checksums

Current (`benchmarks/results/m8-opt2-verified-current-m1-codecs-checksums.json`) · Baseline (`benchmarks/results/m8-opt2-verified-baseline-m1-codecs-checksums.json`)
· Repeat current (`benchmarks/results/m8-opt2-repeat-current-m1-codecs-checksums.json`) · Repeat baseline (`benchmarks/results/m8-opt2-repeat-baseline-m1-codecs-checksums.json`)

| Scenario | Starting / native | Final / native | Managed time change |
| --- | ---: | ---: | ---: |
| wal_checksum_8_little_endian | 1.35× | 1.33× | -0.6% |
| wal_checksum_8_big_endian | 1.35× | 1.35× | -0.1% |
| wal_checksum_24_little_endian | 1.11× | 1.13× | +1.9% |
| wal_checksum_24_big_endian | 1.11× | 1.11× | -0.4% |
| wal_checksum_40_little_endian | 1.00× | 1.00× | -0.0% |
| wal_checksum_40_big_endian | 1.00× | 0.99× | -0.2% |
| wal_checksum_512_little_endian | 1.04× | 1.04× | +0.1% |
| wal_checksum_512_big_endian | 0.77× | 0.77× | -0.0% |
| wal_checksum_4096_little_endian | 1.00× | 1.02× | +0.4% |
| wal_checksum_4096_big_endian | 0.74× | 0.74× | +0.1% |
| wal_checksum_65536_little_endian | 1.01× | 1.01× | -0.2% |
| wal_checksum_65536_big_endian | 0.74× | 0.73× | -0.8% |

### M2 VFS

Current (`benchmarks/results/m8-opt2-verified-current-m2-vfs.json`) · Baseline (`benchmarks/results/m8-opt2-verified-baseline-m2-vfs.json`)

| Scenario | Starting / native | Final / native | Managed time change |
| --- | ---: | ---: | ---: |
| warm_pread_4096 | 1.05× | 1.03× | +2.7% |
| warm_pwrite_4096 | 1.01× | 1.01× | +1.2% |
| file_length | 1.06× | 1.07× | -0.3% |
| shared_lock_unlock | 1.10× | 1.10× | +0.5% |
| already_held_shared_lock | 2.25× | 2.25× | +0.5% |
| shared_owner_churn | 56.45× | 56.95× | -1.6% |
| canonical_path_has_moved | 1.01× | 1.01× | -0.4% |
| database_already_held_shared_lock | 2.00× | 2.00× | -0.2% |
| database_shared_owner_churn | 2.21× | 2.28× | +2.9% |
| database_shared_lock_unlock | 1.10× | 1.08× | -0.5% |

### M3 pager/WAL

Current (`benchmarks/results/m8-opt2-verified-current-m3-pager.json`) · Baseline (`benchmarks/results/m8-opt2-verified-baseline-m3-pager.json`)
· Repeat current (`benchmarks/results/m8-opt2-repeat-current-m3-pager.json`) · Repeat baseline (`benchmarks/results/m8-opt2-repeat-baseline-m3-pager.json`)

| Scenario | Starting / native | Final / native | Managed time change |
| --- | ---: | ---: | ---: |
| hot_16_pages / native-default | 2.04× | 2.01× | +10.7% |
| cyclic_64_pages_cache_8 / native-default | 1.07× | 1.07× | +1.3% |
| hot_16_pages_copy_range / native-default | 0.97× | 1.06× | +9.5% |
| cyclic_64_pages_cache_8_copy_range / native-default | 1.07× | 1.08× | -0.3% |
| batch_16_pages / NORMAL / native-default | 1.13× | 0.94× | -31.8% |
| growing_wal_300_commits / NORMAL / native-default | 1.23× | 1.33× | -8.5% |
| growing_wal_3000_commits / NORMAL / native-default | 1.30× | 1.33× | -2.5% |
| batch_16_pages / FULL / native-default | 1.02× | 0.97× | -4.2% |
| growing_wal_300_commits / FULL / native-default | 1.23× | 1.21× | -6.6% |
| growing_wal_3000_commits / FULL / native-default | 1.15× | 1.04× | +0.1% |
| batch_16_pages / FULL / conservative-psow-0 | 0.97× | 0.97× | +1.8% |
| growing_wal_300_commits / FULL / conservative-psow-0 | 1.10× | 1.05× | -2.4% |
| growing_wal_3000_commits / FULL / conservative-psow-0 | 1.05× | 1.09× | +5.9% |

### M4 B-tree

Current (`benchmarks/results/m8-opt2-verified-current-m4-btree.json`) · Baseline (`benchmarks/results/m8-opt2-verified-baseline-m4-btree.json`)
· Repeat current (`benchmarks/results/m8-opt2-repeat-current-m4-btree.json`) · Repeat baseline (`benchmarks/results/m8-opt2-repeat-baseline-m4-btree.json`)

| Scenario | Starting / native | Final / native | Managed time change |
| --- | ---: | ---: | ---: |
| insert_3000_single_transaction / NORMAL | 0.97× | 0.97× | +3.0% |
| insert_3000_single_transaction / FULL | 0.98× | 1.02× | +6.2% |
| rowid_random_seek_copy_payload | 1.31× | 1.26× | +2.7% |
| cursor_scan_copy_payload | 1.68× | 1.57× | +2.6% |
| rowid_random_seek_owned_native_control | 1.00× | 0.96× | +0.5% |
| cursor_scan_owned_native_control | 0.61× | 0.68× | +14.3% |

### M4 original index-prefix search

Current (`benchmarks/results/m8-opt2-verified-current-m4-indexes.json`) · Baseline (`benchmarks/results/m8-opt2-verified-baseline-m4-indexes.json`)

| Scenario | Starting / native | Final / native | Managed time change |
| --- | ---: | ---: | ---: |
| integer_index_random_prefix_seek_copy_record | 1.40× | 1.39× | -1.5% |

### M4 native-owned index diagnostic

Current (`benchmarks/results/m8-opt2-verified-current-m4-indexes-owned.json`) · Baseline (`benchmarks/results/m8-opt2-verified-baseline-m4-indexes-owned.json`)

| Scenario | Starting / native | Final / native | Managed time change |
| --- | ---: | ---: | ---: |
| integer_index_owned_native_control | 1.12× | 1.14× | +1.5% |

### M5 preparation

Current (`benchmarks/results/m8-opt2-verified-current-m5-prepare.json`) · Baseline (`benchmarks/results/m8-opt2-verified-baseline-m5-prepare.json`)
· Repeat current (`benchmarks/results/m8-opt2-repeat-current-m5-prepare.json`) · Repeat baseline (`benchmarks/results/m8-opt2-repeat-baseline-m5-prepare.json`)

| Scenario | Starting / native | Final / native | Managed time change |
| --- | ---: | ---: | ---: |
| aliased_expression / held_read / string | 1.19× | 1.16× | -4.8% |
| aliased_expression / held_read / preencoded_utf8 | 1.20× | 1.10× | -7.7% |
| aliased_expression / autocommit / string | 1.14× | 1.16× | +2.0% |
| aliased_expression / autocommit / preencoded_utf8 | 1.11× | 1.12× | -1.8% |
| unaliased_expression / held_read / string | 1.09× | 1.01× | -5.0% |
| unaliased_expression / held_read / preencoded_utf8 | 1.10× | 1.07× | -2.9% |
| unaliased_expression / autocommit / string | 1.09× | 1.03× | -2.1% |
| unaliased_expression / autocommit / preencoded_utf8 | 1.19× | 1.08× | -3.8% |
| table_point_query / held_read / string | 1.63× | 1.59× | -2.6% |
| table_point_query / held_read / preencoded_utf8 | 1.63× | 1.63× | -1.3% |
| table_point_query / autocommit / string | 1.65× | 1.65× | -0.7% |
| table_point_query / autocommit / preencoded_utf8 | 1.64× | 1.64× | -2.4% |
| wide_projection_16 / held_read / string | 1.37× | 1.34× | -1.0% |
| wide_projection_16 / held_read / preencoded_utf8 | 1.38× | 1.40× | +0.7% |
| wide_projection_16 / autocommit / string | 1.37× | 1.37× | +2.7% |
| wide_projection_16 / autocommit / preencoded_utf8 | 1.30× | 1.37× | +2.3% |
| named_projection_16 / held_read / string | 1.31× | 1.26× | -4.5% |
| named_projection_16 / held_read / preencoded_utf8 | 1.25× | 1.29× | -4.4% |
| named_projection_16 / autocommit / string | 1.28× | 1.29× | +0.1% |
| named_projection_16 / autocommit / preencoded_utf8 | 1.30× | 1.29× | +1.7% |
| named_projection_64 / held_read / string | 0.62× | 0.60× | -3.3% |
| named_projection_64 / held_read / preencoded_utf8 | 0.62× | 0.62× | +0.9% |
| named_projection_64 / autocommit / string | 0.63× | 0.61× | -1.5% |
| named_projection_64 / autocommit / preencoded_utf8 | 0.61× | 0.63× | +5.4% |
| table_query_24_indexes / held_read / string | 1.57× | 1.47× | -1.7% |
| table_query_24_indexes / held_read / preencoded_utf8 | 1.51× | 1.63× | +10.0% |
| table_query_24_indexes / autocommit / string | 1.55× | 1.59× | +4.2% |
| table_query_24_indexes / autocommit / preencoded_utf8 | 1.52× | 1.63× | +6.0% |
| first_statement_long_tail / held_read / string | 1.54× | 1.32× | -12.1% |
| first_statement_long_tail / held_read / preencoded_utf8 | 2.57× | 2.76× | +3.6% |
| first_statement_long_tail / autocommit / string | 1.39× | 1.44× | -1.8% |
| first_statement_long_tail / autocommit / preencoded_utf8 | 2.50× | 2.79× | +7.5% |
| first_statement_late_unicode_tail / held_read / string | 1.39× | 1.39× | -1.8% |
| first_statement_late_unicode_tail / held_read / preencoded_utf8 | 2.63× | 2.75× | +1.2% |
| first_statement_late_unicode_tail / autocommit / string | 1.41× | 1.41× | -2.4% |
| first_statement_late_unicode_tail / autocommit / preencoded_utf8 | 2.64× | 2.71× | -0.2% |
| first_statement_long_tail_read_sql / held_read / string | 1.42× | 1.40× | -2.8% |
| first_statement_long_tail_read_sql / held_read / preencoded_utf8 | 2.56× | 2.71× | -5.5% |
| first_statement_long_tail_read_sql / autocommit / string | 1.45× | 1.39× | -3.5% |
| first_statement_long_tail_read_sql / autocommit / preencoded_utf8 | 2.55× | 2.73× | +2.8% |
| first_statement_quoted_semicolon_tail / held_read / string | 1.66× | 1.68× | +1.1% |
| first_statement_quoted_semicolon_tail / held_read / preencoded_utf8 | 3.42× | 3.57× | +2.3% |
| first_statement_quoted_semicolon_tail / autocommit / string | 1.69× | 1.65× | -0.4% |
| first_statement_quoted_semicolon_tail / autocommit / preencoded_utf8 | 3.33× | 3.58× | +4.9% |

### M6 execution

Current (`benchmarks/results/m8-opt2-verified-current-m6-execution.json`) · Baseline (`benchmarks/results/m8-opt2-verified-baseline-m6-execution.json`)

| Scenario | Starting / native | Final / native | Managed time change |
| --- | ---: | ---: | ---: |
| prepared_expression_held_read | 0.99× | 0.96× | +1.0% |
| prepared_expression_autocommit | 1.06× | 1.02× | -2.0% |
| prepared_primary_key_lookup | 1.12× | 1.07× | -2.2% |
| prepared_narrow_scan_ordered | 1.09× | 1.03× | -7.8% |
| prepared_narrow_scan_unordered | 1.07× | 1.06× | -6.7% |
| prepared_wide_projection_scan_unordered | 0.64× | 0.60× | -2.6% |
| sparse_parameter_name_and_index | 0.36× | 0.34× | +5.6% |

### M7 DML

Current (`benchmarks/results/m8-opt2-verified-current-m7-dml.json`) · Baseline (`benchmarks/results/m8-opt2-verified-baseline-m7-dml.json`)

| Scenario | Starting / native | Final / native | Managed time change |
| --- | ---: | ---: | ---: |
| strict_checked_generated_unique_insert / NORMAL | 1.09× | 1.16× | +0.1% |
| after_insert_trigger_audit / NORMAL | 1.01× | 1.04× | +1.7% |
| indexed_update_same_rowid / NORMAL | 0.96× | 0.95× | -0.2% |
| indexed_update_changed_rowid / NORMAL | 1.13× | 1.10× | -1.8% |
| foreign_key_parent_lookup_insert / NORMAL | 0.93× | 0.93× | -0.6% |
| indexed_update_interior_pages / NORMAL | 0.95× | 0.95× | -0.9% |
| indexed_update_moving_rowids / NORMAL | 1.15× | 1.11× | -4.8% |
| indexed_update_all_values_changed / NORMAL | 1.01× | 1.03× | +0.4% |
| indexed_update_interior_all_values_changed / NORMAL | 1.14× | 1.16× | +0.1% |
| update_with_unaffected_index / NORMAL | 1.14× | 1.16× | +1.0% |

### M7 maintenance

Current (`benchmarks/results/m8-opt2-verified-current-m7-maintenance.json`) · Baseline (`benchmarks/results/m8-opt2-verified-baseline-m7-maintenance.json`)

| Scenario | Starting / native | Final / native | Managed time change |
| --- | ---: | ---: | ---: |
| blob_write_32_bytes_in_64k / NORMAL | 0.59× | 0.41× | -1.6% |
| add_nullable_column_128_rows / NORMAL | 0.95× | 0.93× | -2.1% |
| add_nullable_column_1000_rows / NORMAL | 0.81× | 0.83× | +2.0% |
| create_index_with_two_existing_indexes / NORMAL | 1.04× | 1.04× | +1.7% |
| create_index_shuffled_keys / NORMAL | 1.06× | 1.06× | +3.5% |

### M7 sustained DML

Current (`benchmarks/results/m8-opt2-verified-current-m7-dml-long.json`) · Baseline (`benchmarks/results/m8-opt2-verified-baseline-m7-dml-long.json`)

| Scenario | Starting / native | Final / native | Managed time change |
| --- | ---: | ---: | ---: |
| indexed_update_same_rowid / NORMAL | 1.05× | 1.03× | -2.1% |
| indexed_update_changed_rowid / NORMAL | 1.14× | 1.25× | +9.9% |
| indexed_update_interior_pages / NORMAL | 1.04× | 1.02× | -1.7% |
| indexed_update_moving_rowids / NORMAL | 1.00× | 1.01× | +0.9% |
| indexed_update_all_values_changed / NORMAL | 1.06× | 1.04× | -1.1% |
| indexed_update_interior_all_values_changed / NORMAL | 1.10× | 1.06× | -5.2% |
| update_with_unaffected_index / NORMAL | 1.17× | 1.12× | -3.9% |

### SQL controls

Current (`benchmarks/results/m8-opt2-verified-current-sql.json`) · Baseline (`benchmarks/results/m8-opt2-verified-baseline-sql.json`)

| Scenario | Starting / native | Final / native | Managed time change |
| --- | ---: | ---: | ---: |
| prepare_finalize / NORMAL | 1.15× | 1.06× | -5.0% |
| prepared_primary_key_lookup / NORMAL | 1.01× | 1.04× | +1.5% |
| batched_insert / NORMAL | 0.97× | 1.10× | +3.6% |
| batched_insert / FULL | 1.13× | 1.05× | -6.2% |
| single_insert_commits / NORMAL | 1.32× | 1.22× | -7.9% |
| single_insert_commits / FULL | 1.15× | 1.17× | -0.1% |

## Remaining source-driven targets

| Area | Remaining cost and next comparison |
| --- | --- |
| Index residuals | The partial fixture still decodes index records and populates logical rows before evaluating the selective remaining predicate. Compare VDBE column-register liveness and residual-first evaluation; avoid materializing output-only cells for rejected rows. |
| Expression indexes | General substitution of expression index cells into projection/aggregation is still missing. Compare expr.c affinity/subtype and null-extended-row checks before extending covering proofs. |
| Joins/correlation | Frames reuse storage, but iterator/coroutine entry, per-probe row wrappers, output ownership and child aggregate construction remain. Bind whole loops or reuse child execution frames while preserving reentrancy/reset. |
| Aggregation | Fewer key arrays did not produce a clear CPU gain. Per-group accumulator construction, generic call dispatch and result dictionaries remain. Compare select.c accumulator registers and func.c sum/count state. |
| Sorting | Top-N losers avoid owned arrays, but all candidate expressions still execute and admitted keys/results are separate arrays. Compare sorter record layout and deferred pure-column loads; preserve volatile/error behavior. |
| Windows | row_number no longer builds peers, but generic partition keys, owned rows and annotation dictionaries remain. Bind window operands and compare window.c register/partition lifetimes, including spill and multiple windows. |
| Preparation | N-best loop costing repeats semantic/dependency analysis; left/outer paths still have large native ratios. Reuse immutable source dependencies and costing inputs without moving planning into step. |
| M1–M7 | Wide encoding, bounded varints, ownership/registry costs, original owned scans, complete UTF-8 tails and growing NORMAL WAL remain targets in the current status report. |

No common-path exception is used to declare the 1.2× goal achieved. M9 functions/
configuration, M10 remaining APIs and M11 FTS4/FTS5/RTREE remain outside this M8
optimization pass. Cross-platform, cold-cache and concurrent-query performance
are not established by these local warm-cache measurements.

## Reproduction and provenance

Final engine: be08dc743dee511c70e0aa9663dbb2de7ddc2c91ef6440dc00c15c66a1401b3f. Baseline: 000daa437965542f64fbd4be70417647869b87b639730aa07726da4cc9178bf6.
The evidence manifest (`benchmarks/results/m8-opt2-performance-manifest.json`)
fingerprints raw reports, commands, engines, identical harnesses, production/test
sources, test TRX and build log. Historical stage-6 and earlier archives remain.
Query pairs (`benchmarks/results/m8-opt2-final-queries-manifest.json`),
full controls (`benchmarks/results/m8-opt2-verified-manifest.json`),
targeted controls (`benchmarks/results/m8-opt2-repeat-manifest.json`) and
focused varints (`benchmarks/results/m8-opt2-varint-repeats-manifest.json`)
record execution order and commands.

Query timing uses three warmups and seven samples, alternating native/managed
order within each process, with preparation and prepared execution separate.
The original 2048/64-row fixture, WAL/NORMAL, held read transaction, 128-page cache,
zero mmap, 2 MiB operator budget and zero workers are unchanged. The C native
batch helper keeps its execution loop in C. Tests also cover tiny budgets and
workers 0/2. No benchmark harness or native reference was changed.

Archive runtime files with ordinary copies, without preserving quarantine xattrs.
Run all measurements serially after builds/tests, with no production edits during
timing. Set DOTNET_CLI_HOME=/tmp/pumadb-dotnet and DOTNET_TieredCompilation=0.

```sh
dotnet artifacts/performance/m8-opt2-final2/PumaDB.SqlBench/PumaDB.SqlBench.dll --queries benchmarks/results/local-m8-opt2-queries.json
python3 tools/run-m8-controls.py --prefix local-m8-opt2 --current artifacts/performance/m8-opt2-final2 --baseline artifacts/performance/m8-opt-final2
```
