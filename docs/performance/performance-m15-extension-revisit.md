# M15.9–M15.12 optimization revisit

This pass revisits the open extension and regression tasks on local macOS,
Apple M4 Max, .NET 10.0.12 Release. The goal remains strictly less than 1.2×
SQLite on common workloads. Completed implementation work is separate from
numerical acceptance; the remaining gates stay open.

The starting engine is `ed91d13fd4ba1db38d2c0a60c6e311f83367aa093b66c860ef091a83bf7d5824`,
the tested M15.5–M15.8 revisit result. Its existing working-tree changes are
preserved. The retained C6 engine is
`f4ecadb4dd79bbc55b4272766133a24214e6df44e7176fadd1ade829c6eb77d1`.
Production execution remains managed. SQLite 3.54.0 is the pinned native oracle,
source ID `2026-10-09 15:46:58 be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3`.

## SQLite source findings and implementation

| Area | Source comparison and retained change | Limits and safeguards |
| --- | --- | --- |
| M15.9 ordinary FTS5 flush | `fts5WriteAppendTerm/Rowid/PoslistData` and `fts5FlushOneHash` charge actual footer bytes and fill through a boundary varint. `Fts5Index.Save` now uses incremental footer offsets and those packing rules instead of worst-case row/footer reservations. | Same 16-bit leaf-offset headroom, signed rowids, optional doclist indexes, deletion markers, prefix/detail semantics and persisted merge compatibility. Six new native-readable boundary tests. |
| M15.10 ranking | Native `fts5CountCb` counts documents without retaining their hit lists. `FtsQuery.CountMatches` and packed-cursor counts avoid that extra materialization for simple/indexed-prefix phrases. `fts5Bm25Function` accumulates all phrase frequencies in one pass; cursor-local scratch replaces per-phrase LINQ work. Summed docsize reads avoid a result-row array and a column-size array. Rank-ordered simple queries avoid opening a redundant cold stream. | Arbitrary phrase/synonym/token-data matching retains the general evaluator. Column/initial filters still inspect positions. Different weights on the same row are recomputed. No-docsize retokenization remains. Four new score/weight/reduced-detail differential cases. |
| M15.11 cell ownership | Native `rowidWrite/parentWrite` need work for new or moved cells. Immutable cached RTREE cells now carry their stored owner, replacing a dictionary rebuilt for every loaded node. Copy-on-write lists replace cells when ownership changes. | The 256-node cache cap is unchanged. Cell metadata grows by one `long`; allocation changes are measured, not assumed. Failure, rollback, root movement, external commits and rename invalidation remain. |
| M15.11 underflow | Native `removeNode/reinsertNodeContent` retains the removed node’s height. PumaDB previously flattened internal subtrees and reinserted every descendant row. Removed nodes now reinsert their cells at the original height. | Children remain intact. Small-page two-/five-dimensional tests use independent SQLite databases through deletion, changing updates, rollback, collapse, regrowth and replacement. |
| M15.11 split ordering | Pinned `SortByDimension/splitNodeStartree` sorts once per dimension, by lower then upper bound, with right-first ties. The former managed algorithm separately sorted both ends and repeated sorting for the chosen axis. Reused prefix/suffix bounds now follow the native ordering and selection. | Tree geometry can still differ; node counts, depth, native integrity and post-mutation range queries are retained. This is underflow reinsertion, not the unused native insertion-time `RTREE_REINSERT` option. |
| M15.9/M15.11 shared shadow writes | `src/insert.c`’s `OE_Replace` case leaves the existing table entry for `OP_Insert` to overwrite when delete side effects are unnecessary. PumaDB rejected every REPLACE from `InsertRegisters`, then deleted/reinserted existing shadow rows through the general path. Explicit single-row REPLACE can now use the existing positioned B-tree overwrite. | Eligible rowid tables have no secondary indexes, triggers, outgoing or incoming foreign-key dependencies. Existing exclusions for auto-increment, WITHOUT ROWID, RETURNING, UPSERT and progress callbacks remain. The normal statement engine retains authorization, validation, ownership, update hooks, changes and statement rollback. Seven new differential/ownership/dependency tests. |

