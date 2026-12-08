# M8 implementation and performance evidence

Development target: local macOS arm64, pinned SQLite 3.54.0. **All nine M8 tasks
are implemented and have executable coverage; 1,770 tests pass after optimization.** Production
execution remains managed. Native SQLite is an independent test/benchmark oracle.
The broader 1.2× performance objective remains open. See the
[latest optimization follow-up](../performance/performance-m8-optimization-3.md) for current ratios, regressions,
all 179 M1–M7 controls, and remaining optimization targets.
The [implementation performance review](../performance/performance-m8.md) preserves the original
19 implementation checkpoints. The [first optimization](../performance/performance-m8-optimization.md)
adds nine checkpoints for bound operands, selected-column reads and bounded LIMIT
sorting. The [second follow-up](../performance/performance-m8-optimization-2.md) adds seven checkpoints for proven residuals,
expression-index covering, reusable access frames, private join rows, group keys,
top-N ownership and window counters. It preserves the detected preparation
regression and its fix, all query/control samples and remaining target gaps.
The latest follow-up binds index residuals before row/table ownership, prepares
window operands, reuses partition/top-N scratch and winning join paths, and skips
unused single-source join analysis. It records seven checkpoints, including a
rejected aggregate trial, plus preparation fixes and all control repeats.

## Work order and upstream mappings

| Stage | Work | Primary SQLite sources | Status |
| --- | --- | --- | --- |
| 0 | Preserve M1–M7 controls; add typed differential queries and separate prepare/execute benchmarks | select.c, where.c, vdbe.c | Baseline, 19 checkpoints and eight complete control sweeps recorded |
| 1 | Query trees, compounds, VALUES, derived tables, CTEs and recursive queues; subquery scope and row values | select.c, resolve.c, expr.c | Implemented and tested |
| 2 | All joins, USING/NATURAL, null extension, aggregate ordering/distinct/filter and window frames | select.c, resolve.c, window.c, func.c | Implemented and tested |
| 3 | Rewrites, predicate constraints, join costing, index paths, automatic indexes and safeguards | select.c, where.c, whereexpr.c, wherecode.c | Implemented and tested |
| 4 | ANALYZE/stat1, optimize and planner stability | analyze.c, pragma.c, main.c | Implemented and tested |
| 5 | Managed virtual-table planning, execution, writes and transaction/savepoint lifecycle | vtab.c, where.c, vdbe.c | Implemented and tested |
| 6 | Bounded sort/ephemeral/rowset storage, external merge and optional workers | vdbesort.c, rowset.c, btree.c, threads.c | Implemented and tested |
| 7 | EXPLAIN/EQP, reprepare and statement diagnostics | vdbeaux.c, prepare.c, where.c | Implemented and tested |
| 8 | Upstream regression imports, randomized/skewed/collation/spill tests and complete performance review | test/select*.test, join*.test, window*.test, where*.test | Recorded in tests and performance review |

Every stage must record executable coverage, unresolved cases and measured impact
before the corresponding M8 task can be checked in [todo.md](../todo.md). Preserve
ordinary scalar/table execution paths and their original performance controls.
Missing or incorrect managed workloads are reported as pending/incorrect, never
as zero time or parity. Performance is managed median / native median, with SQL
preparation and execution measured separately and plan diagnostics retained.

## Baseline

Implementation starts at `c44e7ee` (M1–M7 round 27), with 1,341 passing tests.
The [previous performance report](../performance/performance-round27.md) remains historical
context. M8's paired controls use the archived pre-M8 engine from this commit.
Exact baseline and checkpoint hashes accompany the M8 reports and
evidence manifest (`benchmarks/results/m8-performance-manifest.json`).

## Recorded checkpoints

Reports preserve typed checksums, native query plans, independent preparation and
execution samples, allocation counts, and engine/helper/library SHA-256 hashes.
Execution ratios below are managed median / native median; values below 1 are faster.

