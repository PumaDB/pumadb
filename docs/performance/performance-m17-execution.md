# M17.3–M17.5: SQL ownership, JSON and query execution

This work compares the local macOS arm64 implementation with the pinned SQLite
3.54.0 source. Final engine C21 (`9de6f618`) includes bounded SQL source reuse, JSON and query execution changes, catalog-owned schema metadata, and the virtual-PRAGMA authorization correction. All 22 integration populations, both complete 448 comparisons, ownership/lifecycle controls and attribution runs are complete. **11 of 13 M17.3–M17.5 checklist items are complete; the M17.4 and M17.5 performance gates remain open.** The immediate
regression anchor is M17 preparation C12 (`1a723f97`); the fixed M17 reference
remains M16 C10 (`3dba8898`). The two engines named C12 belong to different
series. Original harnesses, native binaries, fixture sizes, existing page/query/
FTS/RTREE budgets and WAL NORMAL/FULL policies are unchanged. The new SQL-source
cache adds a separate per-connection cap of 64 KiB; retained ownership and
changing/first-use inputs are measured explicitly below.

The numerical gates are evaluated on complete paired reports, not on the best
checkpoint. Both unrounded ratios must pass a threshold. The original 448
population and its five cumulative groups remain separate from supplemental
runtime, spill, encoding, startup and ownership populations. A missing GC field
means unmeasured, not zero. First-use costs and all seven timing samples remain
in the raw reports.

## Source comparison and implementation

| Layer | SQLite mechanism | Change and boundaries |
| --- | --- | --- |
| SQL source and tails | `tokenize.c/sqlite3RunParser`, `prepare.c/sqlite3Prepare` and `sqlite3LockAndPrepare` stop at the first complete statement and retain its SQL. | PumaDB's public `Statement.Sql` retains the full supplied string, including its suffix. Public UTF-8 preparation still decodes the full input on a miss. A per-connection cache retains one immutable decoded source, promotes only repeated input to an exact byte key, compares every byte on a hit, and backs off for 32 eligible preparations after changing input. It caches no AST, binding, authorization or plan. Inputs are limited to 4,096–21,760 bytes, with a conservative 64 KiB ownership cap. |
| Batch ownership | Native `sqlite3_exec` advances one source pointer. | Complete suffix decoding remains. A private UTF-8 suffix/window prototype reduced unread-batch allocation and latency, but shifted setup GC history and regressed FTS update timings by 38–50%. Disabling only that prototype restored the memory-update controls and their GC pattern. C13 removes it; full suffix ownership and consumption costs remain in the final measurements. |
| JSON constructors | `json.c/jsonArrayFunc` and `jsonObjectFunc` append SQL values as text; native JSONB construction then parses that text. | Direct JSONB construction accepts only a bounded vector of ordinary scalar inputs and recursively proved canonical binary children. Minimal headers, complete extents, integer spelling, escaped strings, label/value pairing, depth and logical text length are checked. Real, JSON-subtype text, noncanonical and malformed binary inputs use the original render/parse path, preserving normalization and error order. The skipped parse is justified by the proof, not merely by a BLOB tag. |
| JSON traversal and patch | `jsonbPayloadSize`, `jsonEachColumn`, `jsonMergePatch`, `jsonCacheSearch`. | The one-byte header path is small and inlinable; extended headers keep a bounded fallback. Built-in virtual cursors visit only demanded column bits, respecting the special bit-63 rule and masking broad nested-query demand to the actual width. Patch members hold immutable byte slices in eight inline slots, growing for wider objects, and build one final result. Labels decode once; duplicate order and nonminimal replacement headers remain. The four-entry parse cache now promotes hits as SQLite does, retaining a constant patch across changing target rows. |
| JSON windows and real formatting | `window.c` passes prepared registers to aggregate steps; `printf.c` formats into private output storage. | JSON frames reuse prepared operands while preserving visits, exclusions, FILTER and argument evaluation order. Aggregate results own an exact final byte buffer. Floating formatting uses bounded character/digit/exponent storage and can write ASCII directly to the caller's UTF-8 output; large precision and special values retain growth/fallback paths. Rounding and digit-generation algorithms are unchanged. |
| Virtual PRAGMA rows | Native PRAGMA virtual cursors execute the current PRAGMA during filtering. | Built-in PRAGMA cursors use the existing private reusable-cursor interface and scalar argument spans. Each filter still calls `ExecutePragma`; no enumeration/configuration result is cached. The fixed `sqlite_schema` definition is retained per loaded catalog and invalidated by refresh, matching `prepare.c/sqlite3InitOne`. A new native differential test found an inherited missing PRAGMA authorization call; the cursor now performs it on each filter and implements deny/ignore. General row construction and sorting remain residual costs. |
| Point and scalar index access | `wherecode.c` emits a seek/range loop; `vdbe.c` reads index registers and performs a table lookup only when needed. | Rowid equality and scalar index ranges have narrow iterators. They preserve affinity, NULL/exclusive/descending bounds, complete record validation, covering projection, table lookup and image-change restoration. OR/IN expansion, reverse traversal, LIKE BLOB passes, skip-scan, distinct-prefix and WITHOUT ROWID cases keep their general paths. Dependent frames retain private cursors/registers only for the current execution. Encoding is resolved before borrowing a record, including one-page caches. |
| Projection and OR/IN | `OP_Column`, `OP_RowSetTest` and `OP_ResultRow`. | Plain column projections read demanded source cells directly. Rowid OR deduplication uses a bounded `HashSet<long>` with migration to the existing spillable set; WITHOUT ROWID retains general keys. No output expression is replayed. A root result-array reuse pilot was rejected after a large correlated-query regression; public result rows still follow the existing ownership path. |
| Aggregates and compounds | `select.c/updateAccumulator`, percentile input visits, compound code generation. | Narrow numeric index records decode directly after complete width/payload proof. Prepared query/join/index/aggregate predicates can return SQL three-valued truth without constructing a result cell. `COUNT(*)` increments directly without an unused operand. Immutable covering-aggregate operands are prepared once per access path; mutable accumulators remain per invocation. Compound first-arm preparation is retained across resets, guarded by owner identity; unordered UNION ALL skips unused collation construction. No aggregate result or bound parameter is cached. |
| Sorting | `select.c/pushOntoSorter`, `vdbesort.c`, existing bounded top-K/PMA implementation. | The existing early loser rejection, stable comparisons, retained survivor budget and spill policy remain. Narrower index input and column projection reduce top-K input work. Full sorts retain the existing comparison/fallback implementation; allocation reduction alone is not used to admit a change. |

