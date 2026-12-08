# M21.6–M21.8: FTS reads, pending postings and merges

M21.6–M21.8 retain packed-term consumption in the existing expression cursor,
query-local prefix expansion reuse, ordinal position access and two small merge
writer simplifications. The pending-store replacement, reverse-rowid metadata,
larger defaults and finer merge continuation are rejected or deferred below.
All development and qualification in this report is on macOS arm64; the final
three-platform confirmation remains M21.12 work.

The matched starting engine is the completed M21.4–M21.5 build,
`705d8ee3e8226dd371bb8a04bebad74739298f04c66d83df2bbc858cbea56de8`.
All original comparisons use its six frozen benchmark drivers and pinned
SQLite 3.54.0 binaries. Two reversed process orders retain absolute managed and
native times, allocations and slowdown ratios. Slowdown means managed/native;
prototype graph comparisons below are explicitly a different denominator.
The final production engine is
`b42250b6f5d52bb0b4df9c749603444bdcdf4957bd734018317d8fa95d3fa948`.
Six FTS source files change; the primitive, storage, ordinary executor and
provider implementations are unchanged from the matched starting build.

## Results and population

The unchanged 448 scenarios (`docs/performance/performance-m21-fts-full-scenarios.md`) produced:

| Cumulative threshold, both unrounded observations | Matched baseline | Current |
| --- | ---: | ---: |
| <1× | 70 | 72 |
| <1.2× | 161 | 156 |
| <1.6× | 262 | 259 |
| <2× | 340 | 339 |
| <5× | 441 | 441 |

These are cumulative counts, not exclusive buckets. Seven scenarios remain at
or above 5× in at least one observation. The M21 goals of at least 241 below
1.2× and 361 below 1.6× are **not met**: the gaps are 85 and 102. This pass does
not claim a population-wide improvement. The previous session's 75/162/261/337/441
counts are historical; they are not this pass's simultaneously measured baseline.
The strongest gains are in separately identified complete-consumer companions,
which do not add to or replace the 448 population.

Within the primary population, the 62 FTS reads retain exactly
14/14/18/30/62 passes below 1/1.2/1.6/2/5×, respectively. The 39 FTS write/merge
controls move from 0/6/17/21/36 to 0/6/16/22/36. The remaining large original
costs include FTS5 batch insertion at 7.020/6.953×, changing batch updates at
6.951/6.862× and batch deletion at 5.995/5.928×. The rejected pending experiment
does not resolve those costs.

| Complete-consumer companion, untiered | Before slowdown | Current slowdown | Managed-time change |
| --- | ---: | ---: | ---: |
| Cached exact phrase after full term admission | 4.949 / 4.965× | 1.578 / 1.553× | −67.9 / −68.9% |
| Eight repeated prefix phrases in NEAR | 0.265 / 0.270× | 0.181 / 0.182× | −31.6 / −32.7% |
| Repeated prefix Boolean expression | 0.358 / 0.368× | 0.336 / 0.334× | −6.9 / −6.8% |
| Later simple rank consumer | See raw pairs | 2.983 / 2.984× | −2.8 / −2.4% |
| Later auxiliary consumer | See raw pairs | 1.345 / 1.361× | −3.4 / −2.1% |

The untiered lifecycle report (`docs/performance/performance-m21-fts-lifecycle-v3-untiered-scenarios.md`)
and default-runtime companion (`docs/performance/performance-m21-fts-lifecycle-v3-default-scenarios.md`)
keep preparation separate from execution, first/full consumption, reverse reads,
dense positions and later consumers. The default-runtime short lifecycle is a
transitional JIT history, not steady-state SQL latency: cached phrases improve
54.7/54.2% there but still measure 8.786/9.041×. Steady default-runtime common
engine/provider controls are separate. Dense auxiliary consumption shows
−0.8/+0.8% in the final untiered comparison, so no broad auxiliary speedup is
claimed from the earlier more favorable pilot.

## Source comparison and ownership decisions

