# M17 revisit: remaining costs and common-operation controls

Local macOS arm64, .NET 10.0.12 / SDK 10.0.401, pinned SQLite 3.54.0.
The immediate anchor is the preceding M17 finish C3 engine `96d37f21`.
The fixed M17 C10 anchor remains `3dba8898`. Historical fixtures, native
helpers, caches, warmups and durability policies are unchanged. All five
threshold counts are cumulative and require both unrounded paired ratios
strictly below the threshold; they are not application-frequency weights.

## Current result

Retained **C5 `8d71c6ac`** removes the outer FTS constraint walk when a stream
has no predicate left for that walk to check. The independent complete repeat
reduces broad/large cold scans **4.7–5.7%**, offset queries **5.6–9.0%**, and
the cold boolean query **12.3–13.8%**. Five other production pilots were
rejected and restored. Their tests, samples, exact snapshots and
reconstructable source patches (`benchmarks/results/m17-revisit-pilots.json`)
remain available.

| Cumulative threshold / 448 | C5 immediate history | Fresh finish C3 | C5 fixed history | Fresh fixed C10 | C5 complete repeat | Fresh finish C3 in repeat |
|---|---:|---:|---:|---:|---:|---:|
| <1× | 78 | 78 | 79 | 76 | 79 | 83 |
| <1.2× | 177 | 174 | 184 | 157 | 188 | 184 |
| <1.6× | 257 | 258 | 258 | 230 | 255 | 254 |
| <2× | 345 | 344 | 340 | 285 | 341 | 342 |
| <5× | 439 | 439 | 440 | 437 | 440 | 440 |

The primary immediate history gains one <2× pass; the repeat loses one.
**This batch establishes narrow FTS scan gains, not a broad increase in <2×
coverage.** Fixed-C10 improvement includes earlier M17 work and is not credited
entirely to this edit. Common point/indexed SQL and write controls are protected
by complete families below; **all 170 common-control follow-up cases have no
repeated >5% elapsed, native-ratio or preparation increase**. That does not
erase single-pair outliers or flags in other populations.

**4,033 engine / 13,611 parity tests pass**, including 28 new engine cases,
with unchanged exclusions. All open M17 numerical/regression gates remain open.
The full [22-population overview](performance-m17-revisit-c5-overview.md),
original repeat (`docs/performance/performance-m17-revisit-c5-followup-scenarios.md`),
[regression histories](performance-m17-revisit-c5-regressions.md) and
source/test/native evidence (`benchmarks/results/m17-revisit-c5-evidence.json`)
retain the scopes and limitations.

## Source review and rejected merge experiment

SQLite `fts5_index.c:fts5MultiIterAdvanceRowid` retains the competing rowid
and term relationship to avoid repeating tournament comparisons inside a
winning run. Candidate C1 applied a bounded equivalent to the managed
multi-segment iterator, retaining a term page/offset identity and strict
signed rowid boundary. It also replaced the merge writer's repeated byte
comparison with the identity of its privately owned immutable term array.
No pending-state, page-cache or decoded-posting budget changed.

Six new differential cases cover long shared term prefixes, rowless leaves,
signed rowid extremes, newer duplicate rows, tombstones, partial merges and
native/managed integrity after reopening. Together with the existing FTS
tests, all 251 cases passed. Correctness did not establish a performance win.

The complete 231-case C1 comparison (`docs/performance/performance-m17-revisit-c1-gate-scenarios.md`)
rejects C1: descending multi-segment lookup increases managed time
**19.5 / 48.6%**, column-detail lookup **19.8 / 21.1%**, and reduced-detail
merge steps **10.5 / 28.4%**. Complete 16-segment merges improve only
**3.1 / 0.4%**. Added iterator state/branches cost more than they save in
these controls. This is an attribution hypothesis from the changed path,
not an instruction-level CPU attribution. The two production edits were
fully reverted. The archive, exact source snapshot, raw samples and failed
history remain available; the regression tests are retained.

