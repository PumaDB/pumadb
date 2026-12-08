# Page and WAL performance checks

The paired benchmark compares the managed `PagePager` with the **original SQLite 3.54.0
internal B-tree/Pager routines**, compiled from the unmodified amalgamation. It does not
compare SQL parsers or use an ORM. The native helper is test-only; production storage
remains implemented in C#.

Run after `bash tools/verify-local.sh build`:

```sh
DOTNET_TieredCompilation=0 dotnet run --project benchmarks/PumaDB.PagerBench -c Release --no-build --no-restore
```

The preserved M3 baseline was recorded on an Apple M4 Max, macOS 26.6.2 arm64, local APFS storage,
.NET 10.0.12 Release, workstation GC, tiered compilation disabled. Native compilation uses
Apple clang 21.0.0, `-O3 -DNDEBUG` and the FTS4/FTS5/RTREE profile. The
historical report (`benchmarks/results/m3-pager.json`) contains compiler flags,
managed source fingerprint, runtime/configuration, raw timings, dispersion, allocations and
GC counts. The same single-page program now writes
`benchmarks/results/m3-pager-optimized.json`, preserving the
original report. See [production improvements](performance-improvements.md) for current
results and the broader workload measurements. This program records batch timings, not
per-transaction p95; VFS counts are measured separately by the storage investigation.

The following numbers are the historical baseline, before the optimizations:

| Workload | Native median | Managed median | Slowdown |
| --- | ---: | ---: | ---: |
| 300 page-1 commits, WAL/NORMAL | 2.055 ms | 6.006 ms | **2.923×** |
| Same NORMAL work plus final TRUNCATE checkpoint | 1.978 ms | 4.898 ms | **2.477×** |
| 300 page-1 commits, WAL/FULL | 9.079 ms | 14.697 ms | **1.619×** |
| Same FULL work plus final TRUNCATE checkpoint | 9.140 ms | 13.961 ms | **1.527×** |
| 200,000 resident page pin/read/unpin operations | 0.690 ms | 5.262 ms | **7.622×** |

Slowdown is **managed elapsed / native elapsed**; 1× is parity. These are independently
measured batches on a shared development machine. Checkpoint-inclusive batches occasionally
measure faster than foreground-only batches because of run-to-run variation; the difference
is not an estimate of checkpoint cost. Raw samples are retained so future repeated runs can
separate regressions from noise.

The current program uses four complete warmup batches followed by seven measured pairs,
with
alternating engine order. The historical report used one warmup batch, so it is not an
identical-harness before/after comparison. Both engines use 4096-byte pages, 128 cache pages, database mmap
disabled, automatic checkpoint disabled, one thread, and monotonically change `user_version`
in an empty-schema database. Each pair uses separate sequential files. The native batch
crosses P/Invoke once and uses B-tree transaction wrappers around the original pager; the
managed batch uses the public page API, including owned dirty staging. Open, fixture setup,
close, and result validation are outside timing. Every successful batch's final value is
verified. Checkpoint-inclusive measurements include one final TRUNCATE checkpoint inside the
timed batch; foreground-only measurements exclude it and close cleanup.

The resident-read workload holds a read transaction and warms the page before timing in
both engines. Seven measured pairs follow four warmups in the current harness, with native
then managed order. The historical report used one warmup. Every
iteration pins, reads and releases page 1. It isolates the cache/lease path and excludes
transaction start and I/O. The historical implementation allocated approximately **160
bytes per read** and **15.4 KiB per commit**. Production now uses a direct reference lease,
retains valid cached pages and pools current dirty versions; current allocation counts
are in the optimized report. The allocation-free varint loops are measured separately in
[primitive-benchmark.md](primitive-benchmark.md).

The reports establish low-level tracking baselines. SQL managed timings remain null in the
native SQL report until the SQL milestones are implemented. No full-engine parity or release
performance budget is inferred from these ratios.
