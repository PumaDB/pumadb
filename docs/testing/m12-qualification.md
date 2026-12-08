# M12 qualification on the available hosts

M12 exercises macOS arm64/APFS, Windows x64/NTFS, and the dedicated Ubuntu 24.04
x64/ext4 VM. These are three execution environments, not all combinations of OS,
architecture, filesystem and hardware. Native macOS x64 and Windows/Linux arm64
remain unqualified. Rosetta is not installed on the macOS host. The VM's storage
and host-sharing settings are retained in [its setup record](ubuntu24-vm.md).

The current-host qualification fixes two defects and adds 42 named cases. The
full Debug/Release suites, bounded fuzzing and deployment lifetime checks pass
on all three hosts. See [the complete performance inventory](../performance/performance-m12.md)
for every family, common operations and the five cumulative threshold counts.

## Reproduction and evidence

Initialize the platform environment as described in [Windows development](windows-development.md)
or [Linux development](linux-development.md), then run:

```sh
python3 tools/qualify-m12.py all --output artifacts/m12-qualification-new-run
python3 tools/audit-m12-coverage.py
```

Use `python` on Windows. The output directory must be new. The runner retains the
production source hashes, exact commands, exit codes, elapsed times, log hashes,
TRX counters, every skipped test, fuzz seeds/budgets, and deployment hashes.
Debug and Release run the same functional suite. Two existing tests distinguish
Debug allocation diagnostics from optimized allocation budgets; ownership,
result values, parser behavior and Debug invariants remain checked.

Run performance after qualification and build-server shutdown, with no concurrent
tests, builds or profilers on that host:

```sh
dotnet build-server shutdown
python3 tools/run-m15-baseline.py --prefix m12-platform-new --archive artifacts/performance/m12-platform-new
python3 tools/report-m15-baseline.py --prefix m12-platform-new
```

The archive freezes the six Release harnesses and verifies engine/native/source
hashes. The two sweeps reverse family order. All 448 original identities remain;
Windows measures 447 because SQLite's Windows VFS has no `HAS_MOVED` control.
Threshold totals are cumulative and require **both unrounded ratios** to pass
strict **<1× / <1.2× / <1.6× / <2× / <5×** limits.

## Reliability matrix

| Area | Qualification |
| --- | --- |
| Positioned I/O, large offsets, short reads, truncate/sync, mmap alignment/growth/lifetime, file identities and cleanup | Shared `VfsContractTests`, `PagerMmapTests`, `VfsMovedTests`, `VfsNativeHandleTests`; platform-specific `LinuxVfsTests`/`WindowsVfsTests`; existing process-lock tests |
| Many readers, alternating native/managed writers, stale snapshots, checkpoint contention and open/close races | `M12ReliabilityTests`, seeds 12001 and 12097, both durability modes. Each schedule has 16 alternating commits/checkpoints, 96 pinned managed snapshots, 16 native snapshots and 128 concurrent open/close cycles |
| Interruption and reuse | A progress callback holds the executing statement while another thread interrupts; the next file-backed write must succeed and release all locks |
| Native/managed coexistence | Separate native CLI processes, avoiding POSIX same-process independent-engine lock-owner ambiguity; old snapshots stay pinned during both engines' writes; checkpoint ownership alternates |
| WAL-index recovery | Delete or zero the abandoned shared-memory index after killing a worker at acknowledged commit; independent native and managed copies recover, write and checkpoint; lexical aliases reopen correctly |
| Aliases and replacement | Existing VFS hard-link/symlink and identity/process-lock cases; POSIX replacement detection and Windows open-handle sharing restrictions are tested under their actual contracts. No live WAL shared-memory file is removed |
| Process termination | Existing 15 pager crash stages and extension/doclist kill tests, plus four missing/damaged WAL-index cases. Independent native and managed recovery images prevent oracle contamination |
| Torn write, disk full, failed sync, cleanup | `M12FaultTests` injects every observed matching boundary in commit/checkpoint, attached commits, VACUUM and temporary sort spills under both modes. Existing SQL/maintenance fault suites retain native integrity and logical-content checks |
| Lost/reordered writes | Every modeled prefix/suffix of pending WAL writes, both modes. FULL's commit sync is failed before persistence; no acknowledged successful FULL sync is discarded. Recovery must preserve an atomic transaction |
| Malformed input | Six isolated fuzz domains: SQL, database pages, WAL, JSON, JSONB, FTS4/FTS5/RTREE formats. Two fixed seeds, 256 inputs/domain/seed. Native checks cover successful SQL values, JSON validity and recovery of independent WAL images |
| Deployments | JIT, self-contained trimmed and NativeAOT execute actual file-backed engine operations, WAL/NORMAL and WAL/FULL, extensions, BLOBs, scalar/aggregate/window/collation callbacks, auxdata ownership, hook veto/error cleanup, image/backup and deferred close. Custom virtual modules/cursors, tokenizers, FTS auxiliary functions and RTREE query callbacks check replacement, error cleanup, GC reachability and exact destructor counts |

