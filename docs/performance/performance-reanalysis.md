# Sequential M1–M7 performance reanalysis

This is the completed first audit. The user's subsequent approximately 1.2× target
is active in [performance-target12.md](performance-target12.md); the historical
gates below do not establish that stricter target has been achieved.

Requested 2026-10-14. Work stays on local macOS arm64 and follows the milestone
order. A later layer is not investigated or optimized until the active layer's
identified slowdown causes have been addressed and its correctness/performance
checks reviewed. Native SQLite remains the pinned, unmodified 3.54.0 reference.

## Progress and gate

| Milestone | State | Evidence |
| --- | --- | --- |
| M1: values, codecs, memory ownership | Passed | Measured avoidable costs fixed; 634 tests pass; residual ratios and future targets documented below. |
| M2: VFS | Passed | Redundant lock syscalls and shared-owner allocation removed; 640 tests pass; generic-range residual documented below. |
| M3: pager/WAL | Passed | Cache/undo/WAL/checksum fixes verified; 676 tests pass; measured residuals and native timing variation documented below. |
| M4: B-trees | Passed | Leaf/read/index fixes verified; 706 tests pass; residual ownership and structural targets documented below. |
| M5: parser/semantics | Passed | Tokenizer/parser/semantic and narrow prepare-boundary fixes verified; 810 tests pass; all 20 paired profiles reported below. |
| M6: VM/API | Passed | Execution/API/read-materialization fixes verified; 841 full-suite tests and 18 final VM checks pass; all seven paired profiles improve. |
| M7: schema/DML/maintenance | Passed | Mutation/FK/schema/ownership fixes verified; 914 tests pass; final paired reports, residual costs and recovery checks documented below. |

The gate records concrete causes, their fixes, tests, and matched before/after
measurements. Residual slowdown ratios and unmeasured hypotheses are reported
explicitly. As clarified by the user, advancing requires fixing the measured,
avoidable overhead and documenting residual ratios and future targets; it does
not require every ratio to reach 1.0×. A favorable microbenchmark does not establish
SQL parity. Existing milestone implementation checkmarks do not imply completion
of this reanalysis. All M1–M7 gates passed in sequence after their final
measurements and tests. M8 has not been started as part of this audit.

## M1 source comparison and findings

| Area | SQLite original | Initial C# cost | Work under validation |
| --- | --- | --- | --- |
| Varints | `util.c` `sqlite3GetVarint`, `sqlite3PutVarint`; one-byte macro paths | Short complete values enter general page-edge decoding; masked and widened bytes in the long path. | Rejected general-codec candidates after short-value gains traded off against wide/mixed-value regressions, and a guarded-layout candidate regressed exact page-edge inputs. Retained the original general codec and added the proven one-byte fast path inside record parsing instead. |
| Record encoding | `vdbe.c` `OP_MakeRecord` caches serial types in `Mem.uTemp`; known-width integer writes | Separate encoding scan; serial types/lengths recomputed; generic byte loops; copies of 40-byte cells. | Fuse encoding validation with sizing, cache types in bounded stack/pool scratch, use references and known-width integer operations. |
| Record decoding | `vdbeaux.c` `sqlite3VdbeRecordUnpack`/`sqlite3VdbeSerialGet` | Header varints parsed twice; generic signed-integer loops. | Parse serial types once; direct fixed-width reads; preserve owned returned values and corruption checks. |
| Text/value ownership | `vdbemem.c`, `utf.c`; mutable `Mem` carries buffer capacity and logical length | UTF-8 strings copied twice; owned immutable snapshots cloned; converted text copied to trim capacity. | Adopt private encoded arrays, share only immutable owned storage, retain one converted buffer plus its logical length. Borrowed inputs still detach on owned copy. |
| Numeric affinity | `vdbe.c` `applyNumericAffinity`, `alsoAnInt`, `computeNumericType` | Unused integer parses/transcodes; duplicate exact-integer checks; UTF-8 shares a stackalloc/try-finally slow method. | Mirror guarded integer conversion, exact small-integer path and separate UTF-16 slow path; preserve malformed input and numeric boundary semantics. |
| Text conversion | `utf.c` `sqlite3VdbeMemTranslate`, `READ_UTF8`/write macros | Repeated encoding dispatch, span extraction/slicing and output checks per character. | Select endianness outside loops; use explicit capacity/bounds proofs and inline common UTF-8 decoding. |
| Declared affinity | `build.c` `sqlite3AffinityType` | Multiple substring scans at every input byte. | Rolling folded-byte word matching with native precedence. |
| Mixed storage classes | `vdbeaux.c` `sqlite3MemCompare` branches on native storage flags | `StorageClass.CompareTo` selects `Enum.CompareTo(object)` and boxes values on cross-class comparisons. | Compare the underlying byte ordinals, preserving numeric cross-type comparison, collation and NULL ordering. |
| Buffer accounting and cleanup | `malloc.c` `sqlite3DbMallocRawNN`/`sqlite3DbFree`; `vdbemem.c` `sqlite3VdbeMemRelease` | Exact pool buckets still call `ResourceBudget.Acquire(0)`; a throwing custom pool return could bypass budget release on failed rent. | Return immediately for zero-byte reservations; put failed-rent budget release in `finally`. These have accounting tests but no paired timing attribution. |

Result/error constants and limit definitions do not introduce measured hot-loop
work. Fixed-width signed endian helpers now use .NET intrinsics instead of byte
loops for SQLite's 1/2/3/4/6/8-byte record integers. Built-in collation
semantics follow native ASCII/NUL rules; BINARY uses `SequenceCompareTo`.
Scratch/lease budget accounting, pin ownership and buffer clearing require their
contracts to remain intact; no bottleneck attribution is made without measurement.

The comparisons above map to [RecordCodec.cs](../../src/PumaDB/Core/RecordCodec.cs),
[BinaryCodec.cs](../../src/PumaDB/Core/BinaryCodec.cs),
[SqlValue.cs](../../src/PumaDB/Values/SqlValue.cs),
[SqliteNumeric.cs](../../src/PumaDB/Values/SqliteNumeric.cs),
[SqliteText.cs](../../src/PumaDB/Values/SqliteText.cs),
[SqliteAffinity.cs](../../src/PumaDB/Values/SqliteAffinity.cs), and
[the memory helpers](../../src/PumaDB/Memory). The original functions are preserved
in [the pinned source tree](../../vendor/sqlite/source/src) and
[the amalgamation](../../vendor/sqlite/amalgamation/sqlite3.c).

## Measurement controls

Runs use local macOS 26.6.2 arm64, .NET 10.0.12, Release,
`DOTNET_TieredCompilation=0`, one thread, three or four warmups
followed by alternating native/managed repetitions. Timing runs are serial, with
builds/tests idle. Every result is checked. Ratios are managed median/native median.
The record/value runners record the actual loaded production assembly hash.

The original verified M1–M7 assembly is retained in
`artifacts/performance/m1-before/` (ignored build output), so both revisions can run
the same new harness and native helper. Its SHA-256 is
`986f789c60599e07268db3f2f57bfe0070174ccaac7ea72f30e289bc5dbc4986`.
The new record helper uses actual native `OP_MakeRecord` and record unpacking,
including explicitly owned copies. Untimed checks compare complete records/values.
The `owned-records-v2` fixture retains all native text/blob copies until the
complete decoded row has been consumed, matching the simultaneous lifetime of the
managed owned fields. Native encoding includes VDBE dispatch plus copying the
reusable record buffer into an independent allocation. Native decoding knows the
fixture's column count, whereas managed decoding discovers it and validates input
bounds. These are public owned-codec comparisons, not native SQLite's usual
ephemeral-value execution path.

Timed record checks consume lengths, numeric values and selected bytes: inspection
found that a full-byte checksum vectorized only in the C helper, obscuring codec
cost. The benchmark does not charge that unrelated scalar/vector checksum difference
to the engine. Native compiler barriers retain the owned copies.

The record/value/comparison reports below contain seven measured pairs per job,
raw sample ranges, allocation counts and the actual managed assembly hash. The
before and after native medians can vary between runs, so the tables include
managed times as well as native slowdown ratios. Historical M1–M7 delivery reports
remain unchanged. The final M1 measured assembly SHA-256 is
`6d302047e654077b0f21b912b34d40eaa0382a358d6968a413c25f40dae04ba3`.

## M1 general varint controls

The production general varint implementation is unchanged after rejecting the
candidate tradeoffs. These results are controls, not attributed codec speedups.
Each representative batch processes two million values; its three arms rotate
native, checked managed and the optional validated-fixture diagnostic. The table
uses checked managed results. The checked managed codec allocates zero bytes per batch.
Source data: before (`benchmarks/results/reanalysis-m1-before-representative.json`)
and after (`benchmarks/results/reanalysis-m1-after-representative.json`).

| Fixture / operation | Managed ms before → after | Slowdown before → after | After managed sample range, ms |
| --- | ---: | ---: | ---: |
| 6–7-byte values, encode | 3.996 → 4.012 | 0.497× → 0.497× | 3.991–4.056 |
| 6–7-byte values, decode | 3.117 → 3.241 | 1.375× → 1.443× | 3.227–3.395 |
| 6–7-byte values, encode/decode | 5.059 → 5.047 | 0.485× → 0.432× | 5.034–5.056 |
| Mixed 1–9-byte values, encode | 3.918 → 4.164 | 0.712× → 0.735× | 3.914–4.562 |
| Mixed 1–9-byte values, decode | 2.718 → 2.956 | 1.648× → 1.774× | 2.726–2.988 |
| Mixed 1–9-byte values, encode/decode | 3.806 → 3.927 | 0.531× → 0.576× | 3.749–4.120 |
| Packed serial headers, encode | 1.687 → 1.692 | 1.562× → 1.544× | 1.690–1.698 |
| Packed serial headers, decode | 1.955 → 1.899 | 3.113× → 3.056× | 1.884–2.026 |
| Packed serial headers, encode/decode | 1.690 → 1.861 | 1.606× → 1.825× | 1.687–2.099 |
| Exact page-edge spans, encode | 4.128 → 4.015 | 0.710× → 0.705× | 3.997–4.490 |
| Exact page-edge spans, decode | 3.027 → 3.439 | 2.014× → 2.306× | 3.118–3.480 |
| Exact page-edge spans, encode/decode | 3.864 → 3.761 | 0.606× → 0.582× | 3.721–3.882 |

The original one-million-operation immediate encode/decode batch changed from
0.521× to 0.532× (before (`benchmarks/results/reanalysis-m1-before.json`),
after (`benchmarks/results/reanalysis-m1-after.json`)). The controls vary in both
directions; for example, exact-span decode changes from 2.014× to 2.306× despite
unchanged codec source. This variation may involve run conditions and generated
caller code; it is not evidence that a retained decoder edit improved or regressed
that workload. Generalizing the immediate-pair result to independent parsing
would conceal the slower packed-header and exact-span results.

A separate diagnostic validates fixture positions before timing and removes only
host array/slicing checks; it still calls the unchanged bounded production codec.
For final mixed-width decode its ratio is 1.495× versus 1.774× in the checked
fixture, while packed-header decode is 3.238× versus 3.056×. This identifies a
caller contribution in some fixtures but does not explain the remaining gap or
support removing production bounds checks. The proven record-specific fast path
handles single-byte serial types directly, so its gains appear in the full record
measurements rather than in these general-varint controls.

## M1 record measurements

Each repeat processes 100,000 records. Allocated bytes per record are unchanged:
the improvements remove repeated work while keeping the public owning return
types. Source data: before (`benchmarks/results/reanalysis-m1-before-records.json`)
and after (`benchmarks/results/reanalysis-m1-after-records.json`).

| Owned record workload | Managed ms before → after | Slowdown before → after | Allocated bytes/record |
| --- | ---: | ---: | ---: |
| Numeric row, encode | 5.461 → 3.506 | 1.417× → 0.837× | 64 |
| Numeric row, decode | 4.556 → 2.960 | 1.366× → 0.983× | 264 |
| Text/blob row, encode | 3.817 → 2.543 | 0.927× → 0.601× | 80 |
| Text/blob row, decode | 4.452 → 3.983 | 0.583× → 0.539× | 312 |
| 143-column row, encode | 76.612 → 21.300 | 5.547× → 1.494× | 360 |
| 143-column row, decode | 68.167 → 38.820 | 1.691× → 0.970× | 5,968 |

The wide fixture contains 140 NULLs, text, a blob and an integer. Its encode
improvement follows the serial-type cache, reference access and NULL fast paths.
It still costs 1.494× this native baseline. Wide decode still allocates 596.8 MB
per 100,000-row repeat and caused 499 generation-zero collections across seven
measured managed batches. The favorable owned decode ratio therefore does not
justify ignoring materialization costs or extrapolating to SQLite's borrowed
record access.

## M1 value and comparison measurements

Value jobs execute 200,000 operations per repeat. Source data:
before (`benchmarks/results/reanalysis-m1-before-values.json`) and
after (`benchmarks/results/reanalysis-m1-after-values.json`). Integer and decimal
affinity use short repeated numeric strings; transcoding uses one mixed
ASCII/Unicode string. These are bounded fixtures, not a distribution of SQL data.

| Workload | Managed ms before → after | Slowdown before → after | Allocated bytes/op before → after |
| --- | ---: | ---: | ---: |
| Decimal affinity, UTF-8 | 6.074 → 3.581 | 2.834× → 1.692× | 0 → 0 |
| Decimal affinity, UTF-16LE | 12.550 → 5.077 | 4.687× → 1.948× | 112 → 0 |
| Integer affinity, UTF-8 | 4.774 → 2.770 | 2.398× → 1.391× | 0 → 0 |
| Integer affinity, UTF-16LE | 9.837 → 3.666 | 4.162× → 1.587× | 88 → 0 |
| UTF-8 → UTF-16LE | 22.049 → 8.804 | 4.557× → 1.823× | 288 → 152 |
| UTF-16LE → UTF-8 | 19.531 → 10.389 | 4.210× → 2.245× | 336 → 248 |
| Declared type affinity | 33.202 → 5.654 | 5.800× → 0.975× | 0 → 0 |

