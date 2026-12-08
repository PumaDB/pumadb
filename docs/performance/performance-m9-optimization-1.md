# M9 performance optimization, pass 1

Updated 2026-10-16. Local macOS arm64 / Apple M4 Max / .NET 10 Release,
`DOTNET_TieredCompilation=0`, pinned SQLite 3.54.0. **3,078 tests pass, with no
failures or skips; Release builds with zero warnings/errors.** Grammar/Lemon,
function-catalog and runtime-catalog generation checks pass. Production native
imports remain OS/VFS services only.

The baseline is the completed M9 engine (`07ff913`), not an incomplete implementation
checkpoint. All original fixtures and ownership contracts are retained. This pass
reduces the largest date/traversal costs and scalar JSON conversion overhead;
the overall 1.2× objective remains open.

Every slowdown is **managed median / native median**. Managed-time changes compare
elapsed times directly, never divide slowdown ratios. Primary and repeat runs reverse
engine order. Native and managed samples alternate within each process (three warmups,
seven recorded pairs). Setup, validation and plan reporting are outside timing;
typed checksums and row counts are verified across resets. Managed allocation includes
owned output rows; native heap allocation is not measured.

## What changed and why

| Area | SQLite comparison and implemented change | Correctness coverage |
| --- | --- | --- |
| JSON table traversal | `json.c:jsonEachNext/jsonEachColumn` walk offsets and parent frames. Replaced recursive C# `yield` traversals with a bounded parent stack and delayed object-key decoding until KEY is requested. | Each/tree, text/binary, depth 1,000, empty containers, nested siblings, root paths, partial reset and retained outputs. |
| Virtual query execution | `wherecode.c` and `vdbe.c` bind cursor columns and consume private registers. Internal built-in queries now bind pure expressions once, remove enforced residual conjuncts and reuse private rows only for proven non-retaining consumers. | Correlated/outer joins, filters, DISTINCT, sorting with a 1 KiB budget, aggregates, windows, materialized CTEs and INSERT/CREATE-AS consumers. Application virtual-table guards remain in place. |
| Omission and ownership rules | Expressions still containing omitted predicates use the interpreter; outer-join omission semantics remain per-row. Retaining consumers keep owned arrays. | Complete virtual-table suite plus newly added join differential tests. |
| Date parsing/output | `date.c:parseDateOrTime/parseModifier/dateFunc/timeFunc/datetimeFunc` scan bytes and emit fixed fields. Parse SQL UTF-8 spans directly; use ASCII case comparison; emit fixed date/time fields into the final owned buffer. | Julian boundaries, negative years, normalization, modifier ordering, timezone/clock behavior, UTF-8/UTF-16, malformed input, long modifiers and embedded NUL. |
| strftime | `date.c:strftimeFunc` appends literal byte runs and fields to one buffer. A 128-byte stack buffer grows into checked private storage; integers write directly to UTF-8. | All specifiers, negative-year padding, long/grown output, malformed literal bytes, NULL/errors and length-limit recovery. Exact SQLite floating formatting remains for fractional/Julian/epoch fields. |
| Scalar JSON paths/dispatch | `json.c:jsonLookupStep` consumes UTF-8 paths. Removed function-name substrings and the path byte→string→substring→byte round trip from extraction, type/count and mutation. | Quoted/escaped/Unicode labels, UTF-16, embedded NUL, raw malformed UTF-8 key bytes, missing/invalid paths, mutation error ordering and nonminimal JSONB headers. |
| Preparation cleanup | A recursive delegate in the first binding implementation forced a captured frame onto the heap, even without virtual tables. A static traversal removes the extra 32 bytes per ordinary prepared query. | Final M8 preparation allocation matches baseline. Final paired timing and all previous control suites retained below. |
| Correctness repair found by new tests | `QueryRowLayout.Unpack` unconditionally accessed `Integer` on a NULL-extended rowid. Restore rowid zero with its NULL-extension flag before accessing payload columns. | Forced-sort outer-join GROUP BY differential tests for all four JSON modules. The faulty line predates this pass. |

## Evidence and reproduction

Final engine SHA-256: `335329ab1d46636804556445dff6c7b8ed53fbb57fc2568ed6af536d693dda56`.

Baseline engine SHA-256: `047713ef07496bf30472f2aea1f11c645c66432db01f37b1905b45d1ff245a90`.

The m9-optimization-1-manifest (`benchmarks/results/m9-optimization-1-manifest.json`) hashes 104 reports, archived binaries and build/test evidence. m9-opt1-verified-comparison-manifest (`benchmarks/results/m9-opt1-verified-comparison-manifest.json`), m9-opt1-verified-controls-manifest (`benchmarks/results/m9-opt1-verified-controls-manifest.json`) and m9-opt1-followups-manifest (`benchmarks/results/m9-opt1-followups-manifest.json`) record the commands and binary hashes. All final benchmark harness binaries are byte-identical to the completed M9 archive;
only `PumaDB.dll`/PDB were replaced. Binaries were frozen before timing. Tests, builds
and benchmarks ran serially; benchmark runs did not overlap edits or other benchmarks.

```sh
DOTNET_CLI_HOME=/tmp/pumadb-dotnet DOTNET_TieredCompilation=0 dotnet test tests/PumaDB.Tests -c Release --no-restore
python3 tools/run-m9-comparison.py
python3 tools/run-m8-controls.py --prefix m9-opt1-verified-controls --current artifacts/performance/m9-opt1-verified --baseline artifacts/performance/m9-final
python3 tools/render-m9-optimization.py
```

Archive the baseline before rebuilding, then copy its five harness directories to
the current archive and replace each engine DLL/PDB with the tested Release build.
The comparison script checks that SQL harness hashes match. Follow-up manifests
include the exact environment selectors for targeted repeats. Baseline and earlier
checkpoints are preserved, including initially flagged results.

## Implementation checkpoints

These first-pass changes are compared with the fresh completed-M9 baseline. They
are individual checkpoints, not the final repeat ranges in the next section.

| Checkpoint | Observation |
| --- | --- |
| Offset cursor | Small constant JSONB-each/tree SQL cases used 25–31% less managed time; correlated each/tree barely changed (−3%/−2%). Cursor traversal alone did not explain the large correlated gap. |
| Bound expressions/private rows | Correlated each/tree fell to 3.53×/2.21× native, with 56%/62% less managed time than the initial baseline. |
| Byte date parsing/direct date output | Parsing fell from 3.63× to 1.54×, with 58% less managed time; allocation fell from 2,923 to 384 KiB per execution. |
| strftime output buffer | Formatting fell to 1.09×, with 30% less managed time and allocation falling from 2,342 to 648.5 KiB. |
| JSON path spans | Final scalar text/binary extraction and JSONB mutation improved further; all final results and allocation figures are below. |
| Preparation review | Preserved the initial join flags and isolated builds; removed the unnecessary captured frame before the verified final runs. |

