# M8 optimization follow-up

Local macOS arm64, Apple M4 Max, .NET 10 Release with tiered compilation disabled.
The comparison baseline is completed M8 at `fa86f13`, engine
`608d19890ed1f248b7686a60bfc634a5bee4e7badea0854689daa6832738ad10`.
The optimized engine is
`000daa437965542f64fbd4be70417647869b87b639730aa07726da4cc9178bf6`.
All **1,753 tests pass**, with no skips; the solution builds with zero warnings/errors.
The earlier [M8 implementation report](performance-m8.md) remains historical evidence.
This follow-up does not close the 1.2× common-workload target.

## Source comparisons and changes

1. **Bind common expressions during preparation.** SQLite's
   `expr.c:sqlite3ExprCodeGetColumnOfTable` and `vdbe.c:OP_Column` use resolved
   column ordinals; comparison instructions carry affinity/collation and check
   integer pairs directly. The previous general pipeline repeatedly resolved
   names and recomputed metadata for each comparison. `BoundExpression` now
   covers columns, parameters, arithmetic, scalar comparisons, three-valued
   logical operations, BETWEEN and explicit IN lists. Operands are immutable;
   functions, row values and subqueries retain their interpreter contracts.
   Virtual-table omitted predicates also retain the original evaluator.
2. **Read needed columns and avoid intermediate copies.** Prepared column masks
   reuse planner liveness information. Inline records are borrowed and decoded
   before any subsequent page access; unused text/BLOB cells are not allocated.
   Index decode scratch is private to one access iterator. Generated columns,
   WITHOUT ROWID mappings and short ALTER TABLE records retain their full
   decoding/default paths. Encoding is captured before borrowing pages.
3. **Reuse input cells only with a proven lifetime.** Pure bound single-source
   pipelines consume a private row synchronously and publish owned result
   arrays. Aggregate loops retain a snapshot for bare columns and min/max row
   selection, matching `select.c:updateAccumulator` and its shared selection
   flag. Complex expressions, subqueries and retaining consumers keep owned
   input rows. Aggregate discovery and duplicate-call matching are prepared once;
   execution still owns each accumulator.
4. **Bound ORDER BY LIMIT work.** `select.c:pushOntoSorter` retains at most
   LIMIT+OFFSET candidates. A worst-first heap now provides the same stable
   cutoff. If retained payloads exceed the query memory budget, it hands the
   retained candidates to the existing bounded external merge sorter. Removing
   earlier losers remains valid for the final top N. Worker buffers are capped
   by the available budget, including the 1 KiB case.
5. **Remove repeated setup.** AST traversal reads existing child fields without
   temporary arrays or LINQ chains. Source metadata is reused only while its
   source array matches. Binding skips unused projections and sort operands.
   Scalar index prefixes use one key array, and constraints retain their prepared
   key affinity. Optional binding state removes 64 bytes of unused metadata from
   each simple plan compared with the first optimization implementation. Access
   planning and binding remain inside preparation.
6. **Preserve compound-column semantics.** Differential tests exposed an older
   affinity bug in nonrecursive compound CTEs/derived tables. Result metadata now
   follows `select.c:sqlite3SubqueryColumnTypes` and
   `expr.c:sqlite3ExprDataType`: conflicting TEXT/numeric branches weaken the
   column affinity without coercing result values. This prevents incorrect IN
   and comparison results. Recursive anchor metadata retains its existing
   binding path.

New differential tests cover collations, mixed storage classes, IN/NULL behavior,
correlated and nested scopes, outer joins, interleaved statement resets, compound
affinity, default/REAL/generated columns and one-page caches. An allocation guard
checks that unused inline text is not copied per row. Limited-sort tests check
stable ties, NULL ordering, offsets, DISTINCT, large limits, growing payloads,
worker budgets and spill cleanup. Existing randomized, corruption, ownership,
min/max bare-column, failure and durability tests remain enabled.

Implementation links: [bound operands](../../src/PumaDB/Vm/BoundExpression.cs),
[preparation](../../src/PumaDB/Api/Database.QueryPreparation.cs),
[column reads](../../src/PumaDB/Api/Database.QueryColumns.cs),
[access loops](../../src/PumaDB/Api/Database.Planner.cs),
[aggregation](../../src/PumaDB/Api/Database.Aggregates.cs),
[sorting](../../src/PumaDB/Storage/RecordSorter.cs), and
[compound metadata](../../src/PumaDB/Vm/SqlSemanticValidator.Queries.cs).

## Measurement method

All ratios are **managed median / native SQLite median** for the same scenario.
Managed-time changes compare managed medians directly; changes in native timing
cannot establish an optimization. There is no combined engine-wide score.

The unchanged query harness covers 19 scenarios in separate preparation and
execution phases. It uses 2,048 primary rows, 64 secondary rows, WAL/NORMAL,
4096-byte pages, 128 cache pages, mmap disabled, a held read transaction, a 2 MiB
query budget and zero workers. Three warmups precede seven alternating native
and managed samples. Native execution stays inside the C batch helper. Every
execution validates typed checksums and row counts, and ordered semantics have
independent native differential tests.

Nine implementation checkpoints preserve their raw measurements and allocations.
The original 179 M1–M7 scenarios use identical archived harness binaries with the
baseline and final engine substituted. Runs are serial, with no concurrent
builds/tests or production edits. Warm local tests do not establish cold-cache,
cross-platform, concurrent-query or power-loss performance.

