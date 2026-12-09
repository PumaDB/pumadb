# PumaDB

A modern C# port of SQLite **3.54.0**, developed on **macOS arm64, Windows x64 and Linux x64**.
The managed engine now includes B-tree storage, the generated SQL parser, prepared
statements, persistent CRUD, schema changes, constraints, triggers, transactions,
backup, incremental BLOB access and database images. Advanced queries include joins,
subqueries, CTEs, window functions, index planning, statistics and bounded temporary storage.
The engine also includes the retained built-ins/JSON, math and percentile functions,
managed callback APIs, FTS4, FTS5
and RTREE with native-compatible index formats.

Persistent databases use **WAL/FULL** by default, with **WAL/NORMAL** available explicitly.
Production calls native operating-system services for I/O and locking. Native SQLite
is used only by tests and benchmarks. See the [M11 extension coverage and adaptations](docs/milestones/milestones-m11.md)
and [extension performance evidence](docs/performance/performance-m11.md).
PumaDB 1.0.0 targets local database files on macOS arm64, Windows x64 and
Ubuntu 24.04 x64. [Supported features and limits](docs/reference/feature-matrix.md) ·
[Release qualification](docs/testing/m22-v1-qualification.md)

The optional [`PumaDB.Async`](docs/design/async-api.md) package adds bounded worker
execution, async transactions, owned row streaming, BLOBs and backups. Its M18
correctness suites and JIT package consumer passed on macOS, Windows and Ubuntu.
See the [async sample](samples/AsyncUsage/) and [M18 validation](docs/testing/validation-m18.md);
the [M14 report](docs/testing/m14-async.md) retains the original delivery evidence.

[`PumaDB.Data.Sqlite`](src/PumaDB.Data.Sqlite/README.md) is a thin .NET 10 ADO.NET
wrapper over the existing engine. Typed APIs, generic ADO.NET, Dapper and
DataTable consumers have differential coverage against Microsoft.Data.Sqlite
10.0.14. Source consumers must rebuild and follow the
[migration profile](docs/design/m20-provider-migration.md): native handles,
assembly identity, shared cache, rollback-journal writes and EF Core function
registration are explicit boundaries. See the [M20 qualification](docs/testing/m20-provider-completion.md)
and [separate provider/engine measurements](docs/performance/performance-m20-provider-completion.md).

## Build and verify locally

Install the .NET SDK pinned in [global.json](global.json), Xcode command-line tools and Python 3.11 or later.
NuGet restore needs its packages available in the local cache or through configured sources.

For Windows x64 development, full tests, NativeAOT and benchmarks, see
[the Windows environment guide](docs/testing/windows-development.md).
For Linux development, see
[the Linux environment guide](docs/testing/linux-development.md). The dedicated
[Ubuntu 24.04 test VM](docs/testing/ubuntu24-vm.md) provides a supported Ubuntu
guest with its own workspace, toolchain and validation evidence.
Current-host disk/WAL, fault/fuzz and deployment qualification is recorded in
[M12](docs/testing/m12-qualification.md); additional architectures and physical
power-loss hardware remain open.

```sh
bash tools/verify-local.sh build
bash tools/verify-local.sh test
bash tools/verify-local.sh fault
bash tools/verify-local.sh interop
```

`build` verifies the archived/extracted upstream source, compiles bare-default and
FTS4/FTS5/RTREE/math/percentile native references, generates the feature/API inventories, and builds Release
projects. Native tests require these artifacts. On macOS, `all` runs the five
test projects in Debug and Release, the selected public SQLite corpus and the
benchmarks. Set `PUMADB_RELEASE_INPUTS` to the directory containing the two pinned
audit archives. The [v1 qualification guide](docs/testing/v1-release.md) covers
the prerequisites, clean-checkout command and three-host package checks.
The process-crash tests launch and kill managed workers, then independently
recover with managed and native SQLite; those tests do not establish power-loss durability.

Building the parity test project expands its compressed fixtures automatically.
The [parity fixture guide](tests/PumaDB.SqliteParityTests/UpstreamM19/README.md)
also covers standalone Python audits. Raw benchmark runs and machine-specific
test receipts are generated locally. The [M21 final report](docs/performance/performance-m21-final.md)
summarizes the measurements at this snapshot.

## License

PumaDB's original code is licensed under the [MIT License](LICENSE).

Third-party components carry their own notices.
[SQLite notice](vendor/sqlite/source/LICENSE.md) ·
[Microsoft.Data.Sqlite license](vendor/microsoft-data-sqlite/10.0.14/LICENSE.txt) ·
[SQL Logic Test notice](tests/PumaDB.SqliteParityTests/Upstream/SQLLOGICTEST-COPYRIGHT.md)

