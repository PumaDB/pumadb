# M18.0–M18.3: preparation, virtual planning and aggregate execution

Local macOS arm64, SDK 10.0.401 / runtime 10.0.12, pinned SQLite 3.54.0.
This batch preserves the original 448 synchronous identities, fixture sizes,
native build, cache budgets, WAL policies and full result consumption. Windows
and Ubuntu confirmation remains scheduled for M18.11.

**M18.0–M18.3 are complete.** The retained changes remove repeated preparation
work, simplify virtual setup and reduce covering-aggregate ownership. Both full
test configurations pass. The original-policy common-operation control has no
repeated >5% regression; default-runtime and cold-history flags are explained
and retained below. The overall M18 goals remain **241 below 1.2×** and
**361 below 1.6×**, with both unrounded ratios strictly below each threshold.

## Final original-policy comparison

The primary [448-case comparison](performance-m18-c6-full-scenarios.md) uses the
starting engine and final C6 (`2164be60`) in two reversed before/after pairs.
The identity ledger (`benchmarks/results/m18-c6-full-ledger.json`) preserves
all raw ratios, allocations, protected identities and lost threshold passes.
Later controls do not replace this population or improve its published counts.

| Strict cumulative threshold | Paired starting engine | C6 | Gained | Lost | Net |
| --- | ---: | ---: | ---: | ---: | ---: |
| <1× | 80 | **81** | 4 | 3 | +1 |
| <1.2× | 178 | **179** | 9 | 8 | +1 |
| <1.6× | 256 | **259** | 9 | 6 | +3 |
| <2× | 340 | **349** | 10 | 1 | +9 |
| <5× | 440 | **441** | 1 | 0 | +1 |

The disjoint buckets are **81 below 1×, 98 at 1–<1.2×, 80 at 1.2–<1.6×,
90 at 1.6–<2×, 92 at 2–<5×, and 7 at ≥5×**. Counts are unweighted and are
not an application-wide speedup. Source/work evidence supports the narrow gains
below; it does not attribute every threshold movement to implementation changes.
The overall M18 goals still need **62 additional <1.2× passes** and
**102 additional <1.6× passes**, net of losses.

| Inventory group | Cases | <1× | <1.2× | <1.6× | <2× | <5× |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Primitive controls | 69 | 37 | 57 | 66 | 68 | 69 |
| Storage controls | 37 | 7 | 21 | 27 | 34 | 36 |
| Shared preparation | 107 | 4 | 25 | 49 | 73 | 106 |
| Ordinary SQL/DML | 35 | 7 | 29 | 35 | 35 | 35 |
| Query/aggregate execution | 30 | 6 | 10 | 14 | 22 | 30 |
| JSON/scalar execution | 33 | 0 | 5 | 16 | 30 | 33 |
| Managed API | 14 | 2 | 4 | 9 | 14 | 14 |
| RTREE | 10 | 1 | 2 | 4 | 10 | 10 |
| FTS reads | 62 | 14 | 14 | 16 | 30 | 62 |
| FTS writes/merge | 39 | 3 | 9 | 15 | 21 | 34 |
| Transfer/maintenance | 12 | 0 | 3 | 8 | 12 | 12 |

Both ratios below come from the primary comparison, not the best pilot.
Managed-time changes compare matching before/after process observations;
negative percentages mean less elapsed time.

| Scenario | Starting / SQLite | C6 / SQLite | Managed time change | Allocation before→C6 |
| --- | --- | --- | --- | --- |
| Grouped aggregate preparation | 2.549 / 2.503× | 2.312 / 2.326× | −5.6 / −6.8% | 6,928→6,888 B |
| Grouped aggregate execution | 1.652 / 1.620× | 1.644 / 1.610× | −4.1 / −3.2% | 30,920→30,544 B |
| Correlated aggregate execution | 2.051 / 2.073× | 1.967 / 1.962× | −4.8 / −5.2% | 244,456→233,704 B |
| Covering aggregate execution | 1.370 / 1.223× | 1.174 / 1.165× | −9.1 / −12.5% | 4,592→4,168 B |
| JSON each preparation | 4.873 / 4.989× | 4.934 / 4.752× | −3.6 / −3.4% | 13,056→12,584 B |
| JSON tree preparation | 4.946 / 5.033× | 4.969 / 4.769× | −2.4 / −2.2% | 12,656→12,336 B |
| PRAGMA tables preparation | 2.167 / 2.190× | 2.067 / 2.085× | −4.1 / −6.1% | 5,944→5,752 B |
| Filtered covering median preparation | 2.749 / 2.625× | 2.655 / 2.437× | −6.0 / −8.4% | 4,760→4,704 B |
| Index-range median preparation | 2.809 / 2.943× | 2.650 / 2.503× | −6.5 / −9.8% | 4,528→4,472 B |