SQLite's [`fts5_index.c`](../../vendor/sqlite/source/ext/fts5/fts5_index.c)
seeks segment split keys, advances a winning iterator and borrows position bytes
from its current leaf. [`fts5_expr.c`](../../vendor/sqlite/source/ext/fts5/fts5_expr.c)
aligns rowids before testing positions. PumaDB already follows this design in
[`Fts5SegmentCursor`](../../src/PumaDB/Extensions/Fts5SegmentCursor.cs),
[`FtsQuery.Streaming`](../../src/PumaDB/Extensions/FtsQuery.Streaming.cs) and the
bounded encoded admission path. The remaining cold cost includes shadow SQL,
owned leaf values, term reconstruction, rowid merge comparisons and validation.
Early LIMIT does not complete admission. A full scan charges validation now;
later phrase/rank/auxiliary consumers still pay their own position decoding.

The completed-entry cache has one representation per entry. Previously, a
general expression expanded a packed entry into a query-owned decoded graph.
The retained change lets the existing `TermStream` consume one immutable packed
term, seek its existing rowid array and decode only the current positions into
its existing reusable list. It does not retain a second posting graph. Small
decoded entries and mixed/multiple cached alternatives keep their existing
evaluator. FTS4 retains its existing exact-phrase and prefix-directory paths;
this pass does not introduce a second evaluator or new cursor lifetime.

Each expression has at most one remembered prefix expansion, keyed by the
lookup and token-data mode. Repeated phrases share only immutable term names;
each owns independent advancing cursors. The existing 16-alternative and
64-total-stream limits still count every consumer. Exact terms bypass a
temporary singleton expansion list. Simple packed auxiliary reads use the
already-known row ordinal instead of searching the rowid array again.
The packed-source option adds about 16 B of fields to each `TermStream`;
the retained posting entry and existing position scratch are reused. Stop/reset
release the packed reference. The 8 MiB/128-entry admission policy is unchanged.

Shadow content positioning already reuses prepared statements and private
module binding/reset operations. An exact rowid read checks existence first and
loads content lazily. Sharing that physical cursor across callbacks would add
a lifetime/reentrancy contract; reading all columns at existence time changes
authorization and error timing. Neither is admitted. Existing denied-unused-
column, external-content, independently active consumer and error tests remain
part of qualification.

SQLite's [`sqlite3Fts5HashWrite`](../../vendor/sqlite/source/ext/fts5/fts5_hash.c)
probes token bytes before owning a new key and appends encoded rowid/position
deltas. PumaDB's [`FtsIndex`](../../src/PumaDB/Extensions/FtsIndex.cs) has a term
dictionary, sorted row maps, position lists and a document-to-term map. Its
pending undo coalesces checkpoint-local changes and preserves old immutable
position lists. M19's reduced growth factor for very large postings remains;
the M16 encode-then-expand adapter is not revived.

There is also an important native lifecycle difference:
`sqlite3Fts5IndexBeginWrite` flushes when rowids decrease, when the same rowid
follows an insertion, or when the pending charge exceeds `hashsize`. A random-
rowid model that merely keeps appending is not a native-equivalent transaction.
The prototype below measures its own complete model work and makes no native
speedup claim.

Both native and managed incremental FTS5 merges pause **between terms**.
Native checks `writer.nLeafWritten > nRem` on a term change and uses
`bTermWritten` to publish a term only after a surviving posting. Sub-term
continuation would need a new first literal rowid, position/page continuation,
footer/doclist-index repair, tombstone handling and atomic publication of the
trimmed inputs and output. It is a separate format/state-machine change, not
simply a smaller loop budget. Earlier extra winner-state and checkpoint-batching
rejections remain controls; request latency alone cannot establish a win.

## Rejected pilots

| Pilot | Measurement | Decision |
| --- | --- | --- |
| R1: pack completed entries at 16 rather than 512 rows | Original 88-case extensions/lookup pairs | No convincing attributed complete-work gain; restore 512. |
| R2: retain reverse rowids beside offsets | Same 88 cases; 600 FTS tests | Complete cold reverse improves only 1.8/2.5%, while offset metadata grows from 4 to 12 B/row under the same cap; some limited reverse paths worsen. Restore offsets only. |
| P1: alternate span token lookup with a custom comparer | All 111 extension/lookup/maintenance/merge controls; 601 FTS tests | Saves about 200 B per small insert, but FTS4 inserts worsen 5.2/7.8% and FTS5 inserts 7.6/6.2%. Reject. |
| P2: cheaper custom hash | 51 extension/maintenance controls; 613 FTS tests | Recovers most hash cost, but FTS4 inserts still worsen 1.0/3.4% and FTS5 2.0/3.3%; no consistent complete insertion gain. Reject. |

