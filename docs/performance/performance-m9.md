# M9 implementation and performance evidence

Updated 2026-10-16. Local macOS arm64 / Apple M4 Max / .NET 10 Release with
`DOTNET_TieredCompilation=0`. **All six M9 tasks are complete; 3,062 tests pass,
with no failures or skips. The solution builds with zero warnings/errors.**
The generated grammar (including Lemon verification), function catalog and runtime
catalog checks pass. Production native imports remain confined to OS/VFS services.
The [coverage and adaptation matrix](../milestones/milestones-m9.md) explains the implemented
surface. M10 API completion and M11 FTS4/FTS5/RTREE remain separate milestones.

The broad 1.2× objective is still open. Values below 1× mean managed code is faster.
Every slowdown below is **managed median / native median**; managed changes compare
managed elapsed times directly. Do not divide two slowdown ratios to infer a gain.

## Reproduction and provenance
Final engine SHA-256: `047713ef07496bf30472f2aea1f11c645c66432db01f37b1905b45d1ff245a90`.

M8 comparison engine SHA-256: `91187fd7c67ca2651d7140c3fdcb5fb0ba7d289bcba383991b7bf3470e3075f5`.

The m9-performance-manifest (`benchmarks/results/m9-performance-manifest.json`) records report hashes, build/test evidence
and archived binaries. m9-final-query-manifest (`benchmarks/results/m9-final-query-manifest.json`) and
m9-final-controls-manifest (`benchmarks/results/m9-final-controls-manifest.json`) record each invocation and engine/harness hash;
m9-final-regression-manifest (`benchmarks/results/m9-final-regression-manifest.json`) identifies the focused repeats.

All binaries were built and archived before timing. Native/managed pairs ran
serially, without overlapping builds, tests or other benchmark processes. The M9
harness checks typed multiset checksums and row counts before and during timing;
independent differential tests check ordered results. Preparation/finalization
and prepared step/consume/reset are measured separately, using three warmups and
seven recorded alternating pairs. Fixture creation, open, validation and plan
extraction are outside timing. The fixture has 2,048 primary rows, 64 secondary
rows, 4 KiB pages, 128 cache pages, mmap off, NORMAL durability and a held read
transaction. JSON text and JSONB columns contain the same native-created documents.
Native loops stay in C; managed allocation counts exclude native heap allocations.

Run `DOTNET_TieredCompilation=0 dotnet <archive>/PumaDB.SqlBench/PumaDB.SqlBench.dll
--builtins <report.json>` after building with `tools/native/build.py` and a Release
solution build. Use `tools/run-m8-controls.py` for the original M1–M7 controls and
`--queries` for M8. `tools/verify-local.sh` now includes runtime-catalog validation
and the built-ins benchmark. Regenerate this document with `python3 tools/render-m9.py`.

## Implementation checkpoints

| Checkpoint | Work and evidence |
| --- | --- |
| Start | M8 engine; missing M9 cases have null timings and explicit failure status. No fallback to native execution. |
| Stage 1 | Core/Unicode/printf and date algorithms compared with func.c, printf.c, util.c and date.c; 2,552 tests. Core/date execution initially 2.57–9.77×. |
| Stage 2 | JSON/JSONB/JSON5, aggregates/cursors and statement-local constant calls; 2,923 tests. Constant timediff drops from 9.77× to 2.25×; cursor allocation remains high. |
| Stage 3 | Complete runtime/PRAGMA surface, JSON mutation and aggregate-spill subtype fixes; 3,034 tests. All 30 v2 cases validate. |
| Stage 4 | Reused scalar argument registers, bound collations/virtual arguments, internal JSON callback bypass, unused-path avoidance and UTF-16 values; 3,037 tests. Core text/numeric/concat approach native execution time. |
| Stage 5 | Length limits, storage-setting behavior, nonminimal JSONB headers/subtypes, deferred RESTRICT, schema repair, inheritance and UTF-16 collations; 3,060 tests. Earlier-layer controls identify ranking and short-batch preparation flags. |
| Stage 6 | Integer sort-key comparison, internal PRAGMA cursor bypass, smaller cold preparation checks and schema aliases; 3,061 tests. Ranking remains ~13% slower than M8, proving integer comparison alone did not resolve the regression. |
| Stage 7 | Read computed window registers directly, bypassing scalar invocation/name normalization/cache checks. Ranking returns to 1.01× the previous managed build / 1.83× native in the targeted pair. Bound predicates also retain database encoding. |
| Final | UTF-16 IN comparisons and differential module/PRAGMA registration checks; 3,062 tests. Repeated M9/M8 benchmarks, all original 179 controls and focused follow-ups below. |

Stage 1/2 use the v1 query fixture. Unordered aggregates and a LIMIT without final
ORDER BY produced invalid checksums in those checkpoints; v2 adds deterministic
aggregate ordering and final window ordering. Those old invalid cases cannot be
used for numerical improvement claims. All timing/status records are preserved.

## All M9 scenarios

Execution changes compare with stage 3, the first complete v2 checkpoint. Allocation
is the median managed bytes per prepared execution, including returned row ownership.
These are whole SQL workloads, not isolated C function timings.

Most scalar scans visit all 2,048 rows. Pretty-printing visits 256 rows; grouped
aggregates consume 2,048 rows in 32 groups; the framed JSON window returns 64 rows.
`json_each` is a correlated traversal of the array in 64 **TEXT** documents, while
`json_tree` traverses 32 **JSONB** documents and requests paths/type/atom. The
`jsonb_each`/`jsonb_tree` cases traverse small constant **TEXT** inputs and return
binary containers. These four traversal cases deliberately cover different
contracts; their ratios are not a controlled text-versus-binary speed comparison.

