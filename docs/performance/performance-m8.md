# M8 performance and regression review

Local macOS arm64, .NET 10 Release with tiered compilation disabled, pinned
SQLite 3.54.0. M8 adds the advanced query engine; **the overall 1.2× performance
objective remains open**. Functional acceptance and performance parity are
separate. Native SQLite is used only as the independent oracle/reference.

All ratios are **managed median / native median**. A value below 1 is faster.
Percent changes below compare managed medians from matching archived harnesses;
they are not ratios of slowdown ratios. Do not add ratios across layers or treat
a microbenchmark as end-to-end throughput. WAL/NORMAL and WAL/FULL controls remain
separate, and benchmarks run serially without concurrent builds or tests.

**M8 is functionally complete: 1,722/1,722 tests pass, with zero skips.** The final
Release solution build has zero warnings/errors. The query benchmark records 19
scenarios in both preparation and execution (38 measurements); all results match
the native typed checksum and row count. The preserved control matrix has 179
scenarios. Nineteen implementation checkpoints and eight complete paired control
sweeps remain published, including unfavorable samples.

## Final query results

Final: stage 19 query report (`benchmarks/results/m8-stage19-queries.json`).
Baseline (`benchmarks/results/m8-baseline-queries.json`) is the pre-M8 implementation;
“Pending” means it could not produce a correct managed result. The percentage
column compares execution medians with that baseline. Preparation covers full
binding, access planning and instruction-template construction.

| Scenario | Baseline execution | Final execution | Final preparation | Managed execution change |
| --- | ---: | ---: | ---: | ---: |
| scan | 0.69× | 0.70× | 1.64× | +0.0% |
| aggregate | 12.81× | 9.61× | 3.23× | -28.2% |
| sort_top100 | 14.71× | 5.29× | 2.58× | -66.1% |
| join | 1095.59× | 11.50× | 14.85× | -99.0% |
| left_join | 10364.55× | 10.99× | 4.70× | -99.9% |
| full_join | Pending | 3.18× | 3.81× | — |
| distinct_collation | 1.49× | 1.32× | 2.59× | -12.3% |
| covering_range | 257.56× | 8.71× | 4.31× | -96.5% |
| expression_index | 73.49× | 9.37× | 4.69× | -87.8% |
| partial_index | 43.37× | 37.83× | 4.53× | -14.9% |
| or_in | 62.75× | 6.62× | 4.69× | -89.4% |
| correlated_subquery | 779.98× | 33.44× | 4.76× | -95.8% |
| derived_table | Pending | 10.79× | 3.82× | — |
| union_all | Pending | 6.67× | 5.39× | — |
| intersect | Pending | 1.01× | 3.75× | — |
| cte_materialized | Pending | 9.92× | 3.87× | — |
| recursive_cte | Pending | 2.31× | 3.61× | — |
| window_rank | Pending | 3.80× | 1.86× | — |
| window_frame | Pending | 2.16× | 2.17× | — |

These are scenario ratios, not a single engine-wide slowdown. General aggregation,
joins, indexed predicates and correlated subqueries still miss the 1.2× objective.
The partial-index fixture selects the covering `t_k_v` range on both engines:
its residual gap is not evidence that the managed planner failed to find an index.
Each report retains both plans, SQL, samples and allocations for inspection.

The fixture uses 2,048 primary rows and 64 secondary rows, WAL/NORMAL, page size
4,096, cache size 128 pages, mmap disabled, a held read transaction, the default
2 MiB query working budget and zero worker threads. There are three warmups and
seven alternating native/managed samples. Native execution stays in a C batch;
there is no P/Invoke for every native row. Setup, validation and plan extraction
are outside timing. Ordered results are also checked by differential unit tests.

## Regression interpretation

M8 does **not** establish a blanket “no regressions” result. The strongest repeatable
increase is preparation: query paths and projection instructions now compile
before execution, and the broader semantic checks cost time. Point queries, wide
projections and schemas with 24 indexes show this clearly. The 24-index baseline
did substantially less work; its increase is real and remains an optimization
target, even though the final ratio against complete native preparation is much
smaller. Long-tail ownership remains a separate M5 residual.

The table below includes every primary control with a final managed-time increase
above 10%. The preceding sweep used stage 18; only prepared UPDATE context bookkeeping
changed between those engines. Percentages compare managed medians, independently
of native timing. The complete matrix below also retains smaller changes and gains.

