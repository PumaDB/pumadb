# M9 performance optimization, pass 2

Updated 2026-10-16. Local macOS arm64 / Apple M4 Max / .NET 10 Release,
untiered JIT, pinned SQLite 3.54.0. **3,089 tests pass, zero failures/skips;
Release builds with zero warnings/errors.** Grammar/Lemon and both function/runtime
catalog checks pass. The baseline is the previous verified optimization pass,
commit `33fd3ff`, with all original fixtures retained. The overall 1.2× objective
remains open; common JSON, formatting and advanced-query gaps are not exceptions.

Each slowdown is **managed median / native median**. Time changes compare managed
elapsed times directly. Both engine orders are measured; each SQL process alternates
native/managed samples with three warmups and seven recorded pairs. Setup, verification
and plan reporting are outside timing. Every SQL case validates row counts and typed
multiset checksums; differential tests also check ordering and raw bytes. Allocation
includes owned managed results; native allocation is not measured.

## Implemented changes and SQLite comparison

| Area | Root cause and change | Source and correctness evidence |
| --- | --- | --- |
| JSON construction/rendering | Quoted strings used a temporary writer and byte array before copying to the JSON builder. Copy ordinary UTF-8 runs and escapes directly into the private output builder; write integer arguments from stack storage. Pretty-print indentation stays in UTF-8. | `json.c:jsonAppendString/jsonAppendSqlValue/jsonTranslateBlobToPrettyText`; `JsonBinary.Builder.Quoted`, `AppendSql`, `Render`. Tests cover all controls, invalid UTF-8, UTF-16 databases, embedded NUL, growth and retained output. JSONB construction retains SQLite's text-then-parse wire representation. |
| Correlated JSON cursors | Each outer row allocated a cursor, argument wrappers and private row. Reuse built-in cursor/argument/row frames within one execution, with a stack per plan for nested use. Direct scalar argument spans avoid public wrapper allocations. | `vdbe.c:OP_VOpen/OP_VFilter`, `json.c:jsonEachOpen/jsonEachFilter/jsonEachCursorReset`; `Database.VirtualCursorFrame`, `ReusableVirtualIterator`. SQLite frees its parent array on filter; C# safely retains capacity after clearing references. Tests cover nested cursors, subqueries, CTEs, retaining consumers, partial reset and filter-error recovery. Application virtual-table callback behavior is preserved. |
| Integer formatting and SQL quoting | Integer fields built strings, precision padding, comma insertions and UTF-8 intermediates. Write digits, flags, padding and separators directly to the output writer. SQL quoting sizes its output once and fills the final buffer, or writes directly into printf output. | `printf.c:etDECIMAL/etRADIX/etORDINAL`; `SqlitePrintf.AppendInteger/QuoteSize/WriteQuote`. Native comparisons cover signed boundaries, unsigned/radix/ordinal formats, large precision, Unicode, malformed UTF-8 and all three database encodings. Exact floating decoding/rounding is unchanged. |
| JSON edits | Primitive replacement nodes used 128-byte builders and temporary numeric text. Each changed ancestor used another builder and compacted its header. Allocate final node/ancestor extents directly, copy each segment once and preserve headers when size is unchanged. | `json.c:jsonFunctionArgToBlob/jsonBlobEdit/jsonAfterEditSizeAdjust`; `JsonBinary.FromSql/EditNode/PadReplacement`. Tests cross 11/12, 255/256 and 65,535/65,536 boundaries, retain nonminimal headers, duplicate-label/left-to-right edit behavior and borrowed-input ownership. This still rebuilds ancestors for each edit; a single private edit buffer remains future work. |

The expanded tests found two pre-existing correctness defects, reproduced by running
the new tests against the immutable baseline engine: JSON `IN` scans discarded rows
when distinct documents reused a row position; and printf byte precision could return
unconverted truncated UTF-8 in a UTF-16 database. JSON rowids now have explicit filter-local
identity, and printf applies SQLite's connection-encoding conversion before publication
(`vdbeapi.c:setResultStrOrError/sqlite3_result_str`). All current tests pass. The baseline
failure logs are preserved as evidence, not current failures.

## Evidence and reproduction

Final engine SHA-256: `cb587c4238f6d67c3ce27eebd3411ecd5e11e93fd1bda73ecdcca8d6c6d15edc`.

Baseline engine SHA-256: `335329ab1d46636804556445dff6c7b8ed53fbb57fc2568ed6af536d693dda56`.

The evidence manifest (`benchmarks/results/m9-optimization-2-manifest.json`) hashes 69 reports plus build/test evidence. The SQL comparison manifest (`benchmarks/results/m9-opt2-final-comparison-manifest.json`),
earlier controls manifest (`benchmarks/results/m9-opt2-controls-manifest.json`),
regression repeats (`benchmarks/results/m9-opt2-followup-manifest.json`) and
short maintenance diagnostics (`benchmarks/results/m9-opt2-maintenance-check-manifest.json`)
record commands and binary hashes. All five benchmark harnesses are byte-identical
to the baseline. Engine DLL/PDB files were replaced before timing; builds, tests,
edits and benchmarks did not overlap timing runs. Production native imports remain
OS/VFS services only.

```sh
python3 tools/run-m9-comparison.py --baseline artifacts/performance/m9-opt1-verified --current artifacts/performance/m9-opt2-final --prefix m9-opt2-final
python3 tools/run-m8-controls.py --prefix m9-opt2-controls --current artifacts/performance/m9-opt2-final --baseline artifacts/performance/m9-opt1-verified
python3 tools/render-m9-optimization-2.py
```

## Implementation checkpoints

These individual checkpoints compare with the fresh baseline run. The final paired
tables below provide the repeated result; checkpoint timings are not substituted for it.

| Checkpoint / scenario | Baseline slowdown → checkpoint | Managed time | KiB/execution baseline → checkpoint |
| --- | ---: | ---: | ---: |
| buffer / json_construct | 2.40× → 1.70× | -28.7% | 2992.0 → 800.0 |
| buffer / jsonb_construct | 3.11× → 2.56× | -16.9% | 3648.0 → 1456.0 |
| buffer / json_pretty | 2.43× → 2.01× | -15.5% | 204.5 → 118.5 |
| buffer / json_aggregate | 2.32× → 2.01× | -9.6% | 5636.2 → 4196.2 |
| cursor / json_each | 3.38× → 3.06× | -11.6% | 232.2 → 99.9 |
| cursor / json_tree | 2.12× → 1.88× | -12.5% | 192.9 → 89.3 |
| cursor / jsonb_each | 3.00× → 2.56× | -12.4% | 5.2 → 4.0 |
| cursor / jsonb_tree | 2.32× → 2.07× | -8.0% | 6.2 → 4.4 |
| format / format_integer | 2.24× → 1.65× | -27.9% | 1936.3 → 784.0 |
| format / unicode | 1.60× → 1.40× | -13.5% | 944.4 → 320.4 |
| edit / json_mutate | 2.38× → 2.13× | -9.9% | 3285.4 → 2133.4 |
| edit / jsonb_mutate | 2.37× → 1.97× | -16.4% | 2585.9 → 1433.8 |
| edit / json_insert_array | 2.16× → 1.94× | -10.6% | 3092.1 → 2004.0 |

