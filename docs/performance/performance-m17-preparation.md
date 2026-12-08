# M17.0–M17.2 preparation and inherited regressions

M17.0 is complete. M17.1 attribution and M17.2 implementation/testing are recorded
here; regression resolution and numerical acceptance remain separate open tasks.
The fixed engine is M16 C10, `3dba8898`; measurements remain local macOS arm64,
.NET 10.0.12 and pinned SQLite 3.54.0. Original harnesses are frozen in
`artifacts/performance/m17-c10-control`. No cache, ownership, WAL/NORMAL,
WAL/FULL, checkpoint, sync or fixture-size policy is relaxed.

## Original 448 qualification: C12

The original frozen-harness qualification and all 22 integration populations are
complete. Follow-up attribution and rejected pilots are retained below. Both unrounded paired ratios must
pass each cumulative threshold:

| Threshold | C12 | Contemporaneous fixed C10 | Historical M16 C10 |
| --- | ---: | ---: | ---: |
| <1× | 72 / 448 | 77 / 448 | 75 / 448 |
| <1.2× | 170 / 448 | 159 / 448 | 154 / 448 |
| <1.6× | 239 / 448 | 233 / 448 | 230 / 448 |
| <2× | 307 / 448 | 283 / 448 | 283 / 448 |
| <5× | 439 / 448 | 437 / 448 | 437 / 448 |

The [current ledger](performance-m17-c12-ledger.md) retains all 165 initial
targets: 26 now pass <2×, 139 remain, and two former controls now miss. Of the
57 assigned preparation cases, **22 pass and 35 remain**. Unchanged paths can
cross thresholds through timing variation; these counts alone are not an
overall application speedup. The [57-case preparation table](performance-m17-c12-preparation-targets.md)
records each original ratio, current ratio, allocation, execution control,
phase attribution and first-use/default history.

The [all-cohort overview](performance-m17-c12-overview.md) retains separate
denominators, all 448 families, write/durability contracts, first-row/complete
execution, allocation and dispersion. It records 51 repeated movements above
5%, of which 21 exceed 10% in time, ratio or preparation. The
[regression review](performance-m17-regressions.md) retains original flags,
inherited histories and narrower follow-ups. The 44 write scenarios all pass
<2×, with no repeated regression flags; the four FTS4 controls also have none.

| Fresh preparation | Fixed C10 × | C12 × | Managed time change | Before → current B/prepare |
| --- | ---: | ---: | ---: | ---: |
| Join | 7.623 / 7.578 | 4.206 / 3.976 | −44.5 / −47.7% | 15,816 → 13,216 |
| `json_each` | 9.641 / 8.748 | 5.055 / 5.153 | −47.2 / −48.7% | 17,953 → 13,048 |
| `json_tree` | 8.526 / 7.981 | 4.914 / 5.027 | −41.4 / −42.4% | 17,105 → 12,648 |
| Filtered JSON key | 9.179 / 9.124 | 4.978 / 4.929 | −46.6 / −47.4% | 15,978 → 11,528 |
| Core text functions | 3.470 / 3.256 | 2.157 / 2.170 | −37.8 / −38.6% | 7,680 → 6,144 |
| JSON text extraction | 2.828 / 2.564 | 1.732 / 1.784 | −34.3 / −35.0% | 4,800 → 3,888 |

The restored C12 Release engine passes **3,783 engine tests and 13,611 parity
tests**, with **188 unchanged parity exclusions** and three explicit benchmark
experiments outside the ordinary engine suite. The 38 new
[preparation cases](../../tests/PumaDB.Tests/M17PreparationTests.cs) exercise
native scope/error parity, bounded aliases, correlated subqueries, simultaneous
bindings, schema invalidation, limits and reentrant authorization. A retained
statement is also compared with SQLite while a function changes from scalar to
aggregate and back, preserving parameters through both automatic reprepares. Existing
[preparation lifetime tests](../../tests/PumaDB.Tests/PreparationLifetimeTests.cs),
[managed registration tests](../../tests/PumaDB.Tests/ManagedApiTests.cs) and
[module tests](../../tests/PumaDB.Tests/ManagedApiModuleTests.cs) additionally
cover replacement, callback frames, reset and disposal in the full run.