| Scenario | Prepare | Prepare repeat | Execute | Execute repeat | Managed execute change vs stage 3 | KiB/execution |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| core_text | 3.91× | 4.05× | 1.01× | 1.00× | -69.2% | 192.0 |
| core_numeric | 4.02× | 3.96× | 1.07× | 1.02× | -72.1% | 0.0 |
| concat | 2.65× | 2.73× | 1.02× | 1.00× | -67.8% | 208.0 |
| unicode | 4.10× | 4.06× | 1.57× | 1.70× | -61.5% | 944.4 |
| format_integer | 3.11× | 3.04× | 2.20× | 2.31× | -48.1% | 1936.3 |
| format_real | 2.70× | 2.73× | 2.39× | 2.38× | -51.4% | 1860.7 |
| date_parse | 3.15× | 2.87× | 3.55× | 3.62× | -40.8% | 2923.0 |
| date_format | 2.53× | 2.50× | 1.60× | 1.61× | -38.8% | 2341.9 |
| date_diff | 2.96× | 2.91× | 1.22× | 1.20× | -45.8% | 0.9 |
| json_text_extract | 3.20× | 3.50× | 2.00× | 2.10× | -34.9% | 1176.5 |
| jsonb_extract | 3.51× | 3.32× | 1.99× | 2.02× | -48.4% | 992.0 |
| json_operators | 2.31× | 2.18× | 2.01× | 2.02× | -20.5% | 1496.5 |
| json_construct | 3.13× | 3.14× | 2.48× | 2.56× | -48.3% | 3296.0 |
| jsonb_construct | 3.17× | 3.19× | 3.15× | 3.16× | -32.2% | 3952.0 |
| json_validate | 4.00× | 3.94× | 1.65× | 1.69× | -40.7% | 1160.5 |
| json5 | 2.82× | 2.84× | 1.18× | 1.28× | -45.2% | 0.6 |
| json_mutate | 3.47× | 3.72× | 2.53× | 2.53× | -24.8% | 4165.4 |
| jsonb_mutate | 3.43× | 3.22× | 2.74× | 2.74× | -36.2% | 3465.9 |
| json_patch | 3.10× | 3.15× | 2.75× | 2.92× | -18.6% | 3474.2 |
| json_insert_array | 3.20× | 3.54× | 2.37× | 2.37× | -26.3% | 3892.1 |
| json_pretty | 5.79× | 5.85× | 2.44× | 2.48× | -15.1% | 224.5 |
| json_aggregate | 2.89× | 2.88× | 2.34× | 2.30× | -0.8% | 5636.2 |
| jsonb_aggregate | 2.89× | 2.90× | 2.38× | 2.39× | -0.9% | 5684.2 |
| json_window | 1.75× | 1.75× | 2.68× | 2.55× | +4.8% | 147.8 |
| json_each | 11.96× | 12.77× | 7.81× | 8.02× | -22.7% | 390.1 |
| json_tree | 10.98× | 10.79× | 6.18× | 6.07× | -14.0% | 439.6 |
| jsonb_each | 5.22× | 5.41× | 3.37× | 3.22× | -26.3% | 6.3 |
| jsonb_tree | 5.31× | 5.28× | 3.00× | 3.05× | -24.4% | 9.9 |
| pragma_tables | 3.28× | 3.27× | 3.04× | 3.13× | -9.5% | 12.6 |
| pragma_indexes | 4.29× | 4.30× | 1.46× | 1.51× | -17.3% | 9.4 |

Raw current runs: m9-final-builtins-primary (`benchmarks/results/m9-final-builtins-primary.json`), m9-final-builtins-repeat (`benchmarks/results/m9-final-builtins-repeat.json`).


SQLite's VDBE passes reusable argument-register pointers to scalar functions.
The initial port repeatedly evaluated argument expressions and created arrays;
strict scalar register programs now reuse those arguments and bind collation once.
SQLite's OP_Once similarly motivates owned constant-function slots cleared on reset.
These changes explain the large core/date/JSON improvements, rather than changes
to the native denominator or result contracts.

Native JSON cursors walk offsets and request only needed columns. Managed internal
cursors now avoid application callback guards, repeated virtual argument binding,
and unused path strings. Actual application modules retain their callback guards.
PRAGMA modules use the same internal path. JSON table traversal still allocates
owned generic SQL rows and recursive iterator state, and text input must be parsed.

## Earlier query regression controls

Both comparisons use the same native query helper and the archived pre-M9 engine.
An increase above 10% in one pair is retained below, even if it does not repeat.

| M8 scenario | Execute | Repeat | Prepare | Prepare repeat | Managed execute change / repeat | Managed prepare change / repeat |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| scan | 0.70× | 0.72× | 1.66× | 1.66× | -5.1% / +0.7% | -1.7% / -1.3% |
| aggregate | 4.60× | 4.56× | 3.13× | 3.05× | +1.1% / +0.8% | -2.9% / +1.0% |
| sort_top100 | 2.55× | 2.51× | 2.26× | 2.13× | -2.9% / -5.8% | +4.9% / -10.9% |
| join | 2.76× | 2.85× | 11.82× | 11.81× | +0.8% / +0.9% | -1.4% / +1.2% |
| left_join | 4.41× | 4.44× | 5.52× | 5.63× | -1.7% / +0.2% | +0.6% / +3.0% |
| full_join | 1.56× | 1.59× | 4.35× | 4.47× | -0.5% / -1.7% | -1.2% / +2.8% |
| distinct_collation | 1.00× | 0.99× | 2.07× | 2.20× | -2.6% / +0.4% | -1.1% / +2.6% |
| covering_range | 2.18× | 2.04× | 3.55× | 3.69× | +12.6% / -0.3% | -3.6% / +0.3% |
| expression_index | 2.11× | 2.15× | 3.75× | 3.82× | +0.2% / +0.4% | -3.1% / +6.5% |
| partial_index | 2.46× | 2.56× | 3.90× | 4.04× | -3.3% / -3.9% | -1.1% / -0.4% |
| or_in | 3.95× | 3.39× | 3.63× | 3.71× | +15.6% / +1.2% | -1.2% / +0.4% |
| correlated_subquery | 4.82× | 4.74× | 4.14× | 4.14× | +1.0% / -0.7% | -0.5% / +0.0% |
| derived_table | 5.24× | 5.12× | 3.53× | 3.58× | -0.7% / +2.0% | +1.0% / +8.7% |
| union_all | 3.49× | 2.90× | 4.37× | 4.35× | +19.3% / +1.4% | -2.0% / -2.2% |
| intersect | 0.52× | 0.54× | 2.81× | 2.82× | +0.4% / +0.5% | -1.3% / +0.8% |
| cte_materialized | 4.15× | 4.16× | 4.01× | 4.14× | -2.7% / +3.3% | -2.6% / +4.2% |
| recursive_cte | 1.49× | 1.62× | 3.50× | 3.40× | +4.0% / +5.3% | +0.6% / -2.2% |
| window_rank | 1.85× | 1.88× | 1.49× | 1.48× | -1.2% / +5.4% | +1.8% / +1.2% |
| window_frame | 1.28× | 1.30× | 1.74× | 1.74× | -6.2% / -4.6% | -0.2% / +0.9% |

