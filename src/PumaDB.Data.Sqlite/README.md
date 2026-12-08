# PumaDB.Data.Sqlite

An ADO.NET provider over PumaDB's managed engine, with familiar `SqliteConnection`,
`SqliteCommand`, parameter, reader, transaction, callback and BLOB types.

```csharp
using PumaDB.Data.Sqlite;

using var connection = new SqliteConnection("Data Source=example.db");
connection.Open();

using var command = connection.CreateCommand();
command.CommandText = "SELECT $value";
command.Parameters.AddWithValue("$value", 42L);
Console.WriteLine(command.ExecuteScalar());
```

This is the **M20 local preview**. Source migration changes the package and
namespace and requires recompilation. It is not an assembly or native ABI
substitute for Microsoft.Data.Sqlite. The supported profile includes parameters,
conversions, streaming readers, metadata, transactions, callbacks, incremental
BLOBs, backup, pooling, generic ADO.NET and Dapper. `SqliteBlob.Reopen(long)` is
a PumaDB addition. EF Core's concrete-provider function registration requires a
separate integration adapter.

The provider uses the existing PumaDB C# API. It contains no second SQL engine,
native SQLite fallback or async scheduler. Native SQLite handles, extensions,
custom native VFS, encryption, shared cache and rollback-journal modes are outside
the supported profile. The target framework is .NET 10. New file databases use
WAL/FULL; opt into WAL/NORMAL explicitly with `PRAGMA synchronous=NORMAL` after
opening. Convert existing rollback-journal files to WAL using SQLite before
migration; this provider does not convert them on open.

Async-shaped methods have the pinned Microsoft provider's synchronous execution
semantics. Cancellation tokens are checked before supported operations;
`Cancel()` is a no-op, matching that provider. Use the separate `PumaDB.Async`
library for its queued managed-engine API; this provider does not depend on it.

See `docs/design/m20-provider-migration.md` for exact boundaries and migration,
`docs/testing/m20-provider-completion.md` for qualification evidence, and
`docs/performance/performance-m20-provider-completion.md` for both
provider/reference and provider/direct-engine performance ratios. The M20
packages were built for local qualification. PumaDB's original engine and
provider code is licensed under the MIT License.

The managed surface and conversion code are adapted from Microsoft.Data.Sqlite
10.0.14 under the MIT license. Attribution remains in the source and packaged
license. SQLitePCLRaw and Microsoft.Data.Sqlite are test-only reference packages.