<!-- GENERATED MEASUREMENTS FOLLOW -->

## Final query execution

The primary final pair and a second pair run in the opposite process order are
shown together. Both use the final engine. Every row preserves the original SQL,
plans, output checksum, samples and allocations. The baseline here is completed
M8, not the pre-M8 engine from the earlier implementation report.

| Scenario | Baseline vs native | Final vs native | Final repeat | Managed time change | Repeat change |
| --- | ---: | ---: | ---: | ---: | ---: |
| scan | 0.76× | 0.72× | 0.73× | -3.1% | +5.3% |
| aggregate | 9.49× | 4.42× | 4.32× | -52.2% | -52.9% |
| sort_top100 | 5.02× | 2.76× | 2.80× | -44.7% | -43.5% |
| join | 11.60× | 3.74× | 3.92× | -67.1% | -63.6% |
| left_join | 10.94× | 5.67× | 5.69× | -46.2% | -48.2% |
| full_join | 3.13× | 1.72× | 1.71× | -44.9% | -45.0% |
| distinct_collation | 1.22× | 0.97× | 1.00× | -21.2% | -18.4% |
| covering_range | 8.74× | 2.75× | 2.68× | -68.8% | -68.9% |
| expression_index | 7.49× | 4.14× | 4.23× | -44.5% | -44.4% |
| partial_index | 40.27× | 7.80× | 7.54× | -80.2% | -80.1% |
| or_in | 6.21× | 3.61× | 3.55× | -42.8% | -44.2% |
| correlated_subquery | 32.43× | 6.12× | 6.08× | -80.9% | -81.3% |
| derived_table | 10.46× | 5.34× | 5.11× | -52.1% | -53.4% |
| union_all | 6.56× | 3.35× | 3.29× | -47.9% | -53.2% |
| intersect | 0.99× | 0.57× | 0.57× | -42.8% | -40.9% |
| cte_materialized | 9.53× | 4.33× | 4.30× | -54.8% | -55.3% |
| recursive_cte | 2.31× | 1.56× | 1.59× | -33.8% | -32.4% |
| window_rank | 3.54× | 3.82× | 3.81× | +6.4% | +3.8% |
| window_frame | 2.08× | 2.19× | 2.18× | +5.1% | +4.3% |

All 19 queries remain correct. No query execution increase exceeds 10% in either
final pair. Window execution is approximately 4–6% slower in these pairs; its
remaining generic window machinery was not optimized by the new bound pipeline.
The 1.2× target remains open for most general queries. The partial-index fixture
still chooses the covering t_k_v range in both engines; its residual is not a
missing-index planning failure.

## Preparation, measured independently

Binding is done before step. Preparation improvements and regressions are both
included; faster execution does not erase preparation cost. LEFT/FULL joins have
repeatable increases of about 13–19%. Their bound operands and column liveness
add preparation work. Other primary increases above 10% did not repeat above
that threshold in the opposite-order final pair.

| Scenario | Baseline vs native | Final vs native | Final repeat | Managed time change | Repeat change |
| --- | ---: | ---: | ---: | ---: | ---: |
| scan | 1.64× | 1.64× | 1.61× | -2.6% | +3.0% |
| aggregate | 3.26× | 3.38× | 3.38× | +3.6% | +6.0% |
| sort_top100 | 2.53× | 2.54× | 2.51× | -0.1% | -4.4% |
| join | 14.66× | 14.75× | 13.68× | -0.6% | -3.8% |
| left_join | 4.77× | 5.60× | 5.51× | +18.6% | +16.8% |
| full_join | 3.75× | 4.28× | 4.18× | +14.0% | +13.5% |
| distinct_collation | 2.62× | 2.61× | 2.41× | -2.8% | -2.9% |
| covering_range | 4.20× | 4.29× | 4.28× | -1.7% | -0.3% |
| expression_index | 4.45× | 4.46× | 4.29× | -2.6% | -2.8% |
| partial_index | 4.56× | 4.46× | 4.49× | -1.4% | -0.6% |
| or_in | 4.66× | 3.94× | 3.94× | -12.9% | -15.2% |
| correlated_subquery | 4.76× | 5.03× | 4.91× | +7.9% | +7.2% |
| derived_table | 3.76× | 3.83× | 3.88× | +1.9% | +0.2% |
| union_all | 5.34× | 5.81× | 5.24× | +11.8% | +2.3% |
| intersect | 3.29× | 3.61× | 3.43× | +6.2% | -0.9% |
| cte_materialized | 3.96× | 4.36× | 4.28× | +12.2% | +7.4% |
| recursive_cte | 3.53× | 3.90× | 3.80× | +8.2% | +7.0% |
| window_rank | 1.84× | 1.49× | 1.51× | -18.9% | -23.2% |
| window_frame | 2.13× | 1.80× | 1.76× | -15.9% | -18.0% |

## Managed allocation per execution

Allocation is managed GC bytes, not native memory or peak query memory.

