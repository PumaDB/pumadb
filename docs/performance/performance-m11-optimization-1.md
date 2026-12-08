# M11 optimization 1: FTS5 maintenance and private memory storage

Historical checkpoint. [Optimization 2](performance-m11-optimization-2.md) records
the current selective FTS5 reader, cache budgets, reverse index seeks and fresh
regression comparisons; the measurements below remain unchanged.

This pass implements native-format contentless-delete tombstone writing and removes
several large costs exposed by sustained writes. **3,246 tests pass, zero failures
or skips; Release builds have zero warnings/errors.** The original 39 extension
scenarios and 291 M1–M10 controls/phases remain, with twelve new maintenance cases.
The overall **1.2× goal remains open**. Development and measurements are local
macOS arm64 / Apple M4 Max / .NET 10.0.12, with untiered Release JIT.

The [complete 342-scenario tables](performance-m11-optimization-1-scenarios.md),
machine-readable summary (`benchmarks/results/m11-opt1-summary.json`), and
hashed evidence (`benchmarks/results/m11-opt1-evidence-manifest.json`) retain both
engine times, checkpoints, allocations and regression checks. The
[M11 completion report](performance-m11.md) remains a historical snapshot.

## Changes and SQLite source comparison

| Cause | Native implementation | Retained change |
| --- | --- | --- |
| Every contentless flush rebuilt all postings and updated every docsize origin. | `fts5_index.c`: `sqlite3Fts5IndexGetOrigin`, `sqlite3Fts5IndexContentlessDelete`, `fts5IndexTombstoneAddToPage/Rebuild`. | Append native V2 segments; write per-segment origin tombstones with unsigned hashing, rowid-zero handling, 32/64-bit keys, linear probing and native growth/rehash rules. Full compaction preserves origin ranges. |
| The first tombstone implementation read/wrote metadata for every deleted row, regressing batches. | Native caches structure/segment data and pending writes. | Buffer `(origin,rowid)` deletions with rollback snapshots; load hash pages once and write each changed page once per flush. Pending-row cancellation needs no forced segment flush. |
| Every sync ran `count(DISTINCT segid)` through shadow SQL. | Native reads `Fts5Structure.nSegment`. | Read the segment count from the structure record. |
| A contentless write after opening/checkpointing loaded all historical postings. | `fts5_storage.c`: contentless deletion needs docsize/origin metadata; insertion writes pending tokens. | Maintain a partial write index; load historical postings only for MATCH/compaction. Reuse its containers and validated metadata across commits. If a fresh pending index already contains all live postings and automatic maintenance is enabled, retain that complete view. |
| Private memory sync copied the entire growing WAL and retained fault-model operation/write history. | `pager.c`: `MEMDB` implies `noSync`. | Use volatile storage for private memory databases and deserialized images. Preserve live files, mappings, locks, transactional undo and WAL publication. Public `MemoryVfs` still provides the complete deterministic durability/fault model. |
| Native unfinished merges were rejected by managed integrity checking, and rewrites discarded `nMerge`. | `fts5TrimSegments`, `fts5IndexIntegrityCheckSegment`, structure encode/decode. | Retain merge counts and overlapping origin ranges; ignore obsolete split keys below `pgnoFirst`, including emptied input segments. Deletions reach both input and output segments while counting the row once. |

`deletemerge` now selects compaction using deleted-entry percentages when automerge
is enabled: zero disables it and negative values use the native 10% default. Counts
include empty documents inserted with indexed rows. This implements the threshold;
it does **not** implement native work quanta or resumable page-budgeted merging.
Secure-delete continues to use full compaction. Full FTS query caches remain eager.

The code is in `Fts5Tombstones.cs`, `Fts5Index.cs`, `Fts5Storage.cs`, `FtsModule.cs`,
`MemoryVfs.cs`, `PagePager.cs` and `DatabaseImage.cs`. All extension execution remains
managed; the native C additions are benchmark reference helpers only.

## Maintenance measurements

Slowdown is **managed median elapsed / pinned SQLite median elapsed**; lower is
better. Ranges are two independent runs, each with three warmups and seven alternating
samples. Setup/open/prepare/verification are excluded; bind/step/reset and COMMIT
are included. Each fixture starts with 2,000 deterministic documents and two prefix
indexes. Most disable merging to isolate append/deletion behavior; the threshold
case retains automatic deletion merging. This is not an all-default workload suite.

