# SqlOwnership

Prepare owned UTF-8 SQL including its tail, mutate input buffers, retain a copied row across Reset, then contrast TryClose BUSY with deferred Dispose and final child release. Column spans must not outlive their row; owned SqlValue copies may.

Uses the current public `PumaDB.Api` API on macOS arm64, Windows x64 and Linux x64.
Requires the SDK pinned in [global.json](../../global.json). macOS/Linux also build
the existing native OS shim with clang/cc; Windows uses its native OS calls directly.
The sample has no NuGet, native SQLite, ADO.NET or ORM dependency. It references the
engine project and shares only [small source helpers](../Shared/) with other samples.

```sh
dotnet run --project samples/SqlOwnership/SqlOwnership.csproj -c Release
```

This sample uses a private memory database and regenerates its results on every
run; it does not persist a database file. It accepts the shared `--help`,
`--data-dir`, `--reset` and `--durability normal|full` arguments for a consistent
CLI. A supplied data directory retains only its ownership marker. Durability
selection does not change memory-database semantics. Unknown or incomplete
arguments return 1.

Expected default demo output (object property order is irrelevant):

```json
{
  "owned": "café",
  "retained": "café",
  "answer": 42,
  "strictBusy": true,
  "sqlOwned": true,
  "closed": true
}
```

The [dedicated sample tests](../../tests/PumaDB.SamplesTests/README.md) launch this
actual executable, check the expected output and applicable reopened file contents.
See [porting decisions](../PORTING.md) for unavailable alternative-provider features.
