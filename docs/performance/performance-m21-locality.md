# M21.9–M21.10: RTREE locality and BLOB bookmark lookup

Two small changes are retained: compact RTREE cache entries and resident-page BLOB lookup. No callback dispatch, global cache, codec/SIMD path, default memory budget or WAL policy changes. The [source attribution](performance-m21-locality-attribution.md) records SQLite comparisons, rejected alternatives and future targets. This qualification is macOS only; final Windows/Ubuntu confirmation remains M21.12.

The matched baseline is the completed M21.6–M21.8 engine `b42250b6f5d52bb0b4df9c749603444bdcdf4957bd734018317d8fa95d3fa948`. The current frozen engine is `421d8466023c90096fb517127f85dcfe394236dfe43ca44c733a9792a0e90799`. Four engine source files change. The six original drivers, pinned SQLite 3.54.0 reference, fixtures, operation counts and warmups remain unchanged. Two reversed process orders retain both observations.

## Original 448 scenarios

Slowdown is managed median elapsed time / native SQLite median elapsed time. Counts are cumulative; both independent unrounded ratios must be strictly below the threshold.

| Threshold | Matched baseline | Current |
| --- | ---: | ---: |
| <1× | 77 | 78 |
| <1.2× | 163 | 163 |
| <1.6× | 260 | 263 |
| <2× | 339 | 337 |
| <5× | 441 | 441 |

The goals of 241 below 1.2× and 361 below 1.6× remain open: **78 and 98 additional net passes** are needed. Seven cases remain at or above 5× in at least one observation. This pass adds three <1.6× passes against its matched baseline, but loses two <2× passes. It does not claim a broad population speedup. Historical 72/156/259/339/441 counts from the previous session are not the simultaneously measured baseline above.

The [complete 448-case report](performance-m21-locality-full-scenarios.md) retains every absolute time, ratio and allocation. The [regression and threshold review](performance-m21-locality-review.md) preserves all primary flags, follow-ups, lost passes and scenario groups; follow-ups never replace these primary counts.

## Spatial reads and writes

The cache entry now carries its own LRU links instead of a separate `LinkedListNode`. Packed snapshots, decoded mutation ownership, leaf-first eviction and the existing conservative charge budget stay intact. Point lookup borrows one leaf span for the rowid search; column zero avoids a duplicate refresh. All 10 original spatial cases are below.

| Original RTREE identity | Before slowdown | Current slowdown | Managed-time change |
| --- | ---: | ---: | ---: |
| range / memory / one batch transaction | 1.723× / 1.770× | 1.659× / 1.700× | -3.3% / -3.3% |
| point / memory / one batch transaction | 1.877× / 1.971× | 1.862× / 1.872× | -3.3% / -3.6% |
| update / memory / one batch transaction | 0.673× / 0.693× | 0.651× / 0.651× | -1.7% / -4.4% |
| update-changing / memory / one batch transaction | 1.665× / 1.664× | 1.566× / 1.639× | -5.6% / -1.3% |
| insert / memory / one batch transaction | 1.797× / 1.759× | 1.746× / 1.730× | -0.9% / -1.3% |
| delete / memory / one batch transaction | 2.077× / 1.991× | 1.988× / 2.048× | -2.6% / +0.5% |
| wal-update-batch / WAL/NORMAL / one batch transaction | 1.656× / 1.611× | 1.588× / 1.596× | -2.3% / +0.2% |
| wal-update-commits / WAL/NORMAL / one commit per operation | 1.148× / 1.097× | 1.102× / 1.109× | -4.0% / -0.6% |
| wal-update-batch / WAL/FULL / one batch transaction | 1.592× / 1.607× | 1.544× / 1.614× | -2.6% / +0.6% |
| wal-update-commits / WAL/FULL / one commit per operation | 1.124× / 1.102× | 1.092× / 1.093× | -4.8% / -1.1% |

Primary range and point times improve about 3.3–3.6%. Unchanged updates and per-operation commits retain their fast paths. The earlier R1 pilot had larger point/unchanged-update gains; the table uses the full final population instead of selecting that pilot.

