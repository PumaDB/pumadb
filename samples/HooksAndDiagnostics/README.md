# HooksAndDiagnostics

Observe update/trace/rollback/WAL callbacks, veto a commit and retain an ErrorInfo snapshot across later calls. A WAL hook runs after publication; a commit veto runs before it. Restricted callbacks do not execute nested SQL. Setting autocheckpoint replaces the WAL hook.

Uses the current public `PumaDB.Api` API on macOS arm64, Windows x64 and Linux x64.
Requires the SDK pinned in [global.json](../../global.json). macOS/Linux also build
the existing native OS shim with clang/cc; Windows uses its native OS calls directly.
The sample has no NuGet, native SQLite, ADO.NET or ORM dependency. It references the
engine project and shares only [small source helpers](../Shared/) with other samples.

```sh
dotnet run --project samples/HooksAndDiagnostics/HooksAndDiagnostics.csproj -c Release
```

Default execution creates and removes a private temporary directory. To retain its
synthetic data, select an empty directory on first use:

```sh
dotnet run --project samples/HooksAndDiagnostics/HooksAndDiagnostics.csproj -c Release -- --data-dir "artifacts/sample data/HooksAndDiagnostics"
dotnet run --project samples/HooksAndDiagnostics/HooksAndDiagnostics.csproj -c Release -- --data-dir "artifacts/sample data/HooksAndDiagnostics" --reset --durability normal
```

Default durability is WAL/FULL; `--durability normal` explicitly selects WAL/NORMAL
for file operations. Memory-only operations retain their own semantics. `--help`
lists commands. Unknown/incomplete arguments return 1. A marker rejects unrelated or
other-sample directories; reset removes only the known database files/sidecars, keeping
other files. Do not run two instances in the same directory. Demo data is synthetic,
not an importer for user databases.

Expected default demo output (object property order is irrelevant):

```json
{
  "veto": true,
  "rollbackObserved": true,
  "commitObserved": true,
  "updateObserved": true,
  "traceObserved": true,
  "savedCode": "ConstraintUnique",
  "diagnosticOwned": true,
  "checkpoint": "Ok",
  "rows": [
    [
      1,
      "kept"
    ]
  ]
}
```

The [dedicated sample tests](../../tests/PumaDB.SamplesTests/README.md) launch this
actual executable, check the expected output and applicable reopened file contents.
See [porting decisions](../PORTING.md) for unavailable alternative-provider features.