| Control | Final vs native | Final managed change | Previous sweep managed change |
| --- | ---: | ---: | ---: |
| m1-codecs-representative / exact_span_page_edge_decode | 2.22× | +14.0% | +11.6% |
| m3-pager / growing_wal_3000_commits / FULL / native-default | 3.13× | +30.9% | -2.8% |
| m4-btree / insert_3000_single_transaction / FULL | 1.05× | +14.0% | -2.0% |
| m5-prepare / table_point_query / held_read / string | 1.55× | +31.4% | +35.8% |
| m5-prepare / table_point_query / held_read / preencoded_utf8 | 1.57× | +31.2% | +35.5% |
| m5-prepare / table_point_query / autocommit / string | 1.57× | +32.5% | +34.3% |
| m5-prepare / table_point_query / autocommit / preencoded_utf8 | 1.58× | +29.2% | +34.5% |
| m5-prepare / wide_projection_16 / held_read / string | 1.38× | +35.4% | +31.8% |
| m5-prepare / wide_projection_16 / held_read / preencoded_utf8 | 1.37× | +31.8% | +32.1% |
| m5-prepare / wide_projection_16 / autocommit / string | 1.35× | +26.8% | +32.4% |
| m5-prepare / wide_projection_16 / autocommit / preencoded_utf8 | 1.39× | +31.1% | +30.7% |
| m5-prepare / named_projection_16 / held_read / string | 1.30× | +31.0% | +30.3% |
| m5-prepare / named_projection_16 / held_read / preencoded_utf8 | 1.34× | +31.2% | +26.5% |
| m5-prepare / named_projection_16 / autocommit / string | 1.31× | +35.1% | +28.6% |
| m5-prepare / named_projection_16 / autocommit / preencoded_utf8 | 1.29× | +27.7% | +23.7% |
| m5-prepare / named_projection_64 / held_read / string | 0.62× | +31.4% | +26.3% |
| m5-prepare / named_projection_64 / held_read / preencoded_utf8 | 0.62× | +29.6% | +27.1% |
| m5-prepare / named_projection_64 / autocommit / string | 0.62× | +28.3% | +28.1% |
| m5-prepare / named_projection_64 / autocommit / preencoded_utf8 | 0.62× | +26.9% | +28.0% |
| m5-prepare / table_query_24_indexes / held_read / string | 1.53× | +512.6% | +513.3% |
| m5-prepare / table_query_24_indexes / held_read / preencoded_utf8 | 1.61× | +546.0% | +573.4% |
| m5-prepare / table_query_24_indexes / autocommit / string | 1.48× | +539.7% | +562.8% |
| m5-prepare / table_query_24_indexes / autocommit / preencoded_utf8 | 1.43× | +527.6% | +583.9% |
| m7-dml / indexed_update_same_rowid / NORMAL | 1.04× | +12.3% | +5.0% |
| m7-dml / indexed_update_all_values_changed / NORMAL | 1.10× | +11.4% | +5.8% |

Small primitive timings and short I/O batches vary between sweeps. For example,
stage 17 shuffled-index creation had a +74.7% managed increase, but native time
also roughly doubled; its ratio was 1.06×. Stage 16 showed a −9.2% managed change.
Likewise stage 17 cyclic caller-buffer pager reads rose 26.7% while their native
denominator rose too, leaving a 1.04× ratio. These observations explain why a
single cross-process percentage is not sufficient to attribute a code regression.
They do not erase unfavorable samples or prove that every small residual is noise.
The raw repeated reports are linked in the evidence manifest.

The final M6 controls are 0.58–1.11× native (metadata 0.39×), with no managed-time
increase above 10%. The sustained UPDATE control with an unaffected index is
1.11× native and +2.5% versus pre-M8, after removing unnecessary general context
setup. Short DML samples remain in the table even when their corresponding longer
controls show much smaller changes.

### Final I/O repeat

The same final assembly reran pager/B-tree controls serially. The FULL 3000-commit
outlier was 3.13× in the primary sweep and 1.04× in the repeat. Primary native
samples ranged from 98 to 624 ms and managed samples from 115 to 616 ms; the
median moved when four managed batches exceeded 370 ms. These batches include
synchronous I/O; the individual delays were not traced to specific syscalls. The
primary result remains in the matrix; the repeat does not establish a latency
guarantee or justify relaxing FULL durability.

Repeat commands (`benchmarks/results/m8-release-io-repeat-manifest.json`) ·
Pager samples (`benchmarks/results/m8-release-io-repeat-current-m3-pager.json`) ·
B-tree samples (`benchmarks/results/m8-release-io-repeat-current-m4-btree.json`)

| Scenario | Primary vs native | Same-engine repeat vs native | Repeat managed change vs pre-M8 |
| --- | ---: | ---: | ---: |
| m3-pager / batch_16_pages / FULL / native-default | 0.98× | 0.99× | -2.8% |
| m3-pager / growing_wal_300_commits / FULL / native-default | 1.10× | 1.16× | -0.3% |
| m3-pager / growing_wal_3000_commits / FULL / native-default | 3.13× | 1.04× | +4.0% |
| m3-pager / batch_16_pages / FULL / conservative-psow-0 | 0.96× | 0.94× | -2.0% |
| m3-pager / growing_wal_300_commits / FULL / conservative-psow-0 | 1.04× | 1.08× | -3.3% |
| m3-pager / growing_wal_3000_commits / FULL / conservative-psow-0 | 1.05× | 1.04× | -2.1% |
| m4-btree / insert_3000_single_transaction / FULL | 1.05× | 0.97× | +9.1% |

### Final bounded-varint repeat

A separate serial repeat checks the exact-span/page-edge decode increase. The
decoder source is unchanged by M8; raw timings remain published rather than
attributing an assembly/JIT or scheduling effect without evidence. The generic
bounded-decoding gap itself remains a known optimization target.
The isolated exact-span repeat is **2.19× native and −4.0% managed time versus
pre-M8**, reversing the primary sweep's +14.0% change. That increase did not
persist in the isolated repeat; the absolute native performance gap remains.