The first final pair flags covering-range, OR/IN and UNION ALL execution; none
exceeds +10% in the reversed-order repeat. Window ranking is −1.2% / +5.4%
against M8 after fixing the genuine dispatch regression. Its earlier +13% samples
remain in the stage 5/6 reports. A direct integer-key trial alone did not fix it;
avoiding scalar dispatch for computed window results did. Do not interpret the
isolated timing variation as a guaranteed improvement or claim zero variation.

## Preparation and numeric follow-ups

The original short controls remain unchanged. Their 250-operation owned UTF-8 tail
batches allocate about 5.36–5.39 MB. Seven medians can switch between batches with
and without a Gen0 collection. Stage 5 quoted-tail samples, for example, show about
0.26 ms without a collection and 0.36 ms with one, at identical bytes/operation.
The final short sweep also flags aliased/unaliased expression preparation.

The additional diagnostic uses the **identical final harness binary** for both
engines, selecting six affected scenarios and scaling each operation count by 32.
The production code, SQL/tail ownership and original reports are unchanged. This
amortizes collection boundaries rather than suppressing GC or dropping allocations.
The earlier tail-only diagnostics used separately compiled harnesses with the same
PrepareBench source; the common-harness reports below are the controlling check.

| Scenario/profile | Native slowdown | Repeat | Managed change | Repeat change |
| --- | ---: | ---: | ---: | ---: |
| aliased_expression / held_read / string | 1.16× | 1.13× | +1.5% | +0.9% |
| aliased_expression / held_read / preencoded_utf8 | 1.16× | 1.15× | +1.4% | +0.8% |
| aliased_expression / autocommit / string | 1.18× | 1.13× | +1.9% | -0.5% |
| aliased_expression / autocommit / preencoded_utf8 | 1.22× | 1.17× | +2.7% | +0.9% |
| unaliased_expression / held_read / string | 1.09× | 1.09× | +2.6% | +2.1% |
| unaliased_expression / held_read / preencoded_utf8 | 1.13× | 1.10× | +2.7% | +3.1% |
| unaliased_expression / autocommit / string | 1.11× | 1.10× | +3.3% | +3.4% |
| unaliased_expression / autocommit / preencoded_utf8 | 1.14× | 1.12× | +3.8% | +3.2% |
| table_query_24_indexes / held_read / string | 1.36× | 1.34× | +1.8% | +1.0% |
| table_query_24_indexes / held_read / preencoded_utf8 | 1.39× | 1.37× | +2.7% | -0.5% |
| table_query_24_indexes / autocommit / string | 1.42× | 1.37× | +1.0% | -0.9% |
| table_query_24_indexes / autocommit / preencoded_utf8 | 1.37× | 1.40× | +0.8% | +0.3% |
| first_statement_long_tail / held_read / string | 1.46× | 1.44× | +0.0% | +0.8% |
| first_statement_long_tail / held_read / preencoded_utf8 | 2.40× | 2.33× | -0.7% | +0.2% |
| first_statement_long_tail / autocommit / string | 1.49× | 1.40× | -0.9% | -0.4% |
| first_statement_long_tail / autocommit / preencoded_utf8 | 2.36× | 2.34× | -0.1% | +0.6% |
| first_statement_long_tail_read_sql / held_read / string | 1.49× | 1.46× | -0.7% | -0.3% |
| first_statement_long_tail_read_sql / held_read / preencoded_utf8 | 2.43× | 2.38× | +2.9% | +1.4% |
| first_statement_long_tail_read_sql / autocommit / string | 1.49× | 1.43× | +0.5% | -1.1% |
| first_statement_long_tail_read_sql / autocommit / preencoded_utf8 | 2.43× | 2.32× | +2.1% | -0.8% |
| first_statement_quoted_semicolon_tail / held_read / string | 1.83× | 1.70× | +1.8% | -0.4% |
| first_statement_quoted_semicolon_tail / held_read / preencoded_utf8 | 2.94× | 2.96× | -0.5% | +0.7% |
| first_statement_quoted_semicolon_tail / autocommit / string | 1.80× | 1.72× | +6.8% | -0.6% |
| first_statement_quoted_semicolon_tail / autocommit / preencoded_utf8 | 3.04× | 2.92× | +2.6% | -1.7% |

Across these longer preparation controls, changes range from −0.9% to +6.8% in
the first pair and −1.7% to +3.4% in the repeat. No +10% flag persists.

Decimal affinity's original +14.5% UTF-8 / +19.7% UTF-16LE flags do not persist:
the isolated repeats are −6.8% / −9.9% and −7.2% / +4.4%, respectively. Exponent
conversion flags +11.1% in one focused pair and +0.2% in the other. Numeric parsing
code was not changed. Raw repeats are recorded in the regression manifest.

## Complete M1–M7 control matrix

Original fixtures, ownership contracts and operation counts are retained. Native-owned
diagnostics remain separate from original borrowed-native comparisons. The change
column compares managed medians with the archived M8 engine. One-pair flags are
shown without filtering; the follow-ups above distinguish the reproducible effects.
Durable I/O samples remain sensitive to OS/filesystem variance.

