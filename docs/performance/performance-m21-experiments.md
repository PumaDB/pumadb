# M21.1 experiment contracts

Established on 2026-11-02 against the [fresh M21 foundation](performance-m21-foundation.md).
These are admission criteria for later implementation, not adopted engine policies.
No production cache size, representation, parser, executor or public API changed
in M21.0–M21.1. The ledger (`benchmarks/results/m21-foundation-ledger.json`)
assigns each of the 448 identities to one disjoint opportunity group and lists
its `candidateExperiments`, absolute times, ratios, allocations and protected
status. Candidate sets can overlap; their possible gains must not be added.

## Common experiment record and decision

Each record below supplies the hypothesis, source comparison, affected population,
state replacement, ownership, invalidation, bounds and rejection conditions.
Its later implementation receipt must add the exact baseline/candidate source and
engine hashes, patch, test results, original-budget and optional-budget results,
both AB/BA observations, memory observations, all gained/lost thresholds and a
**default / opt-in / neither** decision. Until that receipt passes, the decision
for every candidate here is **neither; no shipping policy change**.

Reuse `run-m15-foundations.py`, the existing common/provider controls, diagnostics
and reporters. The M21 launchers only schedule those tools and freeze evidence.
Do not introduce a benchmark framework or put instrumentation on the timed
shipping path. Keep a failed pilot's measurements, then remove its production
state; a research rejection can close a feasibility task.

- Normally require **>10% repeatable managed-time improvement in the target**,
  with native-ratio support. A smaller saving is admissible only for a measured
  shared path with substantial aggregate benefit and a simpler implementation.
  Allocation reduction, a cache hit count or arithmetic threshold opportunity
  alone does not qualify a refactor.
- Preserve both independent original-budget observations and their distributions.
  Repeat with reversed order. Separate first prepare, first row, complete
  consumption/reset, commit, merge completion, checkpoint and disposal.
  Do not obtain a win by moving work to a later boundary.
- Retain the 28 engine controls under untiered and default policies, 13 synchronous
  provider controls and every affected fast scenario. Repeated >5% managed-time
  **or** ratio changes and every lost threshold require investigation. An
  unexplained repeated >10% primary regression blocks acceptance. Reject **any
  established causal loss** on basic reads/writes or protected fast paths, even
  below these screening levels. Same-binary noise does not excuse a demonstrated
  regression; it determines which follow-up is needed.
- Keep one owner and one execution path. A second parser/evaluator/planner,
  general allocation framework, global result cache, duplicated full posting
  graph or broad borrowed-value mode fails the complexity gate. Review new
  fields, branches, invalidation edges and generated code size explicitly.
  Reuse is worthwhile only when the superseded work/state disappears.
- A default-policy change needs the whole original population plus fast controls
  and lifetime checks. An opt-in can pass its own time/space contract but cannot
  count toward the default 241/361 goal. More memory must remain bounded on
  unique inputs, exceptional exits and many connections, not only on cache hits.

## Measured ownership baseline and budget matrix

The memory manifest (`benchmarks/results/m21-memory-manifest.json`) retains
26 clean-process managed/native histories: 1/8/64 connections at reference and
pressure budgets, then one-connection component-isolated 1×/2×/4× ladders.
Each connection holds four simultaneously active statements, consumes all rows,
resets, borrows an FTS cache entry across hot/rotating/160 distinct queries,
rolls back nested ordinary/FTS updates and checks exceptional exits. Nine
additional FTS ownership histories (`benchmarks/results/m21-fts-ownership.json`)
exercise flush under nested savepoints in memory, NORMAL and FULL modes.

The memory companion explicitly uses **483 pager pages** for its reference
profile, with 2 MiB query and 1 MiB undo settings. This is not the public
`PagerOptions.CachePages` default of **128**, nor a substitute for any original
448-case fixture's budget. The pager ladder below expands that explicit
companion budget; a later proposed change to the API default must separately
retain the 128-page control and test 128/256/512 pages.

`QueryMemoryBytes` and pager/undo budgets are **per operator or owner**, not total
connection limits. Cache charges exclude some object/pool overhead and active
borrowers. A dirty/leased page can outlive an eviction target. JSON currently has
a count cap, not an aggregate byte cap. Therefore no existing knob is described
as a hard process-memory limit. The report separates charged bytes, retained
managed heap, sampled peaks, native allocator high-water and RSS.