| Workload | Baseline | Query trees (stage 1) | Bounded access (stage 2) |
| --- | ---: | ---: | ---: |
| Scan | 0.69× | 0.72× | 0.71× |
| Aggregate/group | 12.81× | 12.99× | 11.88× |
| Sort/top 100 | 14.71× | 14.71× | 15.05× |
| Inner join | 1,095.59× | 975.47× | 18.06× |
| Left join | 10,364.55× | 8,865.84× | 12.09× |
| Full join | Pending | Pending | 3.08× |
| DISTINCT/collation | 1.49× | 1.60× | 1.38× |
| Covering range | 257.56× | 263.24× | 9.77× |
| Expression index | 73.49× | 89.75× | 7.00× |
| Partial index | 43.37× | 42.79× | 36.13× |
| OR/IN | 62.75× | 60.70× | 4.65× |
| Correlated subquery | 779.98× | 804.47× | 28.47× |
| Derived aggregate | Pending | 14.98× | 13.82× |
| UNION ALL | Pending | 144.77× | 6.76× |
| INTERSECT | Pending | 14.63× | 0.87× |
| Materialized CTE join | Pending | 20.71× | 19.42× |
| Recursive CTE | Pending | 4.74× | 4.67× |
| Windows | Pending | Pending | Pending |

Stage 1: 1,373 passing tests; stage 2: 1,409 passing tests. The first checkpoint's
M5 preparation, M6 execution and default SQL controls had no managed-time regression
above 8%; the final controls below supersede that early finding. The stage 2 index cursor
includes interior keys and overflow payloads, with a one-page-cache differential test.
Avoidable full scans and Cartesian joins explain the largest changes. Row ownership,
interpreted expressions, aggregate passes and sorting remain material costs.

Raw query reports: baseline (`benchmarks/results/m8-baseline-queries.json`),
stage 1 (`benchmarks/results/m8-stage1-queries.json`),
stage 2 (`benchmarks/results/m8-stage2-queries.json`). The local runtime archives
under `artifacts/performance/m8-before`, `m8-stage1`, and `m8-stage2` support matched
reruns. These checkpoints are progress evidence, not M8 completion claims.

## Later checkpoints

Stage 3 reached 1,510 tests; stage 4 reached 1,518; stage 5 reached 1,525;
stage 6 reached 1,536; stage 7 reached **1,556 passing tests**. All checkpoints
were built in Release on local macOS arm64. Timings run serially, without
concurrent tests or builds. Runtime archives include the exact managed engine hash.

| Execution scenario | Stage 3 | Stage 4 | Stage 5 | Stage 6 | Stage 7 |
| --- | ---: | ---: | ---: | ---: | ---: |
| scan | 0.75× | 0.74× | 0.75× | 0.80× | 0.75× |
| aggregate | 12.57× | 12.19× | 12.13× | 9.01× | 9.24× |
| sort_top100 | 14.52× | 7.64× | 5.48× | 5.74× | 5.54× |
| join | 18.01× | 18.23× | 19.46× | 19.08× | 20.14× |
| left_join | 12.06× | 11.91× | 12.61× | 13.51× | 13.55× |
| full_join | 3.40× | 3.28× | 3.43× | 3.44× | 3.44× |
| distinct_collation | 1.48× | 1.46× | 1.18× | 1.14× | 1.20× |
| covering_range | 10.10× | 9.72× | 8.94× | 8.38× | 7.76× |
| expression_index | 7.32× | 7.46× | 7.43× | 7.14× | 6.84× |
| partial_index | 33.09× | 35.08× | 38.94× | 37.47× | 33.15× |
| or_in | 4.71× | 4.71× | 5.81× | 5.77× | 5.70× |
| correlated_subquery | 29.69× | 29.96× | 30.01× | 32.64× | 31.14× |
| derived_table | 13.05× | 15.33× | 14.67× | 10.77× | 10.86× |
| union_all | 7.03× | 7.15× | 5.96× | 6.04× | 5.82× |
| intersect | 0.92× | 0.95× | 0.94× | 0.93× | 0.92× |
| cte_materialized | 19.73× | 20.63× | 10.81× | 9.54× | 9.60× |
| recursive_cte | 7.03× | 6.90× | 7.48× | 10.04× | 12.32× |
| window_rank | 4.47× | 3.14× | 3.02× | 3.58× | 3.26× |
| window_frame | 113.98× | 2.08× | 2.51× | 2.47× | 2.43× |

Reports: stage 3 (`benchmarks/results/m8-stage3-queries.json`),
stage 4 (`benchmarks/results/m8-stage4-queries.json`),
stage 5 (`benchmarks/results/m8-stage5-queries.json`),
stage 6 (`benchmarks/results/m8-stage6-queries.json`),
stage 7 (`benchmarks/results/m8-stage7-queries.json`).
Stage 5 onward also records managed query plans.