Filtered covering median execution remains **2.287 / 2.270×**, with managed
changes +0.6 / +0.8% despite lower allocation. General join execution remains
**2.295 / 2.328×**, with changes +0.7 / −0.9%. Neither is presented as a speedup.
The fast scan and INTERSECT controls remain **0.744 / 0.752×** and
**0.495 / 0.486×** respectively. Scalar text preparation has mixed timing
(+2.1 / −5.9%); retaining fewer lookups alone does not establish a time gain.

## Common operations

The closely paired 28-operation control (`docs/performance/performance-m18-c6-common-untiered-scenarios.md`)
uses the original untiered runtime, fixtures, full result consumption and WAL
policies. It has **no repeated >5% managed-time or ratio flag**. The largest
increase present in both pairs is 1.72%; smaller one-pair outliers remain in the
raw report. Supplemental counts never enter the 448 ledger.

| Operation | C6 / SQLite, two observations | Managed time change |
| --- | --- | --- |
| Prepared primary-key lookup | 1.078 / 1.069× | −12.8 / +1.4% |
| Batched insert, NORMAL | 1.167 / 1.143× | +2.5 / −3.5% |
| Batched insert, FULL | 1.082 / 1.070× | +0.8 / −8.0% |
| Single insert commit, NORMAL | 1.489 / 1.444× | +0.3 / −0.1% |
| Single insert commit, FULL | 1.253 / 1.193× | +1.6 / −4.4% |
| Indexed update, same rowid | 1.046 / 1.047× | +0.7 / +0.5% |
| Indexed update, changed rowid | 1.134 / 1.156× | −0.2 / −0.2% |
| Indexed update, interior pages | 1.040 / 1.044× | +0.0 / −0.1% |
| Indexed update, moving rowids | 1.001 / 1.007× | −1.6 / +0.1% |
| Indexed update, all values changed | 1.031 / 1.052× | +0.0 / −0.2% |
| Indexed update, interior/all values changed | 1.057 / 1.063× | +0.4 / −0.6% |
| Update with unaffected index | 1.152 / 1.167× | −1.2 / −0.7% |
| FTS4 term / changing update | 1.778 / 1.783×; 0.970 / 0.984× | −6.4 / −5.7%; −0.1 / +1.3% |
| FTS5 term / changing update | 2.461 / 2.485×; 1.101 / 1.097× | −3.9 / −3.0%; −0.2 / −4.2% |
| RTREE range | 1.861 / 1.798× | −2.8 / −1.0% |
| RTREE point | 2.006 / 1.938× | +3.9 / +1.7% |
| RTREE changing update | 1.703 / 1.609× | +5.6 / +0.8% |

## Default runtime and first use

The separate 295-case default-runtime history (`docs/performance/performance-m18-c6-default-scenarios.md`)
includes all 107 preparation cases and their affected execute/extension controls.
Its cumulative counts are **26 / 34 / 72 / 99 / 199**, versus paired starting
counts **25 / 34 / 75 / 97 / 200**. These measurements do not qualify or replace
the original untiered 448. The default common watchlist (`docs/performance/performance-m18-c6-common-default-scenarios.md`)
retains 28 cases separately, including a repeated FTS5 update flag.

Default runtime has substantial process-history sensitivity. In the
identical-engine common control (`docs/performance/performance-m18-c6-fts-identical-default-scenarios.md`),
the same C6 FTS5 update changes **+62.8 / +122.8%**. The
36-process FTS record (`benchmarks/results/m18-c6-default-fts-history.json`)
preserves original failures, every sample and both timing states. The
identical full-family control (`docs/performance/performance-m18-c6-extensions-identical-default-scenarios.md`)
also changes RTREE delete **−23.7 / +30.9%** and NORMAL batch updates
**−29.8 / +20.3%**. The same C6 binary's first pair measures deletes
**2.549→1.945 ms** and batch updates **3.220→2.262 ms**. See the
72 RTREE observations (`benchmarks/results/m18-c6-rtree-history.json`).
The original-policy RTREE follow-up remains within **−0.7 to +3.6%** for
these operations. This supports runtime-history attribution without claiming
an individual tiering event or changing warmups, JIT policy or fixture work.

First preparation and first complete step/consume/reset are retained for
**63 SQL workloads** under both runtime policies. A separately built harness
adds a clock around the existing first preparation and uses the existing first
execution validation. It measures the first SQL on that connection after fixture
setup, in original family order. It is not a fresh process for every SQL;
execution follows plan extraction. The harness and native shim are identical
between before/after engines and separate from the original 448 harnesses.