| Scenario | Baseline bytes | Final bytes | Change |
| --- | ---: | ---: | ---: |
| scan | 0 | 0 | 0 bytes |
| aggregate | 1,581,728 | 363,424 | -77.0% |
| sort_top100 | 1,429,328 | 518,592 | -63.7% |
| join | 712,096 | 584,960 | -17.9% |
| left_join | 125,680 | 97,992 | -22.0% |
| full_join | 2,016,952 | 1,989,264 | -1.4% |
| distinct_collation | 832,408 | 193,792 | -76.7% |
| covering_range | 20,912 | 7,688 | -63.2% |
| expression_index | 71,920 | 14,016 | -80.5% |
| partial_index | 716,832 | 53,616 | -92.5% |
| or_in | 130,432 | 47,464 | -63.6% |
| correlated_subquery | 2,726,416 | 554,352 | -79.7% |
| derived_table | 1,512,136 | 293,256 | -80.6% |
| union_all | 29,200 | 10,264 | -64.8% |
| intersect | 38,560 | 14,864 | -61.5% |
| cte_materialized | 1,566,488 | 348,008 | -77.8% |
| recursive_cte | 102,368 | 77,128 | -24.7% |
| window_rank | 3,574,248 | 3,328,144 | -6.9% |
| window_frame | 112,512 | 112,136 | -0.3% |

## Implementation checkpoints

Historical checkpoint ratios use their own paired native denominator; managed
time and allocation comparisons in the tables above establish the final gains.
Raw JSON includes all 19 queries and both phases at every checkpoint.

| Checkpoint | Main change | Aggregate | Join | Sort top 100 | Partial fixture | Correlated |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| Stage 1 (`benchmarks/results/m8-opt-stage1-queries.json`) | Bound expressions | 5.49× | 4.41× | 5.10× | 10.66× | 8.10× |
| Stage 2 (`benchmarks/results/m8-opt-stage2-queries.json`) | Required columns and index scratch | 5.28× | 4.13× | 4.88× | 9.03× | 7.61× |
| Stage 3 (`benchmarks/results/m8-opt-stage3-queries.json`) | Allocation-free AST traversal | 5.24× | 4.02× | 4.66× | 9.02× | 7.34× |
| Stage 4 (`benchmarks/results/m8-opt-stage4-queries.json`) | Private input reuse | 5.28× | 4.12× | 4.38× | 7.08× | 7.52× |
| Stage 5 (`benchmarks/results/m8-opt-stage5-queries.json`) | Bound IN lists and bounded LIMIT sort | 5.32× | 4.25× | 2.86× | 7.33× | 7.56× |
| Stage 6 (`benchmarks/results/m8-opt-stage6-queries.json`) | Preparation metadata/mask reuse | 5.13× | 4.07× | 2.72× | 7.48× | 7.54× |
| Stage 7 (`benchmarks/results/m8-opt-stage7-queries.json`) | Prepared aggregate discovery and retained-row snapshots | 4.31× | 4.05× | 2.79× | 7.30× | 6.01× |
| Stage 8 (`benchmarks/results/m8-opt-stage8-queries.json`) | Scalar prefixes, affinity and compound parity | 4.34× | 3.73× | 2.84× | 7.76× | 5.88× |
| Stage 9 (`benchmarks/results/m8-opt-stage9-queries.json`) | Optional binding state for simple plans | 4.42× | 3.74× | 2.76× | 7.80× | 6.12× |

The first checkpoint increased several preparation medians by 20–37%. Reusing
metadata/masks, avoiding duplicate bindings, and removing traversal allocations
recovered most of that overhead. An additional state object reduced unused
simple-plan metadata from 72 extra bytes to 8; the full-SQL/tail ownership contract
was preserved. New spill tests caught the small-budget worker-buffer issue before
the sorter checkpoint was timed. New compound-affinity tests caught the older
metadata issue before the final prefix checkpoint was timed.

## Earlier-layer regression controls

Two complete 179-scenario paired sweeps are retained: stage 8 and final stage 9.
The table lists every final primary control above +10% managed time, plus any
additional control crossing that threshold in the final targeted repeat. No
primary sample is replaced by its repeat. Controls retain public ownership,
original/native-owned distinctions, complete SQL tails and NORMAL/FULL boundaries.

| Control | Primary vs native | Primary change | Repeat vs native | Repeat change |
| --- | ---: | ---: | ---: | ---: |
| M1 affinity/text: decimal_affinity_utf8 | 1.13× | +14.5% | 1.03× | +12.2% |
| M1 affinity/text: declared_affinity_numeric | 0.90× | -0.2% | 1.02× | +11.6% |
| M3 pager/WAL: growing_wal_3000_commits / FULL / native-default | 1.23× | +22.0% | 1.05× | +4.2% |
| M5 preparation: aliased_expression / held_read / string | 1.22× | +13.5% | 1.14× | -3.4% |
| M5 preparation: first_statement_quoted_semicolon_tail / held_read / preencoded_utf8 | 3.54× | +29.2% | 3.43× | +0.6% |
| M7 maintenance: create_index_shuffled_keys / NORMAL | 1.17× | +12.7% | 1.11× | +3.6% |

The final repeat does not reproduce increases above 10% for aliased preparation,
quoted tails, shuffled index creation or FULL commits. Quoted UTF-8 tails show bimodal
GC/no-GC samples: full input ownership still allocates about 21 KiB per prepare.
This optimization adds 8 bytes per simple plan, versus 72 in stage 8. GC phase
can change which cluster contains the median; the original medians remain the
acceptance controls, and no GC samples are excluded.