The mixed-class comparison fixture repeats all 49 ordered pairs of seven values
for 980,000 comparisons per batch. Removing enum boxing reduced allocation from
34,560,000 bytes to zero per batch and generation-zero collections from 41 to zero
across its seven measured batches. Managed median time fell from 6.290 to 3.209 ms;
the native slowdown ratio fell from **4.212× to 2.157×**. The native median changed
from 1.493 to 1.488 ms between runs; neither this drift nor the remaining ratio is
assigned to an unmeasured cause. See before (`benchmarks/results/reanalysis-m1-before-comparisons.json`)
and after (`benchmarks/results/reanalysis-m1-after-comparisons.json`).

Two managed-only ownership diagnostics in the value reports deliberately have no
native slowdown ratio:

| Operation, 200,000 repeats | Managed ms before → after | Allocated bytes/op before → after |
| --- | ---: | ---: |
| Construct owned UTF-8 from a string | 2.809 → 2.051 | 112 → 56 |
| Snapshot an already-owned immutable value | 0.902 → 0.133 | 56 → 0 |

Construction now keeps the newly encoded private array; repeated snapshots share
immutable owned storage. Snapshots of borrowed buffers still copy. Integer-to-text
formatting additionally uses `Utf8Formatter` and a small stack buffer instead of
an intermediate UTF-16 string; its native-equivalence and allocation tests pass,
but no separate native timing ratio was collected.

## M1 validation and remaining targets

The full Release test suite passed **634 tests** for the M1 changes. Added
coverage checks native numeric affinity/cast/arithmetic around integer boundaries
and embedded NUL/malformed input in all three database encodings; owned and borrowed
snapshot isolation; text conversion logical lengths and metadata; mixed storage
class ordering without allocation; declared-affinity precedence; and record
scratch/header boundaries, malformed serial types, limit errors and pool reuse.
Signed integer codecs retain the existing extreme-value tests for all native
widths. Memory tests cover zero-byte accounting and cleanup when a custom pool's
return operation throws. Performance checks validate results/checksums outside the
timed comparison where applicable. An additional targeted varint/record run passed
32 tests during final candidate selection. The general varint codec was restored
and the final reports refreshed before closing M1.

The following targets remain explicit; they do not represent unfinished obvious
fixes proven by these measurements:

| Target | Evidence and scope | Required next evidence |
| --- | --- | --- |
| General varint code shape | One-byte-first, split-method and XOR-continuation candidates did not improve the full fixture set consistently. The original implementation remains in production. | Inspect generated code and test mixed widths, packed headers and exact page edges together; retain a change only when the workload tradeoff is justified. The record-specific one-byte path already avoids a general decoder call for common serial types. |
| Reusable record destinations and borrowed field views | Owned wide decode allocates 5,968 bytes/row; native `Mem` and `OP_Column` can reuse registers and reference record bytes. Public owning APIs must preserve isolation. | Design internal lifetime-safe APIs and benchmark them with actual consumers before changing ownership. Integration belongs to later layers when their audit gate opens. |
| Remaining wide-record encode overhead | The fixture improved to 1.494× but still uses stack/pool serial scratch and immutable value reads, unlike native `Mem.uTemp`. | Profile or inspect generated code with narrow and wide records; determine whether scratch access, argument layout or branches dominate before adding specialization. |
| Remaining numeric conversion cost | Affinity remains 1.391×–1.948× on the measured strings after redundant scans/transcodes are removed. | Broader lengths, exponent/range distributions and generated-code or sampling evidence; no percentage is currently attributed to parser, dispatch or bounds checks. |
| Text conversion capacity and character throughput | Conversion remains 1.823×/2.245×; the owned result retains one capacity-sized buffer rather than allocating a trimmed second copy. | Compare output-size prepasses, ASCII runs and bounded vector paths on mixed, malformed and short inputs. Measure retained capacity as well as time; general .NET Unicode behavior must not replace SQLite's permissive rules. |
| Remaining scalar comparison overhead | Boxing is eliminated; the scalar fixture remains 2.157× with public immutable-value arguments and checked managed array access. | Isolate argument passing, storage dispatch and collation costs; a by-reference API or specialization is a hypothesis until measured. |
| Scratch, pool and pin overhead | Source inspection finds wrapper objects, atomic budget/pin accounting and clearing, but no paired M1 benchmark attributes an observed slowdown to them. | Measure representative lease sizes/lifetimes while retaining limits, clearing and exactly-once release. Do not remove these guarantees based on source inspection alone. |

The current fixes establish primitive improvements and eliminate measured avoidable
allocations. Their effect on end-to-end SQL performance will be measured only when
the sequential audit reaches the relevant later milestones.

## M2 source comparison and fixes