<!-- maintenance-table -->
| Scenario / mode | Completed M11 slowdown | Verified slowdown | Managed elapsed change | Allocated B/op, before → after |
| --- | ---: | ---: | ---: | ---: |
| delete-batch / memory | 11.45–11.82× | 2.70–2.73× | -76.8% / -77.1% | 20120 → 8240 |
| update-batch / memory | 14.39–14.92× | 7.93–8.39× | -46.5% / -43.5% | 30728 → 19652 |
| insert-commits / memory | 381.23–381.57× | 2.94–3.12× | -99.2% / -99.2% | 13682372–13682497 → 147277 |
| update-commits / memory | 321.42–324.08× | 6.50–6.80× | -98.0% / -98.0% | 13469864–13469981 → 181604–181606 |
| delete-commits / memory | 689.63–703.08× | 2.92–2.95× | -99.6% / -99.6% | 13314866–13314914 → 64551 |
| delete-threshold / memory | 6.01–6.88× | 6.01–6.30× | +2.9% / -8.4% | 20120 → 15581 |
| detail-none / memory | 240.80–267.37× | 6.38–6.61× | -97.5% / -97.4% | 8258947–8259050 → 182017–182018 |
| detail-column / memory | 321.27–330.04× | 4.12–4.15× | -98.7% / -98.7% | 13469920–13470055 → 181604 |
| wal-update-batch / WAL/NORMAL | 27.16–27.48× | 5.31–5.38× | -80.1% / -80.7% | 81196 → 18652 |
| wal-update-commits / WAL/NORMAL | 96.91–97.28× | 1.83–1.89× | -98.1% / -98.2% | 5893023 → 70509 |
| wal-update-batch / WAL/FULL | 24.79–25.16× | 5.07–5.16× | -80.0% / -79.7% | 81196 → 18652 |
| wal-update-commits / WAL/FULL | 42.20–49.38× | 1.67–1.73× | -96.3% / -96.3% | 5892955 → 70509 |
<!-- /maintenance-table -->

WAL setup is checkpointed and truncated before timing. The first write afterward is
included, so the previous eager posting load is visible in both elapsed and maximum
statement latency. Batch latency excludes the final commit, while batch elapsed time
includes it. No forced GC separates setup and timing; collection pauses remain visible
in maximum latency and sample dispersion. Native allocation is not measured.

<!-- storage-table -->
| WAL case | Native WAL bytes | Managed WAL bytes, before → after | Managed p95 / maximum statement ms |
| --- | ---: | ---: | ---: |
| wal-update-batch / WAL/NORMAL | 65952 | 144232 → 49472 | 0.011 / 0.104–0.105 |
| wal-update-commits / WAL/NORMAL | 547992 | 4326032 → 531512 | 0.082–0.083 / 0.242–0.254 |
| wal-update-batch / WAL/FULL | 65952 | 148352 → 53592 | 0.011 / 0.100–0.104 |
| wal-update-commits / WAL/FULL | 547992 | 4449632 → 655112 | 0.165–0.170 / 0.320–0.345 |
<!-- /storage-table -->

FULL WAL growth can exceed native growth because the managed WAL conservatively pads
commit frames to a 4 KiB sector boundary. SQLite's Unix VFS advertises powersafe
overwrite by default and may omit padding (`wal.c:padToSectorBoundary`). That existing
durability policy is retained. Index byte counts are also not expected to match:
both readers accept valid packed segments with different page layouts.

## Checkpoints and rejected overhead

The original completed-M11 engine was remeasured on the new fixtures before engine
edits. Its individual memory commits exposed 8–14 MB of allocation per operation and
hundreds of times native elapsed time, which the earlier small batch cases hid.

<!-- checkpoint-table -->
| Checkpoint | Memory insert commits | Memory delete commits | Memory delete batch | Delete threshold | NORMAL update commits |
| --- | ---: | ---: | ---: | ---: | ---: |
| CP2: immediate tombstones | 32.88× | 37.18× | 17.77× | 10.98× | 9.73× |
| CP3: buffered tombstones / structure count | 21.79× | 30.97× | 6.65× | 6.22× | 9.09× |
| CP4: volatile private memory | 3.01× | 3.88× | 6.95× | 6.19× | 9.46× |
| First lazy-write candidate | 3.64–6.46× | 3.51× | 2.58–2.64× | 7.13–7.32× | 1.97–2.00× |
| Verified cache reuse | 2.94–3.12× | 2.92–2.95× | 2.70–2.73× | 6.01–6.30× | 1.83–1.89× |
<!-- /checkpoint-table -->

CP2's immediate per-row tombstone I/O regressed batch deletion. Allocation diagnostics
identified shadow writes and repeated structure serialization; buffering removed that
regression in CP3. The same diagnostic attributed about 102 ms across 970 syncs to
`count(DISTINCT segid)`, which now uses structure metadata. These diagnostic timings
were instrumented and are not final benchmark results.

CP4 isolates volatile private-memory storage. The first subsequent candidate removes
the cold posting load but regresses automatic deletion-threshold compaction by about
21%: it discarded an already-complete pending view and decoded it again. The verified
engine retains that complete view when automatic maintenance may need it, while cold
contentless writes still avoid loading historical postings. Earlier reports are
preserved, including this rejected regression and GC-sensitive samples.

## Existing workloads and regression checks

<!-- regression-summary -->
All 342 original/new scenarios completed their result checks. Paired SQL/codec
results agree with native SQLite. The 39
original extension cases, 14 API cases and 98 query/builtin phases have no >10%
managed increase repeated in both full paired runs. Ordinary FTS5 batch deletion
improves **23.4–24.3%** in managed elapsed time (7.58–7.65× native). RTREE range scans
improve 6.3–10.0%; most remaining paths move within local variation.