Decimal-affinity managed time is +14.5% / +12.2% in the final primary/repeat
comparisons, despite final native ratios of 1.13× / 1.03×. The earlier stage-8
repeat was -9.0%. Its implementation did not change; the cause of this timing
variation has not been isolated. Declared numeric affinity also crosses +10%
only in the final repeat. These are unresolved observations, not a claimed
blanket no-regression result or an exception closing the target.

The FULL 3000-commit native-default control is 1.23× in the final primary sweep
and 1.05× in its repeat. The stage-8 repeats also moved long sync stalls between
native and managed samples and between native-default/conservative controls.
No sync, locking, checkpoint or durability policy changed.

## Complete current M1–M7 matrix

Each row compares the final engine with the completed-M8 baseline using identical
harness binaries. The additional native-owned controls remain separate.

### M1 original varints

Current samples (`benchmarks/results/m8-opt-verified-current-m1-codecs.json`) · Baseline samples (`benchmarks/results/m8-opt-verified-baseline-m1-codecs.json`)

| Scenario | Baseline vs native | Final vs native | Managed time change |
| --- | ---: | ---: | ---: |
| varint_encode_decode | 0.52× | 0.53× | +0.5% |

### M1 bounded varints

Current samples (`benchmarks/results/m8-opt-verified-current-m1-codecs-representative.json`) · Baseline samples (`benchmarks/results/m8-opt-verified-baseline-m1-codecs-representative.json`)

| Scenario | Baseline vs native | Final vs native | Managed time change |
| --- | ---: | ---: | ---: |
| original_6_7_byte_encode / original_6_7_byte / encode | 0.50× | 0.43× | +0.2% |
| original_6_7_byte_decode / original_6_7_byte / decode | 1.36× | 1.39× | -1.3% |
| original_6_7_byte_encode_decode / original_6_7_byte / encode_decode | 0.51× | 0.51× | -0.2% |
| mixed_1_9_byte_encode / mixed_1_9_byte / encode | 0.78× | 0.63× | -6.4% |
| mixed_1_9_byte_decode / mixed_1_9_byte / decode | 1.49× | 1.47× | -1.1% |
| mixed_1_9_byte_encode_decode / mixed_1_9_byte / encode_decode | 0.58× | 0.59× | +0.6% |
| packed_record_header_encode / packed_record_header / encode | 1.51× | 1.52× | +0.8% |
| packed_record_header_decode / packed_record_header / decode | 2.56× | 2.49× | +0.3% |
| packed_record_header_encode_decode / packed_record_header / encode_decode | 1.80× | 1.65× | -7.0% |
| exact_span_page_edge_encode / exact_span_page_edge / encode | 0.68× | 0.61× | +0.3% |
| exact_span_page_edge_decode / exact_span_page_edge / decode | 2.05× | 1.89× | -6.6% |
| exact_span_page_edge_encode_decode / exact_span_page_edge / encode_decode | 0.57× | 0.60× | -1.9% |

### M1 owned records

Current samples (`benchmarks/results/m8-opt-verified-current-m1-codecs-records.json`) · Baseline samples (`benchmarks/results/m8-opt-verified-baseline-m1-codecs-records.json`)

| Scenario | Baseline vs native | Final vs native | Managed time change |
| --- | ---: | ---: | ---: |
| record_numeric_row_encode_owned / numeric_row / encode_owned | 0.57× | 0.54× | -1.8% |
| record_numeric_row_decode_owned / numeric_row / decode_owned | 0.74× | 0.73× | +1.8% |
| record_text_blob_row_encode_owned / text_blob_row / encode_owned | 0.53× | 0.53× | +0.4% |
| record_text_blob_row_decode_owned / text_blob_row / decode_owned | 0.50× | 0.47× | -2.1% |
| record_wide_header_encode_owned / wide_header / encode_owned | 0.84× | 0.83× | -1.9% |
| record_wide_header_decode_owned / wide_header / decode_owned | 0.93× | 0.91× | -0.7% |
| record_wide_numeric_encode_owned / wide_numeric / encode_owned | 2.20× | 2.12× | -0.1% |
| record_wide_numeric_decode_owned / wide_numeric / decode_owned | 0.99× | 0.99× | +0.5% |
| record_wide_alternating_nulls_encode_owned / wide_alternating_nulls / encode_owned | 2.03× | 2.00× | -5.4% |
| record_wide_alternating_nulls_decode_owned / wide_alternating_nulls / decode_owned | 0.84× | 0.83× | +0.8% |
| record_wide_mixed_numeric_encode_owned / wide_mixed_numeric / encode_owned | 1.85× | 1.81× | +2.4% |
| record_wide_mixed_numeric_decode_owned / wide_mixed_numeric / decode_owned | 1.02× | 1.02× | +0.4% |
| record_wide_all_nulls_encode_owned / wide_all_nulls / encode_owned | 0.74× | 0.84× | +5.3% |
| record_wide_all_nulls_decode_owned / wide_all_nulls / decode_owned | 0.71× | 0.69× | +0.0% |
| record_wide_constants_encode_owned / wide_constants / encode_owned | 1.77× | 1.66× | -0.8% |
| record_wide_constants_decode_owned / wide_constants / decode_owned | 0.84× | 0.84× | +0.4% |

### M1 affinity/text

Current samples (`benchmarks/results/m8-opt-verified-current-m1-codecs-values.json`) · Baseline samples (`benchmarks/results/m8-opt-verified-baseline-m1-codecs-values.json`)

