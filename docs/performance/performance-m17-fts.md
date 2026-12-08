# M17.6–M17.8 FTS work

C16 (`4215c6c26deaffe78714520bf7ce7400621239e09f13daa3b1b3218a4273bef7`)
retains direct point probes, configured byte tokenization, cheaper snippets and
NEAR matching, narrower write ownership, validated short postings, structure
reuse and streaming FTS4 compaction. **Eight of thirteen checklist items are
complete.** The <2× numerical gates, unresolved runtime/cold attribution and
finer persisted FTS5 continuation remain open. All **3,912 engine and 13,611
parity tests pass**, with three unchanged explicit engine experiments and 188
unchanged parity exclusions. Rejected candidates and interrupted qualifications
remain in the evidence below.

The immediate anchor is the committed M17.3–M17.5 engine, `m17-mid-c21`
(`9de6f61882d2d278b219e2acb2e522518b7a3e36458f8e309e0927649240a5b8`).
The fixed M17 reference remains `m17-c10-control`. Native comparisons use the
pinned SQLite 3.54.0 build. Acceptance timing runs are serialized on local macOS;
the C1 overlap described below is excluded.

The fixed ledger assigns 34 original misses to reads, 18 to mutation and five
to merges. All 49 original lookup cases, the complete extension and maintenance
families, default-runtime/cold histories and FTS4 completion remain controls.
Cumulative counts for the original 448 require both unrounded paired ratios
strictly below 1, 1.2, 1.6, 2 and 5×; supplemental populations stay separate.

## C16 qualification and remaining gates

The fixed-reference 448 matrix is the primary milestone comparison. Counts are
cumulative, unweighted, and require both unrounded paired ratios below the limit.

| Threshold | Fresh fixed C10 / 448 | C16 / 448 |
| --- | ---: | ---: |
| <1× | 76 | **82** |
| <1.2× | 156 | **173** |
| <1.6× | 233 | **254** |
| <2× | 286 | **329** |
| <5× | 437 | **439** |

Of the 165 initial misses, **47 close and 118 remain**. One initial control,
`common-desc-none`, is now 2.036/2.012×; its identity stays in the ledger.
The independent immediate-anchor matrix separately counts
**78 / 176 / 254 / 332 / 439**. Only **5/34 assigned reads, 1/18 writes and
0/5 merges** pass <2× across both complete histories. Neither supplements nor
follow-ups replace a failing original measurement.

All 22 populations are complete. The [complete overview](performance-m17-fts-c16-overview.md),
[448-case ledger](performance-m17-fts-c16-ledger.md),
[57 assigned targets](performance-m17-fts-c16-fixed-fts-targets.md),
[regression/history review](performance-m17-fts-c16-regressions.md), and
verified evidence (`benchmarks/results/m17-fts-c16-evidence.json`)
keep the anchors, rejected candidates and incomplete C14/C15 runs identifiable.

## C16 measured changes against the immediate anchor

These paired values compare the committed C21 engine with C16 on the original
untiered families. Percentages compare managed elapsed time, not ratios whose
native denominator may also change. The complete 448-case histories and all
original target identities remain separate from supplemental/default cases.

| Original case | Before × SQLite | C16 × SQLite | Managed time change % |
| --- | ---: | ---: | ---: |
| FTS4 rowid point | 5.001 / 4.914 | 3.938 / 3.903 | -22.0 / -21.1 |
| FTS5 rowid point | 4.141 / 4.087 | 3.062 / 3.007 | -26.9 / -27.3 |
| FTS4 snippet | 3.833 / 3.834 | 2.510 / 2.449 | -35.0 / -35.9 |
| FTS5 snippet | 3.232 / 3.267 | 1.714 / 1.614 | -47.3 / -48.1 |
| FTS4 memory inserts | 4.718 / 4.807 | 4.317 / 4.184 | -11.0 / -12.6 |
| FTS5 memory inserts | 8.788 / 8.902 | 7.272 / 7.219 | -19.1 / -19.5 |
| FTS5 changing update | 1.369 / 1.395 | 1.122 / 1.095 | -21.0 / -20.5 |
| FTS5 memory deletes | 6.298 / 6.168 | 5.669 / 5.625 | -10.4 / -7.9 |
| Common cold scan | 4.095 / 3.990 | 3.577 / 3.585 | -12.9 / -11.2 |
| Large cold scan | 4.369 / 4.163 | 3.805 / 3.784 | -11.5 / -10.9 |
| Offset scan | 3.781 / 3.984 | 3.368 / 3.310 | -17.2 / -15.1 |
| Contentless update batch | 7.288 / 7.284 | 6.621 / 6.700 | -7.2 / -6.3 |
| FTS5 complete16 / NORMAL | 2.505 / 2.430 | 2.409 / 2.392 | -2.5 / -3.3 |
| FTS5 optimize / NORMAL | 2.590 / 2.517 | 2.428 / 2.523 | -6.2 / -7.7 |