Current repeat (`benchmarks/results/m8-release-primitives-repeat-current-m1-codecs-representative.json`) ·
Pre-M8 repeat (`benchmarks/results/m8-release-primitives-repeat-baseline-m1-codecs-representative.json`)

| Scenario | Primary vs native | Same-engine repeat vs native | Primary managed change | Repeat managed change |
| --- | ---: | ---: | ---: | ---: |
| original_6_7_byte_encode | 0.38× | 0.50× | +0.4% | -0.2% |
| original_6_7_byte_decode | 1.39× | 1.38× | -4.7% | +0.8% |
| original_6_7_byte_encode_decode | 0.52× | 0.48× | +3.3% | -0.5% |
| mixed_1_9_byte_encode | 0.71× | 0.74× | -6.4% | +1.9% |
| mixed_1_9_byte_decode | 1.67× | 1.47× | +9.4% | -1.8% |
| mixed_1_9_byte_encode_decode | 0.58× | 0.58× | +3.8% | -1.7% |
| packed_record_header_encode | 1.55× | 1.43× | +0.2% | -3.6% |
| packed_record_header_decode | 2.51× | 2.62× | +0.0% | +5.5% |
| packed_record_header_encode_decode | 1.63× | 1.74× | +0.0% | +7.4% |
| exact_span_page_edge_encode | 0.71× | 0.67× | -3.4% | -4.8% |
| exact_span_page_edge_decode | 2.22× | 2.19× | +14.0% | -4.0% |
| exact_span_page_edge_encode_decode | 0.54× | 0.60× | -1.7% | +1.8% |

## What changed and why

The M8 baseline frequently scanned tables or formed Cartesian products. Preparing
index access, streaming join loops and bounded automatic lookup remove that work.
Predicate evaluation now happens at the first eligible join loop. Derived-table
flattening/pushdown preserves aggregation, DISTINCT, LIMIT, window, collation and
outer-join boundaries. IN subqueries reuse a NULL-aware membership structure only
when uncorrelated; scalar subqueries similarly cache within one execution.

Native `select.c`/`where.c` choose access paths during preparation. M8 now does
that too. Early checkpoint preparation timings excluded some lazily cached path
selection and cannot establish complete preparation parity. The pre-M8 M5 controls
also compiled ordinary projection registers at first execution; M8 compiles their
instructions during prepare and allocates writable register cells at execution.
This is additional real preparation work, not a timing adjustment to hide it.

Measured regression work removed per-node scope-check closures/child arrays,
repeated index-coverage walks, eager register allocation, and per-row temporary
memory-accounting LINQ allocation. Fast-path diagnostics accumulate locally and
flush at observation/completion. The 24-index preparation control improved from
about 6.7× native at stage 12 to about 1.5× after the planner allocation work.
Recursive CTEs reuse step registers instead of compiling/reopening a query for
every queue row. Windows use inverse aggregate state and compatible frame/LIMIT
lookahead. Sorters, joins, recursive queues, compounds, IN and windows spill
through bounded temporary structures rather than retaining unlimited row lists.

The [implementation report](../milestones/milestones-m8.md) maps the managed operators to
SQLite sources and executable tests, and records all intermediate checkpoints.

## Residual costs and next targets

- General index access still constructs owned rows/cells and decodes records
  before interpreting predicates. Native VDBE binds column ordinals, affinity and
  comparison operations once and often reads payload directly from a live cursor.
  Binding predicates to reusable registers and decoding only required fields are
  the largest common targets, especially partial-index and correlated aggregates.
- General joins construct composite row objects and repeatedly resolve expression
  names. Compiling join predicates to ordinal/register operands should reduce the
  remaining gap after the repeated-loop evaluations were removed.
- Grouped aggregates carry generic iterator/state and record ownership costs.
  Existing index order avoids sorting where safe, but native's tight cursor/
  aggregate loops remain cheaper. Correlated aggregation repeats these costs for
  each outer row, making it a particularly useful optimization control.
- Preparation still creates typed AST/binding and instruction objects and performs
  N-best access costing. Wide projections now avoid allocation during scope walks;
  compact instruction construction and reused schema-derived index metadata are
  further targets. Do not recover old timings by moving planning back into step.
- Full partition ranking still sorts and stores keys/annotations. Bounded memory
  bookkeeping and managed row ownership add costs. Preserve small-budget, spill,
  reset, exclusion and multiple-window controls when specializing this path.
- Earlier residuals remain: dense wide-record encoding, general bounded varints,
  short text conversion, owned B-tree scans/index seeks, and full UTF-8 SQL/tail
  ownership. M8 does not establish that these now meet 1.2×.

Memory budgets are per working structure. Large individual values and query
metadata are not capped by that budget; SQL length limits still apply. Spill
correctness/failure/cleanup is tested with 1 KiB budgets and workers 0/2; the
standard query timings below use the default 2 MiB budget and workers 0. They do
not measure concurrent workloads, cold caches, other platforms or power loss.

## Preserved M1–M7 controls: complete final matrix

