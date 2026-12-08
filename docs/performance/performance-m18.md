# M18: storage/FTS completion and final qualification

M18.8–M18.9 implementation/review and M18.10–M18.11 validation/confirmation are
complete. The **numerical acceptance gate remains open**. The retained change
reuses FTS encoding scratch and removes duplicate term encoding; FTS4 commit
allocation falls **8.7%**. The transfer-copy pilot was rejected after inconsistent
measurements. Development stayed on macOS; the frozen candidate then completed
Windows and dedicated Ubuntu confirmation.

These are five **cumulative** counts of the original 448 synchronous identities.
Both unrounded independent native slowdown ratios must be strictly below each
threshold. Supplemental, default-runtime, cold and async measurements remain
separate. Windows' unavailable native `HAS_MOVED` case stays in the denominator
and never counts as passing.

| Platform | <1× | <1.2× | <1.6× | <2× | <5× | Missing to reach 241 / 361 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| macOS arm64 | 82 | 180 | 259 | 343 | 442 | 61 / 102 |
| Windows x64 | 76 | 135 | 231 | 320 | 441 | 106 / 130 |
| Ubuntu 24 x64 VM | 68 | 108 | 201 | 259 | 434 | 133 / 160 |

[All platform groups, threshold gains/losses and absolute-time CSVs](performance-m18-platforms.md)
retain every identity. Counts are independent per host and cannot be combined.
No platform meets 241/361; macOS remains the milestone's numerical acceptance
platform. Full Debug **and** Release each pass **17,942 / 17,927 / 17,945** tests
on macOS / Windows / Ubuntu, with **203 / 218 / 200** named exclusions respectively.
The [correctness audit](../testing/validation-m18.md) retains all 18,145 identities
and package evidence. Each host passes the core JIT/trimmed/NativeAOT smokes and
a separate JIT async package consumer; async NativeAOT is outside that evidence.

## Remaining coverage and complexity limits

The accepted R13 history starts at **85 / 175 / 260 / 343 / 442** below
**1 / 1.2 / 1.6 / 2 / 5×**. Its gap is **66 below 1.2× / 101 below 1.6×**.
The remaining transfer, storage, primitive and FTS-write groups contain 157 cases,
with 43 currently missing 1.6×. Even moving every one below 1.6× would yield only
**303**, short of 361. Therefore these bounded changes alone cannot close the
numerical gate; at least 58 further passes would have to come from the earlier
preparation/query/JSON/read groups, even under that optimistic assumption.
No fixture, runtime, cache, durability or result-consumption policy is changed.

Promising low-complexity candidates are fresh table-cell copying and reusable
FTS encoding scratch. Broader pending-representation and intra-term continuation
work retains its earlier rejection barriers: query/undo/flush consumers need a
single representation, and shorter merge requests must not increase completion
cost. General checkpoint batching, relaxed shared-owner locks and eliminating
cross-page backup staging are not adopted as shortcuts.

## Frozen sources and reproducibility

The final source archive contains 4,516 files: production and generated sources,
tests, samples, tools, fixtures and pinned SQLite. The
final manifest (`benchmarks/results/m18-final-source-manifest.json`) records
archive SHA-256 `416440e06bd4916a8429b95c9e44f84909c11f02da5fc0e8069196349b55197b`;
the starting manifest (`benchmarks/results/m18-start-source-manifest.json`)
records the reconstructable M18 starting source. Production source hashes remain
unchanged through final confirmation. Each host builds both snapshots with SDK
10.0.401/runtime 10.0.12 and its unchanged, verified SQLite 3.54.0 reference
(source ID `2026-10-09 15:46:58 be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3`).

Remote runs use isolated `~/pumadb/artifacts/m18/t4/{s,c}` trees after archiving
prior evidence. Existing checkouts and native reference libraries remain intact.
Native input/binary hashes, engine and harness hashes, raw samples and command
logs are retained in the evidence manifests. The Windows historical-input audit
and final reporting/documentation updates are explicit post-snapshot overlays;
they change no production, test or workload source. Builds, tests, profiling and timing run
serially on each host. Independent hosts have separate performance histories.

