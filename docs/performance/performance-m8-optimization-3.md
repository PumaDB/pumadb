# M8 optimization: index residuals, windows and preparation

This pass starts from the final engine in the [previous optimization report](performance-m8-optimization-2.md),
SHA-256 `be08dc743dee511c70e0aa9663dbb2de7ddc2c91ef6440dc00c15c66a1401b3f`.
The native reference remains SQLite 3.54.0, source ID `be8d059e9a49`.
Development and measurements remain local to macOS arm64, Apple M4 Max, .NET 10
Release with tiered compilation disabled. Production SQL/storage execution stays
managed. The overall 1.2× common-workload objective remains open.

Ratios mean **managed median time / native median time**. Improvements compare
managed elapsed times directly between engines. Native-denominator variation is
not counted as an improvement. The existing 19-query harness and all 179 M1–M7
controls are unchanged.

## SQLite comparisons and retained changes

| Native implementation | Managed change | Guards and remaining work |
| --- | --- | --- |
| [wherecode.c `codeDeferredSeek`](../../vendor/sqlite/source/src/wherecode.c) and [vdbe.c `OP_Column`](../../vendor/sqlite/source/src/vdbe.c) read indexed columns before completing a table seek. | [Query preparation](../../src/PumaDB/Api/Database.QueryPreparation.cs) binds an entire eligible residual predicate to index cells. [Access iteration](../../src/PumaDB/Api/Database.Planner.cs) rejects failing entries before table lookup or logical-row creation. | Only pure, fully index-readable predicates on a single streaming rowid source qualify. OR access unions, outer joins, windows, generated-column paths, unsupported expressions and unresolved outer references retain their existing evaluation. REAL affinity and comparison collations are preserved. Every visited candidate still observes progress/interrupt. |
| [window.c](../../vendor/sqlite/source/src/window.c) binds partition, ordering and argument registers, and copies partition keys when ownership changes. | [Window execution](../../src/PumaDB/Api/Database.Window.cs) prepares immutable operands/collations once, uses direct loops for memory and spill paths, and copies partition keys only for new dictionary entries. | Prepared metadata contains no mutable execution cells. Unsupported operands use the interpreter. Owned input rows and annotations, frame boundaries, inverse aggregates and full-partition evaluation remain intact. |
| [select.c `pushOntoSorter`](../../vendor/sqlite/source/src/select.c) tests the LIMIT cutoff before owning a sorter result. | [Window output](../../src/PumaDB/Api/Database.WindowStorage.cs) borrows result/key arrays for simple cell and annotation projections, copying only admitted top-N records. Ordinary output also avoids per-row LINQ key construction. | Full window evaluation precedes trimming. DISTINCT, scalar functions, subqueries, small inputs and unbounded output retain their appropriate paths. Stable ties, offset, NULL/collation ordering, spill fallback and owned returned values are preserved. |
| [where.c `wherePathSolver`](../../vendor/sqlite/source/src/where.c) retains the winning `WhereLoop` objects. | [Join ordering](../../src/PumaDB/Api/Database.QueryRewrites.cs) retains the chosen access paths instead of rebuilding their constraints and index choices after the N-best search. | Each retained path has the same preceding source set as its winning chain. Outer/CROSS barriers remain. Rewrites that change sources invalidate access paths; schema/binding reprepare rebuilds them. |
| SQLite prepares only predicates needed by the selected execution loops. | Single-source preparation skips constructing join-only availability partitions; its existing WHERE/ON residuals remain explicit. | Join filtering and null-extension processing still use the full join preparation path. No planning work moves into prepared execution. |

The `partial_index` fixture still uses covering index `t_k_v` in both engines.
Its gain comes from rejecting index entries earlier, not from forcing `t_partial`
or changing query plans. Index records are still fully decoded and validated;
selective field decoding and general expression-index substitution remain future
work. In particular, this pass does not implement the broader substitution rules
in [expr.c `sqlite3IndexedExprLookup`](../../vendor/sqlite/source/src/expr.c).

## Validation and rejected experiments

The final engine passes **1,770/1,770 tests, zero skips**, and the Release solution
build has **zero warnings and errors**. Added coverage includes:

- [Index residual tests](../../tests/PumaDB.Tests/QueryAccessResidualTests.cs): mixed types, REAL normalization, collations, NULLs, rowid aliases, covered/non-covered reads, owned 5 KB payloads, one-page cache, rebinding, interruption and reset.
- [Window tests](../../tests/PumaDB.Tests/WindowQueryTests.cs): separate identical window ASTs, partition collations, joined/correlated scopes, aggregate/window composition, FILTER, parameter changes, forced spill, LIMIT/offset, DISTINCT and retained result ownership.
- [Planner tests](../../tests/PumaDB.Tests/QueryPlannerTests.cs): all six three-table source permutations, CROSS barriers, OR access, dependent keys, statistics and schema-triggered reprepare.

The first window-binding checkpoint improved execution but regressed preparation
by 23–36%. Direct construction and removal of unused single-source join analysis
eliminated that regression in the final paired runs. An aggregate string-dispatch
experiment produced no clear CPU improvement and was **reverted**; its stage-4
measurements remain in the checkpoint history.

An initial solution build stalled without local IPC access. Four query reports
named `m8-opt3-final-*-queries.json` overlapped that stalled process and are
explicitly **excluded from performance conclusions**. The build was stopped and
completed with IPC access; the `m8-opt3-verified-*-queries.json` pairs below were
then collected serially with no concurrent builds/tests. The evidence manifest
retains both sets with their status. An added test initially used the M9 function
`printf`; it was corrected to the implemented `abs` function before final validation.

<!-- GENERATED MEASUREMENTS FOLLOW -->

## Final query execution

Primary and opposite-process-order repeat; all 19 typed checksums and row counts match SQLite.