Relevant managed sources: [FTS5 writer](../../src/PumaDB/Extensions/Fts5Index.cs),
[ranking](../../src/PumaDB/Extensions/Fts5Storage.cs),
[query matching](../../src/PumaDB/Extensions/FtsQuery.cs),
[cursor](../../src/PumaDB/Extensions/FtsModule.cs),
[RTREE](../../src/PumaDB/Extensions/RtreeModule.cs),
[prepared inserts](../../src/PumaDB/Vm/InsertRegisters.cs),
[DML execution](../../src/PumaDB/Api/Database.Dml.cs).
Native references: [FTS5 index](../../vendor/sqlite/source/ext/fts5/fts5_index.c),
[FTS5 auxiliary functions](../../vendor/sqlite/source/ext/fts5/fts5_aux.c),
[RTREE](../../vendor/sqlite/source/ext/rtree/rtree.c),
[INSERT](../../vendor/sqlite/source/src/insert.c).

## Incremental measurements

All ratios are managed median / native median. Two independent reversed pairs
use identical frozen harnesses, serial execution and preserved raw samples.
The 448 original scenarios use untiered Release execution. Default-runtime and
forced-GC diagnostics remain separately labelled and never replace original rows.

| Candidate | Change and evidence |
| --- | --- |
| C1 | Ordinary FTS5 packing. The 111-case checkpoint (`benchmarks/results/m15-extension-revisit-c1-summary.json`) flags memory changing-update (+22.5/+26.0%), contentless delete commits, reduced-detail lookup and short merge controls. WAL batch updates improve 13–20%, but both apparent gains and the memory loss have different collection schedules. The change was provisional at this point. |
| C2 | Immutable RTREE cell owners. The 12 larger controls (`docs/performance/performance-m15-extension-revisit-c2.md`) show no repeated >10% flags, but no repeatable large skewed-5D mutation gain. The 20,000-document managed FTS writer uses 1,826 leaves instead of 2,011; encoded bytes fall 933,731 → 931,904. A 300-row insert produces 1,840 leaves / 940,789 bytes, matching the native output in that fixture, versus 1,842 / 940,812 before. |
| C3 | Ranking counts/frequencies and docsize sums. The 28 focused controls (`benchmarks/results/m15-extension-revisit-c3-summary.json`) show top-10 rank time down 24.6–27.5%, at 1.73–1.74×. Original RTREE changing updates improve 17.7–18.5% and inserts 19.9–35.2%. Larger skewed writes are still largely unchanged. No repeated >10% flag in this focused run. |
| C4 | Height-preserving underflow. The two small-page controls (`docs/performance/performance-m15-extension-revisit-c4.md`), relative to C3, show 5D delete time down 5.4% and allocation 398,713,408 → 392,661,712 B. 2D time is essentially unchanged and allocation increases about 2%; this does not by itself qualify the mutation gap. |
| C5 | Native split ordering. The eight controls (`docs/performance/performance-m15-extension-revisit-c5.md`), relative to C3, retain geometry changes and mixed costs: 2D underflow time rises about 5%, 5D falls about 2%. Managed final 2D geometry is 100 nodes / depth 2 versus C3’s 117 / depth 3 and native’s 108 / depth 3. 5D has 218 versus 225 before and 209 native. Integrity passes. Full engine suite: 3,589 tests. |
| C6 | Guarded prepared REPLACE removes the shared delete/reinsert work. Original RTREE insert improves about 57%; larger skewed mutation about 71%. The 448-case qualification, 76 supplemental controls, exact default startup repeat and regression investigations below retain both gains and unresolved costs. |