The M2 audit compares [MacOsVfs.cs](../../src/PumaDB/Platform/MacOsVfs.cs),
[MacOsNative.cs](../../src/PumaDB/Platform/MacOsNative.cs) and the
[generic range-lock contract](../../src/PumaDB/Platform/IVfs.cs) with
[SQLite's `os_unix.c`](../../vendor/sqlite/source/src/os_unix.c). Native comparisons
use SQLite's actual `unix-posix` VFS rather than a surrogate POSIX loop.

| Area | SQLite original | Initial C# cost or defect | Resolution |
| --- | --- | --- | --- |
| Already-held locks | `unixLock` returns immediately when the connection already holds its requested state. | Every repeated `TryLock` invoked `fcntl` and rewrote the owner's range records. | After conflict checks, return when this owner already has a containing range of the same type. Exact type matching preserves downgrade requests. |
| Shared lock acquisition | `unixLock` uses inode shared counts; `unixShmLock` acquires a kernel lock only for the first shared owner. | Another managed owner's existing shared coverage still caused a redundant kernel lock. | Reuse a fully covering shared range and register the new owner's range. |
| Shared unlock | `unixShmLock` retains the process lock while another shared owner remains. | Shared-owner release built a `SortedSet` of interval endpoints and reapplied a read lock even when another owner covered the whole range. | Return from reconciliation for complete remaining shared coverage. Partial coverage still uses interval reconciliation. |
| Path identity | `fileHasMoved` checks the live inode using retained `unixFile.zPath`. | Re-encoding the canonical managed pathname on each identity check. | Cache its NUL-terminated UTF-8 representation once per inode entry; perform the live native identity check on every call. |
| File descriptors | Native POSIX code accepts every nonnegative descriptor. | The previous safe-handle base treated descriptor zero as invalid. | Use `SafeHandle` with only `-1` invalid, so a file opened after stdin closes is still owned and closed correctly. This is a correctness fix, not a timed speedup. |
| Positional I/O and file size | `unixRead`, `unixWrite`, `unixFileSize` call positional I/O or `fstat`. | No large measured overhead in the matching warm-file fixture. | Keep full-write handling, zero-filled short reads, interruption handling and live size queries. |

The lock optimizations preserve the generic contract that a request replaces this
owner's locks only within the specified range. A contained same-type request leaves
the same union of owned bytes; a type change still reaches the kernel. A covering
shared owner cannot overlap a recorded exclusive owner because conflict checking
precedes reuse. File descriptors remain deferred while another owner holds any
lock, so closing one handle cannot accidentally drop the process's other POSIX
locks. Unowned unlock requests still issue the kernel operation: an earlier failed
unlock can leave kernel state after the managed range was removed. Further elision
would require explicit failure-state tracking.

## M2 measurements

Source data: before (`benchmarks/results/reanalysis-m2-before.json`) and
after (`benchmarks/results/reanalysis-m2-after.json`). Both use the same native
helper and library; reports record their SHA-256 values. The managed before image
is the final M1 assembly, and the measured M2 assembly is
`867bf170fb7eaa7169c3ed53a65e4023e319c71ffc6ba6ccbc8044f1ef078e1a`.

The fixture is a warm 16-page file with 4,096-byte pages and one thread. It uses
three warmups and seven alternating native/managed pairs. Open, close, lock setup
and complete-file validation are excluded; each side consumes the same deterministic
read/write result inside the timed loop. Identity uses an unchanged canonical
Unicode pathname containing 208 UTF-8 bytes. No fsync, WAL work, cache misses,
contention or simultaneous native/managed access to one inode is included.

| Workload | Operations/repeat | Managed ms before → after | Slowdown before → after | Allocated bytes/op before → after |
| --- | ---: | ---: | ---: | ---: |
| Warm 4 KiB positional read | 20,000 | 5.688 → 5.625 | 0.999× → 1.001× | 0 → 0 |
| Warm 4 KiB positional write | 20,000 | 10.475 → 10.392 | 1.021× → 1.024× | 0 → 0 |
| File length | 20,000 | 4.460 → 4.414 | 1.079× → 1.071× | 0 → 0 |
| Acquire/release first shared owner | 20,000 | 19.680 → 19.771 | 1.080× → 1.092× | 0 → 0 |
| Reacquire already-held shared lock | 2,000,000 | 477.693 → 15.292 | 267.522× → 8.411× | 0 → 0 |
| Repeatedly add/remove a second shared owner | 20,000 | 21.125 → 10.157 | 121.964× → 59.847× | 216 → 0 |
| Live canonical-path identity check | 20,000 | 47.537 → 46.573 | 1.026× → 1.006× | 0 → 0 |

The two large improvements have a concrete source-level cause: redundant kernel
lock operations were removed, and complete shared coverage no longer builds an
interval set. Shared-owner churn drops from 4.32 MB allocated per repeat to zero.
After-change managed sample ranges are 15.145–16.237 ms for two million already-held
requests and 10.109–10.358 ms for 20,000 owner-churn cycles. The former is about
7.65 ns/request versus 0.91 ns/request natively, so its 8.411× ratio should be read
alongside the absolute cost.

The remaining 59.847× owner-churn ratio reflects a known interface difference.
SQLite's higher-level `xLock(SHARED)` can skip the complete pending-byte protocol
when its inode already has a shared owner. The managed generic byte-range sequence
still acquires and releases the pending-byte read lock, requiring two syscalls per
cycle even though shared-range acquisition/release are now reused. Treating those
generic requests as no-ops would violate their byte-range contract. This remaining
protocol difference is documented for an explicit API design change, rather than
hidden by narrowing the benchmark to just the shared-range calls.

Warm I/O remains close to native in this fixture; unchanged paths fluctuate
slightly between runs. The identity improvement is small and is not a justification
to cache the result of the live inode check. These VFS ratios do not measure durable
commit latency or end-to-end SQL performance.

## M2 validation and remaining targets

The focused VFS/lock run passed **50 tests**. The full Release suite then passed
**640 tests**, with **zero build warnings**. Process tests verify that borrowed
shared coverage blocks an external exclusive owner until its final release,
including partial coverage and contained requests. Other tests check partial
exclusive-to-shared downgrade and upgrade, live Unicode-path replacement detection,
descriptor-zero validity, deferred descriptor closes, I/O errors and lock
interoperability. The complete before/after benchmark fixtures and checksums pass.

| Future target | Evidence and boundary | Required next evidence |
| --- | --- | --- |
| Higher-level shared database-lock operation | Owner churn retains two pending-byte syscalls; SQLite can omit them using inode-level lock state. | Design a separate database-lock protocol API or explicit scoped operation, then prove its behavior for external pending/exclusive owners, upgrades, failures and deferred closes. Preserve generic byte-range semantics. |
| Already-held lock fast path | The syscall is gone; 8.411× remains at roughly 7.65 ns/request, with registry synchronization, range checks and interface dispatch still present. | Profile or inspect generated code and test thread/owner contention before changing synchronization or adding handle-local state. No fraction of the residual is currently attributed to an individual check. |
| Range metadata and partial reconciliation | Whole-range shared reuse avoids all allocations in the churn fixture; partial-overlap reconciliation still needs interval handling. | Add representative partial-range/owner distributions before selecting an interval representation or cache. Current range and failure semantics remain required. |
| Other VFS workloads | Warm read/write ratios are near parity; the fixture excludes sync, faults during lock transitions, cold I/O and contention timing. | Measure those workloads under their matching contracts before attributing later engine slowdowns to native interop or the OS adapter. |

M2's measured avoidable overhead is resolved and its residuals are documented.
The sequential gate passed before the M3 pager/WAL audit began.

## M3 source comparison and fixes

M3 compares [PageCache.cs](../../src/PumaDB/Storage/PageCache.cs),
[PagePager.cs](../../src/PumaDB/Storage/PagePager.cs),
[UndoStore.cs](../../src/PumaDB/Storage/UndoStore.cs),
[WalLog.cs](../../src/PumaDB/Storage/WalLog.cs) and
[WalFormat.cs](../../src/PumaDB/Storage/WalFormat.cs) with the pinned native
[`pcache1.c`](../../vendor/sqlite/source/src/pcache1.c),
[`pager.c`](../../vendor/sqlite/source/src/pager.c),
[`wal.c`](../../vendor/sqlite/source/src/wal.c) and
[`os_unix.c`](../../vendor/sqlite/source/src/os_unix.c).

| Area | SQLite original | Initial C# cost | Resolution |
| --- | --- | --- | --- |
| Cache eviction | `pcache1FetchStage2` recycles an unpinned page allocation. | Every miss retired an entry and allocated a new cache entry and buffer owner, although the bytes came from a pool. | Reuse the unpinned entry and buffer, changing the page key only after removal from the old lookup. Keep its budget charge; discard failed loads before publication. |
| Cache access and publication | Native page headers retain the page buffer; commit leaves current cached contents in place. | Reconstructed memory views, a larger hit method and recopying already-current pages at commit. | Cache the immutable memory view, separate the miss path, and retain an already-current committed page. Page 1 still refreshes its commit-time header changes. |
| Pin retirement | Native page reference counts protect reused storage. | A delayed release could observe retirement after another pin was acquired. | Recheck the current pin count after observing retirement, preserving the repinned version until its final lease releases. This is a correctness fix alongside recycling. |
| Transaction bookkeeping | Native `Pager` retains reusable transaction structures while ending private write state. | New `UndoStore` and bookkeeping containers for each write transaction; savepoint searches allocated predicate closures. | Reuse an empty store, return private page buffers and spill files at every transaction boundary, discard oversized bookkeeping, search savepoint names directly, and return immediately when restoring an empty store to an empty snapshot. A failed reset does not enter the reuse slot. |
| Writer/checkpoint headers | Native `Wal.hdr` updates its private fields in place and copies a header at snapshot/publication boundaries. | Immutable header objects allocated for frame-by-frame checksum and count updates; recovery created an object for each committed frame. | Use a reusable private write-state object; materialize immutable headers at savepoints/publication, and accumulate recovery state in locals before returning one result. |
| Savepoint restore | `sqlite3WalSavepointUndo` checks whether the frame position changed before cleanup. | Restoring an unchanged frame position still cleaned index mappings and truncated the WAL. | Skip cleanup only when the frame position and on-disk tail are known unchanged. Mark the tail uncertain before writes and keep that flag across failed cleanup retries. |
| WAL restart durability | `unixSync` clears `UNIXFILE_DIRSYNC` after the directory entry is synchronized. | Repeated directory synchronization on WAL header restarts within one open file lifetime. | Synchronize the directory until one successful sync for this open WAL; still synchronize every rewritten WAL header in NORMAL and FULL. A failed directory sync is retried. |
| WAL checksums | `walChecksumBytes` selects byte order before the loop and unrolls native-order 64-byte groups. | Byte-order selection and bounded span slicing inside each word-pair iteration. | Validate the complete span once, branch on byte order once, and use bounded unaligned word reads with the same native-order unroll. Preserve empty, invalid-length and incremental checksum contracts. |

The cache loader must initialize the entire page before publishing it; failed loads
are removed and their storage returned. Recycling is restricted to unpinned entries.
Existing leased versions remain readable through invalidation and commit. Undo reuse
retains only modest empty containers, never a transaction's private page buffers or
spill contents. Mutable WAL write state remains private: published headers and saved
states are immutable. These ownership boundaries are required for the optimizations.

## M3 pager workload measurements

Source data: before (`benchmarks/results/reanalysis-m3-before-workloads.json`)
and after (`benchmarks/results/reanalysis-m3-after-workloads.json`). The before
assembly is the final M2 image; the current measured M3 image is
`94b5f5bf63ccbcd2b65fb34a10c2a64440a3d22b1904df18846f4507829a5fa1`.
The loaded assembly hash identifies the actual measured revision; a workspace-source
hash in a report describes the workspace at measurement time, including when an
archived before assembly was loaded.

The fixture has native-created empty table leaves and changes four unused marker
bytes through the actual pager APIs. Each sample verifies every marker and native
`integrity_check`. It uses 4 KiB pages, mmap disabled, four warmups, seven alternating
pairs and a warm OS file cache. Native B-tree/pager calls execute in one native
batch; managed calls use public page leases and copy/write APIs. Native retains its
page-1 pin. Autocheckpoint is disabled; a subsequent TRUNCATE checkpoint is measured
separately. These fixtures isolate storage behavior and do not measure SQL execution.

| Workload / mode / native reference | Operations/repeat | Managed ms before → after | Slowdown before → after | Allocated bytes/op before → after |
| --- | ---: | ---: | ---: | ---: |
| Hot reads, 16 pages | 200,000 | 2.841 → 2.426 | 3.035× → 2.867× | 24.0 → 24.0 |
| 64-page cycle, 8-page cache | 8,192 | 4.098 → 2.862 | 1.650× → 1.137× | 128.0 → 24.0 |
| 64 commits × 16 pages / NORMAL | 64 | 4.523 → 4.385 | 1.263× → 1.181× | 2805.1 → 468.1 |
| 300 commits × 1 page / NORMAL | 300 | 3.100 → 3.052 | 1.947× → 1.881× | 585.1 → 82.6 |
| 3,000 commits × 1 page / NORMAL | 3,000 | 33.459 → 32.377 | 1.868× → 1.789× | 584.1 → 80.3 |
| 64 commits × 16 pages / FULL | 64 | 7.878 → 7.520 | 1.201× → 1.182× | 2861.1 → 468.1 |
| 300 commits × 1 page / FULL | 300 | 13.002 → 12.414 | 1.414× → 1.353× | 641.1 → 82.6 |
| 3,000 commits × 1 page / FULL | 3,000 | 139.851 → 135.352 | 1.535× → 0.870× | 640.1 → 80.3 |
| 64 commits × 16 pages / FULL / psow=0 | 64 | 7.526 → 7.630 | 1.125× → 1.145× | 2861.1 → 468.1 |
| 300 commits × 1 page / FULL / psow=0 | 300 | 13.700 → 13.749 | 1.181× → 1.289× | 641.1 → 82.6 |
| 3,000 commits × 1 page / FULL / psow=0 | 3,000 | 136.891 → 138.609 | 1.213× → 1.177× | 640.1 → 80.3 |

The cyclic-cache workload removes 104 allocated bytes per access, retaining the
24-byte public read lease. Hot resident reads still allocate that lease; their
remaining ratio cannot be explained by disk I/O. Transaction allocations fall
substantially, while throughput changes are smaller where synchronization, VFS
operations and other work remain. The conservative-padding FULL
managed medians are slightly higher in the after run despite the allocation
reduction; this report does not claim a speedup for every workload.

The native-default FULL 3,000-commit ratio needs particular care: it changes from
1.535× to 0.870× mainly because the native median changes from 91.1361 to
155.6105 ms. Managed time changes from 139.8512 to 135.3517 ms, a 3.2% reduction.
The ratio therefore does not establish a 43% managed-engine improvement; raw native
samples preserve the storage-timing variation rather than hiding it.

FULL results distinguish native defaults from `psow=0`, which enables native
conservative frame padding. The managed engine retains conservative padding. For
3,000 single-page FULL commits the native-default WAL is 12,360,032 bytes versus
24,720,032 managed bytes; with `psow=0` both write 24,720,032 bytes. The matching
padding comparison is reported separately rather than attributing all default
reference differences to C# overhead.

Transaction latency is a separate 128-sample diagnostic after the workload has
already grown each WAL; it is not inferred from batch time. Samples run native
then managed and therefore have different ordering controls from the paired batches.
The NORMAL 3,000-commit diagnostic's p50/p95 slowdown changes from 1.917×/2.286× to
1.571×/1.513×. FULL with matching conservative padding changes from 1.272×/1.250×
to 1.237×/1.198×. Native-default FULL p95 instead changes from 1.063× to 1.453×;
the small diagnostic is not evidence of uniformly improved tail latency.

Checkpoint medians are short, separately timed samples. In the after run, the
3,000-commit NORMAL checkpoint is 0.7022 ms managed versus 0.6152 ms native
(1.141×); FULL is 1.900× against native defaults and 1.028× with matching padding.
Raw ranges and all checkpoint samples remain in the reports. These ratios cover
only the separate checkpoint, not combined transaction/checkpoint latency.

## M3 basic pager and unchanged-savepoint measurements

The basic pager before (`benchmarks/results/reanalysis-m3-before-pager.json`)
and after (`benchmarks/results/reanalysis-m3-after-pager.json`) reports update
page 1's `user_version` through the actual native B-tree/pager and managed pager
APIs. They use 4 KiB pages, a 128-page cache, mmap disabled, four warmups and seven
repetitions. Write batches alternate engine order; warmed resident reads run
native then managed. Open/setup/close and result checks are excluded. Foreground
commits and batches including a final TRUNCATE checkpoint are labeled separately.

| Workload / mode / scope | Operations/repeat | Managed ms before → after | Slowdown before → after | Allocated bytes/repeat before → after |
| --- | ---: | ---: | ---: | ---: |
| Page-1 commits / NORMAL / foreground | 300 | 3.193 → 3.021 | 1.888× → 1.830× | 175,800 → 25,072 |
| Page-1 commits / NORMAL / checkpoint included | 300 | 3.305 → 3.178 | 1.830× → 1.777× | 180,144 → 29,416 |
| Page-1 commits / FULL / foreground | 300 | 12.390 → 12.212 | 1.352× → 1.340× | 192,600 → 25,072 |
| Page-1 commits / FULL / checkpoint included | 300 | 12.236 → 12.138 | 1.378× → 1.332× | 196,944 → 29,416 |
| Resident page pin/read/unpin | 200,000 | 2.155 → 1.900 | 3.180× → 2.794× | 4,800,040 → 4,800,040 |

Allocation figures use the median repeat. The resident fixture retains its
24-byte lease per read plus 40 fixed bytes per batch. Its improvement therefore
comes without removing the public ownership object. FULL checkpoint-inclusive
native batches contain a large outlier in both revisions (338.030 and 321.236 ms);
the reported medians do not describe tail latency. These are local pager
diagnostics, not complete SQL throughput or power-loss qualification.

The unchanged-savepoint before (`benchmarks/results/reanalysis-m3-before-savepoints.json`)
and after (`benchmarks/results/reanalysis-m3-after-savepoints.json`) reports
repeatedly roll back to the same savepoint within an otherwise unchanged write
transaction. Four warmups and seven alternating pairs exclude transaction setup,
savepoint creation, final rollback and close. No WAL frames are appended and no
durability sync or checkpoint occurs inside the timed loop.

| Workload | Operations/repeat | Managed ms before → after | Slowdown before → after | Allocated bytes/repeat before → after |
| --- | ---: | ---: | ---: | ---: |
| Roll back to unchanged savepoint | 20,000 | 84.0149 → 0.1424 | 121.651× → 0.202× | 3,360,000 → 0 |

The unchanged-tail and empty-undo fast paths eliminate unnecessary cleanup,
truncation and allocation; direct savepoint lookup removes the closure. Managed
after samples span 0.1392–0.1535 ms versus 80.1433–97.5351 ms before. The native
median stays near 0.7 ms (0.6906 → 0.7034 ms). Native timing includes
`sqlite3BtreeSavepoint` cursor/savepoint handling, while managed timing calls
`PagePager.RollbackTo`; the 0.202× result is specific to this diagnostic boundary.
It is not evidence of faster SQL failure handling or of mutated, nested or spilled
savepoint performance.

## M3 checksum measurements

Source data: before (`benchmarks/results/reanalysis-m3-before-checksums.json`)
and after (`benchmarks/results/reanalysis-m3-after-checksums.json`). Both call the
actual production checksum routine and the pinned native `walChecksumBytes`, with
three warmups and seven alternating pairs. The managed runner resolves the internal
routine to a delegate once before timing so the same runner can use both archived
assemblies. The delegate call remains inside timing and can dominate tiny headers;
page-size fixtures are the primary checksum comparison. Checksum state carries
between iterations and the final native/managed results must agree. All these
managed checksum batches allocate zero bytes.

| Input bytes / byte order | Operations/repeat | Managed ms before → after | Slowdown before → after |
| --- | ---: | ---: | ---: |
| 8 / little | 1,000,000 | 2.781 → 2.682 | 1.349× → 1.333× |
| 8 / big | 1,000,000 | 2.810 → 2.708 | 1.375× → 1.350× |
| 24 / little | 1,000,000 | 3.628 → 3.704 | 1.079× → 1.105× |
| 24 / big | 1,000,000 | 3.664 → 3.740 | 1.097× → 1.107× |
| 40 / little | 1,000,000 | 5.125 → 4.671 | 1.089× → 0.999× |
| 40 / big | 1,000,000 | 5.023 → 4.703 | 1.071× → 1.005× |
| 512 / little | 262,144 | 13.315 → 8.901 | 1.556× → 1.040× |
| 512 / big | 262,144 | 14.205 → 8.986 | 1.213× → 0.767× |
| 4,096 / little | 32,768 | 11.706 → 8.313 | 1.412× → 0.987× |
| 4,096 / big | 32,768 | 12.719 → 8.414 | 1.124× → 0.742× |
| 65,536 / little | 2,048 | 13.123 → 8.295 | 1.600× → 1.012× |
| 65,536 / big | 2,048 | 11.297 → 8.327 | 1.002× → 0.739× |

The common 4 KiB little-endian checksum improves from 1.412× to 0.987× in this
fixture; the managed batch median falls from 11.706 to 8.313 ms for 32,768 pages.
Tiny-header differences are small and mixed, including 24-byte little-endian
1.079× → 1.105×. The table does not imply whole-engine parity, and the delegate
measurement boundary must accompany any comparison of short inputs.

## M3 validation and remaining targets

The full Release suite passed **676 tests**; the solution build has **zero warnings
and zero errors**. All workload, checksum, basic-pager and savepoint after reports
identify the same final M3 assembly. The gate review completed after those reports
and the full suite.

Added tests cover cache storage reuse and allocation, failed full-page loads, pinned
page identity and bytes, delayed-release/repin retirement, commit-time header refresh,
undo reset and spill offset reuse, failed spill deletion, bounded metadata retention,
immutable WAL savepoints, unchanged-tail restoration, failed frame-write/cleanup
retries, directory-sync retry, recovery of the last committed checksum, and checksum
endian/alignment/unroll/maximum-page boundaries. Existing pager/WAL crash and fault
histories remain part of the full-suite gate. These are required to distinguish
removed work from weakened transaction or ownership guarantees.

| Future target | Evidence and boundary | Required next evidence |
| --- | --- | --- |
| Public read-lease cost | Both hot and cyclic reads still allocate 24 bytes/access; hot cache access remains slower with no page I/O. | Measure a lifetime-safe internal access API or reusable ownership mechanism with real consumers before changing public lease semantics. Keep retired pinned versions valid. |
| Remaining transaction bookkeeping | Reusing undo containers and writer state reduces single-page transaction allocation to about 80–83 bytes, but NORMAL growing-WAL batches remain slower. | Attribute the remaining CPU time among locks, live identity checks, write syscalls, cache publication and allocation; allocation reduction alone does not identify their shares. |
| WAL output batching | The design still writes frame headers and page data through separate positional calls. | Measure equivalent vectored/buffered output with partial-write and fault semantics before implementing it. No share of the remaining ratio is currently assigned to syscall count. |
| Device capability and conservative FULL padding | Default-reference FULL writes more frames in managed mode; matching `psow=0` narrows the observed gap. | Establish trustworthy device capability reporting and crash evidence before relaxing conservative padding. Native default behavior alone is insufficient evidence. |
| Savepoint/version representation | Closure search allocations are removed and unchanged-tail restores can avoid I/O, but dirty-version snapshots still retain ownership metadata. | The unchanged-savepoint diagnostic is now allocation-free; measure mutated, nested and spilled snapshots separately before changing their representation. |
| Recovery, checkpoint and contention distributions | Checkpoint samples are short; normal workload checks do not isolate recovery of long WALs or concurrent-reader/writer contention. | Add representative operation counts and fault/recovery validation before choosing further algorithms or claiming a general improvement. |

M3's measured avoidable overhead is resolved, with residuals and timing limitations
recorded above. Its gate passed before the M4 audit began.

## M4 source comparison and fixes

The audit covers [BtreeDatabase.cs](../../src/PumaDB/Storage/BtreeDatabase.cs),
[BtreeCursor.cs](../../src/PumaDB/Storage/BtreeCursor.cs),
[BtreeRecordComparer.cs](../../src/PumaDB/Storage/BtreeRecordComparer.cs),
[BtreeMutation.cs](../../src/PumaDB/Storage/BtreeMutation.cs),
[BtreeBalance.cs](../../src/PumaDB/Storage/BtreeBalance.cs),
[BtreeIndexBalance.cs](../../src/PumaDB/Storage/BtreeIndexBalance.cs) and
[BtreeVacuum.cs](../../src/PumaDB/Storage/BtreeVacuum.cs). Native source comparisons use
[`btree.c`](../../vendor/sqlite/source/src/btree.c),
[`btreeInt.h`](../../vendor/sqlite/source/src/btreeInt.h),
[`vdbeaux.c`](../../vendor/sqlite/source/src/vdbeaux.c) and
[`vacuum.c`](../../vendor/sqlite/source/src/vacuum.c).

| Area | SQLite original | Initial C# cost | Resolution |
| --- | --- | --- | --- |
| Fitting leaf insertion/replacement | `allocateSpace`, `insertCell` and `defragmentPage` use the contiguous gap, shift pointer slots and compact when necessary. | Every existing leaf cell became an owned array in a new list before the whole leaf was repacked. | Insert directly into the contiguous gap, overwrite equal-sized replacements in place, and use one pooled page buffer for compaction. Table and index fitting-leaf paths share the editor. |
| Page-1 and overflow ownership | Native page edits retain the current database header and update pointer maps for changed owners. | Generic repacking could revisit unchanged ownership metadata; page-1 overflow allocation/free can change its header after the leaf was read. | Refresh page 1's first 100 bytes before editing, preserve reserved bytes, and keep surviving overflow chains attached to their existing page. New and removed chains still use the allocation/release paths. |
| Pointer maps | `ptrmapPut` avoids a write when type and parent are already correct. | A page copy and dirty write occurred even for unchanged entries. | Compare the pinned current entry before creating a private page copy or issuing a write. |
| Rowid lookup/mutation traversal | Native cursor searches use bounds and retain parsed cell information. | Captured predicate searches, linear leaf-position lookup, per-descent hash sets and repeated chosen-cell parsing. | Binary-search rowid positions, use bounded stack cycle/depth tracking, and retain the final binary-search cell and payload offset. Reuse usable-size and payload bounds only within the current operation. |
| Full-node validation scratch | `btreeInitPage` associates page metadata with pager-owned `MemPage` storage. | A range list and backing array were allocated while validating every copied node. | Sort packed ranges in bounded stack or pooled scratch, retaining overlap, freeblock, rowid and exact fragment checks. The page copy and parsed-cell array remain. |
| Overflow reads and cursor ancestry | `accessPayload` copies directly from pinned pager pages; the native cursor retains ancestor pages. | Overflow pages were copied to temporary full-page arrays before their payload was copied again; ancestry checks created captured predicates. | Copy overflow bytes while the page lease is alive and use an explicit ancestor loop. Public returned payloads remain owned. |
| Index comparison | `sqlite3BtreeIndexMoveto` compares local packed record bytes against an unpacked search key; `sqlite3VdbeFindCompare` selects specialized comparers. | Each binary-search probe copies the complete key, decodes all fields into owned values, and repeats decoding for the final candidate. General record comparisons decode both operands and may expand field metadata. | Compare serialized fields synchronously from borrowed spans, decode only scalar values, and default trailing field metadata without allocating an expanded array. Validate the complete record before comparison; UTF-16 NOCASE/RTRIM still converts to UTF-8 as required. |
| Index page probing and validation | Native `MemPage` initialization belongs to a specific resident page image; searches then parse selected cells. | Every lookup copies and fully parses each traversed index page. | Binary-search selected cells directly under a page lease; retain full validation in a map bounded to 128 entries keyed by page number, pager image and resident-content version. Overflow probes release the base lease and use the owned fallback, including with a one-page cache. |
| Balancing and path scratch | `balance_quick` and `balance_nonroot` handle append and sibling redistribution cases. | Owned cell lists are assembled for split paths; index insertion allocates a path list even for a leaf root. | Allocate the path list only when descending; avoid LINQ cell-list construction. Broader balancing differences require their own measurements. |

Scratch storage must not escape into a cursor or retained path. Page borrowing
must end before its lease is released, while returned records keep their existing
ownership contract. Mutation fast paths preserve freeblock links and offsets
when inserting into the gap, and rebuild exact free-space accounting when compacting.
No usable-size, payload-bound or encoding value is cached across snapshots or
rollback. Index changes retain leftmost duplicate-prefix lookup, descending
and collation rules, overflow validation and malformed-record rejection.

The validation map retains only identities, not borrowed page memory or parsed
cell arrays. A new load, recycled cache entry or store receives a new content
version; pinned old entries retain their original bytes and version. Logical
image changes invalidate cached validation even when one page's bytes are
unchanged, because child/page-count bounds may have changed. Eviction followed by
reload also invalidates validation within the same logical image. Ordinary cache
hits and commit retention of already-current bytes preserve the content version.
The map clears on image changes or its 128-entry bound.

## M4 measurement controls and results

The table before (`benchmarks/results/reanalysis-m4-before.json`) and integer
index before (`benchmarks/results/reanalysis-m4-before-indexes.json`) both load
the final M3 production assembly,
`94b5f5bf63ccbcd2b65fb34a10c2a64440a3d22b1904df18846f4507829a5fa1`.
The table after (`benchmarks/results/reanalysis-m4-after.json`), index
after (`benchmarks/results/reanalysis-m4-after-indexes.json`), and pager control
all load final M4 assembly
`146041b516f75a8d6c663e18681f98547008bc2e19e7527769d53486d9914a31`.
The matched table and index reports also share the same native helper image.
Intermediate candidate runs are excluded from these final comparisons.

The table harness now identifies fixture
`sampled-consumption-full-validation-v2`. It replaces the timed per-byte checksum
loop with consumption of rowid, record length and first/middle/last bytes on both
sides. Both engines still copy the entire record, and every rowid and every record
byte are validated outside timing. The record contains a deterministic nonzero
64-byte blob, encoded to 67 bytes. The archived before assembly is measured with
this same revised harness; older M4 reports using the per-byte checksum cannot
serve as the before side of this comparison.

The table fixture uses 3,000 rows, 4 KiB pages, a 128-page cache, three warmups and
seven alternating native/managed repetitions. It measures one transaction inserting
all rows, 30,000 permuted rowid seeks, and ten full cursor scans. Setup, open,
checkpoint and close are excluded; insertion includes its commit. Autocheckpoint
is disabled. Native uses its default macOS device characteristics; managed FULL
retains conservative padding/synchronization. Their durability costs are included,
so FULL insertion is not an isolated tree-edit CPU measurement.

The integer index fixture uses exact copies of one native-created database with
table root 2 and index root 3: `t(v INTEGER)`, `ix ON t(v)`, rowid 1–3,000 and
`v = rowid * 3`. Each timed batch performs 3,000 one-field prefix seeks in
`(i * 7919) % 3000 + 1` order. Open/read-transaction/cursor setup, a complete warm
seek pass and full validation are excluded. Every ordered index record and every
full seek result are checked before and after timing. Three warmups and seven
alternating pairs use the same public managed API against either production DLL.

| Workload | Operations/repeat | Managed ms before → after | Slowdown before → after | Managed allocated bytes/repeat before → after |
| --- | ---: | ---: | ---: | ---: |
| Insert one transaction / NORMAL | 3,000 | 7.1839 → 3.4650 | 19.834× → 9.665× | 46,502,312 → 32,672,200 |
| Insert one transaction / FULL | 3,000 | 7.2221 → 3.5689 | 16.637× → 8.896× | 46,502,312 → 32,672,200 |
| Random rowid seeks, copy payload | 30,000 | 5.6422 → 5.2527 | 2.529× → 2.268× | 5,040,040 → 5,040,040 |
| Cursor scans, copy payload | 30,000 | 1.0254 → 0.8221 | 4.484× → 3.695× | 6,532,520 → 6,191,480 |
| Integer index prefix seeks, copy record | 3,000 | 24.0473 → 0.9447 | 96.835× → 3.732× | 79,770,024 → 384,000 |

The fitting-leaf edit paths remove repeated arrays for every existing cell, while
serialized comparison and resident-page validation reuse remove most index probe
materialization. Integer index allocation falls to **128 bytes per seek** in this
fixture, including page leases and the owned result. Its managed samples span
0.9244–1.0245 ms after versus 23.8427–24.9713 ms before; native medians remain close
(0.2483 → 0.2532 ms). NORMAL insertion samples span 3.3611–3.9392 ms after versus
6.9667–7.8900 ms before. Rowid seek allocation is unchanged, so that result does
not establish elimination of its lease or returned-payload cost.

These ratios include different ownership boundaries. Native calls original
internal B-tree operations in a single batch, reusing a positioned cursor and
caller buffer. Managed table and index APIs return owned record arrays; table
scanning retains its traversal path, while the index baseline repeatedly parses
and decodes nodes/keys. Both sides copy complete payloads, but they do not promise
identical buffer lifetimes. The index native side also retains `KeyInfo` and an
unpacked integer key; managed reuses a one-element search-key array. None of these
fixtures include SQL parsing or VM execution.

The untimed I/O counters report no managed VFS operations inside the
warmed rowid seek and cursor-scan loops. That rules out file I/O as their observed
per-iteration cause in this fixture. The paired index improvement confirms that
removing repeated materialization and validation matters, but does not assign a
separate percentage of time to decoding, page parsing, copies or allocation.
Integer unique-prefix results do not establish performance for duplicate prefixes,
text collations, wide keys or overflow records.

The pager control (`benchmarks/results/reanalysis-m4-pager-control.json`) reruns
the M3 basic pager fixture because content tokens add work to cache publication.
Against final M3 (`benchmarks/results/reanalysis-m3-after-pager.json`), hot pin/read
slowdown is 2.794× → 2.819× and NORMAL foreground commits are 1.830× → 1.883×.
Both native and managed absolute medians increase in those control runs. Resident
allocation stays at 4,800,040 bytes per 200,000 reads; foreground commit allocation
changes by eight bytes per 300-commit batch (25,072 → 25,080). These controls are
compatible with timing variation and do not establish a pager improvement or a
material ratio regression. All raw samples remain available.

## M4 validation and remaining targets

The full Release suite passed **706 tests**; the solution build has **zero warnings
and zero errors**. Added coverage in
[BtreeReadOptimizationTests.cs](../../tests/PumaDB.Tests/BtreeReadOptimizationTests.cs)
checks rowid extremes and owned payloads, overflow allocation, pooled validation
scratch after failure, distinct-rowid cell overlap and cursor cycles.
[BtreeMutationOptimizationTests.cs](../../tests/PumaDB.Tests/BtreeMutationOptimizationTests.cs)
checks native fragmented table/index leaves, retained gap-insert offsets and
freeblocks, compaction without splitting, fixed/variable-sized edits, and
schema-overflow release/savepoint rollback with and without auto-vacuum. Existing
format, randomized mutation, integrity, savepoint and fault suites also pass.
[BtreeRecordComparerTests.cs](../../tests/PumaDB.Tests/BtreeRecordComparerTests.cs)
compares serialized results with owned decoding across storage classes, integer
boundaries, NaN/NULL, UTF-8/UTF-16, collations, descending/big-NULL ordering and
field-metadata contracts; it also checks malformed trailing fields before an
earlier key difference. [BtreeIndexReadOptimizationTests.cs](../../tests/PumaDB.Tests/BtreeIndexReadOptimizationTests.cs)
checks leftmost duplicate prefixes across mutation/restore, caller-owned results,
overflow with a one-page cache, and damaged bytes reloaded within an unchanged
logical image. [CacheContentVersionTests.cs](../../tests/PumaDB.Tests/CacheContentVersionTests.cs)
checks hits/commit retention, recycling, pinned replacement, in-place stores,
failed loads and disposed leases. Independent review found and corrected the
initial UTF-16 NOCASE/RTRIM comparison mismatch before final validation.

| Target | Current evidence and boundary | Required next evidence |
| --- | --- | --- |
| Residual index lookup costs | Packed comparisons and selected-cell parsing reduce integer seeks to 3.732× with 128 bytes/seek. Complete record validation, leases, and owned results remain; native retains its cursor and caller buffer. | Profile these remaining components before introducing reusable internal results or validated record metadata. Preserve malformed trailing-field rejection and page-image lifetimes; measure text, duplicate and overflow distributions separately. |
| Parsed page metadata and mutation ownership | Mutations still copy pages and allocate parsed-cell arrays; SQLite retains `MemPage` state with its pager page. | Profile parsing/copies separately. Any metadata cache must track page image identity and invalidation through edits, splits, rollback and snapshots. |
| Split distributions | Managed table/index splitting and native append/multi-sibling balancing differ; the present insertion fixture is sequential. | Measure shuffled inserts, wide keys, root splits, occupancy and allocation before changing algorithms or attributing a portion of the existing ratio. |
| Structural deletion | Removing a sole non-root table row or an index interior/sole non-root entry can rebuild the whole tree; native `sqlite3BtreeDelete` performs local replacement/balancing. | Measure those deletion boundaries explicitly, then test parent bounds, root collapse, overflow owners, cursor restore and failures for any local-balancing replacement. These branches do not explain the insert/seek fixtures. |
| Freelist and overflow allocation | Managed allocation copies header/trunk pages and writes a zero page before later filling it; native uses mutable pager pages and allocation hints. | Measure allocation-heavy overflow and reused free pages. A reservation API must retain pager extension, savepoint and failed-initialization visibility. |
| Incremental auto-vacuum | Managed free-root/vacuum paths materialize the freelist; even one incremental step can scan it. Native `incrVacuumStep` uses allocation and pointer-map primitives. | Measure growing freelists and single-page steps before replacing the representation; preserve root-prefix and pointer-map rules. |
| Full vacuum memory scaling | Managed rebuild retains all schema-owned table/index records before reconstruction; native `sqlite3RunVacuum` builds a temporary database via table-copy operations. | Measure peak memory and streaming behavior separately. Any temporary-image rebuild must preserve ordering, rowids, auto-vacuum conversion, active-reader constraints and atomic failure behavior. It does not affect the current lookup batches. |

M4's measured avoidable overhead is resolved, with residual ownership costs,
structural differences and timing limits documented above. Its gate passed after
the final reports, pager control and correctness suite, before the M5 audit began.

## M5 source comparison and fixes

The M5 audit compares [SqlTokenizer.cs](../../src/PumaDB/Sql/SqlTokenizer.cs),
[SqlParser.cs](../../src/PumaDB/Sql/SqlParser.cs),
[ExpressionParser.cs](../../src/PumaDB/Sql/ExpressionParser.cs),
[SqlNameScope.cs](../../src/PumaDB/Sql/SqlNameScope.cs),
[SqlSemanticValidator.cs](../../src/PumaDB/Vm/SqlSemanticValidator.cs),
[SchemaParser.cs](../../src/PumaDB/Schema/SchemaParser.cs),
[SchemaCatalog.cs](../../src/PumaDB/Schema/SchemaCatalog.cs) and the preparation entry
points in [Database.cs](../../src/PumaDB/Api/Database.cs). Native mappings are
[`tokenize.c`](../../vendor/sqlite/source/src/tokenize.c),
[`parse.y`](../../vendor/sqlite/source/src/parse.y),
[`complete.c`](../../vendor/sqlite/source/src/complete.c),
[`prepare.c`](../../vendor/sqlite/source/src/prepare.c),
[`select.c`](../../vendor/sqlite/source/src/select.c),
[`build.c`](../../vendor/sqlite/source/src/build.c) and
[`resolve.c`](../../vendor/sqlite/source/src/resolve.c).

| Area | SQLite original | Initial C# cost | Resolution |
| --- | --- | --- | --- |
| String preparation | `sqlite3Prepare` consumes UTF-8 text through the native preparation API. | The managed string overload encoded UTF-8 and immediately decoded it back to a string before parsing. | Share preparation logic while passing a valid input string directly; preserve UTF-8 byte-length limits and use the prior replacement normalization for malformed UTF-16. The byte overload still decodes its input. |
| Token text and contextual keywords | `sqlite3GetToken` classifies source bytes; WINDOW/OVER/FILTER need special lookahead. | ASCII identifiers were decoded twice, and every token paid contextual lookahead work. | Decode one owned token string and reuse it for keyword lookup; perform contextual lookahead only for those three token kinds. Preserve ASCII-only keyword eligibility. |
| First-statement tokenization | `sqlite3RunParser` stops after the prepared statement; trigger bodies require their internal semicolons. | The whole SQL tail was tokenized, then first-statement tokens were copied into another list. | Stop the internal tokenizer with the existing trigger-aware completeness states and reuse one token list. Public full-input tokenization remains available; SQL length/NUL/byte-tail rules remain enforced. |
| Lossless syntax tree | Lemon retains semantic state for grammar actions without constructing a lossless tree for every reduction. | Execution and schema parsing built unused concrete-syntax nodes and child arrays. | Internal `ParseForExecution` uses the same generated transitions, fallback/error logic and depth checks while omitting lossless-tree objects. Public `Parse` retains its tree; empty input is identified by token count. |
| Parser/expression scratch | Native parser state and tokens avoid separate strings for operator lookahead. | Eager parameter containers, uppercased lookahead strings, tiny unquoting patterns, and list-plus-array single names. | Allocate parameter maps lazily, share an immutable empty map, use bounded operator casing with canonical constants, constant unquoting patterns and one-element name storage. |
| Nested expression metadata | `sqlite3ResolveExprNames` and resolver visitors walk the expression structure. | Unary/cast/collation wrappers described the same child two or three times per level, multiplying recursive work. | Describe each child once and reuse its metadata while preserving affinity, collation, correlation and error order. |
| Semantic validation | Native resolver passes bind/visit existing expressions. | Every compound expression and child array was cloned even when validation changed nothing. | Reuse unchanged immutable nodes by identity; copy only changed paths. Every name/function/limit/collation/authorizer check still runs, and correlated subqueries are rebound. |
| Stored schema SQL | `sqlite3InitCallback` parses CREATE text in schema-initialization mode; native automatic-index metadata is built once per table. | Schema parsing built unused trees, copied comma-item token arrays, repeatedly encoded fragment source, and regenerated all automatic indexes for each index row. | Retain one UTF-8 source buffer and bounded token ranges; use execution parsing; derive automatic indexes once per table per catalog load while keeping distinct root bindings. |
| Source-free SELECT preparation | Native preparation resolves FROM entries through `select.c`/`sqlite3LocateTable`, which reads schema when required. | Every prepare opened/refreshed schema reads even for literal/function SELECTs. | Skip unconditional refresh only for SELECT tokens containing no FROM, WITH or IN and with the default schema-object limit. IN-table shorthand and lowered limits retain refresh. Step/reprepare lifecycle still refreshes schema. |

The last rule is deliberately a narrow syntactic proof. Native source mapping is
`sqlite3Prepare` in `prepare.c` around line 703, FROM expansion in `select.c` around
6126, `sqlite3LocateTable` in `build.c` around 420, and expression resolution in
`resolve.c` around 2196. Quoted text containing those keywords does not become a
source clause. A direct constant-prepare test records zero VFS operations and no
read transaction; `IN table` and a schema limit lowered to zero have separate tests.

The catalog was already retained across unchanged schema cookies. Cold catalog
parsing and automatic-index construction therefore cannot explain every warm
prepare. Reuse introduced here stays within one catalog load or one unchanged
immutable syntax path. Authorization results, resolved plans, function bindings
and failures are not cached. An Ignore authorization result creates a new NULL
leaf and changed parents, leaving the raw syntax intact for a later Allow check.

## M5 preparation measurement controls and results

The before report (`benchmarks/results/reanalysis-m5-before.json`) uses the final
M4 production assembly,
`146041b516f75a8d6c663e18681f98547008bc2e19e7527769d53486d9914a31`.
The after report (`benchmarks/results/reanalysis-m5-after.json`) loads final M5
assembly `2ff3449d4c08f5b96ce131f08044e371247500831fb6f4523462fcc91c515e44`.
Before and after use identical native helper/assembly hashes. Measurements use
[PrepareBench.cs](../../benchmarks/PumaDB.SqlBench/PrepareBench.cs) and the original
native preparation API through [prepare-benchmark.c](../../tools/native/prepare-benchmark.c).
The same runner can load the archived before assembly; both report loaded
production/native hashes and native helper hashes.

Twenty paired profiles combine five SQL shapes, held-read/autocommit operation,
and public string/preencoded-UTF-8 managed inputs. The shapes are an aliased
parameter expression, a table point query, a 16-column projection, a query against
a table with 24 indexes, and the first expression followed by 1,000 unused SQL
statements. The first three use 1,000 prepares per batch; schema-heavy and long-tail
jobs use 250. Four complete warmup pairs precede seven alternating measured pairs.

Each pair starts from exact copies of a native-created 4 KiB-page WAL database,
with 32 rows, a 128-page cache and mmap disabled. The schema-heavy fixture adds
24 indexes on `(value,id)`. Held-read setup executes BEGIN and one read before
timing; autocommit retains normal prepare-time schema refresh and idle-read cleanup.
Every timed operation prepares and finalizes, checks parameter/column counts and
the consumed UTF-8 tail, and contributes those values to a checksum. Complete
parameter/column names and read-only status are checked outside each batch, as
are final native count/sum/integrity checks. No statement executes inside timing.

Native receives UTF-8 SQL once per batch and calls `sqlite3_prepare_v2` with an
explicit byte length. Managed calls `Database.Prepare` and `Statement.Dispose`
for each operation, reusing the string or byte-array input. String conversion and
byte-input decoding are therefore part of their respective managed API costs.
The measurement includes parsing, semantic resolution, program compilation,
statement ownership and schema refresh; it is not an isolated lexer measurement.
Managed allocation counts do not include native heap allocation.

| Workload / transaction | String slowdown before → after | UTF-8 slowdown before → after | String bytes/prepare before → after | UTF-8 bytes/prepare before → after |
| --- | ---: | ---: | ---: | ---: |
| Expression / held read | 4.476× → 3.872× | 4.474× → 3.930× | 8,176 → 4,000 | 8,120 → 4,088 |
| Expression / autocommit | 7.648× → 3.905× | 7.842× → 3.667× | 8,176 → 4,000 | 8,120 → 4,088 |
| Table point / held read | 6.251× → 4.965× | 6.322× → 5.229× | 11,352 → 5,904 | 11,288 → 6,008 |
| Table point / autocommit | 9.409× → 8.340× | 9.283× → 8.317× | 11,352 → 5,904 | 11,288 → 6,008 |
| 16-column projection / held read | 4.436× → 3.460× | 4.393× → 3.406× | 60,104 → 21,416 | 59,744 → 22,112 |
| 16-column projection / autocommit | 4.851× → 3.924× | 4.886× → 3.910× | 60,104 → 21,416 | 59,744 → 22,112 |
| 24-index table / held read | 1.250× → 0.917× | 1.174× → 0.988× | 16,384 → 7,568 | 16,280 → 7,744 |
| 24-index table / autocommit | 1.626× → 1.419× | 1.666× → 1.364× | 16,384 → 7,568 | 16,280 → 7,744 |
| First statement with long tail / held read | 313.525× → 5.508× | 429.409× → 6.371× | 373,064 → 14,440 | 363,000 → 34,528 |
| First statement with long tail / autocommit | 312.455× → 5.697× | 431.391× → 6.421× | 373,064 → 14,440 | 363,000 → 34,528 |

For string input, simple autocommit preparation falls from 3.3230 to 1.7414 ms per
1,000 prepares; held-read 16-column projection falls from 15.0098 to 11.9644 ms.
The long-tail held-read string batch falls from 43.0441 to 0.7891 ms per 250
prepares, with after samples spanning 0.7855–0.8790 ms. Its native median changes
only from 0.1373 to 0.1433 ms. Avoiding discarded tail tokens has a large measured
effect; the remaining long-tail ratio includes whole-input source conversion and
length checks. UTF-8 input still needs a decoded string, explaining an ownership
difference that is explicitly included in that API profile's allocation count.

Held-read and autocommit profiles make the refresh boundary visible without
attributing all preparation time to the tokenizer. The schema-heavy held-read
string workload reaches 0.917×, but includes native plan selection among 24 indexes;
the native and managed planners have different completeness. This is not evidence
of a better managed planner or executed-query parity. Long-tail preparation
consumes only the first statement, so processing discarded token objects is
avoidable work. Whole-input length checks and retained SQL-source storage remain
separate costs even after tokenization stops early.

Source-bearing table preparation retains a larger autocommit gap: 8.340× for
string input versus 4.965× with a held read. Its managed autocommit median falls
from 4.3793 to 3.8841 ms per 1,000 prepares, while allocation falls from 11,352 to
5,904 bytes per prepare. The retained refresh lifecycle and other compilation
work need separate attribution; lower allocation alone does not identify the
remaining time shares.

## M5 validation and remaining targets

The full Release suite passed **810 tests**; the solution build has **zero warnings
and zero errors**. All 20 final paired profiles passed their count, name, tail,
read-only and file-integrity checks. Regression coverage
in [SqlParserOptimizationTests.cs](../../tests/PumaDB.Tests/SqlParserOptimizationTests.cs)
compares every grammar-family fixture through public and execution parsers and
checks errors, depth/length limits, UTF-8 offsets, leading semicolons/NUL tails,
trigger bodies, contextual keywords, numeric/named parameter aliases, Unicode
keyword lookalikes, operator spelling and nested metadata. Counted metadata
traversal checks exactly one terminal-name lookup through 24 mixed wrappers.
[PrepareTextOptimizationTests.cs](../../tests/PumaDB.Tests/PrepareTextOptimizationTests.cs)
checks string/byte API normalization, metadata, errors and byte tails, malformed
UTF-16, source-free read avoidance, IN-table syntax and lowered schema limits.
[SchemaPreparationOptimizationTests.cs](../../tests/PumaDB.Tests/SchemaPreparationOptimizationTests.cs)
checks Unicode/quoted/nested fragments, distinct automatic-index root bindings,
catalog isolation, Allow→Ignore→Allow with correlated subqueries, repeated
function denial and tighter limits.

| Future target | Evidence and boundary | Required next evidence |
| --- | --- | --- |
| Remaining full-input passes | First-statement tokenization stops early, but SQL length accounting, byte encoding/decoding and owned source text still cover the input. | Profile long-tail inputs separately; preserve full-input limits, malformed UTF-16 normalization, NUL handling and UTF-8 consumed offsets in a source-range design. |
| Owned token/AST storage | Tokens own UTF-16 strings and execution still builds semantic syntax; native tokens generally borrow UTF-8 slices. | Measure source-backed internal tokens with explicit statement lifetimes while preserving the public owned-token API. |
| Parser state representation and keyword lookup | The execution stack still stores entries with an unused node-reference slot; keyword lookup hashes managed strings. | Attribute their costs before introducing an integer-only stack or generated byte-keyword lookup. Keep one pinned grammar inventory and identical transitions. |
| Raw schema-expression reparsing | Defaults, generated expressions, index terms and partial predicates can be parsed again during authorization or UPSERT matching. | Measure a catalog-owned raw-syntax cache keyed by exact SQL, retaining all current name/function/restriction/authorization/limit validation. A matching schema cookie alone is insufficient for resolved-plan reuse. |
| Duplicate CREATE parsing and semantic scopes | CREATE selection and SchemaParser can repeat grammar work; scopes/projection/name lists still allocate on prepare. | Reuse validated source/token views only after error, tail and limit equivalence tests; measure scope-array copying separately from changed-expression paths. |
| Schema refresh lifecycle | Source-bearing autocommit prepares still open/validate schema snapshots; source-free SELECTs now have a narrow bypass. | Profile refresh separately while preserving external commits, schema rollback, attached/temp schemas and step/reprepare behavior. No broad bypass is justified by the literal-expression fixture. |
| Wide lookup and cold catalogs | Names use linear scans; cold loading owns schema rows/decoded records before parsing. | Measure wide/ambiguous/correlated scopes and large cold catalogs before adding lookup maps or changing ownership. Cold-load costs are not attributed to warm prepare without evidence. |

M5's measured avoidable overhead is resolved, with residual preparation costs and
unmeasured cold/schema targets recorded above. Its gate passed after final paired
review and the correctness/build checks, before the M6 audit began.

## M6 source comparison and findings

This gate covers prepared statement execution, result access, expression
evaluation and read-side row production. Initial preparation was measured in M5;
write constraints, triggers and mutation maintenance were reserved for M7.

| Area | SQLite original | Initial C# cost and verified bounded change |
| --- | --- | --- |
| Prepared execution lifetime | `vdbeapi.c:134` `sqlite3_reset`; `vdbeaux.c:2605` `sqlite3VdbeRewind`, `:3598` `sqlite3VdbeReset` retain the prepared VM. | Reset discarded the managed machine. Retain one successfully disposed idle machine and restart it only after reprepare and only for the identical program object. Failed cleanup/execution never supplies a reusable active machine; finalization releases the idle reference. |
| Execution schema checks | Native database-bearing programs perform transaction/schema checks through their generated instructions. | Every first Step after Reset refreshed schemas, including source-free arithmetic. Reuse M5's conservative source-independence proof during reprepare; source-bearing queries and a changed schema-object limit retain validation. Known schema-version changes still recompile. |
| Parameter metadata | `vdbeapi.c:2044` `sqlite3_bind_parameter_name`, `:2059` `sqlite3_bind_parameter_index` consult prepared parameter metadata. | Name lookup allocated a captured token-search predicate; index lookup repeated it for every parameter slot. Use an indexed token loop and the existing ordinal name map, retaining native first-name rules for numeric aliases. UTF-8 name decoding remains. |
| Result registers | `vdbe.c:1807` `OP_ResultRow` exposes the current register range and permits column conversions. | Each projection already owns an independent value array, but Project copied it into another register array. Expose that projection directly, drop references on disposal, and return readonly references for scalar result access. Public owned copies remain independent. |
| Read statement scope | Native read execution does not create write statement savepoints. | Read scopes allocated a savepoint name and an unused write-enlistment list. Generate names only for write scopes and create the enlisted-schema list lazily. Read snapshot accounting and Complete/Abort behavior remain. |
| Scalar comparisons | `vdbe.c:2334` comparison opcodes and `expr.c:471` `codeCompare` use evaluated registers and bound comparison metadata. | Scalar comparisons allocated two one-element arrays. Keep scalar values inline in a value-or-vector representation; genuine vectors retain owned arrays and their evaluation order. BETWEEN and simple CASE compare evaluated values directly instead of temporary literal-expression objects. |
| Expression and function temporaries | `vdbe.c:9017` `OP_Function`; `func.c` min/max, typeof, round, char and trim receive evaluated arguments. | Captured LINQ delegates introduced evaluator context objects, temporary vectors and repeated argument evaluation. Indexed loops remove those costs; immutable typeof values replace enum boxing/string conversion. Touched functions reuse argument values and decoded text. Direct bounded stack/pool UTF-8 output for char also fixes pre-existing surrogate encoding and full-width integer boundary mismatches exposed by differential tests. |
| Aggregate/runtime metadata | `func.c:1944` sumStep, `:2079` countStep keep compact aggregate state; compiled native instructions/metadata live with the program. | DISTINCT membership used a per-row captured predicate and non-string aggregates allocated unused builders. Replace those with direct checks and needed-only storage. Share fixed immutable instruction templates; reuse existing projection names when no star expansion is needed. |
| Query row stages | `select.c:1193` `selectInnerLoop`; `vdbe.c:3036` `OP_Column`, `:6513` `OP_Rewind`, `:6651` `OP_Next` project from cursor state. | Single-source queries copied candidates through a one-row join and another list; filters and ungrouped stages built parallel containers. Retain the owned candidate list, compact WHERE results in order, allocate exact projection arrays, and append simple projections directly. Existing full evaluation, Tick, sort/group and OFFSET/LIMIT behavior is retained. |
| Decoding and row lookup | Native `OP_Column` reads demanded fields using cursor/header metadata. | Complete ordinary rowid records were decoded into one array and mapped into another. Reuse the owned decoded array when there are no generated columns, restoring REAL affinity and the rowid alias in place. Short/reordered/generated rows retain full mapping. Index row metadata directly instead of allocating interface enumerators; acquire encoding once per scan. |
| Read-side syntax reuse | Native view/schema preparation does not need a public owned concrete syntax tree. | Read-only view and row-expression compilation now use M5's validated execution parser. Grammar, semantic binding and authorization remain active; no resolved view plan is cached. |

These changes are in [Statement.cs](../../src/PumaDB/Api/Statement.cs),
[Database.cs](../../src/PumaDB/Api/Database.cs),
[Database.Transactions.cs](../../src/PumaDB/Api/Database.Transactions.cs),
[VmMachine.cs](../../src/PumaDB/Vm/VmMachine.cs),
[ExpressionRuntime.cs](../../src/PumaDB/Vm/ExpressionRuntime.cs),
[SqlProgram.cs](../../src/PumaDB/Vm/SqlProgram.cs),
[SqlRow.cs](../../src/PumaDB/Vm/SqlRow.cs),
[Database.Query.cs](../../src/PumaDB/Api/Database.Query.cs) and the read paths of
[Database.Storage.cs](../../src/PumaDB/Api/Database.Storage.cs). Native references
are to the same [pinned source](../../vendor/sqlite/source/src) used by earlier gates.

The managed query engine still materializes complete result stages before the
first row. The changes remove redundant containers and work within that design;
they do not establish native cursor execution, lazy column decoding or planner
parity. Keeping those boundaries explicit also preserves current error,
interruption and volatile-expression evaluation behavior during this gate.

## M6 paired execution measurements

The new [managed runner](../../benchmarks/PumaDB.SqlBench/ExecutionBench.cs) and
[native helper](../../tools/native/execution-benchmark.c) use the public prepared
execution APIs. Each side receives an identical copy of a checkpointed native
WAL fixture with 1,000 rows, `t(id INTEGER PRIMARY KEY, value INTEGER NOT NULL)`,
and `value = id * 3`. Page size is 4 KiB, cache size 128 pages, mmap is disabled,
and the run is single-threaded with four warmups and seven alternating pairs.
The fixture SHA-256 is
`210454b0deae9e70172504c81a979e3e11e1b985d44be87e5a0266f89cf215a9`.

Prepare/finalize, file copies, open/close and transaction setup are outside timing.
Execution batches bind changing integers where applicable, Step through all rows
and Done, consume every typed Int64 result, and Reset the retained statement.
Native uses one batch call into original bind/step/column/reset APIs; managed
uses public Statement methods and includes its row ownership and reprepare
checks. Full untimed replay before and after each timed batch checks every cell's
type and exact value, row order/count and metadata. Timed sums and row counts are
checked too. Count/sum/integrity verification follows sequential connection
handoff. Managed allocation counts are GC bytes, not a native memory comparison.

Table workloads retain an explicit read snapshot. The arithmetic expression runs
both with that snapshot and under autocommit, exposing lifecycle work even though
the expression itself has no source. Narrow scans run with and without ORDER BY:
native can satisfy rowid ordering through the table traversal, while managed
still uses its ordering stage. The wide projection has no ORDER BY. Natural
rowid order is a checked property of this fixture, not a general unordered SQL
result guarantee. Metadata timing prepares once and performs 10,000 pairs of
name-at-index-100 and index-for-UTF8-`:tail` calls without executing SQL; sparse
slots and the first spelling of a numeric alias are checked outside timing.

The preserved M6 before assembly has SHA-256
`2ff3449d4c08f5b96ce131f08044e371247500831fb6f4523462fcc91c515e44`.
The before (`benchmarks/results/reanalysis-m6-before.json`) and
after (`benchmarks/results/reanalysis-m6-after.json`) reports record loaded
native library/helper hashes, actual assembly hashes, raw ranges, per-repeat
GC/allocation counts and fixture details. The final managed assembly SHA-256 is
`62248fcb56fa42dac9f7e0fa3fd47067b6277af8fbdd347a3b4f66a62b2123db`.
All three native helper source hashes match. The native library was rebuilt
between captures: before SHA-256 is
`5d4435d159a20f2ebffa2cd8f5ff6d439f336c7b41efc711ec31992b98344585`,
after is `ff9e599a8af807d2863782330cda68e505e6a1c068aa4a2d567f8f489e16c852`.
Both use the pinned source and reported build flags. Native timing variation is
included in the ratios; the managed medians are shown independently.

| Workload | Batch | Managed ms before → after | Slowdown before → after | Managed bytes/batch before → after |
| --- | --- | ---: | ---: | ---: |
| Arithmetic expression, held read | 10,000 executions | 7.1596 → 3.2465 | 8.376× → 3.770× | 20,240,000 → 3,840,000 |
| Arithmetic expression, autocommit | 10,000 executions | 18.8546 → 3.4243 | 22.007× → 3.926× | 20,240,000 → 3,840,000 |
| Primary-key lookup, held read | 10,000 executions | 14.4370 → 7.7779 | 9.338× → 5.003× | 35,680,000 → 11,680,000 |
| Narrow scan, ORDER BY rowid | 10 passes / 10,000 rows | 5.8869 → 2.9775 | 21.217× → 10.444× | 17,344,240 → 7,249,280 |
| Narrow scan, unordered | 10 passes / 10,000 rows | 2.4798 → 1.1788 | 8.932× → 4.083× | 11,345,680 → 4,191,600 |
| Sixteen-column projection, unordered | 5 passes / 5,000 rows | 10.3759 → 5.9739 | 10.180× → 6.120× | 29,806,232 median → 5,095,800 |
| Sparse parameter name/index | 20,000 API calls | 120.0324 → 0.4948 | 922.730× → 3.124× | 147,200,000 → 320,000 |

These are prepared read-only integer diagnostics. They exclude SQL preparation,
writes, commits and checkpoints. The wide profile measures expression dispatch
and row materialization as well as result access. The source comparison proves
that the removed objects/work existed; these paired results measure their
combined effect and cannot assign a percentage to each individual fix. All seven
managed after sample ranges are below their corresponding before ranges.

The arithmetic workloads now allocate 384 bytes/execution instead of 2,024,
and primary-key lookup allocates 1,168 instead of 3,568. Removing the unnecessary
source-free execution refresh brings autocommit expression time close to the held
read profile. Parameter metadata drops from 147.2 MB to 320 KB/batch: the remaining
32 bytes/name-index pair are the decoded lookup string. Its native median also
moved from 0.1301 to 0.1584 ms, so the ratio change should not be read as a precise
295-fold managed speedup; the managed batch itself fell from 120.0324 to 0.4948 ms.

Ordered scanning remains 10.444× native versus 4.083× without ORDER BY. The native
fixture scan already has rowid order, whereas managed sorts materialized rows.
Avoiding that sort requires planner order propagation and is recorded for M8.
The other residual ratios similarly remain explicit: these improvements do not
establish execution or planner parity.

## M6 validation and residual targets

Validation passed: **841 tests** in the full suite, followed by **18 targeted VM
tests** including four additional char output boundaries covering stack/pool
sizes. The final solution build had zero warnings/errors; the complete native
helper build/smoke checks and generator/source verification also passed. The new
[statement tests](../../tests/PumaDB.Tests/StatementOptimizationTests.cs) cover
sparse numeric aliases, binding/reset/implicit restart, source-independent
execution without VFS calls and lowered schema limits. The
[runtime tests](../../tests/PumaDB.Tests/VmRuntimeOptimizationTests.cs) compare
scalar/vector comparisons, affinity/collation, IN/BETWEEN/CASE and touched
functions/aggregates with native; they also check scalar allocation, single
argument evaluation, result ownership/conversion and interrupted reuse. The
[query tests](../../tests/PumaDB.Tests/SqlQueryOptimizationTests.cs) exercise
filters/order/DISTINCT, BINARY grouping, aggregates, joins/correlation/limits,
ordinary/short/reordered/generated records and independent result lifetimes.
Existing schema-reprepare, transaction cleanup, active RETURNING, Busy and
interruption tests remain part of the full gate.

| Remaining target | Evidence and constraint | Next justified step |
| --- | --- | --- |
| Streaming cursor execution and demanded columns | SELECT still materializes payloads, decoded rows and projections before first Step, including rows later removed by LIMIT; native cursor/OP_Column code consumes rows/fields as needed. This is a confirmed design difference, not a measured timing fraction. | Design cursor/snapshot/result lifetimes with Reset/finalize, errors, progress callbacks, volatile expressions and correlated subqueries. Preserve the current full-traversal corruption coverage before replacing ReadTable with incremental cursors. |
| Prepared expression and column binding | Evaluation still walks AST types/string operators and repeatedly resolves names, affinity/collation, function names and CAST types; native instructions bind much of this metadata once. | Measure typed expression lowering and bound column/function/type slots with scope, alias, outer-reference and schema-reprepare invalidation. Avoid unscoped name caches. |
| Ordering/grouping structures | ORDER owns key arrays and repeats comparison metadata work; GROUP/DISTINCT materialize keys, and aggregate DISTINCT uses linear membership. The ordered/unordered scan pair isolates a workload difference, not every sorter cost. | Profile key construction/comparison and memory growth, then design cached key metadata and semantics-correct hashing/spilling. Recognizing natural rowid order and eliminating the sort is an M8 planner target. |
| Existing non-BINARY grouping correctness | The baseline key comparer uses default BINARY record metadata for GROUP BY and DISTINCT. A NOCASE column containing `A` and `a` is split into two managed groups while native combines it. This pre-existing issue surfaced in new tests; allocation changes do not fix it. | Carry explicit key collations through grouping/DISTINCT in M8 semantic coverage. Current stage-preservation tests request BINARY explicitly; they do not claim general grouping parity. |
| Text and vector expression paths | True row values still allocate arrays; LIKE/GLOB own rune arrays/memo dictionaries, and trim/substr build rune sequences and text. | Add focused workloads for vector storage, Unicode/NUL/error semantics and adversarial patterns before replacing those representations. No text-function speedup is inferred from integer execution timings. |
| Repeated view and join reads | Views still compile during resolution/read; nested-loop joins rebuild the decoded right side for each left row. | Measure reuse with explicit statement/snapshot lifetime while preserving volatile values, authorization and correlation. |
| Parameter lookup and fixed execution overhead | Name lookup still scans tokens and UTF-8 index lookup decodes one string; instruction dispatch, Tick and scope checks remain. | Use the new metadata diagnostic to decide whether canonical byte names or prebuilt index-to-name metadata merit retained storage; measure remaining execution overhead before changing checks or callback boundaries. |

M6's measured avoidable overhead is resolved, with the remaining ratios, source
differences and future targets recorded above. Its gate passed after the final
paired review and correctness/build checks, before the M7 audit began. M7 was
not audited or optimized during the M6 gate.

## M7 source comparison and findings

This gate covers mutation execution, constraints/triggers, schema maintenance,
incremental BLOB access and image/backup interfaces. It follows the completed
M6 gate and does not extend into the M8 planner work.

| Area | SQLite original | Initial C# cost and verified bounded change |
| --- | --- | --- |
| Mutation column mapping | `insert.c:1077`–`:1092` maps supplied columns, `:1366` skips INTEGER PRIMARY KEY defaults, `:1476`/`:1546` compute generated values; `sqlite3GenerateConstraintChecks` starts at line 1891. | INSERT built a name/value dictionary and repeated column lookup for each row. Resolve a statement-local ordinal/presence map once, retain owned supplied values, and select an expression callback only when defaults/generated/CHECK expressions exist. UPDATE assignment names and row construction avoid redundant arrays/delegates. Differential work also restores native first ordinary duplicate column/last rowid alias behavior, suppresses INTEGER PRIMARY KEY defaults, and computes generated values once after rowid selection. |
| Mutation candidate discovery | `update.c`/`delete.c` use WHERE planning and cursor seeks while retaining mutation identities when needed. | Even simple primary-key UPDATE/DELETE decoded every table row. Reuse the existing bounded equality-seek candidate path for eligible single-source mutations; retain predicate checks, queued identities, row reload, triggers and fallback scans. A local alias/table/schema proof prevents trigger OLD/NEW or outer-row predicates from being mistaken for target-column keys. Differential tests cover qualified trigger references and mutation visibility. |
| Trigger dispatch | `trigger.c:50` `sqlite3TriggerList`, `:1402`/`:1474` generated row-trigger programs. | Empty dispatch built LINQ closures/concatenations/filter snapshots. Collect matching triggers lazily, preserving temp-before-target order and a complete snapshot before execution. Retain validated raw trigger parses in a weak-key cache tied to the trigger definition, checking statement count/text; compilation, name resolution and authorization still run per fire. No resolved trigger program is cached. |
| Conflict/index keys | `insert.c` constraint checks; `delete.c:968` `sqlite3GenerateIndexKey` uses prepared key metadata/registers. | Conflict checking allocated filtered index lists, captured prefix evaluation and repeated suffix searches. Direct loops retain all prefix evaluations before NULL handling, synthetic primary-key priority, collation and conflict semantics. IndexValues/IndexFields allocate exact arrays instead of intermediate Lists; no persistent cache is added over mutable schema definitions. |
| Table resolution and row replacement | `build.c:338`/`:409` table lookup; `update.c:1064` onward updates indexes and avoids physical base-row deletion when the rowid is unchanged. | Every resolution sorted schemas; every update deleted and reinserted the table row and decoded an unchanged rowid uniqueness hit only to exclude it. Use direct explicit/temp/main/attached traversal with original view/trigger scope, omit that self-hit probe, and remove only secondary keys before same-rowid UpsertTable. Changed rowids and WITHOUT ROWID retain DeleteRow/WriteRow; generation invalidation, undo and index reevaluation remain. |
| Foreign-key validation | `fkey.c:320` `fkLookupParent`, `:889` `sqlite3FkCheck`, `:1419` `sqlite3FkActions` generate affected-key checks and deferred counters. | Current-image validation used per-child closures and a child×parent scan. INTEGER PRIMARY KEY parents now use a validation-local rowid set, requiring parent affinity to produce an Integer exactly as native OP_MustBeInt does; rounded REAL endpoints remain rejected. General keys retain their semantic comparison. Full current-image scope and deferred timing remain, so this does not implement native incremental FK validation. |
| Prepared control commands | `build.c:5325`/`:5361` compile transaction commands into execution instructions. | Control/schema execution parsed already checked SQL again and stored unused string argument arrays. Retain the original immutable token list and use new local token cursors for semantic/control/schema execution; byte offsets, grammar/limit checks and authorization are retained. |
| Full rollback after a pager failure | `build.c:5361` emits transaction termination rather than loading table schema. | A realistic BLOB undo-write fault exposed that preparing full ROLLBACK tried to refresh the failed pager before recovery. A narrow full-rollback proof now bypasses that refresh, including with a lowered schema-object limit, while preserving parser/compiler/VM checks and the ROLLBACK TO path. |
| Schema entry and index creation | `build.c:1436` emits OP_NewRowid; `:3851`/`:4554` fill the newly created index. | New schema entries copied every catalog record just to find the largest rowid, and CREATE INDEX rebuilt every index on the table. Use bounded LastRowId descent and rebuild only the refreshed catalog's new index object; existing indexes and rollback validation remain. |
| ADD COLUMN | `alter.c:337`, especially the scan guard near line 473, scans stored rows only when new constraints/STRICT checking require it. | Managed ADD COLUMN always decoded and validated all rows. Skip that scan for ordinary nullable additions; conservatively retain it for any resulting CHECK, a new generated NOT NULL column, or STRICT tables. Short existing records still receive defaults when read. |
| Schema rewrite temporaries | `alter.c` rename routines operate on token-associated SQL. | Helper parsing created unused CST nodes; token loops allocated keyword arrays/delegates; untouched definitions still encoded/rebuilt strings. Use the validated execution parser, shared keyword tables, one quoted replacement and lazy rewrite buffers. Iterate the stable catalog snapshot directly; DROP COLUMN shifts the owned decoded array and encodes its surviving span. |
| BLOB ownership | `vdbeblob.c:381` `blobReadWrite` calls ranged B-tree payload access; writes use `sqlite3BtreePutData` at `btree.c:11513`. | Open/Reopen duplicated an already owned field, and Write copied its staged bytes again into a value. Retain immutable decoded storage and transfer one private staged buffer to an owned value; publish it only after successful Upsert. Whole-record rewriting remains. Range/expiration/rollback and TEXT bytes/encoding/BOM rules are preserved. |
| PRAGMA and image copies | `pragma.c` result/integrity generation; `memdb.c:750` serialization allocates output then copies complete pages. | PRAGMA results built intermediate Lists and repeated text/encoding lookup. Use exact result arrays and local hoists; integrity encoding is read after structural-error handling. Serialize skips redundant zero-initialization before overwriting every byte. These are source-proven removed costs without separate paired attribution. |

Changes map to [Database.Dml.cs](../../src/PumaDB/Api/Database.Dml.cs),
[RowConstraints.cs](../../src/PumaDB/Schema/RowConstraints.cs),
[Database.Storage.cs](../../src/PumaDB/Api/Database.Storage.cs),
[Database.Transactions.cs](../../src/PumaDB/Api/Database.Transactions.cs),
[Database.cs](../../src/PumaDB/Api/Database.cs),
[SqlProgram.cs](../../src/PumaDB/Vm/SqlProgram.cs),
[Database.Schema.cs](../../src/PumaDB/Api/Database.Schema.cs),
[Database.Maintenance.cs](../../src/PumaDB/Api/Database.Maintenance.cs),
[Database.Pragma.cs](../../src/PumaDB/Api/Database.Pragma.cs),
[DatabaseImage.cs](../../src/PumaDB/Maintenance/DatabaseImage.cs) and the internal
owned-byte factory in [SqlValue.cs](../../src/PumaDB/Values/SqlValue.cs). Native
references use the same [pinned source tree](../../vendor/sqlite/source/src).

Backup and deserialization were also compared with `backup.c` and `memdb.c`.
The existing source snapshot, retained schema/connection ownership, destination
publication and caller-image copy contracts remain. No unmeasured backup speedup
or cross-page-size/concurrency improvement is claimed. VACUUM continues to use
the M4 structural rebuild design.

## M7 measurement boundaries and results

The M7 reports use the preserved final M6 assembly as their before revision:
`62248fcb56fa42dac9f7e0fa3fd47067b6277af8fbdd347a3b4f66a62b2123db`.
The final managed assembly is
`233c6ac73f10d8848c0e6019e4a31c592cadd56b40d55fe997358079bb52744e`.
All six M7 reports and the two overall SQL reports use the same final harness,
matching metadata for all five SQL native helpers, and native library SHA-256
`7b759cf88373113c7096d26f92695608748a781f7f24be2955169908f3a15bed`.
Final captures replace initial runs whose nested native metadata was stale.
Actual loaded assembly hashes distinguish revisions; the harness's working-tree
source hash alone does not identify the archived before assembly.

Runs use four full warmups followed by seven serial alternating pairs, identical
copies of native-created checkpointed WAL databases, 4 KiB pages, cache size 128,
no mmap and disabled automatic/close checkpoints. Ratios use managed/native
medians; raw samples, allocations and actual build/fixture hashes remain in the
reports. Allocations below are median managed GC bytes per batch, not native
memory. Each result is verified independently of the timed consumption.

The [default SQL runner](../../benchmarks/PumaDB.SqlBench/Program.cs) provides
simple-write durability measurements. Execution profiles prepare statements
outside timing. Batched inserts include BEGIN and final COMMIT on both engines;
single inserts include each statement's commit. Prepare and point-query rows are
controls from earlier layers, not new M7 optimization targets. The lookup control
starts BEGIN outside timing and includes its first read within the batch.

| Default SQL profile | Batch/fixture | Managed ms, before → after | Slowdown, before → after | Managed bytes/batch, before → after |
| --- | --- | ---: | ---: | ---: |
| Prepare/finalize control | 2,500 prepares | 3.8426 → 3.9553 | 3.854× → 3.936× | 9,520,176 → 9,520,176 |
| Primary-key read control | 10,000 lookups | 7.6565 → 7.3042 | 4.630× → 4.483× | 11,681,128 → 8,641,128 |
| Batched insert, NORMAL | 1,000 inserts and one commit | 6.4012 → 5.6185 | 34.846× → 29.370× | 16,512,720 → 14,309,832 |
| Batched insert, FULL | 1,000 inserts and one commit | 6.4255 → 5.7692 | 28.672× → 23.751× | 16,512,720 → 14,309,832 |
| Individual insert/commit, NORMAL | 100 inserts/commits | 1.2812 → 1.1515 | 2.217× → 2.036× | 939,472 → 719,472 |
| Individual insert/commit, FULL | 100 inserts/commits | 4.2253 → 4.3747 | 1.300× → 1.308× | 939,472 → 719,472 |

Reports: before SQL (`benchmarks/results/reanalysis-m7-before-sql.json`) and
after SQL (`benchmarks/results/reanalysis-m7-after-sql.json`).
Final count/sum and native integrity checks follow each result through sequential
connection handoff.

The prepare control is 2.9% slower in managed median, with unchanged allocations
and overlapping raw ranges (3.764–4.387 ms before, 3.920–4.089 ms after); no M7
prepare speedup is claimed. FULL individual commits also show no speedup:
managed medians are 4.2253→4.3747 ms and native medians 3.2510→3.3448 ms, with
substantial overlap and synchronization variation. Reduced allocations do not
establish lower elapsed time in that profile. NORMAL individual commits and the
batched managed medians improve; their exact ratios still depend on native
medians in each capture.

The [DML runner](../../benchmarks/PumaDB.SqlBench/DmlBench.cs) and
[native helper](../../tools/native/dml-benchmark.c) isolate prepared mutation work
inside BEGIN IMMEDIATE. BEGIN, prepare/finalize and final COMMIT are outside
timing on both sides. Per-statement undo/savepoint work, constraints, indexes,
triggers and execution checks remain inside. Every operation must return Done,
change exactly one top-level row and reset successfully; total changes account
for trigger writes, and final insert rowids are checked. Foreign keys are enabled
on both engines. All resulting cells/types/default/generated fields, audit rows
and parent keys are verified outside timing, followed by native forced-index
scans, foreign_key_check and integrity_check on the committed result. The
profiles use successful valid writes; error/rollback paths are tested separately.

| Held-write DML profile | Batch/fixture | Managed ms, before → after | Slowdown, before → after | Managed bytes/batch, before → after |
| --- | --- | ---: | ---: | ---: |
| STRICT/CHECK/default/generated/unique insert | 1,024 inserts | 14.1541 → 13.1617 | 55.434× → 52.929× | 49,876,248 → 46,695,440 |
| AFTER INSERT audit trigger | 1,024 inserts and 1,024 audit rows | 15.9386 → 12.2244 | 29.398× → 22.250× | 43,860,768 → 31,510,696 |
| Indexed update retaining rowid | 1,024 updates over 128 rows | 36.6490 → 10.9969 | 129.884× → 39.599× | 88,565,232 → 29,509,104 |
| Indexed update changing rowid | 1,024 updates over 128 rows | 37.0063 → 13.2706 | 107.135× → 38.007× | 88,540,656 → 38,118,896 |
| Child insert with parent PK reference | 512 inserts / 128 parents | 279.1812 → 16.0545 | 2,879.373× → 161.083× | 106,104,200 → 76,776,840 |

Reports: before DML (`benchmarks/results/reanalysis-m7-before-dml.json`) and
after DML (`benchmarks/results/reanalysis-m7-after-dml.json`).
The STRICT table stores default 7 and generated `value*2`, with a unique value
index. The trigger stores `value+1` in its audit table. Update profiles keep one
secondary index and use deterministic rowid/value sequences. Managed before/after
sample ranges are disjoint in all five DML profiles. The FK workload directly
exposes repeated whole-image validation and parent search; it does not measure
only a single key lookup. Its reduction from 279.1812 to 16.0545 ms supports the
bounded fix, but the remaining 161.083× is the total workload ratio, not an
isolated attribution to one remaining loop. The two update profiles similarly
combine candidate discovery, constraints, index mutation and statement undo.

The [maintenance runner](../../benchmarks/PumaDB.SqlBench/MaintenanceBench.cs) and
[native helper](../../tools/native/maintenance-benchmark.c) also hold an explicit
NORMAL write transaction with BEGIN/COMMIT outside timing. BLOB open/close and
input buffer creation are excluded. BLOB timing contains 256 writes of 32 bytes
into a 64 KiB value at identical offsets, with one native batch boundary. DDL
includes prepare/execute/finalize in both engines. Complete BLOB bytes, table
rows and added-column defaults are verified, and native forced scans check all
existing and newly created indexes. These profiles do not measure commit
durability. Nullable ADD COLUMN adds INTEGER fields with DEFAULT 7.

| Held-write maintenance profile | Batch/fixture | Managed ms, before → after | Slowdown, before → after | Managed bytes/batch, before → after |
| --- | --- | ---: | ---: | ---: |
| BLOB 32-byte range writes | 256 writes / 64 KiB value | 9.0927 → 8.6890 | 115.524× → 94.703× | 171,047,728 → 154,264,368 |
| Nullable ADD COLUMN | 8 additions / 128 rows | 0.4901 → 0.1814 | 4.703× → 1.713× | 1,928,448 → 350,576 |
| Nullable ADD COLUMN | 8 additions / 1,000 rows | 2.4535 → 0.1852 | 22.406× → 1.651× | 11,470,968 → 350,576 |
| CREATE INDEX with two existing indexes | 1 creation / 1,000 rows | 2.0859 → 0.5032 | 21.302× → 5.737× | 4,036,816 → 981,088 |

Reports: before maintenance (`benchmarks/results/reanalysis-m7-before-maintenance.json`)
and after maintenance (`benchmarks/results/reanalysis-m7-after-maintenance.json`).
BLOB allocation drops by 16,783,360 bytes per batch (9.8%), but the managed median
improves only 4.4%, from 9.0927 to 8.6890 ms. Managed ranges overlap:
8.973–9.462 ms before and 8.457–9.660 ms after. Native medians move from 0.0787 to
0.0918 ms, explaining much of the ratio change from 115.524× to 94.703×. This is
a modest median saving, not evidence of a strong BLOB throughput improvement.
Afterward, each 32-byte write still allocates about 603 KB because it rewrites
the owned record and storage structures.

ADD COLUMN's managed after medians are nearly independent of the 128 versus
1,000 stored rows, consistent with removing the unnecessary scan for this
nullable addition. CREATE INDEX benefits from building only the new index, but
its raw after range is 0.491–1.869 ms around a 0.503 ms median; before is
1.877–2.282 ms. The native before samples also include a 1.459 ms outlier around
a 0.098 ms median. These raw samples support reporting the median result with
variation, not promising its exact ratio on every run.

## M7 validation and residual targets

The final Release solution build completed with zero warnings/errors and all
914 tests passed. Focused coverage includes mapped INSERT defaults/generated/
duplicate fields, trigger ordering and mutation visibility, constrained/indexed
updates and rollback, FK numeric/NULL/blob boundaries plus deferred/self/composite
collation cases, and temp/main/attached resolution. Maintenance checks cover
ADD COLUMN constraint failure/rollback, old short records and WITHOUT ROWID
DROP COLUMN, Unicode rewrites, schema rowid allocation, BLOB/TEXT ownership and
staged-write failure, and serialized image ownership. Existing transaction,
trigger, backup and fault suites remain part of the full gate.

New tests are in [DmlOptimizationTests.cs](../../tests/PumaDB.Tests/DmlOptimizationTests.cs),
[SqlWriteStorageOptimizationTests.cs](../../tests/PumaDB.Tests/SqlWriteStorageOptimizationTests.cs)
and [SqlMaintenanceOptimizationTests.cs](../../tests/PumaDB.Tests/SqlMaintenanceOptimizationTests.cs).
They include trigger NEW-qualified UPDATE/DELETE/SELECT, no-match/read-snapshot
ownership, changed authorizer decisions after raw parse reuse, trigger replacement
and rollback, and generated evaluation after rowid assignment. The trigger cache
retains the previous default parser-limit invocation; current semantic limits,
resolution and authorization are rechecked by compilation on every fire.
FK endpoint tests require Integer storage after parent affinity, preserving native
OP_MustBeInt behavior even when floating-point comparison would round to an
integer endpoint.

The BLOB fault fixture forces private undo-store scratch output and injects a
write failure; it verifies recovery through public `Execute("ROLLBACK")`,
unchanged stored bytes and a fresh-handle retry. It does not claim cache pressure
itself forces WAL output.
[RollbackRecoveryTests.cs](../../tests/PumaDB.Tests/RollbackRecoveryTests.cs) covers
fresh and reprepared recovery after failure, string/UTF-8 and quoted
transaction-name forms, leading semicolons, lowered schema limits, and unchanged
syntax/SQL-length/opcode limits and ROLLBACK TO behavior. Full ROLLBACK alone
bypasses schema refresh after parser validation; statement compilation, execution
limits and transaction checks remain.

| Remaining target | Evidence and boundary | Next justified step |
| --- | --- | --- |
| Incremental foreign-key work | Managed validation still reloads the complete child/parent image at statement or commit boundaries. Native checks affected keys and maintains deferred counters. The local rowid set removes one nested search but not repeated full-image work; the fixture remains 161.083×. | Design transaction/undo-aware affected-key checks and deferred counters, preserving self-reference, cascades, parent mutations, conflict actions, savepoints and rollback. General composite/non-rowid parent searches also need indexed matching with exact affinity/collation. |
| Ranged BLOB payload access | Every small managed BLOB write still encodes and reinserts the whole record, including overflow/free-list work; native accessPayload touches the requested range. The fixture remains 94.703× and allocates 154,264,368 bytes per batch. | Add a corruption-safe payload cursor with offset reads/writes, overflow traversal, snapshot/rollback restoration and content-version invalidation. Buffer-copy removal alone cannot make work scale with changed bytes. |
| Statement undo and index mutation | Each write retains statement atomicity state; secondary keys are deleted/reinserted even when unaffected. M4 structural delete/balance costs propagate into SQL writes. Constrained insert remains 52.929× and same-rowid update 39.599×; these are whole-profile measurements. | Measure undo metadata and changed-key analysis; retain rollback guarantees. Bind immutable mutation/key metadata with correct schema invalidation before skipping unchanged keys or replacing structural algorithms. |
| Schema and trigger compilation | SchemaChanged reloads/parses the catalog; trigger raw grammar is now retained per definition, but bodies still compile/authorize per fire. | Measure catalog-owned syntax and prepared trigger programs with explicit cookie/generation, limits, callback, attached-schema and rollback invalidation. No broad semantic cache is justified by these fixtures. |
| Index build, integrity and full rewrites | CREATE INDEX still materializes/sorts keys; integrity compares materialized record/key sets. DROP COLUMN and VACUUM retain full-tree materialization. | Design bounded sorter/cursor pipelines with existing corruption coverage and atomic publication. Treat these as separate algorithmic targets, not unmeasured fractions of this gate's timings. |
| Backup and images | Backup retains equal-page-size and shared-session serialization contracts; Deserialize creates an extra temporary connection pager. Serialize still copies pages for owned snapshot output. | Profile setup/concurrency before changing constructors or gates; preserve stable source snapshots, destination exclusion, fault rollback and caller ownership. No paired speedup is claimed for these unmeasured paths. |

M7's measured avoidable overhead is resolved, with structural differences and
remaining workload ratios explicitly retained above. Its gate passed after the
final correctness/build checks and paired review. All M1–M7 gates are complete;
no later milestone was started during this gate.

## Overall original-to-final SQL comparison

These separate paired captures run the original pre-M1 assembly
`986f789c60599e07268db3f2f57bfe0070174ccaac7ea72f30e289bc5dbc4986`
and the final M7 assembly `233c6ac73f10d8848c0e6019e4a31c592cadd56b40d55fe997358079bb52744e`
through the same final default SQL harness and native library identified above.
The same transaction, validation and ownership boundaries apply. This measures
the combined audit on six representative workloads; it does not aggregate or
multiply the milestone microbenchmark ratios.

| Overall SQL profile | Batch/fixture | Managed ms, before → after | Slowdown, before → after | Managed bytes/batch, before → after |
| --- | --- | ---: | ---: | ---: |
| Prepare/finalize | 2,500 prepares | 8.0482 → 3.9235 | 8.094× → 3.942× | 19,838,088 → 9,520,176 |
| Primary-key read | 10,000 lookups | 14.3292 → 7.2075 | 8.946× → 4.424× | 35,591,680 → 8,641,128 |
| Batched insert, NORMAL | 1,000 inserts and one commit | 12.6301 → 5.6397 | 64.210× → 29.951× | 29,604,816 → 14,309,832 |
| Batched insert, FULL | 1,000 inserts and one commit | 12.6585 → 5.5901 | 55.133× → 25.808× | 29,604,872 → 14,309,832 |
| Individual insert/commit, NORMAL | 100 inserts/commits | 1.5285 → 1.1612 | 2.656× → 2.031× | 1,433,784 → 719,472 |
| Individual insert/commit, FULL | 100 inserts/commits | 4.6756 → 4.0872 | 1.394× → 1.327× | 1,439,384 → 719,472 |

Reports: original before (`benchmarks/results/reanalysis-overall-before-sql.json`)
and final after (`benchmarks/results/reanalysis-overall-after-sql.json`).
Managed prepare and lookup medians fall by about half; batched insert medians
fall by about 55%. These gains persist with the same harness/native boundary and
substantially lower managed allocations. NORMAL individual-commit managed time
falls by about 24%. FULL individual commits remain sensitive to synchronization:
native medians change from 3.3544 to 3.0807 ms while managed medians change from
4.6756 to 4.0872 ms. Its ratio change cannot be attributed entirely to managed
engine work, and a 1.327× result on this sync-heavy fixture does not establish
CPU execution parity. No single overall engine slowdown is inferred from these
workloads or from the narrower diagnostic ratios.

## Priorities after the audit

These priorities combine measured residual workloads with confirmed source
differences. The total ratios do not isolate how much time belongs to a proposed
component, and they must not be summed.

1. **Incremental foreign-key validation:** the 161.083× held-write fixture and
   repeated full-image work justify transaction/undo-aware affected-key checks
   and deferred counters, including indexed composite-key matching.
2. **Ranged BLOB writes:** the 94.703× fixture and 154 MB allocated per batch
   justify changing the full-record rewrite algorithm, with overflow, ownership,
   rollback and content-version guarantees designed together.
3. **Mutation/index and statement-undo work:** investigate the 39.599× same-rowid
   update and 52.929× constrained insert totals using separate counters/profiles;
   evaluate unchanged-key maintenance and bounded undo metadata before assuming
   either explains the full remaining cost.
4. **Streaming and prepared execution metadata:** M6's residual unordered scan
   4.083×, wide scan 6.120× and point lookup 5.003× support cursor/lazy-column and
   prebound expression work. Natural-order recognition and the documented
   pre-existing non-BINARY grouping issue belong to M8 planner/semantic coverage.
5. **Bounded schema/trigger metadata and lock structures:** measure retained
   syntax/compiled metadata with complete invalidation and authorization rules;
   separately design a higher-level database-lock protocol for M2's 59.847×
   generic shared-owner churn. Neither an unsafe generic-range syscall elision
   nor a broad semantic cache follows from these measurements.