## Development evidence

- T1 is excluded: the core was rebuilt but benchmark directories still held R13.
  The mismatched source/assembly history is retained in the
  exclusion receipt (`benchmarks/results/m18-t1-excluded.json`). Freezing now
  verifies every harness engine against the freshly built core before copying.
- T2 pilots reuse of validated local table cells and one pooled overflow scratch
  in the existing fresh-destination transfer. Native `OP_RowCell`/`BTREE_PREFORMAT`
  is the reference; different destination geometry still builds overflow chains.
  Source pointers never cross into the destination image.

## M18.8 decisions

The ranked remainder (`benchmarks/results/m18-t-target-ranking.json`) keeps
both ratios, absolute batch times and the reduction needed to reach 1.6×. Close
cases include FTS contentless NORMAL commits (0.1% reduction needed), page-1
NORMAL transactions (2.1%), FTS4 FULL commits (2.5%), merge step-16 (2.8%),
FTS5 FULL commits (3.3%) and growing-WAL NORMAL transactions (4.8–7.9%). A
boundary distance is not a predicted gain; a shorter merge request is not faster
completion. Common transaction controls have higher production reach than an
isolated primitive or cross-page rebuild.

The table-cell pilot **T2 is rejected**. All 56 focused storage tests passed,
but its two clean 12-case histories did not show a consistent benefit.
The supplemental maintenance fixtures retained identical allocations and I/O
counts. The existing fixtures mostly use local payloads, so they do not prove
the proposed pooled-overflow benefit. No claim about that unmeasured benefit is
made. The original transfer implementation remains; the seven new page-geometry,
rowid, generated-index, native-integrity and corrupt-overflow rollback tests stay.
T2 original (`docs/performance/performance-m18-t2-transfer-scenarios.md`),
T2 repeat (`docs/performance/performance-m18-t2-transfer-repeat-scenarios.md`), and
maintenance I/O (`benchmarks/results/m18-t2-maintenance-io-summary.json`)
retain the changing native baselines and all regression flags.

Generated transfers already stream with bounded pooled ownership when a shared
one-page cache can invalidate a borrowed record. Their index column-count check
cannot be removed: record comparison may return before inspecting the rest of
the header. Fresh-output index rebuilds already use one page per level and pooled
overflow scratch. Cross-page backup stages a stable source image to preserve
incremental backup/restart and destination atomicity; its contract remains
distinct from native same-page backup. Generic independent range-lock ownership,
WAL padding/sync order and undo/snapshot budgets are unchanged. No new measured
cause justifies revisiting the two residual primitive misses; all 69 original
primitive controls remain in final qualification.

## M18.9 source comparison and bounded change

SQLite's `fts3NodeAddTerm` appends the unmatched term suffix directly and retains
its predecessor; `fts5_buffer.c` appends to reusable capacity using a written
length. The managed FTS4 writer allocated a doclist writer for each term, copied
the suffix, then encoded the full predecessor a second time. It now uses one
private doclist writer per language/prefix group and one encoded term array.
Only the written prefix enters an owned leaf. Capacity lasts only for the save
call and is bounded by the largest doclist already encoded by this algorithm.

FTS4/5 byte writers reset their written length instead of clearing bytes that the
next append overwrites. Collection clears are unchanged. The varint append has
a small shared single-byte path; each format retains its general multi-byte
encoding, including signed rowids. These changes add no persistent index, cache,
second posting representation or new public API.

The T3 combined pilot and T4 FTS-only candidate preserve all 111 original
extension, lookup, maintenance and merge controls. T3's detail-none read flag
did not recur in T4. T4's native-resume ratio flag is retained alongside
its absolute times and the final follow-up/identical-binary review. FTS4 commit allocation falls from **68,653 to 62,701 bytes
per operation (8.7%)**; full-text updates already faster than native remain
controls. Total merge completion changes only slightly; encoding scratch is
not the dominant remaining cost.