Source anchors: [prepare.c](../../vendor/sqlite/source/src/prepare.c),
[tokenize.c](../../vendor/sqlite/source/src/tokenize.c),
[json.c](../../vendor/sqlite/source/src/json.c),
[printf.c](../../vendor/sqlite/source/src/printf.c),
[func.c](../../vendor/sqlite/source/src/func.c),
[pragma.c](../../vendor/sqlite/source/src/pragma.c),
[wherecode.c](../../vendor/sqlite/source/src/wherecode.c),
[select.c](../../vendor/sqlite/source/src/select.c),
[vdbe.c](../../vendor/sqlite/source/src/vdbe.c),
[vdbesort.c](../../vendor/sqlite/source/src/vdbesort.c), and
[percentile.c](../../vendor/sqlite/source/ext/misc/percentile.c).
There is no native production execution fallback.

## Checkpoint history

All checkpoints retain their original before/after process pairs. The C12
preparation engine is the local anchor for this table; it is not the fixed M16
C10 reference. Short-family checkpoints do not change the 448 denominator.

| Checkpoint | Evidence and decision |
| --- | --- |
| C1 | 88 controls (`docs/performance/performance-m17-mid-c1-functions-scenarios.md`): patch execution improved 12–14%; allocated bytes fell about 43%. |
| C2 | 133 controls (`docs/performance/performance-m17-mid-c2-query-scenarios.md`): LEFT JOIN improved 40–42%. A borrowed-record/encoding ordering bug failed tiny-cache tests and was fixed before this freeze. |
| C3 | 58 controls (`docs/performance/performance-m17-mid-c3-source-scenarios.md`): rejected public lazy UTF-8 ownership. Unread tails improved 36–51%, but full SQL consumption became 20–28% slower. |
| C4 | 177 controls (`docs/performance/performance-m17-mid-c4-families-scenarios.md`): bounded exact-source reuse put all eight original UTF-8 controls below 1.4×. Short preparation and window-ranking flags required follow-up. |
| C5 | 177 controls (`docs/performance/performance-m17-mid-c5-families-scenarios.md`): isolated OR state and direct column projection removed those flags; OR/IN improved 43–44%. |
| C6 | 88 controls (`docs/performance/performance-m17-mid-c6-functions-scenarios.md`): validated nested JSONB construction reached about 1.19×, with a 54% execution reduction. |
| C7 | 177 controls (`docs/performance/performance-m17-mid-c7-families-scenarios.md`): narrow numeric index decoding and reusable PRAGMA cursors; all 3,822 engine tests passed. |
| C8 | 177 controls (`docs/performance/performance-m17-mid-c8-families-scenarios.md`): direct float output retained; root result-array reuse rejected after correlated execution increased 58–78% and ranking also flagged. The first source diagnostic harness failed before producing measurements because a wrapper handle was passed to raw SQLite; it was corrected. |
| C9 | 177 controls (`docs/performance/performance-m17-mid-c9-families-scenarios.md`): narrow JSON headers and demanded column bits. Nested JSON tests caught an overbroad demand mask, corrected before freezing. New ownership controls exposed a 33–45% changing/alternating-input regression in the initial source cache. |
| C10 | 177 controls (`docs/performance/performance-m17-mid-c10-families-scenarios.md`): cache backoff removed the repeated large source regression; scalar covering access brought range/expression/partial-index controls below 2× in this pair. |
| C11 | 177 controls (`docs/performance/performance-m17-mid-c11-families-scenarios.md`): general scalar index lookup, LRU promotion and prepared JSON windows; patch 1.92/1.99× and JSON window 1.63/1.62×. All 3,829 engine tests passed. |
| C12 | Retains immutable indexed-aggregate operands and compound first-arm preparation. The full 448 run (`docs/performance/performance-m17-mid-c12-anchor-scenarios.md`) exposed FTS memory-update regressions that short query/function cohorts missed. |
| C13 | Removes internal batch prefix/window decoding after the controlled ablation (`docs/performance/performance-m17-mid-c12-batch-ablation-scenarios.md`). The bounded public source cache remains. Final qualification is reported separately from intermediate observations. |
| C14 | 126 controls versus C13 (`docs/performance/performance-m17-mid-c14-joins-scenarios.md`): rejected a separate bound-join output loop. Join changed +0.2/−0.3%, LEFT JOIN −3.5/−0.9%, JSON each −1.9/−2.0%; these do not justify another executor. Its two differential boundary tests remain. |
| C15 | 66 controls versus C13 (`docs/performance/performance-m17-mid-c15-count-scenarios.md`): `COUNT(*)` increments its accumulator without constructing an unused SQL cell, matching `func.c/countStep`. Aggregate execution improves 3.6–5.1%, derived execution 5.4–7.7%; no repeated regression flag. |
| C16 | Immediate optimized compilation for the new bounded numeric decoder and direct projection. 177 untiered controls (`docs/performance/performance-m17-mid-c16-compile-untiered-scenarios.md`) have no flags; 177 default controls (`docs/performance/performance-m17-mid-c16-compile-default-scenarios.md`) improve OR/IN 19–23%, derived execution 33%, UNION ALL 14–18%, but retain JSON extraction flags. 63-workload default lifecycle (`docs/performance/performance-m17-mid-c16-lifecycle-default-scenarios.md`) retains cold and JSON-edit costs. |
| C17 | Rejected prepared JSON/format/concat dispatch: 126 untiered controls (`docs/performance/performance-m17-mid-c17-dispatch-untiered-scenarios.md`) show gains, but default controls (`docs/performance/performance-m17-mid-c17-dispatch-default-scenarios.md`) regress core numeric, concat, Unicode, formatting and JSONB extraction. |
| C18 | Rejected isolated dispatch revision despite passing 3,831 engine tests: untiered (`docs/performance/performance-m17-mid-c18-dispatch-untiered-scenarios.md`) restores core text and retains construction/format gains, but default (`docs/performance/performance-m17-mid-c18-dispatch-default-scenarios.md`) still regresses concat 18–22%, date difference 13–14% and JSON edits 65–69%. General function dispatch is restored. Diagnostic-only JSON buffer-copy counters remain. |
| C19 | A preparation-time proof permits fixed column positions for source/loop orders that match exactly. 126 untiered controls (`docs/performance/performance-m17-mid-c19-layout-untiered-scenarios.md`): JSON each improves 8%, LEFT JOIN 5–8%, FULL JOIN 5–7%, no repeated flags. Default controls (`docs/performance/performance-m17-mid-c19-layout-default-scenarios.md`) retain JSONB-extraction and sliding-percentile flags. All 3,836 engine and 13,611 parity tests pass, with unchanged exclusions. Its complete 448 anchor run (`docs/performance/performance-m17-mid-c19-anchor-scenarios.md`) reports 78 / 166 / 251 / 319 / 438 below the five cumulative thresholds; later qualification uses the final source. |
| C20 | Catalog-owned synthetic schema metadata and direct general/join predicate truth. A new boundary test exposes an inherited virtual-PRAGMA authorization omission; 3,836 pass and one fails. This candidate provides no acceptance timings. |
| C21 | Corrects that omission at each PRAGMA cursor filter. Native differential tests check allow, deny, ignore, names, arguments and schema mapping. All 28 focused JSON/PRAGMA tests pass, followed by all 3,840 engine and 13,611 parity tests. The 126 untiered (`docs/performance/performance-m17-mid-c21-catalog-predicates-untiered-scenarios.md`) and 126 default (`docs/performance/performance-m17-mid-c21-catalog-predicates-default-scenarios.md`) controls have no repeated regression flags. PRAGMA enumeration improves 45% to 1.426/1.384× untiered and 36% to 1.880/1.829× default. The final complete populations are reported below. |