## Runnable samples

The [sample catalog](samples/README.md) contains **26 runnable console projects**:
19 ports of the supplied examples and seven additions for ownership, database
images, hooks, custom windows/statistics, virtual tables, async execution and
ADO.NET migration. They use the current public APIs and include prepared reuse, transactions,
JSON, FTS4/FTS5, RTREE, BLOBs, backups and two persistent business workflows.

```sh
dotnet run --project samples/GettingStarted -c Release
dotnet test tests/PumaDB.SamplesTests/PumaDB.SamplesTests.csproj -c Release
```

Each sample documents its commands and expected output. The dedicated
[sample tests](tests/PumaDB.SamplesTests/README.md) execute the actual programs;
[validation evidence](docs/testing/samples.md) records Debug/Release results on
macOS, Windows and Ubuntu. [Porting decisions](samples/PORTING.md) account for all
23 alternative samples, including four requiring unavailable provider APIs.

## Managed SQL example

From a .NET 10 consumer project, add the engine from the local 1.0.0 feed.
Source consumers can reference `src/PumaDB/PumaDB.csproj` directly.
[Building the feed](docs/testing/v1-release.md)

```sh
dotnet add package PumaDB --version 1.0.0 --source /path/to/qualified/feed
```

```csharp
using PumaDB.Api;
using PumaDB.Core;

using var db = Database.Open("example.db");
db.Execute("CREATE TABLE IF NOT EXISTS items(id INTEGER PRIMARY KEY, name TEXT UNIQUE)");
using var insert = db.Prepare("INSERT INTO items(name) VALUES(?1)").Statement!;
insert.BindText(1, "first");
if (insert.Step() != ResultCode.Done)
    throw new InvalidOperationException(db.LastError?.Message);
foreach (var row in db.Query("SELECT id,name FROM items ORDER BY id"))
    Console.WriteLine($"{row[0].Integer}: {row[1].GetText()}");
```

`Prepare`, `Step`, `Reset`, and binding operations preserve SQLite result codes;
`Execute` and `Query` are throwing convenience methods. Bindings copy caller data.
See [the API contract](docs/reference/api-contract.md) for ownership, current-row lifetimes,
close policies, and maintenance APIs. Low-level `PagePager`, `BtreeDatabase`,
`IVfs`, `MacOsVfs`, `WindowsVfs`, `LinuxVfs`, and `MemoryVfs` remain available for storage work and fault tests.
`PlatformVfs.Default` selects the host disk adapter, including for temporary query storage.

Existing writable databases must already use WAL. Recover and convert rollback-journal
databases with native SQLite before writable use; excluded modes are never silently selected.

## Performance and design

```sh
bash tools/verify-local.sh benchmark
```

This builds prerequisites and runs native SQL baselines plus paired codec, page/WAL,
B-tree and managed SQL checks. Reports under [benchmarks/results](benchmarks/results) express slowdown as
**managed elapsed time / native elapsed time**: `1.00x` is parity and `2.00x` is twice as slow.
Each workload reports its own ratio. Subsystem ratios do not imply full-engine SQL parity.
See [implemented performance improvements](docs/performance/performance-improvements.md),
[the sequential M1–M7 audit and before/after ratios](docs/performance/performance-reanalysis.md),
[current performance status](docs/performance/performance-m20-provider-completion.md),
[the latest M8 optimization follow-up](docs/performance/performance-m8-optimization-3.md),
[the complete M8 query/control comparison](docs/performance/performance-m8.md),
[benchmark methodology](benchmarks/README.md) and [fixture/test instructions](docs/testing/fixtures.md).

See [M0–M3 evidence](docs/milestones/milestones-m0-m3.md), [B-tree evidence](docs/milestones/milestones-m4-storage.md),
[SQL front-end design](docs/design/sql-front-end.md), and [SQL implementation evidence](docs/milestones/milestones-m5-m7.md)
for local verification, source mappings, and current limits.

The [documentation index](docs/README.md) groups the design, reference, milestone,
performance, testing and example documents. The [task plan](docs/todo.md),
[design](docs/design/design.md), [architecture](docs/design/architecture.md),
[feature inventory](docs/reference/feature-matrix.md) and [API inventory](docs/reference/api-matrix.md) record scope,
source mappings and remaining work. Execution evidence covers macOS arm64, Windows x64,
the supplied Ubuntu 20.04 x64 host and the dedicated Ubuntu 24.04 x64 VM.
The [M12 qualification report](docs/testing/m12-qualification.md) records current-host
reliability, fault/fuzz and deployment coverage. Additional native architectures and
physical power-cut qualification remain open.