| Scenario | Baseline vs native | Final vs native | Managed time change |
| --- | ---: | ---: | ---: |
| decimal_affinity_utf8 | 0.99× | 1.13× | +14.5% |
| decimal_affinity_utf16le | 1.18× | 1.04× | -13.8% |
| integer_affinity_utf8 | 0.72× | 0.76× | -0.3% |
| integer_affinity_utf16le | 1.12× | 1.10× | -4.4% |
| text_utf8_to_utf16le | 1.06× | 1.02× | -4.3% |
| text_utf16le_to_utf8 | 0.96× | 0.91× | -6.2% |
| text_utf16le_ascii_to_utf8 | 0.61× | 0.58× | -5.8% |
| text_utf16le_short_to_utf8 | 1.47× | 1.60× | +0.0% |
| text_utf16le_dense_to_utf8 | 1.11× | 1.07× | -4.9% |
| text_utf16be_to_utf8 | 1.24× | 1.20× | -4.6% |
| text_utf16be_short_to_utf8 | 1.57× | 1.48× | -6.6% |
| text_utf16be_ascii_to_utf8 | 0.84× | 0.80× | -4.4% |
| text_utf16be_dense_to_utf8 | 1.33× | 1.34× | -2.0% |
| text_utf16be_long_to_utf8 | 1.04× | 0.99× | -4.4% |
| declared_affinity | 0.44× | 0.49× | +8.5% |
| declared_affinity_integer | 0.70× | 0.70× | +0.0% |
| declared_affinity_text | 0.92× | 0.91× | +0.0% |
| declared_affinity_varchar | 0.71× | 0.73× | +0.4% |
| declared_affinity_blob | 0.77× | 0.77× | -0.0% |
| declared_affinity_real | 0.79× | 0.79× | -0.6% |
| declared_affinity_numeric | 0.93× | 0.90× | -0.2% |
| declared_affinity_late_int | 0.39× | 0.45× | +3.5% |
| decimal_signed_utf8 | 1.12× | 1.08× | -0.0% |
| decimal_whitespace_utf8 | 1.38× | 1.33× | -2.9% |
| decimal_exponent_utf8 | 1.09× | 1.13× | +9.6% |
| integer_boundary_utf8 | 0.97× | 0.98× | +0.1% |
| decimal_long_utf8 | 0.72× | 0.73× | -0.5% |

### M1 comparison

Current samples (`benchmarks/results/m8-opt-verified-current-m1-codecs-comparisons.json`) · Baseline samples (`benchmarks/results/m8-opt-verified-baseline-m1-codecs-comparisons.json`)

| Scenario | Baseline vs native | Final vs native | Managed time change |
| --- | ---: | ---: | ---: |
| mixed_storage_class_compare | 1.24× | 1.27× | +2.7% |

### M1 checksums

Current samples (`benchmarks/results/m8-opt-verified-current-m1-codecs-checksums.json`) · Baseline samples (`benchmarks/results/m8-opt-verified-baseline-m1-codecs-checksums.json`)

| Scenario | Baseline vs native | Final vs native | Managed time change |
| --- | ---: | ---: | ---: |
| wal_checksum_8_little_endian | 1.33× | 1.35× | +0.3% |
| wal_checksum_8_big_endian | 1.36× | 1.35× | -0.9% |
| wal_checksum_24_little_endian | 1.11× | 1.10× | -0.3% |
| wal_checksum_24_big_endian | 1.11× | 1.10× | -0.5% |
| wal_checksum_40_little_endian | 1.00× | 1.00× | -0.6% |
| wal_checksum_40_big_endian | 1.00× | 0.99× | -0.4% |
| wal_checksum_512_little_endian | 1.04× | 1.04× | -0.0% |
| wal_checksum_512_big_endian | 0.77× | 0.77× | -0.1% |
| wal_checksum_4096_little_endian | 1.00× | 1.01× | +0.6% |
| wal_checksum_4096_big_endian | 0.74× | 0.74× | -0.1% |
| wal_checksum_65536_little_endian | 1.01× | 1.01× | -0.1% |
| wal_checksum_65536_big_endian | 0.74× | 0.74× | -0.2% |

### M2 VFS

Current samples (`benchmarks/results/m8-opt-verified-current-m2-vfs.json`) · Baseline samples (`benchmarks/results/m8-opt-verified-baseline-m2-vfs.json`)

| Scenario | Baseline vs native | Final vs native | Managed time change |
| --- | ---: | ---: | ---: |
| warm_pread_4096 | 1.01× | 1.03× | +4.1% |
| warm_pwrite_4096 | 1.02× | 1.01× | -1.3% |
| file_length | 1.05× | 1.05× | -1.0% |
| shared_lock_unlock | 1.10× | 1.10× | -0.4% |
| already_held_shared_lock | 2.25× | 2.25× | -0.3% |
| shared_owner_churn | 57.10× | 57.09× | +1.7% |
| canonical_path_has_moved | 1.01× | 1.01× | +1.7% |
| database_already_held_shared_lock | 2.00× | 2.00× | -0.5% |
| database_shared_owner_churn | 1.99× | 2.24× | -3.5% |
| database_shared_lock_unlock | 1.08× | 1.07× | -0.3% |

### M3 pager/WAL

