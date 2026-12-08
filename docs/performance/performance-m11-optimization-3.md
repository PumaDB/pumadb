# M11 optimization 3: streaming postings and resumable merges

This pass implements cold ascending FTS5 posting streams and native-format,
resumable level merges. It also removes full shadow-table scans from bounded
rowid mutations. Work and measurements remain local macOS arm64, Apple M4 Max,
.NET 10.0.12 Release, with tiered compilation disabled. **The overall 1.2× goal
remains open.**

The [complete scenario tables](performance-m11-optimization-3-scenarios.md),
machine-readable summary (`benchmarks/results/m11-opt3-summary.json`), and
evidence manifest (`benchmarks/results/m11-opt3-evidence-manifest.json`) retain
all measurements, allocations, native ratios and regression follow-ups. The
comparison baseline is [optimization 2](performance-m11-optimization-2.md),
commit `eb52f35`. Production execution remains managed; vendored SQLite is unchanged.

## Root causes and source comparison

The reference is pinned SQLite 3.54.0, especially
[`fts5_index.c`](../../vendor/sqlite/source/ext/fts5/fts5_index.c),
[`fts5_main.c`](../../vendor/sqlite/source/ext/fts5/fts5_main.c),
[`delete.c`](../../vendor/sqlite/source/src/delete.c),
[`update.c`](../../vendor/sqlite/source/src/update.c), and
[`wherecode.c`](../../vendor/sqlite/source/src/wherecode.c).

| Cause | SQLite behavior | Retained implementation |
| --- | --- | --- |
| A broad MATCH decoded the complete selected doclist before returning its first row. | `fts5SegIterSeekInit`, `fts5SegIterLoadTerm`, `fts5SegIterLoadRowid`, `fts5SegIterNext`. | A segment cursor owns its current leaf, reuses the term buffer, and decodes rowids incrementally. Position bytes stay in the leaf unless a single document spans pages. |
| Multiple segments need replacement/deletion precedence without building a complete map. | `fts5MultiIterDoCompare` and the multi-iterator tournament. | Order live inputs by term, signed rowid, and newest segment. Advance duplicates together; probe origin-specific tombstones on demand. A single input avoids queue operations. |
| Eliminating materialization could make repeated broad queries slower. | Native iterators retain bounded state; the managed engine already has a useful immutable posting cache. | Completed scans may publish packed arrays into the existing 128-entry/8 MiB estimated-byte LRU. Interrupted, limited, or rowid-shortened streams never publish incomplete entries. Warm complete postings keep their previous path. |
| Rowid filtering decoded positions for rows that could not be returned and traversed beyond an upper bound. | `fts5NextMethod`, `sqlite3Fts5ExprNext` and `fts5MultiIterNextFrom` enforce rowid bounds. | Skip position decoding below a lower bound; stop at an upper bound. Seeking directly by rowid still requires doclist accelerators. |
| Merge commands loaded the full ordinary-content write index before dispatch. | Maintenance operates directly on segment iterators. | Dispatch commands before constructing a write index; retain snapshot validation and the normal shadow SQL/transaction boundaries. |
| `merge(N)` performed full compaction and ignored the page-work budget. | `fts5IndexMergeLevel`, `fts5TrimSegments`, `sqlite3Fts5IndexMerge`, `fts5IndexOptimizeStruct`. | Merge sorted streams into a native output segment, trim consumed input leaves, and persist `nMerge`, origin ranges and page bounds. Resume from this state after reopen, including across engines. |
| Automatic work compacted immediately at a deletion threshold. | `fts5IndexAutomerge`, `fts5IndexCrisismerge`, structure promotion and the 64-unit work counter. | Schedule page/tombstone work in native work quanta; select eligible levels, resume active merges, promote completed output, and finish crisis merges. |
| Flush repeatedly decoded and rewrote structure metadata; the merge queue removed/reinserted the winning segment for every row. | `fts5IndexFlush` retains a writable structure; `fts5MultiIterNext` retains a winner until another input precedes it. | Keep one structure through tombstone/pending flush and scheduling, publish once, and keep the current winner outside the queue of other inputs. |
| Deletion-threshold merging reread postings already owned by a complete write cache. | Native uses segment streams; the managed write-cache representation can already contain the whole live index. | Reuse an existing complete cache only for a complete, whole-index merge whose conservative output bound fits the requested work. Small terms/records satisfy the bound; tight budgets, large records, partial caches and resumed/subset merges use streams. No historical index is loaded to enable this path. |
| Repeated merge trimming scanned and decoded unrelated `%_data` BLOBs. | DELETE/UPDATE use the ordinary WHERE planner's bounded rowid traversal. | Simple literal/parameter rowid ranges use the existing bounded access iterator. Full residual predicates, owned candidate queues, row reloads, triggers, hooks and rollback remain in place. |