Every row uses the same harness/fixture for the pre-M8 and final engine. “Before”
and “Final” each divide that engine’s managed median by its paired native median.
“Managed change” divides final managed time by pre-M8 managed time and subtracts
one. Original B-tree copying controls remain primary; additional native-owned
payload controls diagnose ownership differences and do not replace them. The
full-SQL M5 diagnostic includes complete managed SQL ownership, while native
`sqlite3_sql` exposes only the first statement; its denominator is intentionally
unchanged. Ordinary first-statement/tail controls remain alongside it.

### M1 original varint control (1 scenario)

Before report (`benchmarks/results/m8-release-baseline-m1-codecs.json`) · Final report (`benchmarks/results/m8-release-current-m1-codecs.json`)

| Scenario / profile | Before vs native | Final vs native | Managed change |
| --- | ---: | ---: | ---: |
| varint_encode_decode | 0.54× | 0.54× | -0.0% |

### M1 representative bounded varints (12 scenarios)

Before report (`benchmarks/results/m8-release-baseline-m1-codecs-representative.json`) · Final report (`benchmarks/results/m8-release-current-m1-codecs-representative.json`)

| Scenario / profile | Before vs native | Final vs native | Managed change |
| --- | ---: | ---: | ---: |
| original_6_7_byte_encode | 0.49× | 0.38× | +0.4% |
| original_6_7_byte_decode | 1.47× | 1.39× | -4.7% |
| original_6_7_byte_encode_decode | 0.49× | 0.52× | +3.3% |
| mixed_1_9_byte_encode | 0.70× | 0.71× | -6.4% |
| mixed_1_9_byte_decode | 1.54× | 1.67× | +9.4% |
| mixed_1_9_byte_encode_decode | 0.59× | 0.58× | +3.8% |
| packed_record_header_encode | 1.51× | 1.55× | +0.2% |
| packed_record_header_decode | 2.55× | 2.51× | +0.0% |
| packed_record_header_encode_decode | 1.52× | 1.63× | +0.0% |
| exact_span_page_edge_encode | 0.74× | 0.71× | -3.4% |
| exact_span_page_edge_decode | 1.97× | 2.22× | +14.0% |
| exact_span_page_edge_encode_decode | 0.61× | 0.54× | -1.7% |

### M1 owned record encoding and decoding (16 scenarios)

Before report (`benchmarks/results/m8-release-baseline-m1-codecs-records.json`) · Final report (`benchmarks/results/m8-release-current-m1-codecs-records.json`)

| Scenario / profile | Before vs native | Final vs native | Managed change |
| --- | ---: | ---: | ---: |
| record_numeric_row_encode_owned | 0.57× | 0.53× | -2.7% |
| record_numeric_row_decode_owned | 0.72× | 0.74× | -0.6% |
| record_text_blob_row_encode_owned | 0.54× | 0.50× | +5.9% |
| record_text_blob_row_decode_owned | 0.48× | 0.49× | +7.2% |
| record_wide_header_encode_owned | 0.82× | 0.81× | +0.1% |
| record_wide_header_decode_owned | 0.91× | 0.94× | +1.1% |
| record_wide_numeric_encode_owned | 2.20× | 1.96× | -5.3% |
| record_wide_numeric_decode_owned | 1.00× | 0.99× | -0.9% |
| record_wide_alternating_nulls_encode_owned | 2.15× | 2.04× | -10.0% |
| record_wide_alternating_nulls_decode_owned | 0.84× | 0.84× | +0.2% |
| record_wide_mixed_numeric_encode_owned | 1.91× | 1.80× | -5.0% |
| record_wide_mixed_numeric_decode_owned | 1.01× | 1.04× | +8.7% |
| record_wide_all_nulls_encode_owned | 0.79× | 0.74× | +1.9% |
| record_wide_all_nulls_decode_owned | 0.71× | 0.70× | +0.4% |
| record_wide_constants_encode_owned | 1.83× | 1.79× | -1.0% |
| record_wide_constants_decode_owned | 0.85× | 0.86× | +0.1% |

### M1 affinity and text conversion (27 scenarios)

Before report (`benchmarks/results/m8-release-baseline-m1-codecs-values.json`) · Final report (`benchmarks/results/m8-release-current-m1-codecs-values.json`)

