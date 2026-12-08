# M20.10–M20.14 provider completion evidence

The implementation remains a simple wrapper over the managed PumaDB engine.
No scheduler, alternative engine, second plan/result cache or native SQLite
execution dependency is added. The [migration profile](../design/m20-provider-migration.md)
defines exactly which source consumers can replace Microsoft.Data.Sqlite and
which require adaptation. Native ABI, assembly identity, shared cache,
rollback-journal writes and EF Core function registration remain named boundaries.

The declared thin-wrapper profile passes final qualification on macOS arm64,
Windows x64 and the dedicated Ubuntu 24.04 x64 VM. The final performance tables
and regression dispositions are maintained in the
[performance report](../performance/performance-m20-provider-completion.md).

## Source and API reconciliation

The published [Microsoft inventory](../../tests/PumaDB.Data.Sqlite.Tests/Reference/test-inventory.json) covers 514 methods and 689 expanded cases. The M20 runs passed 665 Microsoft cases and recorded 24 exclusions. The original qualification also ran a separate set of private tests.

To recreate the execution ledger, pass distinct Release and Debug TRX files to `tools/provider_completion_coverage.py`. The tool checks that each case maps to one execution per configuration and verifies its outcome.

The API check preserves the pinned **420 rows**, accounting explicitly for five
native-signature rows and the requested `SqliteBlob.Reopen` addition. Generated
callback overloads are reproduced from the pinned MIT templates. The verifier
retains 379 unchanged engine/benchmark/report inputs and the one reviewed M20.5–.9
incremental-BLOB rollback fix. **M20.10–.14 changes no engine source.**

## Defects corrected

| Finding | Correction and regression coverage |
| --- | --- |
| Concurrent first opens sometimes return BUSY while initializing WAL | Retry the existing managed open operation using the logical connection's timeout. The ordinary successful path has no timer allocation. The original 16-worker, 1,000-wave source test remains intact. |
| Temporary DataSource exposed an engine-private filename | Preserve the empty DataSource contract while open; verify temporary database and DataDirectory behavior. |
| Physical VFS close failure left the logical connection Open | Translate primary/extended diagnostics, finish physical cleanup and set Closed in a finally block. Inject failures across main/TEMP/attached files and verify zero live files and successful reopen. |
| ClearPool retained collected logical owners until a pruning timer | Match reference `SqliteConnectionPool.Clear` reclamation immediately. New tests verify the closed engine's MISUSE state, file release and reuse for both ClearPool and ClearAllPools. No ordinary rental path gains work. |

The Windows run exposed the last defect: the upstream leaked-connection case
passed its body but could not delete the locked database during teardown. Unix
unlink had masked the resource leak. Both the original source case and the new
platform-independent disposal checks now exercise it directly.

Two file replacement fixtures assumed Unix unlink semantics. Windows correctly
rejects deletion/replacement while a pooled file handle is open. They now compare
the same pinned native restriction and perform replacement after ClearPool;
the Unix identity-change detection controls remain intact. Fixture teardown
restores the working directory even if cleanup fails.

## Differential and consumer coverage

- **76 async/error state combinations** compare typed/base dispatch, completed,
  faulted and canceled tasks versus synchronous exceptions, pre-canceled tokens,
  invalid state, transactions, getters, readers and disposal. Additional callback
  and real busy-wait races show that late Cancel/token cancellation follows the
  pinned provider's no-op behavior without affecting later commands.
- SQL syntax, constraints, missing objects, callbacks, progress/compile limits,
  readonly files, I/O, allocation, open/close and observer failures preserve codes,
  messages, observable state and subsequent reuse. Real public VFS injection
  supplies OOM and extended close errors; it does not replace private pager fields.
- Original pool stress retains **six million logical opens** while clearing
  pools. Independent workers measure bounded memory and OS handles. Streaming
  5,000 and 30,000 1-KiB values verifies checksums and flat retained growth.
- The same consumer bodies run against the Microsoft and PumaDB providers for
  typed/base ADO.NET, factory dispatch, Dapper 2.1.66 sync/async, DataTable.Load,
  round-trip types, prepared reuse, transactions, multiple results and 128-KiB
  BLOB streaming.
- EF Core SQLite 10.0.14 separately exercises construction, queries, migrations,
  transactions and function registration. The first four work for the tested
  model. `ef_compare` registration depends on the concrete Microsoft connection
  type and fails with PumaDB; a separate EF integration adapter is required.
  This is an asserted boundary, not a skipped failure or full EF replacement claim.