| Component / owner | Current, 2×, 4× experiment | Absolute envelope and qualification |
| --- | --- | --- |
| Pager / database schema | Measured reference: 483 / 966 / 1932 pages, at 4096 B per page | Payload targets 1,978,368 / 3,956,736 / 7,913,472 B; include metadata, dirty/leased excess and attached schemas. The measured companion matches native `cache_size`; preserve every original fixture's explicit setting. API-default changes additionally require a separate 128 / 256 / 512-page ladder (524,288 / 1,048,576 / 2,097,152 B payload); that policy experiment is not yet run. |
| Sort/hash/window working set / operator | 2 / 4 / 8 MiB | Measured with four active statements; charge overlapping operators, keys, values, worker buffers and spills. No equivalent native per-operator knob exists; native cache companions are labelled, not called equal budgets. |
| Undo / pager transaction | 1 / 2 / 4 MiB | Measured; include active pages, idle retained pages, snapshot references and spill file bytes. Nested rollback and failed statements must restore data at all levels. |
| FTS5 completed read cache / table | 8 / 16 / 32 MiB estimated bytes; separately 128 / 256 / 512 entries | M21.6 measured independently and in a labelled combined policy; retain 8 MiB/128. A larger common working set cuts second rotation about 23%, but adds about 9.8 MiB retained process heap and worsens later consumers 4–12%. Actual posting-array capacity, live evicted borrowers, reset and disposal are recorded in 38 final histories (`benchmarks/results/m21-fts-budgets-final-manifest.json`). No new public policy knob or default increase. |
| FTS pending / table + transaction | 1 / 2 / 4 MiB flush charge | M21.7 rejects larger defaults and the compact append-store integration. Complete native/managed ingestion-through-read histories worsen at larger thresholds. The replacement's proposed 16 MiB buffer ceiling is **not proven**: pinned undo prevents compaction and repeated oversized replacements breach smaller 1/2/4 MiB charges. The model stops below 16 MiB; native flush integration/oversize streaming is not implemented. Charges remain estimates, not physical caps. |
| RTREE read nodes / table | Current `256*(192+capacity*(64+16*dimensions))` B, then 2×/4× | Future pilot only, capped at 16 MiB per table; retain the formula's actual capacity/dimensions in receipts. No reason to increase a cache with zero observed evictions. |
| JSON parse/path metadata / execution scope | Current 4 entries; test 4 / 8 / 16 with 2 / 4 / 8 MiB byte caps | Future pilot only. Baseline keeps the existing uncapped-by-bytes four-entry behavior; the byte-capped 4-entry policy is a **separate** control. Count input, parsed payload, compiled paths and optional indexes; never count one retained array twice. Large valid inputs still execute, bypassing optional retention. |
| Preparation facts / statement + catalog revision | Existing state; proposed additions ≤64 KiB per statement and ≤256 KiB per connection/catalog | No default allocation for simple CRUD. Measure 1/8/64 connections and 1/4/32 distinct active statements before widening these ceilings. A larger global metadata cache is outside this proposal. |
| Page/cursor scratch and callback arguments | Existing capacity; candidate additional scratch ≤64 KiB per active owner | Retain only when measured reuse removes work. No global mutable callback/register owner; reentrant queries and retained results remain isolated. |

Run one component change at a time. For proposed optional retention, initially
allow at most **32 MiB additional retained state per connection**, counting all
tables, active operators and borrowers. This is an experiment stop condition,
not a new public engine limit. The local probe aborts at **2 GiB process RSS**;
preflight aggregate capacities before a 64-connection run and reduce fixture
size consistently in a separately labelled pressure companion if necessary.
Preserve a 20% free-disk reserve, including temporary sort/undo/WAL storage.

The current wide-sort capacity fixture still writes **8,683,134 B** at each
2/4/8 MiB query allowance: owned keys and projected wide values together exceed
the largest resident allowance. A cap increase is not automatically a spill
reduction. Future sorter pilots must retain this unfavorable fixture and add a
separate working-set boundary fixture; changing the 448 workload is disallowed.
Private undo also spills in this history; its nested snapshot retains 32 KiB at
all three configured thresholds. Neither observation is a speedup claim.