The C13 default-runtime family report (`docs/performance/performance-m17-mid-c13-default-families-scenarios.md`) retains 228 separate controls. Its formatting, aggregate and short-preparation flags prompted later pilots and final follow-ups below; historical results are not pooled with untiered ratios or silently removed. Generated-code diagnostics (`benchmarks/results/m17-mid-c13-builtins-jit-codegen.json`) show different promotion/profile histories, including differing generated bodies for unchanged shared dispatch. Disassembly changes compilation timing and does not establish CPU attribution or waive the original regressions.

## Complete timing matrices

The final C21 engine completes all [22 integration populations](performance-m17-mid-c21-overview.md), plus a second complete 448-case comparison against immediate C12 (`docs/performance/performance-m17-mid-c21-anchor-scenarios.md`). Every population keeps its original harness, native binary and operation count. Supplemental cases do not increase the 448 denominator.

| Cumulative threshold; both unrounded paired ratios | C21 / 448 | Fresh fixed C10 / 448 |
| --- | ---: | ---: |
| <1× | **71** | 77 |
| <1.2× | **167** | 159 |
| <1.6× | **252** | 231 |
| <2× | **328** | 284 |
| <5× | **439** | 438 |

The immediate-C12 comparison separately counts **78 / 166 / 246 / 328 / 439**, versus **75 / 161 / 245 / 308 / 440** for its fresh control. Counts are unweighted and overlap. The fixed original inventory has **46 of 165 initial misses below 2×**, 119 remaining, and one new crossing (`fts-lookup/common-desc-none`, 1.944/2.200×). The [448-case ledger](performance-m17-mid-c21-ledger.md) retains every original target and control.