| Scenario / profile | Before vs native | Final vs native | Managed change |
| --- | ---: | ---: | ---: |
| decimal_affinity_utf8 | 1.02× | 0.86× | -3.8% |
| decimal_affinity_utf16le | 1.18× | 1.09× | -7.0% |
| integer_affinity_utf8 | 0.76× | 0.61× | -8.9% |
| integer_affinity_utf16le | 1.16× | 1.07× | -7.2% |
| text_utf8_to_utf16le | 1.00× | 1.02× | +3.8% |
| text_utf16le_to_utf8 | 0.91× | 0.96× | +6.4% |
| text_utf16le_ascii_to_utf8 | 0.56× | 0.62× | +9.6% |
| text_utf16le_short_to_utf8 | 1.66× | 1.55× | -3.9% |
| text_utf16le_dense_to_utf8 | 1.07× | 1.11× | +4.3% |
| text_utf16be_to_utf8 | 1.19× | 1.25× | +4.4% |
| text_utf16be_short_to_utf8 | 1.56× | 1.57× | +3.5% |
| text_utf16be_ascii_to_utf8 | 0.82× | 0.81× | -0.4% |
| text_utf16be_dense_to_utf8 | 1.18× | 1.34× | +2.5% |
| text_utf16be_long_to_utf8 | 0.97× | 1.03× | +6.0% |
| declared_affinity | 0.46× | 0.45× | -3.2% |
| declared_affinity_integer | 1.00× | 0.84× | -4.2% |
| declared_affinity_text | 1.20× | 1.00× | -7.8% |
| declared_affinity_varchar | 1.03× | 0.77× | +3.3% |
| declared_affinity_blob | 1.00× | 0.77× | -9.6% |
| declared_affinity_real | 0.85× | 0.79× | -8.3% |
| declared_affinity_numeric | 1.04× | 0.99× | -10.4% |
| declared_affinity_late_int | 0.48× | 0.42× | -9.7% |
| decimal_signed_utf8 | 1.18× | 1.03× | -3.3% |
| decimal_whitespace_utf8 | 1.23× | 1.06× | -4.9% |
| decimal_exponent_utf8 | 1.28× | 1.02× | -10.5% |
| integer_boundary_utf8 | 0.98× | 0.98× | -0.1% |
| decimal_long_utf8 | 0.69× | 0.74× | +6.7% |

### M1 comparison (1 scenario)

Before report (`benchmarks/results/m8-release-baseline-m1-codecs-comparisons.json`) · Final report (`benchmarks/results/m8-release-current-m1-codecs-comparisons.json`)

| Scenario / profile | Before vs native | Final vs native | Managed change |
| --- | ---: | ---: | ---: |
| mixed_storage_class_compare | 1.24× | 1.25× | -0.3% |

### M1 WAL checksums (12 scenarios)

Before report (`benchmarks/results/m8-release-baseline-m1-codecs-checksums.json`) · Final report (`benchmarks/results/m8-release-current-m1-codecs-checksums.json`)

| Scenario / profile | Before vs native | Final vs native | Managed change |
| --- | ---: | ---: | ---: |
| wal_checksum_8_little_endian | 1.35× | 1.35× | +0.5% |
| wal_checksum_8_big_endian | 1.34× | 1.35× | -0.1% |
| wal_checksum_24_little_endian | 1.10× | 1.11× | +0.1% |
| wal_checksum_24_big_endian | 1.10× | 1.11× | +0.4% |
| wal_checksum_40_little_endian | 0.98× | 1.00× | +0.3% |
| wal_checksum_40_big_endian | 0.97× | 1.00× | +0.7% |
| wal_checksum_512_little_endian | 1.03× | 1.03× | +0.1% |
| wal_checksum_512_big_endian | 0.76× | 0.77× | -0.0% |
| wal_checksum_4096_little_endian | 1.02× | 1.01× | +0.0% |
| wal_checksum_4096_big_endian | 0.74× | 0.74× | -0.2% |
| wal_checksum_65536_little_endian | 1.01× | 1.01× | -0.8% |
| wal_checksum_65536_big_endian | 0.73× | 0.73× | +0.0% |

### M2 macOS VFS (10 scenarios)

Before report (`benchmarks/results/m8-release-baseline-m2-vfs.json`) · Final report (`benchmarks/results/m8-release-current-m2-vfs.json`)

| Scenario / profile | Before vs native | Final vs native | Managed change |
| --- | ---: | ---: | ---: |
| warm_pread_4096 | 1.03× | 1.01× | -2.7% |
| warm_pwrite_4096 | 1.01× | 1.02× | +0.7% |
| file_length | 1.07× | 1.05× | +0.3% |
| shared_lock_unlock | 1.10× | 1.09× | -0.9% |
| already_held_shared_lock | 2.25× | 2.24× | -0.1% |
| shared_owner_churn | 57.52× | 58.09× | -3.2% |
| canonical_path_has_moved | 1.02× | 1.02× | -0.0% |
| database_already_held_shared_lock | 2.00× | 2.01× | +0.4% |
| database_shared_owner_churn | 2.21× | 2.09× | +1.7% |
| database_shared_lock_unlock | 1.08× | 1.08× | +0.3% |

### M3 pager and WAL (13 scenarios)

Before report (`benchmarks/results/m8-release-baseline-m3-pager.json`) · Final report (`benchmarks/results/m8-release-current-m3-pager.json`)