C1’s in-memory changing-update samples collect gen0/gen1 in every current timed
sample and in no baseline timed sample, while the opposite collection pattern
occurs in WAL batch updates. Timed allocation decreases 14,013 → 13,750 B/op.
C3’s separately labelled original and forced-GC focused writer controls do not
repeat the timing flag. This identifies runtime-history sensitivity; it does not
replace the full-family regression check or establish that arbitrary histories
cannot regress.

## Full 448-scenario qualification

The [complete inventory](performance-m15-extension-revisit-completion-scenarios.md)
and machine-readable summary (`benchmarks/results/m15-extension-revisit-completion-summary.json`)
contain two fresh reversed pairs and 112 hashed reports. Cumulative counts require
both unrounded ratios strictly below the threshold; all ownership/subsystem
diagnostics count equally. Follow-ups never substitute individual rows.

| Cumulative threshold | Starting engine, freshly measured | C6 |
| --- | ---: | ---: |
| <1.2× | 159 / 448 | **149 / 448** |
| <1.6× | 216 / 448 | **221 / 448** |
| <2.0× | 275 / 448 | **278 / 448** |

At 1.2×, 284 cases are above in both pairs and 15 cross the threshold. The count
below 1.2× decreases by ten despite the extension gains. Thirteen previously
passing cases no longer pass both pairs, while three move below the threshold.
Several changes are near the boundary or reflect native/IO variability; every
transition remains visible. The previous pass’s 156/214/276 counts came from a
different measurement sweep and are not this paired starting baseline.

| Area | Scenarios | <1.2× | <1.6× | <2× |
| --- | ---: | ---: | ---: | ---: |
| M1 codecs and values | 69 | 56 | 67 | 68 |
| M2 VFS | 10 | 6 | 6 | 7 |
| M3 pager/savepoints | 19 | 9 | 13 | 18 |
| M4 B-tree/index cursors | 8 | 5 | 7 | 8 |
| M5 preparation | 44 | 12 | 30 | 36 |
| M6 execution | 7 | 7 | 7 | 7 |
| M7 DML/maintenance | 22 | 20 | 22 | 22 |
| Public SQL | 6 | 4 | 6 | 6 |
| M8 queries | 38 | 3 | 7 | 12 |
| M9 built-ins | 60 | 3 | 10 | 21 |
| M10 API | 14 | 4 | 5 | 11 |
| Original extensions | 39 | 1 | 11 | 16 |
| Contentless FTS5 | 12 | 0 | 0 | 2 |
| FTS5 lookup histories | 49 | 13 | 13 | 18 |
| FTS5 merges | 11 | 0 | 0 | 6 |
| Parity functions/aggregates | 28 | 6 | 9 | 12 |
| Parity maintenance/transfer | 12 | 0 | 8 | 8 |

Selected original controls show where the retained changes help and where the
remaining gaps are large. All ratios and changes are paired, not averaged.

| Scenario | Before × | C6 × | Managed time change % |
| --- | ---: | ---: | ---: |
| RTREE identical-coordinate update | 1.087 / 1.070 | 0.822 / 0.791 | -23.9 / -26.0 |
| RTREE changing-coordinate update | 5.590 / 5.625 | 3.216 / 3.070 | -42.8 / -44.4 |
| RTREE insert | 6.626 / 6.787 | 2.898 / 2.853 | -57.3 / -57.5 |
| RTREE delete | 4.909 / 5.065 | 2.937 / 2.933 | -40.3 / -40.9 |
| RTREE NORMAL batch update | 5.515 / 5.575 | 3.159 / 3.008 | -42.6 / -45.9 |
| RTREE FULL batch update | 5.139 / 5.267 | 2.906 / 2.957 | -43.1 / -43.9 |
| RTREE NORMAL individual commits | 2.053 / 2.109 | 1.540 / 1.514 | -25.7 / -27.4 |
| RTREE FULL individual commits | 1.527 / 1.461 | 1.146 / 1.232 | -15.7 / -17.0 |
| FTS4 changing update | 1.632 / 1.691 | 1.254 / 1.246 | -22.1 / -26.6 |
| FTS4 NORMAL batch update | 1.663 / 1.711 | 1.214 / 1.213 | -26.5 / -28.9 |
| FTS4 FULL batch update | 1.650 / 1.684 | 1.220 / 1.233 | -27.3 / -26.3 |
| FTS4 insert | 5.094 / 5.241 | 4.751 / 4.768 | -7.6 / -8.2 |
| FTS5 top-10 rank | 2.297 / 2.358 | 1.700 / 1.722 | -27.3 / -27.6 |
| FTS5 changing update | 1.873 / 1.612 | 1.567 / 1.509 | -17.0 / -5.1 |
| FTS5 insert | 9.598 / 9.733 | 8.943 / 8.711 | -7.5 / -9.1 |
| FTS5 delete | 6.850 / 7.034 | 7.036 / 6.915 | 0.8 / -0.7 |
| FTS5 NORMAL batch update | 1.820 / 1.805 | 1.467 / 1.451 | -18.8 / -20.2 |
| FTS5 FULL batch update | 1.917 / 1.819 | 1.444 / 1.440 | -22.8 / -24.3 |

