# Implemented performance improvements after M3

All priority 1–3 work from the [investigation](performance-investigation.md) is now in the
production C# engine. The existing design, SQLite file formats, WAL/FULL default and
conservative durability behavior are preserved. Development and evidence remain local
macOS arm64; these measurements cover storage/codecs, not an implemented SQL engine.

## Changes and correctness boundaries

| Priority | Production change | Preserved contract |
| --- | --- | --- |
| 1 | Replace four cache-hit ownership objects with one direct reference lease; skip relinking the MRU head. | Atomic idempotent disposal, bounded cache accounting, pinned old versions survive invalidation/disposal. |
| 1 | Clean abandoned WAL hash entries only when appending over an occupied page-map slot; clear a block on its first frame. | Explicit rollback/recovery cleanup and correct tail reuse across hash-block boundaries. |
| 2 | Avoid interval-set construction when unlocking a range with no remaining overlapping owner; remove a captured lock-conflict predicate. | Actual native unlock, overlapping-owner reconciliation and descriptor-close coordination remain. |
| 2 | Cache the first SHM mapping and reuse an unchanged immutable header after checking duplicate copies/checksum; encode headers into stack storage. | Every header read still validates publication and corruption. |
| 2 | Pool dirty page buffers, mutate only uncaptured current versions, release obsolete versions, create undo spill names lazily. | Savepoint before-images are immutable; memory budgets and staged, failure-atomic migration to the spill file remain. |
| 2 | Copy page 1 without a public lease; append resident dirty spans directly; sort bounded stack/pooled page-number buffers. | Spilled data uses reusable scratch; buffers remain owned until synchronous consumption completes. |
| 3 | Retain clean/committed cache versions across matching reliable WAL snapshots; invalidate on changes, failures and dirty rollback. | Full snapshot identity includes salts, checksums, frame/page/change counts. Private unreliable indexes always invalidate at transaction boundaries. |
| 3 | Check database pathname identity at writer entry and before commit/spill; avoid repeated checks while staging private pages. | Replacement prevents persistent mutation with `ReadOnlyDatabaseMoved`; explicit `BeginWrite` still checks identity. |
| 3 | Unroll bounded varint encoding/decoding, specialize short values and short available spans. | Proven bounds before ref access, checked page-edge reads, exact output capacity, noncanonical inputs and truncated-input behavior. |
| Additional | Write page 1 only when it is dirty or the database size changes, following native `pagerWalFrames`. | Every WAL commit still publishes a new snapshot; growth/shrink updates the database header, and FULL still pads/syncs the actual last page. |
| Additional | Store LRU links directly in cache entries instead of separate general-purpose list nodes. | Same replacement order, skip pinned victims, deterministic retirement and cache-budget behavior. |

Cache snapshot validation received an additional regression during review: a read-only
private index can reconstruct the same empty WAL header before and after a transient writer
commits, checkpoints with TRUNCATE and disconnects. Those snapshots cannot establish cache
identity, so they do not retain pages between transactions. Reliable SHM readers retain the
optimization; live leases continue to see their original version.

## Original workload series

Every ratio is **managed median elapsed / native median elapsed**. Smaller is better;
1.00× is parity. Original reports remain unchanged. The table places the original baseline
beside the integrated implementation; runs happened separately on a shared development
machine, and the pager now uses four warmups instead of one. These are tracking results,
not precise percentages attributable to each individual optimization.

| Workload | Original slowdown | Current native | Current managed | Current slowdown |
| --- | ---: | ---: | ---: | ---: |
| 300 page-1 commits, NORMAL | 2.923× | 1.585 ms | 2.426 ms | **1.531×** |
| Same NORMAL batch plus TRUNCATE checkpoint | 2.477× | 1.865 ms | 2.843 ms | **1.524×** |
| 300 page-1 commits, FULL | 1.619× | 9.966 ms | 11.766 ms | **1.181×** |
| Same FULL batch plus TRUNCATE checkpoint | 1.527× | 9.058 ms | 11.837 ms | **1.307×** |
| 200,000 resident page pin/read/unpin operations | 7.622× | 0.673 ms | 2.074 ms | **3.080×** |
| One million immediate varint encode/decode pairs | 2.725× | 5.079 ms | 2.676 ms | **0.527×** |