## Candidate records

### `prepare-facts` — M21.2, first priority

**Disposition, 2026-11-02:** [retain P3's two small replacements](performance-m21-preparation.md).
All 107 preparations are attributed; original 448, common/provider controls,
first-use, distinct-statement and connection-topology observations are retained.
Larger dependency/demand contexts remain future work. The foundation hypotheses
and budgets below are preserved as the original experiment contract.

**Hypothesis/evidence:** carry pure binding/type/dependency/demand facts once,
reducing repeated planning and resolution. The join preparation probe spends
11.50 ms in loop planning and 4.06 ms in name resolution across 2500 warm prepares,
versus 1.25 ms in semantic AST construction. `json_each` similarly spends
10.34/7.98/1.65 ms. These instrumented phase totals guide attribution, not native
timing shares. All 107 preparation identities are candidates; simple SQL and
the fast scan execution are mandatory controls.

**Source/state:** compare [QueryPreparation](../../src/PumaDB/Api/Database.QueryPreparation.cs)
and existing bound-expression metadata with native
[`sqlite3SelectPrep`/`SF_HasTypeInfo`](../../vendor/sqlite/source/src/select.c),
[name resolution](../../vendor/sqlite/source/src/resolve.c) and
[planning](../../vendor/sqlite/source/src/where.c). Existing source-prefix views,
access-path caching and retained metadata already exist. Replace repeated facts
inside the statement preparation owner; catalog-only descriptors may follow the
existing schema revision. Do not cache authorization or virtual callbacks.

**Lifetime/gate:** release statement facts on finalize or failed prepare;
invalidate catalog facts on schema/ATTACH changes and preserve reprepare,
binding-sensitive plans, function/collation/authorizer replacement and outer
scopes. Use the metadata caps above. Run `M19PrepareCleanupTests`, schema identity,
bound-expression/UTF-8-tail tests and affected public prepare/resolve suites.
Stop if callback order changes, first execution absorbs the saved preparation
cost, or a simple statement pays new lookup/allocation overhead.

### `semantic-build` — M21.3, feasibility only

**Disposition, 2026-11-02:** [reject the measured semantic bridge](performance-m21-semantic-feasibility.md)
and defer a full rewrite. The corrected direct-switch pilot regresses all 107
preparation cases and needs an extra semantic stack/map alongside existing
builders. No partial second parser or generated semantic stack entered `src/`.

**Hypothesis/evidence:** build semantic objects directly from the existing
generated grammar, eliminating a second token-to-AST pass. It overlaps the same
107 preparation cases, but the measured AST cost is smaller than planning and
resolution in the leading slow cases, so this is behind `prepare-facts`.

**Source/state:** [SqlParser](../../src/PumaDB/Sql/SqlParser.cs),
[SqlCompiler.Queries](../../src/PumaDB/Vm/SqlCompiler.Queries.cs) versus native
[tokenize.c](../../vendor/sqlite/source/src/tokenize.c) and
[parse.y](../../vendor/sqlite/source/src/parse.y). Prototype off the shipping
path; one grammar and one semantic representation must replace the old pass.
Ownership stays per parse/statement; no cache or new long-lived budget.

**Gate:** cover all pinned productions, public lossless parsing, diagnostic
ordering, malformed input/limits, CTEs, windows, triggers and first-use JIT/code
size. Stop at feasibility if projected end-to-end saving is insufficient or
the change requires two semantic grammars. No partial second parser may ship.

### `execution-layout` — M21.4, high priority

**Disposition, 2026-11-02:** [retain concrete private row-part arrays](performance-m21-execution-json.md).
The superseded interface representation disappears; public outputs and existing
scratch ownership remain unchanged. Full-join and top-100 work improve with an
explicit 8 B single-source frame cost. Full 448, common/provider, cold lifecycle
and ownership results qualify the change; no internal batch or second executor
was admitted.

**Hypothesis/evidence:** reduce per-row owned copies and repeated frame/iterator
work. The query probe records 333,899 owned rows and 4,337,753 decoded fields,
including setup/warmups. Candidates are the 30 execution identities, especially
join/correlated/derived/group/window consumers; the 0.76–0.79× SQL scan and
ordinary point/range/index controls must remain fast.

**Source/state:** [QueryPipeline](../../src/PumaDB/Api/Database.QueryPipeline.cs),
[AggregateScan](../../src/PumaDB/Api/Database.AggregateScan.cs),
[BoundExpression](../../src/PumaDB/Vm/BoundExpression.cs) versus native
[`OP_Column`, `ResultRow`, `AggStep`](../../vendor/sqlite/source/src/vdbe.c).
Replace private transient wrappers with denser execution-owned slots/scratch;
keep owned public results. Free/reset on completion, reset, cancellation and
exception. Nested/reentrant scopes cannot share mutable slots.

**Gate:** ≤64 KiB extra scratch per active owner unless separately justified;
measure complete reads and first row with retained outputs, correlated scopes,
window callbacks and early disposal. Run query/access, `M18AggregateTests`,
`M17CallbackExecutionTests` and affected M19 cases. Reject a second executor
or revival of M17's root-array aliasing, which regressed correlated execution.

### `sort-working-set` — M21.4, conditional memory pilot

**Disposition, 2026-11-02:** [keep existing compact top-K/survivor storage and the 2 MiB default](performance-m21-execution-json.md).
Measured 2/4/8 MiB on the original wide fixture, a separate boundary fixture,
LIMIT 3/100 and four concurrent sorts. More memory removes the boundary spill
but retains the original wide spill and increases overlapping resident heap.
Existing explicit budgets are sufficient; no new default or key representation
was admitted.

**Hypothesis/evidence:** compact sort keys or bounded presizing may reduce copying
and 850,197 comparisons observed in the query process. More memory helps only
where it eliminates measured spills; the wide memory fixture did not do so.
The ledger conservatively associates the query group; first profile sort,
DISTINCT, group/window and percentile consumers to narrow the affected subset.

**Source/state:** [RecordSorter](../../src/PumaDB/Storage/RecordSorter.cs) versus
[vdbesort.c](../../vendor/sqlite/source/src/vdbesort.c). Preserve the existing PMA
writer/merge path, top-K recycling and bounded fan-in. Replace duplicate key
storage or pre-size within the existing operator owner; do not retain an extra
complete row representation. Invalidate on reset/disposal, including pending
worker and exceptional cleanup.

**Gate:** 2/4/8 MiB measured allowances, explicit worker/overlap accounting,
native first-row and full-consumption companions, spill/zero/tiny/top-K controls,
stable sequence/collation/subtype semantics. Stop if cold setup, small top-K,
multiple simultaneous operators or total completion becomes slower.

### `json-reuse` — M21.5, high priority after attribution

**Disposition, 2026-11-02:** [retain local header/next-offset/root reuse](performance-m21-execution-json.md).
No additional metadata cache is needed. The measured 4/8/16-entry × 2/4/8 MiB
matrix and larger parser initial buffer remain rejected prototypes: rotating
hits improve, but short unique inputs and budget-boundary misses regress.
Preserve the four-entry production owner, complete input validation and all
original/default/cold controls. Long changing-document cost remains open.

**Hypothesis/evidence:** reuse constant-path or child-offset facts, and reduce
measured conversion/rendering copies. Built-in probes record 41.89 MB parsed,
160.33 MB copied and 663,471 cache hits; parity JSON has 6.81 MB parsed with no
cache hits. These are different reuse regimes. The 33 scalar/JSON identities
are a conservative family envelope; pure numeric calls are protected controls.

**Source/state:** [JsonFunctions.Parse](../../src/PumaDB/Json/JsonFunctions.cs),
[JsonTableModule](../../src/PumaDB/Json/JsonTableModule.cs) versus native
[`jsonCacheSearch`/`jsonCacheInsert`](../../vendor/sqlite/source/src/json.c).
Both already use a four-entry cache; shared JSONB ownership and offset traversal
already exist. Add bounded optional metadata to that owner only when reused,
and retire repeated path work. Reset/rebind/mutable input must not reuse stale
facts; finalization and errors must release them.

**Gate:** the explicit JSON byte/count matrix, fresh-process first prepare/row,
hot/rotating/unique documents, short/large/escaped/UTF-16 text, JSON5, subtypes,
duplicate keys and retained outputs. Use JSON/parity/corruption suites. Reject
a global document cache, another object tree or short/miss-path hashing tax.
Do not repeat the previously rejected blanket SIMD parser pilot.

### `fts-read` — M21.6, high priority

**Hypothesis/evidence:** reduce cold iterator/key comparison and admission work,
not merely cache capacity. The cold profile records 613,230 short-leaf advances,
599,990 key comparisons and 600,000 validated/admitted position bytes with no
content reads. Encoded position retention is already implemented. All 62 read
identities participate; keep warm term/phrase, reverse/seek and cold `LIMIT 1`.

**Source/state:** [Fts5Reader](../../src/PumaDB/Extensions/Fts5Reader.cs),
[Fts5PostingStream](../../src/PumaDB/Extensions/Fts5PostingStream.cs),
[ShadowStore](../../src/PumaDB/Extensions/ShadowStore.cs) versus native
[fts5_index.c](../../vendor/sqlite/source/ext/fts5/fts5_index.c) and
[fts5_expr.c](../../vendor/sqlite/source/ext/fts5/fts5_expr.c).
Replace redundant per-row work or reuse query-local expansion/positioning;
retain one entry representation. Query cursors own decoders; the table owns
completed entries. Mutation/schema/close invalidation and active evicted
borrowers remain explicit.

**Gate:** 8/16/32 MiB admission matrix only after a demonstrated miss problem;
original cold cache remains cold. Run packed-cursor, FTS filter/seek/ranking,
native-written/reversed streams, tombstone/detail modes and corruption tests.
Stop if a lazy first row defers more total work, admission doubles full streams,
or a second borrowed-cursor lifetime is needed across callbacks.

**M21.6 decision:** retain packed exact-term input in the existing expression
cursor, one query-local prefix expansion, exact-term list elimination and
ordinal position access. Cached exact phrases improve 68–69%, repeated prefix
NEAR 32%, and repeated prefix Boolean expressions about 7% in complete-consumer
companions. The original 62-case read population retains the same threshold
counts. Reject lower packing thresholds, extra reverse rowid vectors, larger
defaults and physical shadow-cursor sharing. See the [final report](performance-m21-fts.md)
for both runtime histories, actual memory, unfavorable observations and controls.

### `fts-pending` — M21.7, high-value representation research

**Hypothesis/evidence:** replace dictionary/list posting growth with an append
representation consumed directly by writes, reads, undo and flush. FTS5 memory
batch insert remains 6.93–6.98×; write probes count 119,750 tokens and 1,813,930 B
of posting charge. The maintenance/extension write subset of the 39-case group
is associated in the ledger; merge cases provide downstream controls.

**Source/state:** [FtsIndex](../../src/PumaDB/Extensions/FtsIndex.cs),
[FtsModule](../../src/PumaDB/Extensions/FtsModule.cs) versus native
[`sqlite3Fts5HashWrite`](../../vendor/sqlite/source/ext/fts5/fts5_hash.c), which
appends encoded deltas into growing term entries. Replace the graph end to end,
including pending reads and document-to-term ownership; an adapter retaining
both graphs is rejected. Table/transaction owns capacity; savepoints own only
their required undo. Mutation, rollback, flush, commit and disposal retire state.

**Gate:** 1/2/4 MiB flush charges plus the explicit 16 MiB physical-retention
pilot ceiling; large terms, repeated rowids and live/dead/slack bytes must be
accounted separately. Run pending-undo/maintenance tests, the nine ownership
histories, long GC samples and M19 very-large-posting/error controls. Require
end-to-end ingest+flush+merge+read gains, not only token-loop improvement.

**M21.7 decision:** reject integration. The direct producer/query/undo/encoded-
flush model improves four graph-model histories, but allocates more in those
histories, has no large-posting time gain and cannot reclaim pinned dead arena
bytes. Its envelope is not a native segment, and the graph denominator is not
SQLite. Native flushes on descending/replaced rowids as well as hash pressure.
The two narrower span-token comparer pilots also regress ordinary insertion
and are removed. Conditional native-format integration was not activated;
existing graph growth fixes and the 1 MiB policy remain. See [evidence and the
bounded-reclamation requirement](performance-m21-fts.md#direct-pending-store-feasibility-experiment).

### `fts-merge` — M21.8, completion-first research

**Hypothesis/evidence:** reduce shared encode/write work before adding continuation
state. All write/merge identities are controls; the separate completion probe
retains actual steps, output leaves/bytes, I/O, pauses and checksums. Equal
requested pages are not equal completed work.

**Source/state:** [Fts5Merge](../../src/PumaDB/Extensions/Fts5Merge.cs) versus
native [fts5_index.c](../../vendor/sqlite/source/ext/fts5/fts5_index.c) merge
writers. Reuse bounded existing writer scratch and retire repeated encoding.
If intra-term resumability is justified, represent rowid/position/footer/index
continuation once in the existing merge transaction, with atomic publication.

**Gate:** existing scratch allowance first, ≤64 KiB additional active scratch;
separate any output buffer increase. Verify completion, request 1/16, optimize,
reopen, mixed writers, tombstones, faults and read-after-merge. Stop if smaller
requests merely defer work, recovery state multiplies, or full ingestion/merge
completion is slower. Earlier extra winner-state pilots are not a starting win.

**M21.8 decision:** retain the outer term-boundary decision and two-byte header
batch in the existing writer. Gains are small (roughly 1–4% in the staged
completion pilots); no new buffer, wider budget or recovery framework is added.
Native and managed request-1/16 controls both emit 33 leaves for the large term;
full completion, tails, GC, I/O, no-work requests and later integrity/read checks
remain explicit. Defer intra-term continuation because native-compatible rowid,
position/footer/index repair and atomic trimming require substantially more
persisted state. [Completion measurements](performance-m21-fts.md#merge-decisions-and-completed-work)
do not count deferred work as a speedup.

### `rtree-nodes` — M21.9, targeted low-state pilot

**Hypothesis/evidence:** reduce acquisition/validation/publication overhead.
Ten identities have seven current <1.6× misses; a hypothetical 10% cut moves
four of them. The sampled process has 339,880 cache hits and **zero evictions**,
so cache widening is deferred until a separate thrashing case demonstrates need.

**Source/state:** [RtreeReadNodes](../../src/PumaDB/Extensions/RtreeReadNodes.cs)
and [RtreeModule](../../src/PumaDB/Extensions/RtreeModule.cs) versus native
[rtree.c](../../vendor/sqlite/source/ext/rtree/rtree.c). Packed/decoded snapshots,
LRU ownership and coordinate-span reuse already exist. Replace repeated node
facts inside that owner, without maintaining another decoded graph.

**Gate:** formula-derived current/2×/4× bounds above only for an admitted cache
pilot; writes invalidate snapshots without disturbing active readers. Run RTREE
mutation/constraint/reopen/corruption checks, tiny/zero/thrashing controls and
unchanged/changing update/commit timings. Reject read-cache work that slows writes.

**M21.9 decision:** retain one intrusive cache entry and the existing two LRU
queues, plus point-search span hoisting and removal of a duplicate rowid refresh.
Original range/point times improve about 3.3–3.6%; mutation controls retain their
paths. No larger default or JIT-policy annotations are integrated. The separate
capacity ladder helps large broad scans only when the working set fits. Short
default-runtime flags, identical-binary calibration and sustained controls are
preserved in the [locality report](performance-m21-locality.md).

### `callback-boundary` — M21.9, attribution before any change

**Hypothesis:** remove demonstrated conversion/registration overhead in the
14 API/callback identities. Existing aggregate argument reuse is retained.
This stage's broad counters do not justify a new callback representation.

**Source/state:** [managed function dispatch](../../src/PumaDB/Api/Database.Functions.cs)
and bound execution versus native [VDBE function/aggregate opcodes](../../vendor/sqlite/source/src/vdbe.c).
Any scratch remains execution-owned and ≤64 KiB per owner, with no idle common
point-operation allocation. Callback replacement, recursion, reset and failure
must invalidate/clear it; retained outputs remain owned.

**Gate:** first profile the selected slow callback, then run multiple-window,
inverse, recursive SQL, collation, UTF-16 and retained-value controls. Stop if
the proposal recreates M18's register borrowing, which regressed multi-window
callbacks, or needs a second callback dispatch path.

**M21.9 decision:** leave callback dispatch/ownership unchanged. Whole-family
stack and allocation analysis plus 1.70 million scalar/2.20 million aggregate
context calls find no per-call allocation in those phases; row/window/value
ownership dominates sampled allocations. First-use, all 14 original cases and
multiple windows remain controls. No register-borrowing replacement is admitted.
See the [attribution](performance-m21-locality-attribution.md#callback-boundaries).

### `storage-maintenance` — M21.10, protect common I/O first

**Hypothesis:** additional resident-page facts or bounded undo/transfer scratch
can remove measured work while retaining ordinary reads/writes. Ledger members
include the 37 storage, 12 transfer/maintenance and 35 ordinary control cases;
this broad association is a control envelope, not a claim all benefit.

**Source/state:** [PageCache](../../src/PumaDB/Storage/PageCache.cs),
[PagePager](../../src/PumaDB/Storage/PagePager.cs),
[UndoStore](../../src/PumaDB/Storage/UndoStore.cs) versus native
[btree.c](../../vendor/sqlite/source/src/btree.c) and
[pager.c](../../vendor/sqlite/source/src/pager.c). Resident layout proofs,
positioned I/O and private undo already exist. Any new fact shares the existing
content version and is retired on write/eviction; any scratch belongs to the
cursor/transfer operation. No weaker generic shared-owner contract is admitted.

**Gate:** matched pager/undo budgets, fixed-history NORMAL/FULL companions,
checkpoint-inclusive and completion timings; count backup/BLOB copies and
temporary space. Run savepoint, commit-failure, backup-error, WAL recovery and
ownership tests. Preserve leases, immutable results, lock/durability behavior
and late errors. Stop on causal point/index/write slowdown or storage-history
changes masquerading as engine improvements.

**M21.10 decision:** retain BLOB bookmark search through existing resident full
validation proofs instead of copying pages/materializing every cell. Repeated
local opens improve 51–52%, overflow opens 20%; a roughly 1 ms first-overflow JIT
penalty remains explicit. Ordinary SQL cursors gain no new state. Full chain
validation precedes writes; leases, image refresh and corruption checks remain.
The undo 1/2/4 MiB ladder is ownership evidence, not a throughput justification
for more memory. No backup, spill, WAL or generic-owner policy change is admitted.
See [tests and measurements](performance-m21-locality.md).

### `codec-consumers` — M21.10, lower priority

**Hypothesis:** optimize only residual encode/decode/conversion work that improves
a real consumer. Of 69 primitive controls, 67 already pass 1.6×; a hypothetical
20% cut adds only one. Null-heavy, dense and alternating wide records all stay
in the population.

**Source/state:** [RecordCodec](../../src/PumaDB/Core/RecordCodec.cs) and value
conversion versus native [vdbeaux.c](../../vendor/sqlite/source/src/vdbeaux.c).
Use bounded local/owner scratch, replacing repeated work without another
record format, unsafe public ownership or permanent common-path metadata.

**Gate:** preserve short/opposite-endian text, malformed/bounded decoding,
wide records and real B-tree/index consumers. No cap increase is justified
before a measured consumer win. Reject microbenchmark-only gains that cost
complexity or regress the many already-faster primitives.

**M21.10 decision:** no new codec/SIMD path. Existing specializations and their
short/endian/dense/mixed/NULL-heavy/owned controls are retained. The complete
69-case family, confirmation and identical-binary run preserve allocation and
native-denominator outliers; no measured end-to-end consumer gain justified
additional primitive complexity in this slice.

## Iteration boundary

M21.0–M21.1 close the baseline and gate work. Candidate implementation,
candidate-specific new correctness tests and policy adoption remain in
M21.2 onward. Develop and qualify each slice on macOS; reserve the same-source
Windows/Ubuntu confirmation for M21's final qualification phase.

The [combined M21.11 review](performance-m21-integration.md) reconciles these
contracts with the retained/rejected/deferred implementations and the later PSOW
policy change. It also clarifies the existing pager defaults: 128 pages for a
standalone `PagerOptions`, and 483 in `DatabaseOptions.Storage` for SQL opens.
The final cross-platform measurements remain separate from these historical
experiment receipts.