| Lifecycle history | Sum of 63 first prepares, starting→C6 ms | Sum of 63 first executions, starting→C6 ms |
| --- | --- | --- |
| Original policy, primary | 322.49 / 323.11→321.05 / 332.83 | 512.49 / 511.55→506.02 / 514.43 |
| Original policy, follow-up | 320.56 / 320.67→317.22 / 315.78 | 505.05 / 503.80→506.28 / 504.17 |
| Default runtime, primary | 109.20 / 108.09→108.58 / 107.65 | 262.67 / 259.81→263.65 / 263.86 |
| Default runtime, follow-up | 106.98 / 110.46→111.16 / 109.86 | 255.45 / 279.43→268.81 / 265.77 |

These sums describe the recorded observations; they are not application startup
latency or a throughput benchmark. Individual flags remain in the
qualification record (`benchmarks/results/m18-c6-qualification.json`),
including follow-up-only flags. The original-policy follow-up has no repeated
>5% first-execution increase. The default follow-up has several first-use and
recurring preparation/window timing shifts; these do not recur across all
histories. Its identical-engine lifecycle control itself flags first percentiles
**+12.1 / +42.3%**, first PRAGMA-index preparation **+18.5 / +23.9%**, and
recurring date/JSON preparation by more than 400% in one process. The controls
demonstrate why small numbers of default-runtime observations are not a stable
ranking of engine work.

One persistent cold flag has a more specific cause. In the full default family,
first JSONB aggregation allocates **3,662,200 B in both engines**, but C6 incurs
one collection during execution where the starting engine incurs none. The
first comparison is **3.716 / 4.169→5.136 / 4.866 ms**, and the follow-up
**3.636 / 3.786→4.805 / 4.679 ms**. Collections also move between preceding
format/JSON workloads. This is a real cold-time cost in that history, retained
as measured; reducing earlier allocations changes the collection boundary.

The isolated natural-GC control (`benchmarks/results/m18-c6-jsonb-cold-isolated-manifest.json`)
uses the same SQL/fixture and full first execution with no preceding built-in
workloads, no forced GC and no extra warmups. Both engines allocate **3,877,800 B**
including additional first-use initialization, with zero timed collections.
Execution changes **33.414 / 32.147→32.324 / 32.213 ms (−3.3 / +0.2%)**.
This supports allocation-history attribution rather than added JSON work or work
moved out of preparation. It does not replace the slower full-family cold values.
M18.4 should reduce the remaining JSON ownership itself, rather than trying to
place a collection outside one benchmark's clock.

All source/work counters preserve required visits and ownership. The original
448 has no repeated >10% flag, and common operations have no unexplained recurring
implementation loss in the retained controls. Default-runtime phase sensitivity,
the GC-boundary cost and residual threshold misses remain explicit limitations.

Lifecycle evidence: original policy (`docs/performance/performance-m18-c6-lifecycle-untiered-scenarios.md`),
original-policy follow-up (`docs/performance/performance-m18-c6-lifecycle-repeat-untiered-scenarios.md`),
default runtime (`docs/performance/performance-m18-c6-lifecycle-default-scenarios.md`),
default follow-up (`docs/performance/performance-m18-c6-lifecycle-repeat-default-scenarios.md`), and
identical default engine (`docs/performance/performance-m18-c6-lifecycle-identical-default-scenarios.md`).

## Complete virtual-query costs

The original extension and lookup families time execution with preparation
excluded. A separate 12-query control therefore records first preparation, first
complete execution, recurring preparation and recurring full execution for
FTS4/FTS5/RTREE/JSON/PRAGMA on one frozen, native-generated database image.
It uses the existing typed-result/checksum loop, three warmups and seven samples,
with two reversed before/after observations under each runtime policy. Both
engines use the same supplemental harness, cache budget and image. Typed result
hashes and row counts match SQLite; each engine's plans are unchanged before/after.

The table derives the cost of **one prepare/finalize plus one complete
step/consume/reset** from their separately measured per-operation times; it is
not a single combined stopwatch measurement. These are supplemental workloads,
not additional passes among the 448.