Sources: current pager (`benchmarks/results/m3-pager-optimized.json`),
original pager (`benchmarks/results/m3-pager.json`),
current codec (`benchmarks/results/m1-codec-optimized.json`),
original codec (`benchmarks/results/m1-codec.json`). Pager batches use seven measured
samples; codec pairs use nine. Read order is native then managed; writes and codec pairs
alternate order. Raw samples and dispersion are retained. The native B-tree holds page 1
pinned, making the resident single-page comparison especially favorable to native.

The representative codec report separates encoding, decoding and immediate pairs. Current
decode slowdowns are **1.311×** for the original distribution, **1.713×** for mixed widths,
**3.200×** for packed serial-type headers and **2.136×** for exact-size page-edge spans.
All measured codec loops allocate zero bytes. The 0.527× immediate-pair result therefore
does not imply faster arbitrary parsing. See raw representative codec results (`benchmarks/results/m1-codec-optimized-representative.json`).

## Allocation and I/O evidence

The separate current storage diagnostic (`benchmarks/results/storage-investigation-optimized.json`)
uses a compiled copy of the final production source (`sourceRef=workspace`), four warmups,
nine rotating native-default/native-PSOW0/managed samples, and separate untimed VFS/allocation
counts. Its historical baseline (`benchmarks/results/storage-investigation-baseline.json`)
used the same sample schedule. Neither timing uses the counting VFS wrapper.

| Per 300 page-1 commits unless noted | Before | Current |
| --- | ---: | ---: |
| Allocated bytes per NORMAL transaction | 15,403 | 586 |
| Allocated bytes per FULL transaction | 15,459 | 642 |
| Resident cache-hit allocation, per read | 160 B | 24 B |
| Pathname identity probes | 900 | 600 |
| WAL page read calls / bytes | 299 / 1,224,704 | 0 / 0 |
| SHM lock attempts / unlocks | 901 / 901 | 901 / 901 |
| NORMAL WAL writes / bytes | 601 / 1,236,032 | 601 / 1,236,032 |
| FULL WAL writes / bytes | 1,201 / 2,472,032 | 1,201 / 2,472,032 |
| WAL sync calls, NORMAL / FULL | 1 / 301 | 1 / 301 |

Transaction allocation falls about **96%** and resident-read allocation **85%**. The pool
reuses owned buffers rather than charging allocation on every transaction. The counts show
why long collision-chain lookups cease to matter for an unchanged cached page. They also
show that lock acquisition and persistent write/sync work have not been removed. VFS counts
are not exact OS syscall counts where a VFS method performs more than one call.

This diagnostic measured NORMAL at **1.515×** versus default native and FULL at **1.324×**.
FULL was **1.139×** versus conservative native `psow=0`. Default native advertises powersafe
overwrite and writes 300 frames; both managed and conservative native write 600 frames.
Padding remains enabled in production. The native device-capability comparison is a separate
series, not a change to the managed configuration or a claim about actual device guarantees.

## Broader workloads and follow-up fixes

The new [pager workload suite](../../benchmarks/PumaDB.PagerWorkloads/README.md) exposed two
additional costs after the initial priority 1–3 integration. The
intermediate report (`benchmarks/results/pager-workloads-before-header-elision.json`)
is preserved so these findings remain reviewable:

- A leaf-only commit unnecessarily staged page 1, doubling NORMAL WAL bytes and adding
  another FULL frame before padding. Commit now refreshes page 1 only when dirty or when
  the database grows/shrinks. Native reader visibility, savepoint/spill behavior and size
  updates have dedicated regressions. Every NORMAL write case now matches native WAL bytes,
  as does every conservative native FULL comparison.
- Cycling through 16 hot pages bypassed the MRU-head shortcut and repeatedly invoked
  general-purpose linked-list bookkeeping. Intrusive cache-entry links reduced managed
  time from **6.076 to 2.530 ms** per 200,000 reads; slowdown went from **7.129× to 2.954×**.
  Removing separate list nodes also lowered miss allocation from **168 to 128 bytes**.

The final report (`benchmarks/results/pager-workloads.json`) uses four full warmups and
seven alternating pairs on separate files. Fixtures are 64 native-created empty table
leaves; mutations change an unused marker region. Native integrity and every marker are
checked outside timing, and the immutable fixture is hash-checked. Writes below are
foreground batches; raw, separately timed final TRUNCATE checkpoints are also recorded.