| Scenario | Baseline / native | Final / native | Repeat / native | Managed change | Repeat change |
| --- | ---: | ---: | ---: | ---: | ---: |
| scan | 0.70× | 0.77× | 0.71× | +7.5% | -3.4% |
| aggregate | 4.24× | 4.50× | 4.42× | +1.3% | +4.8% |
| sort_top100 | 2.68× | 2.64× | 2.57× | -1.1% | -6.7% |
| join | 2.78× | 2.78× | 2.84× | +0.1% | +0.9% |
| left_join | 4.45× | 4.47× | 4.58× | +0.9% | -0.4% |
| full_join | 1.58× | 1.58× | 1.61× | -1.1% | +0.6% |
| distinct_collation | 1.01× | 1.01× | 1.01× | +0.8% | -0.8% |
| covering_range | 2.10× | 2.17× | 2.14× | +3.8% | -3.1% |
| expression_index | 2.35× | 2.16× | 2.16× | -10.2% | +2.2% |
| partial_index | 5.56× | 2.65× | 2.74× | -53.5% | -53.4% |
| or_in | 3.47× | 3.38× | 3.58× | +0.5% | -0.1% |
| correlated_subquery | 4.78× | 4.85× | 4.88× | +1.9% | +0.5% |
| derived_table | 4.85× | 5.41× | 4.84× | +0.9% | +1.1% |
| union_all | 2.87× | 2.91× | 2.78× | +1.9% | +1.0% |
| intersect | 0.53× | 0.52× | 0.53× | -3.5% | -2.3% |
| cte_materialized | 4.11× | 4.21× | 4.22× | +0.1% | +1.4% |
| recursive_cte | 1.48× | 1.50× | 1.55× | +3.0% | +1.5% |
| window_rank | 3.49× | 1.79× | 1.82× | -48.6% | -47.8% |
| window_frame | 2.19× | 1.38× | 1.40× | -35.1% | -35.1% |

## Preparation measured separately

Primary and opposite-process-order repeat; all 19 typed checksums and row counts match SQLite.

| Scenario | Baseline / native | Final / native | Repeat / native | Managed change | Repeat change |
| --- | ---: | ---: | ---: | ---: | ---: |
| scan | 1.64× | 1.63× | 1.60× | -1.3% | -3.5% |
| aggregate | 3.58× | 3.08× | 3.09× | -11.1% | -13.5% |
| sort_top100 | 2.49× | 2.17× | 2.08× | -13.4% | -18.3% |
| join | 14.06× | 11.24× | 11.59× | -21.6% | -23.4% |
| left_join | 5.29× | 5.29× | 5.51× | +2.5% | -1.5% |
| full_join | 4.06× | 4.21× | 4.26× | +2.6% | -0.8% |
| distinct_collation | 2.75× | 2.17× | 2.12× | -21.6% | -19.0% |
| covering_range | 4.28× | 3.67× | 3.86× | -13.9% | -10.3% |
| expression_index | 4.32× | 3.73× | 3.63× | -10.7% | -16.8% |
| partial_index | 4.66× | 3.85× | 3.82× | -15.7% | -15.9% |
| or_in | 4.16× | 3.71× | 3.84× | -9.7% | -10.8% |
| correlated_subquery | 4.83× | 4.04× | 4.13× | -14.1% | -20.1% |
| derived_table | 3.91× | 3.45× | 3.32× | -10.8% | -15.6% |
| union_all | 5.22× | 4.39× | 4.29× | -16.5% | -20.0% |
| intersect | 3.40× | 2.84× | 2.73× | -20.8% | -23.4% |
| cte_materialized | 4.40× | 4.16× | 3.92× | -6.5% | -7.9% |
| recursive_cte | 3.92× | 3.36× | 3.36× | -14.3% | -17.1% |
| window_rank | 1.56× | 1.47× | 1.45× | -6.5% | -6.7% |
| window_frame | 1.87× | 1.68× | 1.67× | -8.0% | -7.8% |

No M8 prepare/execute increase exceeds 10% in either verified pair. Small changes
remain: aggregate execution is +1.3% / +4.8%, while scan is +7.5% / −3.4%.
Expression-index execution changes −10.2% / +2.2%; this pass claims no new gain
there. The controlled improvements are the selective residual, window workloads
and preparation. This is not a blanket zero-regression claim.

## Managed allocation per operation

These are managed GC bytes, not native allocation or peak operator memory.

| Scenario | Prepare baseline | Prepare final | Execute baseline | Execute final |
| --- | ---: | ---: | ---: | ---: |
| scan | 2,280 | 2,288 | 0 | 0 |
| aggregate | 8,680 | 7,848 | 248,240 | 248,168 |
| sort_top100 | 5,952 | 5,120 | 169,016 | 168,984 |
| join | 33,394 | 27,458 | 284,360 | 286,336 |
| left_join | 9,336 | 9,376 | 78,952 | 79,392 |
| full_join | 9,072 | 9,112 | 1,970,224 | 1,970,664 |
| distinct_collation | 5,584 | 4,752 | 193,624 | 193,592 |
| covering_range | 13,240 | 12,112 | 7,528 | 7,496 |
| expression_index | 7,936 | 7,104 | 13,768 | 13,736 |
| partial_index | 9,008 | 7,696 | 51,312 | 51,440 |
| or_in | 17,211 | 16,344 | 46,952 | 46,936 |
| correlated_subquery | 13,386 | 11,714 | 479,824 | 475,184 |
| derived_table | 14,960 | 13,280 | 177,744 | 177,640 |
| union_all | 12,864 | 11,208 | 9,744 | 9,680 |
| intersect | 12,864 | 11,208 | 14,344 | 14,280 |
| cte_materialized | 26,796 | 25,156 | 231,792 | 231,648 |
| recursive_cte | 16,160 | 14,144 | 76,488 | 76,416 |
| window_rank | 8,056 | 7,720 | 3,127,888 | 1,705,144 |
| window_frame | 8,872 | 8,440 | 112,248 | 84,624 |