M12 passes **4,075 / 4,060 / 4,078 engine tests** on macOS arm64, Windows x64 and
the Ubuntu 24.04 x64 VM respectively, in both Debug and Release. Other platforms'
specific fixtures and three explicit experiments are recorded separately. Full
parity passes **13,611 imported parity/harness tests** per configuration on each
host, with the unchanged 188 feature exclusions. All three hosts pass 3,072 fuzz
inputs and JIT, NativeAOT and trimmed deployment checks. See the
[M12 performance report](docs/performance/performance-m12.md) for that historical
checkpoint and the [M21 performance overview](docs/performance/performance-m21-final.md)
for the latest SQLite ratios and regression evidence.
The [restored parity features](docs/testing/sqlite-parity-features.md) and their
[performance checks](docs/performance/performance-parity-features.md) extend the prior M11 checkpoint.
Its [source comparisons and coverage](docs/milestones/milestones-m11.md) and
[measurements](docs/performance/performance-m11-optimization-5.md) retain extension checkpoints, 39 original extension
scenarios, twelve sustained maintenance cases, 49 cold/warm/cache-history FTS5 lookup scenarios, eleven merge scenarios
and 291 earlier-layer controls/phases.
Contentless FTS5 writes append native tombstones and avoid eager historical posting loads;
private memory storage omits simulated durable snapshots. Simple MATCH streams both
directions and uses native doclist indexes for rowid seeks; complete scans may populate
the bounded cache. Decoded hits use directional bounded cursors; repeated reverse
streams reuse a separately bounded offset cache. Merges persist native level state and resume within term-boundary
work budgets. Native doclist-index writing and complex-query streaming were improved
in M15–M17; larger FTS4 fallback materialization, active/write posting ownership and
finer persisted merge continuation remain targets. The overall 1.2× performance gate
stays open. [M13](docs/releases/m13-release-audit.md) completes the current-host local
preview audit/package and adds a [28-case recurring performance watchlist](docs/performance/performance-m13.md).
[M14](docs/design/async-api.md) adds the optional `PumaDB.Async` library, initially
qualified on macOS with [separate async checks and the synchronous inventory](docs/performance/performance-m14.md).
M18 confirms its correctness, sample and JIT package consumer on all three hosts.
Additional M12 hardware qualification and historical unresolved gates remain in the
[M0–M17 roadmap archive](docs/archive/todo-m0-m17-2026-10-21.md).
The [archived M18 plan](docs/archive/todo-m18-m19-2026-11-01.md) targets at least 361/448 synchronous scenarios
below 1.6× SQLite and 241/448 below 1.2× while protecting currently fast paths.
Development stayed on macOS; [final macOS, Windows and Ubuntu confirmation](docs/performance/performance-m18.md)
is complete. M21 finished three-platform qualification with **166 of 448 below
1.2× and 271 below 1.6×** on macOS. The numerical goal remains open.
[Archived M21 roadmap](docs/archive/todo-m21-2026-12-08.md) · [Final performance report](docs/performance/performance-m21-final.md)

M21 used the M20 measurements to prioritize improvements and protect basic reads
and writes. [M20 roadmap](docs/archive/todo-m20-2026-11-02.md) · [M21 source review](docs/performance/performance-m21-plan.md) · [448-case planning inventory](docs/performance/performance-m21-planning-inventory.md)

M22 closed the four initial v1 blockers. The 1.0.0 engine propagates parameter
binding errors and matches SQLite's composite foreign-key rules. The macOS arm64,
Windows x64 and Ubuntu 24.04 x64 hosts installed the same three NuGet packages and
passed the Debug and Release suites. [Qualification results](docs/testing/m22-v1-qualification.md) ·
[Completed checklist](docs/todo.md)

The [M19.14 qualification](docs/testing/m19-three-platform-qualification.md)
retains the full original Tcl/public-corpus evidence on all three hosts. The
[M20 completion](docs/testing/m20-provider-completion.md) adds complete provider
coverage, consumer/deployment checks and fresh engine measurements. M20's
cumulative counts below **1× / 1.2× / 1.6× / 2× / 5×**, out of the original 448,
are **72 / 163 / 261 / 331 / 440** on macOS,
**74 / 117 / 217 / 308 / 443** on Windows, and
**53 / 109 / 191 / 233 / 429** on Ubuntu. Windows has one unavailable
native capability. The [M20 performance report](docs/performance/performance-m20-provider-completion.md)
retains both observations, every lost threshold and matched regression follow-ups;
42 provider scenarios and five async-shaped checks remain separate populations.