- New/existing WAL and rollback-format file matrices verify default FULL,
  explicit NORMAL/FULL, native interoperability, unchanged existing bytes and
  conservative journal-sidecar rejection. Read-only rollback-format files retain
  their header even though the engine's journal_mode PRAGMA reports its WAL profile.

Alternative-only ownership, cancellation, private-cache inspection and custom
budget policies are not copied into production. Every changed source assertion
has a reason in the ledger and a replacement current-API contract. Source iteration
counts and expanded input identities remain visible.

## Platform qualification and package

The final source freeze is
`source-v2/source-manifest.json` (`artifacts/m20-completion/source-v2/source-manifest.json`).
Remote work runs under `~/pumadb/artifacts/qualification/m20-final/source-v1`
with the verified v2 overlay; the directory name is retained for incremental
build reuse, not a claim that the original v1 bytes are current. The original
snapshot, overlay, before-provider binary and native-library hashes remain recorded.
The generated public API inventory is provisioned separately from the source tar.
Remote Git HEAD belongs to the surrounding older checkout; the staged source
manifest and actual assembly/native hashes identify this candidate. The final
matched-provider native build has its own metadata and never overwrites the
original engine-oracle libraries.

Qualification includes provider, full engine, affected parity, samples and
PumaDB.Async in Release and Debug. The explicit parity filter covers statement
ownership, overlapping readers, open/readonly files, real storage, status/metadata
and public VFS fault contracts. It is **96 checks**, not a repeat of the entire M19
Tcl/public-corpus qualification. The initial accidentally unfiltered macOS run was
interrupted and is not counted as passing.

`tools/qualify-m20-host.py` runs work serially per host, samples disk space every
five seconds, requires 22% free before a stage and stops at 21% to preserve the
20% reserve. Existing histories are retained. The original Windows pool failures,
the interrupted exploratory/provisional runs and missing-inventory setup failures
remain separate from final receipts.

The local package pair is produced by `tools/package-m20.py`; no package is
published. `PumaDB.Data.Sqlite` depends only on exactly matching PumaDB. The
provider includes XML documentation, README and MIT attribution; the engine
includes the SQLite public-domain notice and macOS/Linux VFS shims. Windows uses
existing OS imports. The M20 qualification preceded adoption of the
[PumaDB MIT License](../../LICENSE).

`tools/verify-m20-package.py` restores an isolated consumer from the local feed
with a fresh package cache, verifies the actual DLL hashes and two-package graph,
and runs JIT, trimming, single-file and NativeAOT variants. Linker/AOT warnings are
errors. The consumer exercises callbacks, collation, conversions, BLOBs, savepoints,
readers, backup and generic factory access, not merely SELECT 1. No native SQLite
execution library is present in deployment output. Qualification is limited to
.NET 10 and the three actual host RIDs; other RIDs/frameworks are not claimed.

## Final results and receipts

Every listed suite passes in **both Release and Debug** with zero failures.
The values in each cell are **passed / platform-or-profile skipped / explicit experiments**.

| Suite | macOS arm64 | Windows x64 | Ubuntu 24 x64 |
| --- | ---: | ---: | ---: |
| PumaDB.Data.Sqlite.Tests | 1,893 / 24 / 0 | 1,892 / 25 / 0 | 1,893 / 24 / 0 |
| PumaDB.Tests | 5,208 / 12 / 3 | 5,173 / 47 / 3 | 5,211 / 9 / 3 |
| PumaDB.SqliteParityTests | 96 / 0 / 0 | 96 / 0 / 0 | 96 / 0 / 0 |
| PumaDB.SamplesTests | 103 / 0 / 0 | 103 / 0 / 0 | 103 / 0 / 0 |
| PumaDB.AsyncTests | 72 / 0 / 0 | 72 / 0 / 0 | 72 / 0 / 0 |

The engine TRX contains 5,223 entries. NUnit’s console total of 5,220 omits three
explicit experiments: `MeasureStaticAndDynamicPrograms`,
`MeasureAppendUndoAndExistingFlushBoundary`, and
`MeasureResidentAndSpilledMissesIncludingBuildCost`. They are not missing unit
tests or newly excluded failures. All names/reasons, distinct configuration
receipt hashes and source-case joins are retained in the
final qualification ledger (`artifacts/m20-completion/qualification-final.json`).
The provider has 1,917 unique cases on each host; all 1,584 source cases reconcile
on each host, with 333 supplemental cases (one Unix-permission skip on Windows).
The sample suite runs 26 programs, including ProviderUsage in NORMAL and FULL.

