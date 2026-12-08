# ProjectTracker

Follow ProjectStore for schema seeding, hierarchy, label/comment data, FTS5 search, window progress and a transaction-protected completion rule. report/search/complete retain state across processes; completing twice creates only one activity row.

Uses the current public `PumaDB.Api` API on macOS arm64, Windows x64 and Linux x64.
Requires the SDK pinned in [global.json](../../global.json). macOS/Linux also build
the existing native OS shim with clang/cc; Windows uses its native OS calls directly.
The sample has no NuGet, native SQLite, ADO.NET or ORM dependency. It references the
engine project and shares only [small source helpers](../Shared/) with other samples.

```sh
dotnet run --project samples/ProjectTracker/ProjectTracker.csproj -c Release
```

Default execution creates and removes a private temporary directory. To retain its
synthetic data, select an empty directory on first use:

```sh
dotnet run --project samples/ProjectTracker/ProjectTracker.csproj -c Release -- --data-dir "artifacts/sample data/ProjectTracker"
dotnet run --project samples/ProjectTracker/ProjectTracker.csproj -c Release -- --data-dir "artifacts/sample data/ProjectTracker" --reset --durability normal
```

Default durability is WAL/FULL; `--durability normal` explicitly selects WAL/NORMAL
for file operations. Memory-only operations retain their own semantics. `--help`
lists commands. Unknown/incomplete arguments return 1. A marker rejects unrelated or
other-sample directories; reset removes only the known database files/sidecars, keeping
other files. Do not run two instances in the same directory. Demo data is synthetic,
not an importer for user databases.

Additional commands: `report`, `search`, `complete`. Use the same `--data-dir` to retain state.

Expected default demo output (object property order is irrelevant):

```json
{
  "tasks": [
    [
      1,
      "Release",
      null,
      "open"
    ],
    [
      2,
      "Write guide",
      1,
      "done"
    ],
    [
      3,
      "Test release",
      1,
      "open"
    ]
  ],
  "search": [
    [
      1
    ],
    [
      3
    ]
  ],
  "progress": [
    [
      "Release",
      1,
      3
    ]
  ],
  "invalidTransition": true,
  "activity": 1
}
```

The [dedicated sample tests](../../tests/PumaDB.SamplesTests/README.md) launch this
actual executable, check the expected output and applicable reopened file contents.
See [porting decisions](../PORTING.md) for unavailable alternative-provider features.
