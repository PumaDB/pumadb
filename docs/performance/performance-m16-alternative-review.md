# M16 alternative-engine source and performance review

Reviewed on **2026-10-18**, against current commit `57bd23b` and the supplied
project in `tmp/`. The useful transfers are selective: eliminate demonstrably
unnecessary query work first, then evaluate typed execution and more compact
representations. Replacing our engine with the alternative would discard work
already completed here, particularly in B-tree mutation, WAL, JSONB and FTS.

The [M16 implementation plan](../archive/todo-m0-m17-2026-10-21.md#m16--transfer-verified-ideas-from-the-alternative-engine)
turns the findings below into implementation, testing and performance tasks.
The machine-readable review (`benchmarks/results/m16-alternative-review.json`)
records verified identities, recomputed historical ratios and fresh work probes.
This review changes no production engine code and claims no new elapsed-time
improvement. M15's open numerical and regression gates remain open.

## Evidence and comparability

| Input | What was verified | Limit |
| --- | --- | --- |
| Current PumaDB | Reviewed source at `57bd23b`; fresh probes load the exact retained C6 DLL, SHA-256 `f4ecadb4dd79bbc55b4272766133a24214e6df44e7176fadd1ade829c6eb77d1` | Current timing remains the existing M15 completion sweep; the review does not rerun 448 timings |
| Alternative engine | All **352** `src/PumaDB` C#/project files reproduce published subset SHA-256 `66f39a3bdaaf50f70663067fd6893f070efdd4098c7708e106b581a9c6e35a5a`; all **13** M28 harness-input hashes match | Published full aggregate `53008466…` covers 483 files, including the absent optional EF provider; it cannot be verified from this 352-file snapshot |
| Alternative historical measurements | Recomputed native ratios from embedded samples in three M14 before/after cohorts and all 14 M28 primary cases; checked M14 managed/native result checksums | M28's original final raw receipt directories and benchmark DLLs are absent; embedded samples are evidence, not independently rerun qualification |
| Alternative fresh probe | Rebuilt the unchanged engine in an isolated .NET 10/C# 14 Release project; DLL `b48bf1cc500cc9774669cfc6aa4a95b931aa1039bfaca3f11ac48459c57b2805` | Reconstructed build configuration, not its historical qualification binary; 18 work/result probes, not its full test suite |
| Native oracle | Vendored SQLite **3.54.0**, enabled oracle DLL `c972993c7bd98b9c0c7aa8020bd4e3c93766945dbdee59a406e793b31569bdba` | Alternative historical native baseline is **3.53.4**; its Mac Microsoft.Data.Sqlite reference uses SQLite **3.53.3** |

Current native source ID is
`2026-10-09 15:46:58 be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3`.
All native implementation references below point to that local pin. The alternative's
architecture comparison (`tmp/docs/pumadb-sqlite.md`) describes its earlier M27
source; the supplied source includes subsequent M28.01–.23 changes. Its old
scan/EXPLAIN discrepancies must not be reported as still present without checking.

The source audit covers preparation/planning, scalar and relational execution,
aggregates/sorting, mutation dependencies, records/B-trees/cache/WAL, JSON, FTS,
RTREE, provider ownership and the corresponding performance/test evidence. It is
a targeted architecture/performance review, not a line-by-line correctness audit
of every file or a new platform/release certification.

Two historical measurement environments matter. M14 numeric/sort samples are from
an **M4 Pro / .NET 10.0.3**. M27/M28 common-v1 uses **M4 Max / .NET 10.0.12**,
WAL/NORMAL, a 1,000-page checkpoint threshold and separate direct-native/provider
denominators. Our current evidence also uses M4 Max/.NET 10.0.12, but different
SQL, populations, API ownership and runtime schedules. Neither dividing their
ratios by ours nor multiplying historical improvements predicts a port's gain.
The alternative's “448 case/engine batches” in M27 is unrelated to our **448
distinct scenarios**. Its older 468-cell matrix is also a separate population.

The supplied tree lacks its original root build/package configuration and final
`artifacts/`. The diagnostic build uses our installed SDK and isolated output,
with the supplied engine's friend-assembly names restored. An initial probe build
omitted those attributes and reported eleven unassigned test-hook field warnings
as errors; the corrected builds have zero warnings/errors. No production source
was altered. The original build attempt and probe receipts remain under
`artifacts/performance/m16-analysis/` and are hashed in the review JSON.

## What the alternative actually gained

The M26 results (`tmp/docs/reports/m26-performance-results.md`) report a
**57.56%** Mac mean write-latency reduction against their matched control, yet
writes still average **4.6961× native**. The combined work includes bounded page
membership, immutable undo/layout reuse, metadata caching and WAL/SHM/descriptor
changes. It does not isolate one mechanism's contribution. M27 then reports
**22.3%** lower P0 write latency and **4.2%** lower P0 read latency in its different
14-case common-v1 population. These percentages are not additive.

Latest M28 results (`tmp/docs/reports/m28-ab-results.md`), five paired launches:

| Alternative common-v1 case/group | Native slowdown | Latency / matched M27 | Interpretation |
| --- | ---: | ---: | --- |
| P0 reads, 5 cases | 1.717× | 1.005× | Broadly flat despite new access paths |
| P0 writes, 5 cases | 4.614× | 1.005× | Write goals still open |
| Prepared entity point | 1.955× | 1.005× | Provider operation, not our direct statement point fixture |
| Point update | 5.890× | 0.997× | Shared mutation remains expensive |
| Indexed point update | 6.447× | 1.003× | About 139 KB managed allocation per operation |
| Selective join | 1.705× | 1.070× | **23.4% more allocation**; broader shared-path iterator cost |
| Group | 1.138× | 1.002× | Encouraging typed/streamed implementation; different fixture |
| Sort | 0.699× | 0.990× | Encouraging bounded sort implementation; different fixture |
| Point delete | 5.445× | 0.993× | Not a general write-performance solution |

M28's new access diagnostics are more interesting than its nearly unchanged
primary means. At 2 MiB cache, composite/derived/clustered probes fall from 1,000
row visits to one; range/BETWEEN to three; IN input/probes from 4,000 visits to six;
block sort from 1,000 to 101. Their short diagnostic elapsed ratios are respectively
roughly 0.017–0.047×, 0.003–0.006× and 0.234× M27, **not native slowdowns**.
Our probes below determine which reductions are still available here.

Historical raw samples also substantiate representation changes:

| Alternative historical cohort/case | Before → after µs | Elapsed change | Allocation after/before | After/native |
| --- | ---: | ---: | ---: | ---: |
| M14 numeric/common selective join | 75.364 → 21.186 | −71.9% | 0.311× | 2.319× |
| M14 numeric/common group | 351.046 → 149.770 | −57.3% | 0.159× | 5.159× |
| M14 numeric/common sort | 542.570 → 175.223 | −67.7% | 0.094× | 1.887× |
| M14 numeric/common RTREE bounds | 216.146 → 17.778 | −91.8% | 0.084× | 3.840× |
| M14 typed sort, tied top-K | 106.685 → 63.322 | −40.6% | 0.219× | 2.048× |
| M14 typed sort, filtered sort | 109.574 → 68.124 | −37.8% | 0.251× | 2.167× |
| M14 scalar transfer, tied top-K | 63.609 → 53.490 | −15.9% | 1.000× | 1.724× |
| M14 scalar transfer, filtered sort | 69.846 → 57.090 | −18.3% | 1.000× | 1.774× |

These are five-launch historical cohort results, recomputed from the supplied
numeric (`tmp/eng/baselines/m14-numeric-common-after-osx-arm64.json`),
typed-sort (`tmp/eng/baselines/m14-typed-order-after-osx-arm64.json`) and
scalar-transfer (`tmp/eng/baselines/m14-batched-order-after-osx-arm64.json`)
records and their matching before files. Elapsed changes compare population
medians; native slowdowns are medians of within-launch ratios. The numeric/common
batch combines several changes; its gains cannot all be attributed to JIT kernels.
That same batch makes plain scans **3.2% slower** and preparation **3.7% slower**.
Later results supersede these absolute timings, but the source mechanisms remain
useful experimental leads.

Negative evidence must travel with the ideas:

- M28's first recursive-frontier implementation regressed **3.397× latency /
  12.855× allocation** by streaming a tiny literal UNION ALL repeatedly. Restoring
  bounded replay fixed most of it; the final extended Mac review still records
  **1.137× latency / 1.022× allocation**. Streaming is not automatically cheaper.
- Partial implication, multi-index union and skip-scan reduce scanning but grow
  setup allocation to **2.911× / 5.117× / 33.414×** M27 in the short diagnostic.
  Composite automatic indexing grows allocation **1.424×**, even when warmed
  latency improves to 0.656×. Avoid carrying those allocations into our fast paths.
- Large preparation remains **4.6% slower** in M28's warmed review despite lower
  allocation. Lazy token text alone does not establish better preparation.
- The M26 experiment ledger (`tmp/docs/reports/m26-implementation.md`)
  rejects sparse immutable replacement (1.0138× aggregate latency), cached index
  charge (1.0102×), and freeblock deletion (1.0494× aggregate, **1.3152× indexed
  deletion**) on Mac. Its page-one omission pilot improves only about **1.2%**.
- The M27 ledger (`tmp/docs/reports/m27-implementation.md`) rejects automatic
  point-prepare promotion and callback-owner shortcuts after consumer regressions.
  We should preserve public ownership/callback costs, not import those bypasses.

## Fresh three-engine work probes

Eighteen fresh-command probes ran locally against C6, the rebuilt alternative and
the pinned native oracle. All consume complete results. Each engine receives
1,000 rows `t(id,a,b,v)=(i,i%10,i,(i*7)%43)`, indexes `ab(a,b)` and `ib(b)`, a
clustered copy `w(a,b,v) PRIMARY KEY(a,b) WITHOUT ROWID`, and ANALYZE statistics.
A separate `p(id,v)` has `pv(v) WHERE v IS NOT NULL`.

These are **in-memory work/correctness observations with no timers**. Our
`FullScanSteps`, the alternative's `RowsVisited`/`IndexEntriesVisited` and native
`SQLITE_STMTSTATUS_FULLSCAN_STEP` have different definitions. Do not divide them
into slowdown ratios or interpret zero full-scan steps as zero storage work.

| Probe | Current observation | Alternative observation | Native / conclusion |
| --- | --- | --- | --- |
| Composite equality, secondary range, BETWEEN, simple derived projection, clustered PK | All return matching results with zero full-scan steps | 1/3/3/1/1 visited rows | Already bounded here; preserve as controls |
| Rowid IN three-key subquery | Matching result, zero full-scan steps | 6 visits, 3 index entries | Once-owned IN work already exists here |
| `SELECT DISTINCT id FROM t NOT INDEXED ORDER BY id LIMIT 3` | Stops at three outputs; still creates an ephemeral distinct set | Uniqueness proof removes duplicate tracking | Existing early LIMIT works; potential gain is allocation/setup |
| `SELECT count(*) FROM t` and `... FROM w` | 1,000 full-scan steps each | No SQL-row visits; counts B-tree cells | Native count uses page cell totals, 9 VM steps |
| `SELECT max(b) FROM t` | 1,000 full-scan steps | One index entry | Native extremum seek, 14 VM steps |
| `SELECT id,(SELECT max(b) FROM t) FROM t LIMIT 3` | 1,003 full-scan steps | Four visits including one extremum entry | Current scalar memoization exists; missing extremum access causes the expensive once-only subquery |
| `... INDEXED BY ab ORDER BY a,v LIMIT 3` | All 1,000 input rows processed, one sort | 101 visits, one equal-prefix block plus lookahead | Native 100 full-scan steps; partial-order sorting is a concrete gap |
| `SELECT DISTINCT a FROM t INDEXED BY ab ORDER BY a LIMIT 3` | 201 full-scan steps | 201 visited index entries | Native zero full-scan steps, 88 VM steps; adjacent deduplication alone leaves duplicate-key traversal work |
| Filter above `SELECT id,b FROM t UNION ALL SELECT id,b FROM t`, `b=123` | 4,000 full-scan counter increments across base/wrapper work | Two visited entries | Native two bounded searches; current counter is not 4,000 distinct base records |
| `SELECT id FROM p WHERE v=123` | Scans 1,000 rows | One index entry | Comparison implies partial-index NOT NULL predicate; native also seeks |

All non-CHECK read probes return the same ordered values in the final fixture. The initial
unqualified DISTINCT LIMIT probe had no ORDER BY and legitimately returned a
different subset through a different access order; it was replaced with the
explicit ordered control above, and its initial receipt is retained.

The CHECK probe exposes **one correctness defect**, with a consequent state
difference in the following read:

```sql
CREATE TABLE chk(a INTEGER CHECK(a>0),b INTEGER);
PRAGMA ignore_check_constraints=ON;
INSERT INTO chk VALUES(-1,0);
PRAGMA ignore_check_constraints=OFF;
UPDATE chk SET b=1;       -- native/alternative succeed; current returns 275
SELECT a,b FROM chk;     -- native/alternative (-1,1); current (-1,0)
UPDATE chk SET a=a;       -- all three return SQLITE_CONSTRAINT_CHECK (275)
```

Current and native match in **16/18** result/code observations; alternative and
native match in **18/18**. This is not a broad test-suite result. The current
full-suite pass predates this newly exercised dependency case. The plan requires
maintained tests and a fix before performance-oriented mutation pruning.

Reproduction in this supplied workspace uses the isolated projects under
`artifacts/performance/m16-analysis/{current,alternative-probe}/`, `fixture.sql`
and `queries.json`; `collect.py` verifies hashes, recomputes ratios and generates
the review JSON. The JSON preserves every final query, result, error and counter,
the fixture formula, source identities and artifact digests. M16.0 moves these
probes into maintained engine/parity and benchmark fixtures before optimization.

## Transfer findings by implementation layer

### 1. CHECK dependencies and reusable mutation facts — high confidence

Alternative ColumnDependencies (`tmp/src/PumaDB/Engine/ColumnDependencies.cs`)
caches referenced ordinals and generated-column dependency closure. Its
`Affected` uses syntactically assigned columns: `SET a=a` remains an assignment.
SQLite's [insert.c](../../vendor/sqlite/source/src/insert.c),
`sqlite3ExprReferencesUpdatedColumn` and `sqlite3GenerateConstraintChecks`, makes
the same distinction. Current [RowConstraints.Validate](../../src/PumaDB/Schema/RowConstraints.cs)
evaluates every CHECK, while [UpdateRegisters](../../src/PumaDB/Vm/UpdateRegisters.cs)
rejects CHECK-bearing tables from its prepared fast path.

Port the dependency model through existing statement/schema bindings. Preserve
rowid aliases/shadowing, generated chains, runtime ignore/trusted-schema policies,
registered functions, errors and trigger changes. Extend the same immutable facts
later to affected indexes, required OLD/NEW fields and FK adjacency. Do not infer
“unaffected” merely from old/new values comparing equal. **M16.1 / M16.11**.

### 2. Structural COUNT and indexed extrema — high confidence

Alternative ReadProofs (`tmp/src/PumaDB/Engine/ReadProofs.cs`) selects an eligible
nonpartial index or table and invokes `CountTreeEntries`; its
RelationalExtrema (`tmp/src/PumaDB/Engine/RelationalExtrema.cs`) reuses ordered
access and stops at the first qualifying non-NULL value. Current
[AggregateScan](../../src/PumaDB/Api/Database.AggregateScan.cs) reduces per-row
aggregate work but still visits records; general
[Aggregates](../../src/PumaDB/Api/Database.Aggregates.cs) lacks these whole-query proofs.

Use [select.c](../../vendor/sqlite/source/src/select.c) `isSimpleCount` and
[btree.c](../../vendor/sqlite/source/src/btree.c) `sqlite3BtreeCount` as the primary
algorithm: count table leaves, and index leaves **and interior entries**, never
table interior separators. This is page-proportional, not a persisted constant-time
row counter. MIN/MAX needs correct collation/order/NULL/residual handling and
conservative fallback for bare-column, multiple aggregate and callback cases.
Measure fresh prepare as well as scaling at 1k/10k/100k rows. **M16.2**.

### 3. Physical properties for DISTINCT and partial ordering — high confidence

Alternative ReadProofs (`tmp/src/PumaDB/Engine/ReadProofs.cs`),
RelationalStreaming (`tmp/src/PumaDB/Engine/RelationalStreaming.cs`) and
BlockSorting (`tmp/src/PumaDB/Engine/BlockSorting.cs`) carry uniqueness and
ordered-prefix facts. Current [QueryPipeline](../../src/PumaDB/Api/Database.QueryPipeline.cs)
constructs a distinct set whenever `plan.Distinct` is true;
[QueryOrder](../../src/PumaDB/Api/Database.QueryOrder.cs) answers full-order
satisfaction, leaving partially ordered input to the global sorter.

Adapt SQLite [select.c](../../vendor/sqlite/source/src/select.c) `codeDistinct`
(`UNIQUE`, `ORDERED`, unordered) and `pushOntoSorter`/`nOBSat` into our selected
access descriptor. Proven unique outputs need no deduplication; contiguous outputs
need an owned previous key; equal-prefix blocks can sort independently under the
existing spill budget. Preserve nullable UNIQUE semantics, collation, stable ties,
LIMIT/OFFSET and one-row lookahead. Native's further duplicate-prefix skipping is
a separate measured experiment; the alternative still visits 201 entries in the
ordered-distinct probe. Do not promise that adjacent deduplication fixes it.
**M16.3**, with sorter representation work in **M16.8**.

### 4. Broader safe predicate facts and UNION ALL pushdown — high confidence

Alternative PredicateFacts (`tmp/src/PumaDB/Engine/PredicateFacts.cs`) preserves
origin/residual information, caps equality propagation and recognizes comparison-
implied NOT NULL and qualifying OR partial-index terms.
DerivedPredicates (`tmp/src/PumaDB/Engine/DerivedPredicates.cs`) maps aliases,
predicate and projection demand into eligible UNION ALL legs, with an explicit
unequal-projection-width guard. Current
[Planner.PartialIndexImplied](../../src/PumaDB/Api/Database.Planner.cs) chiefly
matches identical conjuncts; [QueryRewrites](../../src/PumaDB/Api/Database.QueryRewrites.cs)
already flattens simple derived sources but excludes compounds from pushdown.

Port those missing rules through current binding instead of adding another planner.
Use [expr.c](../../vendor/sqlite/source/src/expr.c) `sqlite3ExprImpliesExpr`,
[where.c](../../vendor/sqlite/source/src/where.c) partial-index eligibility and
[select.c](../../vendor/sqlite/source/src/select.c) flatten/pushdown restrictions.
Retain original residuals when enforcement is unproved. Test large INTEGER/REAL
comparison, NULL, custom collation, invalid compound widths, materialized fences,
outer joins and observable expression timing. Tiny literal UNION ALL recursion
must retain its inexpensive path. **M16.4**.

### 5. Join planning and compact automatic indexes — medium confidence

Alternative RelationalJoinPlanner (`tmp/src/PumaDB/Engine/RelationalJoinPlanner.cs`)
costs access under the available outer prefix, retains up to two states per subset
for at most eight sources, and stores automatic-index keys plus replay positions.
Its optional 8 KiB Bloom filter is admitted after observed miss-heavy probes and
still performs exact comparisons for positives.

Current [OrderQueryLoops](../../src/PumaDB/Api/Database.QueryRewrites.cs) already
retains eight best alternatives per depth and carries winning `QueryAccess` objects
into execution. Replacing it wholesale with the alternative's eight-source search
would reduce supported search scope. Remaining costs include rebuilding candidate
source arrays/metadata and pure join iterator frames. Current
[EphemeralLookup](../../src/PumaDB/Storage/EphemeralLookup.cs) already hashes resident
keys and spills; a Bloom filter may only add overhead before spill. Its payloads
also copy full row values, so compact required columns or a budgeted stable row
reference deserve separate experiments.

Compare SQLite [where.c](../../vendor/sqlite/source/src/where.c)
`wherePathSolver`, `constructAutomaticIndex`, `whereCheckIfBloomFilterIsUseful`.
Measure planning separately from execution, hit-heavy/miss-heavy joins, tiny
inputs, LEFT/RIGHT/FULL semantics and spill. Our current join prepare **7.591–7.732×**
and inner/left execution **2.818–2.952× / 4.280–4.397×** justify this work; the
alternative's selective-join regression prevents claiming its architecture is
universally cheaper. **M16.5**.

### 6. Typed numeric execution and register lifetime — medium confidence

Alternative NumericProgram (`tmp/src/PumaDB/Engine/NumericProgram.cs`) executes
bounded pure integer/NULL programs in stack slots, commits only after successful
speculation, and falls back on unsupported values or overflow.
NumericKernel (`tmp/src/PumaDB/Engine/NumericKernel.cs`) optionally compiles
expression trees after 128 uses, with dynamic-code and memory guards; AOT retains
the interpreter. PreparedScalar (`tmp/src/PumaDB/Engine/PreparedScalar.cs`)
maps typed inputs and borrows one result register for immediate scalar consumption.

Our [ProjectionProgram](../../src/PumaDB/Vm/ProjectionProgram.cs) already uses
16-byte operations, execution-private `SqlValue` registers, direct single-operation
evaluation and reused callback arguments.
[BoundExpression](../../src/PumaDB/Vm/BoundExpression.cs) binds name resolution and
has integer comparisons. The remaining hypothesis is less dispatch/value movement
across cursor → predicate → projection, plus liveness-based temporary reuse. The
alternative's gains from removing boxed `object` values will not transfer one-for-one
to our existing value structs.

Start with a bounded static typed loop sharing arithmetic helpers. Only prototype
dynamic compilation if measurements justify compile cost, code memory and break-even
frequency. Check SQLite [vdbe.c](../../vendor/sqlite/source/src/vdbe.c) numeric
opcodes and [expr.c](../../vendor/sqlite/source/src/expr.c) temporary-register reuse.
No speculative callback/side effect may be repeated; preserve exact overflow/NULL/
affinity/subtype behavior and progress/interrupt accounting. Measure cold/default
runtime, tier transitions, warmed untiered, mixed-type fallback and rebinds.
**M16.6**.

### 7. Bounded hash and typed ordered aggregation — medium confidence

Alternative RelationalHashGroups (`tmp/src/PumaDB/Engine/RelationalHashGroups.cs`)
retains only aggregate states and one representative per group, with a charged
fallback; IntegerOrderedGroups (`tmp/src/PumaDB/Engine/IntegerOrderedGroups.cs`)
reads numeric covering keys into typed slots and separates grouping contiguity from
final output direction. Our [AggregateScan](../../src/PumaDB/Api/Database.AggregateScan.cs)
already streams eligible ordered groups and numeric/percentile states. Unordered
grouping generally uses [RecordSorter](../../src/PumaDB/Storage/RecordSorter.cs),
leaving bounded hash grouping and more direct typed input as candidates.

Use the current `SumAccumulator` and percentile/window implementations as semantic
authorities against native [func.c](../../vendor/sqlite/source/src/func.c)
`sumStep`/`sumInverse`/`sumFinalize` and [window.c](../../vendor/sqlite/source/src/window.c).
Do not duplicate the alternative's old SUM fixes without checking ours. Replay
after memory exhaustion is allowed only for proven pure input and cannot emit
partial output or invoke callbacks twice. Preserve integer overflow finalization,
floating accumulation order, representative rows, FILTER/HAVING, mixed keys,
NULL/collation and spills. Protect current fast multiple-percentile and sliding
median controls. **M16.7**.

### 8. Compact sorting and late ownership — medium confidence

Alternative IntegerSortedReads (`tmp/src/PumaDB/Engine/IntegerSortedReads.cs`),
SqlIntegerTopK (`tmp/src/PumaDB/Engine/SqlIntegerTopK.cs`) and
SqlRowStore (`tmp/src/PumaDB/Engine/SqlRowStore.cs`) use typed admission, shared
projected-key positions and stable row-reference merge scratch. Current
[QueryPipeline](../../src/PumaDB/Api/Database.QueryPipeline.cs) already rejects
losing top-K candidates before owning results, and
[RecordSorter](../../src/PumaDB/Storage/RecordSorter.cs) already has bounded heaps,
shared spool extents and fan-in merges. It still owns separate key/value arrays
and entry objects for survivors and spilled rows.

Prototype compact entries/key ordinals and typed admission using current value
semantics. Measure accepted/rejected candidate mixes, ascending/descending input,
ties, large OFFSET, full sort, wide text/BLOBs and forced spill; evaluate every
observable expression at the correct boundary even for rejected rows. Compare
[select.c](../../vendor/sqlite/source/src/select.c) `pushOntoSorter` and
[vdbesort.c](../../vendor/sqlite/source/src/vdbesort.c). Require lower complete-query
time, not just fewer allocations or faster isolated comparisons. **M16.8**.

### 9. Packed RTREE traversal and bounded cache admission — strong source case

Alternative RTreePackedTraversal (`tmp/src/PumaDB/Modules/RTreePackedTraversal.cs`)
tests coordinates in encoded node bytes and materializes only demanded output.
RTreeNodeCache (`tmp/src/PumaDB/Engine/RTreeNodeCache.cs`) is byte bounded,
separates branch/leaf LRU lists and favors keeping the branch path.
Current [RtreeModule](../../src/PumaDB/Extensions/RtreeModule.cs) decodes every loaded
cell into a `Cell` with a `double[]`, caches at most 256 nodes with whole-cache
clearing, and already preserves immutable owners/copy-on-write for mutations.
SQLite [rtree.c](../../vendor/sqlite/source/ext/rtree/rtree.c) `rtreeStepToLeaf` and
coordinate reads operate directly on node bytes.

Adapt packed read nodes and precise cache admission; keep decoded writable nodes
where mutation benefits from them. Our page references can be recycled, whereas
the alternative's `BlobLease` keeps immutable backing arrays alive: copying its
lease wrapper is unsafe. Design owned/leased encoded snapshots with explicit byte
charging and invalidation. Preserve all existing geometry/query callbacks, scored
ordering, auxiliary columns, coordinate rounding and mutation improvements.

The alternative performs additional rowid/parent mapping validation on ordinary
bounds reads. Its TableSetLookup (`tmp/src/PumaDB/Engine/TableSetLookup.cs`)
amortizes those checks over at most 64 sorted rowids. Our ordinary coordinate-only
traversal does not perform that same per-match mapping workload. Porting those
checks would add work; borrowing their batching idea is useful only for a current
consumer that already requires the lookups. Do not attribute the alternative's
mapping-batch gains to a missing cost in our engine. **M16.9 / M16.10**.

### 10. Storage primitives and mutation ownership — adapt narrowly

Alternative DeferredRecordField (`tmp/src/PumaDB/Storage/Format/DeferredRecordField.cs`)
keeps validated UTF-8/length inputs encoded until a consumer needs an ordinary
value. Its record reader has a validating integer/NULL lane and cursors reuse
logical row buffers. Current [RecordCodec](../../src/PumaDB/Core/RecordCodec.cs),
[BtreeReadCursor](../../src/PumaDB/Storage/BtreeReadCursor.cs),
[BtreeRecordComparer](../../src/PumaDB/Storage/BtreeRecordComparer.cs) and
[PageCache](../../src/PumaDB/Storage/PageCache.cs) already implement selective decode,
encoded comparisons and versioned compact validation. Investigate only remaining
copies/dispatch and useful batched sets under explicit transient ownership.

Our [BtreeTableResizePatch](../../src/PumaDB/Storage/BtreeTableResizePatch.cs), local
insert/delete/index patches, positioned overwrites and
[UndoStore](../../src/PumaDB/Storage/UndoStore.cs) are more directly aligned with
SQLite writable pages than the alternative's full immutable-image rebuilds.
Its planned M28 editable pages, encoded comparison and right-edge split tasks are
**unimplemented ideas**, not new proven implementations to port. Preserve our
current local-mutation gains. Finer tree generations, small-set admission and
validation metadata are conditional prototypes, not a justification to replace
the pager or import rich per-cell caches. **M16.10 / M16.14**.

### 11. DML, FK and trigger binding — incremental extension

Alternative BoundMutations (`tmp/src/PumaDB/Engine/BoundMutations.cs`) reuses
single-target/schema facts and closes a read cursor before ordinary mutation.
SqlMutation (`tmp/src/PumaDB/Engine/SqlMutation.cs`) avoids unchanged plain-index
key construction; ForeignKeyProbes (`tmp/src/PumaDB/Engine/ForeignKeyProbes.cs`)
distinguishes indexed probes from fallback scans. Our
[PreparedUpdate](../../src/PumaDB/Api/Database.PreparedUpdate.cs),
[UpdateRegisters](../../src/PumaDB/Vm/UpdateRegisters.cs),
[WriteIndexRegisters](../../src/PumaDB/Vm/WriteIndexRegisters.cs),
[ForeignKeys](../../src/PumaDB/Api/Database.ForeignKeys.cs) and trigger programs
already cover substantial binding and positioned mutation work.

Extend actual remaining general-path costs: dependency-selected index/FK work,
covering existence/count consumers, deferred conflict-row materialization and
stable target identities instead of wide replay where semantics permit. Compare
[update.c](../../vendor/sqlite/source/src/update.c),
[insert.c](../../vendor/sqlite/source/src/insert.c),
[fkey.c](../../vendor/sqlite/source/src/fkey.c) and
[trigger.c](../../vendor/sqlite/source/src/trigger.c). The alternative's M28.24–.36
still plans much of this too. Treat those as source-motivated hypotheses; do not
attach its M27 39.9% point-update gain to all of them. **M16.11**.

### 12. Preparation, API boundaries and JSON — preserve existing advantages

Alternative SqlToken (`tmp/src/PumaDB/Sql/Syntax/SqlToken.cs`) slices source
text lazily, while its provider has bounded AST/prepared caches, parameter
snapshots and execution frames. Our [SqlTokenizer](../../src/PumaDB/Sql/SqlTokenizer.cs)
already omits trivia, canonicalizes common spellings and stops at the first
statement; [Statement](../../src/PumaDB/Api/Statement.cs) binds numeric slots and
owns returned values. Its provider compatibility surface is not our native-style
API. Do not add ADO.NET collection, cancellation or ORM layers to obtain its
provider-relative benchmark numbers.

Our owned UTF-8 long-tail path still costs **2.849–2.969×**. Source slices, better
metadata reuse and liveness may help, but must retain complete SQL/tail ownership,
byte offsets, normalization and error contracts. SQLite
[tokenize.c](../../vendor/sqlite/source/src/tokenize.c) and
[prepare.c](../../vendor/sqlite/source/src/prepare.c) remain the comparison.

Alternative JsonUtf8Reads (`tmp/src/PumaDB/Functions/JsonUtf8Reads.cs`) avoids
its general object tree for simple fields, validating the full document before
returning a selected member. Our [JsonFunctions](../../src/PumaDB/Json/JsonFunctions.cs)
already has statement-local parse reuse, and
[JsonBinary](../../src/PumaDB/Json/JsonBinary.cs) / its path implementation work
directly with UTF-8/JSONB, including edits. Porting its object model would move
backward. Use its multi-field, malformed-tail and borrowed-input controls to
investigate our JSON virtual-table prepare/traversal and cache lookup costs
against [json.c](../../vendor/sqlite/source/src/json.c). **M16.12**.

### 13. FTS reads, pending writes and merges — shared unresolved work

Alternative BoundFtsReads (`tmp/src/PumaDB/Engine/BoundFtsReads.cs`),
FtsPostingCursor (`tmp/src/PumaDB/Modules/FtsPostingCursor.cs`) and
FtsSegmentMerge (`tmp/src/PumaDB/Modules/FtsSegmentMerge.cs`) provide examples
of bounded metadata, encoded leaves and streamed position handling. Our
[Fts5QueryCache](../../src/PumaDB/Extensions/Fts5QueryCache.cs),
[FtsQuery.Streaming](../../src/PumaDB/Extensions/FtsQuery.Streaming.cs),
[Fts5DoclistWriter](../../src/PumaDB/Extensions/Fts5DoclistWriter.cs) and
[Fts5Merge](../../src/PumaDB/Extensions/Fts5Merge.cs) already support streaming,
doclist indexes, reverse seeks and persisted incremental merges. Current C6 adds
packing and BM25 changes that must be preserved.

Both pending representations still use term/document/position object graphs.
Alternative FtsIndex (`tmp/src/PumaDB/Modules/FtsIndex.cs`) tracks mutation
bytes incrementally, but its M28.58 packed pending and .59 resumable merge goals
are unchecked. Native [fts5_hash.c](../../vendor/sqlite/source/ext/fts5/fts5_hash.c)
appends encoded postings, and [fts5_index.c](../../vendor/sqlite/source/ext/fts5/fts5_index.c)
`fts5IndexMergeLevel` controls merge work. Compact pending append/delta storage,
FTS4 bounded compaction and finer whole-term continuation are research/port tasks
with no alternative gain proven for our fixtures.

Start with cold source/frame setup and current full-scan/default-runtime profiles,
then shared pending/write ownership if measured. Preserve exact token bytes,
prefixes, detail/content modes, pending replacements, tombstones, rollback, native
exchange and query-after-write latency. Do not replace existing byte-preserving
term keys with the alternative's surrogate escape representation. **M16.13**.

### 14. WAL and platform work — mostly preservation, not wholesale transfer

Alternative WalFile (`tmp/src/PumaDB/Storage/Wal/WalFile.cs`) and
NativeWalIndex (`tmp/src/PumaDB/Storage/Wal/NativeWalIndex.cs`) optimize frame
writes, descriptors and shared-memory work. Current
[WalLog](../../src/PumaDB/Storage/WalLog.cs) already batches WAL bytes in bounded
64 KiB buffers and uses shared-memory frame lookup;
[PagePager.Commit](../../src/PumaDB/Storage/PagePager.cs) already avoids unrelated
page-one frames and updates the header only when required. Its proposed page-one
omission, checksum/lookup redesign or editable-page work is not missing wholesale
from our engine.

Use existing M15 shared-owner churn **1.683–1.843×** and NORMAL commit
**1.711–1.713×** profiles to choose any residual small-set/cache/ownership
experiment. Compare [pager.c](../../vendor/sqlite/source/src/pager.c),
[wal.c](../../vendor/sqlite/source/src/wal.c) and
[os_unix.c](../../vendor/sqlite/source/src/os_unix.c). Qualify locks, read marks,
checksums, savepoints, spill, checkpoint and external native owners before any
ownership shortcut. No DELETE journal mode, Linux qualification, provider/EF
replacement, STAT4, async implementation or full VDBE rewrite is part of M16.
M12/M13/M14 retain their separate scopes. **M16.14**.

## Test cases to adapt alongside implementation

The supplied tests contain useful regression cases as well as performance ideas.
Port their SQL, expected native behavior and ownership invariants through our
current API and SQLite 3.54.0 oracle. First check existing coverage; do not import
provider exception formatting, internal VM opcode budgets or historical allocation
ceilings as public contracts. These tests were inspected as source, not executed
as an alternative full-suite qualification.

| Supplied test source | Cases worth retaining or extending | M16 destination |
| --- | --- | --- |
| M28ConstraintTests (`tmp/tests/PumaDB.Tests/M28ConstraintTests.cs`) | Invalid existing rows, shadowed rowid names, callback/pragma changes, syntactic self-assignment, multiple UNIQUE conflict order | .1, .11 |
| M28ReadTests (`tmp/tests/PumaDB.Tests/M28ReadTests.cs`), M28OwnershipTests (`tmp/tests/PumaDB.Tests/M28OwnershipTests.cs`) | Bound-work reads, rebind/schema invalidation, execution/EXPLAIN agreement, execution-owned membership keys, overlapping clustered readers, false partial implication | .0, .2–.5, .10 |
| M28BoundaryTests (`tmp/tests/PumaDB.Tests/M28BoundaryTests.cs`) | Unequal compound widths, recursive literal replay, INTEGER/REAL precision, comparison affinity, nullable DISTINCT, block/membership spill, generated CHECK closure and automatic-index controls | .1, .3–.5, .11 |
| NumericProgramTests (`tmp/tests/PumaDB.Tests/NumericProgramTests.cs`), ScalarResultLeaseTests (`tmp/tests/PumaDB.Tests/ScalarResultLeaseTests.cs`) | Failed speculation leaves fallback untouched, changed storage classes, cancellation, reusable scalar ownership; adapt budget checks to our execution model | .6 |
| StreamingSortTests (`tmp/tests/PumaDB.Tests/StreamingSortTests.cs`) | Late mixed-type fallback without repeated predicates, stable ties, independent BLOBs, budgeted scratch, comparison/spill failure cleanup, RTREE metadata invalidation | .7–.9 |
| DirectRecordReadTests (`tmp/tests/PumaDB.Tests/DirectRecordReadTests.cs`), CriticalRecordValidationTests (`tmp/tests/PumaDB.Tests/CriticalRecordValidationTests.cs`) | Ancestor cycles, rollback/reverse resume, native overflow records, retained outputs and malformed unselected-field validation | .10 |
| M28PreparationTests (`tmp/tests/PumaDB.Tests/M28PreparationTests.cs`), DeferredJsonReadTests (`tmp/tests/PumaDB.Tests/DeferredJsonReadTests.cs`) | Token spans/values, comment-heavy allocations, late batch errors/reentrancy, malformed unselected JSON tails, duplicate keys and limits | .12 |

Keep deterministic work assertions separate from elapsed benchmarks. For every
adopted optimization, add a control that forces fallback and a reuse/ownership
case; lower work counts alone do not establish an end-to-end performance gain.

## Priorities and current performance context

| Order | Work | Evidence/expected mechanism | Completion evidence |
| --- | --- | --- | --- |
| First | M16.0–.4: baseline, CHECK, COUNT/extrema, DISTINCT/order, predicate pushdown | Fresh defect/work probes and concrete native algorithms | Passing differential cases; reduced actual work; paired elapsed/allocation gains |
| Next | M16.5–.8: join setup, typed loops, grouping, compact sort | Large current query ratios and historical alternative reductions | Cold/warm/fallback/spill results; no cheap-path regression |
| Next | M16.9–.11: packed RTREE, narrow storage adapters, remaining DML dependencies | Encoded-node and ownership/source differences; guarded transfer | Reads and mutation-after-read controls, corruption/rollback/resource tests |
| Profile before expanding | M16.12–.14: front end/API/JSON, FTS, pager/WAL | Several mechanisms already exist; residual costs need attribution | Isolated hypothesis/control and complete-family regression evidence |
| Every batch and final | M16.15 | Existing user performance contract | Original 448 plus separately named supplemental/default-runtime populations |

The current [performance overview](performance-status.md) remains authoritative:
**149/448 below 1.2×, 221/448 below 1.6×, 278/448 below 2×**, requiring **both
unrounded pairs** below each threshold. These cumulative counts were recomputed
from the existing completion JSON; no new full sweep was run for this review.
Prepared point lookup is already **1.057–1.060×** and trigger/audit insertion
**1.095–1.100×**, so broad changes must protect them. Dense/alternating record
encode controls are also already near target. General aggregate **2.050–2.214×**,
top-100 sort **2.718–2.735×**, JSON-each preparation **9.657–9.809×**, FTS5
insertion **8.711–8.943×** and RTREE changing updates **3.070–3.216×** remain
substantial; their exact contracts differ from alternative cases.

M16 must explicitly retain the confirmed full-family contentless-delete regression
(+19.9/+27.8%), inherited default-runtime complete-phrase gap, denser-leaf allocation
costs and original eight-case RTREE startup control. A forced-GC or isolated follow-up
cannot replace a failing full-history result. Existing M15 supplemental/default
runtime controls retain their populations; new probes are added separately.

Each implementation reports native slowdown and candidate/control elapsed change
separately, plus allocation/GC, preparation, first row, full consumption and relevant
work counters. Native and managed API ownership, durability, page/cache/spill/
checkpoint settings, result consumption and cold/warm history must match. Use
reversed paired runs with frozen controls, serial local benchmark processes and
unrounded thresholds; report repeated >5% changes and investigate >10% time **or**
ratio deterioration in both pairs. Do not inherit the alternative's aggregate
read-regression allowance as authorization for regressions here. Numerical
<1.2× gates stay open until attained; only individually justified less-common
exceptions can be proposed, never routine prepares, writes or query operators.