The final evidence inventory (`benchmarks/results/m17-c12-evidence.json`)
verifies production/native/archive/test hashes, all 22 cohort identities and raw
reports, exact parity skip names, work/pager provenance and retained generated
code. The risk ledger (`benchmarks/results/m17-c12-regression-dispositions.json`)
records unresolved causes and rejected pilots without replacing original
observations. Eleven checklist items are complete; M17.1 regression resolution
and M17.2 numerical acceptance remain open.

## Fixed inventory and reporting

The fresh unchanged-engine control completed all 448 scenarios in two reversed
runs before production changes. Its cumulative counts are **75 / 159 / 232 / 284 /
437** below **1× / 1.2× / 1.6× / 2× / 5×**, respectively. Historical C10 counts
remain **75 / 154 / 230 / 283 / 437**. These shifts are measurement variation,
not implementation gains. Four original targets crossed below 2×, while three
previous controls now fail it. The original 165 targets remain in the ledger.

Fresh control ledger (`docs/performance/performance-m17-c10-control-ledger.md`) and
raw control manifest (`benchmarks/results/m17-c10-control-manifest.json`)
retain hashes, runtime information, absolute times, allocation, native timings,
stable identities, initial crossings, original failures of <5× and ownership.
Unavailable GC observations are labelled unmeasured. Supplemental populations
keep their own denominators; counts are not an overall weighted speedup.

`tools/run-m17-gate.py` derives affected families from the ledger and adds full
codec, B-tree, preparation, execution, prepared-DML and extension families.
Integration retains all original 448 scenarios and the 22 M16 populations,
plus inherited default/long histories. Builds, tests, timings and profiles run
serially. Diagnostic builds never qualify performance.

## Source comparison and attribution

The [detailed source review](performance-m17-source-review.md) follows the actual
managed/native call paths, admission boundaries and remaining hypotheses.

| Target group | C# path | Pinned SQLite comparison | Attribution / next work |
| --- | --- | --- | --- |
| 57 preparation misses | `SqlSemanticValidator`, `Database.QueryPreparation`, `Database.QueryRewrites`, `ProjectionProgram` | `prepare.c`, `resolve.c` NameContext, `select.c`, `where.c` WhereLoop, `expr.c` | Repeated name/alias metadata, constraint/source proofs, candidate plans, separate syntax and semantic passes. Profile recurring work separately from first-use JIT/schema initialization. |
| Eight SQL-tail controls | `Database.PrepareCore`, tokenizer and `ParsedSqlStatement` | `tokenize.c`, `prepare.c` owned SQL/tail | Full UTF-8/string ownership remains; do not replace the complete operation with an unowned prefix. M17.3. |
| Query execution | `TableSelect`, `Database.AccessIterator`, query pipeline and ephemeral stores | `vdbe.c`, `wherecode.c`, `vdbesort.c` | Driver/iterator dispatch, owned rows and record decoding; indexed/materialized/clustered histories remain controls. M17.5. |
| Built-ins and JSON | `ExpressionRuntime`, `JsonBinary`, `JsonTableModule` | `func.c`, `json.c` cached JSONB and virtual cursors | Bound function dispatch, text ownership, virtual column/row lifetime; changing inputs remain controls. M17.4. |
| FTS reads | `FtsQuery.Streaming`, `Fts5SegmentSeek`, `ShadowStore` | `fts5_index.c`, `fts5_expr.c`, FTS3 segment readers | Shadow SQL setup, postings decoding and merge dispatch. Compare identical images across readers/writers before attributing reverse regressions. M17.6. |
| FTS writes and maintenance | pending state, `Fts4Compaction`, FTS5 writer/merge | `fts3_write.c`, `fts5_index.c` | Pending allocations, shadow writes, input rereads and completion work; page-budget requests alone do not establish equal completed work. M17.7–.8. |
| RTREE | `RtreeModule` and virtual cursor | `rtree.c` | Node decode/cache, callback/query frames and broad traversal. M17.9. |
| Managed API | function/collation callbacks and registers | `vdbeapi.c`, `vdbemem.c` | Owned callback arguments, aggregate state, sort comparison dispatch. M17.10. |
| Page conversion/VACUUM | maintenance and record transfer | `vacuum.c`, `backup.c`, B-tree copy | Decode/reencode and whole-operation I/O; unchanged durability. M17.11. |
| VFS | generic range locks versus database lock ownership | `os_unix.c` | Generic ownership is a diagnostic, not the production database-lock path. File calls and lock-state work stay separate. M17.12. |
| Codecs | bounded varints and packed record headers | `util.c`, `vdbeaux.c` | Bounds checks, branch/data layout and owned/caller-buffer contracts. M17.13. |