Changes explaining the largest movements:

- Window lookahead stops a compatible ROWS frame after LIMIT plus its following
  rows. It reduced the frame fixture from 113.98× to 2.08× at stage 4.
- Streaming projection and bounded sorting reduced top-100 sorting from about
  15× to 5.48× at stage 5. DISTINCT fell to 1.18×.
- Automatic equality lookup halved the materialized CTE join cost at stage 5.
- Aggregate state replaces retained input groups for single-source aggregation;
  existing index order can avoid the grouping sort. Stage 6 aggregate time was
  9.01×, versus 12.13× at stage 5; the derived aggregate was 10.77× versus 14.67×.
- The generic recursive co-routine introduced repeated projection compilation
  and queue-record ownership overhead. Stage 7's 12.32× was a regression.
  Register reuse and an in-memory FIFO path correct it in stage 9; the final
  execution ratio is recorded below.

The numeric audit ports `func.c` SumCtx's integer/approximate/overflow state,
large-integer compensated summation and inverse steps. Tests cover floating-point
history after rows leave a frame, explicit EXCLUDE NO OTHERS, infinities and
integer overflow. Nested joins preserve original qualified names, USING output
visibility and null-extended rowids. ON and table-function arguments enforce
SQLite's restrictions on references to later sources.

Recursive queues and materialized CTE stores can spill through the managed pager.
Tests cover infinite recursion terminated by an outer LIMIT, interleaved prepared
statements, reset and spill. Sorter failure tests drain worker tasks before deleting
runs; reset and interruption release their temporary files. The default worker
count remains zero.

Virtual-table tests cover eponymous hidden arguments, IN handling, RHS/collation/
ordering/distinct planning, LIMIT/OFFSET retries, streaming cursors, conflicts,
statement/savepoint rollback, sync failure, rename/drop rollback and defensive
shadow writes. CREATE rollback now disconnects the discarded cached instance.
The callback contract preserves last-insert-rowid and guards recursive entry.

ANALYZE includes stat1 full counts, bounded analysis_limit sampling, near-unique
rounding and empty partial indexes from the pinned 3.54.0 implementation. PRAGMA
optimize checks missing statistics and table growth/shrinkage across requested
schemas, using a temporary analysis limit and leaving STAT4 absent.

## Preparation, bounded execution and semantic audit (stages 8–11)

Access paths and projection templates are now compiled during preparation, as in
`whereBegin`/`select.c`. Stage 9 and later preparation measurements include that
work; earlier warm execution measurements exclude the lazily cached work and must
not be used to claim equally complete preparation. Parameter-sensitive LIKE plans
reprepare when bindings change; QPSG keeps its parameter-independent behavior.

Stage 8 passes 1,625 tests, stage 9 1,625, stage 10 1,637, and stage 11 1,681.
The recursive step now resumes compiled projection registers instead of reopening
its query pipeline for every dequeued row. Stage 9 reduces this fixture from
11.86× to 2.73×. Stage 10 makes join, compound and window working storage bounded;
window annotations, partition metadata and inverse inputs can spill. Stage 11
places join predicates at the first eligible loop: inner-join managed time falls
46% and left-join time 18% versus stage 10. No predicate is removed merely because
an index supplies a candidate range.

The audit adds WITHOUT ROWID primary/secondary planning, range skip-scan, indexed
uncorrelated IN subqueries, equality propagation, safe derived/view predicate
pushdown, mixed-affinity/NULL row-value comparisons, uncorrelated subquery reuse,
EXISTS projection elimination, scalar subquery LIMIT rules, correlated aggregate
ownership and prepare-time vector validation. A borrowed B-tree record must be
decoded before another page access can evict it; the one-page-cache tests exposed
and fixed an encoding-metadata read that violated this rule.

Managed virtual tables now exercise primary-key identity without RowId callbacks,
scalar overloads, integrity callbacks, direct-only/innocuous view restrictions,
recursive construction, best-index validation and reentrant SQL. SQL inside
xUpdate shares its invoking statement's undo scope. Cleanup continues through
callback failures. Like pinned `vtab.c`, engine error results from final commit
and rollback callbacks are ignored; sync remains the pre-commit failure boundary.