For attached databases, WAL guarantees atomicity **per database**. The failure
matrix deliberately permits different databases to retain different completed
transactions after a crash; it does not invent super-journal atomicity.
Temporary query files do not need sync; their matrix covers writes and cleanup.

Each Debug/Release configuration executes **1,268 injected I/O histories and
316 partial-persistence histories: 1,584 total**. Fault-injection tests use
`MemoryVfs`'s separate volatile and durable images.
Process termination leaves the operating system's page cache alive. Neither
establishes physical power-loss durability, storage firmware honesty, or behavior
on network filesystems. Physical host/device power cuts and a storage fault-injection device remain
unavailable. Dedicated VM termination discards guest memory while the host and
physical storage remain powered; its separate recovery record is described below.

## Defects found and source comparison

* An interrupted pager could reject schema reads in a subsequent `Prepare`, before
  `Step` had a chance to clear the connection's idle interrupt. `Database` now
  clears idle interruption before preparation as well as execution, while keeping
  active statements interrupted. Pager flags are published before the connection
  flag to avoid a late pager flag surviving an idle reset. Compare SQLite
  `src/vdbeapi.c:sqlite3Step` and its `nVdbeActive == 0` interrupt reset.
* Fuzz seed 12012, database-page input 26 exposed an unwrapped parser exception
  from corrupted `sqlite_schema` SQL. `SchemaCatalog` maps persisted syntax errors
  to `CORRUPT`, preserves writable-schema suppression, and rejects duplicate
  catalog keys with an engine error. `M12SchemaCorruptionTests` reduces the defect
  to `CREATE |` in each of a table, index, view and trigger. Compare SQLite
  `src/prepare.c:sqlite3InitCallback/corruptSchema`.
* Platform scope metadata still described the implemented Windows/Linux adapters
  as deferred. It now points to this qualification record.

The WAL and fault schedules follow `src/wal.c` reader marks, single-writer and
checkpoint locks, frame checksum/commit recovery and sync ordering. Platform
contracts retain the comparisons with [`os_win.c`](../design/windows-vfs.md)
and [`os_unix.c`](../design/linux-vfs.md); no I/O algorithm was changed by M12.

## Fuzz bounds and reproducibility

`PumaDB.QualificationWorker` runs each domain/seed in its own child process. The
parent imposes a 120-second deadline and 512 MiB managed heap cap. The child checks
a 100-second batch deadline, 128 MiB allocated bytes per input, 64 KiB value and
16 KiB SQL limits, expression depth 32, parser depth 64, trigger depth 16, and a
10,000-progress-step execution budget. Deserialized database images are capped
at 1 MiB. Fixed fixtures and xorshift32 mutations are reproducible independently
of `Random` implementation changes. The current input, generator state and error
are retained before failure; discovered defects receive minimized named tests.
SQL mutation rejection is a bounded robustness probe; exact successful values
are compared, while the full parity suite separately enforces error contracts.

## Upstream scope reconciliation

[`tests/upstream-coverage.json`](../../tests/upstream-coverage.json) inventories
1,196 public `.test` files and separately attributes six directly imported
SQLite 3.54.0 `wal-2.1`–`wal-2.6` cases and 13,743 prior SQLite 3.53.4 identities
now exercised against the pinned 3.54.0 oracle. There are imports associated with
289 source paths; that is **not** a count of completed upstream files. Source
hash changes and unimported cases remain visible and unqualified.