FTS4 supplemental endpoints include final completion and its optimize guard.

| FTS4 endpoint | Before × SQLite | C16 × SQLite | Managed time change % | Allocation MB before → current |
| --- | ---: | ---: | ---: | ---: |
| fts4_request1 / NORMAL | 1.655 / 1.562 | 1.142 / 1.107 | -34.0 / -25.9 | 2.193 → 0.961 |
| fts4_request16 / NORMAL | 3.678 / 3.557 | 1.158 / 1.135 | -68.6 / -69.0 | 7.951 → 3.415 |
| fts4_complete16 / NORMAL | 12.294 / 11.959 | 3.138 / 2.988 | -75.4 / -76.0 | 33.686 → 13.061 |
| fts4_optimize / NORMAL | 10.916 / 9.877 | 2.941 / 2.856 | -74.8 / -72.1 | 15.078 → 9.528 |

Default-runtime completion remains a separate gate.

| Default case | Before × SQLite | C16 × SQLite | Managed time change % |
| --- | ---: | ---: | ---: |
| phrase_cold_complete | 7.792 / 9.361 | 9.604 / 9.351 | -0.5 / -0.9 |
| near_cold_complete | 6.981 / 8.095 | 4.134 / 4.200 | -44.9 / -46.7 |

The original matrix (`docs/performance/performance-m17-fts-c16-qualification-scenarios.md`),
FTS4 completion controls (`docs/performance/performance-m17-fts-c16-fts4.md`), and
default family (`docs/performance/performance-m17-fts-c16-default-retained.md`) retain all rows.
The full [latency/GC/ownership report](performance-m17-fts-c16-metrics.md)
adds first-row/completion scopes, step and commit tails, cache charges, sampled
active ownership and merge geometry. No cache, warmup, collection, WAL or
checkpoint policy is relaxed.

Large supplemental FTS4 reads remain expensive: the broad phrase is
**12.180/15.439×** untiered and **12.361/13.665×** under the default runtime,
with **23.944 MB** allocated. The broad prefix is **13.440/13.855×** untiered,
with **9.437 MB** allocated. Their managed times are largely unchanged; the
point/snippet and merge improvements do not close these materialization gaps.
These cases remain separate from the original 448.

## C16 regression follow-ups

The initial immediate-anchor 448 flags decimal conversion, rare-cold lookup
and native unfinished-merge resumption in managed time; the fixed matrix flags
VACUUM INTO and nonempty generated transfer. Ratio-only flags are separate.
Default RTREE broad scans retain a material one-pair increase: **2.769/3.007×**
against **2.776/1.155×**. Restoring unchanged RTREE source does not waive this
runtime-history observation. No universal no-regression claim is made.

The final four follow-ups use the same frozen engine and comparison anchors,
retain complete affected families, and leave the primary counts unchanged.

| Follow-up | Cases | Repeated flags and disposition |
| --- | ---: | --- |
| Original FTS and codecs (`docs/performance/performance-m17-fts-c16-regression-followup-scenarios.md`) | 180 | Decimal conversion, rare-cold and native merge resumption do not repeat their time flags. Contentless-deleted lookup is +29/+17%, descending detail=none LIMIT 1 +13/+10%, and column-detail merge +10/+28%. Three codec affinity rows have ratio-only flags. |
| WAL (`docs/performance/performance-m17-fts-c16-wal-followup.md`) | 12 | No repeated flags; all cases remain <2×. The initial affected-row update increase remains recorded. |
| Supplemental query/maintenance/extensions (`docs/performance/performance-m17-fts-c16-retained-followup.md`) | 120 | Earlier FULL/fullfsync backup, FULL blob, skewed RTREE and NEAR LIMIT time flags do not repeat. NORMAL backup and native-written seek/reverse have time flags; their native clocks also increase. |
| Fixed-reference maintenance (`docs/performance/performance-m17-fts-c16-maintenance-followup-scenarios.md`) | 12 | VACUUM INTO is +1.9/+3.1%, nonempty transfer −9.3/−1.7%. No repeated managed-time flags; no-index transfer retains a ratio flag. |

The supplemental native-written seek rises from **0.198/0.214 to
0.510/0.720 ms**, while native rises from **0.167/0.159 to 0.438/0.636 ms**;
slowdown therefore improves to **1.164/1.132×**. Reverse improves to
**1.216/1.140×** despite +19/+102% managed time. Both separate 52-case
identical-image families have no repeated managed-time flag; default NOT LIMIT
retains one ratio flag. These controls narrow the investigation but do not
prove an exclusive CPU cause or erase the original absolute-time failures.

The [regression review](performance-m17-fts-c16-regressions.md) retains all
91 final, follow-up and historical populations, including 119 recorded flags
and 18 paired first-complete-execution increases. Those totals include rejected
candidates and repeated populations; they are not counts out of 448. Its
same-anchor comparison table includes flags appearing in either history.

