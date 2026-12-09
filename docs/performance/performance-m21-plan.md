# M21 research: larger performance gains within a simple engine

Planning review, 2026-11-02. The [archived M21 roadmap](../archive/todo-m21-2026-12-08.md) defines the
implementation and acceptance tasks. This review uses current source and the
retained M20 measurements; **it introduces no engine change and reports no new
benchmark run**. The [448-case planning inventory](performance-m21-planning-inventory.md)
reconciles the three platform summaries and 168 raw report hashes. A fresh,
matched macOS baseline is the first implementation task.

M21 explores more substantial changes than the preceding tuning rounds,
including spending bounded memory to eliminate repeated work. A promising idea
must still simplify or replace work within an existing engine layer. A second
executor, broad ownership framework or regression in basic reads/writes is not
an acceptable price for better aggregate counts. Development and routine testing
stay on macOS; Windows and the dedicated Ubuntu 24.04 VM confirm the final build.

## Starting evidence and priorities

The latest completed engine sweeps use pinned SQLite 3.54.0, source ID
`2026-10-09 15:46:58 be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3`.
They contain two independent observations per available identity. Counts below
are cumulative: **both unrounded managed/native ratios must be strictly below
the threshold**. Provider and async checks are separate populations.

| Platform | Measured / original population | <1× | <1.2× | <1.6× | <2× | <5× |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| macOS arm64 | 448 / 448 | 72 | 163 | 261 | 331 | 440 |
| Windows x64 | 447 / 448 | 74 | 117 | 217 | 308 | 443 |
| Ubuntu 24.04 x64 VM | 448 / 448 | 53 | 109 | 191 | 233 | 429 |

Windows lacks the native `SQLITE_FCNTL_HAS_MOVED` reference operation for one
identity; the unavailable case stays in the denominator. The earlier numerical
goal remains **≥241 below 1.2× and ≥361 below 1.6× on macOS**, requiring **78 and
100 net new passes** from these observations. The long-term aim remains <1.2×
for common scenarios. Neither historical checklist completion nor a successful
pilot closes a numerical gate.

The groups below are disjoint. In particular, JSON/FTS-adjacent SQL preparation
is assigned to preparation, not counted again as execution potential.

| Opportunity | Cases | Below 1.2× | Below 1.6× | Misses at 1.6× | Initial emphasis |
| --- | ---: | ---: | ---: | ---: | --- |
| Shared SQL preparation | 107 | 18 | 42 | 65 | First: shared work, virtual setup, binding facts; then single-front-end feasibility |
| FTS reads | 62 | 14 | 17 | 45 | First: cold iteration, expansion, positioning; preserve very fast warm paths |
| Query/aggregate execution | 30 | 11 | 15 | 15 | First: existing frame layout, row movement and bounded sort/aggregate work |
| JSON/scalar execution | 33 | 5 | 18 | 15 | First: input/path ownership and changing documents; separate from preparation |
| RTREE | 10 | 3 | 3 | 7 | Relatively close to the boundary; node lookup and cache policy |
| FTS writes/merge | 39 | 6 | 17 | 22 | Highest larger-representation opportunity, with substantial correctness risk |
| Managed callbacks/API | 14 | 6 | 9 | 5 | Only attributed boundary/setup costs, protecting callbacks and windows |
| Transfer/maintenance | 12 | 2 | 8 | 4 | BLOB undo, backup and shared storage work |
| Storage controls | 37 | 21 | 31 | 6 | Protect production access; distinguish ownership diagnostics |
| Primitive controls | 69 | 57 | 66 | 3 | Low priority except shared real-consumer gains |
| Ordinary SQL/DML controls | 35 | 20 | 35 | 0 | Protected paths; pursue inexpensive improvements toward 1.2× |

The 70 cases at 1.6–<2× cannot alone supply 100 new <1.6× passes; at least
30 cases currently ≥2× must also cross, assuming no losses. A hypothetical
uniform 20% managed-time reduction reaches only 331 below 1.6×; even 25% gives
358. These are arithmetic sensitivities, **not predicted gains**. Prefer a
measured shared mechanism with meaningful absolute savings over collecting
tiny threshold crossings or attacking the largest ratio without its context.