The new five-case tests alternate large/small doclists across signed rowids,
compressed terms, prefixes and FTS4 ASC/DESC plus all FTS5 detail modes. They
exercise delete/replacement, flush/optimize rollback, and native SQLite reads
and integrity checks of the produced image. All **277 focused FTS tests** passed,
including the existing secure-delete, publication fault and imported unfinished
merge cases.

A new compact pending representation or persisted intra-term continuation is
not adopted. Native `fts5_hash.c` appends encoded posting data; the managed
producer still maintains term/row/position owners and statement undo, followed
by shadow SQL and segment publication. Replacing only one side would restore the
previously rejected conversion/duplicate-graph costs. Continuation additionally
needs persisted input trimming, valid doclist indexes, origin/tombstone state
and atomic publication. Existing term-boundary overshoot remains explicit in
request and completion measurements. M16/M17 rejected pending/winning-run
experiments remain available; a numerical shortfall does not justify reviving
them without new end-to-end evidence.

## Attribution and ownership evidence

The write phase receipt (`benchmarks/results/m18-t4-write-attribution.json`)
records identical work counters before/after in all three instrumented families.
These are process totals including setup, warmups and nested calls; times and
allocations overlap and cannot be summed into exclusive percentages. Preparation
SQL retention is disabled in these diagnostic builds.

| Process / inclusive phase | Calls | Before allocated MB | Current allocated MB |
| --- | ---: | ---: | ---: |
| Extensions / FTS4 encode and publish | 840 | 53.499 | 43.222 |
| Extensions / token and posting ingestion | 316,200 | 841.414 | 841.414 |
| Maintenance / token and posting ingestion | 254,440 | 1,992.604 | 1,992.618 |
| Maintenance / undo capture | 5,810 | 253.361 | 253.361 |
| Merge / shadow writes | 58,680 | 749.286 | 749.339 |

The removed encoding allocations are real, while ingestion/undo ownership and
shadow execution remain. Native `sqlite3Fts5HashWrite` finds the term once and
appends row/column/position deltas into its hash entry. PumaDB's current
`FtsIndex.Add`, `FtsTable.Add` and `Pending` still maintain dictionaries, sorted
row maps, term strings, position lists and undo ownership. This is the principal
structural target for a future coordinated producer/consumer change, rather
than another independent cache.

The ten merge diagnostics (`benchmarks/results/m18-t4-merge-detail-summary.json`)
retain individual request p50/p95/p99, total completion, output geometry,
allocations, I/O and native-imported resume. FTS5 completion improves 1.6–3.5%
(2.094/2.111×); its no-intermediate-probe control improves 2.2–2.6%
(1.928/2.186×). Optimize improves 3.0–3.5% (2.313/2.152×). FTS4 completion
improves 0.9–1.5% (3.136/3.102×). These supplemental fixtures remain separate
from the original 448 and from each other.

The nine identical-image mutation diagnostics (`benchmarks/results/m18-t4-ownership-summary.json`)
retain allocation, forced-GC retained-heap deltas, sampled ownership, subsequent
read checksums and geometry. FTS5 large insertion improves 3.4–4.3%; large
update improves 1.3–2.2%. Neither this family nor the completion family has a
repeated >10% raw-time or native-ratio flag. Forced-GC retained deltas are not
heap peaks, and these diagnostics do not replace clean original timing.

## Final macOS correctness

Final candidate T4 validation (`docs/testing/results/m18/validation-t4.json`)
records **17,942 passed in Debug and 17,942 in Release**: 4,160 engine,
13,611 parity, 99 sample and 72 async tests per configuration. The same 203
not-executed identities are audited by name against C6 (188 parity and 15 engine exclusions). No new exclusion was introduced. The 12 added
storage/FTS cases run in both configurations. Release test assemblies load the
same engine SHA-256 as the frozen benchmark candidate:
`7e33587df72ad9d8025c08416e3eb164041c0a2ed13eb6c2abd6a9b1cc813411`.