The all-family preparation profiles cover every original query, built-in, parity
function and M5 prepare control. Instrumented elapsed time includes counter cost
and is attribution only. The initial profile included first-use compilation in
per-SQL totals; `WarmPhaseTotals` now separately retains all preparations after
the first occurrence, without changing ordinary production calls.

## Checkpoints

| Checkpoint | Change | Validation / decision |
| --- | --- | --- |
| C10 control `3dba8898` | Frozen original engine, fresh 448 | Complete; original and fresh results retained separately. |
| C10 phase diagnostics | Original logic, preparation-only counters; first occurrence separated | Four complete families; diagnostic time includes counter cost. |
| C1 `ab9a0841` | Scope-owned semantic context; one recent alias-symbol array per resolved table, capped at 64 columns/64 alias units | 302-case gate. Targeted tests exposed a pre-existing CROSS/table-function discrepancy; failed receipt retained. |
| C2 `6167c83a` | Small reference sets/maps (four inline entries, hash overflow); correct table-function forward references | 3,755 engine / 13,611 parity passes; 188 unchanged parity skips. 302-case gate; wide-constant encoding and window timing flags retained for follow-up. |
| C3 `3834ff9d` | Bounded negative proof for unrelated equality literals; avoid unnecessary constant-propagation maps | 80 targeted passes. Full 126 query/built-in/parity controls: JSON preparation gains, correlated execution +49–51% regression. Not accepted on its own. |
| C4 `55d6f7c1` | Retain resolved column affinity/collation on expression nodes | 3,761 engine / 13,611 parity passes. Full 126 repeat confirmed correlated regression (+52–55%); no waiver based on unchanged plans or allocation. |
| C5 `bbcb2821` | Subquery expression owns its prepared child, as SQLite `Expr.x.pSelect` does | 82 targeted passes. 302-case gate restores correlated execution to 2.201/2.224×; prior wide-constant/window flags do not recur. Numeric-affinity timing flag remains for integration follow-up. |
| C6 `4bf00b96` | Separate window/aggregate/virtual-function captures from ordinary scalar preparation; reuse just-resolved argument metadata | 3,763 engine / 13,611 parity passes, unchanged skips. Full 126 repeat has no repeated >10% flags. Text-function preparation 3.239/3.254×, 7,240 B versus C10's 7,680 B. |
| C7 `e18a0247` | Reuse exact table-definition/column identity during planner and operand walks | 3,763 engine / 13,611 parity passes. Join prepare 4.762/4.963× (−35.8/−38.5%); JSON each 5.513/5.627× (−43.0/−41.6%). JSON5 prepare time flag retained. |
| C8 `3b8f9b75` | Schema-owned planner statistics, one-time used-table marking, direct rowid candidate selection | 81 targeted passes, complete 302-case gate. Join prepare 4.2×; late-Unicode UTF-8 and math execution time flags require follow-up. |
| C9 `9960271b` | Retain negative scalar/row-value proofs from name resolution | 3,769 engine passes. Aggregates, windows, row vectors and subqueries retain full semantic validation; 13,611 parity passes, unchanged skips. Full 126: 56 below 2× vs 46; core text prepare 2.506/2.553× (−25.4/−25.9%). UNION ALL execution time flag retained. |
| C10 `eb424f64` | Reuse original-order join candidates; reject plain unavailable table-function inputs before allocation; reuse resolved function definition | 3,769 engine / 13,611 parity passes; Full 126: 58 below 2× vs 48; join prepare 4.113/4.052×, 13,408 B. Math execution flag repeats; not accepted on its own. |
| C11 `66d1cc16` | Reuse scalar window-negative proofs and projection ordinals; avoid unchanged ON-clause copies; numeric cells bypass affinity copies | 3,772 engine / 13,611 parity passes, unchanged skips; 31 added preparation tests pass after test-only rebuild. Complete 448: 77/165/241/294/438 below the five thresholds versus 74/160/229/286/437 in its paired C10. Tail, owned cursor and merge flags remain for follow-up. |
| C12 `1a723f97` | Store function flags on the owned plan; reuse resolved scalar locality instead of another projection walk | Final restored source: 3,783 engine / 13,611 parity passes, unchanged skips. All 22 integration populations complete. Supplemental untiered lifecycle: 68/126 below 2× vs 46; no repeated regression flags in that lifecycle run. Default lifecycle retains seven flags; later family repeats remain separate. Eight inherited histories completed separately. |
| C13 `083bf65d` | SELECT expression vectors use a stack enumerator, preserving expression order | 3,782 engine / 13,611 parity passes; unchanged skips. Rejected: 160–400 B prepare savings but small/inconsistent clean gains; default query preparation and concat regressions. |
| C14 `0d51566e` | Optimize only the new SELECT walker at first compilation | 37 differential preparation passes. Rejected: does not consistently improve complete default families; concat and materialization/history flags remain. |
| C15 `fcfce9ba` | Pack three SELECT facts into one byte | Rejected: SELECT remains 208 B and complete preparation allocation does not fall. All 362 affected/neighbor cases and 170 default cases retained. No correctness qualification is claimed for this isolated pilot. |
| C16 `f5bceb82` | One copy-on-write scope column slot | 3,783 engine / 13,611 parity passes, unchanged skips. Rejected: saves 8 B/scalar prepare but leaves UTF-8 timing unchanged; 170-case default comparison has repeated regressions. C12 source and all eight maintained benchmark/test engines restored byte-for-byte before final tests. |

