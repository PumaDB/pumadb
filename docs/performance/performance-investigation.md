# Historical performance investigation after M0–M3

**This document records the investigation before the production optimizations.** Its
"baseline" and "prototype" labels describe that earlier code and the preserved reports;
they do not describe the current production implementation. Priorities 1–3 have since
been integrated. See [implemented improvements and current measurements](performance-improvements.md).

The investigation found that meaningful improvements were possible. Most observed
overhead came from the initial managed ownership/cache/storage implementation, with a separate difference in the native
FULL-mode device assumptions. The data does not establish an unavoidable C# performance
limit. There is no single “overall slowdown”: the existing checks measure very different
subsystems, and managed SQL execution does not exist yet.

At the time of this investigation, production code was unchanged and the experiments
used benchmark-only prototypes. The original reports remain preserved separately from
the later production measurements. This historical analysis includes operation/allocation
counts and bounded correctness checks. It uses local macOS arm64/.NET 10 Release and the pinned
optimized SQLite 3.54.0 source. Timed investigations ran serially, without concurrent builds
or other investigation benchmarks. A shared development machine still introduces noise.

## Results and how to interpret them

Every slowdown below is **managed elapsed / native elapsed** for the named workload. Rows
from different experiments are not additive and should not be averaged into an engine score.

| Experiment | Historical baseline | Prototype | What the result supports |
| --- | ---: | ---: | --- |
| Copied resident page-cache path | 7.95×, 160 B/read | Single reference lease: 4.01×, 24 B/read | Eliminate wrapper/closure allocations while retaining reference identity and exactly-once disposal. |
| Same cache path, plus avoid redundant MRU updates | 7.95× | 2.29×, 24 B/read | Avoid unlink/relink when the entry is already most recently used. |
| Scoped internal cache borrow | 7.95× | 1.44×, 0 B/read | An internal nonescaping access API can reduce ownership overhead further; it is a different API. |
| NORMAL page transactions | 2.79× | Conditional cleanup: 2.09×; plus simpler unlock bookkeeping: 2.10× | The baseline WAL cleanup did unnecessary work; the tiny difference between the two prototypes is noise. |
| FULL page transactions | 1.56× | Conditional cleanup: 1.54×; plus simpler unlock bookkeeping: 1.41× | Sync cost makes CPU savings less visible; allocation/bookkeeping still matters. |

The actual `PagePager` resident-read baseline in the cache investigation was **8.67×**;
the exact copied cache alone was **7.95×**. Prototype cache rows exclude pager validation,
so **2.29× is not a new end-to-end pager result**. The native B-tree holds page 1 pinned
throughout its read transaction; this is a particularly favorable native hot-cache case,
not general query/read throughput. The cache run used two warmups and nine rotating samples
of one million reads. See [cache source, checks and reproduction](../../benchmarks/PumaDB.CacheInvestigation/README.md)
and raw cache results (`benchmarks/results/cache-investigation.json`).

Storage prototypes each used four warmups and nine rotating samples, with native and managed
fixtures run sequentially on different files. Conditional cleanup reduced the managed NORMAL
batch median from **4.311 ms to 3.579 ms**; adding the no-overlap lock path measured
**3.413 ms**. FULL medians were **14.380, 14.226 and 12.801 ms** respectively. Variants run in
separate processes; these are directional evidence, not precise attributable CPU percentages.
See [storage reproduction](../../benchmarks/PumaDB.StorageInvestigation/README.md),
historical baseline (`benchmarks/results/storage-investigation-baseline.json`),
cleanup prototype (`benchmarks/results/storage-investigation-lazy-cleanup.json`), and
combined prototype (`benchmarks/results/storage-investigation-lazy-cleanup-locks.json`).

## Cache and ownership overhead

The historical `PageCache.Get` allocated a captured closure, an `Action`,
a `PageLease` and a `PageReadLease` on **every cache hit**: four objects totaling **160 bytes**.
One million reads therefore allocate 160 MB, even though no page data is allocated or read
from disk. Disposal exchanges the outer and inner lease state and decrements the pin count.
The lookup also unconditionally removes and reinserts the linked-list node, even when it
is already the head. The native hot path has neither this ownership-object chain nor that
redundant LRU update.