Current examples locate the costs more precisely:

| Scenario | Two M20 slowdown observations | Implication for investigation |
| --- | --- | --- |
| Join prepare / execute | 4.583 / 5.102×; 2.272 / 2.448× | Both stages merit attribution; an execution change cannot claim preparation gains |
| `json_each` prepare / execute | 5.471 / 5.523×; 2.422 / 2.372× | Virtual planning dominates one measurement, traversal another |
| `json_tree` prepare / execute | 5.702 / 5.560×; 1.505 / 1.504× | Protect the already <1.6× traversal while reducing setup |
| FTS common-large-cold / indexed prefix | 3.713 / 3.542×; 3.478 / 3.211× | More cache allowance alone cannot fix a genuine first miss |
| FTS common `LIMIT` rowid | 2.110 / 2.031× | Charge first-row work and eventual consumption separately |
| FTS5 memory batch insert / update-batch | 6.657 / 6.832×; 6.801 / 6.810× | Pending token/posting/undo ownership deserves an end-to-end replacement experiment |
| RTREE range / changing update | 1.672 / 1.773×; 1.608 / 1.667× | Moderate improvements could cross 1.6×, but read caching must not penalize writes |
| General SQL scan execution | 0.796 / 0.728× | Explicit faster-than-native control |
| Generic shared-owner churn | 56.243 / 52.277× | Stronger ownership contract; not representative of production point/WAL locking |

## What the earlier work already established

Read the retained results before reviving a proposal:

