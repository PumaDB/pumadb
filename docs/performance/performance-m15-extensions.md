# M15.9–M15.12 FTS, RTREE and regression coverage

This pass removes historical-index loading from ordinary owned-content FTS writes,
bounds pending savepoint undo across flushed batches, writes native optional FTS5
doclist seek indexes, streams eligible compound FTS5 expressions, adds selective
FTS4 reads, removes repeated simple-query rowid copies, and reduces RTREE node/mapping work. The strict common-workload <1.2×
goal remains open. M15.9–M15.12 retain unchecked representation and acceptance
tasks. Implementation, measured qualification and remaining work are
recorded separately in [the roadmap](../archive/todo-m0-m17-2026-10-21.md#m159--m11-fts4fts5-writes-storage-layout-and-merges).

## Method and provenance

Measurements run serially on local macOS 26.6.2 arm64, Apple M4 Max, .NET SDK
10.0.401/runtime 10.0.12 Release. Original qualification uses
`DOTNET_TieredCompilation=0`, pinned SQLite 3.54.0, identical frozen harnesses and
unchanged native libraries. Slowdown means **managed median elapsed / native
median elapsed**. It is not a frequency-weighted engine average.

The baseline is commit `ef68b7a99fb8033e6a458282d9b11e6369e705e9` (`M15.5-8`),
frozen as `artifacts/performance/m15-extensions-baseline`, engine SHA-256
`7464efb556aac1d73787953f45d9f9cbc45474c7e92b4c56cadc7e2e87a15c7a`.
C9 is frozen as `artifacts/performance/m15-extensions-c9`, SHA-256
`1ff59ae7e7f703dd45d4dd34d9e3efb5bb2a19267c98cf365e5b87eb5c9e5b27`.
The C10 engine in `artifacts/performance/m15-extensions-c10` is
`71efa35c034ce74645e97b8928e4f880184aa8b4d41cf69d541ac7fdd5afc0b4`.
The historical C11 engine in `artifacts/performance/m15-extensions-c11` is
`677ee5181040a9ee91744e6ef865282aa9a79c04294f556aa22e51c36a494e08`.
The C15 integration engine in `artifacts/performance/m15-extensions-c15` is
`ecf837295636aaefd9388ca131dc98b20463b9688448f8cf5d333464292677d8`.
The C19 integration engine in `artifacts/performance/m15-extensions-c19` is
`867d7208a645167fa6a01f236b77b50c40a6593fc4b46dd007a2e925e6beabf8`.
The retained C27 engine in `artifacts/performance/m15-extensions-c27` is
`cb5e1a940e71560f33e50a58f0331138c87415be2ecc5aede0ba4b134818866b`.
The archive provenance includes source/binary/native hashes and build settings.
The evidence index verifies all eleven solution engine copies against C27 and
records older CacheInvestigation/CodecInvestigation outputs outside the solution
as unused historical artifacts.
Original fixtures, operation counts, checksum consumption, ownership contracts,
NORMAL/FULL modes and no-index controls remain intact.

Supplemental diagnostics use the same rebuilt harness on both archived engines.
They use native-generated images unless the name explicitly selects a managed
writer. Preparation, fixture creation, geometry and integrity checks are outside
query timing. Query step/checksum loops run in native C versus managed C#; the
coverage API/thread diagnostics instead use common C# orchestration on both APIs.
Two independent reversed before/after pairs each contain two warmups and seven
alternating samples. Raw reports retain every sample, not just medians.

## SQLite comparisons and implementation

Native paths below are relative to `vendor/sqlite/source/`. Managed classes are
under `src/PumaDB/`, primarily its `Extensions/` directory.

| Native implementation | Managed change and remaining adaptation |
| --- | --- |
| `ext/fts3/fts3_write.c` pending terms, content/docsize lookup, interior separators | `FtsWriteView`, `FtsIndex`, `Fts4QueryCache`: retokenize old owned content rather than loading historical postings; descend native term separators for selective reads; preserve prefix/language and replacement ordering. New external/legacy contentless rows use docsize existence checks; compaction, historical replacement and no-docsize fallback still use full logical representations. |
| `ext/fts5/fts5_hash.c`, `fts5_storage.c` document deletion and flush | `Fts5Storage`, `FtsModule`: partial pending write views; retain a small fresh complete view only under an estimated 8 MiB admission budget; cache quoted shadow names. Contentless-delete keeps native origins/tombstones and merge scheduling. |
| FTS savepoint/flush and pager rollback boundaries | `FtsPendingUndo`: coalesce repeated changes, compact only a released child's undo tail, capture the original pending image of active savepoints once at flush, discard completed-batch history. Memory follows pending batches/checkpoint depth, not every prior flushed batch. Individual oversized documents and full fallback views are separately accounted. |
| `fts5_index.c` `fts5WriteDlidxAppend`, `fts5WriteFlushDlidx` | `Fts5DoclistWriter`: native flags/page/rowid deltas, rowless leaves, multilevel carry and optional-index directory bit; publish directory entries once. Defer encoded blocks in a 64 KiB batch to preserve sequential leaf insertion. |
| `fts5_index.c` segment iteration, merge chunks and completion | `Fts5Merge`, `Fts5SegmentCursor`: reuse encoded directory storage, avoid duplicate immutable term copies, retain persisted progress/native-started resume. Whole-term work overshoot and partial-merge allocation remain visible. |
| `fts5_expr.c` `fts5ExprNodeNext_OR/AND/NOT`, phrase matching and NEAR alignment | `FtsQuery.Streaming`: align rowids before decoding candidate positions; stream phrase, boolean and NEAR results ASC/DESC; support bounded prefix expansion. Up to 16 expanded terms per prefix and 64 total streams. Rank ordering, token-data, dirty views, larger expansions and selected warm-cache paths retain the general evaluator. |
| Native FTS prepared shadow statements | `ShadowStore`: span arguments, one reset/clear cleanup per execution, stable prepared statements, cached quoted SQL. Core authorization, transaction and ownership checks remain. |
| `src/wal.c` `walIndexPageRealloc` / `WAL_HEAPMEMORY_MODE`, `sqlite3PagerClose` | `PagePager`, `WalLog`, `MemoryVfs`: private pagers use the existing 32 KiB heap-block WAL index; owned native mappings release after the final file/mapping lease. Public/shared filesystems preserve their lifetime. Deserialized images carry explicit ownership. |
| `src/memdb.c` `memdbEnlarge` uses realloc | Private `MemoryVfs` WAL storage uses zeroed, rented 64 KiB chunks instead of repeated managed contiguous growth. File limits, holes, truncation and live mapping leases retain their contracts. |
| `src/btree.c` positioned balance/owned page workspace | `Storage/BtreeBalance`: reuse an already decoded split leaf and its owned page as sequential split-output scratch. Cell copies remain separate; pager writes own their bytes before scratch reuse. No tree geometry, durability or pinned-page contract changes. |
| `src/whereexpr.c` BETWEEN virtual children | `Database.VirtualPlanner`: offer `>=` and `<=` constraints to virtual modules. Omit the parent BETWEEN only when both children are usable, selected and omitted; otherwise retain SQL filtering. This avoids full virtual-table scans for selective mutation ranges. |
| `ext/rtree/rtree.c` node acquisition, `ChooseLeaf`, `SplitNode`, row/parent mappings | `RtreeModule`: borrow immutable cells from the bounded node cache, clone changed node lists, reuse split sort/cumulative-bound arrays, prefer the smallest containing subtree, skip unchanged mappings, defer initial row mapping until its leaf is known. Identical-coordinate updates avoid removal/reinsertion. |

The pinned `rtree.c` defines `RTREE_REINSERT` but does not call forced reinsertion
on insertion. Adding it would not reproduce this native implementation. Managed
split order/tie breaks can still yield different tree geometry; diagnostics retain
node count, depth, encoded bytes and integrity checks alongside query/mutation cost.

The FTS5 decoded cache stays at 128 entries/8 MiB estimated postings, the encoded
and reverse-offset caches each at eight entries/64 KiB, and tombstone retention at
sixteen pages of at most 64 KiB. FTS4 adds a 128-entry/8 MiB estimated lookup cache; one immutable simple-query rowid vector shares that same entry/byte budget.
Active immutable borrowers, metadata, pending writes and complete fallback views
are outside these cache-owner caps. Estimates are admission charges, not measured
heap limits. No cache was expanded to fit a benchmark.

## Implementation checkpoints and rejected regressions

| Checkpoint | Evidence and decision |
| --- | --- |
| C1 | Ordinary-write/shadow/RTREE changes; 90 original controls. Dropping the small complete write view made a later prefix query cold and regressed small NORMAL updates. The experiment was revised. |
| C2 | Restored bounded small fresh-table view; 62 controls. RTREE identical-coordinate updates dropped roughly 10× to 1× native; changing-coordinate mutation allocation also fell. |
| C3 | Native optional seek-index writer; 111 controls. Seek coverage passed, but optimize/complete merge regressed. Retained for investigation, not accepted as a final result. |
| C4 | Compound streams and deferred RTREE row mapping; 111 controls. Broad phrase LIMIT improved sharply in the supplemental pilot. Cold prefix and ranked-query speculation added redundant work and was subsequently guarded. |
| C7 | Selective FTS4 reads and bounded flush/savepoint undo. Twelve focused cases compare original and explicitly forced-GC conditions; the latter isolate setup/GC effects and do not replace qualification. |
| C8 | Publish the split-directory entry once; reuse merge/position storage; stream unindexed prefix expansion only for ordered/limited consumers. The recurring gate was incomplete because its harness filter selected no query fixture; partial reports remain unqualified. |
| C9 | Defer doclist blocks in a bounded batch. The 96-case recurring gate completed with no >10% time/ratio regression in both pairs; all 3,527 then-current engine tests passed. |
| C10 | Share immutable finished position lists with pending state in partial write views. Correct oversized doclist-node reading; a large document bypasses deferred-block admission. Strengthened compound fixtures and new oversized-document tests bring the passing engine suite to 3,529. |
| C11 | Push virtual BETWEEN bounds only with correct parent-predicate ownership; avoid historical FTS5 loads for new external-content inserts with docsize. Eight more tests bring the engine suite to 3,537. |
| C12 | Docsize-based existence checks extend to new FTS4 external/contentless and FTS5 legacy contentless rows. A single immutable FTS4 rowid vector shares the existing lookup budget and removes repeated simple-query copies. Four new differential tests; all sixteen focused original controls have no repeatable regression flag. |
| C13 | Reuse the already-owned B-tree input page as split-output scratch after cells have been copied. The pager takes ownership before the next output is built. All 3,541 engine tests pass, including structural split, pinned-page, savepoint and native-read controls. |
| C14 | Reuse the decoded leaf already obtained by the insertion capacity check when the general balancer needs its parent path. This removes a duplicate page copy and cell materialization without changing split geometry. Full engine/parity suites pass. |
| C15 | Preserve the historical FTS4 replacement check when a docsize row exists: an empty document has docsize but no postings. Two native comparisons bring the full suite to 3,543 engine tests; 13,611 parity tests pass with 188 unchanged skips. This integration checkpoint precedes the final merge-packing change. |
| C16–C18 | RTREE struct sort, eager geometry compilation and precomputed-key sorting did not consistently fix the default-runtime regression; all three are rejected. |
| C19 | Stream merge leaves using native footer/position packing; six new boundary variants and all 3,549 engine / 13,611 parity tests pass, with 188 unchanged skips. Integration candidate before the private-memory changes. |
| C20–C23 | Diagnostic reversions of RTREE kernels, B-tree splitting and shadow argument calls, followed by small-argument overloads. None reliably removes the default-runtime flag. These variants are not retained. |
| C24 | Private VFS ownership and explicit lease-aware release; tests cover deserialization, public persistence and outstanding/unlinked mappings. The original delete GC flag persists. |
| C25 | Private WAL indexes use existing pooled 32 KiB blocks; the storage diagnostic removes a 64 MiB native mapping but identifies repeated private WAL buffer copies. |
| C26 | Unpooled 64 KiB private WAL chunks remove large-array growth. All 69 affected tests pass; 12 maintenance and four delete diagnostic cases have no repeatable regression flag. |
| C27 | Pool the zeroed chunks, returning them on release or mapping promotion; add stale-byte reuse coverage. All 3,557 engine and 13,611 parity tests pass; 448 original plus 74 supplemental scenarios and regression follow-ups are retained. Default-runtime RTREE startup and numerical gates remain open. |

The merge investigation found a concrete storage-layout amplification. Writing a
high-numbered doclist block after each broad term turned subsequent ascending leaf
inserts into middle-of-B-tree inserts. Original optimize wrote 428,512 WAL bytes;
the early seek-index candidate wrote 585,072 bytes despite only hundreds of extra
encoded index bytes. C9 writes 432,632 bytes, one extra 4 KiB frame. Its optimize
allocation is 5,875,272 B versus baseline 6,308,592 B. Complete-sixteen-page merge
still allocates more (13,341,760 versus 10,830,808 B in the gate); pre-existing
high-numbered output/index nodes during resume constrain sequential insertion.
C13 reuses split-output page scratch and cuts the larger diagnostic complete16
allocation from 10,389,560 to 9,755,080 B; native-started resume drops from
10,173,016 to 9,538,536 B. The no-geometry-probe control changes only +3.2% /
+2.8% versus baseline in that pilot, while the probed control remains +15.2% /
+13.1%. Both controls remain; untimed probes can still change cache/GC history.
C14 additionally avoids decoding the split leaf twice.

Source comparison identified a separate packing gap: native
`fts5WriteAppendTerm` charges the actual footer length plus `nTerm+2`, and
`fts5WriteAppendRowid`/`fts5WriteAppendPoslistData` fill pages through the last
position varint. C19 applies that rule to streaming merges, maintaining the
encoded directory incrementally instead of reserving three bytes per term,
eight page bytes and worst-case row headers. It retains 16-bit leaf headroom.
The ordinary pending-index writer still has conservative packing.

The C19 paired merge experiment (`docs/performance/performance-m15-extensions-c19-merge.md`) now
matches native output geometry on the 6,000-row fixture: completion produces
335 leaves / 166,837 encoded bytes in 13 steps (formerly 381 / 166,872 in 15),
and optimize produces 327 / 166,774 (formerly 369 / 166,804). The first short
request produces 33 leaves, as native does; whole-term overshoot remains explicit.
Completion WAL writes fall from baseline 1,371,992 to 1,347,272 bytes and from
C15's 1,483,232 bytes. Optimize WAL writes increase to 444,992 versus baseline
428,512 despite denser encoded output: logical leaf size and B-tree/WAL packing
are different quantities. Keep both metrics.

C19 complete16 allocation is 8,870,704 B (baseline 7,878,608; C15 9,406,440),
optimize is 5,673,608 B (baseline 6,337,808), and native-started resume is
8,648,672 B (baseline 10,454,112). The six paired controls have no repeatable
>10% time/ratio flag. Seventy affected tests pass, including six added page-size
variants covering 32, 127 and 65,536 bytes with signed extreme rowids, overflow
positions, native reads, rollback and resume. Completion allocation above baseline
remains open; denser packing does not eliminate optional-index/B-tree work.

Contentless in-memory controls showed alternating GC-sensitive spikes. In C7,
original detail-column time changed −45.9% / +26.5% across pairs; isolated
forced-GC diagnostics changed between approximately −3% and +2.3% for the three
flagged paths, with lower allocation. Original measurements are retained; the
controlled experiment is evidence about GC history, not permission to replace
those conditions or waive a repeatable regression.

The C12 FTS4 prefix follow-up removes a repeatable original-control regression:
allocation falls from 10,524 to 7,035 B/query, with managed time 12.29 / 12.07 ms
versus baseline 12.09 / 12.25 ms for 500 queries. The earlier C11 samples had a
Gen0/Gen1 collection during every timed repeat; C12 avoids the rowid-vector copies
without forcing collection or changing the fixture. Ratios remain 2.67 / 2.65×.
All sixteen retained extension/lookup controls in that follow-up have no repeatable
>10% flag. Cache budget and active-cursor ownership remain explicit.

## Large-fixture cause investigation

The [C10→C11 comparison](performance-m15-extensions-range-cause.md) uses seven
fixtures in two reversed pairs. `BETWEEN` had no virtual constraints, so updating
300 rows fetched all 20,000 virtual rows. SQLite's `whereexpr.c` produces two range
children. C11 does the same and drops the original predicate only when both bounds
are enforced. A module accepting just one bound still receives correct residual
SQL filtering. New tests cover one/both accepted bounds, NULL, numeric/text
rowid affinity, reverse bounds, LIMIT/OFFSET and FTS/RTREE mutation results.

| Workload | C10 managed ms | C11 managed ms | Current slowdown | Managed change |
| --- | ---: | ---: | ---: | ---: |
| FTS4 range update | 41.59 / 42.09 | 4.63 / 5.52 | 4.52 / 5.17× | −88.9 / −86.9% |
| FTS5 range update | 40.83 / 40.01 | 4.31 / 4.27 | 5.48 / 5.33× | −89.4 / −89.3% |
| Contentless range update | 10.15 / 9.89 | 2.46 / 2.39 | 3.69 / 3.62× | −75.8 / −75.8% |
| FTS5 external insert | 70.91 / 71.27 | 1.88 / 1.88 | 4.43 / 4.42× | −97.4 / −97.4% |

Equivalent explicit `>=`/`<=` update controls remain in the harness. FTS5 changes
+6.8% / +0.1%, contentless −4.8% / −0.2%, FTS4 −11.9% / −11.6%; the large range
improvement is explained by avoided scans. External inserts use docsize to check
existence and retain partial pending state. Replacement/deletion and external
`columnsize=0` still use the historical path, preserving stale-content semantics.
These supplemental results do not substitute for final original-control checks.

## Final original-control inventory

**448 scenarios: 151 below 1.2× in both pairs, 289 above, 8 crossing.** The paired baseline has 151 below 1.2× in both pairs, 289 above, 8 crossing.
Counts include all diagnostic/ownership contracts; they are not workload-frequency weights or a whole-engine average. The strict common-workload acceptance gate remains open.

The complete scenario inventory (`docs/performance/performance-m15-extensions-completion-scenarios.md`),
machine-readable summary (`benchmarks/results/m15-extensions-completion-summary.json`) and
hashed manifest (`benchmarks/results/m15-extensions-completion-manifest.json`) retain all 112 raw reports.
Each paired cell is run 1 / run 2. Original cases are unchanged; larger fixtures are separate.

| Original control | Current slowdown × | Managed time change % | Managed elapsed before → current, ms |
| --- | ---: | ---: | ---: |
| RTREE identical-coordinate update | 1.17 / 1.06 | -88.1 / -89.3 | 5.09 / 5.14 → 0.60 / 0.55 |
| RTREE changing-coordinate update | 5.90 / 5.39 | -40.5 / -45.3 | 5.21 / 5.21 → 3.10 / 2.85 |
| RTREE insert | 6.70 / 6.73 | -37.0 / -39.1 | 3.25 / 3.30 → 2.05 / 2.01 |
| RTREE delete | 5.74 / 5.79 | -29.8 / -32.2 | 3.23 / 3.27 → 2.27 / 2.22 |
| RTREE range query | 2.74 / 2.74 | -22.8 / -24.6 | 8.32 / 8.46 → 6.43 / 6.38 |
| FTS4 insert | 5.28 / 5.25 | -35.6 / -37.0 | 1.75 / 1.79 → 1.12 / 1.12 |
| FTS4 delete | 4.47 / 4.40 | -31.8 / -33.3 | 2.09 / 2.12 → 1.43 / 1.42 |
| FTS4 indexed-prefix query | 2.63 / 2.59 | -6.4 / -5.8 | 12.63 / 12.55 → 11.82 / 11.83 |
| FTS5 insert | 9.38 / 9.56 | -1.0 / -0.4 | 1.25 / 1.24 → 1.24 / 1.23 |
| FTS5 delete | 6.86 / 6.83 | -28.8 / -28.7 | 2.00 / 2.00 → 1.43 / 1.43 |
| RTREE individual NORMAL update | 1.99 / 1.99 | -30.5 / -33.0 | 1.33 / 1.36 → 0.93 / 0.91 |
| RTREE individual FULL update | 1.41 / 1.36 | -24.9 / -22.6 | 2.90 / 2.65 → 2.18 / 2.05 |
| FTS4 individual NORMAL update | 2.14 / 2.12 | -42.4 / -41.2 | 3.30 / 3.22 → 1.90 / 1.89 |
| FTS5 batch FULL update | 1.90 / 1.89 | -5.9 / -7.2 | 2.94 / 2.94 → 2.76 / 2.73 |
| FTS5 complete16 merge | 2.51 / 2.46 | -2.4 / -2.0 | 8.81 / 8.93 → 8.60 / 8.75 |
| FTS5 optimize | 2.55 / 2.47 | -10.9 / -5.2 | 6.54 / 6.15 → 5.82 / 5.83 |

All 3,557 engine tests and 13,611 imported parity tests pass, with 188 unchanged
skips. The Release solution builds with zero warnings/errors. Fifty-eight new
engine cases include native/managed doclist interoperability, oversized positions,
expression streaming, RTREE mutation/snapshot behavior, nested pending rollback,
virtual BETWEEN residual semantics, empty documents, merge page/varint boundaries,
private storage lifetime, chunk boundaries and zeroed reuse,
and six additional process-crash cases.
B-tree scratch reuse also passes existing split, overflow, pointer-map, pinned-page
and savepoint/native-read coverage.

## Regression investigations

The retained C27 448-case sweep (`docs/performance/performance-m15-extensions-completion-scenarios.md`)
flags two original controls. Custom-collation partitions change +8.3% / +16.3%
in managed time and +11.5% / +13.0% in ratio; descending column-detail LIMIT
changes +10.5% / +23.4% in time. The 63-case whole-family follow-up (`docs/performance/performance-m15-extensions-completion-followup-scenarios.md`)
retains all fourteen API and 49 lookup controls and has no repeatable >10% flag.
The collation control is still +7.2% / +5.5% in time; descending column detail
is +12.2% / +1.6%. This does not establish zero cost or erase the original flags.
Both remain above 1.2×; callback/partition allocation and cold-lookup setup remain
targets. The final original delete-commit control, previously regressed, now
improves 44.7% / 51.3% and measures 2.37 / 2.40× native.

The final 74-case supplemental matrix flags `written_managed_no_index_seek`
in managed time (+50.8% / +11.2%) and BLOB NORMAL writes in ratio (+21.5% /
+33.2%). BLOB managed time changes only +1.8% / +6.5%, while native time falls
16–20%; allocation is effectively unchanged. The no-index case retains identical
encoded geometry (931,656 bytes, 2,011 leaves, no doclist index) and changes
allocation by −24 bytes; native time also rises 68.2% / 4.1%. These observations
do not establish an increased managed instruction count.

The [nine-case writer-layout/BLOB follow-up](performance-m15-extensions-completion-supplemental-followup.md)
does not repeat either flag: no-index seek time changes −21.0% / −11.0%, and
BLOB NORMAL −6.1% / +8.4%. A different short native-written reverse seek flags
+10.2% / +24.6% managed time while native time rises more and slowdown improves
3.3% / 18.0%. A [six-case writer confirmation](performance-m15-extensions-completion-writers-confirmation.md)
has no repeatable flag, but that reverse seek still varies −17.7% / +47.8%.
Keep the raw dispersion; these controls are not evidence of stable sub-1.2×
performance or a universal no-regression result.

The [repeated default-runtime cohort](performance-m15-extensions-completion-default-followup.md)
confirms the skewed RTREE startup regression at +17.8% / +23.0% in managed time
(after +27.5% / +18.8% in the first pair). Reader/writer contention changes
+29.2% / −0.7% in the follow-up, retaining its scheduling/runtime variation.
The RTREE compilation-history evidence below explains a contributing difference,
but the original startup contract remains unresolved.

The C15 448-case sweep (`docs/performance/performance-m15-extensions-current-scenarios.md`) flagged
eight controls in managed time or ratio. The 167-case whole-family follow-up (`docs/performance/performance-m15-extensions-followup-scenarios.md`)
retains the flagged records, pager, B-tree, expression, lookup, merge and transfer
families and has no >10% flag repeated in both pairs. Timing variation remains;
this is not a claim that every individual measurement improves.

The 131-case recurring gate flagged in-memory contentless update commits. Timed
allocation fell about 3%, while the slower run had a full collection in its
runtime history. Original, forced-GC and four-times-longer controls (`docs/performance/performance-m15-extensions-gc-io-followup-scenarios.md`)
show no repeatable update regression. The forced-GC diagnostic does not replace
the original conditions. A short-merge I/O probe explains its separate spike:
managed time 1.1542 → 2.1072 ms accompanies measured file-call time 0.5380 →
1.4956 ms, with identical calls/bytes/syncs and 103,032 WAL bytes; allocation falls
313,680 → 295,792 B. This attributes the observed increase to file-call latency,
not increased I/O volume or a measured CPU profile.

The supplemental BLOB NORMAL-write flag repeated at +12.5% / +11.9% in an
[uninstrumented follow-up](performance-m15-extensions-supplemental-followup.md).
A separate [VFS diagnostic](performance-m15-extensions-blob-io.md) has −0.7% /
+2.4% elapsed change, exactly unchanged allocation (5,116,352 B), calls, byte
counts and syncs. Managed file-call duration accounts for most of the operation.
The C17 diagnostic engine changes only RTREE relative to C15; BLOB/core code is
the same. This is evidence against an added BLOB work regression, while the
original latency flag remains visible. BLOB reads still issue 8,450,148 managed
read bytes versus 4,329,508 native; NORMAL writes read 12,623,972 versus 4,202,496
bytes and write 8,396,880 versus 4,227,152 bytes. Reducing that existing amplification
is a further pager/BLOB target.

Default-runtime skewed five-dimensional RTREE mutation is a confirmed timing
regression in C15: +21.1% / +22.6%, despite allocation falling 291.2 → 180.7 MB
and GC pauses around 3 ms. Untiered timing improves. Per-sample managed time falls
125 → 84 ms across one default-runtime run, suggesting tiering/warmup effects;
that trend alone does not establish the cause or excuse the regression.
Experiments C16 (struct comparer), C17 (eagerly optimized geometry methods), and
C18 (precomputed numeric sort keys with deterministic ties) did not resolve it
consistently and are **not retained**. Their paired reports preserve the negative
results. C20 restores the original RTREE kernels and still regresses +58.9% /
+55.3%; C21 restores original B-tree splitting and still regresses +51.1% /
+29.7%. Restoring argument arrays (C22) and adding centralized small-argument
helpers (C23) also fail to remove it. These reversions are diagnostic only; the
retained code keeps the allocation/work reductions. Separate isolated and longer
warmup controls test the effect of prior process execution below.

The [C27 compilation diagnostic](performance-m15-extensions-completion-jit.md)
adds counters outside query timing. During seven RTREE samples, current compiles
1,934 / 1,975 methods versus baseline 466 / 554; process compilation totals
477 / 489 ms versus 170 / 184 ms. These totals include background threads and
are not additive query CPU time. Current-thread compilation totals are 21.5 /
20.8 ms versus 10.8 / 12.9 ms. Current RTREE time falls from 146–148 ms in the
first sample to 58–64 ms in the last; baseline ends at 89–102 ms.

This establishes different compilation histories during the measured workload.
The faster preceding FTS work changes how much execution occurs before RTREE;
its precise contribution versus each method's tier/code shape is not isolated.
The [sixteen-warmup control](performance-m15-extensions-completion-history.md)
improves 26.0% / 21.4%, while the [isolated original warmup](performance-m15-extensions-completion-isolated.md)
changes −12.5% / +19.5%. Keep the original default-runtime regression visible;
longer warmup does not qualify startup latency. The final default-runtime
reader/writer control also regresses 15.4% / 13.6%; barriers, scheduling, query
preparation and compilation remain in that contract. Its cause is not resolved
by the RTREE investigation.

## Final supplemental results

The [74-case inventory](performance-m15-extensions-completion-diagnostics.md) and
paired raw summary (`benchmarks/results/m15-extensions-completion-diagnostics-summary.json`)
retain all larger shapes, coverage cases and merge controls. These results use C27 and the same rebuilt harness on both engines.

| Supplemental scenario | Slowdown × | Managed change % | Managed before → current, ms | Allocation before → current, B (pair 1) |
| --- | ---: | ---: | ---: | ---: |
| phrase_cold_limit | 1.40 / 1.12 | -97.9 / -95.7 | 11.52 / 11.01 → 0.25 / 0.47 | 12,080,856 → 73,104 |
| phrase_cold_complete | 3.69 / 3.59 | -51.9 / -50.9 | 13.34 / 12.87 → 6.42 / 6.31 | 13,200,800 → 3,151,048 |
| near_cold_limit | 1.23 / 1.28 | -98.8 / -99.0 | 22.73 / 22.54 → 0.27 / 0.23 | 41,174,832 → 75,880 |
| near_cold_complete | 5.18 / 5.47 | -53.8 / -53.2 | 24.32 / 24.22 → 11.24 / 11.34 | 42,294,776 → 3,153,824 |
| and_cold_complete | 2.36 / 2.24 | -72.2 / -74.8 | 14.05 / 14.03 → 3.90 / 3.54 | 16,351,120 → 1,439,136 |
| or_cold_complete | 2.32 / 2.27 | -47.7 / -40.4 | 6.12 / 5.85 → 3.20 / 3.49 | 8,434,816 → 1,300,104 |
| not_cold_complete | 2.32 / 2.29 | -50.8 / -44.9 | 6.10 / 5.89 → 3.00 / 3.25 | 8,251,824 → 1,140,776 |
| prefix_cold_limit | 0.39 / 0.49 | -90.9 / -90.3 | 3.81 / 3.68 → 0.35 / 0.36 | 7,163,640 → 210,224 |
| prefix_cold_complete | 1.65 / 1.80 | -46.7 / -47.3 | 5.40 / 5.39 → 2.88 / 2.84 | 8,283,584 → 1,415,032 |
| phrase_offset | 4.56 / 4.84 | -53.8 / -54.9 | 11.89 / 12.03 → 5.49 / 5.42 | 12,081,360 → 1,630,448 |
| fts4_large_update | 5.23 / 5.20 | -96.1 / -96.0 | 132.17 / 130.39 → 5.20 / 5.21 | 105,776,080 → 6,892,200 |
| fts5_large_update | 5.62 / 5.64 | -96.6 / -96.6 | 123.03 / 121.07 → 4.19 / 4.17 | 96,344,208 → 5,954,912 |
| contentless_large_update | 3.31 / 3.62 | -76.0 / -75.2 | 10.20 / 10.16 → 2.45 / 2.52 | 14,641,168 → 3,834,920 |
| external_large_insert | 4.20 / 4.53 | -97.2 / -97.3 | 69.50 / 68.84 → 1.94 / 1.88 | 62,332,344 → 2,941,656 |
| fts4_contentless_large_insert | 4.05 / 3.87 | -97.0 / -97.0 | 80.46 / 79.70 → 2.42 / 2.36 | 70,438,424 → 3,940,872 |
| fts4_external_large_insert | 3.89 / 3.38 | -96.7 / -96.0 | 81.20 / 80.36 → 2.68 / 3.24 | 70,833,504 → 4,334,424 |
| legacy_contentless_large_insert | 4.80 / 4.93 | -97.3 / -97.2 | 70.59 / 68.06 → 1.91 / 1.90 | 62,332,344 → 2,941,656 |
| clustered3_changing | 2.39 / 2.37 | -11.1 / -8.1 | 15.29 / 15.02 → 13.59 / 13.80 | 33,348,160 → 19,475,544 |
| skewed5_changing | 6.37 / 6.43 | -25.5 / -25.7 | 88.81 / 88.45 → 66.15 / 65.68 | 291,232,896 → 181,004,856 |

A ratio crossing 1.2× remains open. Large write improvements include avoided full historical loads and selective virtual BETWEEN constraints; explicit-bound controls remain in the full supplemental inventory.

| Coverage contract | Slowdown × | Managed before → current, ms |
| --- | ---: | ---: |
| large_sort_budget1024 | 66.59 / 67.02 | 1370.63 / 1348.53 → 1352.48 / 1354.70 |
| large_window_budget1024 | 66.78 / 66.83 | 1389.53 / 1382.77 → 1381.61 / 1385.27 |
| large_join_budget1024 | 42.00 / 43.17 | 1405.18 / 1381.91 → 1399.30 / 1397.46 |
| large_sort_budget16777216 | 1.05 / 1.04 | 17.77 / 18.25 → 18.58 / 18.95 |
| large_window_budget16777216 | 0.77 / 0.78 | 15.49 / 15.68 → 15.79 / 16.28 |
| large_join_budget16777216 | 1.42 / 1.41 | 53.01 / 46.73 → 47.05 / 45.03 |
| fk_trigger_cascade_NORMAL | 8.59 / 8.62 | 331.29 / 328.49 → 329.95 / 330.49 |
| checkpoint_sql_NORMAL | 6.04 / 5.74 | 8.88 / 9.06 → 8.73 / 8.63 |
| fk_trigger_cascade_FULL | 8.67 / 6.93 | 327.99 / 327.15 → 333.99 / 330.53 |
| checkpoint_sql_FULL | 6.11 / 5.54 | 9.17 / 9.08 → 8.83 / 8.41 |
| cold_open_schema_close | 0.81 / 0.81 | 6.22 / 5.84 → 5.78 / 5.87 |
| blob_read_64k | 1.67 / 1.57 | 2.47 / 2.19 → 2.47 / 2.09 |
| blob_write_64k_NORMAL | 1.77 / 1.76 | 11.15 / 10.61 → 11.35 / 11.30 |
| blob_write_64k_FULL | 1.65 / 1.77 | 12.03 / 12.07 → 11.26 / 12.04 |
| eight_readers_one_writer_NORMAL | 1.52 / 2.19 | 2.32 / 2.31 → 2.29 / 2.18 |
| eight_readers_one_writer_FULL | 1.17 / 1.17 | 4.41 / 4.31 → 4.48 / 4.28 |

The 1 KiB managed spill budget is asymmetric; SQLite uses its default policy. BLOB/thread cases share C# API orchestration. Cold open includes schema load, one query and close; checkpoint-inclusive SQL and NORMAL/FULL remain separate.

| Merge endpoint | Slowdown × | Managed change % | Allocation before → current, B (pair 1) |
| --- | ---: | ---: | ---: |
| request1 | 1.22 / 1.55 | -5.1 / -0.8 | 309,040 → 291,480 |
| request16 | 1.58 / 1.36 | -0.4 / -3.8 | 309,040 → 291,480 |
| complete16 | 2.29 / 2.29 | 6.8 / 4.9 | 7,878,608 → 8,870,704 |
| complete16_no_geometry_probes | 2.29 / 2.20 | -0.1 / -1.2 | 7,887,968 → 8,880,064 |
| optimize | 2.34 / 2.36 | -1.4 / -2.8 | 6,337,808 → 5,673,608 |
| native_resume | 2.81 / 2.81 | -3.0 / 1.5 | 10,454,112 → 8,648,672 |

## Default-runtime experiment

The [eight default-runtime cases](performance-m15-extensions-completion-default.md) use two warmups and seven samples, with separate reversed pairs. They are not mixed into untiered qualification.

| Scenario | Slowdown × | Managed change % |
| --- | ---: | ---: |
| phrase_cold_limit | 1.82 / 2.01 | -98.9 / -98.9 |
| phrase_warm_history | 2.19 / 2.93 | -98.0 / -98.3 |
| fts5_large_update | 8.67 / 11.04 | -93.2 / -92.8 |
| external_large_insert | 5.99 / 5.17 | -95.3 / -94.9 |
| skewed5_changing | 7.79 / 10.94 | 27.5 / 18.8 |
| blob_read_64k | 1.76 / 1.78 | 4.7 / -6.0 |
| blob_write_64k_NORMAL | 1.75 / 1.68 | 5.2 / -0.7 |
| eight_readers_one_writer_NORMAL | 4.72 / 3.31 | 15.4 / 13.6 |

[Isolated original warmup](performance-m15-extensions-completion-isolated.md) and
[sixteen-warmup history](performance-m15-extensions-completion-history.md) diagnostics retain the same RTREE mutation and fresh connections. They isolate prior process execution; they do not replace the original startup-sensitive case.

## Coverage and measurement limits

The final supplemental matrix has 74 scenarios: 52 extension shapes, 16 coverage
cases and six merge controls. It retains 20,000-row owned, external and legacy
contentless inserts, explicit-range mutation controls, compound cold LIMIT versus
complete scans, bounded reverse/OFFSET queries, different writer/index layouts,
and clustered 3-D/skewed 5-D RTREE. It supplements every original scenario.

Coverage includes cold schema/open/query/close, 4 MiB incremental BLOB reads and
writes, checkpoint-inclusive SQL, trigger/FK cascades, 20,000-row join/sort/window
work, and eight readers holding snapshots during 64 writer commits. NORMAL and
FULL are separate. The thread/API cases use common C# orchestration on both
engines; barriers, scheduling, bind/column conversion and P/Invoke are in scope.
They do not qualify cross-process contention or other platforms. The 1 KiB
managed query budget is deliberately asymmetric: SQLite retains its default
policy. It is a spill stress case, not an equal-memory comparison.

Raw reports retain first-result/complete duration, per-operation p50/p95/p99,
GC collections/pause, allocation, VFS calls/bytes, merge work and geometry.
Original maintenance controls retain p50/p95/max where that frozen harness has
no p99. Supplemental merge controls supply all individual step samples.
Mutation timing includes autocommit; preparation, integrity/geometry and final
checksum queries are outside timing. API allocation is a wider scope including
harness/setup/verification; SQL extension allocation covers timed query loops.

Memory fields have explicit scopes. Untimed forced-GC samples at the first row
and every 2,048 rows give a lower bound on peak retained heap. Cache charges,
metadata, active borrowers, pending/write state, and tracked rented-buffer
capacity are reported separately. The sum of live resource budgets' lifetime
peaks is not simultaneous process peak. Free ArrayPool inventory and exact
process peak remain unmeasured (null where applicable); native allocator
high-water includes native connection state and is not the same scope.
Default-runtime results are a separate exploratory experiment with tiered
compilation enabled by runtime defaults. They do not replace the frozen untiered
qualification. NativeAOT remains unqualified.

## Private-memory lifetime and GC investigation

The C19 original in-memory delete control repeats at 3.17 / 3.19 ms versus
2.17 / 2.13 ms baseline. Its p50 operation is unchanged at 0.014 ms, allocation
falls about 3%, and encoded index bytes/segment/tombstone counts are identical.
The tail changes: maximum operation is about 1.06–1.09 ms versus 0.45–0.46 ms,
with two full GC cycles instead of one. These are observed costs, not a waived flag.

Source inspection found that private `MemoryVfs` maps reserve the configured
maximum (normally 64 MiB), charged through `GC.AddMemoryPressure`, even for the
first 32 KiB WAL-index region. The native allocation was also left for finalization
after pager close. C24 adds explicit private ownership and lease-aware release,
including deserialization and unlinked mappings. Caller-owned filesystems retain
storage across closes. The lifetime tests prove immediate SafeHandle release
without collecting, and preserve live mapping contents until the last lease.

C24's 12 original maintenance controls (`docs/performance/performance-m15-extensions-c24-maintenance-scenarios.md`)
still reproduce the delete latency flag. Isolated original, forced-GC and longer
delete controls (`docs/performance/performance-m15-extensions-c24-delete-scenarios.md`) narrow it:
original +31.7% / +27.9%, forced-GC −2.7% / −3.4%, four-times-longer −3.0% /
−21.9%. Explicit release fixes ownership, but does not remove the oversized
allocation's GC trigger during a newly opened database's setup.

SQLite's `walIndexPageRealloc` already provides the appropriate design:
`WAL_HEAPMEMORY_MODE` allocates only required index blocks. C25 selects PumaDB's
existing pooled 32 KiB `WalIndex.HeapBlock` for privately owned pagers. It avoids
the 64 MiB allocation/GC charge rather than suppressing memory accounting or
forcing collection. Independent/shared connections retain their shared index.
Five tests cover private/serialized ownership, public persistence, unlinked/live
mappings, growth across 4,062 frames, rollback and checkpoint reuse. Allocation
extent/GC pressure is not a measurement of physical resident memory.

C25's storage diagnostic records a private WAL growing from 234,872 to 1,812,832
bytes during the 96-delete control. Its contiguous capacity grows from 262,144
to 2,097,152 bytes, with three large allocations/copies. `memdbEnlarge` in native
SQLite calls realloc, which can extend in place; `Array.Resize` always copies.
SQLite `:memory:` uses its own pager representation; this allocation comparison
retains PumaDB's existing private-WAL design.
C26 changes private WAL files to 64 KiB chunks, preserving holes, truncation and
explicit mapping promotion. The original maintenance pairs (`docs/performance/performance-m15-extensions-c26-maintenance-scenarios.md`)
have no repeatable regression flag. Per-delete allocation falls from about
59,545 to 35,960 bytes; insert/update commits improve about 27%, and reduced-detail
updates about 30–33%. The original delete total remains GC-history sensitive.
The four separate delete diagnostics (`docs/performance/performance-m15-extensions-c26-delete-scenarios.md`)
retain original, forced-GC, longer and storage-observed conditions; none replaces
the original full-family control.

C27 rents and zeroes those chunks, returning each exactly once at release or
promotion. Logical file limits are unchanged; pool capacity and free pool retention
are separate quantities. Tests cover cross-boundary reads/writes, zero-filled
holes, truncate/re-extend, promotion, reuse without stale data, close and live leases.

The C27 four-condition paired diagnostic (`docs/performance/performance-m15-extensions-c27-delete-scenarios.md`)
retains every original count and has no repeatable regression flag.
Original delete commits now take 1.2187 / 1.2463 ms versus 3.6265 / 2.4430 ms baseline
(2.41 / 2.42× native); timed allocation falls to 19,570 B/delete
from about 59,545, with no timed collection in the short current samples.
Forced-GC timing improves 13.0% / 9.7%, and the four-times-longer
control improves 15.7% / 12.7%. These are separate conditions, not pooled results.
The original baseline still alternates full-collection histories, so both raw
before/after times remain visible. The storage probe retains the same logical WAL
length (1,812,832 bytes) with 1,835,008 bytes of active chunks and a 32,768-byte
heap index, versus the former 2,097,152-byte contiguous WAL and 67,108,864-byte
native index mapping. Free pooled capacity and resident memory remain unmeasured.

## Remaining optimization targets

- Ordinary and contentless write shadow dispatch, token/position ownership and
  B-tree mutation still dominate several common write cases. FTS4 compaction,
  external replacement/deletion and no-docsize fallback need bounded segment
  iterators. New FTS4/FTS5 external and legacy contentless inserts with docsize are partial.
  FTS4 selective reads still materialize each selected doclist; broad phrase/prefix
  results need streaming active state in addition to bounded cache retention.
- Broad complete scans still pay per-row managed cursor/result dispatch and
  position/hit ownership. Ranking and fallback expressions can materialize whole
  selected doclists; large prefix expansion needs a bounded external merge.
- Normal pending-index flushes still reserve conservative footer/row space; apply
  the measured streaming-merge packing rules only after native byte/geometry,
  ordinary-write, large-term and durability controls establish the gain.
- Partial merges still overshoot work requests to finish a term. Output bytes,
  VFS work, p95 steps and complete endpoints must accompany any future short-Step
  optimization. Complete16 allocation is a measured residual, not hidden by faster
  optimize or first-Step results.
- RTREE changing-coordinate updates, inserts and deletes still pay general shadow
  SQL and node serialization costs. Packed coordinate/node storage and direct
  prepared operands are candidates for measurement, not established gains. Default
  runtime startup/compilation remains a separate open target. Geometry changes require query-quality and
  integrity controls, not mutation timing alone.
- Cold open/schema, BLOB transfer, checkpoint-inclusive SQL, cascades, spill and
  threaded reader/writer measurements extend coverage; they do not establish
  whole-engine, power-loss or other-platform qualification.

M12 portability/reliability, M13 release qualification and M14 async work remain
separate. Common above-target paths are not classified as uncommon exceptions.
