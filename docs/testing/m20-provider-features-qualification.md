# M20.5–M20.9 provider qualification

This slice qualifies parameters, streaming readers and metadata, transactions,
callbacks, incremental BLOB streams and backup on local macOS arm64/.NET 10.
`PumaDB.Data.Sqlite` remains a wrapper over the existing managed engine API.
Microsoft.Data.Sqlite **10.0.14**, with its shipped SQLite **3.53.3** bundle, is
the provider oracle. Engine differential controls use the pinned SQLite **3.54.0**.
Source/package hashes and the original reference remain unchanged.

The earlier [M20.0–M20.4 record](m20-provider-qualification.md) is historical.
M20.10–M20.14 consumer, cancellation/error, packaging, full performance and
three-platform gates remain open. This slice does not certify a complete binary
replacement or the excluded SQL/native-runtime profiles.

## Coverage and execution

Release and Debug each execute **1,676 unique cases: 1,663 passed, 13 skipped**.
The case-by-case ledger (`tests/PumaDB.Data.Sqlite.Tests/Reference/feature-coverage.json`)
joins all **369 methods / 1,324 expanded cases** owned by M20.5–M20.9 to both
test receipts. There are **1,318 passing source cases and six explicit profile
exclusions**, with no unmapped cases. Supplemental tests and earlier-slice tests
are counted separately from this frozen source population.

| Slice | Passing frozen cases | Explicit profile exclusions | Additional checks |
| --- | ---: | ---: | --- |
| M20.5 parameters | 510 | 0 | Collection ownership/duplicates, 1 MiB mutable BLOB binding across results, NUL/surrogates, derived accessors, culture/time-zone workers |
| M20.6 readers/metadata | 501 | 1 | All 66 flag values/combinations, FTS4/5, generated columns, WITHOUT ROWID/views, BOM/invalid UTF-8/chunks, surviving streams, memory plateau |
| M20.7 transactions | 31 | 5 | Quoted savepoints, failed release, private-cache WAL contention, timeout/zero timeout, LOCKED versus BUSY_SNAPSHOT, write/sync/full faults |
| M20.8 callbacks | 211 | 0 | All 86 generated function/aggregate overloads, grouped/empty aggregates, state roots/removal/reopen, subclass dispatch, NUL and failure recovery |
| M20.9 BLOB/backup | 65 | 0 | Eligibility, extended rollback errors, failed reopen, schema backup, partial destination faults and native integrity |

The original M20.0 ownership labels had shifted transaction/callback/BLOB/schema
milestone numbers. They are corrected in the generator and source map without
changing any of the **564 method IDs, 1,584 case IDs or source hashes** in the
whole reference inventory. Source cases retain their original values. Stable
per-method ordinal names prevent NUnit/VSTest from collapsing distinct numeric
types with identical display text; even the duplicate upstream TimeSpan input
has its own execution identity. One earlier builder test had the same reporting
collision and now has distinct integer/enum names.

The Roslyn [porting helper](../../tools/PumaDB.ProviderReference/TestPorter.cs)
provides the mechanical starting point, including active framework/backend
branches and xUnit-to-NUnit translation. The checked-in ports contain reviewed
fixture adaptations; regenerating into a scratch directory does not replace
those adaptations. Original files remain in `vendor/` for comparison.

## Corrections made

- Normalize missing declared types to the provider's BLOB fallback and invalid
  column ordinals to the reference exception ordering. Truncate column names at
  the native string boundary without truncating ordinary bound/column text.
- Restore the exact `Microsoft.Data.Sqlite.Pre10TimeZoneHandling` switch name.
  Fresh-process tests cover both settings, French/Arabic cultures, and UTC/New
  York zones before static conversion initialization.
- Match the reference's NUL termination for callback names, diagnostics and
  text arguments/results.
  Collation arguments keep their explicit full lengths. Remove aggregates when
  their step callback is null even if a generated result selector is present.
- Retain callback registration tokens when removal fails during an active
  statement, allowing later removal/replacement to release the actual owner.