## Source comparison

The pinned native references are [FTS4 merge/write](../../vendor/sqlite/source/ext/fts3/fts3_write.c),
[FTS4 snippets](../../vendor/sqlite/source/ext/fts3/fts3_snippet.c),
[FTS5 index/iterator](../../vendor/sqlite/source/ext/fts5/fts5_index.c),
[FTS5 phrase/NEAR matching](../../vendor/sqlite/source/ext/fts5/fts5_expr.c),
[FTS5 tokenizer](../../vendor/sqlite/source/ext/fts5/fts5_tokenize.c),
[FTS5 pending hash](../../vendor/sqlite/source/ext/fts5/fts5_hash.c),
[FTS5 storage](../../vendor/sqlite/source/ext/fts5/fts5_storage.c) and
[FTS5 update dispatch](../../vendor/sqlite/source/ext/fts5/fts5_main.c).

- `fts3FilterMethod(FTS3_DOCID_SEARCH)` and FTS5's content lookup avoid building
  a collection for an exact rowid. The previous managed Filter built parameter,
  predicate and result lists, then filters/sorts the single result. C1 replaces
  that with a scalar existence probe for proven integer rowid keys, retaining
  lazy content, other bounds, language filtering and general fallback.
- `fts5UnicodeTokenize` classifies ASCII through its configured table and folds
  bytes in a tight loop. Previous managed default tokenization performed Unicode
  category, folding and Rune encoding work for each ASCII character. The new
  invocation-local ASCII path retains all configured options and tested offsets.
- `fts5_hash.c` appends postings directly. Managed pending storage owns lists
  and sorted maps; the M16 packed prototype still has a conversion/allocation
  penalty at existing consumers. Append-only timing does not justify adoption.
- `fts5IndexFlush` and merge selection retain a structure during publication.
  Managed Flush already does this, but MergeLevel constructs a Reader that
  reloads the same structure. Selected-input streaming and term-boundary
  continuation already exist. Finer persisted continuation requires the full
  input-trimming/output-doclist design; merely stopping mid-term is incorrect.

## Checkpoints

| Candidate | Evidence and disposition |
| --- | --- |
| C1 | Dedicated rowid lookup; nine focused cases pass. The first extension pair improves point reads 19–22%. The final baseline extension process overlaps the next build, so that extension pair is excluded from acceptance. The complete lookup family remains retained, including its rowid-segments flag. |
| C2 | Clean 111 original controls (`docs/performance/performance-m17-fts-c2-scenarios.md`), covering every assigned target: FTS5 snippets 1.747/1.768× (46% faster), inserts 7.847/7.580× (12–15% faster), changing updates 1.196/1.205× (13% faster). Point reads improve 16–20% but remain 3.226–4.176×. All 190 FTS cases pass. Two merge flags remain for follow-up: step16 managed time and column-step native ratio; no read/write repeated flag. |
| C3 | 88 original controls (`docs/performance/performance-m17-fts-c3-scenarios.md`): reusable private FTS cursors, immutable constraint layouts, single-lookup FTS4 metadata borrowing and direct byte tokenizers. All 193 FTS cases pass. Broad FTS5 scans improve about 8%; original rare-cold has a ratio-only flag. The complete 52-case default shared-image cohort (`docs/performance/performance-m17-fts-c3-images-default.md`) retains a 12–14% cold-NEAR time flag, RTREE controls and a one-pair reverse-seek spike; these need final follow-up. |
| C4 | 62 original controls (`docs/performance/performance-m17-fts-c4-scenarios.md`): broader write SQL caching, exact-sized docsize/totals encoding and normalization/row ownership reductions. Individual owned-content writes improve, but nine maintenance cases repeatedly regress, including +146/+110% for individual deletes. These histories acquire a timed Gen0 collection where the anchor has none. Lower allocation alone does not justify admission. |
| C5 | 111 original controls (`docs/performance/performance-m17-fts-c5-scenarios.md`): short in-leaf FTS5 advances, one-position decoding, structure reuse during merge, and FTS4 selected-input streaming. Common cold scans improve 19–21%, the offset scan 29%, and the no-doclist-index seek 57% in the first pair. The write candidate still has nine repeated GC regressions; cold phrase and reduced-detail merge flags remain recorded. All 211 focused FTS cases pass. |
| C6 | Complete 12-case maintenance ablation (`docs/performance/performance-m17-fts-c6-scenarios.md`): restore the old docsize/totals producer while keeping the rest fixed. Eight of nine maintenance flags disappear; detail-none remains +32/+31%. This identifies GC placement sensitivity without substituting forced-GC timing. New WAL publication fault histories pass for FTS4/5 under NORMAL/FULL. |
| C7 | 51 original controls (`docs/performance/performance-m17-fts-c7-scenarios.md`): span-based vocabulary probing reuses canonical term strings; empty cursor hit maps become lazy. Token ownership decreases, but five maintenance cases still regress 25–32%. The token representation candidate is rejected. All 216 focused cases pass. |
| C8 | 12-case combined ownership experiment (`docs/performance/performance-m17-fts-c8-scenarios.md`): restoring the exact-sized encoder alongside canonical token strings does not resolve the regression gate. Individual updates, detail-column and FULL batch updates retain repeated flags. The allocation changes are rejected; frozen source snapshots and raw GC histories are retained. All 224 focused cases, including FTS4 snippet masks, pass. |
| C9 | Narrower candidate: retain owned-content INSERT SQL/row reuse and same-rowid conflict-probe removal; restore the prior docsize/totals, locale normalization and token-key representation. Keep read/cursor/tokenizer, snippet and streaming-merge changes. All 221 applicable focused cases pass. Qualification follows below. |
| C10 | `fts3SegReaderStep` groups equal terms before merging rowids. The same separation removes repeated term comparisons from the managed row heap, and unique-source terms bypass that heap. The four-case comparison against C9 (`docs/performance/performance-m17-fts-c10-merge-order.md`) improves complete16 by 18–20% and optimize by 18–19%, to 3.164/3.176× and 2.993/2.996×. request16 improves 12–16%; request1 retains a +29/+9% time observation at 1.125/1.150×. The extra private heap/list costs 216–2,168 bytes per operation. No repeated >10% flag; the step observation remains visible. |