| Evidence | Already present or learned | Consequence for M21 |
| --- | --- | --- |
| [M15 foundations](performance-m15-foundations-revisit.md), [M16 alternative review](performance-m16-alternative-review.md) | Compact tokens, owned SQL/tail contracts, private page undo, resident-page validation and positioned storage access already exist | Do not describe these as missing capabilities or copy an alternative's weaker ownership shortcut |
| [M16 source comparison](performance-m16-tail-source-review.md) | Immutable schema templates, FK probes, bound query operands, shared JSON parsing, FTS metadata and packed streams already reduce repeated work | Measure the remaining work; the alternative source is an idea reference, not a current performance oracle |
| [M17 execution](performance-m17-execution.md) | Root result-array reuse regressed correlated execution 58–78%; a separate join executor produced too little benefit; lazy public UTF-8 ownership slowed full SQL consumption 20–28% | Retain owned public values and one execution path; any new private frame representation needs these exact controls |
| [M17 revisit](performance-m17-revisit.md) | Extra merge winner state, borrowed shadow binds alone, sparse virtual-column dispatch and lazy auxiliary dictionaries failed their gates | A retry needs a materially different measured mechanism, not a renamed pilot |
| [M18 preparation/execution](performance-m18-preparation-execution.md) | Source-prefix views, retained metadata/proofs, virtual setup and direct covering-aggregate input were improved | Investigate remaining passes and shared representation; do not repeat already-completed removals |
| [M18 JSON/search](performance-m18-json-search.md) | Shared JSONB ownership/editor, encoded FTS5 position cache, exact FTS4 phrase intersections, RTREE coordinate-span reuse are present | Cold FTS overhead is no longer explained simply by eager position arrays; JSON still needs short/changing-input controls |
| [M18 rejected pilots](performance-m18-json-search.md#pilot-evidence-and-remaining-targets) | Vector JSON parsing hurt short calls; borrowing scalar registers gained 2–4% but regressed multiple-window callbacks 7–8% | No blanket SIMD/register policy; measure the complete consumer families and first use |
| [M18 completion](performance-m18.md) | FTS scratch reuse/duplicate encoding removal retained; transfer-copy pilot rejected; pending and intra-term merge changes still need coherent consumers and undo | Small allocation wins do not solve FTS ingestion; a larger experiment must replace the costly representation throughout |
| [M19 qualification](../testing/m19-three-platform-qualification.md) | Public-corpus behavior, corruption, platform and lifetime coverage expanded | Keep correctness fixes and unchanged upstream fixtures; do not recover speed by reverting validated semantics |
| [M20 performance and follow-ups](performance-m20-provider-completion.md) | Same-binary history, GC and native denominator movement can produce large apparent regressions; common controls passed their causal follow-ups | Preserve raw flags and paired evidence; neither comparison against an old chart nor allocation savings establish causality |

## Candidate mechanisms against current C# and SQLite

These are hypotheses, not approved implementations. Each task first identifies
actual work in a fresh profile, then either integrates a passing prototype or
records a rejection with evidence. Higher-risk work has an explicit stop point.

### Shared preparation and a single semantic front end — M21.2–M21.3

[`Database.QueryPreparation`](../../src/PumaDB/Api/Database.QueryPreparation.cs)
already caches metadata/access paths/bound expressions and uses source-prefix
views. Compare remaining name/dependency/type/column-demand traversals and
virtual declaration setup with [`sqlite3SelectPrep`](../../vendor/sqlite/source/src/select.c),
[`resolve.c`](../../vendor/sqlite/source/src/resolve.c) and
[`where.c`](../../vendor/sqlite/source/src/where.c). SQLite's `SF_HasTypeInfo`
guards completed preparation; it is evidence for carrying proven facts, not
permission to skip side effects or semantic checks.

First test one preparation-owned set of compact facts, reused through existing
binding and plan construction, with cold-path allocation only where needed.
Pure immutable schema-derived column/name/expression descriptors can live with
the existing catalog revision instead of being reconstructed per statement.
Virtual schema/connect/best-index calls remain at their required authorization
and callback boundaries. Do not cache a callback-bearing plan or query results.

The bolder option is a **single semantic parse/build path**. The current
[`SqlParser`](../../src/PumaDB/Sql/SqlParser.cs) feeds Lemon directly from the
tokenizer for validation but retains tokens for later semantic construction in
[`SqlCompiler.Queries`](../../src/PumaDB/Vm/SqlCompiler.Queries.cs) and expression
parsing. Native [`tokenize.c`](../../vendor/sqlite/source/src/tokenize.c) feeds
[`parse.y`](../../vendor/sqlite/source/src/parse.y) semantic reductions. Profile
how much cost belongs to the extra representation/pass before prototyping a
generated semantic reduction slice. Admit it only as a replacement with a
credible reduction in long-term code/state, full grammar coverage and unchanged
diagnostics. Stop at feasibility if it requires maintaining two semantic parsers
or broad compiler churn. Keep simple prepare, UTF-8/tail ownership, malformed
input, triggers/windows/CTEs and public lossless parsing as controls.

### Execution data layout, reuse and bounded working sets — M21.4

[`Database.QueryPipeline`](../../src/PumaDB/Api/Database.QueryPipeline.cs),
[`Database.AggregateScan`](../../src/PumaDB/Api/Database.AggregateScan.cs) and
[`BoundExpression`](../../src/PumaDB/Vm/BoundExpression.cs) already specialize
common paths. Compare row/iterator/frame movement with native
[`OP_Column`, `AggStep`, `ResultRow` and `DeferredSeek`](../../vendor/sqlite/source/src/vdbe.c).
Test denser private execution slots, fewer wrapper transitions and a bounded
reusable scratch owner inside the existing pipeline. Only retain extra decoded
cells when repeated consumption demonstrably pays for them. An internal batch
is eligible only where it preserves cancellation, first-row latency and callback
order; it must not become another vector executor or alter public `Step`/row ownership.

For sort/DISTINCT/percentile workloads, compare the existing
[`RecordSorter`](../../src/PumaDB/Storage/RecordSorter.cs) with
[`vdbesort.c`](../../vendor/sqlite/source/src/vdbesort.c): pre-sized bounded
buffers, compact keys and shared decoding may reduce copies/comparisons.
Evaluate larger sorter working memory separately from algorithmic changes.
Include forced spill, small top-K, wide rows, stable order/collations, late
errors, correlated/subquery frames and first-use compilation. Root-result
aliasing or a callback-global scratch array remains inadmissible.

### JSON document/path reuse — M21.5

[`JsonFunctions.Parse`](../../src/PumaDB/Json/JsonFunctions.cs) already shares a
four-entry statement-scope cache with memory-identity and byte comparisons, as
native [`jsonCacheSearch`/`jsonCacheInsert`](../../vendor/sqlite/source/src/json.c)
do. [`JsonTableModule`](../../src/PumaDB/Json/JsonTableModule.cs) uses offset
traversal, a reusable cursor and demand-driven paths; the editor already uses
shared JSONB input. Adding another object tree or another cache layer is not a
new solution.

Explore compact compiled constant paths and validated-document/child-offset
metadata in that existing owner, including a byte-capped wider working set for
rotating documents. Replace repeated long-input conversion/rendering only after
measuring it separately from virtual preparation. Short inputs, unique changing
documents and cache misses must not pay a hash/index construction tax. Test
UTF-16 roots, duplicate/escaped keys, JSON5, deep trees, malformed trailing data,
subtypes, mutable caller inputs and retained outputs. If a single local optional
index cannot express the policy, prefer the existing traversal.

### FTS reads, expansion and shadow positioning — M21.6

The current [`Fts5ReadCache`](../../src/PumaDB/Extensions/Fts5Reader.cs) and
[`Fts5PostingStream`](../../src/PumaDB/Extensions/Fts5PostingStream.cs) already
own encoded positions in completed large streams, with independent decoders.
Compare remaining per-row merge/cursor/expansion work with
[`fts5_index.c`](../../vendor/sqlite/source/ext/fts5/fts5_index.c),
[`fts5_expr.c`](../../vendor/sqlite/source/ext/fts5/fts5_expr.c) and
[`fts3.c`](../../vendor/sqlite/source/ext/fts3/fts3.c). Consider compact rowid/seek
metadata and reusable query-local prefix/synonym/ranking expansion, or selecting
one encoded/decoded entry representation according to measured reuse. Account
for conversion/admission and later position consumers; never retain two complete
posting graphs as the easy path to a warm-cache win.

A bounded larger cache may improve a rotating working set, but cannot explain
a first-miss gain. Native FTS retains positioned content statements; inspect
[`FtsModule`](../../src/PumaDB/Extensions/FtsModule.cs) and
[`ShadowStore`](../../src/PumaDB/Extensions/ShadowStore.cs) for a way to reuse
positioning in the existing private statement lifetime. Stop if it needs another
borrowed-cursor mode across callbacks or eager access to unused/denied columns.
Protect cold `LIMIT 1`, first full scan, warm term/phrase/rank, reversed and
native-written streams, concurrent consumers and changing content.

### FTS pending representation and merge completion — M21.7–M21.8

[`FtsIndex`](../../src/PumaDB/Extensions/FtsIndex.cs) retains dictionaries of
terms, sorted rowid maps, position lists and a document-to-term map;
[`FtsModule`](../../src/PumaDB/Extensions/FtsModule.cs) adds pending and undo
ownership. SQLite [`sqlite3Fts5HashWrite`](../../vendor/sqlite/source/ext/fts5/fts5_hash.c)
appends encoded rowid/column/position data to growing term entries. This is the
clearest substantial representation hypothesis, but M16's graph-to-packed
adapter was not a viable end-to-end replacement.

Compare a single append-oriented posting store with dense offsets/capacities
against the current graph. Token producers, pending reads, delete/update,
savepoint undo and flush must consume it directly. Retained capacity or a bounded
larger pending threshold may buy fewer allocations/flushes; keep slack, dead
bytes, oversized terms and repeated rowid replacement bounded. Do not introduce
a general allocator, retain both complete graphs, or claim a token-only speedup
while conversion/rollback dominates commit. M19's very large posting tests make
peak growth/copying a first-class constraint.

Compare [`Fts5Merge`](../../src/PumaDB/Extensions/Fts5Merge.cs) and FTS4 compaction
with native merge writers. Prioritize shared encode/write work and full merge
completion before finer persisted continuation. Intra-term resumability needs
literal first-rowid rewriting, position/page continuation, footer/doclist-index
updates, tombstones and atomic publication together. Stop if the state-machine
expansion is disproportionate. Shorter individual requests do not count as
throughput gains when ingestion + flush + merge + subsequent reads get slower.

### RTREE and callback boundaries — M21.9

[`RtreeReadNodes`](../../src/PumaDB/Extensions/RtreeReadNodes.cs) already retains
packed/decoded node snapshots and bounded LRU bookkeeping; traversal already
reuses coordinate spans. Compare node acquisition/validation and repeated
constraint decoding with native [`rtree.c`](../../vendor/sqlite/source/ext/rtree/rtree.c).
Try compact per-node metadata in the existing cache or a larger explicit byte
allowance for workloads demonstrably missing it. Mutation invalidation and
borrowed snapshots must stay simple. Protect fast unchanged updates and commits
alongside range, point, changing-update, zero/tiny-cache and thrashing cases.

Managed callbacks already reuse aggregate argument storage. Investigate only
proven boxing/conversion/registration costs against native function argument
registers. Typed reuse must remain execution-owned and safe under recursive SQL,
UTF-16, retained results and windows. A second callback dispatch system or
revival of the rejected register-borrowing policy is not justified.

### Storage, maintenance and low-level consumers — M21.10

[`PageCache`](../../src/PumaDB/Storage/PageCache.cs) already ties B-tree layout
and index validation to resident content versions, like native MemPage metadata
in [`btree.c`](../../vendor/sqlite/source/src/btree.c). Test any additional cell
offset/key-prefix metadata under that existing proof and budget, or a bounded
reused cursor scratch buffer. Charge fills, evictions, writes and invalidation;
a point-read cache hit cannot justify slower point updates or cold seeks.

For large BLOB undo, backup, sorter spill and checkpoint-sensitive writes,
compare the existing [`UndoStore`](../../src/PumaDB/Storage/UndoStore.cs),
[`PagePager`](../../src/PumaDB/Storage/PagePager.cs) and native
[`pager.c`](../../vendor/sqlite/source/src/pager.c),
[`wal.c`](../../vendor/sqlite/source/src/wal.c),
[`backup.c`](../../vendor/sqlite/source/src/backup.c).
Larger explicitly measured working buffers/undo budgets or reuse of already
owned page data may reduce spill and copies. Preserve partial-failure atomicity,
native readability, full sync/padding, lock lifetime and checkpoint/close cost.
General checkpoint batching and shared-owner lock weakening have no new evidence
for admission. The 56× generic lock diagnostic retains its stronger contract.

Primitive changes require wins in real consumers as well as codecs. Most
primitive cases already pass 1.6×; restrict SIMD/intrinsics or JIT layout tuning
to a small shared helper with ordinary portable fallback and ARM64/x64/AOT
verification. Do not trade short-key or NULL-heavy speed for a wide-record result.

## Memory-for-speed experiments

M18 deliberately held cache allowances fixed. M21 permits investigating larger
bounded allowances; this is a new experimental dimension, not permission to
silently relabel prior results. Current source provides the following starting
policies; individual benchmark fixture overrides remain authoritative:

| Owner | Current source policy | Useful experiment |
| --- | --- | --- |
| Connection pager | `DatabaseOptions.Storage.CachePages = 483`; standalone `PagerOptions` defaults to 128 pages, 4 KiB page size | Existing page budget plus optional decoded metadata; separate capacity from representation |
| Sorter/ephemeral key set | `QueryMemoryBytes = 2 MiB` **per owner**, not a whole-connection cap | Bounded capacity ladder and concurrent-sort aggregate memory |
| Pager undo | `UndoMemoryBytes = 1 MiB` | Spill knee for large BLOB/update and nested savepoints |
| FTS completed lookup entries | 8 MiB / 128 entries; active borrowers can outlive eviction | Count cache residency, borrowed retained entries and build scratch separately |
| FTS pending postings | FTS4 `_maxPending4` starts at 1 MiB; FTS5 `hashsize` default is 1 MiB | Flush thresholds plus actual live/slack/undo bytes; thresholds are not hard total-memory caps |
| RTREE read nodes | `256 * (192 + capacity * (64 + 16 * dimensions))` byte envelope | Existing packed/decoded policy versus a larger capped working set |
| JSON parsed text | Four entries per execution scope; count-limited, not presently byte-capped | A simple byte-capped policy and constant-path metadata; avoid unbounded large inputs |

For each chosen component, begin with the current policy and a **separate**
2×/4× capacity experiment only if its observed working set warrants it. Set an
absolute component and connection envelope before running the experiment; do
not multiply every allowance together. Compare representation changes at equal
budgets first. Record elapsed time, GC, allocation, retained/live/peak managed
bytes, native buffers and process RSS separately, including initialization,
eviction, reset, rollback, disposal and return to steady state. Native residency
and OS cache effects are not managed allocation counts.

Exercise one connection, several concurrent statements, 8 and 64 connections,
hot/rotating/unique inputs, tiny and pressure budgets, and exceptional exits.
Borrowed/pinned data that survives cache eviction remains charged and visible.
Keep optional structures lazy so point operations do not allocate or probe an
unused cache. Favor one bounded owner and an existing invalidation generation;
reject a new global pool or general-purpose cache-management framework.

Keep the original-budget 448 series. A proposed higher-memory policy gets its
own complete series with the same identities, disclosed bytes and native options;
also run a comparable native-budget control where SQLite offers the setting.
Never mix the best row from different policies into one count. Opt-in-only wins
do not satisfy the default-policy goal. A changed shipping default can qualify
only after the full memory, simplicity and regression gates, with the former
policy retained alongside it. Explicit fixture settings may never be overridden.

## Evidence required before retaining a change

Each experiment records source/SQLite comparison, affected identities, the work
removed, added/removed state, owner/lifetime/invalidation, memory cap and common
controls **before** coding. A small prototype must demonstrate a worthwhile
repeatable gain (normally >10% in its target, or a broad meaningful saving in a
shared path) before a larger refactor. A numerical threshold is not permission
to increase complexity. Remove failed production experiments and temporary
dispatch modes; retain their tests, measurements and rejection reasons.

Use matched baseline/candidate and native binaries, two independent reversed
before/after pairs, the original runtime/fixtures and unchanged result
consumption. Record absolute managed/native times and before/after percentages
as well as both slowdown ratios, allocations, startup, first row and full
completion. Use existing work diagnostics and uninstrumented timings; profiling
does not define the headline result. Fixed-operation/WAL-history and longer GC
histories are companions when needed, never replacements for the original
fixtures. No forced collection, excluded pause, warmed result or delayed
checkpoint/close may manufacture an improvement.

Protect the existing 28 common engine cases in both original and default runtime
policies, the 13 common synchronous provider controls, and every affected fast
scenario. Point/select/bind/reset, indexed/range/scan reads, simple and indexed
insert/update/delete, rowid changes, prepared reuse, autocommit/batches, NORMAL
and FULL, checkpoints, rollback and BLOB access are explicit controls. Provider
42-case and small async measurements stay separate from the 448 ledger; the
provider remains a thin wrapper and async remains outside the optimization count.

Investigate repeated >5% time **or** ratio flags on macOS/Windows and all lost
threshold passes; >10% unresolved repeated regressions block acceptance anywhere
in the primary population. Reject **any established causal slowdown of basic
reading/writing or a protected fast scenario**, even below those screening
thresholds. Same-binary and native-denominator controls can explain noise but
cannot erase unfavorable observations. Linux remains lower priority, with an
unexpected >30% flag requiring investigation; a known basic-operation regression
is still unacceptable below 30%.

The final frozen build must pass affected SQLite parity/public-corpus and fault
coverage plus engine/provider/sample/async regression suites, appropriate
JIT/trim/AOT consumers and all-platform confirmation. Keep at least 20% disk
space free. Publish every retained/rejected idea, all 448 identities and five
counts, gained/lost passes, actual time and memory tradeoffs, unavailable cases
and remaining targets. Report engineering completion separately from the
macOS ≥241/≥361 goal; keep that goal open if the final measurements miss it.