## Implementation checkpoints

Each checkpoint retains all 19 queries and both phases. Native denominators vary;
use the final paired managed-time changes above for net improvements.

| Stage | Change | Partial execution | Ranking execution | Ranking preparation | Frame execution | Join preparation |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| Stage 1 (`benchmarks/results/m8-opt3-stage1-queries.json`) | Early bound index residuals | 2.53× | 3.36× | 1.56× | 2.22× | 14.62× |
| Stage 2 (`benchmarks/results/m8-opt3-stage2-queries.json`) | Prepared window operands and reusable partition keys | 2.60× | 2.68× | 2.07× | 1.48× | 14.85× |
| Stage 3 (`benchmarks/results/m8-opt3-stage3-queries.json`) | Remove window-binding LINQ allocation | 2.50× | 2.41× | 1.69× | 1.45× | 13.75× |
| Stage 4 (`benchmarks/results/m8-opt3-stage4-queries.json`) | Aggregate dispatch experiment; reverted after no clear CPU win | 2.68× | 2.40× | 1.68× | 1.50× | 13.58× |
| Stage 5 (`benchmarks/results/m8-opt3-stage5-queries.json`) | Revert aggregate experiment; retain winning join paths | 2.69× | 2.33× | 1.67× | 1.49× | 11.68× |
| Stage 6 (`benchmarks/results/m8-opt3-stage6-queries.json`) | Skip unused single-source join analysis | 3.06× | 2.42× | 1.48× | 1.52× | 11.82× |
| Stage 7 (`benchmarks/results/m8-opt3-stage7-queries.json`) | Borrow bounded window-sort result/key cells; direct ordinary key loops | 2.53× | 1.91× | 1.52× | 1.41× | 11.55× |

## Earlier-layer regression review

The complete sweep contains 179 scenarios. The table retains every primary or
repeat-only managed-time increase above 10%, including observations not reproduced.

| Control | Primary / native | Primary change | Repeat / native | Repeat change |
| --- | ---: | ---: | ---: | ---: |
| record_numeric_row_decode_owned / numeric_row / decode_owned | 0.74× | -3.4% | 0.76× | +12.7% |
| decimal_exponent_utf8 | 1.18× | +12.2% | 1.17× | -0.7% |

The decimal/exponent conversion flag (+12.2%) repeats at −0.7%. The numeric
owned-decode repeat-only flag (+12.7%) was checked in two further pairs with
opposite process orders: **+5.4% and +0.5%**, at **0.76× and 0.69× native**.
No primitive codec code changed. All observed flags and follow-ups remain in the
raw reports; the measurements do not establish a persistent >10% regression.

The primary native-default FULL/3000-commit ratio of **0.43×** is an I/O outlier:
native time was 278.5 ms versus 108.2 ms in the baseline process, while managed
times were effectively unchanged (118.53 versus 118.58 ms). It is **not an engine
improvement**. The repeat is also unstable: its native-default FULL/3000 ratio
is **0.35×**, with a much slower managed baseline process as well. Neither
observation establishes a FULL-mode speedup; production pager/I/O code is unchanged.
NORMAL/FULL and conservative-PSOW controls remain separate.

## Complete M1–M7 matrix

The original ownership contracts, fixtures and native boundaries are retained.
Native-owned B-tree diagnostics are additional comparisons, not replacements for
the original owned scan/seek controls. Dashes mean no separate repeat was needed.

### M1 original varints

Primary current (`benchmarks/results/m8-opt3-controls-current-m1-codecs.json`) · Primary baseline (`benchmarks/results/m8-opt3-controls-baseline-m1-codecs.json`)

| Scenario | Baseline / native | Final / native | Managed change | Repeat / native | Repeat change |
| --- | ---: | ---: | ---: | ---: | ---: |
| varint_encode_decode | 0.55× | 0.55× | -0.0% | 0.52× | +0.8% |

### M1 bounded varints

Primary current (`benchmarks/results/m8-opt3-controls-current-m1-codecs-representative.json`) · Primary baseline (`benchmarks/results/m8-opt3-controls-baseline-m1-codecs-representative.json`)

| Scenario | Baseline / native | Final / native | Managed change | Repeat / native | Repeat change |
| --- | ---: | ---: | ---: | ---: | ---: |
| original_6_7_byte_encode / original_6_7_byte / encode | 0.51× | 0.50× | -1.1% | 0.49× | +0.1% |
| original_6_7_byte_decode / original_6_7_byte / decode | 1.39× | 1.41× | +1.9% | 1.41× | -1.3% |
| original_6_7_byte_encode_decode / original_6_7_byte / encode_decode | 0.51× | 0.50× | -0.4% | 0.51× | -0.8% |
| mixed_1_9_byte_encode / mixed_1_9_byte / encode | 0.72× | 0.73× | -0.9% | 0.73× | -3.5% |
| mixed_1_9_byte_decode / mixed_1_9_byte / decode | 1.49× | 1.51× | +2.7% | 1.49× | -5.7% |
| mixed_1_9_byte_encode_decode / mixed_1_9_byte / encode_decode | 0.58× | 0.57× | -1.5% | 0.59× | -0.6% |
| packed_record_header_encode / packed_record_header / encode | 1.52× | 1.48× | -7.3% | 1.65× | +8.3% |
| packed_record_header_decode / packed_record_header / decode | 2.29× | 2.45× | -7.7% | 2.44× | -8.7% |
| packed_record_header_encode_decode / packed_record_header / encode_decode | 1.82× | 1.68× | -9.9% | 1.64× | -5.8% |
| exact_span_page_edge_encode / exact_span_page_edge / encode | 0.67× | 0.70× | -3.8% | 0.72× | +4.8% |
| exact_span_page_edge_decode / exact_span_page_edge / decode | 1.94× | 1.99× | +5.7% | 1.87× | -3.6% |
| exact_span_page_edge_encode_decode / exact_span_page_edge / encode_decode | 0.56× | 0.58× | +4.8% | 0.53× | -0.0% |

