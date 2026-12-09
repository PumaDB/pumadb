# PumaDB for .NET 10

Install `PumaDB` for the embedded engine, `PumaDB.Data.Sqlite` for ADO.NET or
`PumaDB.Async` for the worker-backed async API. Both adapters depend on the
engine. The runtime targets are macOS arm64, Windows x64 and glibc Linux x64
on Ubuntu 24.04. Keep the packaged native library with the application on Unix.

```csharp
using PumaDB.Api;
using PumaDB.Values;

using var db = Database.Open("notes.db");
db.Execute("CREATE TABLE IF NOT EXISTS notes(body TEXT)");
var rows = db.Query("INSERT INTO notes VALUES(?1) RETURNING body", SqlValue.FromText("hello"));
Console.WriteLine(rows[0][0].GetText());
```

New persistent databases use WAL/FULL. Use the backup API for a consistent
live copy. Before opening a rollback-journal database writable, back it up,
close other users, recover and convert it to WAL with native SQLite, then
verify integrity. Use separate processes for concurrent PumaDB and native
SQLite access to the same file on a local filesystem.
