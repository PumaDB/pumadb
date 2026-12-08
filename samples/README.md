# Runnable PumaDB samples

These **26 console projects** include 19 ports of the alternative samples supplied
under `tmp/samples` and seven new examples. The 24 direct synchronous examples use
`PumaDB.Api.Database` / `Statement` and have macOS, Windows and Linux qualification.
The `PumaDB.Async` example also passes on all three hosts in [M18 validation](../docs/testing/validation-m18.md). The new `ProviderUsage` sample uses the managed `PumaDB.Data.Sqlite` wrapper; samples have no ORM or native SQLite execution dependency.

```sh
dotnet run --project samples/BasicUsage -c Release
dotnet run --project samples/GettingStarted -c Release
dotnet run --project samples/ConcurrencyAndWal -c Release -- --durability normal
dotnet test tests/PumaDB.SamplesTests/PumaDB.SamplesTests.csproj -c Release
```

Use the SDK pinned in [global.json](../global.json). On macOS/Linux, the engine's
OS shim also needs clang/cc. Each project builds independently; the solution and
sample test project also build every sample. [Shared source helpers](Shared/)
handle CLI ownership, result checking and explicit SQL transactions; they are
sample code, not additional library APIs. No other sample executable is required.

Code style is scoped by [.editorconfig](.editorconfig). Keep comments focused on
API ownership/lifetimes, transaction boundaries and application invariants.

| Sample | Demonstrates |
| --- | --- |
| [ProviderUsage](ProviderUsage/) — new | ADO.NET migration, parameters, readers, transactions, callbacks, BLOBs, pooling and errors |
| [AsyncUsage](AsyncUsage/) — new | Bounded workers, async transactions, prepared batches and owned streaming |
| [BasicUsage](BasicUsage/) | First prepared query and typed binding |
| [GettingStarted](GettingStarted/) | Persistent CRUD, RETURNING, constraints |
| [DataTypes](DataTypes/) | Five storage classes, explicit date/GUID/decimal conventions |
| [SchemaEvolution](SchemaEvolution/) | Transactional migrations, STRICT, generated columns, indexes |
| [Transactions](Transactions/) | Savepoints, triggers, deferred foreign keys, UPSERT |
| [QueryRecipes](QueryRecipes/) | Joins, CTEs, recursion, windows, aggregates, pagination |
| [PreparedAndStreaming](PreparedAndStreaming/) | Prepared reuse, row ownership, keyset pagination |
| [JsonDocuments](JsonDocuments/) | JSON/JSONB, expression indexes, document traversal |
| [BlobAttachments](BlobAttachments/) | Incremental BLOB patches, rollback, bounded hashing |
| [ManagedFunctions](ManagedFunctions/) | Scalar/aggregate callbacks, collation, REGEXP |
| [Fts4Search](Fts4Search/) | External content, triggers, matchinfo, vocabulary |
| [Fts5Search](Fts5Search/) | External content view, ranked search, highlighting, maintenance |
| [SpatialCatalog](SpatialCatalog/) | RTREE candidates and exact geometric filtering |
| [MemoryAndAttachedDatabases](MemoryAndAttachedDatabases/) | Private memory, TEMP, ATTACH/DETACH |
| [ConcurrencyAndWal](ConcurrencyAndWal/) | Snapshots, readers, writer contention, checkpoints |
| [ResourceBudgets](ResourceBudgets/) | Spill, limits, Interrupt, progress cancellation |
| [BackupAndMaintenance](BackupAndMaintenance/) | Incremental backup, VACUUM/ANALYZE, read-only access |
| [ProjectTracker](ProjectTracker/) | Persistent task hierarchy, FTS search, activity and progress |
| [EnterpriseOrders](EnterpriseOrders/) | Inventory, invoices/payments, idempotency, audit and local outbox |
| [SqlOwnership](SqlOwnership/) — new | UTF-8 tail offsets, copied values, strict/deferred close |
| [SerializedImages](SerializedImages/) — new | Owned database images, bounds, independent copies |
| [HooksAndDiagnostics](HooksAndDiagnostics/) — new | Commit veto, WAL/update/trace hooks, owned error snapshots |
| [WindowAndStatistics](WindowAndStatistics/) — new | Custom window inverse callbacks, median/percentiles |
| [CustomVirtualTables](CustomVirtualTables/) — new | Eponymous module, BestIndex, hidden arguments, correlated cursors |

Except BasicUsage and AsyncUsage, every sample supports `--help`, `--data-dir DIRECTORY`,
`--reset` and `--durability normal|full`. Default runs create a unique temporary
directory and remove it after handles close. A retained directory must be empty
on first use; its marker prevents overwriting unrelated databases or another
sample's data. Reset removes only known sample database files and WAL sidecars,
preserving unrelated files. Never share a sample directory between simultaneous
runs. Default file durability is **WAL/FULL**; NORMAL is explicit.

```sh
dotnet run --project samples/EnterpriseOrders -c Release -- --data-dir "artifacts/orders demo"
dotnet run --project samples/EnterpriseOrders -c Release -- report --data-dir "artifacts/orders demo"
dotnet run --project samples/EnterpriseOrders -c Release -- settle --data-dir "artifacts/orders demo"
dotnet run --project samples/EnterpriseOrders -c Release -- backup --data-dir "artifacts/orders demo"
```

Most demos refresh synthetic rows on rerun; the two business samples retain
transactional progress. Consult each README and the independently specified
[catalog expectations](catalog.json). These are educational functional workflows,
not benchmark implementations or data importers for user databases.

[Porting decisions and the four unavailable provider samples](PORTING.md) account
for all 23 inputs. The [dedicated test suite](../tests/PumaDB.SamplesTests/README.md)
executes the real consoles and validates output, persisted contents, rerun/reset,
argument handling and business workflows. [Three-platform evidence](../docs/testing/samples.md)
records actual validation rather than assuming portability.