C2's new ASCII/auxiliary differential tests also found inherited NUL differences:
FTS5 Unicode categories must never make NUL a token character, and
`fts5HighlightAppend` truncates each appended slice at NUL through `%.*s`.
Both are corrected, retaining later slices and all token byte offsets. The
initial failing test receipt remains alongside the corrected passing run.

The C4 write boundary fixture also exposes a pinned-native rename defect:
`sqlite3Fts5StorageRename` renames `_content` only for `FTS5_CONTENT_NORMAL`,
omitting the content table used by `contentless_unindexed=1`. Replacement after
rename returns native `SQLITE_CORRUPT`; changing the mutation rowid does not fix
it. The differential test explicitly renames that shadow table in the native
oracle only, then continues comparison of rollback, negative/reused IDs and
owned unindexed values. PumaDB performs the rename through its ordinary API.
No test is skipped; both original failing receipts remain available.

C2 fixed target ledger (`docs/performance/performance-m17-fts-c2-fts-targets.md`) records all 57
original assigned misses. This is a checkpoint, not final numerical qualification.

## Representation and source review

| Area | SQLite source and managed difference | Change or remaining cost |
| --- | --- | --- |
| Exact rowid and dependent filters | `fts3FilterMethod` / `fts5FilterMethod` keep a cursor and probe content directly. Managed filters built intermediate predicates and sorted row lists. | Direct scalar probe for proven integer rowids; private cursor/constraint reuse under the existing execution owner. Non-integer keys, custom external rowid mappings and general scans keep their ordinary semantics. |
| Tokenization | `fts5UnicodeAscii` and `fts5AsciiTokenize` classify and fold ASCII bytes. Managed default tokenization performed Unicode work and scratch allocation on ordinary ASCII. | Configured classification tables, borrowed lowercase runs, lazily allocated per-invocation folding scratch. Mixed Unicode, custom categories, byte offsets, reentrant callbacks and NUL behavior remain tested. |
| Single-term advancement | `fts5SegIterNext` separates in-leaf movement from page transitions. | Direct short rowid/position headers and single-byte position decoding. Literal rowids, sparse signed IDs, overflow positions, term/page boundaries, reduced detail and reverse traversal retain validated general paths. |
| Cold versus warm reads | Native iterators can skip encoded positions for rowid-only consumers. Managed complete scans also construct the bounded packed cache for later queries. | The cold cache-fill cost remains distinct from warm virtual-row/aggregate overhead. Encoded/lazy position ownership and direct union consumers are future work; no cache budget is increased. |
| Auxiliary snippets | `fts3SnippetDetails` uses 64-bit phrase/highlight masks; `fts3SnippetShift` shifts that mask with the chosen window. Managed FTS4 allocated hash sets and sorted hit sequences for every candidate window. | Masks, private fixed fragment scratch, ordered hits reused across candidates and borrowed text/marker spans. Tests cover 70 query phrases, 70-token phrases, multiple columns, NEAR/NOT and positive/negative fragment lengths. |
| Streaming NEAR | `fts5ExprNearIsMatch` writes accepted positions monotonically; `sqlite3Fts5ParseNearset` removes empty phrases from mixed groups. Managed matching repeatedly dispatched through read-only list interfaces and hashed accepted hits. | Concrete private hit lists, one last-accepted position per phrase, local position/lookahead reuse and one EOF/rowid-alignment pass. Empty groups check EOF before rowid; parser normalization preserves auxiliary phrase numbering. |
| Ingestion and deletion | `fts5_hash.c` owns term keys once and appends encoded postings; managed pending terms still use ordered document maps and position lists. `fts5UpdateMethod` skips a conflict probe for same-rowid UPDATE. | Retain the proven conflict-probe and owned-content row/SQL reductions. Canonical token probing, broad shadow-string caching and exact docsize ownership were measured and rejected for this history. Old-content retokenization, pending undo and small fresh-index reuse were already present. |
| FTS4 explicit merge | `fts3SegReaderNext` / `fts3SegReaderNextDocid` hold encoded leaves and stream newest postings. Managed compaction loaded an entire decoded posting graph and then encoded it again. | One encoded leaf per input, reusable term buffer, newest-wins heap and raw position transfer. Publish leaves sequentially and directory last before removing inputs; retain tombstones for partial merges. Both the optimize command and function use this path and a no-work proof. |
| FTS5 merge | Native merge keeps the structure while selecting inputs, writing pages and publishing its directory. Managed MergeLevel re-read that same structure. | Reuse the validated structure and avoid temporary field arrays during serialization. Existing streaming output, packed leaf/footer layout and doclist indexes remain. General shadow execution and merge selection still contribute to completion cost. |