The new production units are `Fts5SegmentCursor.cs`, `Fts5PostingStream.cs`, and
`Fts5Merge.cs`. Integration changes remain in the existing reader/cache, FTS
storage/module and mutation-candidate paths. No private direct-storage write path
bypasses core SQL authorization, triggers, transactions or WAL handling.

## Checkpoints retained during implementation

The first streaming checkpoint reduced broad cold `LIMIT 1` from 340.82× to 2.42×
SQLite and broad 60,000-row aggregation from 11.43× to 5.22×. These were initial
single comparisons; the final paired runs below supersede their exact ratios.

The first resumable-merge checkpoint exposed a regression rather than hiding it:
finishing a merge in 16-page steps took 35.35 ms, about 79% more managed time than
the old complete-compaction command. Default inserts also rose 13–20%. The cause
was repeated full-table decoding for shadow rowid range deletes. Bounding those
mutations reduced completion to 10.64 ms and allocation from 136.7 MB to 11.2 MB;
default inserts then fell below the baseline. A one-page step dropped from
3.46 ms/8.63 MB to 1.22 ms/0.36 MB. The `cp2` and `cp3` JSON reports preserve both
the regression and its correction.

Final changes additionally stop upper-bounded streams, skip positions below a
lower bound, and avoid a merge priority queue for one input. Checkpoint timing
does not replace the final frozen-engine comparison.

The first full-matrix attempt (reports named `m11-opt3-final-*`, now superseded)
caught small maintenance and individual FTS5 commit regressions. Checkpoints 5–7
retain the subsequent investigation: one structure publication per flush,
winner reuse, and bounded reuse of an already-complete write cache. Added GC
telemetry and separate diagnostics that collect before timing expose the
allocation-heavy fixture setup's effect on small managed workloads; original
timing conditions remain in the main matrix. Final evidence uses the
`m11-opt3-verified-*` prefix.

## Lookup measurements

Slowdown is **managed median elapsed / native SQLite median elapsed**. Each
comparison runs the baseline and current engine twice, reversing engine order.
Each run contains three warmups and seven alternating managed/native samples.
Both engines read the same native-generated database. Connections reopen per
sample, with a 483-page cache and warm OS cache. Open, prepare, BEGIN and fixture
creation are excluded; bind, step, reset and first-MATCH work are included.
Warm scenarios include their first cold query.

There are 27 lookup scenarios: all nineteen previous controls plus repeated
broad LIMIT, reduced detail, contentless tombstones, eight segments, a large
offset, a lower rowid bound, and descending order. Fixtures have 2,000, 20,000 or
60,000 rows, two indexed columns and a four-character prefix index. Merge settings
are native defaults except `deletemerge=0` for deleted contentless data and
disabled automatic/crisis merging for the explicit eight-batch fixture.