## All M9 execution scenarios

The correlated TEXT `json_each`, correlated JSONB `json_tree`, and tiny constant
TEXT-input `jsonb_each/tree` queries have different documents, row counts and selected
columns. Their ratios do not establish a controlled text-versus-binary speedup.
Small constant cases retain the original eight-execution batches and are timing-sensitive.

| Scenario | Baseline slowdown primary / repeat | Final slowdown primary / repeat | Managed-time change primary / repeat | KiB/execution baseline → final |
| --- | ---: | ---: | ---: | ---: |
| core_text | 1.01× / 1.06× | 1.01× / 0.99× | -6.0% / -3.9% | 192.0 → 192.0 |
| core_numeric | 1.03× / 1.11× | 1.13× / 1.15× | +8.9% / +5.5% | 0.0 → 0.0 |
| concat | 1.05× / 1.05× | 1.00× / 1.03× | -3.0% / -2.3% | 208.0 → 208.0 |
| unicode | 1.62× / 1.63× | 1.61× / 1.63× | -1.2% / -1.0% | 944.4 → 944.4 |
| format_integer | 2.22× / 2.22× | 2.26× / 2.29× | -1.6% / -1.5% | 1936.3 → 1936.3 |
| format_real | 2.35× / 2.37× | 2.39× / 2.42× | +0.7% / +3.6% | 1860.7 → 1860.7 |
| date_parse | 3.64× / 3.63× | 1.59× / 1.52× | -57.6% / -57.2% | 2923.0 → 384.0 |
| date_format | 1.58× / 1.64× | 1.10× / 1.12× | -30.5% / -32.2% | 2341.9 → 648.5 |
| date_diff | 1.19× / 1.18× | 1.16× / 1.24× | -1.9% / +0.3% | 0.9 → 0.7 |
| json_text_extract | 1.99× / 2.02× | 1.74× / 1.75× | -13.9% / -14.0% | 1176.5 → 456.5 |
| jsonb_extract | 1.95× / 2.06× | 1.49× / 1.51× | -25.8% / -23.9% | 992.0 → 272.0 |
| json_operators | 1.98× / 2.03× | 1.79× / 1.83× | -9.9% / -9.9% | 1496.5 → 1144.5 |
| json_construct | 2.57× / 2.52× | 2.33× / 2.39× | -7.5% / -6.0% | 3296.0 → 2992.0 |
| jsonb_construct | 3.20× / 3.15× | 3.06× / 3.06× | -2.1% / -3.0% | 3952.0 → 3648.0 |
| json_validate | 1.68× / 1.73× | 1.54× / 1.54× | -9.0% / -7.0% | 1160.5 → 648.5 |
| json5 | 1.26× / 1.39× | 1.22× / 1.22× | +2.4% / -13.0% | 0.6 → 0.6 |
| json_mutate | 2.56× / 2.55× | 2.30× / 2.31× | -8.9% / -8.5% | 4165.4 → 3285.4 |
| jsonb_mutate | 2.70× / 2.70× | 2.47× / 2.35× | -13.1% / -13.9% | 3465.9 → 2585.9 |
| json_patch | 2.81× / 2.85× | 2.74× / 2.73× | -3.5% / -6.7% | 3474.2 → 3330.2 |
| json_insert_array | 2.39× / 2.39× | 2.16× / 2.19× | -7.9% / -8.8% | 3892.1 → 3092.1 |
| json_pretty | 2.45× / 2.43× | 2.45× / 2.39× | +0.3% / -0.7% | 224.5 → 204.5 |
| json_aggregate | 2.28× / 2.29× | 2.31× / 2.29× | +0.9% / -0.8% | 5636.2 → 5636.2 |
| jsonb_aggregate | 2.37× / 2.41× | 2.39× / 2.34× | -0.0% / -1.3% | 5684.2 → 5684.2 |
| json_window | 2.47× / 2.44× | 2.51× / 2.52× | -4.9% / -0.7% | 147.8 → 147.8 |
| json_each | 7.94× / 8.03× | 3.42× / 3.52× | -56.3% / -55.6% | 390.1 → 232.2 |
| json_tree | 6.65× / 6.21× | 2.13× / 2.29× | -66.6% / -65.0% | 439.6 → 192.9 |
| jsonb_each | 3.52× / 3.48× | 2.78× / 2.86× | -13.8% / -13.0% | 6.3 → 5.2 |
| jsonb_tree | 3.06× / 2.98× | 2.33× / 2.29× | -34.1% / -25.8% | 9.9 → 6.2 |
| pragma_tables | 3.07× / 2.98× | 2.67× / 2.80× | -10.1% / -8.6% | 12.6 → 11.6 |
| pragma_indexes | 1.44× / 1.45× | 1.41× / 1.44× | -3.7% / -0.6% | 9.4 → 8.6 |

## All M9 preparation scenarios

Binding internal virtual-query operands adds a small preparation cost to reduce
execution work. Correlated each/tree preparation is +3.0–3.6%/+5.7–5.8%; those
workloads allocate an extra 648/960 bytes per prepare. This tradeoff is explicit,
not a claim that every metric improved. No final M8/M9 preparation or execution
case increased above 10% in either paired run.