- Use existing result-returning engine BLOB/backup APIs so storage faults become
  provider `SqliteException` results instead of leaking `VfsException`. Map
  returned codes to primary values while retaining the connection's extended
  diagnostic (for example, 10 / 266 for a read failure). Finish a
  backup before throwing so the destination diagnostic and cleanup are complete.
  BLOB disposal ignores the close result, matching SQLitePCL's owned-handle
  disposal, while the engine records diagnostics and releases ownership.
- Correct one engine defect: an incremental writer tripped by rollback must
  retain `SQLITE_ABORT_ROLLBACK` (516) and its byte length until failed reopen or
  close. SQLite's `vdbeblob.c` only finalizes on plain `SQLITE_ABORT` (4).
  [Native differential tests](../../tests/PumaDB.Tests/M20BlobRollbackTests.cs)
  failed before the fix and pass afterward, including read-only and already
  expired controls. Three older schema/staged-write/rollback-recovery fixtures'
  former plain-ABORT expectations are corrected on that evidence; their data,
  ownership and recovery assertions remain intact.

The immutable [380-input freeze](../../tests/PumaDB.Data.Sqlite.Tests/Reference/engine-freeze.json)
is preserved. An explicit [reviewed engine-change overlay](../../tests/PumaDB.Data.Sqlite.Tests/Reference/engine-changes-m20-features.json)
records the old/new hash, reason and regression tests for the one changed engine
file. Verification requires **379 unchanged inputs plus that exact reviewed
change**; it does not silently rebaseline the engine. Successful BLOB I/O and
ordinary statement execution paths gain no new work from this engine fix.

## Reference boundaries and fixture adaptations

`SqliteBlob.Reopen(long)` is a requested **PumaDB addition**, absent from the
pinned Microsoft provider. It calls existing `BlobHandle.TryReopen`, resets
position to zero and updates length on success; failure expires the handle.
Tests compare the operation to `sqlite3_blob_reopen` directly, through a
test-only native handle. The API ledger retains the five previously recorded
native-signature boundaries and adds Reopen explicitly. The length getter keeps
its public signature/virtual dispatch but loses the compiler-generated attribute
when its backing storage becomes mutable; that incidental metadata difference
is also recorded in the [API additions ledger](../../tests/PumaDB.Data.Sqlite.Tests/Reference/managed-api-additions.json).

Neither provider exposes an externally accessible `SqliteDataReader`
constructor. External derived-reader creation is therefore not a supported
control. Tests verify this boundary; benchmarks exercise derived commands through
base `DbCommand`/`DbDataReader` dispatch. Derived parameter dispatch follows the
reference, including its deliberate use of backing values during binding.

Supplied storage tests use public `MemoryVfs`/cache-release operations instead
of replacing pager fields. WAL commit write and sync failures preserve rollback
association. A truncate-on-commit fixture maps to a failed WAL checkpoint after
a successful commit, since WAL commits append; it does not falsely assert the
committed data was rolled back. OS-error classification stays in the engine:
Linux EDQUOT maps to FULL, unlike the alternative project's expectation.

Cached `Prepare()` can avoid storage reads. Prepared and lazy executions both
test short-read failure before returning a reader, followed by recovery. Reader
and metadata faults require explicit close as in the pinned provider; its
`Cancel()` is a no-op. The alternative's implicit cancellation/reader cleanup
and `ActiveCommand` scheduler are not imported. These adaptations are recorded
per source method in the execution ledger.

## Skipped cases

The six feature-slice exclusions retain their original bodies and explicit
reasons; FTS4/5 and private-cache WAL replacements are additional tests, not
claims that an excluded original fixture passed.

- `SqliteDataReaderTest.GetSchemaTable_works_when_virtual_table` — FTS3.
- `SqliteTransactionTest.Ctor_sets_read_uncommitted` — shared cache/read uncommitted.
- `SqliteTransactionTest.Ctor_unsets_read_uncommitted_when_serializable` — same profile.
- `SqliteTransactionTest.Deferred_allows_parallel_reads` — shared-cache fixture.
- `SqliteTransactionTest.ReadUncommitted_allows_dirty_reads` — same profile.
- `SqliteTransactionTest.Serialized_disallows_dirty_reads` — same profile.