| Scenario / profile | Before vs native | Final vs native | Managed change |
| --- | ---: | ---: | ---: |
| hot_16_pages / native-default | 2.00× | 1.99× | -0.9% |
| cyclic_64_pages_cache_8 / native-default | 1.10× | 1.09× | -2.0% |
| hot_16_pages_copy_range / native-default | 1.01× | 1.02× | +1.1% |
| cyclic_64_pages_cache_8_copy_range / native-default | 1.08× | 1.06× | -1.3% |
| batch_16_pages / NORMAL / native-default | 0.95× | 0.94× | +0.7% |
| growing_wal_300_commits / NORMAL / native-default | 1.34× | 1.34× | +1.6% |
| growing_wal_3000_commits / NORMAL / native-default | 1.33× | 1.33× | +0.9% |
| batch_16_pages / FULL / native-default | 1.05× | 0.98× | -5.7% |
| growing_wal_300_commits / FULL / native-default | 1.11× | 1.10× | -6.0% |
| growing_wal_3000_commits / FULL / native-default | 0.59× | 3.13× | +30.9% |
| batch_16_pages / FULL / conservative-psow-0 | 0.96× | 0.96× | -5.2% |
| growing_wal_300_commits / FULL / conservative-psow-0 | 1.07× | 1.04× | -3.3% |
| growing_wal_3000_commits / FULL / conservative-psow-0 | 1.04× | 1.05× | -0.2% |

### M4 B-tree (6 scenarios)

Before report (`benchmarks/results/m8-release-baseline-m4-btree.json`) · Final report (`benchmarks/results/m8-release-current-m4-btree.json`)

| Scenario / profile | Before vs native | Final vs native | Managed change |
| --- | ---: | ---: | ---: |
| insert_3000_single_transaction / NORMAL | 1.17× | 0.95× | -10.1% |
| insert_3000_single_transaction / FULL | 0.96× | 1.05× | +14.0% |
| rowid_random_seek_copy_payload | 1.22× | 1.29× | +1.6% |
| cursor_scan_copy_payload | 1.71× | 1.73× | -1.9% |
| rowid_random_seek_owned_native_control | 0.96× | 0.98× | +3.1% |
| cursor_scan_owned_native_control | 0.66× | 0.65× | -3.8% |

### M4 original index-prefix seek (1 scenario)

Before report (`benchmarks/results/m8-release-baseline-m4-indexes.json`) · Final report (`benchmarks/results/m8-release-current-m4-indexes.json`)

| Scenario / profile | Before vs native | Final vs native | Managed change |
| --- | ---: | ---: | ---: |
| integer_index_random_prefix_seek_copy_record | 1.39× | 1.44× | +0.6% |

### M4 additional native-owned index control (1 scenario)

Before report (`benchmarks/results/m8-release-baseline-m4-indexes-owned.json`) · Final report (`benchmarks/results/m8-release-current-m4-indexes-owned.json`)

| Scenario / profile | Before vs native | Final vs native | Managed change |
| --- | ---: | ---: | ---: |
| integer_index_owned_native_control | 1.15× | 1.14× | -1.4% |

### M5 preparation and SQL/tail ownership (44 scenarios)

Before report (`benchmarks/results/m8-release-baseline-m5-prepare.json`) · Final report (`benchmarks/results/m8-release-current-m5-prepare.json`)

| Scenario / profile | Before vs native | Final vs native | Managed change |
| --- | ---: | ---: | ---: |
| aliased_expression / held_read / string | 1.01× | 1.09× | +3.7% |
| aliased_expression / held_read / preencoded_utf8 | 0.99× | 1.10× | +9.5% |
| aliased_expression / autocommit / string | 0.98× | 1.07× | +9.6% |
| aliased_expression / autocommit / preencoded_utf8 | 1.01× | 1.10× | +9.2% |
| unaliased_expression / held_read / string | 0.99× | 1.02× | +7.4% |
| unaliased_expression / held_read / preencoded_utf8 | 1.01× | 1.05× | +6.1% |
| unaliased_expression / autocommit / string | 1.00× | 1.04× | +5.7% |
| unaliased_expression / autocommit / preencoded_utf8 | 1.03× | 1.10× | +4.3% |
| table_point_query / held_read / string | 1.20× | 1.55× | +31.4% |
| table_point_query / held_read / preencoded_utf8 | 1.22× | 1.57× | +31.2% |
| table_point_query / autocommit / string | 1.21× | 1.57× | +32.5% |
| table_point_query / autocommit / preencoded_utf8 | 1.23× | 1.58× | +29.2% |
| wide_projection_16 / held_read / string | 1.03× | 1.38× | +35.4% |
| wide_projection_16 / held_read / preencoded_utf8 | 1.06× | 1.37× | +31.8% |
| wide_projection_16 / autocommit / string | 1.05× | 1.35× | +26.8% |
| wide_projection_16 / autocommit / preencoded_utf8 | 1.04× | 1.39× | +31.1% |
| named_projection_16 / held_read / string | 0.96× | 1.30× | +31.0% |
| named_projection_16 / held_read / preencoded_utf8 | 0.99× | 1.34× | +31.2% |
| named_projection_16 / autocommit / string | 0.93× | 1.31× | +35.1% |
| named_projection_16 / autocommit / preencoded_utf8 | 0.95× | 1.29× | +27.7% |
| named_projection_64 / held_read / string | 0.47× | 0.62× | +31.4% |
| named_projection_64 / held_read / preencoded_utf8 | 0.48× | 0.62× | +29.6% |
| named_projection_64 / autocommit / string | 0.48× | 0.62× | +28.3% |
| named_projection_64 / autocommit / preencoded_utf8 | 0.49× | 0.62× | +26.9% |
| table_query_24_indexes / held_read / string | 0.24× | 1.53× | +512.6% |
| table_query_24_indexes / held_read / preencoded_utf8 | 0.24× | 1.61× | +546.0% |
| table_query_24_indexes / autocommit / string | 0.24× | 1.48× | +539.7% |
| table_query_24_indexes / autocommit / preencoded_utf8 | 0.23× | 1.43× | +527.6% |
| first_statement_long_tail / held_read / string | 1.30× | 1.41× | +7.0% |
| first_statement_long_tail / held_read / preencoded_utf8 | 2.45× | 2.61× | +6.7% |
| first_statement_long_tail / autocommit / string | 1.35× | 1.42× | +5.8% |
| first_statement_long_tail / autocommit / preencoded_utf8 | 2.36× | 2.59× | +7.8% |
| first_statement_late_unicode_tail / held_read / string | 1.45× | 1.41× | -2.2% |
| first_statement_late_unicode_tail / held_read / preencoded_utf8 | 2.43× | 2.71× | +9.2% |
| first_statement_late_unicode_tail / autocommit / string | 1.29× | 1.38× | +2.2% |
| first_statement_late_unicode_tail / autocommit / preencoded_utf8 | 2.42× | 2.54× | -1.0% |
| first_statement_long_tail_read_sql / held_read / string | 1.26× | 1.40× | +3.3% |
| first_statement_long_tail_read_sql / held_read / preencoded_utf8 | 2.42× | 2.71× | +5.7% |
| first_statement_long_tail_read_sql / autocommit / string | 1.33× | 1.42× | +4.3% |
| first_statement_long_tail_read_sql / autocommit / preencoded_utf8 | 2.42× | 2.64× | +2.9% |
| first_statement_quoted_semicolon_tail / held_read / string | 1.62× | 1.66× | +0.7% |
| first_statement_quoted_semicolon_tail / held_read / preencoded_utf8 | 3.28× | 2.58× | -21.9% |
| first_statement_quoted_semicolon_tail / autocommit / string | 1.64× | 1.68× | +1.8% |
| first_statement_quoted_semicolon_tail / autocommit / preencoded_utf8 | 3.29× | 3.33× | +0.1% |