P1/P2 also move garbage collections into several commit samples: raw maintenance
medians worsen roughly 35–92% in repeated observations despite lower allocation
in some producers. These unfavorable results are preserved, not replaced with
forced-GC timings or an allocation-only success claim. No custom comparer or
span-token overload remains in production.

Receipts: R1 (`benchmarks/results/m21-fts-r1-summary.json`),
R2 (`benchmarks/results/m21-fts-r2-summary.json`),
P1 (`benchmarks/results/m21-fts-p1-summary.json`),
P2 (`benchmarks/results/m21-fts-p2-summary.json`).
Their manifests retain executable/source/native hashes and raw reports.

## Direct pending-store feasibility experiment

The [test-only prototype](../../tests/PumaDB.Tests/M21FtsPendingExperiment.cs)
has direct byte-token producers, dense slots and per-term encoded position
arenas, latest-row replacement/deletion, nested undo, full pending-position
queries and a flush consumer that copies encoded positions directly. It never
materializes a decoded graph on the packed path. Signed/extreme rowids,
interleaved terms, arbitrary token bytes and nested rollback are compared with
the graph model. The flush envelope is experimental: native position encoding
inside that envelope is **not** a persisted SQLite segment or SQL transaction.

Four reversed model pairs (`benchmarks/results/m21-fts-pending-prototype.json`)
give these medians. The denominator here is the graph model, **not SQLite**:

| History | Packed/graph complete time | Graph → packed allocation B | Graph → packed capacity charge B |
| --- | ---: | ---: | ---: |
| Ascending rowids | 0.563× | 5,478,664 → 5,748,504 | 1,365,932 → 662,796 |
| Permuted signed rowids | 0.620× | 5,768,000 → 6,037,840 | 1,365,932 → 662,796 |
| Reused rowids | 0.691× | 4,087,040 → 4,144,976 | 89,420 → 422,796 |
| Multiple interleaved terms | 0.573× | 16,289,536 → 17,177,600 | 5,767,846 → 2,520,102 |
| Large postings | 1.031× | 29,671,592 → 22,781,432 | 3,936,652 → 574,348 |

The complete time includes append, nested update/undo, full query and encoded
flush; compaction is measured separately. Capacity charges exclude document-map
and undo metadata and are not process-memory caps. Reused rowids retain 43,650
dead encoded bytes. Under one pinned savepoint, a 131,074-byte live posting grows
the arena charge past 1/2/4 MiB after only 3/7/15 replacements. Rollback preserves
that capacity; compaction after releasing the checkpoint reduces it to 131,486 B.
Compaction while the checkpoint exists is explicitly rejected because undo owns
old offsets. The experiment stops below 16 MiB; it does **not** demonstrate a
general 16 MiB bound for arbitrary inputs.

Decision: reject shipping integration of this layout. It fails bounded
reclamation under active checkpoints, allocates more in four ordinary histories,
and does not improve the large-posting control. Repairing it requires relocation
or versioned arena ownership plus streaming oversized flushes and native segment
integration. Those are future design work, not completed production features.
The measured append/flush benefit is useful evidence for that future work.

## Attributed work and future targets

The [attribution tables](performance-m21-fts-attribution.md) and
instrumented manifest (`benchmarks/results/m21-fts-work-final-manifest.json`)
covers all **62 original read identities**: 49 independently selected lookup
cases, six FTS4 and seven FTS5 extension reads. It also records maintenance
writes and both merge families. Native fixtures and the frozen workload drivers
are unchanged; only a scratch engine has counters and inclusive phase clocks.
Counters include setup, warmups and cleanup. Phase clocks overlap and include
first-use JIT: they are attribution evidence, not additive CPU percentages or
acceptance timings. In particular the 58–68 ms first shadow-bind totals in
short fresh lookup processes must not be called steady SQL binding time.