Current samples (`benchmarks/results/m8-opt-verified-current-m3-pager.json`) · Baseline samples (`benchmarks/results/m8-opt-verified-baseline-m3-pager.json`)

| Scenario | Baseline vs native | Final vs native | Managed time change |
| --- | ---: | ---: | ---: |
| hot_16_pages / native-default | 1.94× | 2.02× | -0.4% |
| cyclic_64_pages_cache_8 / native-default | 1.08× | 1.11× | +2.0% |
| hot_16_pages_copy_range / native-default | 0.96× | 1.02× | +5.2% |
| cyclic_64_pages_cache_8_copy_range / native-default | 1.09× | 1.10× | -0.8% |
| batch_16_pages / NORMAL / native-default | 0.97× | 0.94× | -3.4% |
| growing_wal_300_commits / NORMAL / native-default | 1.37× | 1.33× | -2.7% |
| growing_wal_3000_commits / NORMAL / native-default | 1.31× | 1.32× | +0.6% |
| batch_16_pages / FULL / native-default | 0.99× | 1.00× | +1.1% |
| growing_wal_300_commits / FULL / native-default | 1.20× | 1.15× | -1.4% |
| growing_wal_3000_commits / FULL / native-default | 1.07× | 1.23× | +22.0% |
| batch_16_pages / FULL / conservative-psow-0 | 0.95× | 1.00× | +3.4% |
| growing_wal_300_commits / FULL / conservative-psow-0 | 1.06× | 1.05× | +0.7% |
| growing_wal_3000_commits / FULL / conservative-psow-0 | 1.02× | 1.09× | +5.2% |

### M4 B-tree

Current samples (`benchmarks/results/m8-opt-verified-current-m4-btree.json`) · Baseline samples (`benchmarks/results/m8-opt-verified-baseline-m4-btree.json`)

| Scenario | Baseline vs native | Final vs native | Managed time change |
| --- | ---: | ---: | ---: |
| insert_3000_single_transaction / NORMAL | 0.96× | 1.07× | +9.6% |
| insert_3000_single_transaction / FULL | 0.99× | 0.94× | -1.5% |
| rowid_random_seek_copy_payload | 1.36× | 1.26× | +1.3% |
| cursor_scan_copy_payload | 1.57× | 1.67× | -0.6% |
| rowid_random_seek_owned_native_control | 0.98× | 1.01× | +0.7% |
| cursor_scan_owned_native_control | 0.62× | 0.61× | -4.4% |

### M4 original index-prefix search

Current samples (`benchmarks/results/m8-opt-verified-current-m4-indexes.json`) · Baseline samples (`benchmarks/results/m8-opt-verified-baseline-m4-indexes.json`)

| Scenario | Baseline vs native | Final vs native | Managed time change |
| --- | ---: | ---: | ---: |
| integer_index_random_prefix_seek_copy_record | 1.41× | 1.45× | -0.5% |

### M4 native-owned index diagnostic

Current samples (`benchmarks/results/m8-opt-verified-current-m4-indexes-owned.json`) · Baseline samples (`benchmarks/results/m8-opt-verified-baseline-m4-indexes-owned.json`)

| Scenario | Baseline vs native | Final vs native | Managed time change |
| --- | ---: | ---: | ---: |
| integer_index_owned_native_control | 1.15× | 1.14× | -0.5% |

### M5 preparation

Current samples (`benchmarks/results/m8-opt-verified-current-m5-prepare.json`) · Baseline samples (`benchmarks/results/m8-opt-verified-baseline-m5-prepare.json`)