### M6 prepared execution (7 scenarios)

Before report (`benchmarks/results/m8-release-baseline-m6-execution.json`) · Final report (`benchmarks/results/m8-release-current-m6-execution.json`)

| Scenario / profile | Before vs native | Final vs native | Managed change |
| --- | ---: | ---: | ---: |
| prepared_expression_held_read | 1.00× | 0.98× | -7.9% |
| prepared_expression_autocommit | 1.01× | 1.11× | +9.9% |
| prepared_primary_key_lookup | 1.00× | 1.09× | +8.8% |
| prepared_narrow_scan_ordered | 1.02× | 1.04× | +4.9% |
| prepared_narrow_scan_unordered | 1.02× | 0.98× | +0.4% |
| prepared_wide_projection_scan_unordered | 0.60× | 0.58× | -5.4% |
| sparse_parameter_name_and_index | 0.38× | 0.39× | +4.5% |

### M7 DML (10 scenarios)

Before report (`benchmarks/results/m8-release-baseline-m7-dml.json`) · Final report (`benchmarks/results/m8-release-current-m7-dml.json`)

| Scenario / profile | Before vs native | Final vs native | Managed change |
| --- | ---: | ---: | ---: |
| strict_checked_generated_unique_insert / NORMAL | 1.06× | 1.19× | +8.1% |
| after_insert_trigger_audit / NORMAL | 0.99× | 1.04× | +1.8% |
| indexed_update_same_rowid / NORMAL | 0.92× | 1.04× | +12.3% |
| indexed_update_changed_rowid / NORMAL | 1.10× | 1.19× | +8.6% |
| foreign_key_parent_lookup_insert / NORMAL | 0.88× | 0.96× | +7.8% |
| indexed_update_interior_pages / NORMAL | 0.88× | 0.96× | +7.2% |
| indexed_update_moving_rowids / NORMAL | 1.12× | 1.16× | +2.9% |
| indexed_update_all_values_changed / NORMAL | 0.99× | 1.10× | +11.4% |
| indexed_update_interior_all_values_changed / NORMAL | 1.16× | 1.23× | +2.5% |
| update_with_unaffected_index / NORMAL | 1.11× | 1.20× | +8.6% |

### M7 maintenance (5 scenarios)

Before report (`benchmarks/results/m8-release-baseline-m7-maintenance.json`) · Final report (`benchmarks/results/m8-release-current-m7-maintenance.json`)

| Scenario / profile | Before vs native | Final vs native | Managed change |
| --- | ---: | ---: | ---: |
| blob_write_32_bytes_in_64k / NORMAL | 0.58× | 0.59× | -1.8% |
| add_nullable_column_128_rows / NORMAL | 1.00× | 1.01× | +2.4% |
| add_nullable_column_1000_rows / NORMAL | 0.79× | 0.80× | -2.4% |
| create_index_with_two_existing_indexes / NORMAL | 1.11× | 1.05× | -8.8% |
| create_index_shuffled_keys / NORMAL | 1.05× | 1.10× | +1.0% |