<!-- lookup-table -->
| Scenario | Prior slowdown | Current slowdown | Managed ms | Managed time change |
| --- | ---: | ---: | ---: | ---: |
| rare-small | 3.04–3.05× | 3.17–3.84× | 0.044–0.061 | +44.4% / -2.8% |
| rare-cold | 3.32× | 3.25–3.34× | 0.052–0.053 | -7.8% / -19.3% |
| absent-cold | 2.93–3.24× | 2.89–2.94× | 0.049–0.050 | +4.9% / -9.3% |
| rare-warm | 0.32–0.34× | 0.35–0.37× | 2.017–2.380 | +3.4% / +18.7% |
| rotating-terms | 2.10–2.14× | 2.21–2.22× | 13.972–14.048 | +3.3% / +2.6% |
| common-cold | 10.22–11.03× | 4.36–4.51× | 1.617 | -59.1% / -58.3% |
| common-warm | 3.04–3.19× | 2.96–2.97× | 50.973–51.560 | -2.9% / -7.3% |
| phrase-cold | 5.53–5.69× | 5.52–6.15× | 0.155–0.166 | +3.5% / +8.0% |
| phrase-warm | 0.21× | 0.21× | 2.631–2.638 | +1.9% / -2.5% |
| common-large-cold | 11.47–12.17× | 4.41–4.47× | 4.795–4.819 | -62.5% / -60.3% |
| common-large-warm | 3.08–3.19× | 2.93–3.03× | 149.534–154.714 | -1.6% / -8.5% |
| common-limit | 367.94–395.15× | 2.60–2.61× | 0.060–0.068 | -99.3% / -99.4% |
| boolean-cold | 2.54–2.88× | 2.70–2.80× | 0.067–0.070 | +6.4% / -6.5% |
| prefix-cold | 3.90–4.77× | 3.55–3.69× | 0.078–0.081 | -22.7% / -12.8% |
| prefix-indexed | 10.86–11.37× | 4.41–4.43× | 1.629–1.649 | -60.6% / -60.0% |
| rank-cold | 2.11–2.29× | 2.04–2.07× | 0.086–0.089 | -7.1% / -5.4% |
| detail-none | 2.79–3.01× | 2.93–3.25× | 0.050–0.055 | +3.5% / +24.0% |
| detail-column | 2.89–3.01× | 2.90–3.01× | 0.049–0.051 | +6.4% / +6.5% |
| contentless-deleted | 3.16–3.43× | 3.11–3.19× | 0.057–0.062 | +15.4% / -7.1% |
| common-limit-warm | 1.32× | 0.88–0.91× | 7.790–8.021 | -31.9% / -30.8% |
| common-limit-none | 248.17–260.34× | 2.00–2.16× | 0.064–0.065 | -99.3% / -99.3% |
| common-limit-column | 282.21–341.52× | 2.27–2.81× | 0.052–0.068 | -99.4% / -99.3% |
| common-limit-deleted | 294.05–377.40× | 2.60–2.98× | 0.075–0.078 | -99.2% / -99.2% |
| common-limit-segments | 184.64–196.02× | 1.81–1.84× | 0.076–0.077 | -99.1% / -99.2% |
| common-limit-offset | 14.82–16.19× | 4.26–4.37× | 3.218–3.264 | -72.8% / -69.9% |
| common-limit-rowid | 263.95–285.42× | 38.32–42.16× | 1.222–1.226 | -87.4% / -87.8% |
| common-limit-desc | 312.59–314.04× | 319.35–320.96× | 11.497–11.555 | +7.7% / +8.7% |
<!-- /lookup-table -->

Allocation figures in the complete tables are totals for each recorded operation
count. Retained heap deltas are process-wide GC observations, not peak memory or
precise cache sizes. Streaming does not place a hard limit on a single oversized
document, all active cursors, auxiliary views, ordinary-content write indexes or
FTS4 memory. A streaming cache builder stops accumulating above its estimate;
capacity slack and a single active document can exceed that estimate.

## Merge and default-maintenance measurements

Eleven new cases use identical copies of a native-generated 6,000-row database
with eight insertion transactions, updates/deletions, prefix indexes, 512-byte
FTS leaves, and a 483-page cache. Cases cover 1-/16-page work requests, complete
resumption, optimize, all detail modes, contentless tombstones, native-started
merges, 128 individual inserts under WAL/NORMAL or WAL/FULL, and crisis merges.
Fixture creation/copy, open, prepare, checkpoint and integrity verification are
excluded; command execution and commits are timed. Completion includes the same
segment-count checks in both engines. Final query checksums and integrity checks
must pass for each engine.

**Step latency is not equal work versus the baseline:** the old managed engine
ignored work budgets and compacted the entire index. Completion and optimize
cases compare equivalent final endpoints. Native and managed leaf layouts and
numbers of resume calls can differ. As in SQLite, a work request may overshoot
its page count to finish the current term; it is not a hard time or memory limit.

