# M17 preparation and shared-cost source review

Reference: pinned SQLite 3.54.0 under `vendor/sqlite/source`, compared with the
fixed M16 C10 engine and the M17 checkpoints. Native source, fixture sizes,
result ownership, cache budgets and WAL policies are unchanged. The
[checkpoint report](performance-m17-preparation.md) and machine-readable ledgers
provide the measurements; this review distinguishes measured reductions from
remaining hypotheses.

## Preparation mechanisms

| Actual path | SQLite mechanism | Managed cost and change | Admission and remaining work |
| --- | --- | --- | --- |
| `Database.Prepare` → `SqlParser.ParseExecution` → `SqlCompiler` | [prepare.c](../../vendor/sqlite/source/src/prepare.c) `sqlite3Prepare`, [tokenize.c](../../vendor/sqlite/source/src/tokenize.c) `sqlite3RunParser`, Lemon reductions in [parse.y](../../vendor/sqlite/source/src/parse.y) | The tokenizer already feeds a stack-backed grammar validator. Command AST construction is a subsequent token walk. C12 recurring core-text instrumentation records 0.845 µs/2,168 B for tokenization/grammar/parameters and 0.925 µs/1,696 B for AST construction. | Instrumented clocks include overhead. Eliminating the subsequent AST parse would require semantic Lemon reductions with equivalent error order, limits and lossless public parser behavior. Skipping grammar validation or caching complete benchmark statements is not an accepted optimization. |
| `SqlSemanticValidator.SelectCore` → `AddSource` → `SqlNameScope.TryResolve` | [resolve.c](../../vendor/sqlite/source/src/resolve.c) `NameContext`, `lookupName`, `sqlite3ResolveExprNames` | Scope-owned state replaces weak tables/identity hashing. Schema-owned symbols share immutable column definitions; one recent alias is retained only for ≤64 columns and ≤64 UTF-16 alias units. Resolved names carry exact table/column identity. | Catalog/module replacement discards symbols. Aliases still resolve ambiguity and outer scopes; no parameter, cursor or application callback is shared. Wide and long-alias cases retain the general path. |
| Function and row-vector validation | `resolveExprStep` records `NC_HasAgg`/`NC_HasWin`; `sqlite3ResolveExprNames` transfers aggregate/window facts to expression flags | Resolution retains negative scalar/function facts on the owned SELECT, so plain functions avoid another aggregate/window/vector traversal. Function metadata already resolved for a call is passed to clause/aggregate validation. Unchanged plans are no longer cloned just to set a function flag. | Aggregate/window nesting, HAVING, row vectors and scalar subqueries retain full checks. Reentrant authorization and registration invalidation still run. Unknown or manually constructed plans start without the negative proofs. |
| Subquery lookup and preparation | `Expr.x.pSelect`, expression code generation and lexical `NameContext` parents | `SubqueryExpression` directly owns its prepared child. This removes weak-handle/identity-hash lookup during every correlated evaluation as well as preparation. | C3/C4 alone regressed correlated execution by about 50%; C5's ownership change removed that regression in complete-family repeats. Independent statements retain separate bindings/reset state. |
| `OptimizeQuery` → `PropagateEqualities` | [where.c](../../vendor/sqlite/source/src/where.c) and [whereexpr.c](../../vendor/sqlite/source/src/whereexpr.c) propagate constants through compatible equality edges | A bounded 32-node negative proof avoids building a literal map when no connected column equality can use it. Resolved columns avoid repeated name/ordinal/affinity lookup. | Exceeding the proof budget retains the general pass. Affinity, collation, NULL and ASCII identifier rules remain. Native differential tests include unrelated and connected literals plus wide fallback predicates. |
| `OrderQueryLoops` → `PlanAccess` / `PlanVirtual` | `wherePathSolver` retains selected `WhereLoop` objects; `xBestIndex` receives only usable inputs | Original-order candidates reuse plan metadata. Plain unavailable table-function inputs are rejected before allocating reordered sources/rows. Chosen access paths are retained; schema statistics and used-table marking no longer repeat hash work. | Candidate costs, all legal join orders, CROSS/outer barriers and xBestIndex constraints remain. JSON still pays for virtual constraints, dependency proofs, row metadata and private bound arguments. A future availability bitset must retain correlated/outer-join and callback behavior. |
| Planner expression walks | [walker.c](../../vendor/sqlite/source/src/walker.c) visits existing expression vectors | Direct child enumeration already avoids temporary arrays. The M17 SELECT-vector pilot also removes heap iterator state from recurring walks, with the same columns/group/order/WHERE/HAVING/ON order. | C13/C14 are rejected after complete default-family regressions and inconsistent gains. The original SELECT iterator is restored; exact source and codegen evidence remain. No expression or validation step is omitted. |
| `PrepareQueryTree` → `ProjectionProgram.TryCreate` / `BoundExpression.TryCreate` | [expr.c](../../vendor/sqlite/source/src/expr.c) and [vdbeaux.c](../../vendor/sqlite/source/src/vdbeaux.c) bind operands and allocate private VDBE registers | Exact resolved ordinals and single-source scalar locality avoid another metadata lookup/walk. Small reference maps/sets retain four entries inline before falling back to hashing. Templates keep immutable instructions; executing statements own registers and callback frames. | No work is silently moved to first execution. Lifecycle reports retain fresh prepare/finalize, first complete execution and repeated execution separately. Aggregate binding and general virtual-table setup remain substantial. |

