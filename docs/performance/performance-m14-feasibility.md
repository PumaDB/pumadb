# M14 feasibility — scheduling cost and caller responsiveness

2026-10-21, local macOS only. These are **experimental feasibility measurements**,
not an implemented async API or completion of M14's implementation/performance
delivery tasks. See the [selected execution model and proposed contracts](../design/async-api-feasibility.md),
[all measured ratios, latency and allocation tables](performance-m14-feasibility-metrics.md),
and [reproduction instructions](../../tools/experiments/m14-async-feasibility/README.md).

## Findings

Bounded blocking-worker execution is viable for caller responsiveness. Queueing one
cached prepared lookup costs **1.80 / 1.85×** the same synchronous PumaDB workload;
queueing 128 lookups together costs **1.13 / 1.19×**. These are medians of seven paired
ratios in each of two independent processes. One worker request per tiny bind/step/
column call would multiply dispatch overhead; the selected design keeps cheap owned
operations synchronous and batches row/work delivery where its contract permits.

One-MiB BLOB reads cost **1.15 / 1.18×** managed synchronous execution. Commit plus
checkpoint medians range from **0.99–1.20×** managed synchronous execution across
the two runs and four write cases. The apparent 0.99× result is within dispersion,
not evidence that scheduling makes the engine faster. Tiny writes including fsync
are fast on this APFS host; the 8-/32-job samples have substantial tail variation.
No hardware-power-loss or slow-device claim follows from them.

Against **direct native SQLite**, the worker-based managed single lookup is
**2.60 / 2.64×**, despite its lower **1.24 / 1.26×** ratio against *equivalently
scheduled* native work. Both denominators must be reported: scheduling the reference
can conceal a large absolute cost. The 128-read worker case is **1.59 / 1.70×** direct
native; BLOB is **1.26 / 1.28×**; write-plus-checkpoint cases are **1.29–1.44×**.
The first implementation should protect the direct synchronous API and use the
explicit scheduling budgets in the design report; it cannot claim overall <1.2×.

The immediate `ValueTask.FromResult(syncCall())` control completes synchronously
100% of the time and usually times near the direct path. It offers no I/O
responsiveness. A deterministic injected **20-ms delay inside the real VFS Read**
produced these observations:

| Probe | Run 1 | Run 2 |
| --- | ---: | ---: |
| Inline invocation returns after | 22,270.625 µs | 21,002.667 µs |
| Worker invocation returns after | 6.666 µs | 8.667 µs |
| Worker operation completes after | 22,104.250 µs | 22,096.875 µs |
| Forced queued read observed incomplete | yes | yes |
| Capacity-eight queue rejects ninth waiting request | yes | yes |
| Instrumented VFS reads / requested bytes, whole probe | 297 / 1,208,520 | 297 / 1,208,520 |

The injected delay is **not a storage speed or native comparison**. It demonstrates
that the caller can resume while the worker remains blocked. It does not demonstrate
nonblocking I/O or cancellation of that I/O. Both delay probes completed before
buffers/handles were released. The separately gated cached-read probe forces actual
suspension without a timing assumption.

Measured worker overhead adds approximately **209–239 managed bytes per request**
in this harness. A task completion source and queued job are allocated per request;
there is no pooling, production cancellation registration or owned-row wrapper.
Process CPU per job can exceed elapsed time because worker and continuation threads
both consume CPU. The [metrics table](performance-m14-feasibility-metrics.md) and raw
reports retain CPU, allocations, GC, latency, queue wait and completion frequency.
Neither native heap allocations nor peak OS thread-stack memory were measured.

## Method and scope

Host: Apple M4 Max, macOS 26.6.2 arm64, 16 logical processors, 128 GiB RAM; .NET
10.0.12 / SDK 10.0.401, Release, `DOTNET_TieredCompilation=0`. Native reference is
the repository's pinned enabled SQLite 3.54.0 build. No remote host was used.

Each process measures seven jobs, three execution modes (direct sync, inline
completed ValueTask, one dedicated bounded worker), and both engines. Three full
warmup rounds precede seven retained rounds; mode order rotates and engine order
alternates each round. This gives **294 retained batch samples per process, 588
total**, plus warmups and deterministic completion/admission/I/O probes. There are
840 workload fixtures including warmups across the two processes. Work is driven
by one caller, and every scheduled request is awaited before the next request.
Multi-caller fairness, starvation, cancellation, session ownership and crash behavior
are deferred to M14 implementation/qualification.

The native comparison uses per-call P/Invoke from the **same C# driver** and the same
worker for worker comparisons. It is not the existing 448-case C-batch comparator.
SQLite opens with FULLMUTEX; PumaDB retains connection serialization. No native code
is used by production PumaDB to execute these workloads.