| Virtual workload | Original-policy complete cost / SQLite | Managed complete cost change | Default-runtime complete cost / SQLite |
| --- | --- | --- | --- |
| FTS4 term, all rows | 1.454 / 1.390× | −3.5 / −0.6% | 6.091 / 6.018× |
| FTS4 phrase, LIMIT 10 | 22.186 / 22.337× | −1.7 / +1.5% | 53.504 / 52.895× |
| FTS5 term, all rows | 1.537 / 1.522× | −2.6 / +0.1% | 6.096 / 6.282× |
| FTS5 prefix, reverse LIMIT 1 | 0.685 / 0.719× | −4.7 / −4.9% | 2.677 / 2.842× |
| FTS5 rank, LIMIT 10 | 1.233 / 1.259× | +0.3 / +1.8% | 5.854 / 6.013× |
| FTS5 empty match | 1.704 / 1.586× | +0.7 / −2.7% | 6.446 / 6.604× |
| RTREE point | 2.194 / 2.162× | −4.0 / −4.1% | 9.201 / 9.709× |
| RTREE range | 1.750 / 1.801× | −3.1 / −0.1% | 6.925 / 7.130× |
| Correlated JSON each | 2.575 / 2.612× | −1.6 / −0.9% | 12.810 / 13.132× |
| Outer-joined JSON each | 3.428 / 3.520× | −0.6 / +0.2% | 17.748 / 18.013× |
| PRAGMA tables | 1.424 / 1.447× | −1.4 / −1.8% | 5.395 / 5.507× |
| PRAGMA index columns | 3.247 / 3.226× | +0.2 / −0.4% | 10.983 / 10.269× |

Neither runtime's recurring phase control has a repeated >10% regression.
The supplemental default first PRAGMA-table prepare rises **0.547 / 0.503→
0.617 / 0.561 ms (+12.8 / +11.5%)**. This one-observation-per-process cold
flag remains in the record; it is not a recurring preparation or execution gain.
The slower FTS4 phrase/LIMIT case is retained as a future optimization target;
this setup cleanup does not change its matching algorithm. These supplemental
ratios have different fixture/history contracts from the original extension
watchlist and must not replace its measurements.

See the original-policy phases (`docs/performance/performance-m18-c6-virtual-lifecycle-untiered-scenarios.md`),
default-runtime phases (`docs/performance/performance-m18-c6-virtual-lifecycle-default-scenarios.md`),
and `virtualLifecycle` in the qualification record (`benchmarks/results/m18-c6-qualification.json`)
for the derived totals, first-use observations, allocations and exact fixtures.

## Reconstructable starting point

Source manifest (`benchmarks/results/m18-start-source-manifest.json`) retains
hashes for 4,286 on-disk files, including project/test/sample/fixture source,
generated inputs, tools, vendor sources, build configuration and native artifacts.
The actual archive is `artifacts/performance/m18-start-source.tar.gz`, SHA-256
`59bf043ecddda21ab9b0835ce1e65f30e47a29a769685624f3cfad0a46f3342a`.
Every archived file was read back and verified against its digest. Build outputs,
historical benchmark results, Git metadata and the unrelated alternative project
under `tmp/` are excluded. The archive includes uncommitted project inputs when
present; it does not depend on a commit alone.

Extract to a separate directory, restore the projects, rebuild the native helpers
with the platform's documented toolchain, and build `PumaDB.slnx -c Release`.
Do not copy macOS dylibs to another OS as its reference implementation. The six
macOS Release harnesses are separately frozen in `artifacts/performance/m18-start`.
Candidate archives retain those exact harness DLLs and the unchanged native oracle.

The rebuilt starting engine is `795bb047ac3fe92ca1b89de055502cf1ecf6e5a3c2b6c507153ad333b572f814`.
Its production source hashes and SDK match the retained M14 engine; its binary
hash differs after rebuilding. All implementation comparisons therefore use the
new frozen starting binary, rather than silently treating the old measurements
as a current before measurement.

The fresh baseline (`docs/performance/performance-m18-start-scenarios.md`) measures all 448 cases
twice in reversed family order: **85 / 176 / 255 / 344 / 439** below
**1× / 1.2× / 1.6× / 2× / 5×**. The older planning counts remain
**81 / 179 / 256 / 343 / 440**. This refresh is not an optimization result.
Raw reports retain native/managed samples, dispersion, allocations and available
GC/latency/I/O telemetry. No macOS case is unavailable.

The 28-operation common watchlist has fresh
untiered (`benchmarks/results/m18-start-common-manifest.json`) and
default-runtime (`benchmarks/results/m18-start-common-default-manifest.json`)
anchors. All 81 historically faster-than-native identities remain explicitly
protected in the M18 ledger, even when a fresh measurement crosses 1×.

## Source comparison and retained implementation

### Shared preparation

SQLite [resolve.c](../../vendor/sqlite/source/src/resolve.c) classifies functions
and preserves aggregate/window properties while resolving expressions;
`sqlite3SelectPrep` in [select.c](../../vendor/sqlite/source/src/select.c) avoids
repeating completed preparation. PumaDB previously performed built-in catalog
lookups again through `CallExpression.FunctionInfo`, and maintained separate
aggregate-name classifiers in `IsAggregate` and `AggregateCall`.

