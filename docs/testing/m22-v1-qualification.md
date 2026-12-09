# PumaDB 1.0.0 release qualification

PumaDB 1.0.0 passed release qualification on macOS arm64, Windows x64 and
Ubuntu 24.04 x64 on December 8–9, 2026. All 13 M22 tasks are complete.
The qualified source is `097c407b8bfe1fda77b8182a692ee54061df8e0b`.
The release controller at `bc2de83a6fa8b8b4abee18ad547ee3e87f628b4a` ran
the documented matrix command against that clean checkout and sealed feed.
All three hosts used .NET SDK 10.0.401 and SQLite 3.54.0, source ID
`2026-10-09 15:46:58 be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3`.
[Qualification procedure](v1-release.md) · [Completed checklist](../todo.md) · [Download verification records](m22-v1-receipts.zip)

The supported scope is .NET 10 with local database files on these three
platforms. The M21 performance goal remains open. Its final macOS measurements
placed 166 of 448 cases below 1.2× SQLite time and 271 below 1.6×, against
targets of 241 and 361. [Feature coverage](../reference/feature-matrix.md) ·
[Performance results](../performance/performance-m21-final.md)

## Test results

| Host | Configuration | Passed | Skipped | Failed |
| --- | --- | ---: | ---: | ---: |
| macOS arm64 | Debug | 60,084 | 225 | 0 |
| macOS arm64 | Release | 60,084 | 225 | 0 |
| Windows x64 | Debug | 58,862 | 1,447 | 0 |
| Windows x64 | Release | 58,862 | 1,447 | 0 |
| Ubuntu 24.04 x64 | Debug | 60,087 | 222 | 0 |
| Ubuntu 24.04 x64 | Release | 60,087 | 222 | 0 |
| **All six runs** | | **358,066** | **3,788** | **0** |

Counts are executions across the five projects and nine public-corpus groups.
Each platform runs the same selections in both configurations. The host receipts
identify each skipped test and give its reason, including platform-specific file
operations, unsupported native-provider contracts and SQLite interpreter counters.
Every required historical audit, WAL recovery case and writer-process crash
campaign passed in Debug and Release on all three hosts. Across the six runs,
the underlying receipts account for all 24,552 writer terminations and 72
encoded recoveries. Each termination left at least eight uncommitted WAL
frames. Each encoded recovery checked 1,024 rows with the native reader.
An independent read of all 84 raw TRX files reproduced the table and checked
every required case name. All 123 successful setup, deployment, build and test
steps had matching disk-guard receipts. The lowest recorded free space was
48.44% on macOS, 81.98% on Windows and 30.07% on Ubuntu.

## Candidate packages

| Package | Version | Package SHA-256 |
| --- | --- | --- |
| `PumaDB` | 1.0.0 | `01cc983eb4ebfc55d011dcdd5803e29ea363d38fb0565bdf6603e5117a4f0485` |
| `PumaDB.Data.Sqlite` | 1.0.0 | `f84529d924ab64d8eb38f1739008fa9dd08cf6bc48f03a96df689f08fbaee22c` |
| `PumaDB.Async` | 1.0.0 | `1abff6006ab5846682eb8c9e98e317a3da774c76bf7618c6cb88992e6de2809f` |

Ordinary packing rejected the engine package when either Unix library was
omitted. The feed manifest records both shim hashes, the managed assembly
hashes, dependency versions and the clean source commit. Its SHA-256 is
`d5bff88196e3a4af1d1a846c3f379296bf71836bc54d3aee4606f6ca27fa2f9a`.
The Git bundle SHA-256 is `eac18db81e508a8f146eb4be6efea414d1c1a345e9a29b90827c2022ed4ea934`.

## Package consumers

All three hosts restored the exact engine, provider and async packages into an
empty cache and wrote and reopened a database through their public APIs. Each
host then built or published and ran the engine/provider test program in four
modes. All eight build, publish and execution commands in each deployment
receipt exited successfully.

| Host | JIT | Trimmed | Single-file | NativeAOT | Deployment receipt SHA-256 |
| --- | --- | --- | --- | --- | --- |
| macOS arm64 | Passed | Passed | Passed | Passed | `af9804a5cb31fcff61ee86a17489006a67a48c14b99ab9711d2ab2ec36bb4ebb` |
| Windows x64 | Passed | Passed | Passed | Passed | `38f3619b741797b9460767c327b73d4815104c4eb9eea206afa7ee66903c3433` |
| Ubuntu 24.04 x64 | Passed | Passed | Passed | Passed | `48b4012fbdc406352a6a4c7b584c80b6eecbdb0287975c68cdfe6fc9202cafb4` |