All variants start from copies of the same native-created database: 4,096-byte pages,
1,024 integer rows and a deterministic one-MiB BLOB. Both engines use a 16-page cache,
`mmap_size=0`, WAL, `wal_autocheckpoint=0`, `fullfsync=0` and
`checkpoint_fullfsync=0`. NORMAL/FULL refers to SQLite's synchronous setting, not
F_FULLFSYNC. No forced OS cache eviction is attempted. BLOB work exceeds pager cache
and performs actual file reads, but the OS file cache is uncontrolled and generally
warm. The injected-delay probe supplies a separate I/O-wait-dominated experiment.

| Job | One dispatch / measured batch |
| --- | --- |
| cached-read-1 | One bind, Step(ROW), integer consumption and Reset / 1,024 jobs |
| cached-read-128 | 128 identical prepared lookup sequences / 32 jobs |
| blob-1MiB-64KiB | Sixteen 64-KiB reads through an open BLOB / 16 jobs |
| commit-checkpoint-normal-1 / full-1 | BEGIN IMMEDIATE, one prepared update, COMMIT, PASSIVE checkpoint / 32 jobs |
| commit-checkpoint-normal-128 / full-128 | Same boundary, 128 prepared updates / 8 jobs |

Setup, database open, preparation, final close and validation are outside timing.
Each read checks its expected value; BLOB timing consumes one byte per page, then
validation checks **every byte**. Each fixture is closed and reopened with native
SQLite to verify the expected sum of all updated values. PASSIVE checkpoints must
return OK. These are functional sanity checks for the experiment, not new async
unit/differential/fault qualification. Foreground commit and checkpoint are deliberately
combined here; M14's later delivery task still requires their separate accounting.

Per-job elapsed, invocation and queue latency are measured with Stopwatch. Allocation
and CPU deltas cover the process, including scheduling; percentile tables report the
median of per-round percentiles, with the small-sample limitations stated. The
summary retains min/max and median absolute deviation. Ratios use same-round
measurements, so the median paired ratio can differ from the ratio of displayed
median times. No outliers were dropped.

## Reproducible evidence and regression boundary

- Raw run 1 (`benchmarks/results/m14-feasibility-macos-r1.json`) and
  raw run 2 (`benchmarks/results/m14-feasibility-macos-r2.json`): all samples,
  runtime, binary/source hashes and probe observations.
- Validated summary (`benchmarks/results/m14-feasibility-summary.json`): ratios,
  dispersion, latency/allocation/CPU/GC and input hashes.
- [Experimental source and reporter](../../tools/experiments/m14-async-feasibility/README.md):
  outside the solution and NuGet package, references an already-built engine.

Engine SHA-256:
`9d27bd0453ad152bdd975bc2990b5fd4bd6ea2b73bd98f57f88c0400f14689f4`.
Native SQLite SHA-256:
`c972993c7bd98b9c0c7aa8020bd4e3c93766945dbdee59a406e793b31569bdba`.
The reporter verified identical engine bytes and **all 251 production source files**
against the M13 macOS manifest (`benchmarks/results/m13-macos-recurring-manifest.json`).
There is no production performance change to qualify in this feasibility-only work;
no new full synchronous regression-suite or 448-case rerun is claimed.

For continuity, these are the **retained M12** five cumulative threshold counts,
also retained by M13 on identical production source. They are **not M14 measurements**:

| Host / 448 identities | <1× | <1.2× | <1.6× | <2× | <5× |
| --- | ---: | ---: | ---: | ---: | ---: |
| macOS arm64 | 81 | 183 | 261 | 346 | 440 |
| Windows x64 | 74 | 131 | 224 | 312 | 441 |
| Ubuntu x64 | 69 | 111 | 203 | 256 | 432 |

Counts require both independent unrounded ratios to be strictly below the threshold.
Windows has 447 measured cases among 448 identities because one native HAS_MOVED
control is unavailable. See [M12 evidence](performance-m12.md) and
[M13's fresh 28-case watchlist](performance-m13.md) for their actual coverage.

## Decision and remaining measurements

Keep the bounded-worker design, coarse requests and explicit owned outputs. Do not
implement an inline blocking facade as “async I/O”; do not infer single-read speedup
from the equally scheduled native ratio. Before a supported API ships, measure the
additional ownership, outcome, cancellation and row-copy costs against these retained
experimental controls and the unchanged synchronous engine.

The implementation/performance tasks remain open for concurrent connections,
contention, native busy waits, cancellation latency, large owned SQL/rows, CPU-heavy
queries, time-to-first-row, backup (including page-size conversion), checkpoint
foreground/inclusive separation, true cold storage, I/O/WAL counts, process memory
and multi-thread utilization. The selected API has no true awaitable OS adapter yet;
its portability is a design requirement, not an async qualification claim.