FTS4 explicit requests still select at most sixteen sibling segments. Optimize
uses one leaf per selected segment, a merge heap, one output leaf/root directory,
and one term's output doclist. A single oversized term is an explicit working
bound, not a strict page-budget guarantee. Automatic FTS4 compaction retains its
existing complete write-cache path. Finer FTS5 continuation remains unimplemented:
stopping inside a term requires persisted literal rowid/position reconstruction,
input trimming, output split/doclist indexes and origin/deletion accounting
together. The current term-boundary overshoot is retained and measured.

This bound matches the pinned SQLite implementation: `fts5IndexMergeLevel`
checks `writer.nLeafWritten > nRem` only when the term changes, and
`fts5TrimSegments` preserves a complete remaining term header. A finer bound
would therefore be a new persistence design, rather than a missing native
optimization. Restarting with another header for the same term in an existing
output segment would violate term ordering. A valid replacement must resume
its rowless continuation leaves and doclist index, trim inputs to a literal
remaining rowid, and publish those changes atomically with the structure and
origin counters. The open task does not claim that implementation exists.

The M16 packed-pending prototype remains rejected. A viable replacement needs a
span-capable producer, direct query and flush consumers, bounded dead-byte
reclamation, and savepoint/flush rollback. Converting its output back into the
current object graph moves the cost and increases complete-operation allocation.
The C7/C8 token-key experiment does not solve those consumer or undo obligations.

The complete C9 FTS checkpoint has **no repeated >10% flags across all 111
original controls**. Its contentless maintenance GC medians match the immediate
anchor in both paired histories, including the timed update-batch collection
and the second pair's deletion-threshold collection. This resolves the large
allocation-candidate regressions by rejecting their source changes; it does not
rewrite the C4–C8 observations. C9 passes all 3,884 engine and 13,611 parity
tests, with 188 unchanged exclusions. C10 changes only explicit FTS4 merge
ordering and receives its own full validation and qualification.

## C10 qualification and cursor attribution

The complete C10 checkpoint is retained in the 22-population overview (`docs/performance/performance-m17-fts-c10-overview.md`),
fixed-reference ledger (`docs/performance/performance-m17-fts-c10-ledger.md`),
57 assigned targets (`docs/performance/performance-m17-fts-c10-fixed-fts-targets.md`),
phase/latency/ownership metrics (`docs/performance/performance-m17-fts-c10-metrics.md`),
regression review (`docs/performance/performance-m17-fts-c10-regressions.md`), and
verified execution evidence (`benchmarks/results/m17-fts-c10-evidence.json`).
Both complete suites pass: 3,884 engine cases and 13,611 parity cases; the three
explicit engine experiments and 188 parity exclusions are unchanged.

Against the fixed reference, the original 448 cumulative counts are
**80 / 175 / 256 / 331 / 441** below **1 / 1.2 / 1.6 / 2 / 5×** respectively.
The independent immediate-anchor history gives **79 / 172 / 253 / 333 / 441**.
Neither history is pooled with supplements. Only **4/34 read, 2/18 write and
0/5 merge** assigned original misses pass the <2× gate across both histories;
these numerical tasks remain open.

The immediate-anchor improvements include point reads (FTS4 3.659/3.746×,
FTS5 2.921/2.977×, 25–28% faster), FTS4/5 snippets (2.381/2.358× and
1.725/1.706×, 39% and 47% faster), FTS5 individual inserts (7.238/7.476×,
17–20% faster), and common/large cold scans (3.19–3.34×, 19–20% faster).
FTS4 supplemental complete16 falls from 11.875/11.679× to **3.029/3.126×**,
74–75% faster, including its final optimize guard. Allocation falls from
33.686 to 13.061 MB per completion. Optimize improves 70–72% to
3.068/2.877×. Original FTS5 completion remains 2.331/2.335× and the default
complete phrase remains 9.769/8.839×. These are distinct endpoints.