| Scenario | Baseline slowdown primary / repeat | Final slowdown primary / repeat | Managed-time change primary / repeat | KiB/prepare baseline → final |
| --- | ---: | ---: | ---: | ---: |
| core_text | 4.06× / 3.98× | 3.99× / 4.03× | -1.9% / +1.3% | 9.07 → 9.07 |
| core_numeric | 4.04× / 3.95× | 3.81× / 3.88× | -4.8% / -2.7% | 8.66 → 8.66 |
| concat | 2.88× / 2.98× | 2.83× / 2.90× | -0.9% / -1.4% | 4.88 → 4.88 |
| unicode | 3.96× / 4.16× | 3.89× / 3.88× | -0.9% / -8.2% | 9.18 → 9.18 |
| format_integer | 2.98× / 3.16× | 2.96× / 2.93× | -4.0% / -6.3% | 4.72 → 4.72 |
| format_real | 2.62× / 2.74× | 2.74× / 2.64× | -0.8% / +0.2% | 5.16 → 5.16 |
| date_parse | 2.78× / 2.84× | 2.83× / 2.70× | -4.5% / -4.2% | 7.73 → 7.73 |
| date_format | 2.44× / 2.54× | 2.52× / 2.50× | +1.3% / +1.7% | 5.81 → 5.81 |
| date_diff | 2.82× / 2.92× | 3.14× / 2.93× | +6.7% / +1.2% | 6.77 → 6.77 |
| json_text_extract | 3.24× / 3.37× | 3.28× / 3.19× | -0.1% / -1.1% | 5.66 → 5.66 |
| jsonb_extract | 3.36× / 3.38× | 3.32× / 3.15× | -2.5% / +8.5% | 5.68 → 5.68 |
| json_operators | 2.21× / 2.33× | 2.24× / 2.24× | -1.0% / -2.4% | 4.78 → 4.78 |
| json_construct | 3.13× / 3.19× | 3.29× / 3.15× | +2.4% / -3.7% | 6.71 → 6.71 |
| jsonb_construct | 3.03× / 3.16× | 3.09× / 3.07× | +1.7% / -2.8% | 6.09 → 6.09 |
| json_validate | 3.99× / 4.12× | 3.95× / 3.89× | +0.9% / -0.9% | 6.56 → 6.56 |
| json5 | 2.93× / 2.89× | 2.85× / 2.78× | -0.6% / -1.0% | 6.42 → 6.42 |
| json_mutate | 3.47× / 3.49× | 3.53× / 3.46× | -0.1% / -1.4% | 6.44 → 6.44 |
| jsonb_mutate | 3.48× / 3.45× | 3.36× / 3.36× | -3.4% / -4.7% | 6.51 → 6.51 |
| json_patch | 3.03× / 3.06× | 3.11× / 2.92× | -2.3% / -2.8% | 4.56 → 4.56 |
| json_insert_array | 3.52× / 3.38× | 3.48× / 3.60× | -8.1% / +5.8% | 6.33 → 6.33 |
| json_pretty | 5.30× / 5.47× | 5.35× / 5.31× | -0.6% / +1.7% | 8.73 → 8.73 |
| json_aggregate | 2.79× / 2.80× | 2.82× / 2.76× | -1.5% / +1.1% | 8.39 → 8.39 |
| jsonb_aggregate | 2.97× / 2.74× | 2.78× / 2.72× | -4.3% / +0.1% | 8.42 → 8.42 |
| json_window | 1.72× / 1.68× | 1.70× / 1.71× | -3.5% / -1.7% | 7.46 → 7.46 |
| json_each | 12.22× / 12.79× | 12.79× / 13.04× | +3.0% / +3.6% | 25.51 → 26.15 |
| json_tree | 11.15× / 10.80× | 11.34× / 11.37× | +5.7% / +5.8% | 23.35 → 24.28 |
| jsonb_each | 5.42× / 5.17× | 5.44× / 5.39× | +3.1% / +2.8% | 7.59 → 7.80 |
| jsonb_tree | 5.22× / 5.55× | 5.45× / 5.20× | +3.9% / -2.9% | 7.59 → 7.80 |
| pragma_tables | 3.33× / 3.22× | 3.46× / 3.50× | +2.7% / +5.0% | 6.97 → 7.38 |
| pragma_indexes | 4.22× / 4.29× | 4.40× / 4.20× | +4.2% / +0.7% | 8.77 → 8.98 |

## All M8 query controls

| Scenario / phase | Baseline slowdown primary / repeat | Final slowdown primary / repeat | Managed-time change primary / repeat |
| --- | ---: | ---: | ---: |
| scan / prepare | 1.67× / 1.66× | 1.68× / 1.64× | +0.8% / -3.3% |
| scan / execute | 0.70× / 0.71× | 0.72× / 0.72× | +1.1% / +0.2% |
| aggregate / prepare | 3.10× / 3.17× | 3.15× / 3.18× | +2.6% / -2.5% |
| aggregate / execute | 4.61× / 4.46× | 4.58× / 4.26× | +1.7% / -2.6% |
| sort_top100 / prepare | 2.09× / 2.10× | 2.16× / 2.10× | +0.3% / -2.0% |
| sort_top100 / execute | 2.61× / 2.58× | 2.67× / 2.53× | +3.8% / -2.8% |
| join / prepare | 11.18× / 11.07× | 11.13× / 11.17× | +2.0% / -0.7% |
| join / execute | 3.08× / 2.73× | 2.92× / 2.80× | -4.8% / +0.2% |
| left_join / prepare | 5.29× / 5.67× | 5.31× / 5.73× | +1.4% / +1.6% |
| left_join / execute | 4.52× / 4.41× | 4.42× / 4.34× | +3.6% / +0.6% |
| full_join / prepare | 4.22× / 4.27× | 4.37× / 4.26× | +3.1% / -0.8% |
| full_join / execute | 1.60× / 1.56× | 1.57× / 1.57× | -2.8% / -0.0% |
| distinct_collation / prepare | 2.17× / 2.14× | 2.19× / 2.09× | +1.1% / +0.4% |
| distinct_collation / execute | 1.06× / 0.98× | 1.01× / 0.96× | -3.4% / -0.9% |
| covering_range / prepare | 3.65× / 3.55× | 3.74× / 3.65× | +4.8% / -1.3% |
| covering_range / execute | 2.22× / 2.26× | 2.37× / 2.14× | +3.4% / -3.1% |
| expression_index / prepare | 3.80× / 3.61× | 3.71× / 3.67× | -1.6% / -0.0% |
| expression_index / execute | 2.17× / 2.18× | 2.30× / 2.06× | +7.3% / -4.2% |
| partial_index / prepare | 3.82× / 3.85× | 3.87× / 3.80× | -1.0% / -1.4% |
| partial_index / execute | 3.08× / 2.64× | 2.86× / 2.52× | -5.3% / -1.7% |
| or_in / prepare | 3.54× / 3.68× | 3.75× / 3.56× | +2.5% / -2.1% |
| or_in / execute | 3.53× / 3.45× | 3.49× / 3.38× | -0.9% / -0.6% |
| correlated_subquery / prepare | 4.12× / 4.20× | 4.09× / 4.06× | -2.1% / -1.0% |
| correlated_subquery / execute | 4.66× / 4.49× | 5.00× / 4.96× | +1.7% / +3.5% |
| derived_table / prepare | 3.42× / 3.27× | 3.48× / 3.47× | -0.5% / +0.6% |
| derived_table / execute | 5.27× / 5.64× | 5.41× / 5.15× | +0.7% / -5.1% |
| union_all / prepare | 4.74× / 4.56× | 4.55× / 4.16× | -4.4% / -6.7% |
| union_all / execute | 3.02× / 2.86× | 2.91× / 3.01× | +0.7% / +2.7% |
| intersect / prepare | 2.78× / 2.78× | 2.77× / 2.72× | +0.9% / -0.6% |
| intersect / execute | 0.55× / 0.52× | 0.54× / 0.52× | -2.0% / +0.5% |
| cte_materialized / prepare | 4.01× / 4.15× | 4.12× / 4.13× | +1.3% / -0.7% |
| cte_materialized / execute | 4.11× / 4.24× | 4.21× / 4.30× | +2.6% / +1.3% |
| recursive_cte / prepare | 3.74× / 3.36× | 3.53× / 3.50× | -6.1% / +2.8% |
| recursive_cte / execute | 1.61× / 1.52× | 1.59× / 1.52× | -0.3% / -2.1% |
| window_rank / prepare | 1.43× / 1.49× | 1.49× / 1.48× | +0.5% / -0.1% |
| window_rank / execute | 1.85× / 1.84× | 1.86× / 1.80× | -1.4% / -0.7% |
| window_frame / prepare | 1.69× / 1.71× | 1.74× / 1.71× | -0.3% / -0.4% |
| window_frame / execute | 1.31× / 1.30× | 1.33× / 1.28× | -0.2% / -2.0% |