<!-- merge-table -->
| Scenario | Prior slowdown | Current slowdown | Managed ms | Managed time change |
| --- | ---: | ---: | ---: | ---: |
| step-1 / WAL/NORMAL | 11.87–18.23× | 1.37–1.53× | 0.992–1.019 | -95.3% / -95.0% |
| step-16 / WAL/NORMAL | 27.63–30.15× | 1.53–1.59× | 0.999–1.032 | -95.0% / -94.8% |
| complete-16 / WAL/NORMAL | 5.59–5.77× | 2.63–2.67× | 8.837–8.904 | -56.1% / -56.4% |
| optimize / WAL/NORMAL | 8.89–9.04× | 2.76–2.83× | 6.211–6.228 | -68.8% / -69.3% |
| step-none / WAL/NORMAL | 29.02–31.21× | 1.65–1.91× | 0.739–0.875 | -94.3% / -95.2% |
| step-column / WAL/NORMAL | 12.51–22.59× | 1.43–1.60× | 1.025–1.091 | -94.0% / -94.5% |
| step-tombstones / WAL/NORMAL | 28.54–35.01× | 1.94–1.99× | 1.210–1.320 | -94.4% / -94.0% |
| resume-native / WAL/NORMAL | 28.65–29.09× | 1.12–1.67× | 1.272–1.331 | -93.7% / -94.0% |
| default-inserts-normal / WAL/NORMAL | 11.53–11.94× | 3.78–5.83× | 25.437–30.780 | -50.9% / -60.0% |
| default-inserts-full / WAL/FULL | 6.71–7.07× | 3.63–3.64× | 33.557–35.986 | -47.6% / -53.3% |
| crisis-inserts / WAL/NORMAL | 19.39–21.26× | 5.02–5.69× | 14.006–16.279 | -72.6% / -76.6% |
<!-- /merge-table -->

The complete tables also retain WAL bytes, index bytes, step counts, total
allocations and first/p95/maximum command latency. WAL is observed after truncating
the setup WAL and before verification. These measurements describe the fixture,
not a general write-amplification guarantee.
Index bytes mean the sum of `%_data.block` payload lengths, excluding B-tree
padding and other shadow tables.

## Regression controls and validation

The Release solution builds with zero warnings/errors. **3,304 tests pass, with
zero failures or skips**, including the prior process-crash and interoperability
tests. Thirty-two added cases cover streaming/partial-cache behavior, early
termination before an unneeded corrupt leaf, native resumption, all detail modes,
contentless origins/tombstones, nested and failed-statement rollback, writes during
partial merging, reopen, signed rowids, oversized positions, automatic/crisis
merges, and SQL mutation range semantics. Existing deletion-threshold tests now
compare SQLite's work-counter scheduling instead of requiring immediate compaction.
Grammar/Lemon, function catalog, runtime catalog and FTS Unicode generation checks
pass. Native archives and extracted sources were verified when rebuilding the helper.

The complete matrix contains **380 scenarios/phases**: 27 lookups, eleven merges,
twelve existing maintenance cases, 39 original extension cases and all 291 earlier
controls/phases. All compared harnesses are identical within a pair. Builds and
tests do not overlap timed benchmark processes.

<!-- regression-summary -->
The final evidence contains 116 follow-up measurements and 242 hashed JSON
reports. No main-matrix timing flag is deleted or replaced by a more favorable
run. The three repeatable short maintenance flags deserve a qualified conclusion:
**longer original-condition throughput improved, but short setup/GC-sensitive
latency spikes remain.** This is not a zero-regression guarantee.

| Control | Main-matrix managed time change | Follow-up evidence |
| --- | --- | --- |
| Contentless insert commits, 96 operations | +25.8% / +31.5% | At 384 commits with no forced GC: −6.3% / −6.2%, 4.70–4.77× native. Controlled-GC 96-operation runs: +1.6% / −14.1%. |
| Contentless detail=none updates, 96 operations | +41.6% / +22.0% | At 384 operations: −18.5% / −25.0%, 5.40–5.91× native. Controlled-GC runs: −19.2% / −17.5%. |
| Contentless detail=column updates, 96 operations | +62.2% / +22.9% | At 384 operations: −17.8% / −24.7%, 5.45–5.99× native. Controlled-GC runs: −15.3% / −14.5%. |
| Deletion-threshold compaction | Within the 10% regression threshold | Controlled-GC runs: +1.7% / +3.0%. Complete-cache reuse removed the earlier roughly 20% algorithmic increase. |
| Ordinary FTS5 individual commits | No >10% increase in either final pair | Isolated NORMAL +3.8% / +2.3%; FULL +9.6% / +7.6%. The first attempt's 20–40% increase is resolved. |
| Rare lookup / repeated lookup | Isolated flags, including rare-small +44.4% in one pair | Rare-small repeats +27.0% / +1.0%; rare-warm +6.0% / +0.9%. Cold shadow setup and tens-of-microseconds timing remain visible. |
| M5 aliased expression and full SQL/tail preparation | +10.7% / +15.5% in the original controls | Longer paired runs stay within −3.5% to +2.1%. |
| M3 FULL WAL and RTREE FULL commits | Isolated I/O-sensitive increases | Original flags do not recur in both follow-ups. An isolated conservative-PSOW FULL run still rises 14.3%, and RTREE FULL commits rise 11.8% in one follow-up. |
| Covering-range query and PRAGMA table execution | An isolated >10% increase in each family | Longer paired runs do not repeat the flag. |