C10 has a material shared-control regression: default clustered RTREE range
is 35% slower in the full retained family and 30–37% slower with identical
frozen images. An isolated cursor-routing ablation (`docs/performance/performance-m17-fts-c10-cursor-ablation-default.md`)
changes only FTS `ReuseCursor` back to false. It improves that RTREE range by
16–27% to 1.377/1.364×. The untiered 52-case ablation has no repeated flags,
but the 111 original controls (`docs/performance/performance-m17-fts-c10-cursor-ablation-original-scenarios.md`)
show that disabling FTS reuse loses 10–15% on several FTS scans and 11–25% on
rare-small. Disabling all reuse therefore sacrifices measured FTS gains.

The complete-family generated-code capture (`benchmarks/results/m17-fts-c10-cursor-ablation-jit-codegen.json`)
supports a runtime-history explanation: with FTS reuse enabled, the legacy
virtual callback iterator does not reach Tier1 until after the first clustered
RTREE cases; with reuse disabled, earlier FTS cases warm that same iterator
well before RTREE. Code-generation logging changes execution history and is
not timing acceptance or proof of an exclusive CPU share.

C11 adapts the private RTREE cursor to the existing reusable scalar-argument
path. This naturally shares the built-in iterator without changing warmups,
compilation attributes, spatial traversal or cache budgets. Reset clears
constraints, node owners, auxiliary rows and callback state; the ordinary IN
adapter and callback guards remain. Four additional cases exercise dependent
range/point filters, IN fallback, owned results, callback failure/destruction,
early reset, active-reader locks and rollback invalidation. All 240 focused
FTS/RTREE cases pass. This was an intermediate checkpoint; C14's default
execution failures later reject the RTREE adapter, as recorded below.

C11's 180-case original FTS/codec follow-up (`docs/performance/performance-m17-fts-c11-scenarios.md`)
retains two FTS managed-time flags: descending column LIMIT (+14/+12%) and
FTS5 step1 (+15/+13%). Dense owned numeric encoding does not repeat its C10
flag (+0/−12%); alternating owned encoding is +9/+12% and retains a paired
ratio flag. These observations are preserved rather than merged into the 448.
C11's default shared-image RTREE range returns to **1.434/1.309×**
(+2/−8% time versus the anchor), with no repeated managed-time flags in that
52-case family. Untiered cold NEAR remains +16/+13%.

The cursor ablation also reduces untiered cold NEAR completion by 15% in both
pairs, despite identical result/cache geometry and only a 288-byte allocation
difference. This associates the regression with the routing change; it does
not identify an exclusive CPU mechanism. Source comparison finds a removable
NEAR cost: unlike `fts5ExprNearIsMatch`, managed matching repeatedly accesses
hit lists through `IReadOnlyList` and hashes accepted hits. C12 retains concrete
private lists and one last-accepted position index per phrase, following the
native monotone position-list writers. EOF/rowid selection shares one pass.
Twelve new native differential cases cover repeated/overlapping phrases,
lengths, columns, prefixes, Boolean composition, cold/warm/reverse/bounded
reads, auxiliary highlights/snippets and reset. C12 performance qualification
follows below; C10/C11 timing failures remain retained.

C12's complete 52-case comparison against C11 (`docs/performance/performance-m17-fts-c12-near-order.md`)
reduces cold NEAR completion by **52%**, from about 9.5 to 4.6 ms and
4.36× to 2.09/2.11× SQLite. Warm NEAR improves 12–28%. The direct
anchor comparison (`docs/performance/performance-m17-fts-c12-images.md`) gives 2.265/2.128×
with no repeated managed-time flags; the sole flag concerns the native
OR-LIMIT denominator. The complete default family (`docs/performance/performance-m17-fts-c12-images-default.md`)
has no repeated flags: NEAR completion improves 32–35% to 4.958/5.108×,
warm NEAR improves 30–37%, and RTREE range remains 1.473/1.344×.
All 252 focused correctness cases pass.

C13 continues the native comparison in three narrow places: reuse each NEAR
position/lookahead value within a matching pass; validate then borrow a
unique-source FTS4 doclist when no deletion filtering is required; and let the
FTS5 merge writer recognize the caller's immutable term-array identity instead
of comparing identical bytes on every row. FTS4 still validates every row and
position before transfer. Full optimize falls back to filtered re-encoding for
tombstones; partial merges preserve them. Added native-format checks cover
signed ASC/DESC rows, prefix/overflow positions and deletion history; corrupted
last-posting cases verify that validation precedes publication. These pilots
require fresh complete timing controls before admission. The first C13 focused
receipt has two test-assertion failures: native text records contain owned UTF-8
arrays, so record equality compares their array identities despite identical
text. The corrected assertions use the existing storage-class/value comparison
against both the pre-merge expected rows and native post-merge rows. The failing
receipt is retained; no production exception or exclusion is introduced.

