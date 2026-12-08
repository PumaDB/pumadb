# Provider differential tests

These tests compare the thin managed provider with pinned Microsoft.Data.Sqlite
10.0.14 and its shipping SQLitePCLRaw bundle. Native SQLite is a test dependency,
never a production fallback. See the [completion record](../../docs/testing/m20-provider-completion.md)
for platform results, all exclusions and package checks, and the
[migration profile](../../docs/design/m20-provider-migration.md) for supported consumers.

The [Microsoft test inventory](Reference/test-inventory.json) has 514 methods
and 689 expanded cases. The M20 runs passed 665 of those cases and recorded
24 named exclusions. Supplemental tests cover lifecycle, faults, consumers and
performance. Run `tools/provider_completion_coverage.py` with Release and Debug
TRX files to generate a case-by-case execution ledger.

```sh
python3 tools/provider_reference.py verify
dotnet test tests/PumaDB.Data.Sqlite.Tests -c Release -p:UseSharedCompilation=false -m:1 -nr:false
dotnet test tests/PumaDB.Data.Sqlite.Tests -c Debug -p:UseSharedCompilation=false -m:1 -nr:false
```

Run from the repository root, with qualified native profiles under
`artifacts/native`. Use `python` on Windows. The original pool stress tests and
isolated memory/handle workers are intentional; a short smoke run is not full
coverage. `tools/provider_completion_coverage.py` verifies saved Release/Debug
receipts against every source case. The provider suite is separate from the
engine's original 448 performance scenarios and the full M19 Tcl corpus.