| Assigned owner | Targets | Below 2× in both complete candidate histories | Still open |
| --- | ---: | ---: | ---: |
| M17.3 ownership | 8 | 8 | 0 |
| M17.4 JSON/functions | 12 | 9 | 3 |
| M17.5 queries/aggregates | 12 | 3 | 9 |

The [complete 32-target table](performance-m17-mid-c21-targets.md) preserves both final histories. Thus **20 / 32** assigned original targets pass the numerical comparison. M17.4 retains `json_each`, `jsonb_each` and filtered JSON key. M17.5 retains joins, partial index, OR/IN, correlated/derived queries, UNION ALL and two median controls. OR/IN and median index range pass the fixed-reference pair but cross 2× in the immediate-anchor history, so neither is closed.

The following gains use the immediate predecessor in the same paired runs. The complete target table also retains the independent fixed-reference ratios; no favorable checkpoint substitutes for either final history.

| Scenario | Before C12 × | C21 × | Managed elapsed change % | Allocated B/op before → after, pair 1 |
| --- | ---: | ---: | ---: | ---: |
| m5-prepare / first_statement_long_tail_read_sql / held_read / preencoded_utf8 / full SQL materialized | 2.642 / 2.657 | 1.140 / 1.200 | -57.9 / -56.6 | 21,608 → 1,641 |
| m5-prepare / first_statement_quoted_semicolon_tail / held_read / preencoded_utf8 | 3.447 / 3.436 | 1.304 / 1.324 | -62.3 / -62.2 | 21,472 → 1,528 |
| builtins / format_real / execute | 2.323 / 2.252 | 1.999 / 1.978 | -13.8 / -13.7 | 1,266,360 → 110,024 |
| builtins / jsonb_construct / execute | 2.516 / 2.541 | 1.213 / 1.234 | -52.6 / -51.3 | 1,490,936 → 819,200 |
| builtins / json_patch / execute | 2.749 / 2.757 | 1.936 / 1.872 | -30.2 / -30.6 | 3,410,096 → 1,270,520 |
| builtins / json_window / execute | 2.233 / 2.150 | 1.653 / 1.613 | -26.4 / -26.0 | 120,448 → 97,512 |
| builtins / pragma_tables / execute | 2.576 / 2.512 | 1.336 / 1.417 | -45.7 / -43.6 | 10,568 → 6,544 |
| queries / sort_top100 / execute | 2.572 / 2.641 | 1.978 / 1.921 | -23.5 / -27.5 | 89,320 → 23,616 |
| queries / covering_range / execute | 2.196 / 2.299 | 1.803 / 1.788 | -4.9 / -29.7 | 7,032 → 5,784 |
| queries / expression_index / execute | 2.320 / 2.224 | 1.806 / 1.905 | -22.9 / -5.6 | 13,848 → 9,656 |
| queries / left_join / execute | 4.324 / 4.311 | 2.405 / 2.198 | -47.4 / -49.4 | 74,752 → 17,792 |
| queries / or_in / execute | 3.452 / 3.528 | 2.007 / 1.957 | -43.6 / -36.8 | 47,160 → 29,008 |
| queries / union_all / execute | 2.948 / 2.881 | 2.803 / 2.741 | -12.6 / -8.9 | 10,016 → 8,544 |
| parity-functions / median_covering_filtered / execute | 2.474 / 2.443 | 2.590 / 2.254 | +4.9 / -8.2 | 12,512 → 12,120 |