## Synchronous shadow-statement candidate

SQLite's FTS storage/index writers retain prepared statements and use
`SQLITE_STATIC` for buffers valid through stepping and reset. Relevant
sources are `fts5_storage.c:fts5StorageInsertDocsize`,
`fts5_index.c:fts5DataWrite` and the corresponding FTS3/4 shadow writers.
PumaDB already retained its prepared shadow programs, but the general
shadow path called the public locked binding API separately for every
parameter, followed by separate public reset and clear calls. Built-in
module execution already owns the connection's recursive gate.

C2 extends the existing synchronous module binding/reset path to these
shadow calls. Binding range, length, active-statement and callback checks
remain. Borrowed values keep their borrowed flag so callbacks can detach
with `OwnedCopy`; bindings are cleared after synchronous consumption,
including partial binding failure. Statement `Step`, reprepare,
authorization, triggers, tracing, transactions and prepare options are
unchanged. FTS external content is not restricted to ordinary tables.
RTREE's existing explicit prepared-query path is unchanged.

All **316 focused cases** pass. Five new tests cover borrowed text/blob
callback ownership with reentrant reads, clearing partially bound values
after length/range errors, and repeated FTS4/FTS5 insert/lookup after native-
equivalent shadow-trigger failures. C2's engine is `f02dbed5`; its complete
448-case paired comparison is retained here (`docs/performance/performance-m17-revisit-c2-qualification-scenarios.md`).
It counts **81 / 174 / 257 / 345 / 442** below 1 / 1.2 / 1.6 / 2 / 5×,
versus **80 / 174 / 259 / 347 / 440** for the fresh anchor. The desired net
improvement in <2× coverage is absent. Descending rowid lookup increases
**10.0 / 10.2%** in managed time and **11.5 / 13.3%** in ratio. Other flags
include exact-span decoding and column-detail merge ratios. Most FTS write
changes are small, and a few improvements do not outweigh the read risk.
C2 is rejected and both production files are fully restored. Eliminating
recursive lock calls alone did not establish a useful broad win.

## Sparse virtual-column candidate

SQLite's `OP_VColumn` fetches an explicitly demanded virtual column. The
managed general virtual iterator had already computed a demand mask, but
still visited every declared column on every row to test that mask. Its
reusable module iterator already walks the set bits directly.

C3 is an independent candidate: C2's shadow edits are restored to the anchor
before building it. C3 applies the set-bit walk to the general iterator. Rowid-only scans skip
the column loop entirely. Lower columns retain ascending callback order;
bit 63 still conservatively requests all columns from 63 onward, including
wide virtual tables and WITHOUT ROWID identity requirements. The mask is
clipped to the schema width for tables shorter than 64 columns. Callback
guards, rowid reads, output ownership, duplicate suppression and cursor
cleanup remain on their existing paths.

Ten new tests cover both callback and built-in dispatch, widths 3/63/64/70,
reentrant column callbacks, early reset, repeated frames and rowid-only
projection. All **806 focused FTS/virtual/JSON/RTREE cases** pass, including
the new cases. The independent C3 complete comparison (`docs/performance/performance-m17-revisit-c3-qualification-scenarios.md`)
counts **87 / 176 / 258 / 342 / 440**, versus **80 / 179 / 258 / 344 / 439**
for the fresh anchor. FTS4 term/prefix-indexed reads improve 5–7%; broad
FTS5 scans improve about 3–6%. Core point and indexed mutation controls
remain close. This checkpoint does not establish a net <2× coverage gain.

Contentless deletion-threshold maintenance increases **29.1 / 32.5%**.
Per-operation allocation stays **9,343.52 B**. All fourteen anchor samples
have zero timed collections; four of seven candidate samples in each pair
have one Gen0 pause of approximately **0.85–0.98 ms**, accounting for most
of the roughly **0.9–1.0 ms** whole-batch increase. Per-operation p50/p95
remain around **2.0 / 2.1 µs** and exclude the final commit. The collection
history is a measured difference, not permission to remove those samples
or waive the regression. Descending segment/multilevel lookups also retain
5–9% time increases. C3 is rejected and its production file is restored.