### M1 owned records

Primary current (`benchmarks/results/m8-opt3-controls-current-m1-codecs-records.json`) · Primary baseline (`benchmarks/results/m8-opt3-controls-baseline-m1-codecs-records.json`)

| Scenario | Baseline / native | Final / native | Managed change | Repeat / native | Repeat change |
| --- | ---: | ---: | ---: | ---: | ---: |
| record_numeric_row_encode_owned / numeric_row / encode_owned | 0.55× | 0.57× | +6.9% | 0.60× | +5.2% |
| record_numeric_row_decode_owned / numeric_row / decode_owned | 0.72× | 0.74× | -3.4% | 0.76× | +12.7% |
| record_text_blob_row_encode_owned / text_blob_row / encode_owned | 0.53× | 0.49× | -4.0% | 0.56× | +5.1% |
| record_text_blob_row_decode_owned / text_blob_row / decode_owned | 0.47× | 0.49× | +2.2% | 0.49× | +2.3% |
| record_wide_header_encode_owned / wide_header / encode_owned | 0.81× | 0.83× | +1.4% | 0.82× | -0.5% |
| record_wide_header_decode_owned / wide_header / decode_owned | 0.92× | 0.92× | +0.3% | 0.95× | +2.9% |
| record_wide_numeric_encode_owned / wide_numeric / encode_owned | 2.00× | 1.94× | -3.1% | 2.03× | -4.0% |
| record_wide_numeric_decode_owned / wide_numeric / decode_owned | 0.98× | 0.99× | -0.0% | 0.98× | +0.3% |
| record_wide_alternating_nulls_encode_owned / wide_alternating_nulls / encode_owned | 2.00× | 2.00× | -3.2% | 2.15× | +4.3% |
| record_wide_alternating_nulls_decode_owned / wide_alternating_nulls / decode_owned | 0.83× | 0.84× | +1.5% | 0.86× | +0.2% |
| record_wide_mixed_numeric_encode_owned / wide_mixed_numeric / encode_owned | 1.84× | 1.79× | +3.9% | 1.83× | +2.6% |
| record_wide_mixed_numeric_decode_owned / wide_mixed_numeric / decode_owned | 1.01× | 1.02× | +0.4% | 1.02× | +1.6% |
| record_wide_all_nulls_encode_owned / wide_all_nulls / encode_owned | 0.73× | 0.71× | -2.5% | 0.72× | +0.3% |
| record_wide_all_nulls_decode_owned / wide_all_nulls / decode_owned | 0.67× | 0.70× | +0.6% | 0.70× | -0.0% |
| record_wide_constants_encode_owned / wide_constants / encode_owned | 1.79× | 1.86× | +0.1% | 1.69× | +0.0% |
| record_wide_constants_decode_owned / wide_constants / decode_owned | 0.83× | 0.84× | +0.5% | 0.85× | +0.8% |

### M1 affinity/text

Primary current (`benchmarks/results/m8-opt3-controls-current-m1-codecs-values.json`) · Primary baseline (`benchmarks/results/m8-opt3-controls-baseline-m1-codecs-values.json`)

| Scenario | Baseline / native | Final / native | Managed change | Repeat / native | Repeat change |
| --- | ---: | ---: | ---: | ---: | ---: |
| decimal_affinity_utf8 | 1.16× | 1.05× | -9.1% | 0.97× | -11.9% |
| decimal_affinity_utf16le | 1.16× | 1.08× | -6.4% | 1.04× | -1.5% |
| integer_affinity_utf8 | 0.79× | 0.74× | -2.8% | 0.76× | -0.4% |
| integer_affinity_utf16le | 1.10× | 1.12× | +5.5% | 1.11× | +1.2% |
| text_utf8_to_utf16le | 1.01× | 1.05× | -0.8% | 0.99× | +1.8% |
| text_utf16le_to_utf8 | 0.93× | 0.98× | +3.9% | 0.97× | +0.1% |
| text_utf16le_ascii_to_utf8 | 0.63× | 0.63× | -1.0% | 0.62× | -1.0% |
| text_utf16le_short_to_utf8 | 1.60× | 1.62× | +3.9% | 1.66× | -1.3% |
| text_utf16le_dense_to_utf8 | 1.10× | 1.11× | +0.1% | 1.10× | -0.1% |
| text_utf16be_to_utf8 | 1.23× | 1.29× | +1.7% | 1.25× | +0.8% |
| text_utf16be_short_to_utf8 | 1.58× | 1.72× | +6.0% | 1.63× | +8.7% |
| text_utf16be_ascii_to_utf8 | 0.86× | 0.87× | +0.3% | 0.86× | -0.1% |
| text_utf16be_dense_to_utf8 | 1.49× | 1.38× | -6.9% | 1.23× | -1.1% |
| text_utf16be_long_to_utf8 | 1.03× | 1.03× | -0.6% | 1.03× | +0.0% |
| declared_affinity | 0.47× | 0.42× | -3.4% | 0.47× | +1.3% |
| declared_affinity_integer | 0.87× | 0.87× | +0.0% | 0.70× | -0.0% |
| declared_affinity_text | 0.92× | 1.14× | -0.6% | 0.73× | +0.0% |
| declared_affinity_varchar | 0.74× | 1.00× | +0.0% | 0.73× | +0.3% |
| declared_affinity_blob | 0.85× | 0.92× | -8.2% | 0.77× | +0.0% |
| declared_affinity_real | 0.79× | 0.79× | -0.6% | 0.78× | +0.0% |
| declared_affinity_numeric | 0.91× | 0.83× | -0.8% | 0.99× | -9.8% |
| declared_affinity_late_int | 0.41× | 0.43× | +1.8% | 0.46× | +3.9% |
| decimal_signed_utf8 | 1.16× | 1.18× | +1.4% | 1.14× | +2.0% |
| decimal_whitespace_utf8 | 1.16× | 1.21× | +4.9% | 1.15× | -10.1% |
| decimal_exponent_utf8 | 1.06× | 1.18× | +12.2% | 1.17× | -0.7% |
| integer_boundary_utf8 | 0.97× | 0.98× | +1.2% | 0.96× | -0.3% |
| decimal_long_utf8 | 0.71× | 0.69× | -1.7% | 0.71× | +0.9% |