The direct reference lease prototype retains one object and a direct entry reference,
reducing allocation by **85%**. It keeps atomic exactly-once disposal and delayed release
of invalidated pinned buffers. Its checks cover double/concurrent disposal, pinned cache
invalidation/disposal, budget exhaustion and exception cleanup. The internal scoped borrow
variant removes allocation altogether under a nonescaping callback; it cannot replace the
public lease API without defining its different lifetime and reentrancy rules. Replacing
leases with ordinary copyable disposable structs would reintroduce double-release hazards.

## Transaction work and allocation

The separate VFS-count run for **300 transactions**, excluding open and close, observed:

| Operation | NORMAL | FULL |
| --- | ---: | ---: |
| Database identity checks (`stat` path probes) | 900 | 900 |
| SHM lock attempts / unlock calls | 901 / 901 | 901 / 901 |
| WAL page reads | 299 | 299 |
| Bytes reread from WAL | 1,224,704 | 1,224,704 |
| WAL write calls | 601 | 1,201 |
| Bytes written to WAL | 1,236,032 | 2,472,032 |
| WAL synchronization calls | 1 | 301 |

These are VFS method counts; some methods may perform more than one OS operation. Normal
fresh-WAL initialization explains the single header synchronization and directory sync in
each batch. FULL adds one commit sync per transaction. Sync removal was not an experiment.

The source identifies several independent costs:

1. **Unconditional hash cleanup.** `WalLog.BeginWrite` calls `WalIndex.Cleanup`, scanning all
   **8192 hash slots** and clearing unused page-map entries for every transaction: over
   2.45 million slot checks in a 300-commit batch. Native `walIndexAppend` checks for an
   occupied next frame slot and cleans only when abandoned entries need removal. The
   diagnostic prototype mirrors that condition and keeps explicit rollback/recovery cleanup.
2. **Discarding useful cache state.** `PagePager.Finish` and fresh read setup clear the cache.
   The next transaction reloads page 1 even after its own commit. `WalIndex.Find` scans an
   increasingly long collision chain because this workload repeatedly updates the same page.
   Native preserves its cache when the WAL snapshot has not changed. Cache retention is a
   promising next change, but it must track snapshot identity, external commits, reset,
   rollback, schema changes and live leases correctly; it was not implemented in this study.
3. **Repeated identity checks.** The benchmark calls `BeginWrite` directly, `WritePage` calls
   it again, and commit's page-1 update calls it again: three identity probes per transaction.
   Native does not make the same per-transaction pathname check on its WAL write path.
   Consolidation needs an explicit contract for replacement during an active transaction;
   skipping checks blindly would weaken the existing moved-file protection.
4. **General-purpose lock bookkeeping.** `MacOsVfs.ReconcileNativeLocks` builds a `SortedSet`
   even when no remaining owner overlaps the unlocked range. The tested prototype skips
   that allocation in the no-overlap case, while keeping the native unlock, registry and
   full overlap path. Allocation falls by about **649 bytes per transaction**.
5. **Page copies and metadata objects.** The production run allocates approximately
   **15.4 KiB per transaction**. Three page-sized arrays account for about 12 KiB: initial
   dirty staging, the commit page-1 copy and a second version in `UndoStore`. The remaining
   work includes lease/cache entries, header records, sorted page arrays/LINQ, dictionaries,
   lock bookkeeping, and a GUID/path for an undo spill file even when no spill occurs.
   The separate NORMAL allocation trace places about **89%** of allocation in `WritePage`
   and `Commit`. This identifies allocation volume, not a percentage of elapsed time.

Keeping a writable current version separate from savepoint before-images, pooling owned
page buffers and creating spill paths lazily can reduce this work. These changes must retain
nested savepoint rollback after eviction/spill, bounded memory and deterministic release.
Neither a custom garbage collector nor a new storage design is needed to try them.

## FULL-mode comparison includes different physical work

The default native UNIX VFS advertises **POWERSAFE_OVERWRITE**. SQLite's WAL uses that
capability to disable padding to the next sector boundary. The managed implementation
conservatively pads every FULL commit. With 4096-byte pages, this workload therefore writes
**600 managed frames versus 300 native frames**, despite matching SQL synchronous mode.
Native `psow=0`, explicitly configured before opening WAL, also writes 600 frames.

The diagnostic comparison measured the unchanged managed FULL path at **1.56×** versus
default native and **1.34×** versus conservative native; the combined storage prototype
measured **1.41×** and **1.23×**, respectively. NORMAL does not pad and measured effectively
the same against both reference configurations. The helper confirms a 4096-byte native
sector size and the actual padding flag, rather than inferring it from the database mode.