## Unrestricted FTS stream filtering

SQLite `fts5FilterMethod` establishes rowid endpoints before
`fts5NextMethod` advances the expression. PumaDB's simple and expression
streams already align their posting rows, but the outer cursor repeated a
constraint-list walk on every row, even with no rowid restriction. A simple
term without column/initial-position conditions always passes that walk.

C4 adds a per-filter proof deciding whether the outer stream filter is
needed. Rowid bounds and simple-term column/initial-position conditions
retain the complete existing validation. Rebinding/reset recomputes the
proof; mutation reseek, cancellation ticks, pending snapshots and cache
admission stay unchanged. Expression streams still enforce their own
term/position predicates. C4 includes the C3 column change in its frozen pilot.

All **812 focused cases** pass. Six new native differential cases exercise
full/column/none detail in both directions, native image revisions,
rebound plain/column/initial/boolean/prefix queries, bounded and unbounded
rowids, empty matches, early reset and repeated cold/warm completion.
The complete 111-case FTS comparison (`docs/performance/performance-m17-revisit-c4-fts-scenarios.md`)
repeats broad cold scan gains of **10–12%**, indexed-prefix **13–14%** and
offset lookup **19%**. It counts 59/111 below 2× versus 58/111 for the anchor.
Deletion-threshold maintenance returns to approximately baseline without
the earlier timed GC spike. However, empty lookup increases **12.7 / 12.0%**,
reduced-detail reverse lookup **11.2 / 26.8%**, and merge step16
**27.5 / 36.7%**. C4 is rejected; these original observations remain visible.

C5 isolates the FTS predicate proof: the general virtual-column change is
fully restored, and packed/streaming paths reuse their existing mutually
exclusive filter flag rather than adding cursor state. It is tested
against the unchanged finish-C3 anchor. The C3/C4 experiments remain useful
controls for future column-iteration work, not accepted production changes.

C5's complete original comparison (`docs/performance/performance-m17-revisit-c5-qualification-scenarios.md`)
counts **78 / 177 / 257 / 345 / 439**, versus **78 / 174 / 258 / 344 / 439**
for its fresh anchor. Broad cold scans improve about 5–7%, offset lookup
about 7%, and cold boolean/rank cases about 8–13%. The earlier empty/reverse
lookup and deletion-threshold repeated flags do not recur. Deletion-threshold
GC moves in opposite directions between the two pairs: **3.244 → 4.096 ms**
in the first, **3.977 → 3.241 ms** in the second, with a roughly 0.85 ms pause
on the slower side. Neither history is removed or replaced by a no-GC subset.
Remaining flags concern growing-WAL FULL time, sparse-parameter native ratio
and column-detail merge native ratio. All **4,032 engine / 13,611 parity**
tests pass; the same three explicit experiments and 188 parity exclusions
are verified by name. C5 remains a checkpoint for final qualification.

## Demand-allocated FTS auxiliary state

SQLite initializes `Fts5Cursor.pAuxdata` to null and allocates entries in
`fts5ApiSetAuxdata`; ordinary queries have no auxiliary cache to release.
The managed cursor instead eagerly allocated an empty dictionary and,
through reset's `Values` access, its value-collection wrapper. Every FTS
rowid lookup and DML cursor paid this cost even without a custom function.