The C13 whole-doclist experiment (`docs/performance/performance-m17-fts-c13-transfer.md`) does
not show a repeatable completion gain: complete16 −0.4/+2.6% and optimize
−3.4/−0.0%, with unchanged allocation. It is rejected. C14 restores the exact
C12 FTS4 streaming source and retains the corruption/native-format tests.
The C13 source/archive and all four request/completion observations remain
available; this experiment is not credited as an implemented optimization.

The C13 FTS5 writer comparison (`docs/performance/performance-m17-fts-c13-merge-writer-scenarios.md`)
also fails admission: complete16 improves only 0–1%, optimize 0–4%, and
step-tombstones records +10/+14% managed time. Default NORMAL insertion is
6–7% faster, but this does not waive the regression. C14 restores the C12
writer comparison as well. The source-level identity shortcut is not credited
as a measured win, and the timing flag is not claimed as an exclusive CPU cause.
C14 retains only local NEAR position reuse from C13: the paired 52-case family
shows **3–5%** less NEAR completion time, **1.955/2.018×** SQLite, with no
repeated managed-time flag. The sole ratio flag is contentless large deletion.

C14 (`d4088413`) passes **3,904 engine and 13,611 parity tests**, but fails
the broader default execution gate. Its 70-case family retains RTREE selective
+59/+56%, broad +110/+124%, and LIMIT +31/+33% managed time. The FTS-family
RTREE improvement therefore does not establish safe general cursor routing.
The qualification stops after the current complete 21-case tiny-budget cohort;
its 70 untiered, 70 default, 15 spill and 21 tiny cases remain recorded, and
none is presented as a complete C14 qualification. The outer coordinator receives
SIGTERM separately; the child finishes the cohort and consumes the stop marker.

C15 rejects the RTREE adapter and restores its exact prior source. FTS private
cursor pooling now applies only to dependent filters; independent FTS reads
retain the established shared virtual iterator, allowing its original runtime
history to remain intact. JSON and PRAGMA routing stay as before. This gives up
some independent-cursor scan gains measured in the C10 ablation while retaining
point lookup, immutable metadata, tokenization, snippet, short-posting and NEAR
improvements. Complete original and default families must establish the final
tradeoff against the committed anchor. No warmup, cache budget or compilation
attribute changes are used to conceal the failed broader routes.

C15 completes seven qualification populations, including the original 448,
with no repeated original FTS flag. Review then finds that the merged NEAR
EOF/rowid loop reads an empty phrase's rowid before checking EOF. Four new
native cases reproduce three exceptions and an inherited result mismatch:
SQLite ignores empty tokenized phrases in a mixed NEAR group. Qualification
stops; the overflow cohort retains three complete process reports but its
interrupted fourth process is not qualified. The complete C15 histories and
the failed test receipt remain recorded.

C16 follows `sqlite3Fts5ParseNearset`: discard empty phrases from a mixed group,
retain one if all are empty, and keep auxiliary phrase numbers contiguous.
The streaming matcher checks EOF before reading the first rowid, retaining one
combined alignment pass. Six added differential cases exercise empty and
punctuation-only phrases, Boolean composition, cold/warm/reverse reads, BM25,
highlight and snippet; two auxiliary cases verify contiguous phrase numbers and
query tokens. All **3,912 engine and 13,611 parity** cases pass fresh final
validation; C16's complete-family comparison with C15 is kept separately from
both qualification anchors.

## Correctness and ownership

The added cases cover point-key affinity, rowid extremes, external-content
fallbacks, language/prefix/detail modes, nested dependent filters, auxiliary-data
destruction, early reset, signed/short/long position transitions, native and
managed writers, replacements, savepoint flush/rename rollback, and native
reopen/integrity after merging. FTS4/5 WAL faults are injected before and after
the first, middle and last output write and each sync boundary, under NORMAL
and FULL; recovery is checked against the original rows and native integrity.
Existing native-unfinished-merge, doclist-index, tiny/multilevel/no-index,
contentless-origin, secure-delete, query-after-write and active borrower cases
run with the same focused and complete suites.

Read metadata remains immutable within one image/revision. Decoded FTS5 cache
limits remain 8 MiB/128 entries; encoded and reverse leaf caches retain their
separate eight-entry/64 KiB limits. Scratch never escapes an invocation/cursor,
and public values continue to own their bytes. The performance record separates
allocation, timed GC, retained heap, diagnostic cache charge and sampled active
ownership; none is presented as a substitute for the others.

