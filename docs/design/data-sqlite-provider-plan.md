# PumaDB.Data.Sqlite: thin provider plan and source review

Planning review: **2026-11-01**. Implementation tasks are in
[M20](../archive/todo-m20-2026-11-02.md). No provider implementation or provider benchmark result is
claimed by this document.

The user requested a **simple wrapper over PumaDB's native-style C# API**.
`PumaDB.Data.Sqlite` will translate ADO.NET calls and values into existing engine
operations. The engine continues to own SQL parsing, planning, execution,
transactions, locking, WAL, page caching, limits and platform I/O.

## Replacement contract

The goal is to replace Microsoft.Data.Sqlite in managed ADO.NET applications on
the current PumaDB runtime/platform/SQL profile, with package/reference and
namespace changes only. Use package, assembly and namespace
`PumaDB.Data.Sqlite`, with familiar `SqliteConnection`, `SqliteCommand`,
`SqliteDataReader` and other `Sqlite*` types. Recompile consumers against these
types; test unchanged application bodies through namespace aliases. Keep the
engine's existing `PumaDB.Api` API available independently.

This is **source and observable-behavior compatibility**, not an assertion that
a differently named assembly can replace Microsoft's assembly in an already
compiled application. In particular, a thin wrapper cannot manufacture native
`sqlite3*`/`sqlite3_stmt*` objects. Microsoft's documented `Handle` properties
expose SQLitePCLRaw objects and support native calls.
[Microsoft interoperability contract](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/interop).

Record native handles and `ThrowExceptionForRC`'s native-handle overload,
native extension loading, custom native VFS/encryption backends, precompiled
consumers that require Microsoft's concrete types, and additional target
frameworks as separate compatibility boundaries. Do not expose fake handles,
delegate execution to native SQLite, rewrite third-party assemblies, copy the
alternative engine or expand storage modes to make the provider appear complete.
Full unqualified replacement remains unproven while any such required contract
is unsupported. The release must state the tested replacement profile and list
every remaining difference; exclusions never count as passing compatibility.