| Scenario | Baseline vs native | Final vs native | Managed time change |
| --- | ---: | ---: | ---: |
| aliased_expression / held_read / string | 1.05× | 1.22× | +13.5% |
| aliased_expression / held_read / preencoded_utf8 | 1.11× | 1.09× | -2.1% |
| aliased_expression / autocommit / string | 1.06× | 1.12× | +1.9% |
| aliased_expression / autocommit / preencoded_utf8 | 1.12× | 1.11× | -3.5% |
| unaliased_expression / held_read / string | 1.05× | 1.05× | -4.1% |
| unaliased_expression / held_read / preencoded_utf8 | 1.08× | 1.08× | -1.2% |
| unaliased_expression / autocommit / string | 1.03× | 1.03× | -1.0% |
| unaliased_expression / autocommit / preencoded_utf8 | 1.07× | 1.04× | -4.1% |
| table_point_query / held_read / string | 1.62× | 1.60× | -1.3% |
| table_point_query / held_read / preencoded_utf8 | 1.62× | 1.51× | -4.0% |
| table_point_query / autocommit / string | 1.63× | 1.59× | -1.9% |
| table_point_query / autocommit / preencoded_utf8 | 1.72× | 1.69× | -2.1% |
| wide_projection_16 / held_read / string | 1.35× | 1.37× | -1.8% |
| wide_projection_16 / held_read / preencoded_utf8 | 1.37× | 1.37× | -0.2% |
| wide_projection_16 / autocommit / string | 1.34× | 1.39× | +2.1% |
| wide_projection_16 / autocommit / preencoded_utf8 | 1.35× | 1.40× | +3.2% |
| named_projection_16 / held_read / string | 1.36× | 1.31× | -5.4% |
| named_projection_16 / held_read / preencoded_utf8 | 1.32× | 1.29× | -5.9% |
| named_projection_16 / autocommit / string | 1.34× | 1.28× | -5.4% |
| named_projection_16 / autocommit / preencoded_utf8 | 1.33× | 1.31× | -3.7% |
| named_projection_64 / held_read / string | 0.62× | 0.61× | -0.4% |
| named_projection_64 / held_read / preencoded_utf8 | 0.62× | 0.61× | -1.1% |
| named_projection_64 / autocommit / string | 0.62× | 0.62× | +1.4% |
| named_projection_64 / autocommit / preencoded_utf8 | 0.63× | 0.61× | -4.3% |
| table_query_24_indexes / held_read / string | 1.44× | 1.56× | +4.0% |
| table_query_24_indexes / held_read / preencoded_utf8 | 1.52× | 1.47× | -1.2% |
| table_query_24_indexes / autocommit / string | 1.43× | 1.46× | +0.5% |
| table_query_24_indexes / autocommit / preencoded_utf8 | 1.42× | 1.51× | +2.3% |
| first_statement_long_tail / held_read / string | 1.39× | 1.40× | +0.2% |
| first_statement_long_tail / held_read / preencoded_utf8 | 2.57× | 2.62× | +0.0% |
| first_statement_long_tail / autocommit / string | 1.41× | 1.37× | +0.2% |
| first_statement_long_tail / autocommit / preencoded_utf8 | 2.53× | 2.52× | -1.6% |
| first_statement_late_unicode_tail / held_read / string | 1.41× | 1.39× | -0.9% |
| first_statement_late_unicode_tail / held_read / preencoded_utf8 | 2.55× | 2.61× | +0.2% |
| first_statement_late_unicode_tail / autocommit / string | 1.41× | 1.42× | +1.0% |
| first_statement_late_unicode_tail / autocommit / preencoded_utf8 | 2.55× | 2.56× | -0.7% |
| first_statement_long_tail_read_sql / held_read / string | 1.40× | 1.39× | -0.7% |
| first_statement_long_tail_read_sql / held_read / preencoded_utf8 | 2.78× | 2.69× | -14.9% |
| first_statement_long_tail_read_sql / autocommit / string | 1.40× | 1.39× | +0.3% |
| first_statement_long_tail_read_sql / autocommit / preencoded_utf8 | 2.65× | 2.62× | -2.4% |
| first_statement_quoted_semicolon_tail / held_read / string | 1.66× | 1.70× | +2.6% |
| first_statement_quoted_semicolon_tail / held_read / preencoded_utf8 | 2.76× | 3.54× | +29.2% |
| first_statement_quoted_semicolon_tail / autocommit / string | 1.64× | 1.71× | +0.3% |
| first_statement_quoted_semicolon_tail / autocommit / preencoded_utf8 | 3.63× | 3.45× | -5.1% |

### M6 execution

Current samples (`benchmarks/results/m8-opt-verified-current-m6-execution.json`) · Baseline samples (`benchmarks/results/m8-opt-verified-baseline-m6-execution.json`)

| Scenario | Baseline vs native | Final vs native | Managed time change |
| --- | ---: | ---: | ---: |
| prepared_expression_held_read | 0.99× | 1.01× | -0.0% |
| prepared_expression_autocommit | 1.01× | 1.04× | +1.5% |
| prepared_primary_key_lookup | 1.06× | 1.07× | -1.1% |
| prepared_narrow_scan_ordered | 1.02× | 1.07× | +6.0% |
| prepared_narrow_scan_unordered | 0.98× | 1.05× | +8.5% |
| prepared_wide_projection_scan_unordered | 0.59× | 0.62× | +5.0% |
| sparse_parameter_name_and_index | 0.34× | 0.29× | -4.5% |

### M7 DML

Current samples (`benchmarks/results/m8-opt-verified-current-m7-dml.json`) · Baseline samples (`benchmarks/results/m8-opt-verified-baseline-m7-dml.json`)

| Scenario | Baseline vs native | Final vs native | Managed time change |
| --- | ---: | ---: | ---: |
| strict_checked_generated_unique_insert / NORMAL | 1.13× | 1.16× | +0.7% |
| after_insert_trigger_audit / NORMAL | 1.03× | 0.98× | -2.0% |
| indexed_update_same_rowid / NORMAL | 0.97× | 0.96× | -1.7% |
| indexed_update_changed_rowid / NORMAL | 1.13× | 1.11× | -0.9% |
| foreign_key_parent_lookup_insert / NORMAL | 0.95× | 0.92× | -1.6% |
| indexed_update_interior_pages / NORMAL | 0.95× | 0.93× | -5.4% |
| indexed_update_moving_rowids / NORMAL | 1.25× | 1.16× | -7.5% |
| indexed_update_all_values_changed / NORMAL | 1.04× | 1.04× | -1.8% |
| indexed_update_interior_all_values_changed / NORMAL | 1.25× | 1.17× | -4.5% |
| update_with_unaffected_index / NORMAL | 1.17× | 1.14× | -4.4% |

### M7 maintenance

Current samples (`benchmarks/results/m8-opt-verified-current-m7-maintenance.json`) · Baseline samples (`benchmarks/results/m8-opt-verified-baseline-m7-maintenance.json`)