C6 makes that dictionary nullable and creates it only for a non-null
`SetAuxData` value. Empty reads/clears and reset avoid allocating it.
Existing initialized dictionaries retain their lifetime and reuse. Replace,
clear-with-ownership-transfer, destructor calls and reset semantics remain
unchanged. A new public-API test checks empty access, replacement, transferred
ownership, early reset, complete execution and reentrant destructor reads.
C6 includes the isolated C5 predicate proof in its rejected pilot.
Its engine hash is `95edaceb151c06d4cb7a46251e181977bcfb25d555e9ea516ab08218179b3428`.
Both production changes are confined to `FtsModule.cs` and `FtsFunctions.cs`;
general virtual iteration, shadow statement binding, ordinary SQL, B-trees
and WAL policies retain the anchor implementation.

The first complete 111-case FTS history (`docs/performance/performance-m17-revisit-c6-fts-scenarios.md`)
counts **18 / 26 / 33 / 57 / 106**, versus **18 / 24 / 35 / 57 / 106**
for the fresh anchor. FTS4 point reads improve **7.0 / 6.6%** to
**3.625 / 3.627×**; broad cold FTS5 scans improve **4.5 / 5.9%**, large
cold scans **4.2 / 3.9%**, and offset lookup **5.9 / 5.8%**. Ordinary
FTS cursors allocate **104 fewer bytes**, including point reads and writes.
This allocation reduction does not establish a throughput win everywhere:
FTS5 point time is **1.7 / 1.4%** higher, within the review threshold.

The original pilot flags remain: segmented cold `LIMIT 1` time increases
**20.3 / 17.6%**; FTS maintenance FULL individual updates **10.6 / 11.9%**
(ratio **6.6 / 6.8%**); reduced-detail merge ratio **12.0 / 19.3%**, with
managed time moving **+20.4 / −30.7%**. Follow-ups must retain these rows,
not replace them. No net <2× coverage improvement is established by this
111-case history alone.

The exact C6 source passes **4,033 engine / 13,611 parity tests**, including
28 new engine cases from the source review and retained pilot regressions.
The build has zero warnings/errors. The three explicit engine experiments
and 188 parity exclusions remain separate from the passing counts.

The C6 complete 448 history (`docs/performance/performance-m17-revisit-c6-qualification-scenarios.md`)
counts **77 / 175 / 256 / 341 / 440**, versus **77 / 176 / 261 / 343 / 440**
for the fresh anchor. The earlier segmented `LIMIT 1` flag does not repeat,
but column-detail cold `LIMIT 1` increases **14.2 / 29.0%**, descending bounded
lookup **16.9 / 19.4%**, and contentless deletion-threshold maintenance
**27.6 / 29.5%**. All fourteen deletion samples have a timed Gen0 collection
in C6 versus none in the anchor. Pauses of **0.84–1.00 ms** account for most
of the batch increase from **3.267 / 3.235 ms** to **4.169 / 4.189 ms**.
Allocation decreases from **9,343.52 to 9,247.76 B/op**; this is not a reason
to exclude the GC samples. The measurement includes final commit, whereas
per-operation p50/p95 exclude it. The latter stay near **1.9–2.0 / 2.2 µs**.

C6 is rejected. Both production files are restored exactly to the C5 frozen
source, verified by all 244 source-file hashes. Lazy auxiliary allocation is
a future target, not an accepted optimization. Its new ownership test stays
because it verifies the existing public contract too. C5's narrower stream
predicate proof is the candidate selected for full retained/default/common-
operation qualification. No other rejected production edit remains.

## Retained C5 common-operation controls

The retained engine is **`8d71c6acf3ba55c75db8f56fcaec11855be38bae93d5ab8e524f326850a5fff9`**.
Only `FtsModule.cs` differs in production source from the finish-C3 anchor.
The clean final rebuild matches this archived binary exactly. All **4,033
engine / 13,611 parity tests** pass on that binary, with zero build warnings
or errors. The **three explicit engine experiments / 188 parity exclusions**
are unchanged by name. Tests added for rejected experiments remain useful
native differential and ownership coverage, not evidence that their production
changes were retained.

The primary immediate comparison contains these common-operation controls.
Changes are managed elapsed time against the preceding engine, not changes
against SQLite. Native slowdown appears separately.