## Repeated BLOB opens and ownership

BLOB bookmark lookup previously copied every visited page and materialized every cell. It now searches resident cell pointers, parses the selected payload, and reuses the existing full content-version validation proof. Full freeblock/order/overlap validation, complete overflow-chain validation before writes, bounded ancestry, mutation refresh and rollback remain. No state is added to ordinary table/index cursor paths.

These supplemental consumers use identical native-created 512-byte WAL images and C# orchestration around both APIs. Each repeated phase opens, reads one byte and closes 2,048 handles. They are outside the original 448; their native client uses P/Invoke, whereas many original native throughput loops run in C. The following table uses the S3 candidate, whose engine bytes are identical to the final build.

| Consumer, 483-page cache | Before slowdown | Current slowdown | Managed-time change | Managed allocation before → current |
| --- | ---: | ---: | ---: | ---: |
| blob-local | 4.126× / 4.051× | 2.025× / 1.952× | -50.9% / -51.8% | 8,217,288 → 919,880 B |
| blob-overflow | 7.642× / 7.428× | 6.111× / 5.913× | -20.0% / -20.4% | 11,296,400 → 2,710,288 B |

Local payload allocation falls about 89%; overflow allocation falls about 76%. The existing timed 32-byte-write loop already retains an open BLOB handle, so it is a protection control, not the source of this repeated-open gain. One-page-cache, post-mutation and first-open observations are also retained.

**Cold limitation:** in the uninstrumented S3 histories, a fresh process’s first local BLOB open is 15.89/15.98 → 15.60/15.62 ms, while the first overflow BLOB open is 15.98/16.18 → 17.22/16.83 ms. This startup cost is kept explicit; it is not averaged into warmed throughput. Earlier S1/S2/S4/S5 variants and their unfavorable observations remain in the raw receipts.

Separate `JitInfo` observations attribute that overflow difference to compilation: baseline first-call elapsed/JIT time is 16.03/15.67 and 16.05/15.69 ms; current is 16.92/16.72 and 17.07/16.86 ms, with 58 → 60 compiled methods and no GC pause. Local first use compiles 57 → 56 methods and remains approximately unchanged. This explains a retained startup tradeoff; it does not make the cold penalty disappear. The extra overflow helper keeps cycle-set setup off the much more common local-payload path.

## Runtime history and common operations

All **28 common engine controls** were measured under both untiered and default runtime policies, and all **13 provider controls** under both policies. The initial untiered common set has no repeated >5% managed-time or ratio flags. The default set initially flags changed-rowid updates and FTS5 term reads; the complete confirmation has no repeated flag. Ordinary SQL paths do not enter either changed implementation. Original and confirmation observations are retained, including isolated slower runs.

The short default RTREE history initially showed substantial insertion/deletion penalties. An identical-R5-binary calibration also produced insertion +16.1/+4.6%, deletion +10.4/+14.9% and NORMAL-batch +46.9/+76.8% time changes. Disassembly captures Tier0, instrumented and Tier1 code in the relevant methods. A separate 30-warmup history, using the original ten fixtures and seven alternating samples, has no repeated >5% time or ratio flag. Its insertion ratios are 1.368/1.423×, deletion 1.945/1.895× and NORMAL per-operation commits 0.931/0.954×. The first deletion observation still rises 26.4%, so even this companion is not uniformly faster.

An attempted JIT-attribute variant is **rejected**: direct comparison with S3 failed to establish useful read gains and worsened some writes. The final source is restored byte-for-byte to S3, and its rebuilt Release DLL matches the fully tested and measured frozen engine. Longer warmups and identical-binary controls explain the runtime sensitivity; they never replace the original 448 or short default-history results. Default startup/PGO remains a future optimization target.