## All M9 built-in execute scenarios

Correlated TEXT `json_each`, correlated JSONB `json_tree`, and tiny constant TEXT-input `jsonb_each/tree` have different inputs and columns. Their ratios do not establish a controlled text-versus-binary speedup. Original short batches remain timing-sensitive.

| Scenario | Baseline slowdown primary / repeat | Final slowdown primary / repeat | Managed-time change primary / repeat | KiB/operation baseline → final |
| --- | ---: | ---: | ---: | ---: |
| core_text | 0.96× / 0.97× | 0.97× / 1.00× | +2.1% / +0.4% | 192.00 → 192.00 |
| core_numeric | 1.14× / 1.14× | 1.09× / 1.04× | -4.9% / -6.2% | 0.00 → 0.00 |
| concat | 0.98× / 0.98× | 1.01× / 1.00× | +4.3% / -0.5% | 208.00 → 208.00 |
| unicode | 1.61× / 1.57× | 1.37× / 1.31× | -14.2% / -14.2% | 944.41 → 320.41 |
| format_integer | 2.22× / 2.20× | 1.71× / 1.67× | -23.3% / -25.6% | 1936.31 → 784.00 |
| format_real | 2.38× / 2.34× | 2.37× / 2.40× | -0.9% / +1.0% | 1860.68 → 1860.68 |
| date_parse | 1.53× / 1.57× | 1.56× / 1.61× | +1.6% / -1.2% | 384.00 → 384.00 |
| date_format | 1.11× / 1.12× | 1.09× / 1.13× | -0.5% / -0.6% | 648.53 → 648.53 |
| date_diff | 1.19× / 1.19× | 1.16× / 1.22× | -0.0% / +0.0% | 0.72 → 0.72 |
| json_text_extract | 1.80× / 1.77× | 1.72× / 1.79× | +0.7% / -2.8% | 456.48 → 456.48 |
| jsonb_extract | 1.49× / 1.52× | 1.46× / 1.54× | -3.7% / -1.1% | 272.00 → 272.00 |
| json_operators | 1.83× / 1.86× | 1.77× / 1.80× | -1.5% / -3.4% | 1144.48 → 1144.48 |
| json_construct | 2.32× / 2.27× | 1.65× / 1.69× | -26.9% / -28.7% | 2992.00 → 800.00 |
| jsonb_construct | 3.05× / 3.12× | 2.48× / 2.58× | -16.1% / -16.7% | 3647.99 → 1455.99 |
| json_validate | 1.59× / 1.54× | 1.54× / 1.54× | -0.5% / -0.6% | 648.48 → 648.48 |
| json5 | 1.18× / 1.11× | 1.08× / 1.26× | +0.4% / +2.0% | 0.58 → 0.58 |
| json_mutate | 2.33× / 2.33× | 2.10× / 2.11× | -8.3% / -8.8% | 3285.42 → 2133.37 |
| jsonb_mutate | 2.36× / 2.35× | 1.99× / 1.98× | -15.6% / -16.6% | 2585.89 → 1433.84 |
| json_patch | 2.79× / 2.73× | 2.70× / 2.78× | -0.5% / +0.4% | 3330.17 → 3330.17 |
| json_insert_array | 2.21× / 2.26× | 1.96× / 1.93× | -10.2% / -13.7% | 3092.13 → 2004.04 |
| json_pretty | 2.40× / 2.43× | 1.99× / 2.02× | -16.1% / -16.0% | 204.50 → 118.51 |
| json_aggregate | 2.29× / 2.31× | 2.02× / 2.01× | -12.3% / -13.1% | 5636.18 → 4196.19 |
| jsonb_aggregate | 2.36× / 2.37× | 2.15× / 2.15× | -10.0% / -9.2% | 5684.16 → 4244.17 |
| json_window | 2.61× / 2.50× | 2.38× / 2.33× | -7.7% / -4.5% | 147.82 → 141.92 |
| json_each | 3.42× / 3.35× | 2.97× / 3.05× | -11.3% / -14.8% | 232.16 → 99.88 |
| json_tree | 2.12× / 2.13× | 1.89× / 1.99× | -12.0% / -10.5% | 192.91 → 89.34 |
| jsonb_each | 2.83× / 2.94× | 2.58× / 2.66× | -8.8% / -12.3% | 5.20 → 4.04 |
| jsonb_tree | 2.23× / 2.36× | 1.97× / 2.07× | -8.8% / -10.8% | 6.16 → 4.38 |
| pragma_tables | 2.79× / 2.66× | 2.75× / 2.73× | +1.2% / +3.6% | 11.60 → 11.61 |
| pragma_indexes | 1.45× / 1.39× | 1.36× / 1.37× | -0.6% / -1.7% | 8.57 → 8.58 |

## All M9 built-in prepare scenarios