### Measured preparation progress

C12 versus contemporaneous frozen C10, complete **126-case supplemental
lifecycle** families (not the full 448): join prepare **4.161/4.211×**, managed
time **−46.6/−44.8%**; `json_each` **5.080/5.257×**, **−49.8/−49.0%**;
`json_tree` **5.404/5.014×**, **−41.7/−46.6%**; core text **2.122/2.115×**,
**−37.4/−35.0%**. Of the 57 initially failing prepare phases, 22 pass <2× in
this supplemental run. Final closure requires the original frozen-harness
qualification and the default/regression controls as well.

The untiered lifecycle report (`docs/performance/performance-m17-c12-lifecycle-untiered-scenarios.md`)
has no repeated >10% flags; the
default report (`docs/performance/performance-m17-c12-lifecycle-default-scenarios.md`) retains seven,
including core-numeric execution and date-difference preparation. First execution
is the existing complete validation before warmups, not an added warmup or a
substitute for repeated throughput. Full JSON retains its native time, allocations
and GC. Earlier checkpoint and rejected observations are preserved.

The first targeted differential run passed 73 cases and exposed a pre-existing
disagreement for `json_each(a.j) e CROSS JOIN t a`: native SQLite accepts the
right-hand reference and scans an unconstrained JSON cursor, producing no rows.
C2 binds table-function arguments in the full FROM scope while preserving ordinary
ON-clause restrictions. It omits only synthesized hidden-column inputs that are
unavailable at that loop position; explicit unusable constraints still reach
`xBestIndex`. Reorderable joins continue enforcing argument dependencies.

Scope and subquery metadata has the owning syntax/scope lifetime. Alias arrays
contain schema facts only; registration/catalog invalidation retires them.
No complete prepared statements, bound parameter values, cursors or application
callback identities are cached across preparations. Small reference containers
retain general hash lookup beyond four entries; wide projections, nested CTEs,
independent active statements, schema replacement and reset have native tests.

### Inherited FTS investigation

