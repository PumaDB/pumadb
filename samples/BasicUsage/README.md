# BasicUsage

Prepare a parameterized SELECT, bind a copied string, consume ROW and check DONE. This minimal memory-only example prints `PumaDB: 42` and takes no command-line arguments.

Uses the current public `PumaDB.Api` API on macOS arm64, Windows x64 and Linux x64.
Requires the SDK pinned in [global.json](../../global.json). macOS/Linux also build
the existing native OS shim with clang/cc; Windows uses its native OS calls directly.
The sample has no NuGet, native SQLite, ADO.NET or ORM dependency. It references the
engine project and shares only [small source helpers](../Shared/) with other samples.

```sh
dotnet run --project samples/BasicUsage/BasicUsage.csproj -c Release
```

Expected default demo output (object property order is irrelevant):

```text
PumaDB: 42
```

The [dedicated sample tests](../../tests/PumaDB.SamplesTests/README.md) launch this
actual executable, check the expected output and applicable reopened file contents.
See [porting decisions](../PORTING.md) for unavailable alternative-provider features.