Original FTS5 memory changing-update no longer repeats C1’s regression flag.
The main sweep instead flags four declared-affinity native ratios, one short
UTF-8 preparation timing and contentless delete-threshold time/ratio. The four
affinity flags do not have a repeated >10% managed-time increase. The threshold
delete’s allocation falls 11,360 → 11,254 B/op, but GC moves into more timed
samples: baseline 3/7 collections in each pair versus C6 6/7 and 4/7, with
about 0.84–0.85 ms median pause in C6 versus zero baseline median pause.
This explains most of the timing gap and does not waive the original flag.
Independent family repeats and controlled diagnostics are documented below.

## Larger controls and mutation geometry

The [76 supplemental cases](performance-m15-extension-revisit-supplemental.md) retain
52 extension, 16 coverage, six merge and two new small-page deletion controls.
They remain separate from the 448 original scenarios. These are C6 versus the
fresh starting engine, in two reversed untiered pairs.

| Scenario | Current slowdown × | Managed time change % | Timed allocation before → current, B (pair 1) |
| --- | ---: | ---: | ---: |
| RTREE clustered 3D changing update | 2.058 / 2.165 | -24.1 / -32.9 | 19,475,312 → 10,498,408 |
| RTREE skewed 5D changing update | 2.036 / 1.724 | -71.0 / -70.7 | 181,004,688 → 13,835,520 |
| RTREE 512-byte-page 2D deletion | 2.545 / 2.543 | -72.9 / -73.5 | 291,482,632 → 34,754,216 |
| RTREE 512-byte-page 5D deletion | 4.033 / 3.974 | -62.4 / -63.8 | 398,386,952 → 62,767,416 |
| FTS5 300-row insert in 20k-row index | 3.668 / 4.053 | -0.8 / -8.8 | 3,220,200 → 2,972,840 |
| FTS5 300-row update in 20k-row index | 4.917 / 5.452 | -0.9 / -5.1 | 5,954,000 → 5,722,920 |
| Contentless FTS5 large update | 3.489 / 3.203 | -6.6 / -0.6 | 3,834,008 → 3,577,216 |
| FTS5 complete16, geometry probes between steps | 2.247 / 2.261 | -6.1 / -5.6 | 8,870,408 → 8,507,616 |
| FTS5 complete16, no geometry probes | 2.324 / 2.367 | 2.2 / 1.2 | 8,879,768 → 8,516,976 |
| FTS5 optimize | 2.554 / 2.430 | 0.1 / -1.6 | 5,673,312 → 5,672,528 |

The shared REPLACE path is the largest measured gain: skewed 5D mutation drops
from about 181 MB to 13.8 MB allocated and is about 71% faster. The new 2D/5D
small-page deletion controls improve 62–74%, with about 84–88% less allocation.
Their separately timed 20-query post-deletion batches remain slightly faster:
2D 1.390/1.397 → 1.354/1.355 ms (1.832/1.827×), and 5D
1.480/1.513 → 1.471/1.468 ms (1.526/1.576×). Their checksums and native integrity
pass. These improvements do not meet the <1.2× target.