The upstream corpus includes selectF2, join8, whereL, with1, window1 and rowvalue
regressions. Six seeded randomized/skewed fixture configurations compare 26 queries
each with native SQLite, across statistics and 1 KiB spill budgets. Ordered queries
compare order; unordered queries compare typed multisets including duplicates.
NOCASE-equivalent spellings can have different valid representatives under different
plans, so those cases compare normalized representatives explicitly.

| Workload | Stage 8 execution | Stage 9 execution | Stage 10 execution | Stage 11 execution | Stage 11 preparation |
| --- | ---: | ---: | ---: | ---: | ---: |
| scan | 0.79× | 0.74× | 0.75× | 0.79× | 2.03× |
| aggregate | 9.04× | 9.53× | 9.39× | 9.63× | 4.55× |
| sort_top100 | 5.69× | 5.74× | 5.86× | 5.84× | 3.99× |
| join | 20.54× | 19.46× | 19.64× | 11.25× | 18.68× |
| left_join | 13.70× | 12.92× | 13.19× | 10.79× | 5.83× |
| full_join | 3.55× | 3.37× | 3.34× | 3.15× | 4.72× |
| distinct_collation | 1.28× | 1.19× | 1.18× | 1.19× | 4.25× |
| covering_range | 8.17× | 8.23× | 8.11× | 8.89× | 6.41× |
| expression_index | 8.48× | 8.29× | 7.98× | 8.60× | 8.05× |
| partial_index | 37.74× | 37.83× | 39.16× | 39.48× | 8.10× |
| or_in | 6.51× | 6.52× | 6.53× | 6.60× | 7.47× |
| correlated_subquery | 33.54× | 30.77× | 32.23× | 32.51× | 6.46× |
| derived_table | 10.33× | 10.78× | 11.05× | 11.30× | 5.23× |
| union_all | 6.29× | 6.69× | 6.51× | 6.25× | 8.55× |
| intersect | 0.98× | 0.97× | 0.96× | 0.99× | 5.35× |
| cte_materialized | 9.23× | 9.62× | 9.33× | 9.56× | 4.55× |
| recursive_cte | 11.86× | 2.73× | 2.74× | 2.71× | 4.74× |
| window_rank | 3.32× | 3.21× | 3.51× | 4.42× | 2.63× |
| window_frame | 2.48× | 2.55× | 2.32× | 2.40× | 3.00× |

Reports: stage 8 (`benchmarks/results/m8-stage8-queries.json`), stage 9 (`benchmarks/results/m8-stage9-queries.json`), stage 10 (`benchmarks/results/m8-stage10-queries.json`), stage 11 (`benchmarks/results/m8-stage11-queries.json`).

Stage 11 preparation and window ranking regressions prompted the later allocation
and memory-accounting work recorded below. All checkpoints remain available;
early measurements are not silently replaced by the final results.

## Final acceptance and optimization checkpoints (stages 12–19)

Stage 12 completes the window working-memory accounting and virtual-table column
contracts. Stages 13–14 remove repeated source/coverage walks, scope-check closure
allocations, eager writable projection registers and temporary LINQ allocations.
The 24-index preparation guard falls from roughly 6.7× native at stage 12 to
roughly 1.5× after these changes. Later checkpoints retain full preparation work.

Stage 15 derives fast-path counters from existing cursor/program state. Stages
16, 18 and 19 avoid general query-context bookkeeping for bound scans, scalar
registers and prepared UPDATE registers whose binding excludes triggers, foreign
keys and virtual tables. Counters remain observable during execution and after
reset, completion or failure; interruption cannot count a failed row.

Stages 16–17 compare `select.c:updateAccumulator`, `vdbe.c:OP_CollSeq/AggStep`,
`func.c:minmaxStep` and `expr.c:sqlite3ExprCompare` directly. Bare min/max columns
follow the shared accumulator-load flag across multiple aggregates, FILTER,
DISTINCT and all-NULL groups. Min/max ignore aggregate ORDER BY as native does.
Identical aggregate expressions share step/final state, including volatile
arguments, while independent subqueries and different FILTER/order/DISTINCT/
collation clauses remain separate. New native comparisons cover these rules.