| Process history | Work observed | Implication |
| --- | --- | --- |
| Complete common cold term | 199,830 short-leaf advances; 199,990 comparisons; 200,000 validated position bytes | Row iteration, comparison and admission remain the full-scan costs. |
| Complete large cold term | 599,520 advances; 599,990 comparisons; 600,000 validated bytes | A larger completed cache does not remove first-miss work. |
| Cold LIMIT 1 | No completed position admission; 110 shadow binds / 100 scalar calls across the process | Position decoding is already deferred; reduce legitimate shadow setup/leaf ownership rather than eager content work. |
| Reverse LIMIT 1 | 30 doclist-index probes | Native-compatible seek metadata is useful; extra reverse rowid arrays did not earn their cost. |
| Reverse seek without a doclist index | 530 binds / 520 scalar calls | Leaf traversal remains a separate source of cost from indexed reverse seeking. |
| FTS4 / FTS5 extension read groups | 160,000 / 170,000 content reads | Content/auxiliary consumers must be measured after postings; rowid-only improvements do not cover them. |
| Maintenance writes | 1,512,200 tokens; 4,538,150 key copies; 4,536,600 row-map lookups/admissions | Write-view and pending maps amplify token work; coalescing must preserve undo and changing-row semantics. |
| FTS5 merge diagnostics | 1,672,569 encoded rows; 1,989,333 short-leaf advances | Encoding is one cost among input iteration, publication and shadow writes. |

In the write history, inclusive tokenization/addition records 1,993,149,608 B
allocated; row/position maps 1,228,961,672 B; pending-map/undo 320,879,288 B;
freeze-undo 253,361,280 B; encode/publish 200,057,552 B. These overlap and must
not be summed. The final merge history records 122.39 ms in row encoding,
68.79 ms in leaf publication and 372.83 ms in the enclosing merge phase, again
with instrumentation and nested work. The relatively small writer gain is
consistent with substantial remaining work elsewhere.

Useful follow-on targets are coherent bounded pending reclamation and oversized
flushes; packed multi-alternative expression/ranking consumers; cheaper shadow
statement binding and owned leaf acquisition; and position/row iteration that
does not add eager validation or another evaluator. None justifies reviving the
rejected custom comparer, storing two complete graphs, or sharing mutable
physical cursors across callbacks.

## Working-set and memory decisions

Thirty-eight final histories (`benchmarks/results/m21-fts-budgets-final-manifest.json`)
separate 8/16/32 MiB admitted-byte limits, 128/256/512 entry limits and a combined
16 MiB/512-entry policy. Native-written fixtures contain 112 common terms over
8,192 rows or 512 rare terms. Whole admission and two rotations precede later
phrase/rank/snippet calls, eight repeated complex consumers, an active borrower
across eviction, reset, rollback/requery, integrity and disposal. The native
reader has no matching PumaDB term-cache knob; its history is the control.

| Read policy | Second common-term rotation ms, two orders | Eight later complex consumers ms | Forced-GC heap after rotation |
| --- | ---: | ---: | ---: |
| Default 8 MiB / 128 | 69.42 / 68.65 | 21.58 / 21.44 | 20.51 MiB |
| 16 MiB / 128 | 52.52 / 52.90 | 22.52 / 22.61 | 30.28 MiB |
| 32 MiB / 128 | 53.08 / 55.17 | 22.85 / 22.68 | 30.28 MiB |
| 16 MiB / 512 | 52.90 / 53.11 | 24.13 / 23.09 | 30.28 MiB |

The default retains 8,307,000 B of posting-array payload in 78 admitted entries;
the charge also includes key/metadata estimates. An evicted immutable entry can
remain live through an active reader, so admitted charge is not process memory.
The common working set occupies about 11.43 MiB of packed arrays when fully
resident. Larger capacity improves rotation about 23% but adds about 9.8 MiB
of retained heap and worsens these later consumers by roughly 4–12%. The
separate rare-entry ladder can avoid repeated misses at 512 entries, with
additional first-fill and retained-memory cost. The earlier M2 budget pilot
has its own receipt (`benchmarks/results/m21-fts-budgets-v2-manifest.json`);
it motivated the packed-consumer fix and is not pooled into final timings.

