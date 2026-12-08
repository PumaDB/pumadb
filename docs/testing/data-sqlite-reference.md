# M20 provider reference and coverage inventory

M20.0–M20.4 use Microsoft.Data.Sqlite **10.0.14**, on .NET 10. The baseline
is immutable; changing it requires regenerating and reviewing the inventories.
The production provider depends only on PumaDB and framework assemblies.

## Pinned inputs

| Input | Pin |
| --- | --- |
| Microsoft.Data.Sqlite / Microsoft.Data.Sqlite.Core | 10.0.14 |
| SQLitePCLRaw core, provider.e_sqlite3, bundle_e_sqlite3, lib.e_sqlite3 | 2.1.13 |
| NuGet repository commit, dotnet/dotnet | `0427b9abbead3fa64c6655eb4290c537397131fa` |
| Source-manifest EF Core commit | `4c96c90aa32d1d339911d82609f80200248c64f1` |
| Reference native SQLite | 3.53.3; source ID and compile options in the environment receipt |
| PumaDB engine target | SQLite 3.54.0; existing engine, unchanged by this slice |
| Local validation | macOS arm64, SDK 10.0.401, runtime 10.0.12 |

The exact [package/archive hashes](../../tests/PumaDB.Data.Sqlite.Tests/Reference/packages.json),
[upstream source provenance](../../vendor/microsoft-data-sqlite/10.0.14/provenance.json),
[SDK receipt](../../tests/PumaDB.Data.Sqlite.Tests/Reference/baseline.json),
[native build fingerprint](../../tests/PumaDB.Data.Sqlite.Tests/Reference/environment-macos.json)
and NuGet [lock file](../../tools/PumaDB.ProviderReference/packages.lock.json)
are checked in. Package metadata identifies the VMR commit; its source manifest
identifies the EF Core commit. Connection and physical-connection source files
were also compared byte-for-byte with that VMR checkout before adaptation.

The reference bundle enables foreign keys by default. The wrapper sets that
default through `DatabaseOptions.ForeignKeys`; direct engine defaults are
unchanged. Runtime/compile-option differences, including the different SQLite
versions, remain visible in the reference receipt.

Microsoft provider sources and tests are MIT licensed; attribution and
[license](../../vendor/microsoft-data-sqlite/10.0.14/LICENSE.txt) are retained,
including in the provider package. SQLitePCLRaw packages declare Apache-2.0;
SQLite itself is public domain. Those packages are test/benchmark dependencies.
The production adapters derive from the MIT reference and the PumaDB engine.

## Coverage ledger

The [API inventory](../../tests/PumaDB.Data.Sqlite.Tests/Reference/api.json)
contains **420 contract rows**, including type/interface inheritance, fields,
constructors, methods, properties, generic constraints, virtual/new-slot flags,
attributes, nullability and optional values. Namespace mapping is the only type
name substitution. Five rows describe three native-handle members and have
[explicit omitted-member dispositions](../../tests/PumaDB.Data.Sqlite.Tests/Reference/native-signature-boundaries.json):
connection `Handle`, reader `Handle`, and native `ThrowExceptionForRC`.
The two properties each have a separate getter inventory row.

The complete [test ledger](../../tests/PumaDB.Data.Sqlite.Tests/Reference/test-inventory.json)
contains **514 Microsoft methods and 689 expanded cases**. Repeated input values retain distinct source ordinals. Source
hashes, original attributes/skips, native-backend guards, milestone owners and
dispositions accompany each method. The target is .NET 10; older target-framework
qualification is outside the declared runtime profile. The backend union retains
encryption/native-runtime cases even though those backends are unsupported here.

Inventory is **not execution coverage**. M20.0–M20.4 port the 68 upstream command
methods / 71 cases and 41 builder methods / 60 cases, plus new differential,
ownership, fault and migration tests. The [completion record](m20-provider-completion.md) covers the later milestones.

Reconstructed support consists of:

- `PumaDB.ProviderReference`: reflection API capture, Roslyn test/data expansion,
  native environment oracle, and callback generation from the pinned MIT T4
  templates. Both generated callback files are reproduced byte-for-byte.
- `FaultFixture`: uses the existing `MemoryVfs` fault injector and an internal
  ownership-transfer constructor. It does not alter pager fields or add an engine.
- `PumaDB.ProviderWorker`: isolated streaming-memory checks and bounded probes
  of the pinned provider's embedded-NUL hang.
- A consumer body compiled against two different provider assemblies, differing
  only in namespace aliases and assembly references.

The [engine/source freeze](../../tests/PumaDB.Data.Sqlite.Tests/Reference/engine-freeze.json)
records the original 380 engine, benchmark, build and report inputs. M20.5–M20.9
preserves 379 unchanged inputs and records one native-differential BLOB rollback
fix in the [reviewed change overlay](../../tests/PumaDB.Data.Sqlite.Tests/Reference/engine-changes-m20-features.json).
The original freeze is never overwritten. The
[original 448 identities](../../tests/PumaDB.Data.Sqlite.Tests/Reference/original-448.json)
and [56 common/default/untiered controls](../../tests/PumaDB.Data.Sqlite.Tests/Reference/common-controls.json)
remain separate from provider benchmarks. Existing three-platform reports are
retained; this slice does not relabel their measurements as fresh runs.

Local feature-coverage reports join each M20.5–M20.9 Microsoft case to unique Release and Debug receipts.
`tools/provider_feature_coverage.py` rejects missing or collapsed identities and
unexpected outcomes. Corrected owner labels do not change source IDs or hashes.
The [API additions ledger](../../tests/PumaDB.Data.Sqlite.Tests/Reference/managed-api-additions.json)
records `SqliteBlob.Reopen` and the length getter's incidental implementation
attribute change without changing the pinned 420-row Microsoft API inventory.

## Reproduction and drift rejection

From the repository root:

```sh
python3 tools/provider_reference.py acquire
python3 tools/provider_reference.py verify
dotnet test tests/PumaDB.Data.Sqlite.Tests -c Release -m:1 -nr:false
dotnet test tests/PumaDB.Data.Sqlite.Tests -c Debug -m:1 -nr:false
```

Acquisition checks SHA-256 before accepting downloads and extracts only the
source manifest's allowlist. Verification rejects missing, changed, duplicate,
unclassified or stale source/API/test entries; it also re-expands member data
and regenerates callbacks. `--static-only` performs filesystem/package/ledger
checks without rebuilding the executable oracle. The unit suite checks the
inventory populations and compares the pinned assembly API with the wrapper.

Useful explicit regeneration commands, after a reviewed baseline update:

```sh
dotnet run --project tools/PumaDB.ProviderReference -c Release -- --api tests/PumaDB.Data.Sqlite.Tests/Reference/api.json
dotnet run --project tools/PumaDB.ProviderReference -c Release -- --inventory . tests/PumaDB.Data.Sqlite.Tests/Reference/test-inventory.json
dotnet run --project tools/PumaDB.ProviderReference -c Release -- --callbacks . src/PumaDB.Data.Sqlite
```

See [qualification and boundaries](m20-provider-qualification.md) and
[performance observations](../performance/performance-m20-provider-foundation.md).
