# PumaDB development roadmap

## M22 — Prepare the v1 release (complete)

PumaDB 1.0.0 at `097c407b8bfe` passed Debug and Release qualification for
local files on macOS arm64, Windows x64 and Ubuntu 24.04 glibc x64. All three
hosts installed the same engine, ADO.NET provider and async packages. The
four blockers below are closed. [Results and release evidence](testing/m22-v1-qualification.md)

M21's performance goal remains open. The final macOS results were 166 of 448 cases
below 1.2× SQLite time and 271 below 1.6×, against targets of 241 and 361.
[M21 roadmap](archive/todo-m21-2026-12-08.md) · [Final measurements](performance/performance-m21-final.md)

### M22.1 — Propagate parameter binding errors from Database.Query

With a 64-byte length limit, binding 65 bytes of text returned `TooBig` through
`Statement.BindValue`. Passing the same value to an `INSERT … RETURNING` through
`Database.Query` committed `NULL` in that column. [Query implementation](../src/PumaDB/Api/Database.cs) · [Binding implementation](../src/PumaDB/Api/Statement.cs)

- [x] Check each binding result in `Database.Query`. On the first failure, throw
  an `EngineException` with the original result code before calling `Step`.
- [x] Add regression tests for oversized text and BLOB parameters in both
  `SELECT` and `INSERT … RETURNING`. Include a failure after an earlier parameter
  binds successfully. Assert `TooBig` and verify after reopening that the failed
  insert wrote zero rows.
- [x] Exercise a valid value and an explicit SQL `NULL` on the same connection
  after the error. Verify the returned and stored values. [Existing limit tests](../tests/PumaDB.Tests/M19LimitBoundaryTests.cs)

### M22.2 — Match composite foreign keys to the parent key SQLite uses

With foreign keys enabled, a parent row `(1,2)` and `UNIQUE(a,b)`, PumaDB accepted
a child `(1,1)` referencing `parent(a,a)`. Its `foreign_key_check` reported no
violation. SQLite 3.54.0 reports a foreign key mismatch for that schema.
[Parent-key validation](../src/PumaDB/Api/Database.Transactions.cs) · [SQLite reference](../vendor/sqlite/source/src/fkey.c)

- [x] Match the candidate parent index terms and their declared collations using
  SQLite's lookup rules. Apply the same validation to writes and
  `PRAGMA foreign_key_check`, including `WITHOUT ROWID` parent primary keys.
- [x] Compare PumaDB and pinned SQLite on the duplicate-column example. Assert
  the native error code and mismatch diagnostic from both the insert and the
  pragma. Reopen the WAL database and verify the child table is empty.
- [x] Cover valid `REFERENCES parent(a,b)` and reordered `REFERENCES parent(b,a)`
  with distinct values. Check that both engines accept the matching child row
  and reject one with no matching parent. [Existing foreign-key tests](../tests/PumaDB.Tests/AffectedForeignKeyTests.cs)

### M22.3 — Produce one complete set of v1 NuGet packages

Ordinary packing gave the M20 provider a minimum M14 engine dependency. M20
staging pinned the same provider version to the M20 engine and reported success
with the Linux library missing. [Engine project](../src/PumaDB/PumaDB.csproj) · [M20 package builder](../tools/package-m20.py)

- [x] Use one release version and one set of package definitions for `PumaDB`,
  `PumaDB.Data.Sqlite` and `PumaDB.Async`. Make ordinary packing and release
  staging agree on payloads and engine dependency versions for each package ID.
- [x] Require both `runtimes/osx-arm64/native/libpumadb_vfs.dylib` and
  `runtimes/linux-x64/native/libpumadb_vfs.so` in the engine package. Windows
  uses system imports. Test omission of each Unix library independently and
  require the pack to fail before it reports a complete release.
- [x] Inspect all three finished packages for the expected assemblies, dependency
  metadata, project license and applicable third-party notices. Record their
  SHA-256 hashes. Restore a consumer from an isolated feed and empty package
  cache, using only package references, then write and reopen a database through
  the three public APIs. [Existing package checks](../tools/verify-m20-package.py)

### M22.4 — Make release qualification reproducible from a clean checkout

The original `all` command ran one test project. Four historical audits also
needed input files beyond the native fixtures and pinned SQLite archive.
[Release verification](testing/v1-release.md) · [Qualification results](testing/m22-v1-qualification.md)

- [x] Provide one documented release verification command. Bootstrap the pinned
  SQLite reference, native Tcl and crash fixtures, and the public-corpus inputs.
  Retrieve or regenerate required evidence from pinned sources and verify its
  hashes. Report a missing or mismatched input by name before running the suites.
- [x] Restore the `collate8.test` and `corruptG.test` native event captures and
  the `fts5corrupt3.test` inputs. Reconcile the `fts5aa.test` validation record
  with its source and rerun all four audits with their integrity checks enabled.
  [Source audits](../tests/PumaDB.SqliteParityTests/Infrastructure/M19SourceTests.cs) · [Corruption audit](../tests/PumaDB.SqliteParityTests/Infrastructure/M19CorruptionEvidence.cs)
- [x] Run the core, provider, async, sample and SQLite parity projects in Debug
  and Release, including the selected public corpus, fault, writer-process crash
  and native interoperability checks. Align `verify-local.sh all` and its README
  description with actual coverage. Fail the release check on any required
  failure and report every skip with its reason. [Five-project runner](../tools/verify_release.py)
- [x] Automate qualification from the same fetchable commit on all three target hosts.
  Install the exact M22.3 packages on each. Exercise a JIT consumer of all three
  APIs and the trimmed, single-file and NativeAOT engine/provider consumers.
  Record the commit, SDK and SQLite versions, package hashes, per-host test
  totals and deployment results. Close M22 when all required checks pass for
  those package hashes. [Matrix runner](../tools/release_hosts.py) · [Qualification results](testing/m22-v1-qualification.md)