Decision: keep 8 MiB/128 entries. Neither a larger default nor a new public
policy knob earns admission from these mixed histories. Statement reset releases
the active borrower while retaining completed cache entries; connection disposal
reports zero admitted array payload, cache charge and native allocator use.
Residual managed process heap includes static/JIT/harness objects and is not
presented as per-table retained memory or a detected leak.

The same probe runs native and managed `hashsize` 1/2/4 MiB histories with
16,384 rows, eight distinct tokens per row, pending reads, nested update/delete,
flush/rollback/commit, later reads, complete optimize and a no-work merge request.
Each is a fresh process. Timed totals include first-use JIT and public SQL;
forced-GC/reflection snapshots occur between phases. These are complete-history
diagnostics, **not** replacements for steady original ingestion ratios.

| Mode | 1 / 2 / 4 MiB total managed ms | 1 / 2 / 4 MiB slowdown vs native | Managed live heap at pending snapshot |
| --- | ---: | ---: | ---: |
| Memory | 556.50 / 589.37 / 625.59 | 12.73 / 13.38 / 13.62× | 16.74 / 29.04 / 31.52 MiB |
| WAL/NORMAL | 561.95 / 590.80 / 632.97 | 10.92 / 11.50 / 11.94× | 12.64 / 26.08 / 29.31 MiB |
| WAL/FULL | 567.67 / 591.26 / 633.83 | 10.79 / 11.34 / 11.87× | 12.64 / 26.08 / 29.31 MiB |

No larger pending default is admitted. Managed sampled heap peaks are about
128–143 MiB and RSS peaks 153–166 MiB; native allocator peaks are 5.13–13.75 MiB,
which are not equivalent to native RSS. The 25 ms sampler can miss peaks;
forced-GC live snapshots and sampled peaks are distinct measurements. The
2 GiB probe stop is a harness guard, not a production memory promise.
The [nine existing ownership histories](performance-m21-fts-ownership-final.md)
also retain identical before/after pending and undo charges, nested flush
rollback results and independent active consumers in memory/NORMAL/FULL.

## Merge decisions and completed work

`MergeOne` already identifies each new term. The writer now reuses that decision
with native-style `termWritten` state, including suppressed/tombstoned first
rows, instead of comparing the term again for every emitted row. For the common
one-byte rowid delta plus one-byte position-size header, it reserves/advances
the existing leaf buffer once. Other varints, `detail=none`, page crossings,
doclist indexes and persisted continuation are unchanged. These changes add
no retained buffer, larger budget, new winner-state structure or publication
protocol. The original writer/page scratch capacity remains in force.

The M1 pilot (`benchmarks/results/m21-fts-m1-summary.json`) improves complete
merge 1.3/1.8% and optimize 4.4/1.9% relative to R3; its crisis-insert outlier is
retained. The M2 pilot (`benchmarks/results/m21-fts-m2-summary.json`) improves
completion another 1.5/3.0%, with other insertion variation. Final primary
completion changes −3.6/+0.5%, optimize −1.9/−2.5%, and crisis inserts
−0.5/−0.8%. A full-family repeat gives completion −0.4/−2.6%. These are small
shared-work reductions, not a claimed 10% end-to-end merge breakthrough.

Completion diagnostics (`benchmarks/results/m21-fts-completion-manifest.json`)
use identical native fixtures, requested budgets, final checksums and native
integrity checks. They retain forced-GC, geometry-probe and no-geometry-probe
histories separately from the original uninstrumented cases.