The single-pass M1 controls flagged decimal UTF-16 affinity (+10.6%) and integer
UTF-8 affinity (+13.6%). Reversed follow-ups give **−3.4% / +3.9%** and
**−8.9% / +6.6%**, respectively. Short SQL samples flagged JSON traversal, preparation,
window frames, one FTS4 insert run, FULL FTS4 commits and one constant FTS5 update run.
Longer/reversed checks do not establish a repeated >10% increase. The FTS4 FULL
commit follow-up still varies **+1.0% / +7.1%**.

An additional partial-index preparation sample rose +7.8% / +15.5% at only 250
operations (under 1 ms managed). At **16,000 preparations per sample**, changes are
**−0.04% / −0.08%**, with 3.99–4.00× native ratios. Two new isolated primitive flags
appear in follow-ups (UTF-16 conversion +15.4% in one run; whitespace affinity
+12.3% in the other) without replication. All these samples remain in the evidence.

There is **no established repeatable >10% engine-specific regression** in this pass.
The report retains **116 follow-up measurements and 193 hashed reports**, including
all rejected candidate results. This does not claim every elapsed time is unchanged.
<!-- /regression-summary -->

The full original fixtures remain separate from the new contentless cases. A faster
private memory database does not establish a disk-I/O improvement, and a lower FULL
ratio can reflect native sync latency. Read the absolute times alongside ratios.
Local repeated measurements do not establish a zero-regression guarantee or qualify
other hardware, concurrency or much larger indexes.

## Validation and remaining targets

Eighteen new FTS5 cases cover native round trips, small/multipage hashes, collisions,
zero/negative/large rowids, key-width growth, rowid reuse, full/column/none detail,
empty-document counts, thresholds, pending cancellation, nested rollback, failed
statements, delete-all and native unfinished merges. Four private-memory tests cover
spilled undo, checkpoints, independent serialization and read-only images. The eight
existing process-crash cases now cover contentless tombstone publication and verify
that old terms are not resurrected. These process crashes retain the OS cache and do
not establish power-loss durability. Existing public VFS fault tests still pass.

Remaining targets, in order of likely benefit:

1. Implement resumable segment merging and native work budgeting, especially default
   deletion-threshold latency on large/cold disk indexes. The current threshold still
   selects atomic full compaction.
2. Stream MATCH/doclist cursors and bound full posting caches. Cold contentless writes
   improve here; cold MATCH, ordinary-content writes and large-query cache growth
   still need separate work.
3. Cache validated FTS structure metadata across syncs and reduce shadow-statement,
   token-string, sorted-posting and per-document container allocation. Preserve
   external commits, statement failure and savepoint invalidation.
4. Reduce RTREE node/cell allocation and shadow SQL, then evaluate native forced
   reinsertion. Reduce common FTS cursor, snippet and ranking allocation.
5. Add larger multilingual/long-document corpora, default maintenance with sustained
   WAL writes, bounded-memory measurements and controlled-runner regression budgets.

## Reproduction and provenance

Baseline: commit `a7dffe6e3168b9c63616660b5b10f5914ac1aa92`, engine
`42d3f5c08f48860cb713aae37192cd8db06cbfb1acf547d8de33bc32a5b11446`.
This rebuild has the same completed-M11 production source but different assembly
informational metadata from the pre-commit `bbd6baccc…` completion archive.
Verified engine: `e33862e8463d196123941699c302c0bdf624ddec2b2f053a6b85c2cc628ee13c`.
SQLite remains pinned to 3.54.0, source ID
`2026-10-09 15:46:58 be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3`.

The native extension build verifies the source archives, CRCs and every extracted
file before compilation. Grammar/Lemon, function/runtime catalogs and the 4,771-entry
Unicode table pass generated-source checks. Engine/harness/native-helper hashes,
production source hash and final test assembly/TRX hashes are in the evidence manifest.

```sh
python3 tools/run-m11-maintenance.py --prefix local-maintenance
python3 tools/run-m11-extensions.py --baseline artifacts/performance/m11-opt1-baseline --current artifacts/performance/m11-opt1-verified --prefix local-extensions
python3 tools/run-m8-controls.py --baseline artifacts/performance/m11-opt1-controls-baseline --current artifacts/performance/m11-opt1-verified-controls --prefix local-controls
python3 tools/run-m9-comparison.py --baseline artifacts/performance/m11-opt1-baseline --current artifacts/performance/m11-opt1-verified --prefix local-sql
python3 tools/run-m10-api-comparison.py --baseline artifacts/performance/m11-opt1-baseline --current artifacts/performance/m11-opt1-verified --prefix local-api
python3 tools/run-m11-optimization-followups.py --prefix local-followup
python3 tools/run-m11-optimization-followups.py --long-partial-prepare --prefix local-followup-long
python3 tools/report-m11-optimization.py
```

Frozen harnesses/assemblies are local ignored artifacts. Build/archive before timing;
run benchmarks serially without builds or tests. The tracked JSON reports preserve
measurements when local archives are unavailable. The full test command is
`dotnet test tests/PumaDB.Tests -c Release --no-build --no-restore`; the final TRX is
`tests/PumaDB.Tests/TestResults/m11-opt1-verified.trx`.