The parity run includes 13,555 active imported identities plus 56 harness,
provider and ownership audits, totaling 13,611 passing cases. Its 188 individually
listed exclusions remain unchanged: 148 journal-mode cases, 18 rollback locking/
recovery schedules, one rollback `BEGIN EXCLUSIVE` schedule and 21 legacy PRAGMA
cases. See [every skipped identity and reason](../../tests/PumaDB.SqliteParityTests/SkippedTests.md).
OS-specific engine exclusions and three explicit diagnostic experiments are
recorded separately in each TRX; none counts as a pass. TH3 is unavailable.

## Actual execution coverage

| Host | Hardware / filesystem | OS and compiler | Engine passes, each Debug and Release | Parity passes, each Debug and Release | Engine exclusions |
| --- | --- | --- | ---: | ---: | --- |
| macOS arm64 | Apple M4 Max, 16 CPUs, 128 GiB, APFS | macOS 26.6.2 (25G83), Apple Clang 21.0.0 | 4,075 | 13,611 | 12 other-OS cases + 3 explicit experiments |
| Windows x64 | Ryzen 7 255, 16 logical CPUs, 59.75 GiB, NTFS | Windows 11 26H2, build 26300.9711; native oracle Clang 23.1.3; MSVC 14.51 / SDK 10.0.26100 for platform/AOT tools | 4,060 | 13,611 | 27 POSIX cases + 3 explicit experiments |
| Ubuntu VM x64 | 8 host-passthrough vCPUs, 16 GiB, ext4 / virtio / qcow2 | Ubuntu 24.04.5, kernel 6.8.0-147, glibc 2.39, Clang 18.1.3 | 4,078 | 13,611 | 9 Windows cases + 3 explicit experiments |

All hosts use SDK **10.0.401**, runtime **10.0.12**, and the pinned SQLite
**3.54.0** enabled/default profiles. There are **zero failures** in the four
full suites per host, **3,072 passing fuzz inputs** per host and successful JIT,
NativeAOT and trimmed deployment checks with both durability modes. The
production-source SHA-256 inventories match across all three hosts.

Portable evidence records every skip by name, native build metadata, source
hashes, exact commands and their log hashes:
macOS (`benchmarks/results/m12-qualification/macos/validation.json`),
Windows (`benchmarks/results/m12-qualification/windows/validation.json`),
and Linux (`benchmarks/results/m12-qualification/linux/validation.json`).
Each record identifies a hashed archive of full TRX/fuzz evidence under
`artifacts/m12-qualification/`; raw results remain on their originating hosts.
Windows' initial fuzz attempt used an incompatible .NET sharing mode when
copying its producer's live test fixture. The harness now opens those copies
with `FileShare.ReadWrite`; the complete replacement fuzz run passes. Both the
failed attempt and its resolution remain recorded, with identical production
sources. No functional test failure is accepted by the evidence collector.

## Final performance assessment

The [three-platform performance report](../performance/performance-m12.md)
retains the two final native/managed ratios, before counts, all 448 identities,
common and indexed operations, family medians/maxima and largest remaining gaps.
Linux uses the existing Ubuntu 24 VM baseline; the older Ubuntu 20 host is not
a comparable regression anchor. macOS/Windows investigate increases above 10%;
Linux investigates unexpected increases above 30%. Both managed elapsed time
and native-normalized ratio must rise above the threshold to trigger this gate.
Raw single-metric changes remain visible.

Five initial macOS candidates were rerun using the exact same harness/native
binaries with the before/current engine, reversing run order. None reproduced
the joint threshold. FULL single-row commits changed **−5.27%** in managed time
and **+1.57%** in normalized ratio on that recheck; foreign-key inserts changed
**−0.21% / −0.38%**. A second complete FTS-lookup/maintenance recheck retained
additional noisy observations; no scenario exceeds both thresholds when pooling
all four matched pairs. This does not replace the full-run observations or
establish an overall performance gain.

Windows' three initial candidates (wide alternating/constants encoding and
Unicode execution) also do not repeat. All common/indexed controls in the full
comparison have managed increases at most **2.64%**, and normalized increases
at most **1.90%**. The primitive follow-up exposed one additional watchpoint:
`declared_affinity_numeric` increased **82.50%** in one process, followed by
**+4.27%, +5.08%, −0.25%** in the remaining matched pairs. Its pooled increase
remains **18.84% managed / 18.81% normalized** and is retained, not averaged
away by replacing that sample. The two final full-sweep ratios are **0.825× /
0.814×**. Before/current generated machine-code listings for the benchmark loop
and affinity function are byte-identical; a separate diagnostic measures
**3.0750 / 3.0694 ms**. The source and code evidence do not attribute this isolated
process result to M12. Its cause remains an open timing watchpoint. See the
diagnostic, exact hashes and limitations (`benchmarks/results/m12-qualification/windows/m12-affinity-diagnostic/assessment.json`).