| Control | Retained slowdown vs SQLite × | Managed elapsed change % |
|---|---:|---:|
| Prepared primary-key execution | 1.059 / 1.094 | −0.9 / +1.5 |
| Prepared primary-key lookup through SQL API | 1.102 / 1.158 | −2.4 / −10.3 |
| Index-prefix seek with record copy | 1.381 / 1.428 | −1.5 / +0.6 |
| Index seek, native-owned output control | 1.120 / 1.167 | +1.2 / +1.7 |
| Long indexed update, same rowid | 1.077 / 1.068 | +0.3 / −0.3 |
| Long indexed update, changed rowid | 1.159 / 1.169 | +1.0 / −0.0 |
| Long indexed update, moving rowids | 1.006 / 1.015 | +0.1 / +0.9 |
| Update with unaffected index | 1.210 / 1.192 | +1.7 / +0.2 |
| Batched insert, WAL/NORMAL | 1.112 / 1.209 | −8.9 / +0.7 |
| Batched insert, WAL/FULL | 1.064 / 1.046 | +0.5 / +1.1 |
| Individual insert commits, WAL/NORMAL | 1.460 / 1.497 | +0.7 / −14.0 |
| Individual insert commits, WAL/FULL | 1.214 / 1.223 | +2.6 / +0.9 |

The separate **74-case reads / 74-case default-runtime reads** have no repeated
>10% time, ratio or preparation flag. The **12 WAL update controls** pass <2×,
with managed time changes spanning **−5.5 to +3.5%**. These populations do not
replace the original growing-WAL FULL flag. Tiny-budget, overflow and all
three encoding cohorts have no repeated major flag. Default execution's
window control and spill's descending-group preparation retain separate flags.

| Directly affected original FTS control | Anchor slowdown × | Retained slowdown × | Managed elapsed change % |
|---|---:|---:|---:|
| Broad cold scan | 3.631 / 3.691 | 3.601 / 3.490 | −4.8 / −3.8 |
| Large cold scan | 3.982 / 3.621 | 3.602 / 3.402 | −6.6 / −5.2 |
| Cold offset query | 3.292 / 3.318 | 3.190 / 3.128 | −6.6 / −6.9 |
| Cold boolean query | 2.464 / 2.408 | 2.354 / 2.229 | −8.3 / −11.1 |
| Broad warm scan control | 2.452 / 2.511 | 2.449 / 2.397 | +1.1 / −0.7 |

These are modest per-row work reductions. They do not close those >2× FTS
targets. Allocation and cache admission are unchanged by the retained edit;
C6's 104-byte reduction is explicitly not part of this result.

The [fixed 448 ledger](performance-m17-revisit-c5-ledger.md) has **59/165**
initial targets below 2×, **106 remaining**, and **two newly failing original
controls**: `common-desc-none` (**2.042 / 1.932×**) and
`common-rowid-multilevel` (**2.147 / 1.877×**). These near-boundary cold
histories remain visible. None of the five M17.12–.13 targets passes both
primary histories: exact-span decoding is **2.031 / 1.865×** in the fixed
history despite **1.697 / 1.690×** in the immediate history. No existing
open numerical task is closed by this batch.

All **22 retained populations**, separate **91 default family / 92 default
foundation** phases, **30 clean / 30 instrumented maintenance** cases,
**eight pager probes**, **seven kernel observations** and **28 API, RTREE and
maintenance work profiles**
are complete. Clean maintenance has no repeated major flag. Default numeric
affinity retains a ratio flag. The pager observations (`docs/performance/performance-m17-revisit-c5-pager.md`)
match every foreground/checkpoint VFS count and byte total, phase allocation,
WAL byte count and sync/identity policy. The kernel observations (`docs/performance/performance-m17-revisit-c5-syscalls.md`)
also retain identical syscall counts. Those measurements exclude added I/O
work in the observed cases; they do not prove the cause of every timing change.
Instrumented timings never replace the clean ratios.

