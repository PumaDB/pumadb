# M18 research: improve coverage without slowing established fast paths

This is a planning/source-review result, not a new performance run or an implemented
optimization. It uses the retained M14 macOS measurements, the current C# sources,
the pinned SQLite 3.54.0 sources, and the accepted/rejected M15–M17 experiments.
The [M18 roadmap](../archive/todo-m18-m19-2026-11-01.md) defines the work. The generated
[448-row inventory](performance-m18-planning-inventory.md) and
JSON data (`benchmarks/results/m18-planning-inventory.json`) preserve the exact
identities, two ratios, required reductions and disjoint opportunity groups.

## Goal and what the evidence permits

Current cumulative counts are **81 / 179 / 256 / 343 / 440** below
**1× / 1.2× / 1.6× / 2× / 5×**. Each pass requires both unrounded runs strictly
below its threshold. The milestone goals mean **at least 241 below 1.2× and 361
below 1.6×**: **62 and 105 net new passes**, after subtracting lost passes.

The 77 scenarios between 1.2× and 1.6× offer candidates for the first goal. The
87 between 1.6× and 2× cannot satisfy the second goal alone: at least 18 current
≥2× scenarios must also cross below 1.6× even if every one of those 87 improves.
Moving a few borderline ratios is insufficient. With unchanged native times,
even a hypothetical 25% reduction in every managed scenario would produce only
356 below 1.6×; 30% would produce 369. This is arithmetic sensitivity, not a
forecast that a uniform speedup is available.

