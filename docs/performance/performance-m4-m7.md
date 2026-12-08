# M4–M7 local verification and performance

M4–M7 are implemented and verified on local macOS arm64. The final Release solution
build has **0 warnings and 0 errors**; the complete suite has **600 passed, 0 failed,
0 skipped** tests. The tested and measured production source is the same. Subsequent
edits only complete documentation. No production operation falls back to native SQLite.

This delivery covers B-tree storage, the generated front end, the first SQL VM/API,
schema/DML semantics and maintenance. [The checklist](../todo.md) and
[execution coverage](../milestones/milestones-m5-m7.md) distinguish these from advanced queries
(M8), the full function/configuration inventory (M9), remaining API families (M10),
and virtual tables/FTS4/FTS5/RTREE (M11). Those milestones remain pending.

## Verification evidence

- Archive sizes, SHA3-256, ZIP CRCs and extracted upstream originals pass the source
  validator. SQLite 3.54.0 remains the unmodified oracle.
- Parser regeneration matches all eight Lemon tables, 412 default productions and
  147 keywords. The prepare-time catalog reproduces 126 native function names;
  this catalog is metadata, not a claim that every function executes yet.
- Storage/native round trips cover eight page sizes and all three text encodings,
  overflow, pointer maps, freelists, cursor restoration and rollback.
- Four seeded SQL histories exercise 768 randomized DML operations, with indexed
  rowid/WITHOUT ROWID tables, small pages/caches and nested savepoints.
- SQL commit/checkpoint fault tests complete 270 histories: 124 NORMAL and 146 FULL.
- Backup/checkpoint tests complete 390 histories: 192 NORMAL and 198 FULL.
  VACUUM/checkpoint tests complete another 290: 134 NORMAL and 156 FULL.
  These **950 new modeled fault histories** check recovered logical contents and
  managed/native integrity, in addition to the existing pager/VFS/process suites.
- Native differential tests cover constraints, triggers, ALTER, UPSERT/RETURNING,
  attached/TEMP schemas, callback failures, child-handle ownership, concurrent
  writers, BLOB expiration, backup restart and auto-vacuum format conversion.
- Both benchmark runners validate results outside timing, including native integrity
  checks. All checks pass. `git diff --check` is clean.

Tests establish the recorded local behavior. They do not substitute for SQLite's
entire upstream regression corpus, physical power-loss testing or other platforms.
Component evidence and source mappings: [storage](../milestones/milestones-m4-storage.md),
[front end](../design/sql-front-end.md), [SQL/API](../milestones/milestones-m5-m7.md),
[schema and maintenance](../milestones/milestones-m7-schema.md).

## Machine, source and method

Measurements were captured on 2026-10-13 local time (2026-10-14 UTC), on an
Apple M4 Max, macOS 26.6.2 arm64, .NET 10.0.12, with SDK 10.0.401 and Release builds.
The single-thread workloads use workstation GC and `DOTNET_TieredCompilation=0`.
Native helpers use Apple clang 21.0.0, `-O3 -DNDEBUG`, and the retained
FTS4/FTS5/RTREE compilation profile. The helper compiles the pinned original
amalgamation and batches calls in C, avoiding a per-operation P/Invoke reference cost.

Identity recorded in both reports:

```text
SQLite source ID:
2026-10-09 15:46:58 be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3
Managed source SHA-256:
53d6ce26fc28a57d021204b035817611ffecb91b407994154131e24fa9c2bd29
Managed PumaDB.dll SHA-256:
986f789c60599e07268db3f2f57bfe0070174ccaac7ea72f30e289bc5dbc4986
```

The managed source digest hashes each sorted relative path and contents of production
`.cs` files, excluding `bin` and `obj`. Raw reports also retain their fixture and
method descriptions; the SQL report embeds native compiler and helper identity.

Each runner warms both engines, then records seven pairs with alternating engine
order. SQL uses four warmups; B-tree uses three. Builds, tests and other timing jobs
are idle during measurement. Tables use **managed median / native median**:
`1.00×` is parity; `2.00×` is twice as slow. These are ratios of complete batch times,
not a median of individual operation latencies. Allocations include managed bytes
on the running thread, exclude native allocations, and are not peak memory.

Both use 4096-byte pages, a 128-page cache and disabled automatic checkpoints.
Preparation is outside lookup/write timing; insertion timing includes commit.
Setup, result verification, subsequent checkpoint and close are excluded. Native
uses its default macOS device characteristics; the managed pager retains conservative
FULL padding and synchronization. No durability rules were weakened for measurement.

## SQL measurements

The raw SQL report (`benchmarks/results/m6-sql.json`) uses identical copied native
fixtures with `t(id INTEGER PRIMARY KEY,value INTEGER NOT NULL)`, `value=id*3`, and
mmap disabled. Prepared lookup makes 10,000 parameterized seeks over 1,000 rows in
an explicit read transaction. Write workloads start empty. The table shows milliseconds
per complete batch and average allocated bytes per operation.

| Workload | Operations | Native ms | Managed ms | Slowdown | Managed B/op |
| --- | ---: | ---: | ---: | ---: | ---: |
| Prepare/finalize | 2,500 | 1.0202 | 8.4740 | 8.31× | 7,935 |
| Prepared primary-key lookup | 10,000 | 1.6215 | 14.3310 | 8.84× | 3,559 |
| Batched inserts, NORMAL | 1,000 | 0.1956 | 14.8177 | 75.76× | 29,605 |
| Batched inserts, FULL | 1,000 | 0.2242 | 14.7160 | 65.64× | 29,605 |
| Individual insert commits, NORMAL | 100 | 0.5825 | 1.8949 | 3.25× | 14,338 |
| Individual insert commits, FULL | 100 | 3.0635 | 4.9104 | 1.60× | 14,394 |

