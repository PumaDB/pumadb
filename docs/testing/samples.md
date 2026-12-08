# Runnable samples and cross-platform validation

The [sample catalog](../../samples/README.md) contains **26 console projects**:
19 ports from the 23 projects supplied under `tmp/samples`, plus seven additions.
The original 24 use `PumaDB.Api`; `AsyncUsage` uses the optional `PumaDB.Async` API,
and M20's `ProviderUsage` uses the thin `PumaDB.Data.Sqlite` ADO.NET wrapper.
Shared helpers remain visible as sample source. Production uses the managed
engine; native SQLite remains a test oracle.

[PORTING.md](../../samples/PORTING.md) accounts for every supplied project and the
necessary adaptations. The four excluded projects are **DapperOrders**,
**EfCoreCatalog**, **ProviderConsumer** and **ConsumerIntegration**. Those are the
original porting decisions, not completed M20 ports. The new provider sample and
differential consumer tests now cover ADO.NET/Dapper contracts; EF integration and
alternative-only behavior retain [explicit limits](../design/m20-provider-migration.md).
These four exclusions do not appear as ignored or passing tests.

The new **SqlOwnership**, **SerializedImages**, **HooksAndDiagnostics**,
**WindowAndStatistics** and **CustomVirtualTables** projects demonstrate copied
UTF-8 SQL/bindings and tail offsets, statement/value lifetimes, owned database
images, hooks and error snapshots, custom windows and percentile aggregates, and
eponymous virtual tables with correlated cursors.

M14 adds **AsyncUsage**, demonstrating a bounded executor, transaction ownership,
prepared batches, owned streaming rows and strict close. Its historical 99-case
suite passes Debug and Release on macOS, Windows and the dedicated Ubuntu 24 VM;
see [M18 validation](validation-m18.md). The historical records below cover the
original 24 synchronous samples and 98 tests; [M14 qualification](m14-async.md)
retains the initial macOS async delivery.

M20 adds **ProviderUsage** for typed/base ADO.NET, parameters, streaming readers,
transactions, callbacks, incremental BLOBs, pooling and primary/extended errors.
The resulting **103-case** suite passes Release and Debug on all three hosts;
[M20 qualification](m20-provider-completion.md) retains the current receipts.

## Run and reproduce

From the repository root:

```sh
dotnet run --project samples/GettingStarted -c Release
dotnet run --project samples/ConcurrencyAndWal -c Release -- --durability normal
dotnet run --project samples/EnterpriseOrders -c Release -- --data-dir "artifacts/orders demo"
dotnet run --project samples/EnterpriseOrders -c Release -- report --data-dir "artifacts/orders demo"

dotnet test tests/PumaDB.SamplesTests/PumaDB.SamplesTests.csproj -c Release
dotnet test tests/PumaDB.SamplesTests/PumaDB.SamplesTests.csproj -c Debug
python3 tools/run-samples-tests.py --configuration Release --output artifacts/samples-tests/my-release
python3 tools/run-samples-tests.py --configuration Debug --output artifacts/samples-tests/my-debug
```

Use `python` on Windows when that is the installed interpreter's command. The
evidence runner requires a fresh output directory. It captures the exact command,
SDK/runtime, OS/architecture, source SHA-256 inventory, build/test log, TRX counts
and outcomes, and verifies that the hashed inputs remained unchanged during the
run. It fails when execution fails, no tests pass, or any reported outcome is not
`Passed`.

Prerequisites are the pinned .NET SDK, the test project's NUnit packages, and
clang/cc for the existing macOS/Linux OS shim. Windows uses native OS entry points
directly. The suite builds all sample executables through project references;
it needs neither the alternative `tmp/` tree nor a native SQLite oracle build.
The solution includes all samples and `PumaDB.SamplesTests`.

## Test coverage

The [dedicated NUnit suite](../../tests/PumaDB.SamplesTests/SampleTests.cs) launches
the real console programs in child processes, captures their output and errors,
and enforces a 60-second deadline per invocation. It uses fixed expected outputs
and persisted-data queries from [catalog.json](../../samples/catalog.json), not
expectations learned from the programs' output. Ports retain the original
expectations except for the documented memory and resource-budget adaptations.

| Test family | Cases | Assertions |
| --- | ---: | --- |
| Default executable demos | 25 | Exact text or specified JSON values; no SQLitePCL, Microsoft.Data.Sqlite, Dapper or EF dependency |
| Persistent invocation, reopen, rerun and reset | 46 | Every CLI sample in both modes; Unicode/space paths; file-backed examples reopened read-only; integrity/FK and catalog-specific data checks; unrelated files survive reset |
| Help, invalid arguments and directory ownership | 23 | Help creates no storage; invalid arguments fail; unrelated or other-sample databases survive rejected reset |
| EnterpriseOrders commands | 2 | Both modes; separate-process reservation, shipping, payment, cancellation and dispatch; idempotent replay, stock reconciliation and backup |
| ProjectTracker commands | 2 | Both modes; persistent completion, search, progress and one activity record after replay |
| Catalog/provenance audit | 1 | All 25 projects have documentation; all 23 supplied projects have a disposition; 19 ports and six additions |
| **Current total per configuration on each platform** | **99** | **No ignored or platform-excluded tests** |

Both durability selections run all applicable file workflows. The three
original memory-only examples retain memory-database semantics; accepting a durability
argument does not make them persistent. Most file demos refresh synthetic rows
on rerun, while ProjectTracker and EnterpriseOrders retain business progress.
Temporary directories are removed after handles close. Persistent runs require
an empty or already-owned directory, and `--reset` removes only known database
files and their WAL sidecars. Concurrent processes must use separate sample
directories unless the sample itself coordinates their connections.