All 12 WAL and all 44 supplemental write controls remain below 2×, with no repeated regression flags. Untiered execution/read, spill, tiny-memory, wide-record, all three encoding, RTREE scale/cache, startup and FTS4 cohorts also have no repeated flags. Their residual absolute ratios remain in the overview; absence of a regression is not target closure.

**This is not a no-regression qualification.** The fixed 448 run retains five time-or-ratio flags: exact page-edge decoding, wide constant record encoding, client-data API, FTS4 FULL update commits and crisis-triggered FTS merge. The immediate-anchor 448 run retains numeric-affinity ratio and descending limited FTS lookup flags. Default histories retain mixed DISTINCT/block-sort and RTREE costs; the complete flag review and follow-ups retain these observations separately.

## Ownership and cold-path controls

`M17SourceBench` adds twelve **separate** scenarios: first use on distinct open
connections, repeated source, changing source, alternating source, oversized
uncached source, and a 1,000-statement batch; each has an explicit full-SQL
consumption variant. Each process keeps two warmups and seven alternating
native/managed samples; two processes reverse the engine order. Input encoding
and opening connections are outside timing. Preparation/finalization, ownership
and requested SQL consumption are inside timing. The raw non-batch phase label
`execute` means preparation/finalization only; the batch phase executes every
statement. These are not cold-process
JIT measurements.

The supplementary native prepare loop crosses P/Invoke per operation. Original
controls keep their original single C batch boundary. Full managed SQL exposes
more text than `sqlite3_sql`; batch full-SQL measurement uses a trace callback
to consume every managed suffix. Native keeps its original first-statement
contract. These ratios must not replace the original eight ownership gates.

Allocation/GC samples include ownership. Forced-GC retained-byte differences are
collected outside timing and include connection state and runtime noise; negative
samples are retained. The cache's 64 KiB bound is a representation bound, not an
inference from those noisy deltas. Oversized public SQL intentionally still pays
full decoding. The final candidate performs no deferred source materialization;
both batch variants include eager decoding and the full-SQL variant also consumes
every exposed suffix. Rejected prototype results retain deferred consumption costs.

