# M0–M3 implementation evidence

The implemented scope is the local macOS foundation and transactional page engine. The
reference is the unmodified SQLite 3.54.0 release identified in
[upstream.json](../../vendor/sqlite/upstream.json). The retained SQL engine, B-trees, managed
connection/statement API and extensions remain M4–M13 work in [todo.md](../todo.md).

## Implemented components and upstream mapping

| Milestone | Implementation | Reference and evidence |
| --- | --- | --- |
| M0 | .NET 10 / C# 14 solution; pinned SDK and NUnit packages; two optimized native reference profiles; source/archive verification; generated API/feature inventories; typed native oracle; explicit scope diagnostics; benchmark report contract. | `sqlite3.h`, amalgamation guards, `parse.y`, runtime registration probes; `BaselineTests`, `ScopePolicyTests`; [API matrix](../reference/api-matrix.md), [managed API contract](../reference/api-contract.md), [feature matrix](../reference/feature-matrix.md), [fixtures](../testing/fixtures.md). |
| M1 | Result codes and limits; tagged values, affinity/coercion/arithmetic/comparison; UTF-8/UTF-16 and collations; varints, serial types/record layout, endian codecs and WAL checksums; bounded buffer/page leases and scratch arenas. | `util.c`, `utf.c`, `vdbemem.c`, `vdbe.c`, `vdbeaux.c`, `malloc.c`; `PrimitiveTests`, `ValueTests`, `ValueNativeEncodingTests`, `CodecTests`, `MemoryTests`; [codec measurements](../performance/primitive-benchmark.md). |
| M2 | `IVfs`/`IVfsFile`; macOS positional I/O, file/directory sync, identity, native range locks and mapped shared memory; SafeHandle ownership and process-wide inode registry; deterministic memory/fault VFS. | `os.h`, `os_unix.c`, `memdb.c`; `VfsContractTests`, `VfsFaultTests`, `VfsProcessTests`, `VfsMovedTests`; native process lock and mapped-publication checks. |
| M3 | `PagePager`, bounded page cache, dirty-version/undo storage, WAL frames/index/recovery, read snapshots, single-writer transactions, nested savepoints, private memory/temporary files, all five checkpoint modes, automatic checkpoint and last-close handling. | `pager.c`, `pcache.c`, `pcache1.c`, `wal.c`; storage, recovery, read-only and process-crash suites; [page/WAL measurements](../performance/pager-benchmark.md). |

Production code is in [src/PumaDB](../../src/PumaDB). Values and codecs use tagged structs,
spans, explicit endian reads and pooled storage; no SQL work delegates to native SQLite.
The native production shim only supplies macOS operations whose variadic C ABI needs a
fixed-signature boundary. Original SQLite is linked only by test and benchmark programs.

Tests currently share one project, with native-oracle helpers under `tests/PumaDB.Tests/Native`
and a separate `tools/PumaDB.StorageWorker` executable for process-crash tests. These are the
logical differential/storage boundaries from the architecture; separate test assemblies are
unnecessary at this stage.

## Page API and ownership

`PagePager.Open` admits writable WAL databases and initializes new databases with schema
format 4. It accepts clean rollback-header databases read-only; nonempty rollback journals
are rejected conservatively and preserved. Existing writable rollback databases must first
be recovered/converted using native SQLite, as described in [fixtures.md](../testing/fixtures.md).
Mixed read/write header versions and unsupported legacy formats receive explicit errors.

`Begin(Deferred)` starts a lazy transaction. `BeginRead` or `ReadPage` establishes a snapshot;
`BeginWrite`, IMMEDIATE and EXCLUSIVE acquire the single WAL writer (EXCLUSIVE has the same
WAL reader behavior as IMMEDIATE). `WritePage` copies into transaction-owned storage.
`Commit` publishes committed frames; `Rollback` discards private changes. Named savepoints
retain private versions and WAL frame/checksum positions across `Spill` and nested rollback.
Statement atomicity uses the same savepoint mechanism; SQL statement execution arrives later.

`PageReadLease` pins a pooled page buffer until disposal. Invalidating a cached page does not
invalidate existing leases. Each public lease is one reference object with atomic,
idempotent disposal. Cache pages and undo bytes have separate budgets. Current dirty pages
use pooled mutable buffers; savepoints preserve captured versions with copy-on-write.
Undo versions spill to a lazily created private temporary file at the memory threshold. The in-memory VFS
has an explicit capacity budget. `CreateMemory` and `CreateTemporary` provide private
transactional page storage for later temporary B-trees/sorters. ATTACH orchestration is later
work; independent pagers already have independent per-file transactions.

Serialize calls to each pager. Independent pagers coordinate through the VFS and WAL locks;
`Interrupt` is safe from another thread. This low-level interface deliberately exposes pages
before the managed SQL API exists. Callers must preserve B-tree page structure; updating
arbitrary bytes is not validated as SQL or as a complete logical database mutation.

## WAL, durability and recovery