### M1 comparisons

Primary current (`benchmarks/results/m8-opt3-controls-current-m1-codecs-comparisons.json`) · Primary baseline (`benchmarks/results/m8-opt3-controls-baseline-m1-codecs-comparisons.json`)

| Scenario | Baseline / native | Final / native | Managed change | Repeat / native | Repeat change |
| --- | ---: | ---: | ---: | ---: | ---: |
| mixed_storage_class_compare | 1.15× | 1.19× | +1.6% | 1.24× | +3.6% |

### M1 checksums

Primary current (`benchmarks/results/m8-opt3-controls-current-m1-codecs-checksums.json`) · Primary baseline (`benchmarks/results/m8-opt3-controls-baseline-m1-codecs-checksums.json`)

| Scenario | Baseline / native | Final / native | Managed change | Repeat / native | Repeat change |
| --- | ---: | ---: | ---: | ---: | ---: |
| wal_checksum_8_little_endian | 1.35× | 1.34× | -0.5% | 1.34× | -0.8% |
| wal_checksum_8_big_endian | 1.35× | 1.35× | -0.1% | 1.34× | -0.4% |
| wal_checksum_24_little_endian | 1.11× | 1.11× | +0.2% | 1.11× | +0.8% |
| wal_checksum_24_big_endian | 1.11× | 1.10× | -0.6% | 1.11× | +0.6% |
| wal_checksum_40_little_endian | 1.00× | 1.01× | +0.2% | 0.99× | -0.3% |
| wal_checksum_40_big_endian | 1.00× | 1.00× | +0.6% | 0.99× | -0.6% |
| wal_checksum_512_little_endian | 1.05× | 1.04× | -0.3% | 1.04× | +0.5% |
| wal_checksum_512_big_endian | 0.77× | 0.77× | +0.2% | 0.77× | +0.2% |
| wal_checksum_4096_little_endian | 1.01× | 1.01× | -0.2% | 1.02× | +0.2% |
| wal_checksum_4096_big_endian | 0.74× | 0.74× | +0.1% | 0.74× | -0.2% |
| wal_checksum_65536_little_endian | 1.00× | 1.01× | +0.1% | 1.00× | -0.2% |
| wal_checksum_65536_big_endian | 0.73× | 0.74× | +0.7% | 0.73× | +0.2% |

### M2 VFS

Primary current (`benchmarks/results/m8-opt3-controls-current-m2-vfs.json`) · Primary baseline (`benchmarks/results/m8-opt3-controls-baseline-m2-vfs.json`)

| Scenario | Baseline / native | Final / native | Managed change | Repeat / native | Repeat change |
| --- | ---: | ---: | ---: | ---: | ---: |
| warm_pread_4096 | 1.04× | 1.04× | +1.9% | — | — |
| warm_pwrite_4096 | 1.02× | 1.03× | +0.1% | — | — |
| file_length | 1.07× | 1.07× | +0.8% | — | — |
| shared_lock_unlock | 1.10× | 1.10× | -0.8% | — | — |
| already_held_shared_lock | 2.25× | 2.25× | +0.0% | — | — |
| shared_owner_churn | 59.38× | 55.99× | -2.0% | — | — |
| canonical_path_has_moved | 1.01× | 1.00× | -1.1% | — | — |
| database_already_held_shared_lock | 2.00× | 2.00× | -0.3% | — | — |
| database_shared_owner_churn | 2.18× | 2.22× | -0.2% | — | — |
| database_shared_lock_unlock | 1.08× | 1.09× | -0.3% | — | — |

### M3 pager/WAL

Primary current (`benchmarks/results/m8-opt3-controls-current-m3-pager.json`) · Primary baseline (`benchmarks/results/m8-opt3-controls-baseline-m3-pager.json`)

| Scenario | Baseline / native | Final / native | Managed change | Repeat / native | Repeat change |
| --- | ---: | ---: | ---: | ---: | ---: |
| hot_16_pages / native-default | 2.01× | 2.04× | +1.1% | 2.02× | +0.3% |
| cyclic_64_pages_cache_8 / native-default | 1.09× | 1.12× | +2.0% | 1.07× | -2.1% |
| hot_16_pages_copy_range / native-default | 1.01× | 1.03× | +0.6% | 1.01× | -8.8% |
| cyclic_64_pages_cache_8_copy_range / native-default | 1.09× | 1.07× | -0.5% | 1.03× | -2.6% |
| batch_16_pages / NORMAL / native-default | 0.94× | 0.95× | +3.8% | 0.97× | +3.2% |
| growing_wal_300_commits / NORMAL / native-default | 1.36× | 1.35× | +2.4% | 1.36× | +2.2% |
| growing_wal_3000_commits / NORMAL / native-default | 1.32× | 1.31× | +1.4% | 1.33× | +0.8% |
| batch_16_pages / FULL / native-default | 0.99× | 1.00× | -2.0% | 0.98× | -5.6% |
| growing_wal_300_commits / FULL / native-default | 1.16× | 1.17× | +0.2% | 1.15× | -0.7% |
| growing_wal_3000_commits / FULL / native-default | 1.10× | 0.43× | -0.0% | 0.35× | -53.7% |
| batch_16_pages / FULL / conservative-psow-0 | 0.97× | 0.95× | +1.7% | 0.96× | +0.4% |
| growing_wal_300_commits / FULL / conservative-psow-0 | 1.05× | 1.08× | +4.3% | 1.08× | +0.7% |
| growing_wal_3000_commits / FULL / conservative-psow-0 | 0.96× | 1.05× | +0.2% | 1.06× | +3.4% |