The core Release assembly is still the one measured by M14. The async follow-up
changed only `PumaDB.Async`; its gains do not contribute to these counts. Its
[identical-binary point-read control](performance-m14-async-optimization.md#synchronous-protection)
also shows why a historical ratio shift alone is insufficient evidence of a
code improvement or regression. M18.0 must freeze a fresh same-session baseline
before implementation. The existing goal counts remain fixed if that refresh
moves a few marginal rows.

## Ranked opportunity groups

Groups are disjoint. Their misses are the maximum available coverage, not an
estimate of achievable gains. Priority reflects shared work, plausible reductions,
contract risk and complexity, as well as the number of scenarios.

| Priority | Group | Scenarios | Current <1.2× / <1.6× | Remaining <1.6× | Additional <1.6× passes if each miss improved 20% | Assessment |
| --- | --- | ---: | ---: | ---: | ---: | --- |
| 1 | Shared SQL preparation | 107 | 25 / 48 | 59 | 24 | Largest shared opportunity; prefer fewer traversals and plan-owned facts over another parser or cache |
| 1 | Query and aggregate execution | 30 | 9 / 14 | 16 | 8 | Reuse existing frames and covering inputs; medium correctness risk |
| 1 | JSON and scalar execution | 33 | 5 / 16 | 17 | 13 | Several 1.6–2× paths; target copied bytes and repeated conversion, not weakened validation |
| 2 | FTS reads | 62 | 14 / 16 | 46 | 13 | Large coverage and absolute work, but important warm-cache and ownership risks |
| 2 | RTREE | 10 | 2 / 4 | 6 | 6 | All six misses could cross with <20% lower elapsed time; packed traversal already exists |
| 2 | Managed callbacks/API | 14 | 4 / 10 | 4 | 4 | Four <1.6× misses; retain reentrancy, errors and already-fast bind/column paths |
| 3 | Transfer and maintenance | 12 | 1 / 7 | 5 | 4 | Useful near-boundary work; page-size-conversion contracts limit equivalence |
| 3 | FTS writes and merge | 39 | 8 / 12 | 27 | 8 | Largest ratios often need 50–80% cuts and a representation change; investigate after cheaper shared costs |
| Protect; selective follow-up | Storage controls | 37 | 21 / 27 | 10 | 7 | Optimize only demonstrated production overhead; preserve WAL and lock contracts |
| Protect; selective follow-up | Primitive controls | 69 | 58 / 67 | 2 | 0 | Low <1.6× coverage yield, with many fast controls at risk |
| Protect | Ordinary SQL/DML | 35 | 32 / 35 | 0 | 0 | Point reads/writes and indexed writes are regression controls, not a source of <1.6× gains |

Confidence is higher that the following redundant work exists than that removing
it will achieve every numeric target. Past pilots often passed correctness and
reduced allocation while losing throughput in complete families. Each proposal
therefore starts with an isolated measurement and has an explicit rejection gate.

## 1. Shared preparation: remove work once for many callers

The 107 scenarios combine 44 M5 fixtures with 63 query/built-in/parity preparation
rows. Examples include table-point preparation **1.51–1.60×**, core-text
preparation **2.10–2.11×**, percentile preparation **3.42–3.51×**, joins
**3.98–4.07×**, and JSON table-function preparation **3.62–5.29×**.

[`Database.QueryPreparation`](../../src/PumaDB/Api/Database.QueryPreparation.cs)
already retains source metadata, selected access paths, aggregate shortcuts and
bound operands. It still visits query expressions to discover binding sensitivity,
subqueries, windows, demanded columns and bound aggregate inputs. The dependent
join context creates a prefix array with `Take(i).ToArray()`.
[`Database.VirtualPlanner`](../../src/PumaDB/Api/Database.VirtualPlanner.cs) checks
argument availability while constructing virtual constraints.
[`SqlSemanticValidator`](../../src/PumaDB/Vm/SqlSemanticValidator.Queries.cs) retains
some scalar/function facts but still has multiple compound/source/argument walks.

SQLite's [`sqlite3SelectPrep`](../../vendor/sqlite/source/src/select.c) checks
`SF_HasTypeInfo` before revisiting a prepared SELECT;
[`sqlite3ResolveExprNames`](../../vendor/sqlite/source/src/resolve.c) records
aggregate/window properties during resolution, and
[`wherePathSolver`](../../vendor/sqlite/source/src/where.c) uses selected loop
objects and bounded path storage. These are comparisons of mechanisms, not claims
that the managed planner can skip SQLite's validation work.

Start with missing dependency/demand facts attached to the existing owned plan,
reuse a bounded source-prefix view, and consolidate repeated classification and
aggregate binding. Rewrites must invalidate or recompute their facts; schema,
function, collation, authorizer and bound-parameter changes retain current behavior.
Measure each phase and first execution to prevent moving work out of prepare.
Do not reimplement metadata reuse that is already present.

[`SqlParser`](../../src/PumaDB/Sql/SqlParser.cs) already feeds Lemon during
tokenization, while semantic command construction remains a later pass. Replacing
that with semantic grammar reductions could be a larger project, but is **not a
low-complexity first target**. No statement-string memoization, second parser,
lossless-parser removal or grammar/diagnostic bypass is proposed.
The [M17 source review](performance-m17-source-review.md) records the earlier
phase measurements and rejected traversal/compilation-policy pilots.

## 2. Shared execution and numeric aggregate inputs

Aggregate execution is **1.61–1.67×**, covering range **1.79×**, expression-index
execution **1.78–1.92×**, and filtered covering median **2.26–2.27×**. Their input
loops offer more direct opportunities than replacing the percentile algorithm:
unsorted/distinct/grouped/sliding percentile controls already run near or faster
than native.

[`Database.AggregateScan`](../../src/PumaDB/Api/Database.AggregateScan.cs) already
binds numeric inputs, uses covering cursors and keeps execution-owned accumulators.
Investigate remaining index-cell remapping, duplicate residual evaluation and
row-array ownership at existing boundaries. Likewise,
[`Database.QueryPipeline`](../../src/PumaDB/Api/Database.QueryPipeline.cs) still
materializes output arrays in general paths. SQLite's `OP_Column`, `OP_AggStep`,
`OP_ResultRow` and `OP_DeferredSeek` provide the source comparison in
[`vdbe.c`](../../vendor/sqlite/source/src/vdbe.c).

Reuse private scratch only while an execution owns it. Public rows, simultaneous
statements, correlated subqueries, callbacks and mutation restoration must remain
independent. Keep mixed numeric values, NULL, overflow, collation, aggregate error
order, every required input visit, memory limits and spill behavior. Prefer
removing an intermediate mapping in the existing loop to adding another executor.
M17's root result-array reuse regressed correlated queries **58–78%**; its separate
bound-join loop failed to justify its complexity. Both remain rejection controls
in the [execution report](performance-m17-execution.md).

## 3. JSON: reduce owned bytes and setup, preserve semantics

Text extraction is **1.69–1.71×**, mutation/patch/pretty about **1.83–1.96×**,
JSON aggregates **1.79–1.86×**, JSON each **2.44–2.56×**, and filtered key traversal
**2.73–2.77×**. JSONB construction at **1.216–1.218×** is a separate near-1.2×
opportunity. Preparation gains for these functions belong to group 1.

[`JsonTableModule`](../../src/PumaDB/Json/JsonTableModule.cs) already uses an offset
stack, reuses cursors, delays key decoding and avoids paths when unused. Its filter
still owns input and constraint values, resolves the root, and goes through the
general virtual-table adapter. [`JsonBinary.Paths`](../../src/PumaDB/Json/JsonBinary.Paths.cs)
rebuilds edited ancestors and copies replacement bytes.
SQLite [`json.c`](../../vendor/sqlite/source/src/json.c) supplies `jsonEachNext`,
`jsonEachFilter`, `jsonLookupStep` and its edit-buffer comparison.

First measure parsing, conversion, path lookup, adapter setup and result ownership
separately on constant **and changing** inputs. Remove duplicate conversions and
use a single scoped output builder for supported multi-edit paths if that replaces
copies in the existing implementation. Keep public input immutable and enforce
all existing malformed-input, duplicate-label, JSON5, subtype and error-order
contracts. Do not enlarge caches or skip unused malformed tails to improve timing.
The M17 default-runtime extraction regressions make full-family/default-runtime
confirmation mandatory even when an isolated untiered case improves.

## 4. FTS reads: demand-aware positions and one content lookup

Broad cold FTS5 scans remain **3.36–3.49×**, broad warm scans **2.41–2.44×**, and
offset reads **3.03–3.06×**. Several narrow warm reads are already **0.15–0.58×**.
Both sets must improve or hold their performance together.

[`Fts5PostingStream.Next`](../../src/PumaDB/Extensions/Fts5PostingStream.cs)
decodes positions into cache-admission lists even if a rowid-only consumer never
requests them. The existing lazy-admission option can abandon the cache, which is
not sufficient if it sacrifices subsequent warm reads. Investigate an extension
of the existing bounded cache entry that retains validated encoded position spans
and rowids, materializing only demanded positions. Account for retained backing
pages/arrays and the first later phrase/rank consumer; do not merely defer an
unmeasured cost or maintain two complete posting graphs.

[`FtsModule.Content`](../../src/PumaDB/Extensions/FtsModule.cs) still obtains owned
rows through shadow SQL; a point probe and subsequent content demand can duplicate
work. Consider one private positioned content cursor using the existing prepared
statement machinery, retaining lazy authorization, external/contentless behavior,
callbacks, resets and schema invalidation. For FTS4 prefixes/phrases, measure direct
sorted doclist consumption against the existing `ReadQueryIndex4` maps before
adding an iterator abstraction. Compare the pinned
[`fts5_index.c`](../../vendor/sqlite/source/ext/fts5/fts5_index.c),
[`fts5_main.c`](../../vendor/sqlite/source/ext/fts5/fts5_main.c), and
[`fts3.c`](../../vendor/sqlite/source/ext/fts3/fts3.c).

These changes have substantial potential but higher state/lifetime risk than
preparation work. Keep cold first row, cold completion, repeated warm consumption,
signed/reverse rowids, column/detail modes, prefix unions, tombstones, pending
changes, phrase/rank/auxiliary users and native-written images. The
[M17 revisit](performance-m17-revisit.md) rejects extra winning-run state,
borrowed shadow binds alone, sparse general virtual-column iteration and lazy
auxiliary dictionaries after broader regressions. Do not repeat those edits
without a different measured cause and smaller shared mechanism.

## 5. RTREE, callbacks and selective maintenance

RTREE point/range reads are **1.89–1.93×**, insert/delete **1.77–1.94×**, while
changing updates are near **1.57–1.62×** and unchanged updates are **0.66–0.68×**.
[`RtreeCursor`](../../src/PumaDB/Extensions/RtreeCursor.cs) already traverses packed
coordinates and [`RtreeReadNodes`](../../src/PumaDB/Extensions/RtreeReadNodes.cs)
has bounded read ownership. Investigate residual coordinate conversion and
virtual/shadow setup, using [`rtree.c`](../../vendor/sqlite/source/ext/rtree/rtree.c)
as reference. Do not redesign splitting or increase cache allowances to obtain
these six coverage opportunities. Preserve tiny/zero-cache, geometry, changing
mutation and native integrity controls.

Aggregate callbacks are **1.93–1.98×**, collation sorting **1.93–1.96×**, and
scalar callbacks cross **1.6×**. Reuse existing execution-owned argument/context
storage and avoid repeated encoding only with correct reentrant ownership.
[`ManagedAggregate`](../../src/PumaDB/Api/ManagedAggregate.cs) and SQLite's
[`vdbeapi.c`](../../vendor/sqlite/source/src/vdbeapi.c) are the starting points;
guards and exception boundaries are observable contracts, not removable overhead.

Generated transfer and VACUUM contain several smaller threshold gaps. Use existing
streamed transfers, bounded scratch and fresh-output batches before considering
a second rebuild path. Cross-page backup performs logical conversion with a
different native contract; preserve that caveat. The
[M17 maintenance review](performance-m17-late.md#remaining-optimization-candidates)
also records why general checkpoint batching was rejected.

## Lower-priority work and complexity limits

FTS pending terms still contain strings, ordered document maps and position lists.
Its compact-producer opportunity is real, but native comparisons above 5× often
require over 70% lower managed time to reach 1.6×. A new representation must replace
work across ingestion, query, undo, flush and merge, not add an encode/decode layer.
Start with measured repeated copies and publication/setup work in existing code.
Persisted intra-term merge continuation is a separate design risk; smaller requests
do not establish faster completion. See the [FTS review](performance-m17-fts.md).

Primitive controls already have 67/69 below 1.6×; ordinary SQL/DML has 35/35.
They are primarily protected controls. The high generic shared-owner ratio retains
two extra OS calls for an independently observable ownership contract. Neither
dropping that contract nor weakening WAL padding, FULL synchronization, corruption
checks, result ownership or cache limits is a permitted way to reach the counts.

Accept changes that delete repeated work or simplify an existing bounded path.
Require a short explanation of new state, ownership, invalidation and fallback.
Reject benchmark-specific branches, wider global caches, parallel representations,
second execution engines, blanket JIT attributes and changes justified only by
fewer allocations. If the numeric goals cannot be reached under those constraints,
keep the gate open and document the remaining measured gap; do not trade away the
constraints or declare completion from a favorable subset.

## Measurement and platform policy

All development, focused tests, profiling and intermediate performance runs stay
on macOS. Keep the original 448 untiered identities and benchmark work intact;
default-runtime, first-use and contract-matched companions remain separate.
No benchmarks run concurrently with tests/builds/profiling. Protect all 81 currently
faster-than-native cases, the 28-case common-operation watchlist, the full affected
families, cold startup, allocations/GC and NORMAL/FULL end-to-end commit/checkpoint
behavior. Review repeated >5% changes; block unexplained repeated >10% regressions
on macOS/Windows. Smaller reproducible losses in protected paths also need removal,
not compensation by another scenario. Linux retains the >30% investigation priority
for unexpected slowdowns, while correctness and durability never have a waiver.

At the milestone end, build and compare the frozen starting and final sources on
macOS, the configured Windows host and the dedicated Ubuntu 24.04 VM. No remote
testing is required during development. Run all applicable correctness/parity/
sample suites, the existing async regressions, native integrity and deployment
smokes, plus each platform's complete synchronous matrix. Publish each platform's
five cumulative counts and before/after results separately. Windows currently has
447 measured identities and one unavailable `HAS_MOVED` case: keep that visible
and never count it as passing. Cross-platform confirmation closes only after
correctness failures and new significant regression candidates are resolved.