| Scenario | Baseline slowdown primary / repeat | Final slowdown primary / repeat | Managed-time change primary / repeat | KiB/operation baseline → final |
| --- | ---: | ---: | ---: | ---: |
| core_text | 3.90× / 3.99× | 4.08× / 3.86× | +2.2% / +1.2% | 9.07 → 9.07 |
| core_numeric | 3.88× / 3.89× | 4.05× / 3.88× | +3.9% / +3.3% | 8.66 → 8.66 |
| concat | 2.91× / 2.89× | 3.01× / 2.87× | +5.1% / +0.1% | 4.88 → 4.88 |
| unicode | 4.03× / 3.96× | 4.11× / 3.80× | +1.9% / +1.0% | 9.18 → 9.18 |
| format_integer | 3.08× / 2.98× | 3.25× / 3.06× | +2.6% / +4.3% | 4.72 → 4.72 |
| format_real | 2.62× / 2.70× | 2.84× / 2.62× | +3.1% / -4.3% | 5.16 → 5.16 |
| date_parse | 2.85× / 2.79× | 2.86× / 2.75× | +4.6% / -1.1% | 7.73 → 7.73 |
| date_format | 2.49× / 2.39× | 2.59× / 2.46× | +0.5% / -0.5% | 5.81 → 5.81 |
| date_diff | 2.87× / 2.82× | 2.92× / 2.79× | +1.4% / +0.6% | 6.77 → 6.77 |
| json_text_extract | 3.38× / 3.37× | 3.33× / 3.25× | -1.0% / -4.3% | 5.66 → 5.66 |
| jsonb_extract | 3.33× / 3.26× | 3.43× / 3.22× | +0.8% / -13.3% | 5.68 → 5.68 |
| json_operators | 2.32× / 2.35× | 2.25× / 2.32× | +1.2% / -0.5% | 4.78 → 4.78 |
| json_construct | 3.22× / 3.16× | 3.10× / 3.07× | +3.5% / -2.6% | 6.71 → 6.71 |
| jsonb_construct | 3.05× / 3.01× | 3.27× / 3.00× | +5.0% / +1.2% | 6.09 → 6.09 |
| json_validate | 3.90× / 3.94× | 3.99× / 3.74× | +1.4% / -2.3% | 6.56 → 6.56 |
| json5 | 2.82× / 2.83× | 2.84× / 2.77× | +1.0% / +0.8% | 6.42 → 6.42 |
| json_mutate | 3.54× / 3.46× | 3.49× / 3.43× | -0.0% / +0.8% | 6.44 → 6.44 |
| jsonb_mutate | 3.38× / 3.44× | 3.44× / 3.34× | +0.1% / -0.7% | 6.51 → 6.51 |
| json_patch | 2.94× / 3.03× | 3.10× / 2.86× | +2.9% / +1.0% | 4.56 → 4.56 |
| json_insert_array | 3.43× / 3.38× | 3.46× / 3.40× | +2.5% / -1.2% | 6.33 → 6.33 |
| json_pretty | 5.36× / 5.30× | 5.84× / 5.14× | +6.5% / +1.5% | 8.73 → 8.73 |
| json_aggregate | 2.83× / 2.85× | 2.88× / 2.78× | +1.4% / +0.7% | 8.39 → 8.39 |
| jsonb_aggregate | 2.76× / 2.77× | 2.83× / 2.77× | +0.2% / +2.2% | 8.42 → 8.42 |
| json_window | 1.72× / 1.72× | 1.74× / 1.69× | +4.1% / -1.1% | 7.46 → 7.46 |
| json_each | 13.15× / 12.64× | 13.01× / 12.70× | +0.8% / +1.5% | 26.15 → 26.15 |
| json_tree | 11.44× / 11.55× | 11.33× / 10.96× | +1.5% / +0.1% | 24.28 → 24.28 |
| jsonb_each | 5.39× / 5.38× | 5.65× / 5.30× | +1.6% / -1.5% | 7.80 → 7.80 |
| jsonb_tree | 5.31× / 5.39× | 5.70× / 5.39× | +6.2% / +0.8% | 7.80 → 7.80 |
| pragma_tables | 3.53× / 3.47× | 3.56× / 3.40× | -0.1% / +0.3% | 7.38 → 7.38 |
| pragma_indexes | 4.35× / 4.27× | 4.48× / 4.33× | +3.5% / +2.0% | 8.98 → 8.98 |

## All M8 query control prepare scenarios

| Scenario | Baseline slowdown primary / repeat | Final slowdown primary / repeat | Managed-time change primary / repeat | KiB/operation baseline → final |
| --- | ---: | ---: | ---: | ---: |
| scan | 1.67× / 1.64× | 1.71× / 1.63× | -0.1% / +0.4% | 2.25 → 2.25 |
| aggregate | 3.27× / 3.09× | 3.12× / 3.13× | -2.9% / +0.0% | 7.66 → 7.66 |
| sort_top100 | 2.20× / 2.13× | 2.10× / 2.12× | -3.2% / +1.1% | 5.02 → 5.02 |
| join | 10.73× / 11.02× | 11.14× / 10.86× | +0.0% / +1.5% | 26.81 → 26.81 |
| left_join | 5.46× / 5.37× | 5.55× / 5.37× | -0.1% / -2.2% | 9.16 → 9.16 |
| full_join | 4.18× / 4.15× | 4.23× / 4.22× | -1.3% / +1.0% | 8.90 → 8.90 |
| distinct_collation | 2.21× / 2.11× | 2.21× / 2.13× | -2.6% / +1.1% | 4.66 → 4.66 |
| covering_range | 3.69× / 3.61× | 3.61× / 3.62× | -0.2% / +0.7% | 11.84 → 11.84 |
| expression_index | 3.72× / 3.68× | 3.85× / 3.68× | -4.2% / -2.3% | 6.95 → 6.95 |
| partial_index | 3.92× / 3.92× | 3.92× / 3.93× | -1.0% / -3.2% | 7.53 → 7.53 |
| or_in | 3.60× / 3.66× | 3.72× / 3.77× | +0.9% / +4.6% | 15.98 → 15.98 |
| correlated_subquery | 4.12× / 4.23× | 4.06× / 4.13× | -0.2% / -0.4% | 11.44 → 11.44 |
| derived_table | 3.36× / 3.42× | 3.47× / 3.45× | +1.6% / +0.4% | 12.98 → 12.98 |
| union_all | 4.31× / 4.40× | 4.33× / 4.59× | -0.5% / +3.8% | 10.96 → 10.96 |
| intersect | 2.85× / 2.71× | 2.79× / 2.79× | -0.4% / +1.9% | 10.96 → 10.96 |
| cte_materialized | 4.17× / 4.06× | 3.90× / 3.95× | -1.1% / +2.5% | 24.57 → 24.57 |
| recursive_cte | 3.54× / 3.30× | 3.32× / 3.35× | -3.0% / +2.1% | 13.83 → 13.83 |
| window_rank | 1.48× / 1.49× | 1.49× / 1.48× | -0.5% / +0.2% | 7.54 → 7.54 |
| window_frame | 1.73× / 1.73× | 1.69× / 1.72× | -5.2% / +0.1% | 8.24 → 8.24 |

## All M8 query control execute scenarios

| Scenario | Baseline slowdown primary / repeat | Final slowdown primary / repeat | Managed-time change primary / repeat | KiB/operation baseline → final |
| --- | ---: | ---: | ---: | ---: |
| scan | 0.69× / 0.68× | 0.71× / 0.71× | +1.8% / +4.4% | 0.00 → 0.00 |
| aggregate | 4.21× / 4.48× | 4.42× / 4.60× | +0.4% / +0.5% | 243.86 → 243.87 |
| sort_top100 | 2.54× / 2.60× | 2.57× / 2.58× | +1.0% / -1.6% | 165.05 → 165.05 |
| join | 2.69× / 2.79× | 2.86× / 2.83× | +1.2% / +1.7% | 279.63 → 279.64 |
| left_join | 4.49× / 4.30× | 4.40× / 4.31× | -1.3% / -0.5% | 77.54 → 77.55 |
| full_join | 1.59× / 1.58× | 1.60× / 1.56× | -0.1% / -0.3% | 1924.48 → 1924.49 |
| distinct_collation | 0.95× / 0.98× | 1.00× / 0.98× | +3.4% / -2.1% | 189.08 → 189.09 |
| covering_range | 2.15× / 2.28× | 2.19× / 2.07× | +1.2% / +0.9% | 7.34 → 7.35 |
| expression_index | 2.13× / 2.24× | 2.13× / 2.19× | -5.7% / -0.1% | 13.44 → 13.45 |
| partial_index | 2.61× / 2.63× | 2.74× / 2.65× | +2.8% / +1.0% | 50.26 → 50.27 |
| or_in | 3.41× / 3.51× | 3.50× / 3.46× | -0.7% / -2.1% | 45.86 → 45.87 |
| correlated_subquery | 4.96× / 4.81× | 4.99× / 4.79× | +0.6% / -0.3% | 466.05 → 466.06 |
| derived_table | 5.04× / 5.08× | 5.44× / 5.07× | +1.2% / -2.5% | 174.26 → 174.27 |
| union_all | 2.96× / 2.97× | 3.06× / 2.84× | -1.2% / -3.1% | 9.52 → 9.52 |
| intersect | 0.54× / 0.52× | 0.53× / 0.53× | -1.1% / +1.3% | 14.01 → 14.02 |
| cte_materialized | 4.22× / 4.36× | 4.22× / 4.24× | +1.8% / +0.1% | 226.98 → 226.99 |
| recursive_cte | 1.52× / 1.55× | 1.55× / 1.55× | +3.6% / +1.0% | 74.67 → 74.68 |
| window_rank | 1.83× / 1.82× | 1.92× / 1.84× | +3.6% / +0.9% | 1665.20 → 1665.21 |
| window_frame | 1.29× / 1.31× | 1.31× / 1.30× | +1.2% / +0.9% | 82.66 → 82.67 |