| Stage | Passing tests | Aggregate execution | Join execution | Recursive execution | Window frame execution | Join preparation |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 12 (`benchmarks/results/m8-stage12-queries.json`) | 1,693 | 8.99× | 11.31× | 2.35× | 2.17× | 19.48× |
| 13 (`benchmarks/results/m8-stage13-queries.json`) | 1,693 | 9.23× | 10.54× | 2.41× | 2.14× | 15.46× |
| 14 (`benchmarks/results/m8-stage14-queries.json`) | 1,694 | 9.22× | 10.96× | 2.33× | 2.07× | 14.90× |
| 15 (`benchmarks/results/m8-stage15-queries.json`) | 1,695 | 9.54× | 11.06× | 2.34× | 2.10× | 14.87× |
| 16 (`benchmarks/results/m8-stage16-queries.json`) | 1,713 | 8.94× | 10.89× | 2.41× | 2.04× | 14.43× |
| 17 (`benchmarks/results/m8-stage17-queries.json`) | 1,722 | 9.48× | 10.89× | 2.26× | 2.15× | 15.02× |
| 18 (`benchmarks/results/m8-stage18-queries.json`) | 1,722 | 9.67× | 10.80× | 2.32× | 2.07× | 14.53× |
| 19 (`benchmarks/results/m8-stage19-queries.json`) | 1,722 | 9.61× | 11.50× | 2.31× | 2.16× | 14.85× |

**Final validation:** 1,722 tests pass, zero failures/skips; the complete Release
solution builds with zero warnings/errors. The 19 query scenarios match native
checksums/row counts in both phases. The eight full M1–M7 control sweeps preserve
179 scenarios each. The final report separates real preparation increases from
variable I/O/microbenchmark samples and keeps remaining targets open.

Final engine SHA-256:
`608d19890ed1f248b7686a60bfc634a5bee4e7badea0854689daa6832738ad10`.
Test log/TRX checksums, benchmark engines and every report checksum are recorded in
the evidence manifest (`benchmarks/results/m8-performance-manifest.json`).

M8 completion covers planner/operator families and the managed virtual-table
framework. The complete function/configuration inventory remains M9, remaining
public API work M10, and FTS4/FTS5/RTREE modules M11. Other platforms remain deferred.
Performance parity is not an M8 completion claim.

## Query architecture and executable acceptance map

The query compiler preserves SQLite's separation between binding/rewrites, access
planning, VM execution, B-tree cursors, pager and VFS. It uses the pinned source as
its semantic reference, not native SQL execution as an implementation fallback.
Simple prepared reads and writes retain their register programs. General SELECTs
execute `InitCoroutine`, `Yield`, `ResultRow`, `Goto`, `EndCoroutine` and `Halt`;
typed C# operators implement the inner native VM families below. There is no claim
of native opcode-number, bytecode-size or EXPLAIN-text identity.