## Regression investigations

The initial review archive is `m9-opt1-final`; the final checked archive is
`m9-opt1-verified`. Do not confuse their hashes or discard the initial flags.

| Flag | Follow-up and disposition |
| --- | --- |
| Initial M8 join preparation +12.4%/+10.2% | Isolated baseline/cursor/query/final comparison measured +1.5% for the same final archive. The captured frame still added 32 bytes; remove it independently of timing noise. Verified final join preparation is +2.0%/−0.7%, with identical allocation. Do not attribute the full timing fluctuation to 32 bytes. |
| Initial left-join/distinct preparation and UNION ALL execution | Initially +11.3%/+7.1%, +15.3%/+0.2%, and −3.7%/+23.4%. No verified final M8 case exceeds +10%. Complete primary/repeat rows above retain the actual changes. |
| Initial JSONB aggregate / json_tree / PRAGMA-table preparation | Initially +12.5%/+3.0%, +10.7%/+7.9%, +11.6%/+6.3%. The final binding traversal removes delegate allocations. Final complete preparation table above shows the remaining costs. |
| Initial control BLOB affinity / quoted SQL tail | Initially +10.0%/+11.1% respectively. Neither increases above 10% in the verified full control run; SQL/tail ownership and all original bytes remain unchanged. |
| Final packed-header encoding +11.7% | Focused original representative-varint fixture repeats at −4.4%/−7.2% managed time; ratios 1.54×/1.51×. No codec implementation changed. |
| Follow-up original 6/7-byte decoding +13.1% | Reverse-order repeat is −2.8%; retain both reports. |
| Final FULL 3,000 commits +10.4% | Native time rises +10.6% in the same comparison; slowdown is effectively unchanged (1.135× → 1.133×). Reversed-order follow-up is +2.4% managed time; current ratio 1.22×. This is I/O variation, not evidence of a storage improvement. |

All flagged scenarios have follow-up evidence; no increase above 10% persists in
the final paired/focused checks. This is a finite warm benchmark assessment, not a
claim of zero variation, equal preparation cost, or universal non-regression.

## All original M1–M7 controls

Native-owned diagnostics remain separate from original ownership contracts.
FULL native-default and conservative PSOW references remain separate. These 179
rows use the verified final engine, including the flags discussed above.

