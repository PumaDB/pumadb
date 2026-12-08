# ADO.NET provider migration

Run `dotnet run --project samples/ProviderUsage` or add
`-- --data-dir /path/to/empty-directory --durability normal` for persistent data.

The sample uses `PumaDB.Data.Sqlite` instead of `Microsoft.Data.Sqlite` and shows
typed and generic ADO.NET, parameters, prepared execution, transactions, readers,
managed callbacks, incremental BLOB writes, pooling and primary/extended errors.
Persistent databases use WAL with FULL by default; NORMAL is explicit.

Existing writable rollback-format databases must first be converted to WAL by
native SQLite. Native handles, extension loading, encryption and shared cache
are outside this provider's profile. Async-shaped provider calls remain
synchronous, matching the pinned Microsoft provider. `PumaDB.Async` is a separate
API when serialized asynchronous ownership is needed.