| M8 task / native family | Managed implementation | Executable coverage |
| --- | --- | --- |
| Name resolution, flattening, pushdown, propagation, folding, scalar/correlated subqueries, row values, IN/EXISTS | `SqlSemanticValidator.*`, `Database.QueryRewrites`, `ExpressionRuntime.Subqueries`; cached results only for uncorrelated subqueries within one execution | `AdvancedQueryTests`, `SubqueryExecutionTests`, `UpstreamQueryRegressionsTests`, `RandomizedQueryTests` |
| INNER/COMMA/CROSS/LEFT/RIGHT/FULL, NATURAL/USING, nested FROM and null extension | Streaming join loops; USING bindings preserve affinity/collation, hidden columns, qualification and outer rowids; CROSS/outer barriers constrain enumeration | `AdvancedQueryTests`, `QueryPlannerTests`, `UpstreamQueryRegressionsTests` (join8/selectF2), randomized mixed-affinity joins |
| CTE coroutine/materialization, recursive work queues (`InitCoroutine/Yield`, `OpenEphemeral`, `Sequence`, queue insertion/removal) | `Database.AdvancedQuery`, `EphemeralQueue`, `EphemeralRowStore`; reused recursive registers, ordered/FIFO queues, UNION admission set | Advanced/upstream/recursive spill tests; limit termination, reset and interleaving |
| Aggregate `AggStep/AggFinal`, DISTINCT/FILTER/ORDER BY and bare min/max columns | Streaming `AggregateRows`, `QueryAggregate`, bounded distinct/order state, native-style `SumAccumulator`; aggregate ownership follows referenced source scope | Advanced aggregates, subquery aggregate-scope tests, numeric/window overflow and inverse tests |
| Window `AggStep/AggInverse/AggValue`, peers, rank/navigation and frame exclusion | `Database.Window*`; ROWS/RANGE/GROUPS, exclusions, bounded partitions and annotations; compatible LIMIT lookahead | `WindowQueryTests`, `QuerySpillTests`, upstream window1 and randomized tests |
| Access `SeekRowid/SeekGE/IdxGE/DeferredSeek`, covering/expression/partial indexes, skip-scan | Cached prepared paths, execution-owned cursor/key frames, exclusive seeks, decoded prefix checks and proven residual elimination; unproven terms remain | Planner/extended and QueryAccessResidual tests, one-page-cache interior/overflow records, WITHOUT ROWID primary/secondary scans |
| N-best joins, automatic indexes, OR rowsets, IN and LIKE ranges | Costed bounded enumeration; equality lookup with spill, identity deduplication, NULL-aware IN set, Unicode-safe prefix bounds, affinity/collation safeguards | Planner/extended tests, statistics and skew tests, automatic-index spill tests |
| ANALYZE/stat1/optimize/QPSG | `Database.Statistics`; full and bounded analysis, near-unique rounding, partial/empty indexes, attached schemas, growth/shrinkage eligibility; no STAT4 | `PlannerStatisticsTests`, planner/QPSG and bound-LIKE reprepare tests |
| Virtual `VOpen/VFilter/VColumn/VNext/VUpdate/VBegin`, callbacks and constraints | Managed module/table/cursor interfaces, eponymous/hidden arguments, costs/order/distinct/IN/RHS/collations, primary-key writes, conflict and transaction/savepoint lifecycle, shadow-table checks | `VirtualTableTests`, `VirtualTableContractTests`, best-index prepare tests |
| DISTINCT/compound `Found/NotFound/IdxInsert/RowSetTest` | `EphemeralKeySet` in-memory membership with managed B-tree spill; UNION/INTERSECT/EXCEPT preserve SQLite equality/representative rules | Advanced, row-value, random and spill tests; typed unordered multisets retain duplicate counts |
| `SorterOpen/SorterInsert/SorterSort/SorterNext`, temporary storage and workers | Stable `RecordSorter` runs, bounded fan-in merge, bounded ephemeral sets/lookup/row stores, asynchronous run writers | `QuerySpillTests`: workers 0/2, faults, cancellation/reset, cleanup and collation; worker default 0, maximum 8 |
| EXPLAIN/EQP, cookie/binding reprepare, counters | Actual driver instructions and attached pipeline; path/subquery/window/temporary-store descriptions; schema refresh preserves bindings | `QueryDiagnosticsTests`, `QueryPlannerExtendedTests`, existing schema/reprepare/statement tests |

Working-memory budgets apply per sorter, partition, queue or ephemeral structure,
not to the total connection heap. A single SQL value/record can exceed the budget;
SQL length limits still apply. Small structures remain managed objects, avoiding
record encoding until spill. Temporary storage uses the existing macOS VFS and
managed pager. Worker tasks own their run data and are drained on failure before
cleanup. SQLite's optional sorter mmap and optional scan-status APIs are not added.

`VmSteps` counts managed driver instructions or fused fast-path steps, so it is not
numerically comparable to `SQLITE_STMTSTATUS_VM_STEP`. Scan, sort, auto-index, run,
row and reprepare counters expose useful managed diagnostics. `SpillBytes` counts
encoded temporary payload writes, including rewrites/merge passes, not filesystem
allocation or WAL physical bytes. It covers sorters, DISTINCT/compound sets,
recursive queues, materialized CTEs, IN stores, automatic lookup and windows.

Preparation remains authoritative for authorization, vector widths, aggregate/
window placement, recursive CTE restrictions and planning. An immutable projection
template owns its instructions; execution alone allocates writable register cells.
Each statement owns its execution context, cursor lifetime and spill cleanup.
Reset cannot leak scalar results, parameter-derived IN sets or CTE materialization
into the next execution. Module registration and schema changes invalidate plans.