| Report / scenario | Baseline native slowdown | Final native slowdown | Managed-time change |
| --- | ---: | ---: | ---: |
| m1-codecs-checksums (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-checksums.json`) / wal_checksum_8_little_endian | 1.35× | 1.34× | -0.5% |
| m1-codecs-checksums (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-checksums.json`) / wal_checksum_8_big_endian | 1.35× | 1.34× | -0.5% |
| m1-codecs-checksums (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-checksums.json`) / wal_checksum_24_little_endian | 1.11× | 1.11× | -0.1% |
| m1-codecs-checksums (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-checksums.json`) / wal_checksum_24_big_endian | 1.11× | 1.11× | -0.3% |
| m1-codecs-checksums (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-checksums.json`) / wal_checksum_40_little_endian | 1.00× | 1.01× | +0.8% |
| m1-codecs-checksums (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-checksums.json`) / wal_checksum_40_big_endian | 1.00× | 1.01× | +1.5% |
| m1-codecs-checksums (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-checksums.json`) / wal_checksum_512_little_endian | 1.03× | 1.04× | +0.4% |
| m1-codecs-checksums (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-checksums.json`) / wal_checksum_512_big_endian | 0.76× | 0.77× | +0.4% |
| m1-codecs-checksums (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-checksums.json`) / wal_checksum_4096_little_endian | 1.00× | 1.01× | +0.6% |
| m1-codecs-checksums (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-checksums.json`) / wal_checksum_4096_big_endian | 0.75× | 0.74× | +0.1% |
| m1-codecs-checksums (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-checksums.json`) / wal_checksum_65536_little_endian | 1.00× | 1.00× | +0.2% |
| m1-codecs-checksums (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-checksums.json`) / wal_checksum_65536_big_endian | 0.73× | 0.73× | -0.4% |
| m1-codecs-comparisons (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-comparisons.json`) / mixed_storage_class_compare | 1.17× | 1.31× | +2.7% |
| m1-codecs-records (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-records.json`) / record_numeric_row_encode_owned | 0.54× | 0.55× | -0.3% |
| m1-codecs-records (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-records.json`) / record_numeric_row_decode_owned | 0.71× | 0.71× | -2.2% |
| m1-codecs-records (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-records.json`) / record_text_blob_row_encode_owned | 0.56× | 0.54× | +0.3% |
| m1-codecs-records (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-records.json`) / record_text_blob_row_decode_owned | 0.51× | 0.48× | -2.0% |
| m1-codecs-records (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-records.json`) / record_wide_header_encode_owned | 0.82× | 0.82× | -1.3% |
| m1-codecs-records (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-records.json`) / record_wide_header_decode_owned | 0.92× | 0.92× | -0.4% |
| m1-codecs-records (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-records.json`) / record_wide_numeric_encode_owned | 2.18× | 2.01× | -5.2% |
| m1-codecs-records (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-records.json`) / record_wide_numeric_decode_owned | 1.00× | 0.99× | -1.1% |
| m1-codecs-records (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-records.json`) / record_wide_alternating_nulls_encode_owned | 2.21× | 2.03× | -7.4% |
| m1-codecs-records (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-records.json`) / record_wide_alternating_nulls_decode_owned | 0.89× | 0.83× | -6.2% |
| m1-codecs-records (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-records.json`) / record_wide_mixed_numeric_encode_owned | 1.86× | 1.86× | -1.1% |
| m1-codecs-records (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-records.json`) / record_wide_mixed_numeric_decode_owned | 1.02× | 1.02× | +0.8% |
| m1-codecs-records (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-records.json`) / record_wide_all_nulls_encode_owned | 0.81× | 0.73× | -2.8% |
| m1-codecs-records (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-records.json`) / record_wide_all_nulls_decode_owned | 0.68× | 0.70× | -0.4% |
| m1-codecs-records (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-records.json`) / record_wide_constants_encode_owned | 1.77× | 1.81× | -0.3% |
| m1-codecs-records (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-records.json`) / record_wide_constants_decode_owned | 0.85× | 0.84× | +0.3% |
| m1-codecs-representative (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-representative.json`) / original_6_7_byte_encode | 0.50× | 0.38× | -0.5% |
| m1-codecs-representative (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-representative.json`) / original_6_7_byte_decode | 1.48× | 1.39× | -4.7% |
| m1-codecs-representative (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-representative.json`) / original_6_7_byte_encode_decode | 0.47× | 0.48× | -1.0% |
| m1-codecs-representative (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-representative.json`) / mixed_1_9_byte_encode | 0.69× | 0.71× | +0.2% |
| m1-codecs-representative (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-representative.json`) / mixed_1_9_byte_decode | 1.48× | 1.61× | +7.2% |
| m1-codecs-representative (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-representative.json`) / mixed_1_9_byte_encode_decode | 0.59× | 0.59× | +0.2% |
| m1-codecs-representative (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-representative.json`) / packed_record_header_encode | 1.51× | 1.60× | +11.7% |
| m1-codecs-representative (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-representative.json`) / packed_record_header_decode | 2.65× | 2.66× | -3.8% |
| m1-codecs-representative (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-representative.json`) / packed_record_header_encode_decode | 1.82× | 1.70× | -1.5% |
| m1-codecs-representative (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-representative.json`) / exact_span_page_edge_encode | 0.70× | 0.72× | -0.5% |
| m1-codecs-representative (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-representative.json`) / exact_span_page_edge_decode | 1.90× | 2.10× | +7.9% |
| m1-codecs-representative (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-representative.json`) / exact_span_page_edge_encode_decode | 0.60× | 0.62× | +3.1% |
| m1-codecs-values (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-values.json`) / decimal_affinity_utf8 | 1.14× | 1.06× | -5.8% |
| m1-codecs-values (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-values.json`) / decimal_affinity_utf16le | 1.19× | 1.02× | -7.0% |
| m1-codecs-values (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-values.json`) / integer_affinity_utf8 | 0.81× | 0.77× | -5.3% |
| m1-codecs-values (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-values.json`) / integer_affinity_utf16le | 1.11× | 1.09× | -1.7% |
| m1-codecs-values (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-values.json`) / text_utf8_to_utf16le | 1.02× | 1.04× | +1.3% |
| m1-codecs-values (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-values.json`) / text_utf16le_to_utf8 | 1.01× | 0.95× | -3.2% |
| m1-codecs-values (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-values.json`) / text_utf16le_ascii_to_utf8 | 0.63× | 0.61× | -1.6% |
| m1-codecs-values (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-values.json`) / text_utf16le_short_to_utf8 | 1.71× | 1.53× | -3.1% |
| m1-codecs-values (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-values.json`) / text_utf16le_dense_to_utf8 | 1.08× | 1.09× | +0.6% |
| m1-codecs-values (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-values.json`) / text_utf16be_to_utf8 | 1.22× | 1.23× | +1.6% |
| m1-codecs-values (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-values.json`) / text_utf16be_short_to_utf8 | 1.60× | 1.59× | +2.1% |
| m1-codecs-values (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-values.json`) / text_utf16be_ascii_to_utf8 | 0.83× | 0.86× | +4.0% |
| m1-codecs-values (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-values.json`) / text_utf16be_dense_to_utf8 | 1.35× | 1.33× | -0.1% |
| m1-codecs-values (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-values.json`) / text_utf16be_long_to_utf8 | 1.04× | 1.02× | -1.3% |
| m1-codecs-values (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-values.json`) / declared_affinity | 0.46× | 0.46× | -0.9% |
| m1-codecs-values (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-values.json`) / declared_affinity_integer | 0.78× | 0.87× | +0.0% |
| m1-codecs-values (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-values.json`) / declared_affinity_text | 0.99× | 0.92× | -0.0% |
| m1-codecs-values (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-values.json`) / declared_affinity_varchar | 0.75× | 0.72× | -2.7% |
| m1-codecs-values (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-values.json`) / declared_affinity_blob | 0.91× | 0.91× | +0.0% |
| m1-codecs-values (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-values.json`) / declared_affinity_real | 0.79× | 0.79× | +0.1% |
| m1-codecs-values (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-values.json`) / declared_affinity_numeric | 0.94× | 0.88× | +0.4% |
| m1-codecs-values (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-values.json`) / declared_affinity_late_int | 0.43× | 0.45× | +0.2% |
| m1-codecs-values (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-values.json`) / decimal_signed_utf8 | 1.11× | 1.13× | -1.1% |
| m1-codecs-values (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-values.json`) / decimal_whitespace_utf8 | 1.13× | 1.13× | +0.9% |
| m1-codecs-values (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-values.json`) / decimal_exponent_utf8 | 1.12× | 1.15× | +2.3% |
| m1-codecs-values (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-values.json`) / integer_boundary_utf8 | 0.99× | 0.96× | -2.5% |
| m1-codecs-values (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs-values.json`) / decimal_long_utf8 | 0.71× | 0.69× | -3.1% |
| m1-codecs (`benchmarks/results/m9-opt1-verified-controls-current-m1-codecs.json`) / varint_encode_decode | 0.54× | 0.54× | +0.1% |
| m2-vfs (`benchmarks/results/m9-opt1-verified-controls-current-m2-vfs.json`) / warm_pread_4096 | 1.02× | 1.01× | +0.4% |
| m2-vfs (`benchmarks/results/m9-opt1-verified-controls-current-m2-vfs.json`) / warm_pwrite_4096 | 1.02× | 1.03× | +1.3% |
| m2-vfs (`benchmarks/results/m9-opt1-verified-controls-current-m2-vfs.json`) / file_length | 1.06× | 1.04× | +0.6% |
| m2-vfs (`benchmarks/results/m9-opt1-verified-controls-current-m2-vfs.json`) / shared_lock_unlock | 1.09× | 1.09× | +0.3% |
| m2-vfs (`benchmarks/results/m9-opt1-verified-controls-current-m2-vfs.json`) / already_held_shared_lock | 2.25× | 2.25× | +0.1% |
| m2-vfs (`benchmarks/results/m9-opt1-verified-controls-current-m2-vfs.json`) / shared_owner_churn | 48.23× | 56.84× | +0.3% |
| m2-vfs (`benchmarks/results/m9-opt1-verified-controls-current-m2-vfs.json`) / canonical_path_has_moved | 1.01× | 1.01× | -1.3% |
| m2-vfs (`benchmarks/results/m9-opt1-verified-controls-current-m2-vfs.json`) / database_already_held_shared_lock | 1.99× | 2.00× | +0.1% |
| m2-vfs (`benchmarks/results/m9-opt1-verified-controls-current-m2-vfs.json`) / database_shared_owner_churn | 2.16× | 2.30× | +1.5% |
| m2-vfs (`benchmarks/results/m9-opt1-verified-controls-current-m2-vfs.json`) / database_shared_lock_unlock | 1.08× | 1.08× | -1.0% |
| m3-pager (`benchmarks/results/m9-opt1-verified-controls-current-m3-pager.json`) / hot_16_pages / native-default | 2.02× | 1.97× | +9.6% |
| m3-pager (`benchmarks/results/m9-opt1-verified-controls-current-m3-pager.json`) / cyclic_64_pages_cache_8 / native-default | 1.07× | 1.11× | +3.4% |
| m3-pager (`benchmarks/results/m9-opt1-verified-controls-current-m3-pager.json`) / hot_16_pages_copy_range / native-default | 0.96× | 1.01× | +3.9% |
| m3-pager (`benchmarks/results/m9-opt1-verified-controls-current-m3-pager.json`) / cyclic_64_pages_cache_8_copy_range / native-default | 1.05× | 1.09× | +3.5% |
| m3-pager (`benchmarks/results/m9-opt1-verified-controls-current-m3-pager.json`) / batch_16_pages / NORMAL / native-default | 0.95× | 0.94× | +0.4% |
| m3-pager (`benchmarks/results/m9-opt1-verified-controls-current-m3-pager.json`) / growing_wal_300_commits / NORMAL / native-default | 1.32× | 1.32× | -0.9% |
| m3-pager (`benchmarks/results/m9-opt1-verified-controls-current-m3-pager.json`) / growing_wal_3000_commits / NORMAL / native-default | 1.32× | 1.33× | +2.1% |
| m3-pager (`benchmarks/results/m9-opt1-verified-controls-current-m3-pager.json`) / batch_16_pages / FULL / native-default | 0.96× | 0.97× | -1.2% |
| m3-pager (`benchmarks/results/m9-opt1-verified-controls-current-m3-pager.json`) / growing_wal_300_commits / FULL / native-default | 1.17× | 1.07× | -0.4% |
| m3-pager (`benchmarks/results/m9-opt1-verified-controls-current-m3-pager.json`) / growing_wal_3000_commits / FULL / native-default | 1.14× | 1.13× | +10.4% |
| m3-pager (`benchmarks/results/m9-opt1-verified-controls-current-m3-pager.json`) / batch_16_pages / FULL / conservative-psow-0 | 0.95× | 0.92× | +0.9% |
| m3-pager (`benchmarks/results/m9-opt1-verified-controls-current-m3-pager.json`) / growing_wal_300_commits / FULL / conservative-psow-0 | 1.06× | 1.07× | +4.7% |
| m3-pager (`benchmarks/results/m9-opt1-verified-controls-current-m3-pager.json`) / growing_wal_3000_commits / FULL / conservative-psow-0 | 1.05× | 1.06× | +0.1% |
| m4-btree (`benchmarks/results/m9-opt1-verified-controls-current-m4-btree.json`) / insert_3000_single_transaction / NORMAL | 1.01× | 0.97× | -2.6% |
| m4-btree (`benchmarks/results/m9-opt1-verified-controls-current-m4-btree.json`) / insert_3000_single_transaction / FULL | 1.02× | 1.00× | -5.1% |
| m4-btree (`benchmarks/results/m9-opt1-verified-controls-current-m4-btree.json`) / rowid_random_seek_copy_payload | 1.30× | 1.34× | -2.5% |
| m4-btree (`benchmarks/results/m9-opt1-verified-controls-current-m4-btree.json`) / cursor_scan_copy_payload | 1.69× | 1.59× | -4.1% |
| m4-btree (`benchmarks/results/m9-opt1-verified-controls-current-m4-btree.json`) / rowid_random_seek_owned_native_control | 0.98× | 1.00× | +1.6% |
| m4-btree (`benchmarks/results/m9-opt1-verified-controls-current-m4-btree.json`) / cursor_scan_owned_native_control | 0.72× | 0.62× | -12.7% |
| m4-indexes-owned (`benchmarks/results/m9-opt1-verified-controls-current-m4-indexes-owned.json`) / integer_index_owned_native_control | 1.11× | 1.13× | +0.0% |
| m4-indexes (`benchmarks/results/m9-opt1-verified-controls-current-m4-indexes.json`) / integer_index_random_prefix_seek_copy_record | 1.43× | 1.38× | +2.0% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / aliased_expression / held_read / string | 1.10× | 1.09× | -0.8% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / aliased_expression / held_read / preencoded_utf8 | 1.16× | 1.10× | -5.2% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / aliased_expression / autocommit / string | 1.04× | 1.09× | -2.0% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / aliased_expression / autocommit / preencoded_utf8 | 1.14× | 1.13× | -3.2% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / unaliased_expression / held_read / string | 1.10× | 1.05× | -4.0% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / unaliased_expression / held_read / preencoded_utf8 | 1.07× | 1.07× | -0.2% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / unaliased_expression / autocommit / string | 1.07× | 1.07× | -2.5% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / unaliased_expression / autocommit / preencoded_utf8 | 1.14× | 1.16× | -1.7% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / table_point_query / held_read / string | 1.62× | 1.61× | -1.5% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / table_point_query / held_read / preencoded_utf8 | 1.60× | 1.60× | -0.5% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / table_point_query / autocommit / string | 1.62× | 1.57× | -2.7% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / table_point_query / autocommit / preencoded_utf8 | 1.61× | 1.60× | -0.3% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / wide_projection_16 / held_read / string | 1.40× | 1.34× | -2.8% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / wide_projection_16 / held_read / preencoded_utf8 | 1.40× | 1.39× | -1.9% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / wide_projection_16 / autocommit / string | 1.37× | 1.38× | -1.4% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / wide_projection_16 / autocommit / preencoded_utf8 | 1.38× | 1.39× | -1.5% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / named_projection_16 / held_read / string | 1.31× | 1.30× | -2.4% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / named_projection_16 / held_read / preencoded_utf8 | 1.33× | 1.30× | +0.2% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / named_projection_16 / autocommit / string | 1.29× | 1.28× | +1.1% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / named_projection_16 / autocommit / preencoded_utf8 | 1.28× | 1.31× | +1.9% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / named_projection_64 / held_read / string | 0.61× | 0.63× | +1.8% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / named_projection_64 / held_read / preencoded_utf8 | 0.62× | 0.62× | +1.9% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / named_projection_64 / autocommit / string | 0.61× | 0.63× | +1.1% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / named_projection_64 / autocommit / preencoded_utf8 | 0.62× | 0.62× | -0.7% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / table_query_24_indexes / held_read / string | 1.45× | 1.48× | -2.5% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / table_query_24_indexes / held_read / preencoded_utf8 | 1.39× | 1.43× | -1.6% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / table_query_24_indexes / autocommit / string | 1.28× | 1.30× | -0.9% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / table_query_24_indexes / autocommit / preencoded_utf8 | 1.38× | 1.32× | -0.4% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / first_statement_long_tail / held_read / string | 1.38× | 1.41× | -1.2% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / first_statement_long_tail / held_read / preencoded_utf8 | 2.65× | 2.70× | +0.8% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / first_statement_long_tail / autocommit / string | 1.38× | 1.52× | +7.7% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / first_statement_long_tail / autocommit / preencoded_utf8 | 2.61× | 2.61× | -1.4% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / first_statement_late_unicode_tail / held_read / string | 1.37× | 1.41× | -1.5% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / first_statement_late_unicode_tail / held_read / preencoded_utf8 | 2.64× | 2.12× | -22.7% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / first_statement_late_unicode_tail / autocommit / string | 1.42× | 1.45× | -0.5% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / first_statement_late_unicode_tail / autocommit / preencoded_utf8 | 2.64× | 2.73× | -2.1% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / first_statement_long_tail_read_sql / held_read / string | 1.53× | 1.44× | -9.4% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / first_statement_long_tail_read_sql / held_read / preencoded_utf8 | 2.76× | 2.80× | +0.1% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / first_statement_long_tail_read_sql / autocommit / string | 1.41× | 1.46× | +0.1% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / first_statement_long_tail_read_sql / autocommit / preencoded_utf8 | 2.66× | 2.73× | -0.4% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / first_statement_quoted_semicolon_tail / held_read / string | 1.64× | 1.66× | -2.1% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / first_statement_quoted_semicolon_tail / held_read / preencoded_utf8 | 3.45× | 3.45× | -0.8% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / first_statement_quoted_semicolon_tail / autocommit / string | 1.65× | 1.68× | +0.9% |
| m5-prepare (`benchmarks/results/m9-opt1-verified-controls-current-m5-prepare.json`) / first_statement_quoted_semicolon_tail / autocommit / preencoded_utf8 | 3.44× | 3.43× | -1.4% |
| m6-execution (`benchmarks/results/m9-opt1-verified-controls-current-m6-execution.json`) / prepared_expression_held_read | 1.03× | 1.00× | -3.5% |
| m6-execution (`benchmarks/results/m9-opt1-verified-controls-current-m6-execution.json`) / prepared_expression_autocommit | 1.08× | 1.03× | -1.6% |
| m6-execution (`benchmarks/results/m9-opt1-verified-controls-current-m6-execution.json`) / prepared_primary_key_lookup | 1.08× | 1.09× | +3.5% |
| m6-execution (`benchmarks/results/m9-opt1-verified-controls-current-m6-execution.json`) / prepared_narrow_scan_ordered | 1.00× | 0.98× | +1.0% |
| m6-execution (`benchmarks/results/m9-opt1-verified-controls-current-m6-execution.json`) / prepared_narrow_scan_unordered | 1.04× | 0.98× | -1.1% |
| m6-execution (`benchmarks/results/m9-opt1-verified-controls-current-m6-execution.json`) / prepared_wide_projection_scan_unordered | 0.59× | 0.59× | +2.0% |
| m6-execution (`benchmarks/results/m9-opt1-verified-controls-current-m6-execution.json`) / sparse_parameter_name_and_index | 0.33× | 0.29× | +2.1% |
| m7-dml-long (`benchmarks/results/m9-opt1-verified-controls-current-m7-dml-long.json`) / indexed_update_same_rowid / NORMAL | 1.00× | 1.01× | -0.3% |
| m7-dml-long (`benchmarks/results/m9-opt1-verified-controls-current-m7-dml-long.json`) / indexed_update_changed_rowid / NORMAL | 1.13× | 1.14× | -0.2% |
| m7-dml-long (`benchmarks/results/m9-opt1-verified-controls-current-m7-dml-long.json`) / indexed_update_interior_pages / NORMAL | 1.03× | 1.01× | -0.8% |
| m7-dml-long (`benchmarks/results/m9-opt1-verified-controls-current-m7-dml-long.json`) / indexed_update_moving_rowids / NORMAL | 1.00× | 1.00× | -0.1% |
| m7-dml-long (`benchmarks/results/m9-opt1-verified-controls-current-m7-dml-long.json`) / indexed_update_all_values_changed / NORMAL | 1.02× | 1.01× | +0.2% |
| m7-dml-long (`benchmarks/results/m9-opt1-verified-controls-current-m7-dml-long.json`) / indexed_update_interior_all_values_changed / NORMAL | 1.07× | 1.05× | -0.5% |
| m7-dml-long (`benchmarks/results/m9-opt1-verified-controls-current-m7-dml-long.json`) / update_with_unaffected_index / NORMAL | 1.12× | 1.12× | +0.1% |
| m7-dml (`benchmarks/results/m9-opt1-verified-controls-current-m7-dml.json`) / strict_checked_generated_unique_insert / NORMAL | 1.18× | 1.21× | -1.0% |
| m7-dml (`benchmarks/results/m9-opt1-verified-controls-current-m7-dml.json`) / after_insert_trigger_audit / NORMAL | 1.00× | 1.00× | +3.4% |
| m7-dml (`benchmarks/results/m9-opt1-verified-controls-current-m7-dml.json`) / indexed_update_same_rowid / NORMAL | 0.98× | 0.97× | +0.9% |
| m7-dml (`benchmarks/results/m9-opt1-verified-controls-current-m7-dml.json`) / indexed_update_changed_rowid / NORMAL | 1.13× | 1.14× | +0.8% |
| m7-dml (`benchmarks/results/m9-opt1-verified-controls-current-m7-dml.json`) / foreign_key_parent_lookup_insert / NORMAL | 0.92× | 0.94× | -0.2% |
| m7-dml (`benchmarks/results/m9-opt1-verified-controls-current-m7-dml.json`) / indexed_update_interior_pages / NORMAL | 0.89× | 0.93× | +3.0% |
| m7-dml (`benchmarks/results/m9-opt1-verified-controls-current-m7-dml.json`) / indexed_update_moving_rowids / NORMAL | 1.14× | 1.14× | +0.4% |
| m7-dml (`benchmarks/results/m9-opt1-verified-controls-current-m7-dml.json`) / indexed_update_all_values_changed / NORMAL | 1.01× | 1.05× | +1.8% |
| m7-dml (`benchmarks/results/m9-opt1-verified-controls-current-m7-dml.json`) / indexed_update_interior_all_values_changed / NORMAL | 1.17× | 1.23× | -0.3% |
| m7-dml (`benchmarks/results/m9-opt1-verified-controls-current-m7-dml.json`) / update_with_unaffected_index / NORMAL | 1.18× | 1.20× | +3.1% |
| m7-maintenance (`benchmarks/results/m9-opt1-verified-controls-current-m7-maintenance.json`) / blob_write_32_bytes_in_64k / NORMAL | 0.57× | 0.57× | -0.5% |
| m7-maintenance (`benchmarks/results/m9-opt1-verified-controls-current-m7-maintenance.json`) / add_nullable_column_128_rows / NORMAL | 0.94× | 0.93× | -2.5% |
| m7-maintenance (`benchmarks/results/m9-opt1-verified-controls-current-m7-maintenance.json`) / add_nullable_column_1000_rows / NORMAL | 0.85× | 0.83× | -2.1% |
| m7-maintenance (`benchmarks/results/m9-opt1-verified-controls-current-m7-maintenance.json`) / create_index_with_two_existing_indexes / NORMAL | 1.10× | 1.06× | -3.4% |
| m7-maintenance (`benchmarks/results/m9-opt1-verified-controls-current-m7-maintenance.json`) / create_index_shuffled_keys / NORMAL | 1.03× | 1.10× | -44.4% |
| sql (`benchmarks/results/m9-opt1-verified-controls-current-sql.json`) / prepare_finalize / NORMAL | 1.09× | 1.05× | +0.0% |
| sql (`benchmarks/results/m9-opt1-verified-controls-current-sql.json`) / prepared_primary_key_lookup / NORMAL | 1.06× | 1.06× | -1.4% |
| sql (`benchmarks/results/m9-opt1-verified-controls-current-sql.json`) / batched_insert / NORMAL | 1.16× | 1.08× | -7.1% |
| sql (`benchmarks/results/m9-opt1-verified-controls-current-sql.json`) / batched_insert / FULL | 1.12× | 1.13× | +4.4% |
| sql (`benchmarks/results/m9-opt1-verified-controls-current-sql.json`) / single_insert_commits / NORMAL | 1.26× | 1.34× | +6.5% |
| sql (`benchmarks/results/m9-opt1-verified-controls-current-sql.json`) / single_insert_commits / FULL | 1.12× | 1.13× | -6.2% |

