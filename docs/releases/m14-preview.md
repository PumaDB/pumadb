# PumaDB M14 local preview

`PumaDB.Async` adds an optional asynchronous caller API to the synchronous `PumaDB`
engine. It requires the matching M14 core package. The executor uses bounded blocking
workers; the storage engine and callbacks remain synchronous.

```csharp
using PumaDB.Async;

await using var database = await AsyncDatabase.OpenAsync(":memory:");
await database.ExecuteAsync("CREATE TABLE notes(body TEXT)");
await database.ExecuteAsync("INSERT INTO notes VALUES('hello')");
await foreach (var row in database.StreamAsync("SELECT body FROM notes"))
    Console.WriteLine(row[0].GetText());
```

Use explicit async transactions to retain ownership across awaits. Dispose children
before connections, and connections before custom executors. Result-code methods
return owned snapshots and commit effects. Cancellation waits for the executing call
and cleanup; it is not a guarantee that a write rolled back.

This local preview is qualified on macOS arm64 with .NET 10. The local core package
includes the build host's native VFS shim. It is not a new cross-platform release;
Windows/Linux async qualification and other runtime-specific package payloads remain
future work. No package is published by the build.

The macOS follow-up reduces snapshot allocation, worker switching, prepared-batch
bookkeeping and repeated script validation. The optimized local packages are under
`artifacts/release/m14-async-opt-final/packages/`; the [measurement report](../performance/performance-m14-async-optimization.md)
and package evidence (`docs/testing/results/m14-async-optimization/package-validation.json`)
identify the exact assemblies. The earlier preview artifacts remain historical.

In the source checkout, see `docs/design/async-api.md`,
`docs/testing/m14-async.md`, `docs/performance/performance-m14.md`, and
`samples/AsyncUsage` for contracts, evidence, and a complete runnable example.