The Windows before archive records earlier C/header inputs for two Linux-specific
helper edits (`benchmark-clock.h`, `vfs-benchmark.c`). The matched runner explicitly
records this source drift while still requiring byte-identical native binaries,
metadata and harnesses; it validates all hashes again after measurement. No native
reference binary changed between the paired engines.

Linux has **zero** candidates above its joint 30% investigation threshold.
Common/indexed operations increase at most **14.43%** in managed time and
**10.61%** in normalized ratio across the full before/after comparison. FULL
single-row commit time is the largest managed increase, while its normalized
ratio improves **5.99%**, consistent with variation in the shared storage path.
No Linux optimization was introduced for longstanding native gaps. Indexed
writes still reach roughly **2.55×**, and FTS5 memory mutation reaches **12.83×**;
these remain visible future performance targets.

The overall **<1.2×** goal remains unmet on every host. This qualification does
not close earlier M15–M17 performance obligations or erase their historical
regressions. In particular, Windows indexed updates with an unaffected index
remain **2.02–2.34×**; their current timings are stable relative to the Windows
before anchor. The large POSIX generic shared-owner churn ratios remain a
separately labeled ownership-contract diagnostic.

## Dedicated VM crash recovery

After both Linux benchmark sweeps and all other guest work completed,
`tools/linux/qualify-vm-crash.py` hard-stopped and restarted only the dedicated
`pumadb-ubuntu24` domain at four acknowledged worker boundaries. The runner
checks the system-libvirt domain UUID, rejects competing test/benchmark workers,
synchronizes unrelated evidence first, restarts the guest after each stop, and
checks that all three other domains retain their prior running state. It never
restores a disk image or removes a live shared-memory file.

| Mode / boundary | Allowed recovery | SQLite / PumaDB observed | Result |
| --- | --- | --- | --- |
| NORMAL / acknowledged commit | Earlier or committed version | 101 / 101 | Both recover the earlier atomic state |
| FULL / acknowledged commit | Committed version | 202 / 202 | Acknowledged commit preserved |
| NORMAL / first checkpoint page written | Committed version | 202 / 202 | Synchronized WAL repairs/reconstructs state |
| FULL / first checkpoint page written | Committed version | 202 / 202 | Committed state preserved |

Every case uses independent copies of the same crash image before either engine
opens it. Both integrity checks pass, and managed recovery subsequently writes
and completes a TRUNCATE checkpoint. Losing the acknowledged NORMAL commit is
expected when unsynchronized guest-cache contents disappear; process-kill tests
retain those kernel caches and therefore test a different boundary. FULL never
loses its acknowledged commit in these experiments. The host/device remain
powered, so these results do not establish physical power-cut durability.

The guest returns running on kernel **6.8.0-147-generic** with no failed services.
See all boundaries, timestamps, input hashes and domain-state checks (`benchmarks/results/m12-vm-crash/validation.json`)
and post-crash source/archive verification (`benchmarks/results/m12-vm-crash/post-crash-verification.json`).
Original and independent recovery images are retained on the guest under
`artifacts/m12-vm-crash/m12-vm-crash/` and in the hashed control-machine archive
`artifacts/m12-qualification/m12-vm-crash-images.tar.gz`.

To reproduce after guest benchmarks/tests have exited and the Release
`PumaDB.StorageWorker` has been built, choose a fresh output name:

```sh
python3 tools/linux/qualify-vm-crash.py --vm-uuid "$PUMADB_TEST_VM_UUID" --output benchmarks/results/m12-vm-crash-next
```

This command deliberately terminates the named test VM four times; its UUID
guard and recorded boundaries are part of the experiment. Additional native
architectures, physical host/device power cuts, and unimported upstream cases
remain unqualified. No unresolved corruption or lock/ownership-lifetime defect
was observed in the completed current-host matrix.