A final rerun of all 39 extensions in their original order reverses the earlier FTS5 term/phrase/prefix/indexed-prefix flags: managed changes become -18.0/-12.4%, -11.6/-6.5%, -10.9/-9.0% and -17.9/-12.3%. It introduces short-history RTREE point/update flags of +64.9/+31.8% and +36.0/+62.2%; identical baseline binaries had already produced +141/-0.5% and +78/-3.9% for those fixtures. Changing updates remain +12.5/+19.5% in the short confirmation versus +1.0/-1.2% sustained. These results limit the conclusion: no causal steady/common-path slowdown was established, but short default-runtime timing is still unstable and some observations are substantially worse. All are included in the qualification receipt.

Representative original common-control ratios are below. All 28 observations and later flags are in the review receipt (`benchmarks/results/m21-locality-qualification.json`).

| Common operation, untiered | Current slowdown | Managed-time change |
| --- | ---: | ---: |
| Prepared primary-key lookup | 1.150× / 1.147× | +0.7% / -2.6% |
| Prepare/finalize | 1.159× / 1.150× | -0.7% / -1.0% |
| Indexed update, same rowid | 1.119× / 1.114× | -0.7% / -0.6% |
| Indexed update, changed rowid | 1.233× / 1.228× | -1.6% / -0.3% |
| Single insert commits, NORMAL | 1.443× / 1.448× | +0.0% / -1.4% |
| Single insert commits, FULL | 1.185× / 1.132× | +0.6% / -2.3% |
| Scan execution | 0.724× / 0.712× | -7.4% / +0.5% |

Callback ownership is retained. All 14 API scenarios, single/multiple windows and first-operation/sustained histories are present in the [API history report](performance-m21-locality-api-history.md). The sustained scalar callback ratio flag (+16.7/+13.1%) accompanies +6.3/+3.7% managed time and unchanged allocation; it is retained without claiming a callback improvement. The first-operation native timer sometimes reports zero, so those ratios are unavailable rather than treated as fast results. Per-call context boxing was not the attributed bottleneck; no speculative dispatch or borrowed-register system was added.

Provider confirmations preserve the initial reused-point, NORMAL single-transaction and FULL-batch flags. The NORMAL transaction's default managed time initially rises 9.1/27.6%, then 0.3/15.8%; identical baseline binaries move the same case -10.1/-15.8%. Its untiered confirmations remain within 1% time change. FULL single-transaction ratio flags in confirmation accompany smaller 3.3/7.3% managed changes and do not repeat in the original comparison. Default memory-open timing also varies, and identical binaries reproduce a reused-point ratio flag. No consistent causal regression in a protected path was established; this is not a claim that all individual provider observations improved. No provider code or allocation policy changes.

## Capacity, cold queries and ownership

The separate cold 20,000-row RTREE query controls produce current ratios of 1.306/1.266× for point reads, 1.150/1.090× for range reads, 0.994/0.969× for full scans, 1.191/1.326× for broad `LIMIT 1`, and 1.354/1.491× for analyzed preparation. They include connection/query setup and are not the original throughput fixtures. Every row remains in the cold receipt (`benchmarks/results/m21-locality-rtree-cold-manifest.json`), including the preparation ratio increases and baseline timing variation.

The capacity ladder uses native-created 12,000-row, 512-byte-page trees. Only the existing RTREE allowance changes in scratch builds. These diagnostic timings include forced-GC observations between phases; budget instrumentation is separate from primary acceptance. Charged bytes below are at the held-reader phase, not the later mutation peak.

| Dimensions / allowance | Broad-scan slowdown | Rotating-point slowdown | Charged bytes | Retained managed heap |
| --- | ---: | ---: | ---: | ---: |
| 2 / current | 1.827× / 1.840× | 1.708× / 1.730× | 491,520 | 2,078,080 B |
| 2 / 2× | 1.166× / 1.201× | 1.761× / 1.764× | 560,000 | 2,203,128 B |
| 2 / 4× | 1.295× / 1.177× | 1.741× / 1.762× | 560,000 | 2,203,128 B |
| 5 / current | 1.563× / 1.603× | 2.157× / 2.045× | 380,800 | 1,874,632 B |
| 5 / 2× | 1.596× / 1.621× | 1.701× / 1.642× | 761,600 | 2,661,952 B |
| 5 / 4× | 0.910× / 0.914× | 1.317× / 1.251× | 1,454,720 | 3,990,424–3,990,448 B |