The maintenance harness's untimed setup allocates a large managed object graph.
Collection counts and pause deltas differ between samples; background GC work is
not fully described by stop-the-world pause duration alone. Lower allocations,
faster 384-operation runs and the controlled-GC results support a setup/GC-phase
explanation for the short maintenance spikes. They do not erase those observed
latencies. Original-condition follow-ups still contain isolated increases of
29.5–58.7%, retained in the complete tables.

Repeated broad LIMIT has an explicit allocation tradeoff: 1,000 queries allocate
37,046,376 bytes versus 15,064,928 before (2.46×), while elapsed time falls and the
retained heap delta falls from roughly 1.2 MiB to roughly 11 KiB. Each limited
stream restarts instead of retaining all 60,000 postings. By contrast, one cold
LIMIT allocates 75,384 bytes instead of 9,162,960, and a complete 60,000-row cold
scan allocates 4,116,600 instead of 9,163,496. Reusable seek/cursor state is a
future target for reducing the repeated-LIMIT transient allocation without
restoring eager whole-doclist loading.
<!-- /regression-summary -->

Tests with a native oracle left open in the same process disable managed
checkpoint-on-close so that both connections retain the same WAL generation.
Separate process-crash tests remain in the full suite. Local tests do not qualify
power-loss behavior, larger arbitrary corpora, concurrency stress or other platforms.

## Remaining optimization targets

1. Native doclist-index jumps and reverse posting iteration for large lower
   rowid bounds and descending LIMIT. Current lower-bound streaming avoids
   position decoding but still walks rowids; descending queries materialize.
2. Streaming phrase/NEAR/boolean intersection and rank evaluation. Only simple
   ascending exact/indexed-prefix terms use the new stream; other expressions
   retain selected-term materialization and the rare-first phrase optimization.
3. Shadow statement and per-leaf allocation overhead, plus cursor/cache setup
   for cold rare terms and repeated limited queries. Preserve the public SQL,
   ownership, authorizer and snapshot contracts while optimizing internal reuse.
4. Merge output packing, index-key maintenance, and general WITHOUT ROWID
   mutation prefix seeks. The bounded rowid fix removes the largest repeated
   BLOB scan; output writes and `%_idx` deletion still traverse managed SQL.
5. Ordinary-content write-index materialization, FTS4 caches, and RTREE
   mutation/reinsertion work. Keep all existing controls when addressing them.

M12 platform/reliability qualification, M13 performance gates and M14 async API
work remain open. This pass removes two previously documented maintenance/query
adaptations; it does not claim complete native performance parity.

## Reproduction and provenance

Build and archive before measurement. The baseline engine is the verified
optimization-2 assembly `c5339688923c7c280d3c4a261575a5dbc79d373a14b4947e2fa2d302b4dc0f03`;
its sources match `eb52f356669ac2002e33ac6be9a9fe387ec8b83b`. Assembly metadata was
generated before that commit. The evidence manifest records the tested engine,
production source hash, test assembly/results and every report hash.

SQLite source ID remains
`2026-10-09 15:46:58 be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3`.
Native helper additions only time/reference merge operations; production never
loads native SQLite to execute engine work.

```sh
dotnet build -c Release --no-restore -m:1 -p:UseSharedCompilation=false
dotnet test tests/PumaDB.Tests -c Release --no-build --no-restore
# Freeze identical benchmark harnesses with baseline/current PumaDB.dll first.
python3 tools/run-m11-optimization-3.py --prefix local-opt3
python3 tools/report-m11-optimization-3.py --prefix local-opt3
```

Frozen binaries are ignored local artifacts; tracked JSON retains the evidence.
`run-m11-lookup.py --cases ... --expected-count 27` and `run-m11-merge.py --cases ...`
support paired diagnostic subsets. Always choose a new output prefix to preserve
earlier measurements. The final full-suite result is
`tests/PumaDB.Tests/TestResults/m11-opt3-verified2.trx`.

Regression follow-ups use `tools/run-m11-optimization-3-followups.py --only ...`.
The extended follow-up harness also accepts `PUMADB_FTS_MAINTENANCE_SCALE=4` for
longer original-condition samples, or `PUMADB_FTS_DIAGNOSTIC_GC=1` to collect before
timing. Reports explicitly record these settings. Neither option is used in the
main matrix, and no production code forces GC for performance measurements.