This explains part of the FULL difference; it does not justify removing padding. If the
VFS later exposes verified device capabilities, both implementations can choose equivalent
behavior. Keep the conservative default until that contract and its fault tests are defined.
At the time of the investigation, both engines issued separate WAL frame-header and page writes; combining them with
a vectored write was a possible additional experiment, not an explanation for the observed gap.

## Codec cost is not allocation cost

The original varint fixture is **97.8% seven-byte values**. The investigation reproduced its
2.72× paired slowdown, but that value does not describe one/two-byte rowids, record lengths
or isolated parsing. Every timed managed codec loop allocated **zero bytes**; GC is not the
cause here. The historical decoder looped through checked `TryRead`; native decoding is
unrolled. Managed encoding loops backwards after computing length; native also has explicit
short-value paths.

Bounded, benchmark-only unrolling and short-value paths produced these ratios in the second
experiment (two million operations per sample):

| Workload | Historical baseline slowdown | Candidate slowdown |
| --- | ---: | ---: |
| Original distribution, encode only | 0.749× | 0.429× |
| Original distribution, decode only | 2.137× | 1.076× |
| Mixed widths, encode only | 1.011× | 0.739× |
| Mixed widths, decode only | 2.678× | 1.156× |
| Original distribution, immediate encode/decode pair | 2.584× | 0.536× |

The separate encoder was already faster than native even though the immediate pair was
slower. Unrolling only the decoder regressed the uniform 64-bit paired case; unrolling both
improved it. This points to interactions between generated code, adjacent byte stores/loads
and inlining, rather than a simple cost that can be assigned to one method call. Fusion or
store-to-load dependencies are plausible explanations; no instruction-level profile was
collected to establish a specific hardware cause. The very large paired improvement must
not be projected onto unrelated record reads/writes or SQL execution.

All seven candidates were checked against native for boundary/random values, random and
noncanonical buffers, every truncated prefix and exact-sized destination spans. Optimized
ref-based access is guarded by a span-length proof, with the existing decoder as the
short-buffer fallback. The investigation does not time that fallback near a page boundary,
so the later production integration added this case. A short runtime-default experiment
also showed large tiering/startup variation; it provides no evidence that simply enabling
PGO/tiering removes the gap. See [codec methods and reproduction](../../benchmarks/PumaDB.CodecInvestigation/README.md)
and 135 paired cases with raw timings (`benchmarks/results/codec-investigation.json`).

## Priorities identified by the investigation

| Priority | Work | Assessment and required checks |
| --- | --- | --- |
| 1 | Direct reference lease and skip already-MRU relinking | Strong isolated evidence, small scope. Preserve pin lifetime, idempotent disposal, invalidation and allocation-budget tests; rerun actual pager benchmarks after integration. |
| 1 | Conditional WAL-index cleanup | Closely follows native design and shows meaningful NORMAL savings. Validate abandoned-writer tails, failure injection, rollback/savepoints, recovery and every hash-block boundary. |
| 2 | No-overlap unlock fast path; lazy spill-name creation; smaller header/sort temporaries | Low-risk implementation opportunities. Preserve overlapping-owner and descriptor-close semantics; measure whether each change helps beyond noise. |
| 2 | Reuse current dirty-page buffers and avoid redundant commit copies | Large measured allocation source. Needs savepoint version ownership, failed spill, rollback and pinned-read regressions. |
| 3 | Retain cache across unchanged snapshots; consolidate identity checks | Likely useful, with more state-machine risk. Requires native concurrent writer/checkpoint/reset and moved-file tests before promotion. |
| 3 | Codec fast paths guided by widths and separate encode/decode measurements | Improve common cases, but avoid selecting a variant solely from the original paired microbenchmark. See the codec assessment above. |
| Later | Capability-based padding, retained mmap/zero-copy, JIT/AOT tuning | Need explicit storage/lifetime contracts and representative workload evidence. Do not change durability to improve the ratio. |

The implementation and validation of priorities 1–3 are now documented in
[performance-improvements.md](performance-improvements.md); the table above preserves
the rationale and required checks from this investigation.

The investigation also called for multi-page hot reads, misses, growing-WAL and
multi-page/batched transactions, plus transaction latency distributions. These historical
single-page workloads intentionally expose bookkeeping, and the initial short NORMAL
baseline also showed warmup drift. Keep defaults and conservative native device comparisons
as separate report series. Broader engine targets should wait for B-tree and SQL slices.