Complete16 timing depends on whether geometry is probed between steps. The
probed case improves about 6%, while the no-probe case increases 1–2%; both
allocate about 4% less. Requested pages, term-boundary overshoot and completion
endpoints remain visible. A short merge request is not completion qualification.

Four supplemental flags require distinct interpretation: phrase-completion and
NORMAL contention ratios rise while managed time does not rise in both pairs;
prefix LIMIT mixes a gain and a loss; the skewed 5D point query has a repeated
managed-time increase. Full-cohort follow-up results are reported separately
below; no row is removed or replaced in this first 76-case checkpoint.

## Regression follow-ups and runtime contracts

The 56-case original preparation/contentless repeat (`docs/performance/performance-m15-extension-revisit-followup-scenarios.md`)
retains complete family ordering and original operation counts. The flagged
UTF-8 quoted-semicolon/autocommit case changes −0.9/+0.7%, so its initial
+13.4/+22.3% flag does not repeat. The contentless threshold-delete regression
does repeat: **+19.9/+27.8%**, at **4.101/4.383×**, with the same lower allocation
and changed collection schedule. It remains an open regression in that defined
history. Other follow-ups retain their own evidence and do not overwrite this
result.

The three controlled deletion diagnostics (`docs/performance/performance-m15-extension-revisit-delete-diagnostics-scenarios.md`)
support collection-history sensitivity. Each is a fresh process with the selected
case only, so even the original-size diagnostic does not reproduce the full
family's preceding allocation history.

| Diagnostic | Operations | Managed change % | Current slowdown × |
| --- | ---: | ---: | ---: |
| Isolated original size, normal collection policy | 500 | −0.8 / +2.4 | 4.307 / 4.391 |
| Same size, untimed forced GC before timing | 500 | +2.5 / +2.1 | 3.587 / 3.559 |
| Four-times-longer batch | 2,000 | −2.5 / +0.3 | 3.106 / 3.222 |

Allocation falls in all three. The forced-GC comparison shows only about 2%
remaining execution-time increase, while the full-family timing still has the
larger flag. No collection is forced by production code and no diagnostic replaces
the original acceptance case.

The 69-case original primitive repeat (`docs/performance/performance-m15-extension-revisit-primitives-scenarios.md`)
has no repeated >10% flag. The four declared-affinity ratio flags do not repeat;
managed time remains mixed or lower, and native timing varies. These results do
not replace the original matrix's threshold crossings.

The [68-case full-cohort supplemental repeat](performance-m15-extension-revisit-supplemental-followup.md)
does not repeat the first checkpoint's four flags. Phrase completion changes
−2.0/−1.9%, prefix LIMIT +30.1/−21.8%, skewed 5D point +15.1/−6.8%, and NORMAL
contention +0.5/−2.3%. A new short cold-OR timing flag appears at +10.5/+11.6%
(0.362/0.224 → 0.400/0.250 ms), while native timing rises more and slowdown
improves 15.6/5.9%. Allocation changes by eight bytes. This remains visible
alongside the [isolated OR diagnostic](performance-m15-extension-revisit-or-confirmation.md),
which does not repeat the flag (managed −65.0/−8.7%, at 1.216/1.182×). Its first
baseline batch is much slower than the others, so the large percentage is not
claimed as an optimization gain. Improved native ratios alone do not erase an
absolute-time flag, and the isolated history does not replace the full cohort.

A new [68-case default-runtime sweep](performance-m15-extension-revisit-startup.md)
compares C6 with the original pre-M15.9 engine (`7464efb5`), retaining two warmups
and all 52 extension plus 16 coverage cases. Skewed 5D mutation improves
75.9/75.4%, at 2.033/1.653×, and clustered 3D improves 52.9/49.5%, at
3.175/3.102×. However, the earlier startup gate used an **eight-case selected
cohort**, as preserved in its archived manifests. This broader history alone
cannot close that exact gate.