### M4 B-tree

Primary current (`benchmarks/results/m8-opt3-controls-current-m4-btree.json`) · Primary baseline (`benchmarks/results/m8-opt3-controls-baseline-m4-btree.json`)

| Scenario | Baseline / native | Final / native | Managed change | Repeat / native | Repeat change |
| --- | ---: | ---: | ---: | ---: | ---: |
| insert_3000_single_transaction / NORMAL | 1.01× | 1.03× | +5.5% | — | — |
| insert_3000_single_transaction / FULL | 1.01× | 1.00× | -2.0% | — | — |
| rowid_random_seek_copy_payload | 1.24× | 1.29× | +3.2% | — | — |
| cursor_scan_copy_payload | 1.85× | 1.77× | -3.6% | — | — |
| rowid_random_seek_owned_native_control | 0.98× | 0.96× | +1.8% | — | — |
| cursor_scan_owned_native_control | 0.67× | 0.59× | -6.3% | — | — |

### M4 original index-prefix search

Primary current (`benchmarks/results/m8-opt3-controls-current-m4-indexes.json`) · Primary baseline (`benchmarks/results/m8-opt3-controls-baseline-m4-indexes.json`)

| Scenario | Baseline / native | Final / native | Managed change | Repeat / native | Repeat change |
| --- | ---: | ---: | ---: | ---: | ---: |
| integer_index_random_prefix_seek_copy_record | 1.43× | 1.41× | +0.9% | — | — |

### M4 native-owned index diagnostic

Primary current (`benchmarks/results/m8-opt3-controls-current-m4-indexes-owned.json`) · Primary baseline (`benchmarks/results/m8-opt3-controls-baseline-m4-indexes-owned.json`)

| Scenario | Baseline / native | Final / native | Managed change | Repeat / native | Repeat change |
| --- | ---: | ---: | ---: | ---: | ---: |
| integer_index_owned_native_control | 1.13× | 1.15× | +0.9% | — | — |

### M5 preparation

Primary current (`benchmarks/results/m8-opt3-controls-current-m5-prepare.json`) · Primary baseline (`benchmarks/results/m8-opt3-controls-baseline-m5-prepare.json`)

| Scenario | Baseline / native | Final / native | Managed change | Repeat / native | Repeat change |
| --- | ---: | ---: | ---: | ---: | ---: |
| aliased_expression / held_read / string | 1.18× | 1.19× | +1.0% | — | — |
| aliased_expression / held_read / preencoded_utf8 | 1.19× | 1.11× | -6.7% | — | — |
| aliased_expression / autocommit / string | 1.11× | 1.10× | -1.8% | — | — |
| aliased_expression / autocommit / preencoded_utf8 | 1.14× | 1.14× | -2.1% | — | — |
| unaliased_expression / held_read / string | 1.08× | 1.05× | -3.5% | — | — |
| unaliased_expression / held_read / preencoded_utf8 | 1.07× | 1.03× | -2.4% | — | — |
| unaliased_expression / autocommit / string | 1.06× | 1.09× | +0.5% | — | — |
| unaliased_expression / autocommit / preencoded_utf8 | 1.09× | 1.09× | -3.5% | — | — |
| table_point_query / held_read / string | 1.59× | 1.55× | -2.9% | — | — |
| table_point_query / held_read / preencoded_utf8 | 1.65× | 1.67× | +0.1% | — | — |
| table_point_query / autocommit / string | 1.63× | 1.57× | -4.3% | — | — |
| table_point_query / autocommit / preencoded_utf8 | 1.67× | 1.63× | -3.4% | — | — |
| wide_projection_16 / held_read / string | 1.38× | 1.36× | -1.1% | — | — |
| wide_projection_16 / held_read / preencoded_utf8 | 1.37× | 1.41× | +0.9% | — | — |
| wide_projection_16 / autocommit / string | 1.37× | 1.40× | -0.7% | — | — |
| wide_projection_16 / autocommit / preencoded_utf8 | 1.40× | 1.39× | -0.3% | — | — |
| named_projection_16 / held_read / string | 1.29× | 1.27× | -1.7% | — | — |
| named_projection_16 / held_read / preencoded_utf8 | 1.34× | 1.32× | -1.1% | — | — |
| named_projection_16 / autocommit / string | 1.31× | 1.32× | -1.2% | — | — |
| named_projection_16 / autocommit / preencoded_utf8 | 1.30× | 1.30× | -0.7% | — | — |
| named_projection_64 / held_read / string | 0.61× | 0.62× | +2.8% | — | — |
| named_projection_64 / held_read / preencoded_utf8 | 0.62× | 0.62× | +1.9% | — | — |
| named_projection_64 / autocommit / string | 0.62× | 0.63× | +3.0% | — | — |
| named_projection_64 / autocommit / preencoded_utf8 | 0.61× | 0.61× | +1.3% | — | — |
| table_query_24_indexes / held_read / string | 1.58× | 1.35× | -15.0% | — | — |
| table_query_24_indexes / held_read / preencoded_utf8 | 1.59× | 1.38× | -15.7% | — | — |
| table_query_24_indexes / autocommit / string | 1.61× | 1.29× | -14.8% | — | — |
| table_query_24_indexes / autocommit / preencoded_utf8 | 1.58× | 1.38× | -15.1% | — | — |
| first_statement_long_tail / held_read / string | 1.37× | 1.39× | +2.2% | — | — |
| first_statement_long_tail / held_read / preencoded_utf8 | 2.59× | 2.63× | +3.6% | — | — |
| first_statement_long_tail / autocommit / string | 1.40× | 1.43× | +0.8% | — | — |
| first_statement_long_tail / autocommit / preencoded_utf8 | 2.55× | 2.48× | -3.0% | — | — |
| first_statement_late_unicode_tail / held_read / string | 1.37× | 1.40× | +1.4% | — | — |
| first_statement_late_unicode_tail / held_read / preencoded_utf8 | 2.60× | 2.66× | +1.1% | — | — |
| first_statement_late_unicode_tail / autocommit / string | 1.37× | 1.40× | +2.9% | — | — |
| first_statement_late_unicode_tail / autocommit / preencoded_utf8 | 2.57× | 2.56× | +2.3% | — | — |
| first_statement_long_tail_read_sql / held_read / string | 1.38× | 1.36× | +3.6% | — | — |
| first_statement_long_tail_read_sql / held_read / preencoded_utf8 | 2.59× | 2.61× | +2.4% | — | — |
| first_statement_long_tail_read_sql / autocommit / string | 1.38× | 1.41× | +1.5% | — | — |
| first_statement_long_tail_read_sql / autocommit / preencoded_utf8 | 2.68× | 2.63× | -1.2% | — | — |
| first_statement_quoted_semicolon_tail / held_read / string | 1.64× | 1.72× | +2.6% | — | — |
| first_statement_quoted_semicolon_tail / held_read / preencoded_utf8 | 3.39× | 3.37× | -0.4% | — | — |
| first_statement_quoted_semicolon_tail / autocommit / string | 1.66× | 1.67× | +0.4% | — | — |
| first_statement_quoted_semicolon_tail / autocommit / preencoded_utf8 | 3.41× | 3.34× | -1.6% | — | — |