## Final macOS measurements and regression review

The unchanged original harness compares the frozen M18 start with T4 in two
reversed before/after process orders. SQLite, runtime policy, fixtures and cache
budgets match within each comparison. Both unrounded ratios must be strictly
below a threshold; these counts are cumulative and are never pooled with a
follow-up, default-runtime, cold, diagnostic or async population.

| macOS original population | <1× | <1.2× | <1.6× | <2× | <5× |
| --- | ---: | ---: | ---: | ---: | ---: |
| Fresh frozen M18 start | 80 | 181 | 255 | 343 | 439 |
| Final T4 | **82** | **180** | **259** | **343** | **442** |
| Gained identities | 6 | 5 | 10 | 8 | 3 |
| Lost identities | 4 | 6 | 6 | 8 | 0 |

The final goal shortfall is **61 below 1.2× and 102 below 1.6×**. M18's numerical
acceptance remains **open**. M18.8/.9 explicitly reject complexity without a
measured end-to-end benefit; their bounded experiments do not close this gap.
The fresh starting counts differ from the historical planning/R13 counts. That
variation is not an implementation gain or an excuse to select a better run.

Every absolute native/managed time and ratio (`docs/performance/performance-m18-final-macos-full-scenarios.md`),
all threshold movements (`benchmarks/results/m18-final-macos-full-ledger.json`),
and [every lost pass and repeated flag](performance-m18-final-macos-regressions.md)
remain available. The 28 common point/read/write controls have **no repeated >5%**
raw-time or ratio flag under either untiered or default runtime. The separate
169-case default-runtime family has no repeated >10% flag. Six end-to-end
NORMAL/FULL checkpoint, blob-write and concurrent-reader/writer companions have
no repeated >10% flag; original transaction tails and checkpoint times remain
in the pager and FTS reports.

The original step-16 FTS5 request retains a repeated slowdown: **+10.8/+27.1%**,
then **+23.0/+24.8%** in the follow-up. Its final seventh sample collects while
baseline does not, adding **0.15–0.23 ms** in the follow-up. Alternating execution
order also exposes roughly **0.3 ms** I/O timing groups on both engines. Together
these can move the seven-sample median between groups. Work, output geometry and
WAL bytes remain identical; allocation falls 269,432→268,424 bytes. This is an
explicit uncommon request/GC-history exception, not a claim that the measured
request slowdown was fixed.

The separate no-forced-GC I/O diagnostic moves the collection boundary into a
different case. Step-16 elapsed minus measured I/O/pause falls from
**0.559/0.570 ms to 0.537/0.545 ms**; this is diagnostic attribution, not CPU
profiling or a replacement acceptance result. Whole completion remains around
**8 ms** with unchanged steps. The sample-level attribution (`benchmarks/results/m18-final-macos-merge-attribution.json`)
retains every original, follow-up, identical-binary and instrumented sample.
No padding allocations or forced collections are introduced to improve a median.

The large one-process growing-WAL FULL stall affects native and managed samples,
with no timed GC and unchanged allocations/WAL size. It does not recur as a
repeated managed increase in the follow-up. Identical T4 binaries independently
produce large step-column and transfer flags. Optimize and no-index transfer
primary ratio flags occur with nearly unchanged managed times and faster native
samples. These observations support the individual assessments, not a universal
waiver for regressions; every primary loss remains counted.

First-use measurements remain separate. Original JSON5 cold execution increases
in both main observations, but has the same compiled method/IL count and no
consistent increase in the JIT-attributed or isolated-process controls. Array
insertion allocates less but moves a Gen0 collection into first execution.
Default JSONB aggregation and long-JSON preparation retain GC-boundary costs;
small first-prepare changes and the earlier uncommon dense-position/phrase JIT
cost remain visible. The isolated controls do not replace original cold results.
The earlier smaller multiple-window watchpoint remains documented even though
it is not a repeated >5% flag in this whole-M18 matrix.