Resolved calls now retain their function definition. A custom function still
takes precedence; semantic rebinding overwrites the retained definition. Both
aggregate consumers use the same classification. There is no global expression
cache and no statement-string cache.

Retaining those facts has a small allocation cost: the text-function fixture
goes from **6,144 to 6,216 B/prepare**, and numeric functions from **6,104 to
6,192 B/prepare**. This is owned AST metadata, not a new unbounded cache. Virtual
setup removes more allocations elsewhere: JSON `each` goes **13,056→12,584 B**,
JSON `tree` **12,656→12,336 B**, and PRAGMA tables **5,944→5,752 B**. Both costs
and savings stay in the measurements; lower lookup counts alone are not the gate.

Resolution also records parameter-sensitive LIKE expressions on the existing
scope/plan. The existing scalar-value proof excludes subqueries, so those plans
skip a second expression walk that only searched for child queries and LIKE
parameters. ON scopes propagate the fact, flattening combines parent/child facts,
and provisional CTE/value anchors conservatively retain the general walk when a
restored ORDER BY was outside their proof. Unvalidated trees and row/subquery
trees keep the original traversal. Function, schema, authorizer and collation
invalidation still reprepare through the normal semantic pass.

Dependent access binding uses a bounded view of the immutable metadata source
array instead of a LINQ iterator and copied prefix array. The outer scope and
prefix length are unchanged; each bound operand retains its correct lexical depth.

See [QueryPreparation](../../src/PumaDB/Api/Database.QueryPreparation.cs),
[semantic resolution](../../src/PumaDB/Vm/SqlSemanticValidator.cs),
[query rewrites](../../src/PumaDB/Api/Database.QueryRewrites.cs), and
[function expressions](../../src/PumaDB/Sql/SqlExpression.cs).

### Virtual planning and setup

SQLite [whereexpr.c](../../vendor/sqlite/source/src/whereexpr.c) retains term
dependencies, while [where.c](../../vendor/sqlite/source/src/where.c) builds
usable constraints and column-demand masks for `xBestIndex`. PumaDB's
[VirtualPlanner](../../src/PumaDB/Api/Database.VirtualPlanner.cs) was allocating
single-value arrays even for reversed comparison sides that failed the source
test. Recursive availability delegates also captured a frame for each term.

The source/operator test now precedes value-array ownership. Availability uses
one ordinary recursive helper, retaining the RTREE MATCH-constructor exception.
Private term records are value types, and LIMIT eligibility reuses the resolved
aggregate fact. Explicit unusable constraints, hidden arguments, BETWEEN pairs,
IN handling and callback ordering retain their contracts.

The existing private reusable cursor/frame remains the shared adapter path.
Its argument cells, row scratch and reader registration already have execution
lifetimes matching `VFilter`/`VColumn`/`VNext` in
[vdbe.c](../../vendor/sqlite/source/src/vdbe.c). No second join executor or
speculative cursor flag was added. Public callback modules retain their original
wrapper, exception translation and reentrancy behavior. The previously rejected
sparse general virtual-column loop was not reintroduced.

### Covering aggregates and numeric inputs

SQLite's `OP_Column`, `OP_DeferredSeek` and `AggStep` feed prepared registers to
an accumulator. PumaDB's existing fused scans already decode covering cells
directly, so another evaluator would duplicate their work and ownership rules.

[AggregateScan](../../src/PumaDB/Api/Database.AggregateScan.cs) now binds grouped
index operands through the existing immutable operand map, rather than rebuilding
them on every invocation. Each execution still owns its cells and accumulators.
The fresh accumulator array can be rebound in place before consuming input;
there is no need to clone it speculatively. An operand outside the covering
cursor restores the ordinary bound states before scanning. This fallback can
allocate another state array, but never observes a partly consumed accumulator.
COUNT's kind is classified once instead of comparing its name per input row.

[SumAccumulator](../../src/PumaDB/Vm/SumAccumulator.cs) borrows numeric cells by
readonly reference. Only text needs the existing numeric-affinity conversion,
matching `sqlite3_value_numeric_type`/`sumStep` in
[func.c](../../vendor/sqlite/source/src/func.c). Integer overflow, compensated
floating summation, NULL handling, inverse steps and finalization are unchanged.

No required input visits, corruption checks, predicates, error paths or output
copies were removed. Public result arrays and values retain ownership. Join
frames were already reused effectively; there is no revival of M17's rejected
root-array reuse or separate bound join-loop pilots.