The planning reference is
[Microsoft.Data.Sqlite 10.0.14](https://www.nuget.org/packages/Microsoft.Data.Sqlite/10.0.14),
the stable version shown during this review. Its package lists .NET Standard 2.0
and SQLitePCLRaw dependencies; PumaDB currently targets .NET 10. M20.0 must pin
the actual package, corresponding source commit, reference assembly, native
bundle and public tests before implementation. Links to moving source trees in
this review are research pointers, not frozen execution evidence. A full
tagged-source/API audit has not yet been executed.

## Alternative input inventory

`tmp/` contains **23 provider files and five test files: 3,701 lines total**.
All provider files use `Microsoft.Data.Sqlite`; they reference another engine's
`PumaDbDatabase`, `SqlSession`, `CompiledQuery`, `PumaDbVmState`, storage and
platform internals. These types are not the current engine's adapter boundary.

The supplied five test files declare **50 test methods**, before expansion of
attributes and generated inputs. This is an inventory, not 50 executed cases.

| Supplied test file | Methods | Porting focus |
| --- | ---: | --- |
| `tmp/ProviderSurfaceTests.cs` | 16 | API shape, virtual dispatch, builder, conversion matrices, callback overloads, pooling, defaults and reopening |
| `tmp/ProviderReaderParityTests.cs` | 9 | Reader states, behavior flags, batch error order, owned values, names, metadata and date conversions |
| `tmp/ProviderQueryTests.cs` | 12 | Differential SQL, prepare/rebind, bounded streaming, cancellation, schema invalidation and numeric boundaries |
| `tmp/ProviderResourceLimitTests.cs` | 3 | Limits, error codes and reuse after failure |
| `tmp/ProviderStorageFailureTests.cs` | 10 | Fault translation, commit/rollback association, BLOB failure, metadata failure, failed close/open cleanup |

Several dependencies are absent from the supplied tree: project files, the
reference package/version manifest, `ProviderApiContract`, `ProviderOracleHost`,
`eng/compatibility/provider-api.json`, `provider-baseline.json`, the callback
generator, storage fault helpers and the streaming-memory child host. There are
no supplied benchmark artifacts or license/provenance files. Reconstruct the
test infrastructure, record attribution before copying, and measure proposed
gains locally; the source alone establishes no speedup or complete API parity.

For identification, SHA-256 of the sorted source manifest is
`283199ffa249d80130290db6e8a5202d1d2d99c8d1403cfd080362c65984cb04`.
The manifest encoding is UTF-8, one entry per supplied C# file:
`relative_path + NUL + lowercase_file_sha256 + LF`, sorted by relative path.
M20.0 will preserve the actual inputs and individual test ownership outside
volatile `tmp/` before porting.

## Reuse decisions

| Alternative code | Useful material | Decision for the thin wrapper |
| --- | --- | --- |
| `SqliteConnectionStringBuilder.cs`, `SqliteLocations.cs` | Keyword aliases, enum values, URI/path cases | Adapt builder behavior; use current engine open/URI handling, with one documented normalization boundary |
| `SqliteConnection.cs`, `SqliteTransaction.cs`, `SqliteFactory.cs`, `SqliteException.cs` | ADO.NET surface and lifecycle cases | Reimplement around current public handles and errors; remove direct pager/file/platform ownership |
| `SqliteCommand.cs`, `SqliteParameterBindings.cs` | Multi-result state and statement-boundary binding semantics | Drive `Database.Prepare`/`Statement.Step`; retain statement-owned parameter ordinal maps where measured |
| `CommandFrames.cs` | Bounded reuse and invalidation tests | Do not port VM-frame or constant-result caches; reset/rebind the engine's `Statement` |
| `SqliteParameter.cs`, `SqliteValueBinding.cs`, `SqliteConversions.cs`, `SqliteCallbackValue.cs` | CLR conversion cases and mutable input ownership | Adapt conversions once at the provider boundary; avoid repeated boxing, VM-register construction and redundant BLOB copies |
| `SqliteDataReader.cs` | Reader states, batching, names, typed access and metadata contracts | Read the current statement incrementally; use engine metadata and copy only where the public contract requires ownership |
| `SqliteFunctions.cs`, `SqliteFunctions.Generated.cs` | Generic callback overload pattern | Generate adapters to existing scalar/aggregate/collation registrations, preserving roots and registration lifetimes |
| `SqliteBlob.cs`, `SqliteBackup.cs` | Stream and backup surface, failure/lifetime tests | Delegate to existing `BlobHandle` and backup operations; do not read/update whole table records |
| `SqlitePool.cs` | Bounded leases, clear-generation and file-replacement tests | Pool only complete engine handles with verified reset/cleanup; benchmark actual reuse |
| `CommandExecution.cs`, `ConnectionCallGate.cs`, `ConnectionSerialization.cs` | Ownership/cancellation race cases | Reuse existing engine synchronization and busy handling; do not import another scheduler, timer policy or call-gate hierarchy |
| `SqliteSchema.cs` | Schema collection and unsupported-operation tests | Check pinned provider behavior; generic documentation and supplied tests disagree about `GetSchema` support |

The source review found concrete costs and compatibility risks to avoid:

- `SqliteBlob.Load` copies complete values; `Write` copies the complete BLOB and
  record again. Existing PumaDB `BlobHandle.Read`/`Write` can operate on ranges.
- `SqlitePool.RentDatabase` closes and reopens the retained handle; the alternative
  native-platform path bypasses that rental. It is not evidence of effective
  pooling for our normal WAL workload.
- `SqliteDataReader.Converted` and callback conversions allocate another VM
  register for nontrivial casts; use existing value conversions or small typed
  adapters. `GetChars` repeatedly creates a stream and skips from its beginning;
  test sequential chunk access before selecting a simpler equivalent.
- Parameter snapshots clone mutable BLOBs and compare them again on reuse.
  Correct statement-boundary snapshots matter; retain only copies needed for
  that contract and include changing large BLOBs in measurements.
- `ReadSchemaTable` scans source rows for each origin column. First determine
  whether the pinned provider requires these observations; metadata-only and
  data-dependent paths need separate tests and timings. Do not replace required
  behavior with cheaper guessed metadata.
- The alternative execution owner installs CPU deadlines and optional serialized
  connection gates. Compare reference busy-timeout/cancellation semantics before
  reusing any policy; these are not automatically Microsoft.Data.Sqlite behavior.
- `ServerVersion` is hard-coded to `3.53.4`. Report the current engine version.
  `Open` rejects passwords, VFS selection and disk shared cache, and extension
  methods reject native loading. API reflection tests skip native signatures.
  These exclusions cannot establish full replacement.

Some supplied assertions describe alternative-only restrictions, such as
`FileAccessRequiresExplicitOwnership`. Preserve their identity and disposition,
but rewrite the adapter test to the current engine/reference contract. Do not
introduce that restriction into PumaDB. Keep supported resource/fault controls
as engine-wrapper tests, separate from Microsoft compatibility assertions.

## Adapter boundary

| Provider responsibility | Existing PumaDB operation |
| --- | --- |
| Connection open/close, settings, diagnostics | `Database.Open`/`TryOpen`, `DatabaseOptions`, `LastError`, `TryClose`/`Dispose` |
| Prepare and consume SQL batches | `Database.Prepare`, consumed UTF-8 count, `Statement.Step`, `Reset`, `FinalizeStatement` |
| Bind parameters and expose rows | `Statement` parameter names/ordinals, typed binds/getters, `CopyValue` |
| Changes, metadata and origin information | `Database.Changes`, `LastInsertRowId`, `Statement.GetColumnMetadata`, table metadata |
| Transactions and savepoints | Existing engine SQL transaction operations and `AutoCommit`/transaction-state inspection |
| Busy policy and interrupt | `Database.SetBusyTimeout`, existing busy callbacks and `Interrupt`, with reference-provider semantics |
| Functions, aggregates and collations | `RegisterScalar`, `RegisterAggregate`, `RegisterCollation`, registration ownership |
| Incremental BLOB stream and backup | `Database.OpenBlob`, `BlobHandle`, `BeginBackup`/`BackupTo` |
| Physical storage and durability | Existing VFS and pager configuration; WAL/NORMAL and WAL/FULL |

Prefer public APIs. If a required metadata or lifetime operation is not exposed,
add only a small reviewed accessor to existing engine behavior, with focused
tests; do not grant the provider broad access to parser, VM or pager internals.
The provider may own connection/command/reader state, conversion adapters,
prepared-statement leases and a bounded connection pool. It must not own another
query executor, storage implementation, optimizer or query-result cache.

Microsoft documents synchronous execution for its ADO.NET async methods.
Preserve the pinned provider's task, cancellation and exception behavior using
the synchronous engine. Keep `PumaDB.Async` and its worker-backed execution
separate; do not add `Task.Run` or a second queue to the provider by default.
[Microsoft async contract](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/async).

## Validation and performance approach

Use two implementations of the same consumer scenarios: the pinned Microsoft
package as the behavioral reference, and the new wrapper over PumaDB. A reference
process or explicit assembly aliases must prevent testing the same implementation
twice. Use upstream tests, the five supplied suites, derived-type/ADO.NET dispatch
tests and real package consumers. In particular, passing Dapper through
`DbConnection` does not establish EF Core compatibility with concrete Microsoft
types. Test those separately and report any required consumer adapter/rebuild.

Report provider time / Microsoft.Data.Sqlite time and provider time / direct
PumaDB time separately. Use the shipping native bundle for replacement behavior;
add a separately labelled matched-SQLite-build comparison for attribution. Freeze
work, SQL, consumption, pooling, transaction/durability modes and process/runtime
settings. Do not credit a faster engine version or weaker synchronization to
the provider. No provider performance numbers are available at planning time.

Keep the original 448 synchronous engine scenarios separate, with the established
five cumulative threshold counts and common/indexed-operation protection. The
full performance and three-platform acceptance tasks are in M20.13–M20.14.

## Reference pointers

- [Microsoft.Data.Sqlite public types](https://learn.microsoft.com/en-us/dotnet/api/microsoft.data.sqlite?view=msdata-sqlite-10.0.0)
- [Upstream provider source](https://github.com/dotnet/efcore/tree/main/src/Microsoft.Data.Sqlite.Core)
- [Upstream provider tests](https://github.com/dotnet/efcore/tree/main/test/Microsoft.Data.Sqlite.Tests)
- [Connection-string contracts](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/connection-strings)
- [Transactions and isolation](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/transactions)
- [ADO.NET limitations](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/adonet-limitations)
- [Current engine API contract](../reference/api-contract.md),
  [feature boundaries](../reference/feature-matrix.md),
  [async API design](async-api.md)

Resolve documentation/source discrepancies against the pinned executable package
and source, with a differential test. Do not infer compatibility from API names
or from the alternative project's previous exception list.