### M7 sustained DML (7 scenarios)

Before report (`benchmarks/results/m8-release-baseline-m7-dml-long.json`) · Final report (`benchmarks/results/m8-release-current-m7-dml-long.json`)

| Scenario / profile | Before vs native | Final vs native | Managed change |
| --- | ---: | ---: | ---: |
| indexed_update_same_rowid / NORMAL | 1.01× | 1.02× | +0.9% |
| indexed_update_changed_rowid / NORMAL | 1.10× | 1.11× | +1.6% |
| indexed_update_interior_pages / NORMAL | 1.00× | 1.02× | +1.2% |
| indexed_update_moving_rowids / NORMAL | 0.99× | 1.00× | +1.2% |
| indexed_update_all_values_changed / NORMAL | 1.02× | 1.01× | +0.3% |
| indexed_update_interior_all_values_changed / NORMAL | 1.04× | 1.05× | +0.8% |
| update_with_unaffected_index / NORMAL | 1.08× | 1.11× | +2.5% |

### End-to-end SQL controls (6 scenarios)

Before report (`benchmarks/results/m8-release-baseline-sql.json`) · Final report (`benchmarks/results/m8-release-current-sql.json`)

| Scenario / profile | Before vs native | Final vs native | Managed change |
| --- | ---: | ---: | ---: |
| prepare_finalize / NORMAL | 1.04× | 1.08× | +4.0% |
| prepared_primary_key_lookup / NORMAL | 0.95× | 1.05× | +3.4% |
| batched_insert / NORMAL | 1.07× | 1.10× | +7.8% |
| batched_insert / FULL | 1.09× | 1.07× | -6.6% |
| single_insert_commits / NORMAL | 1.23× | 1.29× | +3.2% |
| single_insert_commits / FULL | 1.12× | 1.13× | -1.4% |

### Separate M3 checkpoint diagnostics

These nine checkpoint timings follow foreground transactions and are not counted
among the 179 primary controls. They include synchronization and can vary sharply
with local I/O scheduling; inspect the samples rather than extrapolating throughput.

| Foreground scenario / mode / reference | Final checkpoint vs native | Native median ms | Managed median ms |
| --- | ---: | ---: | ---: |
| batch_16_pages / NORMAL / native-default | 1.02× | 0.6367 | 0.6524 |
| growing_wal_300_commits / NORMAL / native-default | 0.99× | 0.2586 | 0.2561 |
| growing_wal_3000_commits / NORMAL / native-default | 1.19× | 0.5947 | 0.7097 |
| batch_16_pages / FULL / native-default | 0.93× | 0.2066 | 0.1916 |
| growing_wal_300_commits / FULL / native-default | 0.62× | 0.2007 | 0.1239 |
| growing_wal_3000_commits / FULL / native-default | 0.13× | 3.7442 | 0.4770 |
| batch_16_pages / FULL / conservative-psow-0 | 0.91× | 0.2181 | 0.1986 |
| growing_wal_300_commits / FULL / conservative-psow-0 | 0.83× | 0.1425 | 0.1178 |
| growing_wal_3000_commits / FULL / conservative-psow-0 | 1.06× | 0.4314 | 0.4567 |

## Reproduction and provenance

Measured on Apple M4 Max / macOS 26.6.2 / .NET 10.0.12, Release, tiered compilation
disabled. Native builds use `-O3 -DNDEBUG` and the retained FTS4/FTS5/RTREE switches.
Final engine SHA-256: `608d19890ed1f248b7686a60bfc634a5bee4e7badea0854689daa6832738ad10`.
Pre-M8 control engine SHA-256: `131c5847e407bd37cfb35107a0ba690e591bf53127fe9681078fe029a306f4fb`.
Pinned source ID: `2026-10-09 15:46:58 be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3`.

The evidence manifest (`benchmarks/results/m8-performance-manifest.json`) gives
every report checksum and its engine, final test/build evidence and harness hashes.
The final control-run manifest (`benchmarks/results/m8-release-manifest.json`)
contains the exact serial commands and archive paths. Workspace source hashes in
older harnesses describe the checkout at measurement time; the loaded assembly
hash is authoritative for an archived engine.

Build native references and the Release solution with `bash tools/verify-local.sh build`.
The normal `benchmark`/`all` verification now includes the M8 query harness. For
focused runs after building:

```sh
DOTNET_TieredCompilation=0 dotnet test tests/PumaDB.Tests/PumaDB.Tests.csproj -c Release --no-build --no-restore
DOTNET_TieredCompilation=0 dotnet run --project benchmarks/PumaDB.SqlBench -c Release --no-build --no-restore -- --queries benchmarks/results/m8-queries.json
python3 tools/run-m8-controls.py --prefix m8-rerun
```

The controls script expects local runtime archives under `artifacts/performance/`:
`m8-final/<project>` and `m8-final-control/<project>`, each with the same harness,
runtime configuration/dependencies and its chosen `PumaDB.dll`. Artifacts are local
and ignored by git; reports and their hashes are retained. Recreate archives from
the recorded baseline/current sources when using a fresh checkout. Do not build,
test or run other benchmarks concurrently with measurements.