## Candidate history

Each comparison uses two reversed before/after pairs, clean Release engines and
the same frozen harness. These smaller populations are not additional scenarios.

| Candidate | Scope | Observation |
| --- | --- | --- |
| C1 | Function classification and metadata prefixes; 170 cases | +1 net below 1.2×, +3 below 1.6×; JSONB mutation preparation had a repeated 6.5–6.6% managed-time flag. |
| C2 | Adds the proven-scalar preparation walk removal; 170 cases versus start | +2 net below 1.2×, +8 below 1.6×; no repeated >5% managed-time or ratio increase. |
| C3 | Virtual planning; 228 cases versus C2 | JSON/PRAGMA preparation saves 120–368 B/call, with small time gains. Covering-range, math preparation and some storage/FTS observations require follow-up; all raw flags remain. |
| C4 | Aggregate execution; 126 cases versus C3 | Correlated aggregate execution −6.7/−6.7%; covering aggregate control −10.3/−11.3%; grouped aggregate −4.4/−4.6%. Window-rank timing requires follow-up. |
| C5 | Conservative invalidation for restored CTE/value ORDER BY | Restores the conservative ORDER BY walk; retained qualification history before the C6 frame cleanup. |
| C6 | Static aggregate operand binding | Removes `path`/`encoding` from the iterator's captured struct, saving 16 B per indexed aggregate invocation; final combined candidate. |

Raw comparisons: C1 (`benchmarks/results/m18-c1-preparation-summary.json`),
C2 (`benchmarks/results/m18-c2-preparation-summary.json`),
C3 (`benchmarks/results/m18-c3-virtual-summary.json`),
C4 (`benchmarks/results/m18-c4-execution-summary.json`).
The C4 correlated workload allocates **234,728 B/execution**, down from 244,456;
the covering aggregate control uses **4,184 B**, down from 4,592.
C6 reduces these further to **233,704 B** and **4,168 B** respectively.
The compiler-frame inspection (`benchmarks/results/m18-aggregate-layout-r2.json`)
shows aggregate iterator `MoveNext` IL shrinking from 4,103 to 3,945 bytes.
This is a captured value-type frame within the iterator, not a separate heap
closure. C3 already captured these fields: the initial suspicion that C4 had
introduced the capture was disproved. The cleanup removes existing overhead;
it does not explain all default-runtime median timing changes.

`tools/report-m18.py` reports each identity's planning/baseline/current threshold
status, gross gains, lost passes and net movement. Its five cumulative counts
and six disjoint buckets never double-count cross-cutting work. Every repeated
>5% change and every lost pass remains reviewable. Historical M17 rejected
pilots and M14's identical-engine point-read timing flag are labelled separately.

## Attribution and correctness

The initial preparation profile separates tokenization/grammar, AST construction,
resolution, loop planning, query binding and statement ownership:
initial manifest (`benchmarks/results/m18-start-phases-manifest.json`).
Resolution accounts for roughly 23–41% of the instrumented recurring function
preparations; binding for 33–46% of many aggregate preparations. Loop planning
accounts for 51% of join preparation and 29–39% of correlated JSON preparation.
These are instrumented phase observations, not clean CPU percentages.

`tools/run-m18-diagnostics.py` rebuilds the exact frozen sources in a separate
directory and adds explicit probes for metadata, aggregate binding, virtual
planning, bound-operand construction and covering-row mapping. It never edits
production sources or supplies acceptance timings. The
baseline probe receipt (`benchmarks/results/m18-start-probes-r2-manifest.json`)
records original/overridden source hashes and the separate instrumented engine.
Its nested timing scopes overlap and include fixture/first-use work.

The paired counter report (`benchmarks/results/m18-c6-work-summary.json`)
validates the same SQL, fixtures, operations, native build and harness sources.
All 15 matched runs preserve decoded fields, record decodes, cursor seeks, join
frames, owned rows, aggregate input/inverse steps, covering-row maps and virtual
argument cells. Representative reductions are:

| Work | Starting | C6 | Unit |
| --- | ---: | ---: | --- |
| Text-function catalog lookups | 8 | 4 | Per prepare |
| Grouped count/sum catalog lookups | 4 | 2 | Per prepare |
| Grouped aggregate extra expression visits | 7 | 0 | Per prepare |
| Correlated aggregate extra expression visits | 7 | 2 | Per prepare |
| Derived aggregate extra expression visits | 13 | 0 | Per prepare |
| JSON `each` extra expression visits | 14 | 0 | Per prepare |
| Grouped aggregate speculative state clones | 81 | 0 | Instrumented process |
| Correlated aggregate speculative state clones | 2,624 | 0 | Instrumented process |
| Filtered covering median state clones | 321 | 0 | Instrumented process |
| Index-range median state clones | 641 | 0 | Instrumented process |