## Regression investigations

No M8/M9 prepare or execute case increases above 10% in either final pair. All M8
preparation allocation matches baseline. Built-in preparation allocation is unchanged
except a 1.6-byte/prepare sample difference for index metadata. Execution-local frame
bookkeeping adds eight bytes to QueryExecution; ordinary workloads retain that small
fixed cost. The tables report actual changes, including small timing increases.

| Original flag | Follow-up evidence and conclusion |
| --- | --- |
| Hot owned pager read +14.7% | Native time also rose; slowdown 2.01× → 1.99×. Reversed/repeated managed changes +0.5%/+0.0%, ratios 2.02×/2.04×. No storage code changed. |
| Original index-prefix seek +18.7% | Native time also rose; slowdown 1.44× → 1.42×. Repeats +0.9%/−0.2%, ratios 1.41×/1.40×. Original native/managed ownership contracts retained. |
| Short shuffled CREATE INDEX +56.0% | Native +63.9%; slowdown 1.067× → 1.015×. First repeats +15.8%/+8.3%, at 1.17×/1.18×. Three additional paired processes gave −2.3%, −9.5%, +86.7%; their native changes were −2.7%, −7.2%, +96.3%, and ratios 1.02×/1.06×/1.06×. Allocation is identical. Absolute sub-millisecond timings remain variable; no stable engine-specific >10% regression is established. |
| Additional first-follow-up flags | NORMAL pager batch +25.5%, BLOB range write +11.6%, CREATE INDEX with existing indexes +14.6%. Reversed repeats are +1.0%, −1.1%, −1.1%. Both reports remain available. |

These finite warm runs support the changes without a persistent >10% regression in
the retained controls. They do not prove zero variation or universal non-regression.
In particular, do not interpret favorable I/O slowdown ratios as engine improvements.

## All original M1–M7 controls

The 179 original rows retain native-owned diagnostics separately from original
ownership contracts, and FULL native-default separately from conservative PSOW.