The [complete ownership report](performance-m17-mid-c21-ownership.md) records
all twelve cases per runtime, retained deltas, allocation and collections. In
instrumented repeated-source runs, 360,612 input bytes are decoded, 180,306 key
bytes are copied and 4,572 exact hits occur across both consumption variants,
warmups and batches. Changing/alternating inputs each decode 46,158,336 bytes
with no key copies; batches still decode 648,648,000 suffix bytes. These are
process totals, not per-operation costs. Repeated preparation allocation falls
from 21,313 to 1,453 B/op in the supplemental fixture; whole-measurement retained
GC deltas do not measure the 64 KiB per-connection cache cap.

## Work and durability attribution

The [13 query/JSON profiles](performance-m17-mid-c21-attribution-mid.md) and
13 inherited tail profiles (`docs/performance/performance-m17-mid-c21-attribution-tail.md`) use
separate builds of the final source. They never supply acceptance timings.
PRAGMA enumeration records **one fixed-schema parse and 80 metadata hits**.
JSON patch records 6,809,913 parsed bytes, 165,807 cache hits and 13,284,972
requested buffer-copy bytes. Copy counts include buffer growth and header
compaction; they exclude encoding conversion, outside input ownership and
member-reference copies, and do not measure memory-bus traffic.

Top-100 records 34,749 sort admissions, 601,425 comparisons and a 16,000-byte
resident peak across the instrumented process. Filtered covering median still
records 657,414 record decodes and 1,972,254 decoded fields; its full input
visits remain a measured optimization target. These totals include setup,
validation, warmups and all batches; they are neither one-query counts nor
native VM-step equivalents.

The eight-case pager comparison (`docs/performance/performance-m17-mid-c21-pager.md`) preserves
all foreground/checkpoint VFS calls, requested bytes, WAL sizes and sync counts
against C10. NORMAL and FULL remain distinct. Instrumented phase clocks are
kept separate from native ratios and the original 128-transaction tail samples.

## Lifecycle and remaining runtime costs

The twelve-case untiered ownership report (`benchmarks/results/m17-mid-c21-source-summary.json`) and default counterpart (`benchmarks/results/m17-mid-c21-source-default-summary.json`) have no >10% managed-time increase in both pairs. Repeated-source cases improve 42–53% untiered and 18–24% default. Changing/alternating, first-use and batch controls retain their actual costs. This does not make all supplemental cases fast: default repeated preparation remains 4.66–5.18×, and oversized uncached tails remain expensive under the broader managed ownership contract.

The untiered lifecycle (`docs/performance/performance-m17-mid-c21-lifecycle-untiered-scenarios.md`) and default lifecycle (`docs/performance/performance-m17-mid-c21-lifecycle-default-scenarios.md`) each retain 126 preparation/execution phases and a separate 63-workload first-complete-execution report. There are **eight untiered and twelve default** first-use increases over 10% in both observations. These are two process observations in original family order after preparation/plan extraction, not confidence intervals or cold-process startup measurements. New execution paths add first-use compilation/setup work; the timing data do not isolate its components.

| First complete execution | Runtime | Before C12 ms | C21 ms |
| --- | --- | ---: | ---: |
| join | untiered | 8.742 / 8.781 | 17.178 / 17.337 |
| left_join | untiered | 0.807 / 0.794 | 1.981 / 1.918 |
| or_in | untiered | 3.818 / 3.587 | 4.986 / 5.058 |
| jsonb_construct | untiered | 1.895 / 2.849 | 4.156 / 4.001 |
| join | default | 5.397 / 5.544 | 7.505 / 7.184 |
| left_join | default | 0.733 / 0.713 | 0.922 / 0.822 |
| or_in | default | 1.187 / 1.175 | 1.675 / 1.723 |
| jsonb_construct | default | 1.838 / 1.848 | 3.518 / 3.761 |