Process totals include fixture work and warmups; they are not per-call counts.
For example, the correlated run still decodes 519,336 fields and owns 5,248 rows,
and the JSON `each` run still evaluates 10,368 virtual argument cells. The
retained mapping/row counts explain why this batch does not claim to eliminate
the remaining general cursor, remapping or immutable-result costs.

New native differential tests cover function kinds and invalid aggregate usage,
parameter rebinding through joins/flattening/CTEs, complex JSON dependencies,
outer joins, mixed numeric/NULL/text/blob inputs, overflow and correlated covering
fallbacks. Existing tests cover callback order, authorization, collations, limits,
full SQL/tails, wide virtual columns, reset/cancellation, simultaneous statements,
spilling, windows and ordered aggregates.

Both complete solution configurations pass on the final C6 production sources:

| Suite | Debug passed | Release passed | Existing nonexecuted cases per configuration |
| --- | ---: | ---: | ---: |
| Engine | 4,106 | 4,106 | 15 |
| SQLite parity | 13,611 | 13,611 | 188 |
| Samples | 99 | 99 | 0 |
| Async consumers | 72 | 72 | 0 |
| Total | 17,888 | 17,888 | 203 |

The engine total includes **31 new cases** in
[planning tests](../../tests/PumaDB.Tests/M18PlanningTests.cs) and
[aggregate tests](../../tests/PumaDB.Tests/M18AggregateTests.cs). The 15
nonexecuted engine entries are 12 other-platform cases and three explicit
performance experiments; NUnit's console prints only the 12 skipped cases.
The validation receipt and compressed TRX files (`docs/testing/results/m18/validation-c6.json`)
retain source/native/test-assembly hashes, all outcomes and every existing
exclusion. No new exclusion was introduced.

Additional invalidation/ownership coverage comes from
[M17PreparationTests](../../tests/PumaDB.Tests/M17PreparationTests.cs)
(including scalar-to-aggregate registration replacement and authorization),
[PreparationLifetimeTests](../../tests/PumaDB.Tests/PreparationLifetimeTests.cs)
(schema/index replacement, collation and reentrant virtual argument maps),
[virtual-column tests](../../tests/PumaDB.Tests/M17VirtualColumnTests.cs),
and the existing aggregate, percentile, window and spill suites. These run in
both complete configurations; previous-platform results are not substituted.

One new NOCASE fixture initially compared the arbitrary spelling of a group
representative (`a` versus `A`). Its projection now normalizes that spelling
while still testing NOCASE grouping and ordered/distinct aggregates. No engine
semantics or existing expectations were weakened. The first diagnostic run
stopped on its own report validator's assumption that every legacy preparation
row has a `status` field; its raw outputs remain, and the corrected run is `r2`.
The first isolated lifecycle harness omitted the native VFS content normally
copied by a project reference. It failed before opening the database; the `r2`
builder copies the frozen shim and retains its hash. The first common-control
manifest omitted its fixed repeat count; both original manifests and the
explicit metadata corrections are retained, with raw timing reports unchanged.
The supplemental virtual lifecycle runner initially omitted per-run engine/harness
hash fields required by the common reporter. Its original manifest is retained;
the corrected manifest adds those hashes from the already validated binaries.
Its SQL results and timing reports were unchanged.

## Retained regression investigations

The [C6 review](performance-m18-c6-regressions.md) covers all **23 distinct primary
identities** with a lost pass or repeated >5% flag, all 81 protected identities,
and 15 supplemental populations. The full primary counts are never replaced by
follow-ups. Original-policy identical FTS timing itself changes `detail-column`
by **+11.2 / +10.0%** on a roughly 40–47 µs operation, close to the follow-up's
new **+12.7 / +14.4%** flag. Historical and new default/cold flags remain visible.

The C5 full gate and its 352-case complete-family follow-up (`docs/performance/performance-m18-c5-regression-repeat-scenarios.md`)
remain separate histories. Neither favorable repeats nor diagnostic controls
replace their original ratios or erase lost threshold passes.