| Host | Export / source audit | Minimum monitored free disk | Clean package modes |
| --- | --- | ---: | --- |
| macos | local source freeze (`artifacts/m20-completion/source-v2/source-manifest.json`) | 25.00% | JIT, trimmed, single-file, NativeAOT |
| windows | verified export (`artifacts/m20-completion/windows-evidence-v3/evidence-manifest.json`) | 25.57% | JIT, trimmed, single-file, NativeAOT |
| linux | verified export (`artifacts/m20-completion/linux-evidence-v3/evidence-manifest.json`) | 41.05% | JIT, trimmed, single-file, NativeAOT |

The remote exports preserve every raw report/receipt hash and independently
verify 6,122 staged source files. The only post-freeze source correction is the
reference callback generator’s explicit LF normalization: Windows T4 WriteLine
otherwise emits CRLF. Its standalone executable audit passes on all three hosts;
committed generated provider files and runtime binaries are unchanged. New reporting
tools and final documentation are evidence additions, not new candidate engine code.

The package receipt (`artifacts/m20-completion/package-final-v2/package.json`)
hashes 333 current production source/project/native inputs and every payload.
All three hosts consume the **same** package pair:

| Package, version 0.1.0-preview.m20 | SHA-256 |
| --- | --- |
| PumaDB | `6f30987d39d464b8c776765e68f3a64191425f18a66f6ce45b04d93e4670fee0` |
| PumaDB.Data.Sqlite | `9bcafcef6c999c358020031c9b9082a3e78e580cbb6525a7632ed2078e00e507` |

The provider’s sole package dependency is `PumaDB [0.1.0-preview.m20]` exactly.
The clean consumer restores no alternative engine, Microsoft provider,
SQLitePCLRaw or PumaDB.Async dependency. Deployment executes all six callback
shapes, collation, conversions, savepoints, 65,536-byte BLOB/reopen, readers and
backup and managed integrity checks. Native reopen/integrity is exercised by
the differential storage suite. Dapper/EF tests run in the normal differential
suite; their trimming/AOT support is not claimed by the package consumer.

Performance is qualified separately: 42 synchronous provider scenarios, five
async-shaped checks, and all 448 original engine identities (447 available on
Windows). The [performance overview](../performance/performance-m20-provider-completion.md)
retains both observations, all threshold losses, matched controls and remaining
targets. M18’s numerical performance gate remains open. No security exclusions
or elevated Windows symlink runs were needed for this affected M20 scope.

## All source exclusions

The following 24 expanded cases remain explicitly excluded. Separate negative
boundary tests and private-cache WAL controls do not relabel them as passing.