The complete [regression ledger](performance-m17-revisit-c5-regressions.md)
retains the repeated >5% and >10% observations, new crossings and first-use
costs. The follow-up protocol (`benchmarks/results/m17-revisit-c5-followup-plan.json`)
was recorded before execution. It adds one complete original repeat,
common-control families, clean identical-image FTS histories in both runtimes,
coverage and a separate identical-image I/O probe. It does not select a
favorable subset of earlier samples or alter warmup, budgets or durability.

## Follow-up and unresolved findings

The full original repeat has no repeated >5% flag across the **49 FTS lookup
cases**. Its broad cold scan is **3.457 / 3.546×**, large cold scan
**3.568 / 3.550×**, offset query **3.158 / 2.982×**, and cold boolean query
**2.425 / 2.228×**. Those still exceed the original target. The earlier
column-detail/reverse/cold observations remain in their original histories.
Deletion-threshold time changes **−18.6 / −1.7%** with differing collection
placement; it is not credited as a new allocation or deletion optimization.
Merge step16 retains a ratio review and step-none retains **+48.7 / +6.9%**
elapsed changes. Neither is silently waived because only one pair exceeds 10%.

The common repeat contains **70 default execution, 12 WAL, 22 front-end,
22 default front-end and 44 write** cases. All have no repeated >5% flag in
elapsed, ratio or preparation. The original default window observation
**+21.0 / +17.5%** becomes **−2.4 / +21.4%** in that repeat; the single-pair
increase remains. Every WAL/write scenario stays below 2×. The separate
**16-case coverage repeat** also has no repeated >5% flag; the original
checkpoint and BLOB histories remain, rather than being overwritten.

The untiered identical-image FTS history (`docs/performance/performance-m17-revisit-c5-images.md`)
counts **33/52** below 2×, and the default history (`docs/performance/performance-m17-revisit-c5-images-default.md`)
**30/52**. These are different populations from the original 49 lookups.
Default NOT warm-history changes **−3.0 / +6.9%**, versus the earlier
**+30.5 / +30.1%**; default prefix changes **+7.6 / −3.0%**, versus
**+14.7 / +29.1%**. No repeated >10% flag remains in that default shared-image
history. Untiered native-written seek still increases **64.4 / 17.3%** in
elapsed time with ratios **1.169 / 1.205×**; managed-written no-index reverse
increases **121.8 / 11.9%** with ratios **0.937 / 0.963×**. Native-written
reverse retains a **16.5 / 11.8% ratio** increase. Identical input bytes alone
do not resolve these timing causes; this is not a universal FTS regression pass.
The separate [52-case FTS I/O probe](performance-m17-revisit-c5-fts-io-io.md)
verifies identical fixture hashes and **zero cases with changed native or
managed preparation/execution VFS counts**. Reads, requested bytes, writes,
syncs and truncates match the anchor. These are instrumented VFS observations,
not physical I/O or CPU attribution and not replacement acceptance timings.

Growing-WAL FULL/native-default remains an explicit outlier. In the complete
repeat, anchor managed medians are **135.6 / 135.9 ms**, while current medians
are **123.2 / 312.1 ms**; the current native medians are **111.7 / 125.4 ms**.
Ratios are **1.103 / 2.489×**. Current managed samples span roughly
**119–802 ms**, native samples **94–736 ms**, with no timed managed collection.
Allocation and WAL bytes remain unchanged. Native-default writes **12,360,032 B**
without padding; managed writes **24,720,032 B** with its retained conservative
padding policy. The separately labelled conservative-PSOW=0 comparison remains
**1.109 / 1.100×**. The latter does not replace the original different-contract
case. Matching counts and phase probes rule out added observed I/O work, but
do not establish an exclusive cause for the sample tails.