The [exact original eight-case repeat](performance-m15-extension-revisit-startup-original.md)
uses the same selection, ordering and two warmups as C27's archived startup gate.
It has no repeated >10% flag. Skewed 5D mutation falls 78.874/79.141 →
28.588/29.029 ms (**−63.8/−63.3%**, **2.532/2.606×**), resolving the earlier
startup regression under its actual contract. It still misses the numerical
<1.2× target. Reader/writer NORMAL changes −0.1/+4.0%, with mixed native ratios.
The broader cohort's larger RTREE gain is not substituted for this result.

The broader default sweep exposes a separate cold complete-phrase regression
versus that older engine: 18.043/17.907 → 29.290/28.460 ms (+62.3/+58.9%), at
16.576/13.842×. Allocation falls about 76%, from 13.2 MB to 3.15 MB. The streaming
complete-result path and runtime compilation history need separate assessment;
this measurement alone does not attribute the difference to this pass. Default
and untiered results are never mixed. The original eight-case startup repeat and
a fresh-starting-engine default comparison are retained separately.

The [fresh-starting-engine default comparison](performance-m15-extension-revisit-startup-isolation.md)
measures phrase completion at 28.888/31.003 → 29.833/30.812 ms (+3.3/−0.6%).
Thus the large complete-phrase gap is inherited from before this revisit. The
streaming implementation's source hash is identical in the starting and C6
archives and absent in the old pre-M15.9 archive. This narrows the investigation
to the existing streaming/runtime behavior without proving a specific JIT cause.
A dedicated M15.10 task retains it.

This comparison also flags seven short controls: prefix LIMIT, prefix warm
history, native-written seek/reverse, managed-written seek/reverse, and the
managed no-index reverse seek. Most are absolute-time flags while native ratios
improve; prefix LIMIT rises 75.7/87.6% with mixed native changes. Its samples are
bimodal and collect no GC. Managed-written seek allocation rises by about 4.9 KiB,
reverse by 11.0 KiB and no-index reverse by 8.7 KiB with the denser leaf layout.
These allocation costs are retained alongside the 9.2% leaf-count reduction;
fewer leaves do not imply cheaper decoding for every seek. The same cases have
mixed time changes in the two untiered full cohorts. A second full default cohort
is reported separately, preserving the original two warmups and case ordering.

The [second full default-runtime cohort](performance-m15-extension-revisit-default-confirmation.md)
does not repeat any of those seven flags. Prefix LIMIT improves 9.3/35.6%;
managed-written forward and reverse seeks improve 20–32%. Native-written reverse
and no-index reverse remain mixed. A different warm-phrase native-ratio flag
appears (+72.9/+17.2%) while managed time **improves 6.7/14.4%**. Native timing
falls more; the raw result is retained, without inferring a managed slowdown or
claiming universal regression-free operation. Cold phrase completion changes
+1.0/−6.3%, again showing the inherited default-runtime gap rather than a
repeatable increase introduced by C6.

The final regression assessment therefore distinguishes the confirmed original
contentless-delete history cost, the inherited default complete-phrase cost,
measured denser-leaf decoding allocation, and short/native-ratio variation that
fails to repeat consistently. Numerical gates remain open. No common case is
relabelled as an uncommon exception and no benchmark has been removed.

## Correctness and reproducibility

C6 passes **3,596 engine tests and 13,611 imported parity tests**, with **188
unchanged skips**. The build has zero warnings/errors. Test evidence:
engine TRX (`tests/PumaDB.Tests/TestResults/m15-extension-revisit-c6.trx`),
parity TRX (`tests/PumaDB.SqliteParityTests/TestResults/m15-extension-revisit-c6.trx`).
There are 21 new engine cases across pending-flush boundaries, ranking,
RTREE ownership/underflow and prepared REPLACE. No skip list was broadened.