| Control report / scenario | Baseline slowdown | Current slowdown | Managed time change |
| --- | ---: | ---: | ---: |
| m1-codecs-checksums (`benchmarks/results/m9-final-controls-current-m1-codecs-checksums.json`) / wal_checksum_8_little_endian | 1.35× | 1.34× | -0.3% |
| m1-codecs-checksums (`benchmarks/results/m9-final-controls-current-m1-codecs-checksums.json`) / wal_checksum_8_big_endian | 1.35× | 1.34× | +0.1% |
| m1-codecs-checksums (`benchmarks/results/m9-final-controls-current-m1-codecs-checksums.json`) / wal_checksum_24_little_endian | 1.10× | 1.11× | +1.2% |
| m1-codecs-checksums (`benchmarks/results/m9-final-controls-current-m1-codecs-checksums.json`) / wal_checksum_24_big_endian | 1.12× | 1.10× | -0.6% |
| m1-codecs-checksums (`benchmarks/results/m9-final-controls-current-m1-codecs-checksums.json`) / wal_checksum_40_little_endian | 0.99× | 1.01× | +1.6% |
| m1-codecs-checksums (`benchmarks/results/m9-final-controls-current-m1-codecs-checksums.json`) / wal_checksum_40_big_endian | 0.99× | 1.00× | +0.5% |
| m1-codecs-checksums (`benchmarks/results/m9-final-controls-current-m1-codecs-checksums.json`) / wal_checksum_512_little_endian | 1.04× | 1.03× | +0.7% |
| m1-codecs-checksums (`benchmarks/results/m9-final-controls-current-m1-codecs-checksums.json`) / wal_checksum_512_big_endian | 0.77× | 0.76× | +0.8% |
| m1-codecs-checksums (`benchmarks/results/m9-final-controls-current-m1-codecs-checksums.json`) / wal_checksum_4096_little_endian | 1.01× | 1.01× | +0.3% |
| m1-codecs-checksums (`benchmarks/results/m9-final-controls-current-m1-codecs-checksums.json`) / wal_checksum_4096_big_endian | 0.74× | 0.74× | +0.3% |
| m1-codecs-checksums (`benchmarks/results/m9-final-controls-current-m1-codecs-checksums.json`) / wal_checksum_65536_little_endian | 1.01× | 1.01× | +0.6% |
| m1-codecs-checksums (`benchmarks/results/m9-final-controls-current-m1-codecs-checksums.json`) / wal_checksum_65536_big_endian | 0.74× | 0.74× | +0.5% |
| m1-codecs-comparisons (`benchmarks/results/m9-final-controls-current-m1-codecs-comparisons.json`) / mixed_storage_class_compare | 1.34× | 1.20× | -2.9% |
| m1-codecs-records (`benchmarks/results/m9-final-controls-current-m1-codecs-records.json`) / record_numeric_row_encode_owned | 0.59× | 0.58× | +4.2% |
| m1-codecs-records (`benchmarks/results/m9-final-controls-current-m1-codecs-records.json`) / record_numeric_row_decode_owned | 0.66× | 0.73× | +1.2% |
| m1-codecs-records (`benchmarks/results/m9-final-controls-current-m1-codecs-records.json`) / record_text_blob_row_encode_owned | 0.54× | 0.54× | +0.1% |
| m1-codecs-records (`benchmarks/results/m9-final-controls-current-m1-codecs-records.json`) / record_text_blob_row_decode_owned | 0.50× | 0.50× | +1.8% |
| m1-codecs-records (`benchmarks/results/m9-final-controls-current-m1-codecs-records.json`) / record_wide_header_encode_owned | 0.81× | 0.82× | +3.5% |
| m1-codecs-records (`benchmarks/results/m9-final-controls-current-m1-codecs-records.json`) / record_wide_header_decode_owned | 0.93× | 0.95× | -0.1% |
| m1-codecs-records (`benchmarks/results/m9-final-controls-current-m1-codecs-records.json`) / record_wide_numeric_encode_owned | 2.05× | 2.06× | -6.5% |
| m1-codecs-records (`benchmarks/results/m9-final-controls-current-m1-codecs-records.json`) / record_wide_numeric_decode_owned | 1.01× | 0.99× | -1.2% |
| m1-codecs-records (`benchmarks/results/m9-final-controls-current-m1-codecs-records.json`) / record_wide_alternating_nulls_encode_owned | 2.08× | 2.19× | +3.3% |
| m1-codecs-records (`benchmarks/results/m9-final-controls-current-m1-codecs-records.json`) / record_wide_alternating_nulls_decode_owned | 0.83× | 0.83× | +0.9% |
| m1-codecs-records (`benchmarks/results/m9-final-controls-current-m1-codecs-records.json`) / record_wide_mixed_numeric_encode_owned | 1.83× | 1.75× | -1.4% |
| m1-codecs-records (`benchmarks/results/m9-final-controls-current-m1-codecs-records.json`) / record_wide_mixed_numeric_decode_owned | 1.03× | 1.03× | +1.0% |
| m1-codecs-records (`benchmarks/results/m9-final-controls-current-m1-codecs-records.json`) / record_wide_all_nulls_encode_owned | 0.74× | 0.80× | -0.7% |
| m1-codecs-records (`benchmarks/results/m9-final-controls-current-m1-codecs-records.json`) / record_wide_all_nulls_decode_owned | 0.71× | 0.68× | +1.4% |
| m1-codecs-records (`benchmarks/results/m9-final-controls-current-m1-codecs-records.json`) / record_wide_constants_encode_owned | 1.77× | 1.84× | +0.3% |
| m1-codecs-records (`benchmarks/results/m9-final-controls-current-m1-codecs-records.json`) / record_wide_constants_decode_owned | 0.85× | 0.85× | +0.5% |
| m1-codecs-representative (`benchmarks/results/m9-final-controls-current-m1-codecs-representative.json`) / original_6_7_byte_encode | 0.50× | 0.45× | -0.2% |
| m1-codecs-representative (`benchmarks/results/m9-final-controls-current-m1-codecs-representative.json`) / original_6_7_byte_decode | 1.42× | 1.46× | +4.1% |
| m1-codecs-representative (`benchmarks/results/m9-final-controls-current-m1-codecs-representative.json`) / original_6_7_byte_encode_decode | 0.51× | 0.51× | -0.7% |
| m1-codecs-representative (`benchmarks/results/m9-final-controls-current-m1-codecs-representative.json`) / mixed_1_9_byte_encode | 0.73× | 0.74× | -0.8% |
| m1-codecs-representative (`benchmarks/results/m9-final-controls-current-m1-codecs-representative.json`) / mixed_1_9_byte_decode | 1.48× | 1.50× | +0.4% |
| m1-codecs-representative (`benchmarks/results/m9-final-controls-current-m1-codecs-representative.json`) / mixed_1_9_byte_encode_decode | 0.58× | 0.57× | +0.4% |
| m1-codecs-representative (`benchmarks/results/m9-final-controls-current-m1-codecs-representative.json`) / packed_record_header_encode | 1.53× | 1.52× | +7.7% |
| m1-codecs-representative (`benchmarks/results/m9-final-controls-current-m1-codecs-representative.json`) / packed_record_header_decode | 2.49× | 2.55× | -10.9% |
| m1-codecs-representative (`benchmarks/results/m9-final-controls-current-m1-codecs-representative.json`) / packed_record_header_encode_decode | 1.62× | 1.71× | +6.6% |
| m1-codecs-representative (`benchmarks/results/m9-final-controls-current-m1-codecs-representative.json`) / exact_span_page_edge_encode | 0.70× | 0.70× | -1.1% |
| m1-codecs-representative (`benchmarks/results/m9-final-controls-current-m1-codecs-representative.json`) / exact_span_page_edge_decode | 1.87× | 1.96× | +5.0% |
| m1-codecs-representative (`benchmarks/results/m9-final-controls-current-m1-codecs-representative.json`) / exact_span_page_edge_encode_decode | 0.55× | 0.58× | -1.2% |
| m1-codecs-values (`benchmarks/results/m9-final-controls-current-m1-codecs-values.json`) / decimal_affinity_utf8 | 0.92× | 1.09× | +14.5% |
| m1-codecs-values (`benchmarks/results/m9-final-controls-current-m1-codecs-values.json`) / decimal_affinity_utf16le | 1.01× | 1.09× | +19.7% |
| m1-codecs-values (`benchmarks/results/m9-final-controls-current-m1-codecs-values.json`) / integer_affinity_utf8 | 0.79× | 0.69× | -8.4% |
| m1-codecs-values (`benchmarks/results/m9-final-controls-current-m1-codecs-values.json`) / integer_affinity_utf16le | 1.15× | 1.15× | +0.7% |
| m1-codecs-values (`benchmarks/results/m9-final-controls-current-m1-codecs-values.json`) / text_utf8_to_utf16le | 1.05× | 1.06× | -2.5% |
| m1-codecs-values (`benchmarks/results/m9-final-controls-current-m1-codecs-values.json`) / text_utf16le_to_utf8 | 0.96× | 0.98× | +0.8% |
| m1-codecs-values (`benchmarks/results/m9-final-controls-current-m1-codecs-values.json`) / text_utf16le_ascii_to_utf8 | 0.63× | 0.64× | +0.0% |
| m1-codecs-values (`benchmarks/results/m9-final-controls-current-m1-codecs-values.json`) / text_utf16le_short_to_utf8 | 1.40× | 1.48× | +3.7% |
| m1-codecs-values (`benchmarks/results/m9-final-controls-current-m1-codecs-values.json`) / text_utf16le_dense_to_utf8 | 1.08× | 1.14× | +2.8% |
| m1-codecs-values (`benchmarks/results/m9-final-controls-current-m1-codecs-values.json`) / text_utf16be_to_utf8 | 1.28× | 1.22× | -2.8% |
| m1-codecs-values (`benchmarks/results/m9-final-controls-current-m1-codecs-values.json`) / text_utf16be_short_to_utf8 | 1.54× | 1.52× | +0.4% |
| m1-codecs-values (`benchmarks/results/m9-final-controls-current-m1-codecs-values.json`) / text_utf16be_ascii_to_utf8 | 0.84× | 0.81× | -1.6% |
| m1-codecs-values (`benchmarks/results/m9-final-controls-current-m1-codecs-values.json`) / text_utf16be_dense_to_utf8 | 1.32× | 1.33× | +2.1% |
| m1-codecs-values (`benchmarks/results/m9-final-controls-current-m1-codecs-values.json`) / text_utf16be_long_to_utf8 | 1.04× | 1.04× | -0.5% |
| m1-codecs-values (`benchmarks/results/m9-final-controls-current-m1-codecs-values.json`) / declared_affinity | 0.46× | 0.47× | +1.0% |
| m1-codecs-values (`benchmarks/results/m9-final-controls-current-m1-codecs-values.json`) / declared_affinity_integer | 0.80× | 0.70× | -12.5% |
| m1-codecs-values (`benchmarks/results/m9-final-controls-current-m1-codecs-values.json`) / declared_affinity_text | 1.01× | 0.92× | -8.4% |
| m1-codecs-values (`benchmarks/results/m9-final-controls-current-m1-codecs-values.json`) / declared_affinity_varchar | 0.70× | 0.72× | +5.2% |
| m1-codecs-values (`benchmarks/results/m9-final-controls-current-m1-codecs-values.json`) / declared_affinity_blob | 0.85× | 0.88× | -5.3% |
| m1-codecs-values (`benchmarks/results/m9-final-controls-current-m1-codecs-values.json`) / declared_affinity_real | 0.79× | 0.86× | +9.4% |
| m1-codecs-values (`benchmarks/results/m9-final-controls-current-m1-codecs-values.json`) / declared_affinity_numeric | 0.95× | 0.98× | -1.7% |
| m1-codecs-values (`benchmarks/results/m9-final-controls-current-m1-codecs-values.json`) / declared_affinity_late_int | 0.48× | 0.45× | -2.6% |
| m1-codecs-values (`benchmarks/results/m9-final-controls-current-m1-codecs-values.json`) / decimal_signed_utf8 | 1.14× | 1.15× | +2.3% |
| m1-codecs-values (`benchmarks/results/m9-final-controls-current-m1-codecs-values.json`) / decimal_whitespace_utf8 | 1.23× | 1.21× | +2.0% |
| m1-codecs-values (`benchmarks/results/m9-final-controls-current-m1-codecs-values.json`) / decimal_exponent_utf8 | 1.15× | 1.17× | +2.6% |
| m1-codecs-values (`benchmarks/results/m9-final-controls-current-m1-codecs-values.json`) / integer_boundary_utf8 | 0.96× | 0.97× | +1.1% |
| m1-codecs-values (`benchmarks/results/m9-final-controls-current-m1-codecs-values.json`) / decimal_long_utf8 | 0.71× | 0.70× | +0.2% |
| m1-codecs (`benchmarks/results/m9-final-controls-current-m1-codecs.json`) / varint_encode_decode | 0.48× | 0.53× | -0.6% |
| m2-vfs (`benchmarks/results/m9-final-controls-current-m2-vfs.json`) / warm_pread_4096 | 1.03× | 1.02× | +0.2% |
| m2-vfs (`benchmarks/results/m9-final-controls-current-m2-vfs.json`) / warm_pwrite_4096 | 1.06× | 1.01× | -5.0% |
| m2-vfs (`benchmarks/results/m9-final-controls-current-m2-vfs.json`) / file_length | 1.06× | 1.09× | -0.5% |
| m2-vfs (`benchmarks/results/m9-final-controls-current-m2-vfs.json`) / shared_lock_unlock | 1.09× | 1.10× | +0.3% |
| m2-vfs (`benchmarks/results/m9-final-controls-current-m2-vfs.json`) / already_held_shared_lock | 2.25× | 2.25× | +0.1% |
| m2-vfs (`benchmarks/results/m9-final-controls-current-m2-vfs.json`) / shared_owner_churn | 58.45× | 55.34× | -3.4% |
| m2-vfs (`benchmarks/results/m9-final-controls-current-m2-vfs.json`) / canonical_path_has_moved | 1.01× | 1.01× | -1.9% |
| m2-vfs (`benchmarks/results/m9-final-controls-current-m2-vfs.json`) / database_already_held_shared_lock | 2.00× | 2.00× | +0.3% |
| m2-vfs (`benchmarks/results/m9-final-controls-current-m2-vfs.json`) / database_shared_owner_churn | 2.28× | 2.20× | +1.1% |
| m2-vfs (`benchmarks/results/m9-final-controls-current-m2-vfs.json`) / database_shared_lock_unlock | 1.09× | 1.09× | -1.5% |
| m3-pager (`benchmarks/results/m9-final-controls-current-m3-pager.json`) / hot_16_pages / native-default | 2.01× | 2.02× | -0.2% |
| m3-pager (`benchmarks/results/m9-final-controls-current-m3-pager.json`) / cyclic_64_pages_cache_8 / native-default | 1.06× | 1.08× | +0.8% |
| m3-pager (`benchmarks/results/m9-final-controls-current-m3-pager.json`) / hot_16_pages_copy_range / native-default | 1.00× | 0.87× | +0.9% |
| m3-pager (`benchmarks/results/m9-final-controls-current-m3-pager.json`) / cyclic_64_pages_cache_8_copy_range / native-default | 1.06× | 1.06× | -0.3% |
| m3-pager (`benchmarks/results/m9-final-controls-current-m3-pager.json`) / batch_16_pages / NORMAL / native-default | 0.94× | 0.93× | +1.0% |
| m3-pager (`benchmarks/results/m9-final-controls-current-m3-pager.json`) / growing_wal_300_commits / NORMAL / native-default | 1.35× | 1.29× | -1.1% |
| m3-pager (`benchmarks/results/m9-final-controls-current-m3-pager.json`) / growing_wal_3000_commits / NORMAL / native-default | 1.31× | 1.34× | +2.1% |
| m3-pager (`benchmarks/results/m9-final-controls-current-m3-pager.json`) / batch_16_pages / FULL / native-default | 0.96× | 0.98× | +4.0% |
| m3-pager (`benchmarks/results/m9-final-controls-current-m3-pager.json`) / growing_wal_300_commits / FULL / native-default | 1.19× | 1.17× | +0.4% |
| m3-pager (`benchmarks/results/m9-final-controls-current-m3-pager.json`) / growing_wal_3000_commits / FULL / native-default | 0.69× | 0.67× | -7.7% |
| m3-pager (`benchmarks/results/m9-final-controls-current-m3-pager.json`) / batch_16_pages / FULL / conservative-psow-0 | 0.93× | 1.00× | +7.6% |
| m3-pager (`benchmarks/results/m9-final-controls-current-m3-pager.json`) / growing_wal_300_commits / FULL / conservative-psow-0 | 1.06× | 1.06× | +4.5% |
| m3-pager (`benchmarks/results/m9-final-controls-current-m3-pager.json`) / growing_wal_3000_commits / FULL / conservative-psow-0 | 1.07× | 1.04× | -2.0% |
| m4-btree (`benchmarks/results/m9-final-controls-current-m4-btree.json`) / insert_3000_single_transaction / NORMAL | 1.02× | 1.00× | +0.6% |
| m4-btree (`benchmarks/results/m9-final-controls-current-m4-btree.json`) / insert_3000_single_transaction / FULL | 0.94× | 0.98× | -0.1% |
| m4-btree (`benchmarks/results/m9-final-controls-current-m4-btree.json`) / rowid_random_seek_copy_payload | 1.27× | 1.25× | +0.4% |
| m4-btree (`benchmarks/results/m9-final-controls-current-m4-btree.json`) / cursor_scan_copy_payload | 1.71× | 1.65× | +1.1% |
| m4-btree (`benchmarks/results/m9-final-controls-current-m4-btree.json`) / rowid_random_seek_owned_native_control | 0.99× | 0.99× | -3.2% |
| m4-btree (`benchmarks/results/m9-final-controls-current-m4-btree.json`) / cursor_scan_owned_native_control | 0.67× | 0.65× | -8.7% |
| m4-indexes-owned (`benchmarks/results/m9-final-controls-current-m4-indexes-owned.json`) / integer_index_owned_native_control | 1.14× | 1.14× | -1.8% |
| m4-indexes (`benchmarks/results/m9-final-controls-current-m4-indexes.json`) / integer_index_random_prefix_seek_copy_record | 1.36× | 1.38× | +1.1% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / aliased_expression / held_read / string | 1.07× | 1.23× | +13.8% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / aliased_expression / held_read / preencoded_utf8 | 1.11× | 1.13× | +2.9% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / aliased_expression / autocommit / string | 1.07× | 1.21× | +26.2% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / aliased_expression / autocommit / preencoded_utf8 | 1.10× | 1.18× | +11.0% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / unaliased_expression / held_read / string | 1.01× | 1.14× | +9.1% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / unaliased_expression / held_read / preencoded_utf8 | 1.07× | 1.04× | +0.4% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / unaliased_expression / autocommit / string | 1.02× | 1.16× | +13.7% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / unaliased_expression / autocommit / preencoded_utf8 | 1.09× | 1.09× | +0.9% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / table_point_query / held_read / string | 1.58× | 1.57× | +0.9% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / table_point_query / held_read / preencoded_utf8 | 1.62× | 1.60× | -0.2% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / table_point_query / autocommit / string | 1.60× | 1.59× | -1.6% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / table_point_query / autocommit / preencoded_utf8 | 1.61× | 1.63× | +1.4% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / wide_projection_16 / held_read / string | 1.39× | 1.39× | +2.3% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / wide_projection_16 / held_read / preencoded_utf8 | 1.39× | 1.43× | +1.8% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / wide_projection_16 / autocommit / string | 1.43× | 1.40× | -0.3% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / wide_projection_16 / autocommit / preencoded_utf8 | 1.41× | 1.34× | -1.9% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / named_projection_16 / held_read / string | 1.27× | 1.33× | +3.0% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / named_projection_16 / held_read / preencoded_utf8 | 1.32× | 1.32× | +1.0% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / named_projection_16 / autocommit / string | 1.27× | 1.26× | +1.0% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / named_projection_16 / autocommit / preencoded_utf8 | 1.32× | 1.32× | +0.2% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / named_projection_64 / held_read / string | 0.61× | 0.63× | +3.0% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / named_projection_64 / held_read / preencoded_utf8 | 0.61× | 0.62× | +2.1% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / named_projection_64 / autocommit / string | 0.61× | 0.63× | +1.3% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / named_projection_64 / autocommit / preencoded_utf8 | 0.61× | 0.62× | +0.1% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / table_query_24_indexes / held_read / string | 1.33× | 1.50× | +12.6% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / table_query_24_indexes / held_read / preencoded_utf8 | 1.37× | 1.54× | +11.1% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / table_query_24_indexes / autocommit / string | 1.39× | 1.50× | +10.2% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / table_query_24_indexes / autocommit / preencoded_utf8 | 1.37× | 1.42× | +4.5% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / first_statement_long_tail / held_read / string | 1.39× | 1.42× | +0.8% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / first_statement_long_tail / held_read / preencoded_utf8 | 2.69× | 2.69× | +0.9% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / first_statement_long_tail / autocommit / string | 1.40× | 1.41× | -0.0% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / first_statement_long_tail / autocommit / preencoded_utf8 | 2.58× | 2.60× | +1.5% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / first_statement_late_unicode_tail / held_read / string | 1.42× | 1.42× | +2.7% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / first_statement_late_unicode_tail / held_read / preencoded_utf8 | 2.74× | 2.82× | +4.1% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / first_statement_late_unicode_tail / autocommit / string | 1.42× | 1.46× | +3.3% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / first_statement_late_unicode_tail / autocommit / preencoded_utf8 | 2.69× | 2.81× | +5.7% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / first_statement_long_tail_read_sql / held_read / string | 1.40× | 1.42× | +3.2% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / first_statement_long_tail_read_sql / held_read / preencoded_utf8 | 2.68× | 2.87× | +6.2% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / first_statement_long_tail_read_sql / autocommit / string | 1.41× | 1.44× | +0.2% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / first_statement_long_tail_read_sql / autocommit / preencoded_utf8 | 2.68× | 2.73× | +1.0% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / first_statement_quoted_semicolon_tail / held_read / string | 1.80× | 1.67× | -8.8% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / first_statement_quoted_semicolon_tail / held_read / preencoded_utf8 | 3.47× | 2.77× | -21.4% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / first_statement_quoted_semicolon_tail / autocommit / string | 1.70× | 1.68× | -2.9% |
| m5-prepare (`benchmarks/results/m9-final-controls-current-m5-prepare.json`) / first_statement_quoted_semicolon_tail / autocommit / preencoded_utf8 | 3.47× | 3.41× | -2.4% |
| m6-execution (`benchmarks/results/m9-final-controls-current-m6-execution.json`) / prepared_expression_held_read | 0.99× | 1.03× | +0.8% |
| m6-execution (`benchmarks/results/m9-final-controls-current-m6-execution.json`) / prepared_expression_autocommit | 1.04× | 1.02× | +1.7% |
| m6-execution (`benchmarks/results/m9-final-controls-current-m6-execution.json`) / prepared_primary_key_lookup | 1.06× | 1.08× | -1.6% |
| m6-execution (`benchmarks/results/m9-final-controls-current-m6-execution.json`) / prepared_narrow_scan_ordered | 1.03× | 1.03× | -2.2% |
| m6-execution (`benchmarks/results/m9-final-controls-current-m6-execution.json`) / prepared_narrow_scan_unordered | 1.00× | 0.99× | +0.2% |
| m6-execution (`benchmarks/results/m9-final-controls-current-m6-execution.json`) / prepared_wide_projection_scan_unordered | 0.63× | 0.62× | +1.4% |
| m6-execution (`benchmarks/results/m9-final-controls-current-m6-execution.json`) / sparse_parameter_name_and_index | 0.31× | 0.33× | +0.0% |
| m7-dml-long (`benchmarks/results/m9-final-controls-current-m7-dml-long.json`) / indexed_update_same_rowid / NORMAL | 1.00× | 1.00× | +2.5% |
| m7-dml-long (`benchmarks/results/m9-final-controls-current-m7-dml-long.json`) / indexed_update_changed_rowid / NORMAL | 1.12× | 1.14× | +1.8% |
| m7-dml-long (`benchmarks/results/m9-final-controls-current-m7-dml-long.json`) / indexed_update_interior_pages / NORMAL | 1.00× | 1.01× | +1.0% |
| m7-dml-long (`benchmarks/results/m9-final-controls-current-m7-dml-long.json`) / indexed_update_moving_rowids / NORMAL | 0.99× | 1.01× | +0.8% |
| m7-dml-long (`benchmarks/results/m9-final-controls-current-m7-dml-long.json`) / indexed_update_all_values_changed / NORMAL | 1.03× | 1.00× | +1.1% |
| m7-dml-long (`benchmarks/results/m9-final-controls-current-m7-dml-long.json`) / indexed_update_interior_all_values_changed / NORMAL | 1.05× | 1.04× | +0.4% |
| m7-dml-long (`benchmarks/results/m9-final-controls-current-m7-dml-long.json`) / update_with_unaffected_index / NORMAL | 1.10× | 1.15× | +2.2% |
| m7-dml (`benchmarks/results/m9-final-controls-current-m7-dml.json`) / strict_checked_generated_unique_insert / NORMAL | 1.18× | 1.17× | -1.4% |
| m7-dml (`benchmarks/results/m9-final-controls-current-m7-dml.json`) / after_insert_trigger_audit / NORMAL | 0.98× | 1.02× | +0.1% |
| m7-dml (`benchmarks/results/m9-final-controls-current-m7-dml.json`) / indexed_update_same_rowid / NORMAL | 0.96× | 0.98× | +2.8% |
| m7-dml (`benchmarks/results/m9-final-controls-current-m7-dml.json`) / indexed_update_changed_rowid / NORMAL | 1.14× | 1.14× | +2.4% |
| m7-dml (`benchmarks/results/m9-final-controls-current-m7-dml.json`) / foreign_key_parent_lookup_insert / NORMAL | 0.94× | 0.93× | -0.1% |
| m7-dml (`benchmarks/results/m9-final-controls-current-m7-dml.json`) / indexed_update_interior_pages / NORMAL | 0.92× | 0.93× | +3.2% |
| m7-dml (`benchmarks/results/m9-final-controls-current-m7-dml.json`) / indexed_update_moving_rowids / NORMAL | 1.13× | 1.14× | -0.0% |
| m7-dml (`benchmarks/results/m9-final-controls-current-m7-dml.json`) / indexed_update_all_values_changed / NORMAL | 1.03× | 1.02× | +0.6% |
| m7-dml (`benchmarks/results/m9-final-controls-current-m7-dml.json`) / indexed_update_interior_all_values_changed / NORMAL | 1.19× | 1.14× | +5.4% |
| m7-dml (`benchmarks/results/m9-final-controls-current-m7-dml.json`) / update_with_unaffected_index / NORMAL | 1.17× | 1.18× | +2.9% |
| m7-maintenance (`benchmarks/results/m9-final-controls-current-m7-maintenance.json`) / blob_write_32_bytes_in_64k / NORMAL | 0.60× | 0.59× | +0.5% |
| m7-maintenance (`benchmarks/results/m9-final-controls-current-m7-maintenance.json`) / add_nullable_column_128_rows / NORMAL | 0.90× | 0.98× | +8.9% |
| m7-maintenance (`benchmarks/results/m9-final-controls-current-m7-maintenance.json`) / add_nullable_column_1000_rows / NORMAL | 0.82× | 0.82× | -2.4% |
| m7-maintenance (`benchmarks/results/m9-final-controls-current-m7-maintenance.json`) / create_index_with_two_existing_indexes / NORMAL | 1.13× | 1.09× | -3.3% |
| m7-maintenance (`benchmarks/results/m9-final-controls-current-m7-maintenance.json`) / create_index_shuffled_keys / NORMAL | 1.07× | 1.15× | +6.3% |
| sql (`benchmarks/results/m9-final-controls-current-sql.json`) / prepare_finalize / NORMAL | 1.05× | 1.07× | +3.3% |
| sql (`benchmarks/results/m9-final-controls-current-sql.json`) / prepared_primary_key_lookup / NORMAL | 1.06× | 1.08× | -2.7% |
| sql (`benchmarks/results/m9-final-controls-current-sql.json`) / batched_insert / NORMAL | 1.09× | 1.07× | -3.5% |
| sql (`benchmarks/results/m9-final-controls-current-sql.json`) / batched_insert / FULL | 1.17× | 1.21× | +5.5% |
| sql (`benchmarks/results/m9-final-controls-current-sql.json`) / single_insert_commits / NORMAL | 1.26× | 1.27× | +1.7% |
| sql (`benchmarks/results/m9-final-controls-current-sql.json`) / single_insert_commits / FULL | 1.12× | 1.17× | +3.6% |