| Scenario | Baseline vs native | Final vs native | Managed time change |
| --- | ---: | ---: | ---: |
| blob_write_32_bytes_in_64k / NORMAL | 0.60× | 0.57× | -3.0% |
| add_nullable_column_128_rows / NORMAL | 1.05× | 0.94× | -5.9% |
| add_nullable_column_1000_rows / NORMAL | 0.81× | 0.81× | +1.6% |
| create_index_with_two_existing_indexes / NORMAL | 1.07× | 1.05× | -6.0% |
| create_index_shuffled_keys / NORMAL | 1.03× | 1.17× | +12.7% |

### M7 sustained DML

Current samples (`benchmarks/results/m8-opt-verified-current-m7-dml-long.json`) · Baseline samples (`benchmarks/results/m8-opt-verified-baseline-m7-dml-long.json`)

| Scenario | Baseline vs native | Final vs native | Managed time change |
| --- | ---: | ---: | ---: |
| indexed_update_same_rowid / NORMAL | 1.01× | 1.02× | +0.4% |
| indexed_update_changed_rowid / NORMAL | 1.13× | 1.14× | +0.1% |
| indexed_update_interior_pages / NORMAL | 1.02× | 1.02× | -0.5% |
| indexed_update_moving_rowids / NORMAL | 1.01× | 1.00× | -0.1% |
| indexed_update_all_values_changed / NORMAL | 1.02× | 1.02× | -0.1% |
| indexed_update_interior_all_values_changed / NORMAL | 1.06× | 1.05× | -1.0% |
| update_with_unaffected_index / NORMAL | 1.12× | 1.13× | +0.2% |

### SQL controls

Current samples (`benchmarks/results/m8-opt-verified-current-sql.json`) · Baseline samples (`benchmarks/results/m8-opt-verified-baseline-sql.json`)

| Scenario | Baseline vs native | Final vs native | Managed time change |
| --- | ---: | ---: | ---: |
| prepare_finalize / NORMAL | 1.09× | 1.07× | +4.9% |
| prepared_primary_key_lookup / NORMAL | 1.04× | 1.04× | -2.2% |
| batched_insert / NORMAL | 1.07× | 1.16× | +4.4% |
| batched_insert / FULL | 1.14× | 1.08× | -7.4% |
| single_insert_commits / NORMAL | 1.24× | 1.24× | -1.0% |
| single_insert_commits / FULL | 1.19× | 1.15× | -5.9% |

## Remaining causes and next targets

| Area | Residual work | Next source comparison / optimization |
| --- | --- | --- |
| Indexed predicates | Bound nodes still recheck predicates established by a seek; general cursor decoding and prefix comparisons remain. | wherecode.c term disabling and VDBE column registers: prove which residual terms can be omitted, retaining affinity/NULL/collation checks. |
| Expression indexes | The expression fixture still probes the table to evaluate v%17 after searching its expression index. | expr.c indexed-expression substitution: bind exact matching index expression cells and prove covering access. |
| Joins | Each nested probe reopens managed iterator/cursor state and produces owned source/join rows. | wherecode.c/OP_Seek: keep execution-owned cursors and key registers across outer iterations; preserve null extension and subquery lifetimes. |
| Aggregation/correlation | Group keys still allocate arrays; correlated execution re-enters query setup and accumulator construction. | select.c accumulator registers and correlated subroutines: bind group key slots and reuse child execution frames, with reset/reentrancy tests. |
| Top-N sort | Projection/key arrays are still built before rejecting losing candidates. | pushOntoSorter/makeSorterRecord: defer owned result construction for proven pure projections until a candidate survives the cutoff. |
| Windows/recursive CTEs | Window keys/annotations, partition buffering and queue/row wrappers remain generic. | window.c frame registers and select.c recursive queues: bind keys and annotations, without weakening full-partition/frame/limit contracts. |
| Preparation | Outer-join binding adds time; semantic validation, repeated access costing and instruction construction remain expensive. | resolve.c/where.c: reuse validated operand metadata and source dependency analysis instead of resolving it again. |
| M1–M7 | Dense wide encoding, bounded decoding, ownership/registry costs, M4 owned scans, M5 full tails and growing NORMAL WAL remain above target. | Keep the original controls and previous rejected experiments; M8 gains do not close these earlier tasks. |

All of these common-query residuals remain optimization targets. No uncommon-case
exception is used to declare the overall 1.2× goal complete.

## Reproduction and provenance

The manifest (`benchmarks/results/m8-opt-performance-manifest.json`) fingerprints
all optimization reports/manifests, changed production/test sources, test result
and build log, plus final/baseline engines and identical harnesses. The pinned
native SQLite source and helper/library hashes are in each query/control report.
The final query command manifest (`benchmarks/results/m8-opt-final-queries-manifest.json`),
full control commands (`benchmarks/results/m8-opt-verified-manifest.json`) and
targeted-repeat commands (`benchmarks/results/m8-opt-final-repeat-manifest.json`)
record exact archive paths. Stage-8 archives are preserved separately.

Archive each build before switching engines, using ordinary file copies that do
not preserve macOS quarantine xattrs. Run benchmarks serially after building and
testing; do not run tests/builds or edit production code during measurements.

```sh
DOTNET_TieredCompilation=0 dotnet artifacts/performance/m8-opt-final2/PumaDB.SqlBench/PumaDB.SqlBench.dll --queries benchmarks/results/local-m8-opt-queries.json
python3 tools/run-m8-controls.py --prefix local-m8-opt --current artifacts/performance/m8-opt-final2 --baseline artifacts/performance/m8-final
```