The first identical-image pilot (`m17-inherited-same-image-c24`) skipped fixture
construction on a cache hit. That changed writer/JIT/allocation history; its raw
results are retained but are **not acceptance evidence**. The corrected harness
always runs the original builder before replacing its output with the frozen
checkpointed image. Both readers and the native reference then consume the same
SHA-256-verified bytes, with native-written, managed-written and no-index cases.

The corrected complete 52-case untiered C24-image comparison
(`m17-inherited-c24-images-history`) measures managed-written reverse **+2.7/+0.9%**
managed time at **0.842/0.839×**, native-written reverse **−5.6/−9.1%**, and
no-index reverse **+0.7/−1.0%**. It does not reproduce the inherited +21–24%
reader increase on these images. Complete phrase is **2.114/2.163×**,
**−42.1/−36.1%** versus C24. Cold NEAR/AND managed times are approximately flat;
several native-relative ratios increase because the native timing changes. Those
flags and the other writer/runtime histories remain under investigation.

### Profiling limits

The C10 sampled prepare trace has strong safepoint bias: 57.5% of self samples
land in `PollGC` and 40.3% in identity hashing. Inclusive planner ancestors identify
where to investigate but are not exact CPU percentages. Clean paired timing and
allocation measurements, rather than these sampled percentages, determine
acceptance. Warm phase counters separate first-use JIT/module work from recurring
schema, resolution, planning, binding and statement ownership work.

The first parallel-node solution build stalled and was cancelled; serial
`-m:1 -nr:false -p:UseSharedCompilation=false` rebuilds succeed without warnings.
No benchmark overlaps a build, test or profile.

C10 phase measurements reduce recurring JSON loop planning from 8.18→3.16 µs (`json_each`) and 6.16→2.59 µs (`json_tree`), including instrumentation. All twelve C24-built and C10-built frozen extension database images are byte-for-byte identical; file geometry or writer encoding cannot explain the inherited reverse-reader difference in those images. The second, reversed-role complete family is retained as `m17-inherited-c10-images-history`; isolated and whole-family runtime effects remain separate.

### Numeric execution investigation

C9/C10's early disassembly comparison reported matching normalized text, but
that normalization erased hexadecimal offsets and constants as well as addresses.
It does **not** prove identical machine code. The later
validated captures (`docs/performance/performance-m17-c12-codegen-validation.md`) retain all
operands and reject interleaved/incomplete listings. A focused early disassembly
run measured about 1.12/1.15×; that diagnostic does not erase the original
28-case family flags or explain their history-dependent increases.

The C11 candidate follows `func.c`'s numeric-type inspection: existing INTEGER
and REAL cells are read directly, while numeric-text affinity remains in a cold
helper. This removes full tagged-cell copies and their GC-reference stack slots
from the common path. Numeric text, malformed text, BLOB rejection, integer
rounding results, NaN/domain handling, two-argument logarithms, signed zero,
registration replacement and reset remain covered by native differential tests.
The complete 28-case removal ablation isolates roughly 4% untiered and 6–8%
default improvement for numeric math. Validated `SqliteMath.Invoke` shrinks from
1,328 to 916 B untiered, and 1,588 to 1,188 B in the captured Tier1 version.
Code size alone does not measure saved CPU time. The default family's remaining
median/percentile and execution flags are retained in the regression report.

### Traversal pilot disposition

C13 replaces only the existing SELECT-vector traversal with a stack enumerator.
Its untiered family comparison has no repeated flags, but reductions are mostly
0–5% while allocation falls 160–400 B in affected plans. Default preparation
regresses 10–39% in several query cases. Code capture shows instrumented Tier0
walker bodies of 1,644 B (C12 iterator) and 1,480 B (C13 struct); smaller code
alone does not establish a timing gain. C14 requests optimized compilation only
for that new walker. Its complete default comparisons still vary and retain
concat/materialization controls with repeated regressions. Both pilots are
rejected; neither a global tiering switch nor production warmup is introduced.
Frozen engines, source hashes, exact pilot source copies, disassembly and all
126-case comparisons remain available under `m17-c13-*` / `m17-c14-*`.
