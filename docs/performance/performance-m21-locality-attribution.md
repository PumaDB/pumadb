# M21.9–M21.10 source attribution and experiment decisions

The comparison starts from the completed M21.6–M21.8 engine (`b42250b6…`),
using the pinned SQLite 3.54.0 source. The final measurements and qualification
are in [the locality report](performance-m21-locality.md). No public API,
file format, durability setting or default memory limit changes here.

## RTREE

SQLite's [nodeAcquire, nodeGetCoord and nodeRowidIndex](../../vendor/sqlite/source/ext/rtree/rtree.c)
use a node hash, packed big-endian coordinates and a linear cell-stride rowid
search. PumaDB already retains owned packed node images, hoists node spans in
ordinary scans, decodes coordinates on demand and retains a cleared ordinary
cursor. The mutation side already reuses decoded nodes and patches dirty cell
suffixes. Neither a second decoded graph nor eager query-specific structures
is justified by this comparison.

The retained compact-cache experiment makes `CachedNode` its own doubly linked
LRU entry. This removes one `LinkedListNode` object per entry, the extra `Value`
indirection and generic list-membership checks. Two existing leaf/branch queues
remain, with the same leaf-first eviction policy and conservative charge formula.
No coordinate array is added. Exact rowid searches borrow `Data.Bytes` once per
leaf; column zero avoids a redundant refresh through the `RowId` property.

Packed snapshots are independent of mutable cache bookkeeping and decoded write
nodes. Image changes still clear admissions; rollback epochs, callback cycle
checks, all-coordinate validation and mutation/read exclusion remain. The new
queue test traverses both directions' relationships, exact dictionary membership
and byte charges after real thrashing, retained readers and rollback. Native
`rtreecheck()` verifies the resulting on-disk trees.

The instrumented original-family comparison (`benchmarks/results/m21-locality-work-manifest.json`)
has identical work counts: 524,600 cache hits, zero evictions, 5,230,930 coordinate
reads, 231,790 shadow reads, 325,860 shadow writes and a 198,996-byte maximum
charged cache. Coordinate-array allocations remain zero. Inclusive cache-phase
time is 10.15 → 8.93 ms over 524,900 calls; acquisition/validation is
54.80 → 53.20 ms over 301,350 calls. These perturbing clocks include setup and
overlap, so they corroborate the mechanism rather than define acceptance ratios.

Default-runtime code generation was also inspected after the original short
history flagged insertion and deletion. Tier0/instrumented/Tier1 transitions
occur in acquisition, admission and mutation methods. An identical-binary
calibration reproduced large timing changes; a separate 30-warmup history keeps
all ten original fixtures and has no repeated >5% flag. A proposed combination
of `AggressiveInlining` queue operations and `AggressiveOptimization` admission
was tested directly against S3 and rejected: it did not reliably improve reads
and worsened some mutation observations. No new JIT attributes are retained.
The original unfavorable results remain in the regression receipt.

The isolated budget ladder changes only the existing allowance in a scratch
build: current/2×/4×, with the same packed representation. Native-created
12,000-row, 512-byte-page trees include 1/2/5 dimensions, zero/one/default pager
caches, first use, full scans, rotating points, held snapshots, reset and rollback.
Instrumented admission/eviction counts and forced-GC retained ownership accompany
the timings. The 2-dimensional broad working set fits at 2×; the 5-dimensional
one needs 4×. Doubling the latter still thrashes. The original ten RTREE scenarios
do not need a wider cache, and defaults are not silently increased. A future
explicit cache-budget option is more promising than a duplicate coordinate graph.

## Callback boundaries

The full 14-case API trace includes setup, callbacks, aggregation, sorting,
distinctness and single/multiple windows. Sampling is biased toward managed
safepoints on macOS; allocation ticks estimate quanta, not individual object sizes.
The full-stack analysis is necessary: the older profiler's literal
`Database.ComputeWindows` filter misses generated iterator names and reported
zero samples. Those empty filtered reports are retained and are not evidence
that windows cost nothing.

The dominant sampled allocations are `SqlValue[]`, window rows, byte arrays,
`SqlRow`, `WindowValues` and row-part structures. Context/delegate setup is small
by comparison. [Managed dispatch](../../src/PumaDB/Api/Database.Functions.cs)
already keeps invocation contexts/delegates at execution or aggregate lifetime,
passes typed `SqlValue` spans, and uses the existing aggregate argument reuse.
Numeric `SqlValue` arguments do not box per call. `OwnedCopy` copies borrowed
values only; result setters are not an unconditional second text/blob copy.
`EndStep` already avoids discarded result transcoding.

SQLite's [VDBE callback opcodes](../../vendor/sqlite/source/src/vdbe.c) pass `Mem`
pointers directly; managed result retention, encoding, auxiliary-data cleanup,
callback depth and error conversion still have real costs. Custom collation
bindings already retain registration entries where the key owner permits it;
UTF-16 comparison still requires the registered UTF-8 callback contract. A global
text conversion cache would add ownership and invalidation cost without evidence
of a common gain. No callback dispatch replacement or register borrowing is
integrated. Multiple-window, recursive SQL, inverse, retained-value and UTF-16
tests remain acceptance controls, with all 14 timings preserved.