| Workload | Durability | Native reference | Current slowdown |
| --- | --- | --- | ---: |
| 200,000 reads cycling through 16 resident pages | Read | Default | **2.954×** |
| 8,192 cyclic reads, 64 pages / cache of 8 | Read | Default | **1.761×** |
| 64 transactions modifying 16 pages each | NORMAL | Default | **1.263×** |
| 300 single-leaf commits, growing WAL | NORMAL | Default | **1.541×** |
| 3,000 single-leaf commits, growing WAL | NORMAL | Default | **1.532×** |
| 64 transactions modifying 16 pages each | FULL | Default | **1.135×** |
| 300 single-leaf commits, growing WAL | FULL | Default | **1.375×** |
| 3,000 single-leaf commits, growing WAL | FULL | Default | **1.420×** |
| 64 transactions modifying 16 pages each | FULL | Conservative `psow=0` | **1.138×** |
| 300 single-leaf commits, growing WAL | FULL | Conservative `psow=0` | **1.164×** |
| 3,000 single-leaf commits, growing WAL | FULL | Conservative `psow=0` | **1.124×** |

“Miss” means an engine page-cache miss over a warm OS file cache. Managed writes use the
public copy/write API; native mutates its pager buffer in place. These are not SQL/B-tree
modification benchmarks. FULL native-default and conservative rows independently measure
the same managed configuration; their managed times can differ with shared-machine noise.

Each write case also has a **separate 128-transaction latency diagnostic** after growing
the WAL by the named batch size. For 3,000-preexisting-commit NORMAL, managed/native p50
slowdown is **1.533×** and p95 **1.263×**; FULL default is **1.715× / 1.686×**, and FULL
conservative **1.284× / 1.187×**. The report retains all raw samples and p50/p95/p99 values.
These diagnostics run native then managed, include per-transaction timing overhead and
native mutex boundaries, and exclude per-transaction P/Invoke. They are small local samples
subject to scheduling/storage noise, not percentiles inferred from batch medians or release
latency guarantees.

## Validation and reproduction

The Release build has **zero warnings/errors**; **253 tests pass**, with no skips. The 41
new cases cover native varint equivalence, randomized dirty/savepoint ownership, pinned page
versions, torn-commit cache cleanup, reliable/private snapshot invalidation, native schema
changes and WAL resets, moved files, occupied WAL tails across three hash blocks, header
validation, overlapping native locks, LRU eviction with pins, leaf-only native reader
visibility, and database growth/shrink header updates. Existing modeled fault matrices, 74 multi-page
histories and 15 real SIGKILL histories continue to pass. The local test report is
`tests/PumaDB.Tests/TestResults/performance-optimization-macos.trx`.

Run `bash tools/verify-local.sh all` for native source verification/build, the full suite and
recurring checks. `benchmark` builds and runs performance checks without tests; run timing
jobs serially with other builds/benchmarks idle. The new report names preserve M1/M3 history.
The diagnostic source-copy commands are in the
[storage investigation README](../../benchmarks/PumaDB.StorageInvestigation/README.md).
Native source archives and every extracted upstream file still verify unchanged.

Measurements use Apple M4 Max, macOS 26.6.2 arm64, local APFS, .NET SDK 10.0.401/runtime
10.0.12, Release/workstation GC, `DOTNET_TieredCompilation=0`, and Apple clang 21.0.0
`-O3 -DNDEBUG`. Native pager builds enable FTS4/FTS5/RTREE. These local checks do not qualify
other platforms, cold storage, power loss on physical devices, or complete SQL execution.

## Remaining opportunities

Public cache hits still allocate one 24-byte reference lease and perform atomic pin/dispose
operations. Future internal B-tree callers can use a carefully scoped nonescaping borrow
without weakening the public lifetime contract. Multi-page misses still allocate cache
metadata and perform managed/VFS work, and transactions still create small dictionaries and
immutable WAL frame headers. Optimize these only with representative evidence.

Independent short-varint parsing remains slower in these fixtures. Further inlining/code
layout work should use real B-tree record parsing once available, rather than selecting for
the immediate encode/decode pair alone. FULL commits remain dominated by native I/O and
sync; verified VFS device capabilities, vectored writes and retained mappings require their
own contracts and failure tests. SQL-level targets remain later milestone work.