Larger capacity helps when it holds the working set; doubling the five-dimensional allowance still thrashes. Whole-process evictions, including mutation/rollback, are 5,262 → 923 → 0 for two dimensions and 15,379 → 13,949 → 2,639 for five. The original ten spatial fixtures evict no nodes. **No default is raised.** An explicit future RTREE budget is more promising than another decoded coordinate graph.

The undo lifetime ladder uses the same 1/2/4 MiB settings in the before/after managed builds. Current retained heap at nested savepoint is approximately 53.69–53.71 / 55.84 / 56.01 MB, versus 53.74 / 55.87 / 56.04 MB before; live private spill buffers are 32,768 B in each profile. This probe is not timed throughput, and SQLite has no equivalent undo-budget knob. It supports no speed claim for increasing the default. At disposal, pager/RTREE/undo/spill owners are zero and native allocator current usage is zero in native runs. Process heap/RSS includes runtime, harness and pools, so those process measures are not expected to be zero.

## Complete transfers, maintenance and tails

The original storage, maintenance and all 69 primitive cases remain in the full sweep. The [backup/rebuild companion](performance-m21-locality-maintenance.md) separately retains 18 complete operations, initialization, first/last Step, output pages and WAL length, including NORMAL, FULL and fullfsync. No checkpoint, conversion or terminal commit work is deferred. Backup and generated-transfer flags received isolated confirmations; no backup/transfer speedup is claimed for the BLOB change.

The original same-page NORMAL rebuild and differing-page FULL backup time flags do not repeat in the complete [maintenance confirmation](performance-m21-locality-maintenance-confirm.md). Its two new NORMAL backup ratio flags accompany mixed or faster managed times. The [identical-binary maintenance calibration](performance-m21-locality-maintenance-identical.md) has no repeated >5% flags. These follow-ups leave the first measurements and threshold losses intact.

Complete 4 MiB BLOB transfers use 64 KiB chunks. Ratios below compare corresponding managed/native percentiles, not the percentile of individual ratios. Seven samples make p95 and p99 the same maximum; these are screening tails, not a service-level latency estimate.

| Transfer | Before p50 slowdown | Current p50 slowdown | Before p95/p99 slowdown | Current p95/p99 slowdown |
| --- | ---: | ---: | ---: | ---: |
| Read | 1.549× / 1.543× | 1.466× / 1.381× | 1.482× / 1.558× | 1.518× / 1.387× |
| Write NORMAL | 1.663× / 1.664× | 1.717× / 1.412× | 1.481× / 1.554× | 1.724× / 1.263× |
| Write FULL | 1.689× / 1.709× | 1.775× / 1.396× | 1.470× / 1.448× | 1.771× / 1.429× |

Read and NORMAL-write managed medians rise in these complete-transfer observations (+4.7/+10.8% and +2.7/+9.9%) even where ratios fall, because native times also change. These are not advertised as transfer improvements. The separate [I/O runs](performance-m21-locality-coverage-io.md) preserve calls/bytes and GC pauses; full overflow validation still reads the chain before data access. The repeated-open gain does not remove that contract or make large transfer I/O equivalent to SQLite's lazy overflow access.

Before/after I/O work is identical: the read control performs 2,064 managed reads / 8,450,148 B versus SQLite's 1,089 / 4,329,508 B; NORMAL writes retain one sync and FULL two. This remaining validation/undo I/O cost is a future target subject to the same pre-write validation and failure contracts.

## Correctness and scope

| Suite | Passed | Existing exclusions |
| --- | ---: | --- |
| Engine Release | 5,257 | 12 platform skips; four explicit measurement fixtures not executed |
| Targeted Debug | 397 | None |
| SQLite parity, SqliteFast | 14,228 | 21 existing profile exclusions |
| Provider Release | 1,893 | 24 existing provider/profile exclusions |