| Report / scenario | Baseline native slowdown | Final native slowdown | Managed-time change |
| --- | ---: | ---: | ---: |
| m1-codecs-checksums (`benchmarks/results/m9-opt2-controls-current-m1-codecs-checksums.json`) / wal_checksum_8_little_endian | 1.35× | 1.35× | -0.2% |
| m1-codecs-checksums (`benchmarks/results/m9-opt2-controls-current-m1-codecs-checksums.json`) / wal_checksum_8_big_endian | 1.34× | 1.35× | -0.1% |
| m1-codecs-checksums (`benchmarks/results/m9-opt2-controls-current-m1-codecs-checksums.json`) / wal_checksum_24_little_endian | 1.11× | 1.12× | +0.5% |
| m1-codecs-checksums (`benchmarks/results/m9-opt2-controls-current-m1-codecs-checksums.json`) / wal_checksum_24_big_endian | 1.11× | 1.09× | -1.0% |
| m1-codecs-checksums (`benchmarks/results/m9-opt2-controls-current-m1-codecs-checksums.json`) / wal_checksum_40_little_endian | 1.00× | 1.02× | +1.9% |
| m1-codecs-checksums (`benchmarks/results/m9-opt2-controls-current-m1-codecs-checksums.json`) / wal_checksum_40_big_endian | 0.99× | 1.00× | +0.9% |
| m1-codecs-checksums (`benchmarks/results/m9-opt2-controls-current-m1-codecs-checksums.json`) / wal_checksum_512_little_endian | 1.05× | 1.03× | -0.9% |
| m1-codecs-checksums (`benchmarks/results/m9-opt2-controls-current-m1-codecs-checksums.json`) / wal_checksum_512_big_endian | 0.76× | 0.77× | +0.6% |
| m1-codecs-checksums (`benchmarks/results/m9-opt2-controls-current-m1-codecs-checksums.json`) / wal_checksum_4096_little_endian | 1.02× | 1.01× | -0.3% |
| m1-codecs-checksums (`benchmarks/results/m9-opt2-controls-current-m1-codecs-checksums.json`) / wal_checksum_4096_big_endian | 0.74× | 0.74× | -0.2% |
| m1-codecs-checksums (`benchmarks/results/m9-opt2-controls-current-m1-codecs-checksums.json`) / wal_checksum_65536_little_endian | 1.01× | 1.01× | -0.5% |
| m1-codecs-checksums (`benchmarks/results/m9-opt2-controls-current-m1-codecs-checksums.json`) / wal_checksum_65536_big_endian | 0.73× | 0.73× | +0.1% |
| m1-codecs-comparisons (`benchmarks/results/m9-opt2-controls-current-m1-codecs-comparisons.json`) / mixed_storage_class_compare | 1.24× | 1.23× | +0.8% |
| m1-codecs-records (`benchmarks/results/m9-opt2-controls-current-m1-codecs-records.json`) / record_numeric_row_encode_owned | 0.56× | 0.58× | +2.2% |
| m1-codecs-records (`benchmarks/results/m9-opt2-controls-current-m1-codecs-records.json`) / record_numeric_row_decode_owned | 0.74× | 0.70× | -0.2% |
| m1-codecs-records (`benchmarks/results/m9-opt2-controls-current-m1-codecs-records.json`) / record_text_blob_row_encode_owned | 0.50× | 0.56× | +5.9% |
| m1-codecs-records (`benchmarks/results/m9-opt2-controls-current-m1-codecs-records.json`) / record_text_blob_row_decode_owned | 0.49× | 0.49× | +3.2% |
| m1-codecs-records (`benchmarks/results/m9-opt2-controls-current-m1-codecs-records.json`) / record_wide_header_encode_owned | 0.78× | 0.84× | +5.1% |
| m1-codecs-records (`benchmarks/results/m9-opt2-controls-current-m1-codecs-records.json`) / record_wide_header_decode_owned | 0.92× | 0.93× | +0.9% |
| m1-codecs-records (`benchmarks/results/m9-opt2-controls-current-m1-codecs-records.json`) / record_wide_numeric_encode_owned | 2.10× | 2.21× | +5.2% |
| m1-codecs-records (`benchmarks/results/m9-opt2-controls-current-m1-codecs-records.json`) / record_wide_numeric_decode_owned | 0.99× | 0.99× | +0.4% |
| m1-codecs-records (`benchmarks/results/m9-opt2-controls-current-m1-codecs-records.json`) / record_wide_alternating_nulls_encode_owned | 2.13× | 2.04× | -3.8% |
| m1-codecs-records (`benchmarks/results/m9-opt2-controls-current-m1-codecs-records.json`) / record_wide_alternating_nulls_decode_owned | 0.84× | 0.83× | +1.0% |
| m1-codecs-records (`benchmarks/results/m9-opt2-controls-current-m1-codecs-records.json`) / record_wide_mixed_numeric_encode_owned | 1.80× | 1.83× | -2.5% |
| m1-codecs-records (`benchmarks/results/m9-opt2-controls-current-m1-codecs-records.json`) / record_wide_mixed_numeric_decode_owned | 1.02× | 1.02× | -0.7% |
| m1-codecs-records (`benchmarks/results/m9-opt2-controls-current-m1-codecs-records.json`) / record_wide_all_nulls_encode_owned | 0.80× | 0.83× | +0.6% |
| m1-codecs-records (`benchmarks/results/m9-opt2-controls-current-m1-codecs-records.json`) / record_wide_all_nulls_decode_owned | 0.70× | 0.70× | -0.3% |
| m1-codecs-records (`benchmarks/results/m9-opt2-controls-current-m1-codecs-records.json`) / record_wide_constants_encode_owned | 1.88× | 1.82× | +0.2% |
| m1-codecs-records (`benchmarks/results/m9-opt2-controls-current-m1-codecs-records.json`) / record_wide_constants_decode_owned | 0.84× | 0.85× | +0.5% |
| m1-codecs-representative (`benchmarks/results/m9-opt2-controls-current-m1-codecs-representative.json`) / original_6_7_byte_encode | 0.50× | 0.50× | +0.5% |
| m1-codecs-representative (`benchmarks/results/m9-opt2-controls-current-m1-codecs-representative.json`) / original_6_7_byte_decode | 1.43× | 1.48× | +3.8% |
| m1-codecs-representative (`benchmarks/results/m9-opt2-controls-current-m1-codecs-representative.json`) / original_6_7_byte_encode_decode | 0.51× | 0.49× | -0.4% |
| m1-codecs-representative (`benchmarks/results/m9-opt2-controls-current-m1-codecs-representative.json`) / mixed_1_9_byte_encode | 0.70× | 0.76× | +2.5% |
| m1-codecs-representative (`benchmarks/results/m9-opt2-controls-current-m1-codecs-representative.json`) / mixed_1_9_byte_decode | 1.57× | 1.56× | -2.7% |
| m1-codecs-representative (`benchmarks/results/m9-opt2-controls-current-m1-codecs-representative.json`) / mixed_1_9_byte_encode_decode | 0.59× | 0.59× | +2.8% |
| m1-codecs-representative (`benchmarks/results/m9-opt2-controls-current-m1-codecs-representative.json`) / packed_record_header_encode | 1.54× | 1.62× | +7.7% |
| m1-codecs-representative (`benchmarks/results/m9-opt2-controls-current-m1-codecs-representative.json`) / packed_record_header_decode | 2.47× | 2.55× | -0.1% |
| m1-codecs-representative (`benchmarks/results/m9-opt2-controls-current-m1-codecs-representative.json`) / packed_record_header_encode_decode | 1.70× | 1.69× | -0.0% |
| m1-codecs-representative (`benchmarks/results/m9-opt2-controls-current-m1-codecs-representative.json`) / exact_span_page_edge_encode | 0.63× | 0.59× | +8.6% |
| m1-codecs-representative (`benchmarks/results/m9-opt2-controls-current-m1-codecs-representative.json`) / exact_span_page_edge_decode | 1.93× | 1.94× | -2.4% |
| m1-codecs-representative (`benchmarks/results/m9-opt2-controls-current-m1-codecs-representative.json`) / exact_span_page_edge_encode_decode | 0.56× | 0.55× | +2.5% |
| m1-codecs-values (`benchmarks/results/m9-opt2-controls-current-m1-codecs-values.json`) / decimal_affinity_utf8 | 1.03× | 1.04× | +0.8% |
| m1-codecs-values (`benchmarks/results/m9-opt2-controls-current-m1-codecs-values.json`) / decimal_affinity_utf16le | 1.10× | 1.06× | -1.8% |
| m1-codecs-values (`benchmarks/results/m9-opt2-controls-current-m1-codecs-values.json`) / integer_affinity_utf8 | 0.71× | 0.77× | +3.4% |
| m1-codecs-values (`benchmarks/results/m9-opt2-controls-current-m1-codecs-values.json`) / integer_affinity_utf16le | 1.02× | 1.11× | +5.7% |
| m1-codecs-values (`benchmarks/results/m9-opt2-controls-current-m1-codecs-values.json`) / text_utf8_to_utf16le | 0.98× | 0.99× | +0.6% |
| m1-codecs-values (`benchmarks/results/m9-opt2-controls-current-m1-codecs-values.json`) / text_utf16le_to_utf8 | 0.88× | 0.91× | +2.9% |
| m1-codecs-values (`benchmarks/results/m9-opt2-controls-current-m1-codecs-values.json`) / text_utf16le_ascii_to_utf8 | 0.56× | 0.55× | +0.7% |
| m1-codecs-values (`benchmarks/results/m9-opt2-controls-current-m1-codecs-values.json`) / text_utf16le_short_to_utf8 | 1.61× | 1.50× | +1.4% |
| m1-codecs-values (`benchmarks/results/m9-opt2-controls-current-m1-codecs-values.json`) / text_utf16le_dense_to_utf8 | 1.08× | 1.08× | +0.3% |
| m1-codecs-values (`benchmarks/results/m9-opt2-controls-current-m1-codecs-values.json`) / text_utf16be_to_utf8 | 1.16× | 1.17× | -0.1% |
| m1-codecs-values (`benchmarks/results/m9-opt2-controls-current-m1-codecs-values.json`) / text_utf16be_short_to_utf8 | 1.42× | 1.45× | +1.7% |
| m1-codecs-values (`benchmarks/results/m9-opt2-controls-current-m1-codecs-values.json`) / text_utf16be_ascii_to_utf8 | 0.78× | 0.78× | -1.4% |
| m1-codecs-values (`benchmarks/results/m9-opt2-controls-current-m1-codecs-values.json`) / text_utf16be_dense_to_utf8 | 1.21× | 1.32× | +0.4% |
| m1-codecs-values (`benchmarks/results/m9-opt2-controls-current-m1-codecs-values.json`) / text_utf16be_long_to_utf8 | 0.98× | 0.96× | -1.7% |
| m1-codecs-values (`benchmarks/results/m9-opt2-controls-current-m1-codecs-values.json`) / declared_affinity | 0.46× | 0.45× | -0.6% |
| m1-codecs-values (`benchmarks/results/m9-opt2-controls-current-m1-codecs-values.json`) / declared_affinity_integer | 0.80× | 0.70× | -12.5% |
| m1-codecs-values (`benchmarks/results/m9-opt2-controls-current-m1-codecs-values.json`) / declared_affinity_text | 0.99× | 0.92× | -7.8% |
| m1-codecs-values (`benchmarks/results/m9-opt2-controls-current-m1-codecs-values.json`) / declared_affinity_varchar | 0.75× | 0.71× | -3.0% |
| m1-codecs-values (`benchmarks/results/m9-opt2-controls-current-m1-codecs-values.json`) / declared_affinity_blob | 0.77× | 0.77× | -0.6% |
| m1-codecs-values (`benchmarks/results/m9-opt2-controls-current-m1-codecs-values.json`) / declared_affinity_real | 0.79× | 0.78× | -0.6% |
| m1-codecs-values (`benchmarks/results/m9-opt2-controls-current-m1-codecs-values.json`) / declared_affinity_numeric | 0.93× | 0.98× | -0.0% |
| m1-codecs-values (`benchmarks/results/m9-opt2-controls-current-m1-codecs-values.json`) / declared_affinity_late_int | 0.44× | 0.45× | -7.4% |
| m1-codecs-values (`benchmarks/results/m9-opt2-controls-current-m1-codecs-values.json`) / decimal_signed_utf8 | 1.14× | 1.16× | +1.7% |
| m1-codecs-values (`benchmarks/results/m9-opt2-controls-current-m1-codecs-values.json`) / decimal_whitespace_utf8 | 1.29× | 1.20× | -6.8% |
| m1-codecs-values (`benchmarks/results/m9-opt2-controls-current-m1-codecs-values.json`) / decimal_exponent_utf8 | 1.16× | 1.14× | -0.9% |
| m1-codecs-values (`benchmarks/results/m9-opt2-controls-current-m1-codecs-values.json`) / integer_boundary_utf8 | 0.98× | 0.97× | -1.5% |
| m1-codecs-values (`benchmarks/results/m9-opt2-controls-current-m1-codecs-values.json`) / decimal_long_utf8 | 0.73× | 0.72× | -0.9% |
| m1-codecs (`benchmarks/results/m9-opt2-controls-current-m1-codecs.json`) / varint_encode_decode | 0.53× | 0.53× | +1.4% |
| m2-vfs (`benchmarks/results/m9-opt2-controls-current-m2-vfs.json`) / warm_pread_4096 | 1.00× | 1.04× | +2.6% |
| m2-vfs (`benchmarks/results/m9-opt2-controls-current-m2-vfs.json`) / warm_pwrite_4096 | 1.02× | 1.03× | +0.4% |
| m2-vfs (`benchmarks/results/m9-opt2-controls-current-m2-vfs.json`) / file_length | 1.06× | 1.06× | +0.6% |
| m2-vfs (`benchmarks/results/m9-opt2-controls-current-m2-vfs.json`) / shared_lock_unlock | 1.11× | 1.10× | -2.1% |
| m2-vfs (`benchmarks/results/m9-opt2-controls-current-m2-vfs.json`) / already_held_shared_lock | 2.25× | 2.28× | +0.9% |
| m2-vfs (`benchmarks/results/m9-opt2-controls-current-m2-vfs.json`) / shared_owner_churn | 56.45× | 53.05× | +2.6% |
| m2-vfs (`benchmarks/results/m9-opt2-controls-current-m2-vfs.json`) / canonical_path_has_moved | 1.01× | 1.02× | +0.8% |
| m2-vfs (`benchmarks/results/m9-opt2-controls-current-m2-vfs.json`) / database_already_held_shared_lock | 2.00× | 2.00× | +0.5% |
| m2-vfs (`benchmarks/results/m9-opt2-controls-current-m2-vfs.json`) / database_shared_owner_churn | 2.28× | 2.30× | +0.7% |
| m2-vfs (`benchmarks/results/m9-opt2-controls-current-m2-vfs.json`) / database_shared_lock_unlock | 1.08× | 1.08× | -0.7% |
| m3-pager (`benchmarks/results/m9-opt2-controls-current-m3-pager.json`) / hot_16_pages / native-default | 2.01× | 1.99× | +14.7% |
| m3-pager (`benchmarks/results/m9-opt2-controls-current-m3-pager.json`) / cyclic_64_pages_cache_8 / native-default | 1.12× | 1.12× | +1.6% |
| m3-pager (`benchmarks/results/m9-opt2-controls-current-m3-pager.json`) / hot_16_pages_copy_range / native-default | 1.03× | 1.07× | +4.7% |
| m3-pager (`benchmarks/results/m9-opt2-controls-current-m3-pager.json`) / cyclic_64_pages_cache_8_copy_range / native-default | 1.10× | 1.08× | -6.3% |
| m3-pager (`benchmarks/results/m9-opt2-controls-current-m3-pager.json`) / batch_16_pages / NORMAL / native-default | 0.95× | 0.94× | -0.2% |
| m3-pager (`benchmarks/results/m9-opt2-controls-current-m3-pager.json`) / growing_wal_300_commits / NORMAL / native-default | 1.33× | 1.37× | +5.8% |
| m3-pager (`benchmarks/results/m9-opt2-controls-current-m3-pager.json`) / growing_wal_3000_commits / NORMAL / native-default | 1.32× | 1.34× | +1.5% |
| m3-pager (`benchmarks/results/m9-opt2-controls-current-m3-pager.json`) / batch_16_pages / FULL / native-default | 0.97× | 0.98× | -1.1% |
| m3-pager (`benchmarks/results/m9-opt2-controls-current-m3-pager.json`) / growing_wal_300_commits / FULL / native-default | 1.18× | 1.16× | -1.0% |
| m3-pager (`benchmarks/results/m9-opt2-controls-current-m3-pager.json`) / growing_wal_3000_commits / FULL / native-default | 1.24× | 1.26× | -1.1% |
| m3-pager (`benchmarks/results/m9-opt2-controls-current-m3-pager.json`) / batch_16_pages / FULL / conservative-psow-0 | 0.97× | 0.96× | -4.0% |
| m3-pager (`benchmarks/results/m9-opt2-controls-current-m3-pager.json`) / growing_wal_300_commits / FULL / conservative-psow-0 | 1.04× | 1.05× | +1.9% |
| m3-pager (`benchmarks/results/m9-opt2-controls-current-m3-pager.json`) / growing_wal_3000_commits / FULL / conservative-psow-0 | 1.04× | 1.03× | +1.9% |
| m4-btree (`benchmarks/results/m9-opt2-controls-current-m4-btree.json`) / insert_3000_single_transaction / NORMAL | 0.98× | 0.97× | -1.5% |
| m4-btree (`benchmarks/results/m9-opt2-controls-current-m4-btree.json`) / insert_3000_single_transaction / FULL | 1.04× | 1.01× | -2.4% |
| m4-btree (`benchmarks/results/m9-opt2-controls-current-m4-btree.json`) / rowid_random_seek_copy_payload | 1.27× | 1.26× | -0.1% |
| m4-btree (`benchmarks/results/m9-opt2-controls-current-m4-btree.json`) / cursor_scan_copy_payload | 1.73× | 1.57× | -0.2% |
| m4-btree (`benchmarks/results/m9-opt2-controls-current-m4-btree.json`) / rowid_random_seek_owned_native_control | 1.02× | 0.98× | -5.0% |
| m4-btree (`benchmarks/results/m9-opt2-controls-current-m4-btree.json`) / cursor_scan_owned_native_control | 0.70× | 0.63× | +0.9% |
| m4-indexes-owned (`benchmarks/results/m9-opt2-controls-current-m4-indexes-owned.json`) / integer_index_owned_native_control | 1.12× | 1.13× | +1.0% |
| m4-indexes (`benchmarks/results/m9-opt2-controls-current-m4-indexes.json`) / integer_index_random_prefix_seek_copy_record | 1.44× | 1.42× | +18.7% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / aliased_expression / held_read / string | 1.03× | 1.14× | +5.0% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / aliased_expression / held_read / preencoded_utf8 | 1.11× | 1.13× | +0.1% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / aliased_expression / autocommit / string | 1.09× | 1.09× | +2.8% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / aliased_expression / autocommit / preencoded_utf8 | 1.12× | 1.14× | +3.7% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / unaliased_expression / held_read / string | 1.05× | 1.04× | -0.2% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / unaliased_expression / held_read / preencoded_utf8 | 1.09× | 1.06× | +0.9% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / unaliased_expression / autocommit / string | 1.06× | 1.15× | +8.6% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / unaliased_expression / autocommit / preencoded_utf8 | 1.08× | 1.07× | +0.6% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / table_point_query / held_read / string | 1.64× | 1.59× | -3.9% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / table_point_query / held_read / preencoded_utf8 | 1.57× | 1.61× | +2.0% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / table_point_query / autocommit / string | 1.63× | 1.60× | -2.7% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / table_point_query / autocommit / preencoded_utf8 | 1.72× | 1.63× | -4.4% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / wide_projection_16 / held_read / string | 1.39× | 1.40× | -0.6% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / wide_projection_16 / held_read / preencoded_utf8 | 1.39× | 1.39× | -1.1% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / wide_projection_16 / autocommit / string | 1.39× | 1.41× | -0.9% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / wide_projection_16 / autocommit / preencoded_utf8 | 1.35× | 1.40× | +2.8% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / named_projection_16 / held_read / string | 1.29× | 1.33× | +2.6% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / named_projection_16 / held_read / preencoded_utf8 | 1.32× | 1.33× | +2.8% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / named_projection_16 / autocommit / string | 1.32× | 1.31× | +1.4% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / named_projection_16 / autocommit / preencoded_utf8 | 1.31× | 1.29× | -0.5% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / named_projection_64 / held_read / string | 0.63× | 0.63× | -0.3% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / named_projection_64 / held_read / preencoded_utf8 | 0.63× | 0.64× | +1.1% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / named_projection_64 / autocommit / string | 0.63× | 0.64× | +1.3% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / named_projection_64 / autocommit / preencoded_utf8 | 0.63× | 0.62× | -1.3% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / table_query_24_indexes / held_read / string | 1.42× | 1.49× | +4.3% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / table_query_24_indexes / held_read / preencoded_utf8 | 1.34× | 1.53× | +8.2% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / table_query_24_indexes / autocommit / string | 1.40× | 1.45× | +1.2% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / table_query_24_indexes / autocommit / preencoded_utf8 | 1.32× | 1.41× | +1.9% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / first_statement_long_tail / held_read / string | 1.38× | 1.42× | +3.0% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / first_statement_long_tail / held_read / preencoded_utf8 | 2.73× | 2.71× | -0.3% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / first_statement_long_tail / autocommit / string | 1.33× | 1.57× | +8.6% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / first_statement_long_tail / autocommit / preencoded_utf8 | 2.58× | 2.63× | +1.1% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / first_statement_late_unicode_tail / held_read / string | 1.37× | 1.37× | -0.2% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / first_statement_late_unicode_tail / held_read / preencoded_utf8 | 2.75× | 2.69× | -0.3% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / first_statement_late_unicode_tail / autocommit / string | 1.43× | 1.40× | +0.6% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / first_statement_late_unicode_tail / autocommit / preencoded_utf8 | 2.64× | 2.62× | -1.8% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / first_statement_long_tail_read_sql / held_read / string | 1.41× | 1.37× | +3.7% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / first_statement_long_tail_read_sql / held_read / preencoded_utf8 | 2.71× | 2.75× | +2.0% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / first_statement_long_tail_read_sql / autocommit / string | 1.43× | 1.44× | +3.0% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / first_statement_long_tail_read_sql / autocommit / preencoded_utf8 | 2.71× | 2.61× | +0.2% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / first_statement_quoted_semicolon_tail / held_read / string | 1.66× | 1.62× | +1.0% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / first_statement_quoted_semicolon_tail / held_read / preencoded_utf8 | 3.46× | 3.44× | +0.7% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / first_statement_quoted_semicolon_tail / autocommit / string | 1.67× | 1.67× | +1.7% |
| m5-prepare (`benchmarks/results/m9-opt2-controls-current-m5-prepare.json`) / first_statement_quoted_semicolon_tail / autocommit / preencoded_utf8 | 3.47× | 3.17× | +0.1% |
| m6-execution (`benchmarks/results/m9-opt2-controls-current-m6-execution.json`) / prepared_expression_held_read | 1.04× | 1.02× | -2.1% |
| m6-execution (`benchmarks/results/m9-opt2-controls-current-m6-execution.json`) / prepared_expression_autocommit | 1.06× | 1.04× | +1.3% |
| m6-execution (`benchmarks/results/m9-opt2-controls-current-m6-execution.json`) / prepared_primary_key_lookup | 1.10× | 1.08× | -0.7% |
| m6-execution (`benchmarks/results/m9-opt2-controls-current-m6-execution.json`) / prepared_narrow_scan_ordered | 0.99× | 1.00× | -0.9% |
| m6-execution (`benchmarks/results/m9-opt2-controls-current-m6-execution.json`) / prepared_narrow_scan_unordered | 1.02× | 1.00× | -2.9% |
| m6-execution (`benchmarks/results/m9-opt2-controls-current-m6-execution.json`) / prepared_wide_projection_scan_unordered | 0.60× | 0.61× | -1.9% |
| m6-execution (`benchmarks/results/m9-opt2-controls-current-m6-execution.json`) / sparse_parameter_name_and_index | 0.33× | 0.37× | +6.4% |
| m7-dml-long (`benchmarks/results/m9-opt2-controls-current-m7-dml-long.json`) / indexed_update_same_rowid / NORMAL | 1.03× | 1.02× | +1.2% |
| m7-dml-long (`benchmarks/results/m9-opt2-controls-current-m7-dml-long.json`) / indexed_update_changed_rowid / NORMAL | 1.13× | 1.15× | +1.4% |
| m7-dml-long (`benchmarks/results/m9-opt2-controls-current-m7-dml-long.json`) / indexed_update_interior_pages / NORMAL | 1.01× | 1.02× | +0.8% |
| m7-dml-long (`benchmarks/results/m9-opt2-controls-current-m7-dml-long.json`) / indexed_update_moving_rowids / NORMAL | 1.01× | 1.00× | -0.1% |
| m7-dml-long (`benchmarks/results/m9-opt2-controls-current-m7-dml-long.json`) / indexed_update_all_values_changed / NORMAL | 1.02× | 1.03× | +1.9% |
| m7-dml-long (`benchmarks/results/m9-opt2-controls-current-m7-dml-long.json`) / indexed_update_interior_all_values_changed / NORMAL | 1.06× | 1.05× | +0.3% |
| m7-dml-long (`benchmarks/results/m9-opt2-controls-current-m7-dml-long.json`) / update_with_unaffected_index / NORMAL | 1.12× | 1.13× | +0.5% |
| m7-dml (`benchmarks/results/m9-opt2-controls-current-m7-dml.json`) / strict_checked_generated_unique_insert / NORMAL | 1.16× | 1.13× | -1.1% |
| m7-dml (`benchmarks/results/m9-opt2-controls-current-m7-dml.json`) / after_insert_trigger_audit / NORMAL | 1.11× | 0.95× | -10.3% |
| m7-dml (`benchmarks/results/m9-opt2-controls-current-m7-dml.json`) / indexed_update_same_rowid / NORMAL | 1.00× | 0.97× | -2.0% |
| m7-dml (`benchmarks/results/m9-opt2-controls-current-m7-dml.json`) / indexed_update_changed_rowid / NORMAL | 1.13× | 1.14× | -2.0% |
| m7-dml (`benchmarks/results/m9-opt2-controls-current-m7-dml.json`) / foreign_key_parent_lookup_insert / NORMAL | 0.94× | 0.95× | -1.0% |
| m7-dml (`benchmarks/results/m9-opt2-controls-current-m7-dml.json`) / indexed_update_interior_pages / NORMAL | 0.98× | 0.95× | -8.9% |
| m7-dml (`benchmarks/results/m9-opt2-controls-current-m7-dml.json`) / indexed_update_moving_rowids / NORMAL | 1.14× | 1.13× | -0.1% |
| m7-dml (`benchmarks/results/m9-opt2-controls-current-m7-dml.json`) / indexed_update_all_values_changed / NORMAL | 1.08× | 1.02× | -3.0% |
| m7-dml (`benchmarks/results/m9-opt2-controls-current-m7-dml.json`) / indexed_update_interior_all_values_changed / NORMAL | 1.20× | 1.18× | -1.9% |
| m7-dml (`benchmarks/results/m9-opt2-controls-current-m7-dml.json`) / update_with_unaffected_index / NORMAL | 1.24× | 1.17× | -4.4% |
| m7-maintenance (`benchmarks/results/m9-opt2-controls-current-m7-maintenance.json`) / blob_write_32_bytes_in_64k / NORMAL | 0.54× | 0.57× | +1.4% |
| m7-maintenance (`benchmarks/results/m9-opt2-controls-current-m7-maintenance.json`) / add_nullable_column_128_rows / NORMAL | 0.95× | 0.93× | -4.2% |
| m7-maintenance (`benchmarks/results/m9-opt2-controls-current-m7-maintenance.json`) / add_nullable_column_1000_rows / NORMAL | 0.80× | 0.80× | +2.2% |
| m7-maintenance (`benchmarks/results/m9-opt2-controls-current-m7-maintenance.json`) / create_index_with_two_existing_indexes / NORMAL | 1.03× | 1.07× | -52.5% |
| m7-maintenance (`benchmarks/results/m9-opt2-controls-current-m7-maintenance.json`) / create_index_shuffled_keys / NORMAL | 1.07× | 1.02× | +56.0% |
| sql (`benchmarks/results/m9-opt2-controls-current-sql.json`) / prepare_finalize / NORMAL | 1.10× | 1.01× | -1.7% |
| sql (`benchmarks/results/m9-opt2-controls-current-sql.json`) / prepared_primary_key_lookup / NORMAL | 1.00× | 1.06× | -2.7% |
| sql (`benchmarks/results/m9-opt2-controls-current-sql.json`) / batched_insert / NORMAL | 1.03× | 1.05× | +8.8% |
| sql (`benchmarks/results/m9-opt2-controls-current-sql.json`) / batched_insert / FULL | 1.17× | 1.06× | -5.6% |
| sql (`benchmarks/results/m9-opt2-controls-current-sql.json`) / single_insert_commits / NORMAL | 1.30× | 1.25× | -4.6% |
| sql (`benchmarks/results/m9-opt2-controls-current-sql.json`) / single_insert_commits / FULL | 1.11× | 1.09× | +4.7% |