The C12 warm diagnostic reduces JSON loop planning from **8.18 → 2.87 µs**
(`json_each`) and **6.16 → 2.40 µs** (`json_tree`) relative to the fixed control.
Their remaining name-resolution phases are **2.94 / 2.69 µs** and allocate
**2,720 / 2,544 B**. Join planning remains **3.82 µs / 8,112 B**. These are
attribution measurements, not clean SQLite slowdown ratios or additive CPU
percentages. Complete raw phases retain every assigned SQL statement.

Table-function arguments currently undergo a preliminary full-scope binding
before their synthesized hidden-column equalities are bound. Consolidating those
visits is a future candidate, not an unconditional deletion: aliases, outer-join
restrictions, rewritten arguments, callback order and errors must match SQLite.

The remaining preparation priorities are concrete ownership and representation
changes, rather than another unconstrained cache:

1. Retain source-dependency masks alongside resolved expressions, following
   SQLite's `WhereMaskSet`/prerequisite masks. Candidate join orders currently
   repeat `AvailableThrough`, source lookup and expression walks. Preserve the
   full path for correlated, outer-join and virtual callback cases until the
   mask's scope and invalidation are proven.
2. Resolve table-function arguments once and propagate their semantic facts into
   synthesized constraints. SQLite converts resolved names into column operands;
   PumaDB still revisits name-shaped nodes. A valid change must preserve
   authorization, function-kind changes, error order and outer-scope ownership.
3. Combine aggregate argument binding and general operand discovery where they
   consume the same resolved tree. Keep private execution registers and callbacks;
   C12 aggregate binding still measures 1.54 µs/3,096 B in the instrumented query
   fixture and 1.95 µs/3,904 B for unsorted percentiles.
4. Evaluate semantic reductions in the existing compact grammar parser before
   attempting to remove the subsequent AST walk. This is a larger front-end
   change requiring native syntax/error differential tests; omitting grammar
   validation is not equivalent work.
5. C15/C16 tested the eight-byte simple-prepare allocation increase. It belongs
   to `SqlNameScope`, not `SelectPlan`: packing SELECT flags saves no allocation.
   A single copy-on-write column slot restores the old scope size but gives
   default-family regressions and does not restore the old UTF-8 median; both
   pilots are rejected. Future ownership changes must measure the full batch's
   GC history as well as per-operation allocation. Filtering collection samples
   out of acceptance is not permitted.

The [all-57 report](performance-m17-c12-preparation-targets.md) records each
remaining gate and its two largest measured phases. Reusing prepared statements
amortizes these setup costs; execution ratios remain independently measured.

## Other target groups and controls