## Original import validation

Validation completed on **2026-10-21**, using SDK **10.0.401** and .NET runtime
**10.0.12** on every host:

| Host | Debug | Release | Failures / skips |
| --- | ---: | ---: | ---: |
| macOS 26.6.2 arm64 | 98 passed (`docs/testing/results/samples-20261021/macos-debug-r1/summary.json`) | 98 passed (`docs/testing/results/samples-20261021/macos-release-r1/summary.json`) | 0 / 0 |
| Windows 11 x64, build 26300 | 98 passed (`docs/testing/results/samples-20261021/windows-debug-r1/summary.json`) | 98 passed (`docs/testing/results/samples-20261021/windows-release-r1/summary.json`) | 0 / 0 |
| Ubuntu 24.04 x64 VM, kernel 6.8.0-147 | 98 passed (`docs/testing/results/samples-20261021/linux-debug-r1/summary.json`) | 98 passed (`docs/testing/results/samples-20261021/linux-release-r1/summary.json`) | 0 / 0 |

That is **588 passing test executions**, covering the same 98 named cases in all
six runs. Every linked directory retains the original `test.log` and `samples.trx`
beside its summary. The combined verification record (`docs/testing/results/samples-20261021/validation.json`)
checks those evidence hashes, identical test identities, identical **315-file**
source/catalog/build inventories across all runs, and correspondence to the import's
source snapshot. All **251 engine inputs** match baseline commit
`cb11d97d2d9f6df4c91936de740d362e4cc89e1d`. The record also verifies that all
**123 inventoried original project files** still match the supplied sample hashes.

Windows and Linux used isolated source copies under
`~/pumadb/artifacts/samples-validation-r1/`; their existing development workspaces
were preserved. macOS ran the local working tree. The copied candidate contains
the engine, samples, test project and runner, so the remote runs also establish
that the suite has no hidden dependency on `tmp/samples` or prior native SQLite
build artifacts. During the original import, final edits after the candidate was
copied changed documentation only.

## Formatting follow-up

All **32 C# files** now use consistent statement blocks, indentation, continuation
lines and member spacing. Larger SQL batches and schemas use multiline layout.
Comments explain ownership, transaction/callback contracts and application
invariants. [Scoped editor settings](../../samples/.editorconfig) keep these
conventions local to the samples; the longest source line is 118 characters.

The formatting audit (`docs/testing/results/samples-format-20261021/formatting-audit.json`)
records before/after hashes for every file. C# token kinds and values match after
excluding trivia and the reviewed brace additions. SQL string literals retain
the same token kinds and exact token text, while non-SQL string values remain
identical. The formatter's `--verify-no-changes` check passes. Engine source,
test code, expected outputs and build inputs are unchanged.

The final formatted sources pass the same suite on **2026-10-21**, with SDK
**10.0.401** and runtime **10.0.12** on each host:

| Host | Debug | Release | Failures / skips |
| --- | ---: | ---: | ---: |
| macOS arm64 | 98 passed (`docs/testing/results/samples-format-20261021/macos-format-debug-r2/summary.json`) | 98 passed (`docs/testing/results/samples-format-20261021/macos-format-release-r2/summary.json`) | 0 / 0 |
| Windows x64 | 98 passed (`docs/testing/results/samples-format-20261021/windows-format-debug-r2/summary.json`) | 98 passed (`docs/testing/results/samples-format-20261021/windows-format-release-r2/summary.json`) | 0 / 0 |
| Ubuntu 24.04 x64 VM | 98 passed (`docs/testing/results/samples-format-20261021/linux-format-debug-r2/summary.json`) | 98 passed (`docs/testing/results/samples-format-20261021/linux-format-release-r2/summary.json`) | 0 / 0 |

The combined verification (`docs/testing/results/samples-format-20261021/validation.json`)
retains **588 passing executions**, identical test identities and source
inventories across the six runs, and hashes for the adjacent logs/TRX files.
Windows and Linux used new isolated copies under
`~/pumadb/artifacts/samples-format-validation-r2/`. Only the 32 sample C# inputs
differ from the original qualification's code/catalog/build inventory; the scoped
editor settings are hashed separately in the formatting audit. Earlier formatting
checks remain in `artifacts/samples-tests/`; the linked final runs include the
last continuation-line adjustments to DataTypes and PreparedAndStreaming.

## Scope and performance

This change adds sample code, tests, solution entries, documentation and a test
runner. Production engine source is unchanged. The tests establish functional
sample behavior; build/test elapsed time is not a slowdown ratio or performance
comparison with SQLite. The existing performance baselines remain applicable;
no new performance improvement or regression measurement is claimed here.

For throughput-sensitive usage, start with PreparedAndStreaming: prepare once,
bind typed values, drain to `DONE`, reset and reuse inside an explicit transaction.
The `Sql.Rows` helper intentionally materializes small sample results. SQL
transaction commands remain the engine API; `SampleTransaction` is a sample-only
convenience. Row streaming is synchronous. This work does not implement the M14
async proposal, shared-cache memory, provider APIs or additional journal modes.

These runs qualify the three listed hosts and JIT configurations. Existing
[M12 qualification](m12-qualification.md) separately covers engine reliability,
native interoperability and trimmed/NativeAOT deployment; this suite does not
repeat or extend those claims.