The three independent Release builds and the packaged assemblies also matched
on all 11,969 managed method definitions and their 11,801 method bodies. The
comparison covered signatures, method flags, IL bytes and exception regions.
The record is `artifacts/m22/managed-code-comparison/compiled-methods-protected.json`.
The first Windows consumer ran under `pm22`, which the administrator had added
to Defender's exclusions. The three identical packaged assemblies were then
extracted separately under `PumaDB-Release-Verification`, outside that reported
exclusion. Defender's on-demand scan there reported no threats. All three
hashes matched the candidate manifest before and after the scan. The test
account lacked permission to enumerate effective exclusions. The scan receipt
is `windows-outside-exclusion-scan.json`. The Windows deployment row above
comes from the fresh checkout outside `pm22`. Windows restarted during the
Release public-storage group. The runner reverified the 601 inputs and
completed groups, then reran storage. It recorded 29,310 passes and 1,186
skips from the upstream Windows guards.

## Inputs and regression tests

- With a 64-byte length limit, `Database.Query` rejects a 65-byte text or
  BLOB parameter with an `EngineException` carrying the original `TooBig`
  code before executing the statement. An `INSERT … RETURNING`
  writes zero rows even when an earlier parameter bound successfully. After
  the error the same connection accepts a valid value and an explicit SQL
  `NULL`. [Binding regressions](../../tests/PumaDB.Tests/M19LimitBoundaryTests.cs)
- With a parent indexed on `UNIQUE(a,b)`, SQLite and PumaDB both reject
  `REFERENCES parent(a,a)` on insert and on `PRAGMA foreign_key_check`.
  Valid ordered and reordered parent keys resolve with the parent index
  collations. Coverage includes rowid and `WITHOUT ROWID` parents, implicit
  primary keys and reopening the database. [Foreign-key regressions](../../tests/PumaDB.Tests/AffectedForeignKeyTests.cs) ·
  [Native parity](../../tests/PumaDB.SqliteParityTests/Cases/M19StatementTests.cs)

All three hosts verified 601 historical files totalling 27,521,995,213 bytes
and built the native SQLite, Tcl and crash fixtures. The four previously
failing audits used the restored `collate8.test`, `corruptG.test` and
`fts5corrupt3.test` evidence and the reconciled `fts5aa.test` validation
record. All integrity checks ran. The corrected foreign-key and binding code
passed 33 focused core tests, 190 statement tests and 12 original SQLite `without_rowid3-10.1`
cases. All 17 Python release-runner, platform-selection and disk-guard tests
passed. A fresh NuGet cache restored and verified the locked provider reference.
[Historical input manifest](../../tests/PumaDB.SqliteParityTests/Qualification/audit-inputs.json)

## Superseded candidate

Two macOS parity cases exposed the same null-reference error in `bd685bc` when
a foreign key referenced a view. The corrected candidate produces SQLite's
schema-mismatch diagnostic on both insert and `foreign_key_check`. It also
uses the position of each implicit primary-key term, including repeated terms.
Windows blocked both the reference assembly generated by `bd685bc` and the
engine DLL restored from its sealed feed. The on-demand scan of that feed's
archives reported no threats. Its build receipt and package-consumer log are
retained under `artifacts/m22/matrix/bd685bcdddf1-f36580ec/`.

The Windows administrator reported the label “Trojan” and a generic
description about executing programs from an attacker. No detection family or
threat ID was available. Inspection of the shipped .NET metadata found the
same native imports and assembly references in both candidates. The 16 Windows
imports implement file I/O, locks, memory mapping and system information. The engine and adapters
have zero direct references to process-launch, networking or dynamic assembly
loading APIs in this inspection. The metadata report is retained at
`artifacts/m22/assembly-inspection/managed-metadata.json`. The cause of the
retired candidate's detection remains unconfirmed.

## Artifact locations

The portable archive contains the package manifest, three host reports with every
skip reason and raw TRX hash, the merged matrix, the independent verification
and writer-crash records, the managed method comparison and the Windows scan
summary. Merging the three archived host reports reproduces the matrix byte for
byte. Its SHA-256 is `8ad19dcd92c52596d4da1ffe6ef788ce962e4228353007cc44e43584d7145b39`.
The archive's SHA-256 is `8b9d70b3f69e82a0845ccea4f69f8ce7d42bc398a64b889f39ac1c5a9a10d699`.
[Verification records](m22-v1-receipts.zip)

The current feed is in `artifacts/m22/feed-097c407/`. The run directory is
`artifacts/m22/matrix/097c407b8bfe-d5bff881/` on the controller,
`~/pm22/097c407b8bfe-d5bff881/` on Ubuntu and
`~/PumaDB-Release-Verification/097c407b8bfe-d5bff881/` for the Windows rerun.

To preserve the Windows disk reserve, 25 completed historical RTREE event
logs totalling 14,555,677,287 bytes were archived on the controller, verified
against each original SHA-256, then removed from Windows. The archive is
`artifacts/m22/windows-historical-rtree/historical-rtree-events.tar.gz`, SHA-256
`1c51f9d6502e34f0dcbcf4119b93222a02988736cda85c0377e8eeeee39ae8c4`.
Its manifest gives the original paths relative to the historical `artifacts/m19-rtree/`.