The instrumented API family executes 1,701,600 scalar-context and 2,197,800
aggregate-context calls in both builds, with **zero bytes allocated inside either
phase**. Inclusive times are 20.42 → 19.98 ms and 21.84 → 21.84 ms. Context
construction outside those phases still exists; this is specifically evidence
against a per-call boxing/allocation explanation. The
sampled whole-family analysis (`benchmarks/results/m21-locality-api-all-stacks.json`)
retains the allocation types and safepoint caveat.
Both builds also record 1,000,000 direct aggregate argument uses, zero copied
aggregate arguments, 7,142,100 custom collation comparisons and zero converted
collation bytes in these UTF-8 fixtures. This does not assert zero conversion
cost for UTF-16 applications; their encoding and retained-value contracts remain.

## BLOB and storage

SQLite's [sqlite3BtreeTableMoveto and accessPayload](../../vendor/sqlite/source/src/btree.c)
search resident cell offsets, retain a row bookmark and map overflow pages.
PumaDB's range reader/writer already touches only intersecting pages and retains
an overflow map, but its bookmark lookup still called `ReadNode`: every visited
page was copied and every cell materialized. Reopen and unrelated-image refresh
paid that work again.

The retained prototype searches cell pointers and parses only the selected
payload. Existing resident **full** validation facts, keyed by content version,
page bounds and usable size, authorize reuse. A cache miss runs the same full
freeblock, fragment, overlap and row-order validation as before. Read-only layout
facts cannot substitute for this proof. The root walk uses a bounded 64-page
stack path; a cycle set is allocated only for overflow chains. The entire
overflow chain is still checked before any range write. Eviction, mutation and
rollback invalidate physical facts through the existing pager versions.

This changes only BLOB bookmark lookup; ordinary SQL/table/index cursor paths
gain no fields or branches. Early pilots are retained, including their first-use
penalties. Local and overflow first-call timings are kept separate from repeated
open/read/close work and from the original timed BLOB-write loop, which excludes
handle opening. A gain in the new companion is not credited to that original
identity.

Separate `JitInfo` probes explain the final overflow first-open penalty: 58 → 60
compiled methods add approximately 1 ms of compilation, with no GC pause. The
local-payload path compiles one fewer method and retains its cold behavior. This
is an explicit startup tradeoff for removing repeated page/cell materialization,
not a reason to suppress cold observations. The original 448 API/storage loops
and the complete-transfer controls remain independently reported.

Instrumentation confirms that BLOB bookmark setup removes 11 materialized-page
reads from the original maintenance process (55 → 44 across setup and all
workloads); bookmark allocation falls from 162,272 to 115,624 bytes. The original
timed loop already retains an open handle, so its 2,816 writes retain the same
96,440 allocated bytes. This avoids claiming a repeated-open gain for a benchmark
that does not repeatedly open. Inclusive first-use clocks for that tiny 11-call
setup are dominated by compilation and do not qualify throughput.

The backup/transfer process retains exactly 30 backup steps and 31,534,840 bytes
allocated in those steps. Its wider rebuild workloads still materialize 444,260
pages and allocate about 1.24 GB cumulatively across setup, warmups and runs.
These are cumulative allocation totals, not retained memory or backup-only costs.
Rebuild cell/page ownership is a future target; changing mutation graphs to
borrow recycled pages would require a separate ownership design and evidence.

Other paths were reviewed without speculative production changes:

| Layer | Existing optimization and remaining cost | Decision |
| --- | --- | --- |
| Pager/index reads | Intrusive resident cache, content-version layout/record proofs, resident hints and first-integer comparisons already exist. Misses still validate/decode; general text/collation searches retain their semantics. | Reuse proven facts in BLOB lookup; do not add per-cell arrays to every page. |
| Owned cursors | Local rows must copy owned output; overflow output already transfers its owned array. | Preserve caller lifetime guarantees. Borrowing is not an equivalent owned benchmark. |
| Backup | [backup.c](../../vendor/sqlite/source/src/backup.c) also copies page contents. PumaDB holds its source snapshot, writes an atomic destination, advances the schema cookie and repacks differing page sizes. | Do not remove leases, terminal commit work or page-size conversion to improve a ratio. |
| Undo/spill | Eight writable spill buffers, recent-page reuse, bounded pooling and copy-on-write savepoint offsets already exist. Dirty buffers share the same configured undo budget. | Compare equal budgets first; retain existing lifecycle and failure behavior. Wider budgets are separate diagnostics. |
| WAL/locks | Production WAL locks differ from the stronger generic shared-owner churn diagnostic. PSOW capability affects FULL padding/work and is recorded separately. | No shared-owner weakening, checkpoint batching, skipped synchronization or altered native capability. |
| Codecs | Existing bounded varints, first-field shortcuts and wide-record specializations already cover most controls; 67 of 69 passed 1.6× at foundation. | No new SIMD/unsafe/layout path without a demonstrated complete-consumer gain. All short/endian/dense/mixed/NULL/owned controls remain. |

Further candidates are explicit RTREE capacity control for large spatial working
sets, reducing shadow lookup setup after a cache miss, and overflow-map allocation
on repeated BLOB opens. Native's lazy overflow access is not permission to drop
PumaDB's pre-write whole-chain validation. General collation conversion and
owned-cursor copying require a real consumer profile before more state is added.

The 1/2/4 MiB undo-budget lifetime experiment retains the same budget on both
managed builds before comparing sizes. Increasing it adds roughly 2.1–2.3 MB to
the sampled nested-savepoint retained heap in this fixture. Private live spill
buffers are 32 KiB in every profile; all engine-owned counters clear on disposal.
The probe measures ownership, not throughput, and SQLite has no equivalent
budget setting. It cannot justify a larger default. All completed observations
and their native allocator/process-memory distinctions are retained in the
undo manifest (`benchmarks/results/m21-locality-undo-manifest.json`).