### M6 execution

Primary current (`benchmarks/results/m8-opt3-controls-current-m6-execution.json`) · Primary baseline (`benchmarks/results/m8-opt3-controls-baseline-m6-execution.json`)

| Scenario | Baseline / native | Final / native | Managed change | Repeat / native | Repeat change |
| --- | ---: | ---: | ---: | ---: | ---: |
| prepared_expression_held_read | 0.99× | 0.98× | +1.1% | — | — |
| prepared_expression_autocommit | 1.02× | 1.01× | -0.9% | — | — |
| prepared_primary_key_lookup | 1.08× | 1.07× | -0.6% | — | — |
| prepared_narrow_scan_ordered | 0.96× | 1.02× | +4.5% | — | — |
| prepared_narrow_scan_unordered | 1.02× | 1.00× | +2.9% | — | — |
| prepared_wide_projection_scan_unordered | 0.59× | 0.59× | -1.5% | — | — |
| sparse_parameter_name_and_index | 0.34× | 0.36× | +0.2% | — | — |

### M7 DML

Primary current (`benchmarks/results/m8-opt3-controls-current-m7-dml.json`) · Primary baseline (`benchmarks/results/m8-opt3-controls-baseline-m7-dml.json`)

| Scenario | Baseline / native | Final / native | Managed change | Repeat / native | Repeat change |
| --- | ---: | ---: | ---: | ---: | ---: |
| strict_checked_generated_unique_insert / NORMAL | 1.16× | 1.11× | -3.2% | — | — |
| after_insert_trigger_audit / NORMAL | 1.18× | 0.99× | -15.2% | — | — |
| indexed_update_same_rowid / NORMAL | 1.00× | 0.94× | -4.9% | — | — |
| indexed_update_changed_rowid / NORMAL | 1.10× | 1.12× | -1.0% | — | — |
| foreign_key_parent_lookup_insert / NORMAL | 0.97× | 0.91× | -4.9% | — | — |
| indexed_update_interior_pages / NORMAL | 0.93× | 0.94× | +1.0% | — | — |
| indexed_update_moving_rowids / NORMAL | 1.15× | 1.11× | -1.6% | — | — |
| indexed_update_all_values_changed / NORMAL | 1.07× | 1.01× | -3.8% | — | — |
| indexed_update_interior_all_values_changed / NORMAL | 1.19× | 1.16× | -18.2% | — | — |
| update_with_unaffected_index / NORMAL | 1.25× | 1.14× | -6.3% | — | — |

### M7 maintenance

Primary current (`benchmarks/results/m8-opt3-controls-current-m7-maintenance.json`) · Primary baseline (`benchmarks/results/m8-opt3-controls-baseline-m7-maintenance.json`)

| Scenario | Baseline / native | Final / native | Managed change | Repeat / native | Repeat change |
| --- | ---: | ---: | ---: | ---: | ---: |
| blob_write_32_bytes_in_64k / NORMAL | 0.58× | 0.59× | -0.9% | — | — |
| add_nullable_column_128_rows / NORMAL | 0.91× | 0.97× | -2.2% | — | — |
| add_nullable_column_1000_rows / NORMAL | 0.80× | 0.85× | +2.5% | — | — |
| create_index_with_two_existing_indexes / NORMAL | 1.06× | 1.02× | -1.6% | — | — |
| create_index_shuffled_keys / NORMAL | 1.13× | 1.04× | -8.1% | — | — |

### M7 sustained DML

Primary current (`benchmarks/results/m8-opt3-controls-current-m7-dml-long.json`) · Primary baseline (`benchmarks/results/m8-opt3-controls-baseline-m7-dml-long.json`)

