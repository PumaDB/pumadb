# SQLite parity tests

This project ports all **13,743 named source cases** and **53 harness/provider
checks** from `tmp/PumaDB.SqliteParityTests` to the current public PumaDB API.
Three additional import audits check case ownership, explicit exclusions, and
source-file/fixture preservation. The original suite remains untouched.

The native reference is this repository's pinned SQLite **3.54.0** build, with
FTS4, FTS5, RTREE, math and percentile functions enabled. The imported source/provenance records describe
SQLite 3.53.4. Original IDs and source hashes are retained in
[Upstream/cases.json](Upstream/cases.json); [ImportManifest.json](ImportManifest.json)
accounts for all 125 supplied source files. This is coverage of the supplied
suite, not a claim that every test in SQLite's upstream repository has been ported.

The [M19 public-corpus audit](../../docs/testing/sqlite-public-test-audit.md)
reconciles the supplied suite with all 1,539 scripts in pinned SQLite 3.54.0,
the known 622-file SQL Logic Test catalog and additional public corpora. Its
initial baseline contained 269 SQLite scripts and 19 partly covered SLT files.
[M19](../../docs/archive/todo-m18-m19-2026-11-01.md#m19--close-public-sqlite-test-coverage-gaps)
tracks the ports and their final qualification; [UpstreamAudit](UpstreamAudit/README.md) holds the new
inventory separately from immutable original-import provenance.

## M19 complete SQL Logic Test coverage

[M19.11](../../docs/testing/m19-sqllogictest-implementation.md) executes all
**622 acquired original files**, with **5,729,093 queries** and **210,786
statements**, in WAL/NORMAL and WAL/FULL. This includes all 4,031 historical
selected owners. `TestCategory=M19SltCorpus` selects the 1,244 full-file/mode
owners; `M19SltCorpusShard00` through `M19SltCorpusShard15` select stable subsets.

The preferred complete run uses bounded workers and retains compressed original
record receipts, followed by independent Python qualification:

```sh
python3 tools/m19/run_slt_corpus.py --workers 8 --output artifacts/slt-new
python3 tools/m19/qualify_slt_corpus.py artifacts/slt-new
PUMADB_SLT_CORPUS_EVIDENCE=artifacts/slt-new dotnet test \
  tests/PumaDB.SqliteParityTests -c Release --no-build --filter TestCategory=M19SltCorpus
```

Use `--configuration Debug` for a built Debug worker. Without the evidence
variable, each NUnit case executes its complete original file afresh. Historical
projections, unknown/unexecuted inputs and resource-limited runs do not establish
complete coverage. The current acquired SLT pin has no test additions relative
to the inherited pin; the source inventory checks all original bytes.

## M19 storage coverage

The [M19.10 storage report](../../docs/testing/m19-storage-implementation.md)
records the later complete storage expansion separately from the historical
import counts above: 178 complete ordinary sources with **349,324 named policy
cases**, 87 complete resource-fault sources, one dynamic crash source, and 66
reconciled API/process/helper sources. The independent selection contains 419
sources; exclusions, real-host obligations and aggregate campaign routes remain
explicit. Native allocation and managed resource-fault assertion counts are not
interchangeable. The ordinary source ledger preserves both NORMAL and FULL.

`TestCategory=M19StorageSchedule` selects the ordinary source owners;
`TestCategory=M19StorageResourceFault` selects resource-fault loops. Dedicated
crash and concurrency owners have separate named categories in their source
files. These full-population lanes can take substantial time and disk space.
[M19.14](../../docs/testing/m19-three-platform-qualification.md) separately joins
actual Windows/Linux-specific executions; macOS skips do not qualify those
platforms.

The final local M19.10 census verifies **349,499/349,499** ordinary, resource-fault
and dynamic named owners passing across retained historical receipts, with no
missing names. This is not one fresh execution of the entire population; the
storage report identifies the fresh cohorts, fixes and remaining host/campaign
obligations. See [artifact retention](../../docs/testing/artifact-retention.md)
for the cleanup receipts and disk-space requirements for complete replays.

## Run on local macOS

Use the .NET SDK selected by the repository's `global.json` and Xcode command-line
tools. From the repository root:

```sh
python3 tools/native/build.py
python3 tools/m19/build.py
python3 tools/m19/build_crash_fixture.py
dotnet test tests/PumaDB.SqliteParityTests -c Release --logger 'trx;LogFileName=sqlite-parity.trx'
dotnet test tests/PumaDB.Tests -c Release
python3 tests/PumaDB.SqliteParityTests/audit-results.py tests/PumaDB.SqliteParityTests/TestResults/sqlite-parity.trx
```

The native build step is only needed when the pinned reference library is absent
or its source/configuration changes. The oracle validates its version and source
ID and records its binary hash. No old project checkout or files under `tmp/`
are needed to build or execute these tests. Run the complete suite with
`PUMADB_SLT_CANDIDATE` unset; that variable selects an optional candidate SLT input.

Useful test filters include `TestCategory=ParityHarness`, `TestCategory=SqliteMac`,
`TestCategory=FtsPorts`, and `TestCategory=M22Fts4Ports`. Original admission lanes
and stable shard categories are retained. The three import audits use
`TestCategory=ParityHarness`.

## Run on Windows x64

Use the [Windows environment guide](../../docs/testing/windows-development.md).
`tools/verify-windows.ps1 build` builds the references and solution;
`tools/verify-windows.ps1 test` runs both full suites and the ownership audit.
The original pre-M19 Windows port passed **13,611 parity tests**, with **188
exclusions** and no failures. This historical import count does not describe
the expanded M19 corpus. The historic `SqliteMac` category/IDs are preserved, but its
supported WAL process schedules also run on Windows. Fixture header reads use
read/write sharing so they can inspect an already-open WAL database.

## Original Tcl harness on all three hosts

M19.14 adds native Windows x64 and Linux builds of the pinned SQLite Tcl
fixture. These run the same managed worker protocol, typed-value observer and
original-source owners used on macOS. Portable originals execute on their real
host; `run_platform_skips.py` is retired. Upstream Unix-only helpers remain
explicit per-source exclusions on Windows.

On Ubuntu 24.04, install `build-essential`, `pkg-config`, and `tcl8.6-dev`, then
run `python3 tools/m19/build.py` and `python3 tools/m19/build_crash_fixture.py`.
The complete `walslow` fixture needs a source-specific statement allowance on
the qualification VM because its final insert makes 65,536 Tcl callback round
trips. Use the existing worker setting for this isolated source run:

```sh
M19_SQL_SECONDS=60 dotnet test tests/PumaDB.SqliteParityTests -c Release \
  --filter 'Name~M19Storage[walslow/'
```

This preserves every original assertion, callback, row and the one-hour source
deadline. Both WAL policies and all native controls execute. The setting is
local to that command and does not change the synchronous benchmark profile.
On Windows, use Visual Studio C++ Build Tools and an x64 Tcl 8.6 development
prefix containing headers, `tcl86t.lib`, `tcl86t.dll`, and the Tcl runtime:

```powershell
python tools/m19/build_windows.py --tcl C:/path/to/tcl/amd64
python tools/m19/build_crash_fixture.py
dotnet test tests/PumaDB.SqliteParityTests -c Release --filter FullyQualifiedName~M19TclAdapterTests
```

The Windows build links the observer into the test fixture; the Linux observer
resolves the fixture's exported SQLite symbols. Neither loads a second SQLite
engine to implement observer operations. Frozen Windows runs include Tcl's
runtime and use Windows Job objects for child lifetime and memory accounting.
Generated fixtures retain UTF-8/LF bytes across hosts. Final corpus qualification
is tracked separately in [M19.14](../../docs/archive/todo-m18-m19-2026-11-01.md#m1914--qualify-on-three-platforms-and-publish-final-coverageperformance);
a passing adapter control run alone does not qualify the complete corpus.
See the [port contracts, defects and validation record](../../docs/testing/m19-tcl-cross-platform.md)
for native profile checks, real process-cut evidence and host applicability.
The [final qualification record](../../docs/testing/m19-three-platform-qualification.md)
separates completed standard-suite/deployment checks, full corpus execution,
privileged host supplements and original-448 performance measurements.
Current Release/Debug discovery contains **867,539 NUnit cases** on all three
hosts. Their completed censuses have no missing owners or unresolved failures.
macOS has **866,458 passed / 1,081 excluded** per configuration. Windows has
**864,072 passed / 3,467 excluded** under SSH; five independently verified elevated
symlink owners bring unique coverage to **864,077 / 3,462 remaining exclusions**.
Ubuntu's Release census has **866,470 passed / 1,069 excluded**.
Current v315 qualification includes the default-expression and small-stack
corrections, all 55,281 affected owners per configuration and reviewed fresh
performance. Historical full-corpus inputs retain their original engine
identities. Ubuntu Release execution and current-build confirmation pass; its
Debug standard, affected-source, companion and hour-campaign scope remains
separate from a full Debug corpus run. All final exports are independently
verified. Original failures and interrupted runs remain visible alongside
their exact qualified replacements.

## Original import verification

The local macOS Release run passed **13,611 tests**, with **188 explicit skips**
and **zero failures**. All **3,400** engine tests also passed. The full
TRX ownership audit confirms all 46 original harness checks, seven provider
checks, and three new import audits passed. [Validation.json](Validation.json)
records the environment, oracle hash, TRX hashes, and run counts.

The 386 cases from original skipped sections 1, 3, 6, 7, 8, 9, 11, 12 and 13
are now enabled. [RestoredTests.json](RestoredTests.json) preserves their IDs;
[the feature report](../../docs/testing/sqlite-parity-features.md) explains the
implementation, WAL backup adaptation, added regression tests and performance checks.

## API adaptation

[Worker/ManagedConnection.cs](Worker/ManagedConnection.cs) is a test-only bridge
from the old suite's ADO-shaped operations to `Database.Prepare`, `Statement`
binding/stepping/reset, callbacks, backup, and incremental BLOB APIs. SQL and
parameters execute on PumaDB. Native SQLite is the independent oracle, never an
execution fallback for managed queries. The bridge preserves separate live
statements, UTF-8 tails, owned typed values, callback ownership, and connection
lifetimes. The worker project is built automatically with this test project.

Each case compares typed rows (including exact REAL bits), row shape and
multiplicity, errors and their phases/codes, change counters, transaction state,
and API observations as applicable. Original source assertions are also checked.
The imported `module-logical` and `stat1-logical` profiles retain their narrowly
scoped allowances for internal shadow-table counters and ANALYZE rowids; their
negative harness tests remain active.

Disposable logical fixtures use synchronous NORMAL. Storage-sensitive fixtures
retain FULL; `PUMADB_TEST_SYNC_MODE=fullsync` also uses FULL for logical fixtures.
File-backed PumaDB uses WAL. At native-to-Puma file handoff, a rollback-mode native
image is explicitly converted to WAL before PumaDB opens it. This is fixture
preparation; subsequent managed SQL and file operations use PumaDB. Journal-mode
behavior itself is excluded where it requires unsupported modes.

Workers retain per-case deadlines, a 512 MiB RSS ceiling, a 128 MiB managed heap
budget, and bounded files/results. A failed or over-budget case fails the run;
only the worker is replaced for the next independent case. macOS concurrency,
backup, checkpoint, and crash tests coordinate separate processes with explicit
acknowledgments and commit-stage cuts.

## Reviewed differences and exclusions

- [SkippedTests.md](SkippedTests.md) lists every skipped test, grouped by reason.
  [SkippedTests.json](SkippedTests.json) controls NUnit discovery-time exclusions.
- [DiagnosticExpectations.json](DiagnosticExpectations.json) records different
  diagnostic wording. Primary/extended error codes and phases remain checked.
- [RowOrderExpectations.json](RowOrderExpectations.json) records unordered queries
  compared as complete typed multisets, preserving duplicate counts.
- [InternalResultExpectations.json](InternalResultExpectations.json) identifies
  native ALTER validation's empty internal result sets, absent from PumaDB's API.
- [ColumnNameExpectations.json](ColumnNameExpectations.json) records two incidental
  unaliased expression-label differences; explicit aliases remain exact.
- [GoldenRebases.json](GoldenRebases.json) preserves both old and current native
  expectations for seven cases affected by the reference version/platform. Each
  rebase verifies the old assertion before applying the reviewed replacement.

The `changes` fixtures omit their old `journal_mode=OFF` setup and its `off`
result; all counter assertions remain. The native backup-in-use specialist
expects SQLITE_ERROR while PumaDB's public backup API reports SQLITE_BUSY; both
are asserted independently. Rollback-only macOS schedules remain explicit skips.

Execution timings are diagnostic, not controlled performance benchmarks. Use
[the repository benchmarks](../../benchmarks/README.md) for slowdown ratios.
[The import report](../../docs/testing/sqlite-parity.md) summarizes validation and
engine fixes discovered by this suite. Upstream notices remain in
[Upstream/NOTICE.md](Upstream/NOTICE.md).