| Workload | Native batch min–max ms | Managed batch min–max ms |
| --- | ---: | ---: |
| Prepare/finalize | 0.9831–1.1664 | 8.2834–10.2319 |
| Prepared primary-key lookup | 1.5790–1.7337 | 14.2001–14.3965 |
| Batched inserts, NORMAL | 0.1862–0.2114 | 14.6368–15.0003 |
| Batched inserts, FULL | 0.2131–0.2520 | 14.6634–14.7827 |
| Individual insert commits, NORMAL | 0.5644–0.7454 | 1.8120–2.7734 |
| Individual insert commits, FULL | 2.9934–3.1766 | 4.7886–5.2967 |

Raw pairs retain allocation and generation-specific GC counts. Batched inserts
allocate approximately 29.6 MB per 1,000 rows and cause three or four generation-0
collections per batch. The standalone tokenizer diagnostic has no native slowdown
ratio because SQLite exposes no equivalent standalone public tokenizer operation.

## B-tree measurements

The raw B-tree report (`benchmarks/results/m4-btree.json`) compares managed storage
methods with original internal SQLite B-tree calls over 3,000 records. Each record
has a 67-byte payload. Both read paths copy and checksum every payload byte; managed
APIs return owned arrays, whereas native reuses a caller buffer and positioned cursor.
These ownership costs are included in the comparison.

| Workload | Operations | Native ms | Managed ms | Slowdown | Managed B/op |
| --- | ---: | ---: | ---: | ---: | ---: |
| Inserts, one NORMAL transaction | 3,000 | 0.3733 | 7.4493 | 19.96× | 15,502 |
| Inserts, one FULL transaction | 3,000 | 0.3834 | 7.3775 | 19.24× | 15,502 |
| Random rowid seeks and copies | 30,000 | 2.3495 | 8.1112 | 3.45× | 168 |
| Cursor scan and copies | 30,000 | 0.3058 | 3.0469 | 9.96× | 218 |

| Workload | Native batch min–max ms | Managed batch min–max ms |
| --- | ---: | ---: |
| Inserts, one NORMAL transaction | 0.3316–0.3961 | 7.1292–8.0631 |
| Inserts, one FULL transaction | 0.3703–0.4119 | 7.2697–7.4785 |
| Random rowid seeks and copies | 2.2829–2.4056 | 7.9688–8.2874 |
| Cursor scan and copies | 0.2887–0.3190 | 2.9474–3.0875 |

Untimed managed VFS counts record 230,752 WAL bytes/one WAL sync for the NORMAL
insert batch, and 234,872 bytes/two WAL syncs for FULL. Both also perform two database
reads totaling 8,192 bytes and one directory sync. Warmed seeks/scans perform no
VFS operations. The insertion time variation does not establish that FULL is faster.

## Interpretation and remaining optimization work

The first SQL path has substantial CPU and allocation overhead. Batched SQL inserts
take about 14.8 ms in either durability mode, with 29.6 KB allocated per row. Storage
alone allocates about 15.5 KB per inserted record in its separate fixture. Inspection
identifies page-cell reconstruction/copies, DML dictionaries and arrays, row decoding,
and statement/savepoint bookkeeping as candidates. The fixtures differ, so subtracting
these timings or allocations would not isolate a precise SQL-layer contribution.
No sampled CPU or allocation-stack profile was collected in this run.

Prepared lookup excludes parsing and still costs 8.84× native. Parser optimization
alone cannot address that gap. Reusing bound execution metadata, reducing per-row
objects and buffer copies, and moving the query path toward streaming cursors are
the next useful targets. The warmed storage read checks perform no VFS work, so their
remaining overhead comes from work above file I/O.

Individual FULL commits are 1.60× native because synchronization occupies more of
the batch time; that ratio does not imply CPU parity. Further work should preserve
the current failure/ownership suites and pair any performance change with equivalent
native workloads. Profile before assigning percentages or claiming a cause dominates.

Structural-delete fallbacks currently rebuild trees, page mutation compacts cells,
index comparisons decode records, and full VACUUM materializes records. Local sibling
redistribution, direct page/record comparisons and bounded-memory rebuilds remain
documented opportunities. Native file format and transactional undo are preserved;
native-equivalent mutation throughput and bounded-memory full VACUUM are not claimed.

These are initial local baselines, not release budgets or an overall engine score.
Native batches can be shorter than one millisecond; filesystem/cache/GC scheduling
and local load affect results. They do not measure SQL scan/join/FTS workloads,
checkpoint-inclusive SQL latency, or per-transaction p95. Historical codec/pager
ratios remain separate subsystem measurements. Broader coverage belongs to M8–M13.

## Reproduction

From the repository root, with cached packages or NuGet access:

```sh
bash tools/verify-local.sh build
dotnet test tests/PumaDB.Tests/PumaDB.Tests.csproj -c Release --no-build --no-restore \
  --logger 'trx;LogFileName=m4-m7-macos.trx'
DOTNET_TieredCompilation=0 dotnet benchmarks/PumaDB.BtreeBench/bin/Release/net10.0/PumaDB.BtreeBench.dll
DOTNET_TieredCompilation=0 dotnet benchmarks/PumaDB.SqlBench/bin/Release/net10.0/PumaDB.SqlBench.dll
```

Run timing commands serially and keep builds/tests idle. The runners write the JSON
reports linked above; preserve a copy before comparing a later revision. The local
TRX is under `tests/PumaDB.Tests/TestResults/` and is intentionally ignored by Git.
The build job verifies native provenance, both generators, inventories and Release
compilation. See [benchmark methodology](../../benchmarks/README.md) for other workloads.