There are no failures and no new skipped tests. Eleven new tests cover actual RTREE pressure with independent readers and native integrity, plus dense BLOB pages, active leases, eviction, splits, rollback and corrupted freeblocks/order/fragments. The full engine suite also covers moved files, WAL readmarks, short I/O, full disks, backup errors, partial BLOB failure, recursive callbacks, retained values and UTF-16. The provider’s original engine freeze remains intact; four source changes have explicit entries in its review ledger.

All test runs match the final frozen Release engine (Debug is separately hashed). The minimum observed free disk fraction during correctness qualification was **24.818%**, above the 20% reserve. No Windows or Linux iteration was performed.

Additional runtime, budget, tail-latency and regression-confirmation evidence is recorded in the qualification receipt (`benchmarks/results/m21-locality-qualification.json`) and the [review](performance-m21-locality-review.md).

## SQLite-compatible PSOW follow-up — 3 November 2026

This follow-up addresses items (7), generic shared-owner churn, and (8), native-default FULL WAL growth, from the subsequent slowdown review. The preceding M21 results remain historical. The new final engine SHA-256 is `732a82afb67f50afc363a8960bac94798463d8def9960d3869a5929c437f6c7b`; the comparison baseline is the preceding final engine, `421d8466023c90096fb517127f85dcfe394236dfe43ca44c733a9792a0e90799`. All raw report hashes, individual regressions, test receipts and source evidence are in the PSOW qualification receipt (`benchmarks/results/m21-psow-qualification.json`).

**Item (7): the production optimization already exists.** SQLite's `os_unix.c:unixLock` reuses a process's existing SHARED/RESERVED ownership without taking the pending-byte lock again. PumaDB's `MacFile.TryLockDatabaseShared` does the same, and `PagePager.AcquireDatabaseReadLock` already calls it. Fresh production shared-owner churn measures **1.870× / 1.731×**; generic byte-range churn measures **58.533× / 57.982×**. These are separate operations. A generic request for the pending byte must observe an external process holding that byte, even when this process already holds a database reader lock. `GenericPendingByteCannotReuseAnotherReadersDatabaseProof` verifies both outcomes. Replacing the generic operation with the database shortcut would duplicate the existing database benchmark and change the byte-range API's contract, without accelerating normal SQL reads. Neither operation nor benchmark identity is changed here.

**Item (8): native disk defaults now match SQLite's PSOW assumption.** The macOS, Linux and Windows VFS files report powersafe overwrite; custom VFS files remain conservative by default. Like `wal.c:sqlite3WalOpen`, PumaDB takes this capability from the **main database file**, omits repeated FULL commit frames when PSOW is enabled, and still performs the FULL sync before publication. Like `pager.c:setSectorSize`, it reduces the effective sector damage radius to 512 bytes, avoiding unnecessary neighbor preservation for small pages. This does not claim every WAL implementation detail is identical: the existing reuse of earlier sector-neighbor WAL images under conservative NORMAL remains.

`DatabaseOptions.Storage.PowerSafeOverwrite=false`, or `file:database.db?psow=0` with `Uri=true`, restores conservative sector protection. URI overrides also work for ATTACH and follow SQLite's boolean parsing rules, including numeric prefixes and 32-bit overflow. This is the same default **storage assumption** SQLite makes, not a hardware capability probe. FULL synchronization is retained under both policies. See the [API contract](../reference/api-contract.md).

The 13-case pager fixture retains its work counts, geometry, native library, warmups and timed loops. Its current driver explicitly sets managed PSOW off for the existing conservative series; the previous driver relied on the former managed default. Transparent diagnostic VFS wrappers now forward sector size and PSOW. The setup/metadata change is recorded rather than claiming the two pager drivers have identical hashes. Baseline/current pairs run serially in AB/BA order.