| C5 flag | Additional evidence | Assessment |
| --- | --- | --- |
| Exact-span decoding: managed +23.4/+24.8% | Complete-family repeat −12.6/−0.7%; unchanged codec source. The identical-engine codec control itself flags wide-constant encoding +22.3/+21.7%. | Microbenchmark variability is substantial; the original flag remains recorded. No codec specialization was introduced for this SQL work. |
| Protected numeric record decoding: +7.1/+5.9% | Complete-family repeat −1.2/−0.7%. | No repeated recurring slowdown in the follow-up. |
| Protected owned B-tree scan: +8.6/+6.5%, then +9.5/+6.9% | Same 2,882,600 B and three Gen0 collections across each seven-sample history. The median selects the slowest of four non-GC samples. Identical-engine control −2.2/+7.3%; longer complete-family control +1.0/−1.3%. | Short-sample median sensitivity; the longer control preserves owned payloads and required visits. Original scan ratios are still counted as measured. |
| Window rank: +7.9/+8.1% | Complete-family repeat −0.5/+4.1%; isolated 32× execution control −2.7/+6.4%, identical engine −7.2/+8.1%. | No repeatable additional execution work. The isolated control is supplemental, not a replacement for the original workload. |
| Protected sliding percentile: +6.4/+5.0% | Complete-family repeat −6.8/−11.4%. | The original algorithm, input visits and ownership remain intact. |
| Default-runtime FTS5 short-history updates: +125/+140%, then +121/+95% | The unchanged starting binary exhibits both fast-read/slow-update and slow-read/fast-update states. The C6 paired observations cover both states with update time −2.6/−2.5%. | Process-history sensitivity, consistent with tiered compilation; not a candidate-specific write regression. No JIT policy or warmup rule was changed. |
| Default median execution: initial +23–44% across three cases | Follow-up changes −0.4% to +0.5%; lifecycle history also does not repeat the flag. C3 and C5 have the same captured frame fields. | The initial capture explanation was disproved. C6 independently reduces frame ownership by 16 B; large default timing shifts are retained as runtime-history evidence. |

Supporting controls: identical codecs (`docs/performance/performance-m18-c5-codecs-identical-scenarios.md`),
identical B-tree (`docs/performance/performance-m18-c5-btree-identical-scenarios.md`),
longer B-tree samples (`benchmarks/results/m18-c5-btree-long-manifest.json`),
longer window execution (`benchmarks/results/m18-c5-window-control-manifest.json`),
identical window execution (`benchmarks/results/m18-c5-window-identical-manifest.json`),
paired default common operations (`docs/performance/performance-m18-c5-common-default-paired-scenarios.md`),
and default-family follow-up (`docs/performance/performance-m18-c5-default-repeat-scenarios.md`).

The 28-process FTS history (`benchmarks/results/m18-default-fts-history.json`)
retains every sample from C1/C2/C3/C4/C5/C6 comparisons. In one unchanged starting
engine's two observations, the FTS5 read takes **14.630 / 53.599 ms** and its
subsequent update takes **5.340 / 2.402 ms**. C6's matched before/after updates
are **4.702→4.581 ms** and **2.470→2.408 ms**. This establishes sensitivity to
process history; it does not identify an individual JIT event. Read gains are
not used to compensate for a write loss, and these filtered histories never
change the 448 denominator.

The codec code-generation capture (`benchmarks/results/m18-c5-codegen-codegen.json`)
finds matching complete listings for varint `Length`. The larger loop listings
fail the tool's strict completeness check, so their validated sizes/hashes remain
null; this report does **not** claim complete machine-code equivalence from them.
Native-time changes also explain several FULL/WAL and incremental-merge ratio
flags. Durability, checkpoint policy, bounds checks and the native reference
remain unchanged; their raw flags remain in the ledgers for subsequent M18 work.

## Remaining opportunities

- Shared preparation still pays for a separate command AST, lexical resolution
  and general access planning. The retained facts remove walks, not those stages.
- Function facts could use a more compact representation if retained AST bytes
  become a measured bottleneck; avoid adding flags merely to save a small field.
- General dependency-mask and demanded-column caching needs a demonstrated
  saving large enough to justify state and rewrite invalidation; existing
  metadata and selected access paths already retain many of these facts.
- Virtual execution still pays for argument evaluation, reader registration,
  JSON traversal and immutable output ownership. This batch simplifies setup;
  JSON representation work belongs to M18.4.
- Joins, derived/compound queries and covering scans retain iterator, decoding
  and owned-output costs. New join executors or result-array reuse remain rejected.
- Filtered covering median remains above 2×; the percentile algorithm and its
  already-fast unsorted/grouped/window controls are preserved.
- FTS reads/mutations, RTREE callbacks and storage still require their later M18
  tasks. This batch cannot close the milestone's 241/361 numerical goals.
- The supplemental FTS4 phrase with LIMIT 10 remains about 22× under the original
  timing policy. Investigate matching/output demand before considering new caches;
  retain it separately from the original 448 and FTS5 targets.