## Remaining optimization targets

| Priority / area | Source comparison and remaining cost | Next measurable experiment |
| --- | --- | --- |
| JSON each/tree | Native cursors advance byte offsets; the managed generic virtual join path still creates value arrays, row/part objects and recursive iterators. Text variants additionally parse each document. | Reuse internal cursor/row frames only where consumers cannot retain them; replace recursive enumerators with a bounded cursor stack. Keep text and binary, root paths, ownership and application-module controls. |
| Date parsing | date.c scans bytes directly. The managed port converts SQL text to .NET strings, and some numeric modifiers convert substrings back to UTF-8. | Parse date/modifier spans directly while retaining Julian millisecond arithmetic, year mapping, timezones and exact malformed-input behavior. |
| JSON mutation/JSONB construction | Native json.c can edit a private buffer in place; managed mutation rebuilds changed containers and uses several temporary builders. | Copy once into a private edit buffer; batch path edits and retain native nonminimal-header/duplicate-label semantics. |
| Formatting/Unicode | Exact printf float decoding is ported, but small temporary strings/byte arrays and owned result creation remain. | Reuse bounded output builders and write numeric fields directly; preserve flags, exponent rounding, malformed UTF-8 and NUL controls. |
| JSON aggregate/window | M8 aggregate dispatch and owned output/builder publication remain visible; scalar register changes do not remove this cost. | Bind aggregate operands once and reuse builder capacity without publishing mutable storage; retain ordered spill subtype metadata. |
| Preparation | Many M9 queries still spend several native times in AST/semantic binding and function/virtual-table setup. | Bind function descriptors/normalized names once, avoid unnecessary clones, and reuse immutable planning dependencies. Preserve complete registration/arity/error checks. |
| Earlier layers | Dense wide record encoding, short/opposite-endian conversion, owned cursor scans and general advanced queries remain above 1.2×. | Continue their recorded targeted investigations; this milestone does not relabel them as exceptions or claim the target is met. |

These are warm, local, single-connection fixtures. They do not establish cold-cache,
concurrent-query, cross-platform or power-loss performance. The current metrics
retain both WAL/NORMAL and WAL/FULL controls and report native slowdown ratios;
no overall geometric mean hides the slow scenarios.