## Async verification scope

The eight basic checks compare async with the **same managed synchronous API**,
not SQLite, and contribute no cases to the 448. Each cell retains the two
independent runs; the higher VM scheduling variation remains visible.

| Scenario | macOS async/sync | Windows async/sync | Ubuntu async/sync |
| --- | ---: | ---: | ---: |
| prepared-read-1 | 14.31× / 14.67× | 15.22× / 16.13× | 15.68× / 15.19× |
| prepared-read-128 | 1.16× / 1.17× | 1.20× / 1.45× | 1.16× / 1.44× |
| query-scan-1024 | 1.12× / 1.10× | 1.12× / 1.13× | 1.42× / 1.23× |
| stream-scan-1024 | 2.23× / 2.27× | 2.29× / 2.55× | 2.34× / 2.69× |
| cpu-aggregate-65536 | 1.01× / 0.99× | 0.99× / 0.97× | 1.20× / 1.04× |
| blob-read-1MiB | 1.69× / 1.73× | 1.62× / 1.58× | 1.79× / 1.52× |
| commit-checkpoint-normal | 1.38× / 1.33× | 1.11× / 1.12× | 1.33× / 1.19× |
| commit-checkpoint-full | 1.30× / 1.25× | 1.12× / 1.14× | 1.44× / 1.14× |

The responsiveness probe returns submission in **1.8/2.2 µs, 4.5/10.4 µs,
and 25.7/18.9 µs** on macOS, Windows and Ubuntu respectively. All six probes
finish with zero outstanding requests or retained input bytes. Scheduling remains
expensive for tiny calls; batching amortizes it. This milestone changes only the
synchronous engine and preserves the async ownership and worker contracts.

Raw pairs: macOS 1 (`benchmarks/results/m18-final-macos-async-1.json`) / 2 (`benchmarks/results/m18-final-macos-async-2.json`),
Windows 1 (`benchmarks/results/m18-final-windows-async-1.json`) / 2 (`benchmarks/results/m18-final-windows-async-2.json`),
Ubuntu 1 (`benchmarks/results/m18-final-linux-async-1.json`) / 2 (`benchmarks/results/m18-final-linux-async-2.json`).

## Remaining optimization targets

The final macOS group counts show where another improvement can affect the
numerical goals. Ordinary SQL/DML already has **35/35 below 1.6×** and primitives
**67/69**. Repeatedly retuning those fast controls cannot supply the remaining
102 passes; they should remain regression guards.

| Group | Cases | Below 1.2× | Below 1.6× | Main remaining cause or constraint |
| --- | ---: | ---: | ---: | --- |
| Shared SQL preparation | 107 | 24 | 49 | Parse/bind/schema ownership and repeated setup; full SQL/tail and authorization contracts remain required |
| FTS reads | 62 | 14 | 17 | General query/position/content consumers and shadow execution; preserve bounded encoded ownership and fast warm lookups |
| JSON/scalar execution | 33 | 5 | 15 | General traversal/conversion/result ownership; retain malformed-tail validation, subtype and error order |
| Query/aggregate execution | 30 | 12 | 15 | Expression/result processing and non-covering consumers; no extra retained row graph |
| FTS writes/merge | 39 | 8 | 13 | Pending term/row/position graphs, undo and shadow publication; a replacement must span all consumers |
| Storage | 37 | 20 | 26 | Durability and I/O timing, plus explicit lock/ownership differences |
| RTREE | 10 | 2 | 4 | Predicate and shadow execution after repeated coordinate decoding was removed |
| API/callbacks | 14 | 4 | 10 | Managed frame/argument ownership and callback guards; preserve reentrancy |
| Transfer/maintenance | 12 | 1 | 8 | Destination geometry and stable-image contracts; local-cell pilot rejected |