## Remaining targets

| Priority | Current source-based assessment | Next experiment |
| --- | --- | --- |
| JSON correlated cursor lifetime | Recursive iterators and repeated bound-column resolution are removed. Each outer row still opens a cursor, constructs argument wrappers/private rows, and parses TEXT input; path output still allocates strings. | Reuse internal cursors/argument frames within one query execution; retain reentrant plan stacks, reset/error cleanup and owned publication. Build UTF-8 paths only when requested. |
| Date parsing | Direct byte parsing/output removed most allocation. The fixture still produces modifier text through SQL concatenation and generic scalar dispatch; numeric modifiers use the exact numeric parser. | Profile those remaining stages separately before changing Julian/date algorithms. Keep date_parse at ~1.5–1.6× as an open target; strftime is ~1.1×. |
| JSON construction and mutation | Scalar path conversions are gone. Builders, quoted intermediates, text→JSONB construction and rebuilding affected containers remain; compound edits still copy repeatedly. | Append directly into private builders; batch edits into a single private buffer while preserving duplicate labels, nonminimal headers, mutation order, and immutable cached documents. |
| Formatting/Unicode | No formatter algorithm shortcut was taken. General printf and Unicode quoting still create temporary strings/builders. | Direct integer fields and shared bounded output storage; preserve SQLite floating decoding and flags/rounding. |
| JSON aggregate/window | Scalar changes do not remove general aggregate operand dispatch, ordered sorter payload ownership or builder publication. | Reuse aggregate operands/capacity without publishing mutable state; preserve ordered spill subtype envelopes and window behavior. |
| Preparation | The accidental captured frame is removed. AST/semantic binding and generic virtual-table planning still cost several native times; internal bound operands add a small intentional preparation cost. | Bind descriptors/dependencies more cheaply and avoid repeated immutable planning work. Keep preparation and execution metrics separate. |
| Earlier layers | Wide record encoding, opposite-endian conversion, owned B-tree scans, generic lock ownership and several M8 query plans remain above 1.2×. | Continue the recorded layer-specific investigations. Their gaps are not relabeled as uncommon exceptions by this pass. |

M10 API completion and M11 FTS4/FTS5/RTREE remain pending. No native SQLite execution
fallback was added. These warm local measurements do not certify cold caches,
concurrent-query performance, other platforms or power-loss behavior.