The seven existing command exclusions retain upstream issue `#35585`:

- `ExecuteNonQuery_throws_when_busy_with_returning`.
- `ExecuteReader_retries_when_busy`.
- `ExecuteReader_retries_when_locked(True)` and `(False)`.
- `ExecuteReader_throws_when_busy_with_returning`.
- `ExecuteReader_throws_when_busy_with_returning_while_draining`.
- `ExecuteScalar_throws_when_busy_with_returning`.

The added real two-connection WAL checks measure a one-second busy timeout,
zero-timeout retry after release, same-connection LOCKED and deferred
read-to-write `BUSY_SNAPSHOT`, plus subsequent reuse/integrity.

## Performance and resource evidence

The [feature performance record](../performance/performance-m20-provider-features.md)
reports all 39 separate provider scenarios with both denominators, allocations,
two independent observations and separate default-runtime controls. It retains
the original 13 common provider fixtures. The two boundary optimizations remove
an extra truncated-BLOB copy and replace per-character skipping/counting with
bounded decoding; decoder/lifetime tests guard their semantics.

Streaming workers consume 5,000 and 30,000 rows of 1 KiB text. In Debug, retained
managed growth is **4,120,272 bytes at both sizes** for PumaDB, while the reference
changes by eight bytes between observations. This is a fixed page/cache cost,
not retained result rows. Both configurations enforce an 8 MiB retained bound
and less than 2 MiB growth when the returned payload increases by 25 MiB.
The earlier pool/OS-handle plateau checks also remain in both complete runs.

An added full-range incremental-write check verifies the performance diagnosis:
64 KiB stays in the private undo-memory budget; 1 MiB plus page/record overhead
spills. After touching the full value, a 128-byte edit transfers **0 bytes / 2,048
bytes** through the test VFS respectively, followed by byte-for-byte validation
and rollback. It does not rewrite the complete value.

Final receipt paths, hashes and original-engine regression controls are linked
from the performance record and the case ledger. Local disk remains above the
20% free-space floor. Windows/Linux confirmation and the fresh full 448 sweep
remain scheduled for M20.14/M20.13, respectively.

The broader engine run covers **355 maintenance, BLOB, backup, rollback and
storage-error tests**, all passing in both Release (`artifacts/m20-tests/m20-engine-maintenance-release-v2.trx`)
and Debug (`artifacts/m20-tests/m20-engine-maintenance-debug-v2.trx`).
The final provider receipts are Release (`artifacts/m20-tests/m20-features-release-v3.trx`)
and Debug (`artifacts/m20-tests/m20-features-debug-v3.trx`).

## Reproduction

```sh
dotnet build tests/PumaDB.Data.Sqlite.Tests -c Release --no-restore -p:UseSharedCompilation=false -m:1 -nr:false
dotnet test tests/PumaDB.Data.Sqlite.Tests -c Release --no-build --no-restore --logger 'trx;LogFileName=m20-features-release-v3.trx' --results-directory artifacts/m20-tests
dotnet build tests/PumaDB.Data.Sqlite.Tests -c Debug --no-restore -p:UseSharedCompilation=false -m:1 -nr:false
dotnet test tests/PumaDB.Data.Sqlite.Tests -c Debug --no-build --no-restore --logger 'trx;LogFileName=m20-features-debug-v3.trx' --results-directory artifacts/m20-tests
python3 tools/provider_feature_coverage.py artifacts/m20-tests/m20-features-release-v3.trx artifacts/m20-tests/m20-features-debug-v3.trx
python3 tools/provider_reference.py verify
```

Use fresh receipt names for subsequent runs so prior evidence remains intact.
Run benchmarks after builds and tests finish; never overlap timed processes.