| Original expanded identity | Reason |
| --- | --- |
| `upstream/SqliteCommandTest.ExecuteNonQuery_throws_when_busy_with_returning#0000:()` | Pinned upstream exclusion: Fact(Skip = "#35585") |
| `upstream/SqliteCommandTest.ExecuteReader_retries_when_busy#0000:()` | Pinned upstream exclusion: Fact(Skip = "#35585") |
| `upstream/SqliteCommandTest.ExecuteReader_retries_when_locked#0000:(true)` | Pinned upstream exclusion: Theory(Skip = "#35585") |
| `upstream/SqliteCommandTest.ExecuteReader_retries_when_locked#0001:(false)` | Pinned upstream exclusion: Theory(Skip = "#35585") |
| `upstream/SqliteCommandTest.ExecuteReader_throws_when_busy_with_returning#0000:()` | Pinned upstream exclusion: Fact(Skip = "#35585") |
| `upstream/SqliteCommandTest.ExecuteReader_throws_when_busy_with_returning_while_draining#0000:()` | Pinned upstream exclusion: Fact(Skip = "#35585") |
| `upstream/SqliteCommandTest.ExecuteScalar_throws_when_busy_with_returning#0000:()` | Pinned upstream exclusion: Fact(Skip = "#35585") |
| `upstream/SqliteConnectionFactoryTest.Collations_dont_bleed_across_connections#0000:()` | Pinned upstream exclusion: Fact(Skip = "ericsink/SQLitePCL.raw#421") |
| `upstream/SqliteConnectionFactoryTest.EnableExtensions_doesnt_bleed_across_connections#0000:()` | Native extension state is outside the managed engine profile. |
| `upstream/SqliteConnectionFactoryTest.ReadUncommitted_doesnt_bleed_across_connections#0000:()` | Read-uncommitted/shared-cache profile is excluded; private-cache WAL isolation and pool cleanup execute separately. |
| `upstream/SqliteConnectionTest.EnableExtensions_works#0000:()` | Native extension/VFS contract is unavailable; exact supported rejection and reference behavior have separate boundary tests. |
| `upstream/SqliteConnectionTest.EnableExtensions_works_when_closed#0000:()` | Native extension/VFS contract is unavailable; exact supported rejection and reference behavior have separate boundary tests. |
| `upstream/SqliteConnectionTest.LoadExtension_works#0000:()` | Native extension/VFS contract is unavailable; exact supported rejection and reference behavior have separate boundary tests. |
| `upstream/SqliteConnectionTest.LoadExtension_works_when_closed#0000:()` | Native extension/VFS contract is unavailable; exact supported rejection and reference behavior have separate boundary tests. |
| `upstream/SqliteConnectionTest.Open_decrypts_lazily_when_no_password#0000:()` | Only optional SQLCipher/SQLite3MC profiles declare this method; it is absent from the pinned shipped e_sqlite3 profile and encryption is excluded. |
| `upstream/SqliteConnectionTest.Open_throws_when_vfs_invalid#0000:()` | Native extension/VFS contract is unavailable; exact supported rejection and reference behavior have separate boundary tests. |
| `upstream/SqliteConnectionTest.Open_works_when_memory_shared#0000:()` | Shared named memory/cache is outside the engine profile; rejection has separate differential probes. |
| `upstream/SqliteConnectionTest.Open_works_when_vfs#0000:()` | Native extension/VFS contract is unavailable; exact supported rejection and reference behavior have separate boundary tests. |
| `upstream/SqliteDataReaderTest.GetSchemaTable_works_when_virtual_table#0000:()` | Pinned fixture uses excluded FTS3; separate FTS4 and FTS5 metadata cases pass. |
| `upstream/SqliteTransactionTest.Ctor_sets_read_uncommitted#0000:()` | Shared-cache/read-uncommitted engine profile is excluded; private-cache WAL contention has separate coverage. |
| `upstream/SqliteTransactionTest.Ctor_unsets_read_uncommitted_when_serializable#0000:()` | Shared-cache/read-uncommitted engine profile is excluded; private-cache WAL contention has separate coverage. |
| `upstream/SqliteTransactionTest.Deferred_allows_parallel_reads#0000:()` | Shared-cache/read-uncommitted engine profile is excluded; private-cache WAL contention has separate coverage. |
| `upstream/SqliteTransactionTest.ReadUncommitted_allows_dirty_reads#0000:()` | Shared-cache/read-uncommitted engine profile is excluded; private-cache WAL contention has separate coverage. |
| `upstream/SqliteTransactionTest.Serialized_disallows_dirty_reads#0000:()` | Shared-cache/read-uncommitted engine profile is excluded; private-cache WAL contention has separate coverage. |

Windows additionally excludes the supplemental Unix-permission fixture; its
native Windows file-sharing and readonly controls execute separately.

## Reproduction

```sh
python3 tools/provider_reference.py verify
python3 tools/qualify-m20-host.py --phase build --output artifacts/m20-my-build
python3 tools/qualify-m20-host.py --phase tests --output artifacts/m20-my-tests
python3 tools/provider_completion_coverage.py RELEASE.trx DEBUG.trx --output coverage.json
python3 tools/qualify-m20-host.py --phase performance --output artifacts/m20-my-performance --prefix my-unique-prefix
python3 tools/build-provider-native.py
python3 tools/provider_performance.py run my-matched-prefix --features --matched-native MATCHED_LIBRARY
python3 tools/package-m20.py --output artifacts/m20-my-package --linux-shim LINUX_SHIM --macos-shim MACOS_SHIM
python3 tools/verify-m20-package.py --feed artifacts/m20-my-package/feed --output artifacts/m20-my-consumer
```

Source snapshots also need the qualified `artifacts/native` oracle profiles and
generated `artifacts/inventories/api.json` (from `tools/generate-inventories.py`).
Use `python` on Windows. Outputs must be fresh paths/prefixes; raw observations
and original frozen inputs are never overwritten by follow-ups.