A C5 build initially failed on local-variable name collisions. A full test run
started against the preceding C4 binaries; its result is explicitly retained as
`m15-extension-revisit-c4-full-before-c5-build.trx`, not C5 evidence. After fixing
the names, the rebuilt C5 suite and final C6 suites passed independently.

Original harnesses are frozen in `artifacts/performance/m15-extension-revisit-baseline`
and reused in candidates C1–C6. Supplemental runners copy one rebuilt SQL harness
to both engine versions and hash both copies. The new two-case RTREE underflow
family is separate from the unchanged 52-case extension cohort. It times a
separate 20-query range batch after mutation; that query time and its checksum
are excluded from mutation elapsed/allocation. OS caches are warm. Sampled
retained heap, estimated cache charges, active borrowers and rented buffers are
not interchangeable with exact process peak or free ArrayPool capacity.

## Reproduction and evidence

The evidence index (`benchmarks/results/m15-extension-revisit-evidence.json`)
records all retained candidate/source/native hashes, raw reports and companion
files, complete test results, build logs and the eleven solution engine binaries.
Archives are under `artifacts/performance/`; every comparison uses identical
harness bytes for both engines. Use a new prefix for each replay to preserve prior
reports, and run these jobs serially.

```sh
python3 tools/run-m15-foundations.py --baseline artifacts/performance/m15-extension-revisit-baseline --current artifacts/performance/m15-extension-revisit-c6 --prefix m15-extension-revisit-replay-448
python3 tools/run-m15-query-diagnostics.py --baseline artifacts/performance/m15-extension-revisit-baseline --current artifacts/performance/m15-extension-revisit-c6 --prefix m15-extension-revisit-replay-supplemental --only extensions coverage merge rtree
python3 tools/run-m15-query-diagnostics.py --baseline artifacts/performance/m15-extensions-baseline --current artifacts/performance/m15-extension-revisit-c6 --prefix m15-extension-revisit-replay-startup --only extensions coverage --runtime default
```

Generate the full matrix with `tools/report-m15-foundations.py --prefix <prefix>`
and supplemental/default-runtime tables with
`tools/report-m15-query-diagnostics.py --prefix <prefix>`. Supply descriptive
`--title` and, for the original report, `--overview performance-m15-extension-revisit.md`.
The manifests preserve actual commands, runtime settings, original operation
counts and separately labelled diagnostic changes.

## Remaining work

- FTS4 compaction and historical external/no-docsize replacement still need bounded
  segment representations. General token/posting/shadow-dispatch overhead remains.
- FTS5 complete scans still pay cursor/VM dispatch and cache-position ownership.
  General ranked expressions, token-data and dirty views can materialize logical
  results. Prefix expansion above the existing bounded stream limit needs a
  bounded merge design; no cache cap was increased to fit a benchmark.
- Partial merges still finish a term and may overshoot requested pages. Complete16
  allocations, output geometry, WAL work and p95/p99 steps remain separate from
  short-Step response latency.
- RTREE still serializes nodes and uses general shadow SQL for remaining operations.
  Overflow-sized rows and B-tree/pager mutation remain candidates. Changed tree
  geometry must keep its post-mutation read controls.
- Next experiments should separate RTREE node serialization and remaining shadow
  statement/undo costs from coordinate-array ownership; compare bounded cell
  storage without losing immutable snapshots. For BM25, measure remaining
  per-document docsize/shadow lookup versus hit decoding before changing either
  representation. These are source-derived targets, not attributed timing shares.
- Preserve the original contentless-delete cohort while investigating live setup
  state and pending/merge allocation. Isolated or forced-GC success cannot close
  a regression in that original runtime history, and the engine must not force
  collections to improve a benchmark.
- Numerical acceptance is per scenario, strictly below 1.2× in both unrounded
  pairs with supporting dispersion. Common slow prepares, reads, writes and
  extensions remain open. No common scenario is relabelled as an exception.
- M12 cross-platform/reliability, M13 release and M14 async qualification remain
  outside this local synchronous performance pass.