| Operation | Actual final output leaves / encoded B | Steps | Current slowdown, two pairs | Managed-time change |
| --- | ---: | ---: | ---: | ---: |
| Request 1 | 33 / 16,705 | 1 | 1.447 / 1.220× | −0.4 / −41.3% |
| Request 16 | 33 / 16,705 | 1 | 1.288 / 1.366× | −6.1 / −10.5% |
| Complete in requests of 16 | 335 / 166,837 | 13 | 1.955 / 1.904× | +0.4 / −0.1% |
| Same completion, no intermediate geometry probes | 335 / 166,837 | 13 | 1.957 / 1.875× | +0.1 / −2.7% |
| Optimize | 327 / 166,774 | 1 | 1.986 / 2.009× | −1.3 / −0.7% |
| Resume native-started merge | 335 / 166,837, including initial output | 12 remaining | 2.126 / 2.161× | −1.4 / +0.3% |

All four before/after observations and both engines have the same listed
geometry. Request 1 and request 16 both finish the same large term, so their
request budget is not a strict output limit. Native resume preserves the initial
output high-water. The large request-1 timing swing is not counted as a complete-
work speedup. FTS4's separate complete16 control is 2.158/2.152× with
+2.3/+2.8% managed-time movement; its implementation is unchanged.

For complete16, current p50/p95/p99 step times are
0.487/0.963/1.159 ms and 0.489/0.998/2.411 ms; the no-geometry control gives
0.470/1.018/1.090 and 0.467/0.994/1.112 ms. Request-1 p99 ranges from 1.306 to
3.885 ms. Those tails remain visible. Complete16 allocates about 7.15 MB and
records per-step GC pauses up to 0.214 ms; optimize allocates about 4.37 MB.
The first request makes 33 managed reads requesting 75,228 B and 26 writes
requesting 103,032 B, with one sync, versus native 24/98,304 B reads and
63/127,752 B writes. These are VFS calls/requested bytes, not physical disk I/O.
Every raw step, pause, allocation and I/O vector is retained.

The complete-history budget probe also executes a merge after optimize has
removed all available work. At the default threshold it takes 0.863/0.946/1.021 ms
in memory/NORMAL/FULL, versus 0.019/0.035/0.031 ms natively. These fresh-process
public-SQL observations include first use of this command path; they are not a
steady no-op benchmark or a claimed writer regression. They expose remaining
setup overhead that the two encoding changes do not address.

Finer intra-term continuation is **deferred**. Neither engine's ordinary merge
stops inside this term. Introducing a safe sub-term boundary requires rowid
rewriting, continued positions, repaired footers/doclist indexes, deletion
semantics and atomic trimming/publication. There is no simpler proven extension
in this pass that earns that complexity. The earlier M17 winner-state candidate
regressed descending paths 19–49%, column detail 20%, and no-detail 10–28% for
only 0.4–3% complete-merge gains; it and broad checkpoint batching stay rejected.

## Correctness and contracts

The final Release suites use the same R5 engine as the primary benchmarks;
Debug uses the same source. The explicit model measurement is separate pilot
evidence, not an additional production acceptance benchmark:

| Suite | Passed | Not run |
| --- | ---: | --- |
| Full Release engine | 5,246 | 12 Linux/Windows platform cases; four explicitly opt-in performance experiments |
| Affected Debug FTS | 617 | None |
| Full `SqliteFast` parity | 14,228 | 21 existing exclusions |
| Provider | 1,893 | 24 existing exclusions |
| Explicit pending-store model measurement | 1 | Separate from SQL/native performance acceptance |

The console reports 12 skips for the Release run; its TRX also retains the four
explicit measurement tests as not executed. The new pending experiment was run
separately. No failed, aborted or timed-out test is accepted as a pass. This is
the fast parity corpus plus targeted native/fault coverage, not a rerun of the
entire long M19 Tcl corpus. The provider's immutable M20 freeze is preserved;
the reviewed-change ledger records the six changed engine files.

The 17 new ordinary cases in
[`M21FtsOptimizationTests`](../../tests/PumaDB.Tests/M21FtsOptimizationTests.cs)
and [`M21FtsPendingExperiment`](../../tests/PumaDB.Tests/M21FtsPendingExperiment.cs)
cover cached phrase/Boolean/NEAR consumers in both directions, repeated prefixes,
independent cursors, bounds/OFFSET, signed/extreme ids, byte-key ownership,
replacement and nested flush rollback, native-started merges, suppressed first
postings, tiny pages and all detail modes. The model additionally exercises
replacement/deletion, nested undo, direct flush, arbitrary bytes, oversized
postings and compaction refusal while undo pins offsets.