The final [nine pending/undo histories](performance-m17-fts-c16-ownership.md)
sample 81 states per engine. Logical pending, undo and frozen-snapshot charges
match the immediate anchor at every state. Nested replacement, flush and
rollback restore all 768 rows and later MATCH results; active borrowing returns
from one table to zero on reset. Maximum sampled pending charge is about
355 KB, undo reaches 5,376 entries and summed snapshot charge reaches 433 KB.
These are logical charges, not heap peaks; snapshot sums can count shared lists
more than once. The separate forced-GC heap probe includes harness ownership.
The 12 original maintenance histories add no timed Gen0 collections compared
with the anchor; one deletion-threshold observation removes a collection.

All eight pager histories (`docs/performance/performance-m17-fts-c16-pager.md`) retain the anchor's
foreground/checkpoint VFS counts, byte totals, WAL sizes and sync policies.
Two separately instrumented merge steps each reduce reads from 36 calls and
83,520 bytes to 35 calls and 83,420 bytes. Writes remain 26 calls/103,032 bytes;
sync/full-sync/directory-sync counts remain 1/0/1. These are requested VFS
operations, not physical device traffic. Their elapsed I/O clocks omit
open/close, mappings and locks and cannot establish an exclusive CPU share.
Neither these probes nor the 65 process-total WORK profiles replace clean
completion timings or prove a finer merge budget.

## Remaining optimization targets

| Target | Native comparison / remaining managed work | Required acceptance controls |
| --- | --- | --- |
| Broad FTS4 phrases and prefixes | Native `fts3.c` filters/intersects encoded doclists. Managed `ReadQueryIndex4` still loads term/row/position maps before expression evaluation; borrowing the clean single-lookup map does not remove cold decoding or multi-term result materialization. The supplemental phrase and prefix still allocate 23.944/9.437 MB. | Native and managed images, signed ASC/DESC rows, language/prefix indexes, overlapping phrases, deletions and pending writes; first row/completion, cache charge, active ownership and timed GC. |
| Cold rowid-only FTS5 scans | Native iterators skip positions when their consumer does not need them. Managed cold complete scans still populate decoded packed positions for later cache reuse. Explore encoded/lazy position ownership without decoding an entire posting list on first demand. | Cold first row and completion, warm histories, rank/phrase/NEAR/NOT, reverse and pending snapshots; unchanged cache budgets and retained ownership. |
| Prefix and multi-term consumers | Existing prefix expansion still constructs intermediate term/document collections. Direct sorted union consumers could avoid row/hit maps where no rank or auxiliary consumer needs them. | Indexed and unindexed prefixes, multiple segments, overlaps, synonyms and tombstones; full 49 lookup and 52 extension controls. |
| Virtual row/output overhead | Even a scalar content probe still enters general shadow execution and virtual-row dispatch. Native retains prepared content cursors and advances rowids directly. | Complete SQL execution, authorization, cancellation, nested/reentrant frames and owned outputs; no fixture-only iterator benchmark. |
| Pending term/posting representation | Managed ingestion retains term strings, ordered row maps, document-key sets and position lists. A compact producer must also serve query, flush and undo directly to remove the graph rather than add a conversion. | Original unforced contentless GC histories, large changing updates, subsequent reads, prefixes, replacements/deletion, dead-byte reclamation and savepoint/flush rollback. The rejected M16 and C4–C8 candidates are controls. |
| FTS4 encoded transfer, rejected C13 pilot | `sqlite3Fts3SegReaderStep` can borrow a complete encoded doclist when a single source needs no deletion filtering. After required validation, the C13 whole-doclist pilot does not improve complete16 or optimize repeatably. The final implementation keeps the measured term grouping and row-heap bypass. | Retain the failed complete-family comparison and four native-format/late-corruption tests. Revisit only with a demonstrated reduction beyond the required validation; do not credit an unmeasured copy saving. |
| FTS5 merge term comparisons | Native multi-iterator state retains ordering facts. The managed merge already retains a winning iterator and copies encoded positions, but still compares term bytes when checking that winner against the next input. Cache a term-order result only until either term or compared input changes. | Full selected-input merge and duplicate/deletion semantics, not a second materialized posting graph; measure request, completion and subsequent query costs together. |
| Segment publication and FTS5 completion | Structure reuse removes duplicate setup but page/segment SQL and owned output still remain. Row-level continuation additionally requires persisted input trimming and valid output doclist indexes, with origin/deletion bookkeeping. | Total completion, step tails, NORMAL/FULL commit tails, geometry, subsequent reads, unfinished native imports, rollback and publication fault injection. Do not infer a completion win from a smaller request. |

The live ownership probe is a separate tool referencing the frozen DLL. It does
not replace the six maintained benchmark executables or alter their warmups,
collection histories or timing regions. It samples pending, undo and frozen
savepoint state before/after nested flush rollback and verifies later MATCH
results. Charges, shared snapshot estimates and forced-GC process heap retain
their different scopes in the raw report.