| Workload / run set | Before slowdown | Current slowdown | Managed-time change |
| --- | ---: | ---: | ---: |
| Pager, 300 FULL commits, default / initial | 1.244× / 1.397× | 1.115× / 1.149× | -21.6% / -16.4% |
| Pager, 300 FULL commits, default / confirmation | 1.470× / 1.335× | 1.118× / 1.124× | -19.9% / -9.2% |
| Pager, 3,000 FULL commits, default / initial | 1.275× / 1.374× | 1.128× / 0.288× | -18.3% / -13.2% |
| Pager, 3,000 FULL commits, default / confirmation | 1.388× / 1.331× | 1.033× / 1.151× | -14.2% / **+114.1%** |
| Pager, 3,000 FULL commits, PSOW off / initial | 1.096× / 1.128× | 1.111× / 1.132× | +1.4% / -0.5% |
| SQL single-insert FULL commits / untiered | 1.240× / 1.198× | 1.109× / 1.132× | -19.2% / -11.5% |
| SQL single-insert FULL commits / default runtime | 1.532× / 1.545× | 1.224× / 1.248× | -17.6% / -15.4% |

For 3,000 default FULL commits, PumaDB's WAL shrinks from **24,720,032 to 12,360,032 bytes**, matching SQLite. For 300 commits it shrinks from 2,472,032 to 1,236,032 bytes. The explicit PSOW-off controls retain conservative padding in both engines.

The 0.288× result is **not evidence of a 3.5× speed advantage**: that native batch's median rose to 403.11 ms while managed remained 116.14 ms. In the confirmation's second pair, both engines encountered long I/O times: native 249.15 ms and managed 286.81 ms. The ratio improved even though managed wall time more than doubled against its baseline. The storage-work reduction and SQL commit gains repeat; this policy change does not eliminate filesystem/sync-latency variability. All observations remain in the receipt.

All **28 common controls** under each of untiered and default runtime configurations, plus **15 VFS/basic-pager controls**, have no repeated >5% managed-time or ratio regression. This covers prepared point reads, NORMAL/FULL writes, seven indexed-update cases, scans, joins, aggregation, sorting, FTS and RTREE. It is not a claim that every observation is faster: the untiered NORMAL batch has a one-run +24.2% time increase, and the default changed-rowid update has a one-run +17.1% increase.

One pager confirmation flags cached four-byte copies at +6.6%/+5.4%, whereas the initial comparison is +0.1%/-0.6%. A further control using the **identical original pager driver** for both engines measures +0.1%/+5.5%, without a repeated flag. The cached read implementation is unchanged. These residual observations are retained; no universal read-speed improvement is claimed. That old driver also emits write rows, which are explicitly excluded from this read-only control because its conservative setup no longer selects PSOW off in the current engine.

The targeted measurements cover 56 original identities under the untiered runtime, with 28 common controls also checked under the default runtime. **The full 448 were not rerun**, and their previous aggregate counts are not updated from these partial observations. Testing and measurements were on macOS; the matching Linux/Windows capability defaults have not received a new remote qualification in this follow-up.

| Correctness check | Result |
| --- | --- |
| Final engine Release | 5,299 passed; 12 existing platform skips and four explicit measurement fixtures unexecuted |
| Final PSOW / URI / sector focus | 62 passed |
| Final-source Debug storage / WAL / process locks | 264 passed; four existing skips |
| SQLite fast parity plus WAL crash encoding | 14,240 passed; 21 existing exclusions |
| Provider | 1,893 unique tests passing after inventory correction; 24 existing exclusions |

The 42 added cases cover native WAL-length and recovery parity at 512/1,024/4,096-byte page sizes, NORMAL/FULL, default/on/off policies, URI values, ATTACH isolation, modeled power loss, sync errors and main-file versus WAL-file capabilities. Existing whole-sector-damage and independent-process-lock tests remain. The initial new assertions were corrected to allow the already-existing conservative NORMAL sector-image reuse; native recovery and integrity still verify those cases. The provider's initial sole failure was its source-inventory guard: the intended changes were added to the review ledger, all three inventory tests then passed, and static verification still checks all 448 identities. No new tests are skipped.

The broad parity/crash run used the preceding PSOW candidate (`cc4b7056…`), before the final URI numeric-overflow parsing correction. The final full engine, focused checks, Debug storage checks and provider behavior run cover the final source; this provenance distinction is retained in the receipt. Free space at completion is **24.805%**, above the 20% reserve.