The WAL and shared index use SQLite's persistent layouts, salts, checksum order, commit
markers, read marks and byte-range locks. Index headers publish with aligned operations and
memory barriers. Recovery builds each hash block privately before publishing it, preserving
committed mappings used by existing readers. Reader transactions retain cached pages only
when the complete reliable WAL header matches, including salts, checksums and change/frame
counts. Native commits, resets and schema/header changes invalidate retained pages. Private
unreliable indexes invalidate on each transaction because a transient writer may change the
database and leave an empty WAL with the same reconstructed header. Dirty rollback and
failed operations discard private cached versions; existing pinned leases remain valid.

FULL synchronizes committed WAL frames before acknowledgment and pads the last commit to
the device sector boundary. NORMAL omits the routine per-commit sync. Both modes synchronize
WAL reuse and checkpoints in the required order. `FullFileSync` and
`CheckpointFullFileSync` separately select macOS full-flush behavior; neither is implied by
the name of `Durability.Full`. As with SQLite, guarantees depend on the filesystem/device
honoring these operations.

NOOP reports frame counts without taking a checkpoint lock. PASSIVE makes safe progress;
FULL, RESTART and TRUNCATE honor long readers, writer/checkpointer coordination and busy
handling. Salt rechecking after the read-zero lock covers the upstream WAL-reset race.
`AutoCheckpointPages` defaults to 1000; automatic-checkpoint outcome is separate from the
already committed transaction's success. An exception after publication must never undo
that visible commit. Close-time cleanup requires exclusive database ownership and a completed
checkpoint; renamed/replaced database paths preserve replacement files and sidecars.

Read-only WAL connections use a reliable existing shared index when available. If the SHM
file is read-only and has no live initializer, a private pooled index is built while holding
READ0, without claiming the dead-man-switch lock or mapping a stale index. A joining native
writer can initialize its own index while the private reader keeps its snapshot. Immutable
mode skips locks only under the caller's promise that the database and WAL will not change.

## Validation and platform boundary

Verification runs on local **macOS 26.6.2 arm64**, .NET SDK **10.0.401**, .NET runtime
**10.0.12**, and Apple clang **21.0.0**. Linux, Windows, other architectures, hosted CI,
network filesystems and release qualification are deferred. The VFS boundary retains those
future implementation paths.

The current Release build completed with **0 warnings and 0 errors**. All **253 tests passed**,
with no skips; the local test report is
`tests/PumaDB.Tests/TestResults/performance-optimization-macos.trx`.

The test suite covers deterministic primitive corpora and native differential values,
native-produced records and native reads of managed records, four database page sizes
including 65536 bytes, cache eviction/pins, dirty spill/savepoint rollback, writer contention,
BUSY versus BUSY_SNAPSHOT, checkpoints, reader snapshots, file replacement, and malformed
headers/tails. VFS suites include permissions, Unicode paths, short reads, full storage,
torn/dropped/deferred/reordered writes, file/directory persistence, handle cleanup, native
lock interoperability and same-process descriptor-close hazards.

Fault matrices inject failures before and after observed write/sync operations in representative
commit histories. A three-page native-schema fixture adds **74 histories** covering every
observed write, sync, truncate and directory-sync during commit plus checkpoint in both modes,
asserting that recovered page markers agree and acknowledged FULL transactions survive. Additional observers interrupt frame writes,
commit sync/publication, checkpoint transfer/sync and WAL reset. Simulated power loss drops
unsynchronized volatile state: acknowledged FULL commits survive under the model; NORMAL
may lose recent commits but recovers a consistent image. Fifteen real SIGKILL histories also
recover copied images independently using both engines and native `integrity_check`.
Process-kill evidence is separate from the modeled power-loss evidence.

The tests are regression evidence for these scenarios, not exhaustive proof against every
possible filesystem failure. Concurrent native and managed access to the same database
inside one process remains unsupported because their POSIX lock registries are independent.
Symbolic links and simultaneous managed hard-link handles resolve through shared identity;
independent processes must use the same canonical database/sidecar name rather than distinct
hard-link aliases. `DatabaseMmapBytes` optionally maps a bounded prefix of the main database
read-only; it defaults to zero. Each mapping is copied into a page-cache lease and immediately
unmapped, under the transaction snapshot locks. WAL and dirty page versions take precedence.
This first implementation keeps mapping lifetime simple; a retained mapping/zero-copy fast
path requires later measurement. WAL SHM uses real mappings independently of this setting.

## Reproduction and measurements

From the repository root, run `bash tools/verify-local.sh all`. Separate `build`, `test`,
`fault`, `interop` and `benchmark` jobs are available. Packages must be cached or restorable;
the native build verifies archives and every extracted upstream file before compiling.
All production/test projects build in Release with nullable analysis and warnings as errors.

Paired reports express **slowdown = managed median elapsed / native median elapsed**.
The optimized codec result (`benchmarks/results/m1-codec-optimized.json`) and
optimized page/WAL result (`benchmarks/results/m3-pager-optimized.json`) include raw paired
samples and managed allocation data. Historical reports remain unchanged. Additional
workloads, allocation/I/O evidence and limitations are in
[performance improvements](../performance/performance-improvements.md). SQL native baselines (`benchmarks/results/m0-native.json`) retain null
managed results until M6. These local warm-cache subsystem checks establish tracking
baselines; they do not measure complete SQL-engine parity or define a release threshold.