The repeat also retains exact-span decoding **+10.7 / +30.5%** in managed time
and the different-page backup ratio **+18.3 / +41.3%** (managed time
**+6.5 / +6.4%**). Fixed-history alternating-record encoding and window-rank
flags remain separate. Window-rank was already slower than C10 before this
batch; the first immediate history changes only **+1.0 / −1.7%**. Unchanged
source, allocations or a successful later family does not waive any original
flag. The full ledger retains every repeated >5% review, >10% field, crossing
and first-use observation.
It now contains **36 populations, 93 repeated >5% reviews, 33 with a >10%
field, 24 newly failing <2× observations and nine cold observations**. Those
are overlapping histories, not distinct original scenarios. The global
regression gate remains open.

## Remaining optimization priorities

The unchanged cache budgets and public ownership rules make the next material
gains more involved than removing a lock or adding an iterator flag. These
are targets for new measured implementations, not claimed savings:

| Priority / M17 area | Remaining work and native comparison | Required controls |
|---|---|---|
| FTS cold scans and offset reads / M17.6 | `Fts5PostingStream.Next` decodes and accumulates positions for admission to the completed-term cache, even when SQL consumes rowids. Compare native encoded doclists and lazy position access with bounded encoded ownership or a demand-aware completed cache. | Cold completion, early LIMIT, warm scans, rank/phrase consumers, reverse/pending snapshots, identical budgets and retained bytes. Never move decoding outside the reported operation. |
| FTS point and shadow execution / M17.6–.7 | Point lookup still creates a virtual frame, probes shadow content, and may later fetch the demanded content separately. Native FTS retains its content statement. Investigate a private positioned content cursor with correct lazy authorization and callback/error order; C2 shows that borrowing binds alone is insufficient. | Rowid-only and content-demanded reads, external/contentless tables, denied columns, callback reentrancy, active statements, writes and reset/finalize. |
| FTS ingestion and merge / M17.7–.8 | Reduce token/posting/undo ownership through direct producers and consumers, comparing native hash cells and streaming merge writers. C1's extra winning-run state is rejected; do not reapply it without a different mechanism. | Whole ingestion/query/flush and merge-to-completion histories, pending rollback, GC, native-readable geometry, all FTS4 final-merge controls and subsequent reads. |
| Shared preparation and virtual execution / M17.2, .4–.5 | Dependency masks, table-function argument binding, aggregate binding and repeated syntax-tree walks remain candidates against `resolve.c`/`select.c`/`where.c`. Sparse virtual-column dispatch remains rejected after C3/C4 regressions. | Fresh prepare plus first and repeated execution, diagnostics/authorization order, correlated/outer joins, schema invalidation and default runtime. |
| Allocation history / M17.1 and .14 | Lazy FTS auxiliary state removes 104 B/cursor but C6 does not qualify. Establish full setup-to-consumption allocation/collection histories before retrying; short timed deletion batches are sensitive to collection placement. | Original whole-family samples remain; add longer histories without forced collection, warmed production caches, discarded pauses or larger budgets. |
| FULL commit tails / M17.1, .12, .14 | Trace individual sync durations and host/storage effects in the growing-WAL history. No added VFS work or allocation explains the present tails. Native-default and conservative-PSOW=0 have distinct padding contracts. | Keep both original references and every sample, ordinary indexed commits, checkpoints and durability/fault tests; never remove padding or sync merely to improve a ratio. |
| Codec and lock residuals / M17.12–.13 | Packed header traversal still exceeds 2×. Generic owner churn retains a stronger per-range locking contract than native database-owner reuse. These are separate from the production point/WAL controls. | Complete codec families, corruption/guard boundaries, generated code and real consumers; real lock/syscall observations with unchanged ownership guarantees. |

The original M17 numerical and regression obligations stay open. Threshold
crossings close to 2× can move between histories without a corresponding
source improvement; report the full paired rows rather than crediting all
unrelated crossings to the FTS change.
