# PumaDB.SamplesTests

Dedicated NUnit tests for the actual console programs under [samples/](../../samples/).
The project builds all 26 sample executables and launches them in child processes,
with bounded execution time and captured stdout/stderr. It does not substitute
test-only implementations of sample logic.

```sh
dotnet test tests/PumaDB.SamplesTests/PumaDB.SamplesTests.csproj -c Release
dotnet test tests/PumaDB.SamplesTests/PumaDB.SamplesTests.csproj -c Debug
python3 tools/run-samples-tests.py --configuration Release --output artifacts/samples-tests/my-run
```

Prerequisites match the repository engine: pinned .NET SDK, cached/restorable NUnit
packages, and clang/cc for the macOS/Linux OS shim. Tests run from a source checkout;
no `tmp/` inputs, native SQLite build, server, ORM or network service is required.

Coverage includes independently specified JSON/text output, readonly reopening and
integrity/foreign-key checks, catalog-specific persisted queries, both WAL durability
modes, Unicode/space paths, repeated execution, safe reset, invalid arguments/help,
unrelated/other-sample directory rejection, and multi-process persistent workflows
for ProjectTracker and EnterpriseOrders (including backup and idempotent replay).
The catalog audit accounts for all source projects and requires every runnable
sample to have documentation. Dependencies are checked for accidental SQLitePCL,
Microsoft.Data.Sqlite, EF Core or Dapper references.

The four unavailable provider examples are documented in [PORTING.md](../../samples/PORTING.md),
not marked as skipped tests. [Validation evidence](../../docs/testing/samples.md)
records the exact platform/configuration counts and source hashes. This suite is
functional coverage; its elapsed time is not a database performance comparison.

The new AsyncUsage case is qualified locally on macOS in M14. The earlier 24 samples
retain their separate three-platform qualification; see `docs/testing/m14-async.md`.

M20 adds `ProviderUsage` using the managed ADO.NET wrapper. Its NORMAL/FULL, persisted data, reset and argument cases run in this same suite; see [M20 qualification](../../docs/testing/m20-provider-completion.md).