The 70-case default execution follow-up (`docs/performance/performance-m17-mid-c21-layers-anchor-default.md`) has no repeated flags against immediate C12. The unchanged candidate measures broad RTREE at **1.113/1.112×**, versus **2.770/2.930×** in the fixed-reference default population. This establishes substantial history dependence, not its CPU cause; the original flag is retained. The 74-case default read follow-up (`docs/performance/performance-m17-mid-c21-reads-anchor-default.md`) repeats mixed DISTINCT/block costs and retains BETWEEN, materialization and preparation flags. The default lifecycle also retains JSONB extraction/edit and percentile-preparation flags. These are unresolved qualification costs. The 228-case complete default-family report (`docs/performance/performance-m17-mid-c21-default-families-scenarios.md`) counts 9 / 20 / 47 / 59 / 137 below the five thresholds, versus 9 / 15 / 38 / 49 / 138 for C12. It retains six flags, including JSON text extraction (+83.7/+131.8%), JSONB extraction (+19.4/+51.6%), operators, binary edits, RTREE point lookup and aggregate-covering ratio. These large default extraction costs remain open; untiered gains do not qualify them. The [regression review](performance-m17-mid-c21-regressions.md) retains 42 flags across 31 populations (overlapping workloads, not 42 unique original scenarios), all 20 paired first-use increases, and verified rejected-source snapshots. The full lookup repeat and untiered shared-image FTS follow-up have no flags; default shared images retain two ratio-only flags. None replaces the original observations.

## Correctness coverage and residual work

The final clean build has zero warnings/errors. **3,840 engine tests and 13,611
SQLite parity tests pass**, with the same 188 parity exclusions. Three explicit
performance experiments remain outside the ordinary engine run. Both test suites
use the frozen C21 engine; reports are retained under `m17-mid-c21-validation.trx`. The verified evidence inventory (`benchmarks/results/m17-mid-c21-evidence.json`) checks source, archive, native, benchmark/test engine identities and exact parity skip names.
The three new M17 test classes add 57 cases relative to the preceding 3,783-test
engine suite. No new parity exclusion was introduced.

New differential tests cover UTF-8 boundaries, invalid bytes,
trigger/comment/quote semicolons, binding/reset/explain/trace/disposal, changing
and mutated inputs, large retained batch suffixes, canonical/noncanonical JSONB,
duplicate and escaped patch labels, malformed unused JSON tails, JSON5, long
format precision, window FILTER/exclusions/NULLs, signed OR rowids and spills,
numeric index corruption, mixed values, UTF-16 and descending covering bounds.
The retained suite covers cancellation, callback/error order, misleading ANALYZE
statistics, positioned mutation, independent active frames and wide/overflow data.

Remaining optimization targets are concrete, rather than assumptions that
lower allocation implies parity:

1. General JSON table filtering still pays for document parsing, hidden argument
   setup, virtual-reader accounting, joined rows and owned output. Compare these
   separately on changing/constant and sparse/broad inputs before adding another
   cache or relaxing validation. A future mutable JSON edit buffer must retain
   duplicate-label order, malformed JSONB behavior and immutable public values.
2. PRAGMA enumeration still constructs schema rows and sorts them. The C21
   candidate removes repeated parsing of the fixed `sqlite_schema` definition,
   with catalog-refresh invalidation. Further metadata reuse must preserve
   schema/configuration changes and the same authorization arguments; pushing a
   visible `schema` predicate into a different PRAGMA must not change them.
3. Joins, derived tables and correlated aggregates still have iterator/frame and
   owned-row costs. Extend bounded execution reuse only with independent active
   frames and mutation restoration. C8 demonstrates that a shared loop change
   can regress correlated execution despite reducing allocation.
4. Filtered median still visits and validates every index input and performs SQL
   numeric/filter semantics. A narrower input loop must keep NULL/mixed-value
   errors, fraction validation, group/spill memory policy and full input visits.
5. Ratios near 2× remain sensitive to complete-family runtime history. Preserve
   original and default histories, absolute medians and GC samples; do not close
   a numerical item using a favorable isolated repeat.
6. Default-runtime regressions need event/stack attribution across tier promotion,
   compilation queues and GC, including newly introduced numeric index helpers.
   A generic decoder may already be warm when a narrower helper is first called.
   That is a hypothesis to test, not a measured explanation for every flag.
   Any targeted compilation policy must qualify fresh preparation, first complete
   execution and complete families in both runtimes. Extra benchmark warmups must
   remain a separate history and cannot replace the original controls.