Existing FTS suites retain native-written forward/reverse/no-index cases,
synonyms/token data, contentless/external content, authorization/error timing,
progress interruption, corruption, large/rowless doclists, secure-delete and
rollback. `M17FtsMergeTests.MergePublicationFaultsPreserveNativeReadableContent`
retains publication-fault/late-error, reopen/native-integrity coverage under both
durability modes; the full engine suite also exercises storage crash recovery.
No persistent format, sync policy, public API or active snapshot contract changes.

All CPU-heavy builds, tests and benchmarks run serially. The sampled free space
remained about 462 GiB (roughly one quarter of the volume), above the 20% reserve.
Validation launch receipts retain measured free-space fractions; this is sampled
evidence, not an exact continuous minimum. Frozen archives retain rejected
candidate sources/binaries and unfavorable timings. The initial probe compile
error and stale native-shim copy were harness issues, corrected before the
labelled successful histories; they are not qualified performance observations.

## Regression review and acceptance limits

The [loss-preserving review](performance-m21-fts-review.md) and
verified qualification receipt (`benchmarks/results/m21-fts-qualification.json`)
retain all **20 original repeated >5% time-or-ratio flags**, every gained/lost
threshold pass and every follow-up flag. No follow-up replaces a primary count.

- All seven flagged lookup cases lose their repeated flag in unchanged-workload
  follow-ups. Reverse no-index seeking first repeats at +7.3/+8.0%; its isolated
  original case then measures +7.6/+1.7% with unchanged allocation. Identical-
  binary lookup controls also show repeated 5–9% variation in short cases. This
  is evidence about measurement history, not a blanket exemption for cold reads.
- The FTS5 FULL update-commit flag does not repeat in the complete extension
  rerun (−2.7/+10.9%). The original merge column/native-resume flags also clear
  on full-family repetition. Later step-1/no-detail ratio flags remain, with
  no repeated >5% managed-time increase; their native denominators move.
- The original backup page-conversion and generated-column transfer flags clear.
  A later same-page-size backup time flag (+12.8/+10.6%) has slightly improved
  native ratios; its isolated repeat measures +8.1/+2.2%, with identical bytes
  allocated and no repeated time/ratio flag. No backup source changed.
- The codec confirmation clears the original mixed-decode, packed-header and
  wide-constant flags. It introduces three different >5% flags, none repeated
  >10%. The identical-binary control independently flags original-width decoding,
  exact-span decoding and decimal exponent conversion. Core/Values sources and
  the frozen primitive driver are byte-identical. Generated listings have matching
  instruction structure except process-address/stack-cookie literals. The strict
  ARM64 size validator is inconclusive for two loop listings; no complete code-size
  or machine-code-equivalence claim is made. All observations remain in the receipt.
- Both runtime policies include **28 common engine controls and 13 synchronous
  provider controls**. Default engine controls have no repeated flag. Untiered
  batched NORMAL insertion initially rises 6.7/5.5%; the six original SQL cases
  clear on repetition. The initial provider flags are ratio flags without a
  repeated >5% managed-time increase. Repeating all 13 default cases clears the
  indexed-update and 50-row NORMAL flags, but flags a different one-row FULL
  commit ratio (+8.9/+15.2%, managed +4.7/+25.2%). That unfavorable observation
  remains, along with the identical-provider control. Ordinary point/indexed
  paths execute no modified FTS implementation. The identical-provider control
  itself flags one-row NORMAL commits at +8.1/+12.1% with exactly the same DLLs.

These checks found **no established causal regression in the protected ordinary
point/indexed read/write paths**. They do not establish that every individual
timing is unchanged, nor do they erase the worse primary population counts.
The raw short/default-runtime and I/O observations remain variable; later work
must continue the same common controls. The accepted changes earn their place
through the large complete cached-phrase/prefix gains and small reductions in
existing merge work, with bounded existing ownership and unchanged persistence.