## Remaining targets, in order

1. **JSON execution and paths.** Correlated cursor/wrapper/private-row allocations are
   removed, but each scan still parses its TEXT document and enters the generic query
   iterator pipeline. `JsonTableModule` constructs UTF-16 path strings and converts them
   for publication. Compare a private UTF-8 path stack and cursor-local parse capacity
   against SQLite's `JsonString`/`JsonParse`, proving retained columns never observe reuse.
2. **JSON mutation and merge patch.** Exact-sized copies improve simple edits, but multiple
   paths rebuild ancestors repeatedly. `Patch` also allocates member lists, node wrappers
   and decoded labels. SQLite's `jsonBlobEdit/jsonMergePatch` edits one private binary
   buffer. Explore that design with duplicate keys, header padding, errors and mutation
   order preserved; never mutate cached or caller-owned JSONB.
3. **JSONB construction.** Quoted intermediates are gone. Nested JSONB functions still
   render containers to text and parse back, as the current SQLite constructors do.
   Consider direct canonical emission only with byte-for-byte native wire checks,
   including JSON5, floating lexemes and nonminimal incoming headers.
4. **Formatting.** Integer and SQL-quote intermediates are removed. Printf still allocates
   its output writer and final copy; real formatting still produces exact decimal text
   plus UTF-8 conversion. A bounded stack/private output buffer is the next experiment.
   Do not substitute .NET floating formatting for SQLite's exact algorithm.
5. **Aggregates/windows and preparation.** JSON output is cheaper, but general aggregate
   operand dispatch, ordered-sort payload ownership and immutable window publication
   remain. Reuse private operand frames and capacity while preserving spill subtypes.
   Virtual-table AST/semantic planning still costs several native times; preparation
   and execution remain separate metrics.
6. **Date and earlier layers.** Date parsing remains about 1.6×; SQL modifier concatenation
   and numeric/scalar dispatch remain candidates. Wide records, short/opposite-endian
   conversion, owned B-tree scans, lock ownership and M8 complex queries retain their
   documented gaps. This pass does not relabel common cases as exceptions.

M10 API completion and M11 FTS4/FTS5/RTREE remain pending. No native SQLite production
fallback was introduced. These results cover the local warm macOS workload, not other
platforms, cold caches, concurrent throughput or power-loss durability certification.