| Scenario | Baseline / native | Final / native | Managed change | Repeat / native | Repeat change |
| --- | ---: | ---: | ---: | ---: | ---: |
| indexed_update_same_rowid / NORMAL | 1.03× | 0.97× | -0.2% | — | — |
| indexed_update_changed_rowid / NORMAL | 1.12× | 1.11× | -0.5% | — | — |
| indexed_update_interior_pages / NORMAL | 1.02× | 1.00× | -0.2% | — | — |
| indexed_update_moving_rowids / NORMAL | 0.99× | 1.00× | +0.9% | — | — |
| indexed_update_all_values_changed / NORMAL | 1.01× | 0.98× | +0.1% | — | — |
| indexed_update_interior_all_values_changed / NORMAL | 1.06× | 1.03× | -0.1% | — | — |
| update_with_unaffected_index / NORMAL | 1.12× | 1.09× | -0.8% | — | — |

### SQL controls

Primary current (`benchmarks/results/m8-opt3-controls-current-sql.json`) · Primary baseline (`benchmarks/results/m8-opt3-controls-baseline-sql.json`)

| Scenario | Baseline / native | Final / native | Managed change | Repeat / native | Repeat change |
| --- | ---: | ---: | ---: | ---: | ---: |
| prepare_finalize / NORMAL | 1.13× | 1.21× | +6.4% | — | — |
| prepared_primary_key_lookup / NORMAL | 1.03× | 1.04× | +0.1% | — | — |
| batched_insert / NORMAL | 1.10× | 1.10× | -0.4% | — | — |
| batched_insert / FULL | 1.12× | 1.15× | +3.6% | — | — |
| single_insert_commits / NORMAL | 1.24× | 1.30× | +4.2% | — | — |
| single_insert_commits / FULL | 1.12× | 1.09× | -2.6% | — | — |

## Remaining source-driven targets

| Area | Remaining cause and next comparison |
| --- | --- |
| Index access | The residual now runs before logical-row/table ownership, but every index field is still decoded. Compare VDBE lazy `OP_Column` field offsets/liveness and B-tree cursor bookkeeping; retain complete corruption validation and overflow/page-lifetime guarantees. Partial fixture remains 2.65–2.74×. |
| Expression indexes | General substitution into projection/aggregation remains missing. Follow `sqlite3IndexedExprLookup` expression identity, affinity/subtype and null-extended-row rules; the present change only maps ordinary indexed columns. |
| Windows | Bound keys and top-N ownership reduce work, but owned input rows, order-key arrays, per-row annotation dictionaries and generic projection remain. Compare window.c result-register lifetimes and compatible-window sharing. Ranking remains 1.79–1.82×; frame 1.38–1.40×. |
| Aggregates and correlation | Per-group accumulator creation, generic expression/aggregate dispatch, result dictionaries, coroutine entry and child frames remain. The isolated enum-dispatch trial did not establish a win; measure broader accumulator/loop changes against func.c/select.c while preserving overflow, floating history, bare min/max rows, FILTER/DISTINCT and spill. |
| Preparation | Winning-loop reuse avoids final replanning, but each N-best candidate repeats dependency, semantic and index analysis. Reuse immutable dependency/costing inputs across candidates without moving work into step. Join preparation is still 11.24–11.59×. Retain wide/24-index and schema/binding reprepare controls. |
| M1–M7 | Wide encoding, bounded varints, short/opposite-endian conversion, registry/owned-lock costs, growing NORMAL WAL, owned B-tree scans and complete UTF-8 tails remain open. The current matrix does not close the 1.2× gate. |

M9 built-ins/configuration, M10 remaining APIs and M11 FTS4/FTS5/RTREE remain
future milestones. These local warm-cache measurements do not establish cold-cache,
concurrent-query, other-platform or power-loss performance.

## Reproduction and provenance

Final engine: `91187fd7c67ca2651d7140c3fdcb5fb0ba7d289bcba383991b7bf3470e3075f5`. Baseline: `be08dc743dee511c70e0aa9663dbb2de7ddc2c91ef6440dc00c15c66a1401b3f`.

The evidence manifest (`benchmarks/results/m8-opt3-performance-manifest.json`) fingerprints all reports, engine/harness binaries, production/test sources and validation artifacts.
Verified query pairs (`benchmarks/results/m8-opt3-verified-queries-manifest.json`), full controls (`benchmarks/results/m8-opt3-controls-manifest.json`), primitive repeat (`benchmarks/results/m8-opt3-repeat-manifest.json`), focused record pairs (`benchmarks/results/m8-opt3-record-repeats-manifest.json`) and pager repeat (`benchmarks/results/m8-opt3-io-repeat-manifest.json`) retain commands and execution order.

Query measurements use three warmups and seven alternating native/managed samples,
separate prepare/finalize and prepared step/consume/reset phases, and the unchanged
2048/64-row fixture: WAL/NORMAL, held read transaction, 128-page cache, zero mmap,
2 MiB query budget and zero sorter workers. Native batches remain in C. Functional
tests also exercise one-page caches, 1 KiB budgets and worker/spill failures.

Build/test first, then run archives serially without source edits or concurrent
build/test work. Archive with ordinary copies, without preserving quarantine xattrs.

```sh
export DOTNET_CLI_HOME=/tmp/pumadb-dotnet
export DOTNET_TieredCompilation=0
dotnet artifacts/performance/m8-opt3-final/PumaDB.SqlBench/PumaDB.SqlBench.dll --queries benchmarks/results/local-m8-opt3-queries.json
python3 tools/run-m8-controls.py --prefix local-m8-opt3 --current artifacts/performance/m8-opt3-final --baseline artifacts/performance/m8-opt2-final2
```