Preparation and general FTS reads offer the broadest remaining population.
A future change should start with a new work/allocation attribution and replace
an existing owner or repeated operation. Broader compact postings and persisted
intra-term continuation need a separately reviewed bounded design; their current
representation and publication costs cannot be removed by an extra adapter.
No such redesign, enlarged cache, relaxed durability or shifted measurement
boundary is introduced to meet a numerical target.

## Windows confirmation review

Windows x64 uses the same frozen production sources, SDK 10.0.401/runtime
10.0.12, and its retained SQLite reference on an AMD Ryzen 7 255/NTFS host.
The helper-input audit initially rejects two hashes from before the Linux port.
Their exact historical sources match the native build metadata, and Windows
preprocessing produces identical output before/after the Linux-only edits.
Library hashes remain unchanged. The two failed audit receipts and the successful
proof are preserved; the original checkout is not replaced.

Windows measures **447 identities plus one unavailable `HAS_MOVED` control**;
the denominator remains 448. Its final cumulative counts are
**76 / 135 / 231 / 320 / 441**, compared with fresh starting counts
**73 / 128 / 222 / 312 / 441**. It is short **106 / 130** of the 241/361 goals.
All original results (`docs/performance/performance-m18-final-windows-full-scenarios.md`) and
[every lost pass and flagged identity](performance-m18-final-windows-regressions.md)
remain unchanged after the follow-ups.

The primary point-string preparation flag is +14.2/+9.9% managed time; the
follow-up is +16.1/−6.2%. Identical final binaries change −8.4/−6.9%, while a
separate identical UTF-8 point control flags +23.2/+9.3%. Allocation increases
**2,520→2,528 B per prepare**, with changed collection placement. A future
padding-aware scope-flag pilot, compared with SQLite `NameContext.ncFlags`, is
worth evaluating against the complete preparation family. Its throughput benefit
is not assumed, and this small allocation cost remains explicit.

Default-runtime RTREE changing updates increase +20.8/+57.7% in the primary
common history, then +1.3/+5.7% in the full-watchlist follow-up. Identical final
binaries change +11.2/−3.3%. This establishes timing-history sensitivity without
proving a particular JIT event. The original flag stays published; untiered RTREE
controls remain separate. FULL automatic FTS insertion is +8.3/+8.7% initially,
then +0.3/−1.5% in the complete-family follow-up. No sync or merge budget changes.

Common point reads and indexed writes have no repeated >5% flag under either
runtime. Untiered common FULL commits have managed changes −1.1/+2.9%, while
faster native timing produces a +5.6/+6.9% ratio flag. All six WAL companions
have no repeated >10% flag. Windows tests pass **17,927 per configuration**, with
218 named exclusions, plus JIT/trimmed/NativeAOT and async package consumers.

## Ubuntu confirmation review

The dedicated Ubuntu **24.04.5 x64 VM** uses eight vCPUs, 16 GiB, ext4,
Clang 18 and the same SDK/runtime and pinned native reference. This is the
configured `pumadb-ubuntu24` guest, not the older Ubuntu server. No Linux-specific
production change was needed. All **17,945 tests pass in each configuration**, with
200 named exclusions, and core JIT/trimmed/NativeAOT plus async JIT package smokes pass.

The final original counts are **68 / 108 / 201 / 259 / 434**, versus fresh
starting counts **68 / 106 / 199 / 254 / 432**. The independent 241/361 shortfall
is **133 / 160**. The full matrix, both 28-case common histories and all six WAL
companions have **no repeated >30%** raw-time or ratio flag. Untiered common
controls and WAL companions have no repeated >5% flag.

The default common history retains point-read changes **+10.4/+34.5%** and
batched FULL inserts **+10.5/+40.5%**. Neither exceeds 30% in both observations;
these remain explicit watchpoints under the agreed lower-priority Linux rule,
not claims of fixed or unchanged timing. The original matrix also retains smaller
storage/indexed-write increases, including changed-rowid indexed updates
**+6.4/+18.1%**. No durability policy or fixture is changed to remove these flags.
All original ratios (`docs/performance/performance-m18-final-linux-full-scenarios.md`) and the
[40-identity loss/flag review](performance-m18-final-linux-regressions.md) retain
absolute times, native timing changes and every lost pass.