| Group | Managed path and native comparison | Distinct quantities retained; next target |
| --- | --- | --- |
| M5 SQL/tail ownership | `Prepare`/owned SQL, versus `sqlite3Prepare`/`sqlite3_prepare16` and token offsets | String and preencoded UTF-8, full SQL materialization and tail consumption remain separate. A scope field adds 8 B in the C12 tail controls. Sample-level GC can move a seven-sample median; no-GC subsamples are diagnostic, never replacement acceptance. Source/window ownership is M17.3. |
| General queries | `AccessIterator`, `StreamGeneralQuery`, ephemeral group/sort stores versus `OP_Column`, `OP_Next`, `OP_SorterInsert` and `wherecode.c` | Native VM steps, managed driver steps, first result, owned rows, decoded fields/payload bytes, key comparisons, spill bytes and allocations have distinct meanings. Clustered/materialization history gates are retained. M17.5 covers execution beyond shared preparation. |
| JSON and functions | `JsonBinary`, `JsonTableModule`, prepared registers versus `json.c` JSONB/cache/virtual columns and `func.c` | Changing and cached JSON inputs, parsed bytes, cache hits, construction/copy work, callback dispatch and complete execution are separate. The math fast path follows native numeric-type inspection; a removal ablation isolates its contribution. M17.4. |
| FTS reads | `FtsQuery.Streaming`, `Fts5SegmentCursor/Seek`, `ShadowStore`, versus `fts5SegIterNextFrom`, `fts5DlidxIterInit`, `fts5Expr*` and FTS3 readers | Indexed/no-index and native/managed-written images are retained. Encoded bytes, leaf/doclist pages, index probes, resident-leaf advances, preparation, timed GC and JIT history are distinct. Byte-identical fixtures exclude writer geometry as an explanation for those specific comparisons. M17.6. |
| FTS writes/merges | pending graph, `Fts5Merge`, `Fts4Compaction`, versus `fts5_hash.c`, `fts5_index.c`, `fts3_write.c` | Pending/posting bytes, allocations/GC, WAL frames, input/output bytes, VFS reads/writes/syncs, per-step latency and complete endpoints stay separate. Requests of 1/16 pages do not imply equal completed work. Packed producer/consumer integration and persisted intra-term continuation remain M17.7–.8. |
| RTREE | node cache/packed reader/virtual cursor versus `rtree.c` node acquisition and coordinate decoding | Validated node bytes, visits, coordinate reads, cache hits/evictions/peak, owned outputs and callback costs. Large and tiny-budget controls remain. M17.9. |
| Managed callbacks | `InvokeScalarValues`, aggregate contexts and collation comparers versus `OP_Function`, `sqlite3VdbeMem*`, `vdbeapi.c` | Private argument/result ownership, callback count, aggregate state, comparisons and managed allocations. No application callback identity enters shared schema metadata. M17.10. |
| VACUUM/page conversion | record/image transfer versus `vacuum.c`/`backup.c`/B-tree transfer | Full endpoint checks, source/destination page size, read/write/WAL bytes, sync calls, first Step and total time. M17.11. |
| VFS/locking | generic range-lock owners and production database lock owners versus `os_unix.c`/WAL readmarks | The 57× generic owner-churn fixture is not whole-database locking. VFS calls/requested bytes are not kernel syscall counts. Identity checks at write entry and publication protect different change windows; no check or durability policy is removed. M17.12. |
| Codecs | bounded varints and packed record headers versus `util.c` and `vdbeaux.c` serial type decoding | Dense/alternating/NULL-heavy, bounded page edges, both endian directions, caller buffers and owned outputs retain independent ratios. Bounds/ownership work is not assumed redundant. M17.13. |

The original 448 ledger ranks concrete cases by absolute native/managed elapsed
time as well as ratio and owner. It does not sum unrelated benchmark times into a
claimed application speedup. Process work counters include fixture preparation,
warmups and disposal; native VM steps and managed driver counts are not equivalent
instructions. Missing per-path CPU or I/O measurements remain unmeasured.

## Inherited regression attribution

The M16 C24→C10 source diff adds a forward resident-leaf fast path guarded by
`!_descending`; reverse `LIMIT 1` does not take it. The same diff changes
single-source stream selection, segment metadata ownership and shadow lookup
setup. Those shared changes and runtime history are candidate causes; unchanged
file geometry and zero timed GC alone cannot establish a cause.

All twelve frozen C24/C10 extension images are byte-for-byte identical. The valid
shared-image harness still executes the original writer before substituting the
verified image, preserving writer/JIT/allocation history. The earlier pilot that
skipped fixture construction is retained and excluded from acceptance.

Fresh C12 original/default materialization at 1,000 rows is **3.28/3.54×**, versus
**1.80/1.87×** with the separate 100-warmup/2,000-prepare history. The default
10,000-row clustered result is **6.64/13.07×**; long history is **5.43/5.56×**.
JIT counters record different previously compiled method populations even when
no compilation occurs inside a short timed sample. This supports investigation
of compilation history; it does not prove that every difference is JIT overhead.
Validated generated code and a single-file pipeline reversion provide narrower
attribution. The reversion does not consistently recover clustered/materialized
performance and regresses some untiered reads; it is rejected. Default captures
show multiple Tier0/Tier1/OSR versions. Interleaved listings remain inconclusive;
code size and compilation counters do not measure CPU time in each version.

The complete FTS I/O comparison (`docs/performance/performance-m17-c12-fts-io-io.md`) finds
unchanged reverse read counts and no preparation read/write I/O for those cases.
Phrase/NEAR complete scans and phrase-offset read one fewer page than C24.
This narrows the file-access hypothesis without proving the cause of the earlier
21–24% increase. Read/write clocks exclude locking, mapping, metadata and
open/close; all clean writer and runtime histories remain separate.

No global tiering switch, forced GC, artificial warmup, larger cache or reduced
result work is introduced to turn these histories into passes. The earlier broad
FTS optimized-compilation pilot remains rejected. Unresolved repeated regressions
and every numerical miss stay visible in `docs/todo.md`.