## Common-operation and WAL controls across hosts

The following untiered companion ratios retain the original common-operation
fixtures and both observations. They are **additional histories**, never replacements
for the original 448. Ratios are rounded here; threshold counts use unrounded values.

| Scenario | macOS / SQLite | Windows / SQLite | Ubuntu / SQLite |
| --- | ---: | ---: | ---: |
| prepared_primary_key_lookup / NORMAL | 1.114× / 1.120× | 1.297× / 1.251× | 1.306× / 1.340× |
| batched_insert / NORMAL | 1.131× / 1.209× | 1.106× / 1.172× | 1.360× / 1.150× |
| batched_insert / FULL | 1.078× / 1.116× | 1.155× / 1.216× | 1.249× / 1.205× |
| single_insert_commits / NORMAL | 1.453× / 1.458× | 1.796× / 1.779× | 1.204× / 1.475× |
| single_insert_commits / FULL | 1.168× / 1.168× | 1.212× / 1.213× | 1.160× / 1.162× |
| indexed_update_changed_rowid / NORMAL | 1.200× / 1.161× | 1.661× / 1.660× | 2.034× / 1.914× |

All 28 controls, including indexed writes, scans, aggregates, top-100 sorts,
joins, FTS and RTREE, remain published in untiered/default pairs:
macOS untiered (`docs/performance/performance-m18-final-macos-common-untiered-scenarios.md`) /
default (`docs/performance/performance-m18-final-macos-common-default-scenarios.md`),
Windows untiered (`docs/performance/performance-m18-final-windows-common-untiered-scenarios.md`) /
default (`docs/performance/performance-m18-final-windows-common-default-scenarios.md`), and
Ubuntu untiered (`docs/performance/performance-m18-final-linux-common-untiered-scenarios.md`) /
default (`docs/performance/performance-m18-final-linux-common-default-scenarios.md`).

The six WAL companions cover NORMAL/FULL SQL checkpointing, 64 KiB blob writes,
and eight readers with one writer. Original pager/FTS raw samples retain transaction
tails and completion/checkpoint times. [macOS](performance-m18-final-macos-wal.md),
[Windows](performance-m18-final-windows-wal.md), and
[Ubuntu](performance-m18-final-linux-wal.md) have no repeated >10% companion flag.
This does not erase original FULL timing stalls or the uncommon macOS merge-request
GC cost described above.

## Evidence and completion status

The [three-platform correctness audit](../testing/validation-m18.md) verifies
all production source hashes and compressed TRX hashes, matches package engine
hashes, and lists every exclusion by name. Package checks are local qualification;
nothing is published. The first sandboxed macOS trimmed publish stalled in a
socket connection and was terminated; the successful retry and incomplete first
attempt both remain in the package receipt (`docs/testing/results/m18/macos-package-evidence.json`).

The Windows evidence manifest (`benchmarks/results/m18-final-windows-evidence-manifest.json`)
retains 560 hashed files, its focused review archive (`benchmarks/results/m18-final-windows-review-evidence-manifest.json`)
177, and the Ubuntu manifest (`benchmarks/results/m18-final-linux-evidence-manifest.json`)
570. These include per-host frozen before/after assemblies and native assets,
source proofs, full raw timing, test evidence, package receipts and command logs.
Original remote evidence was archived first. Reporting and documentation edits
made after source freeze do not alter production, test or benchmark workloads.

M18.8, M18.9 and M18.11 tasks are complete; M18.10's validation/review tasks are
complete, while its **241/361 numerical task remains unchecked** in the
[roadmap](../archive/todo-m18-m19-2026-11-01.md). The retained exception costs and remaining population gaps
are explicit. No successful test run or isolated optimization substitutes for the
unmet milestone goal.
