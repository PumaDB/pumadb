# M13 performance and release audit

M13 is complete for the **local preview on macOS arm64, Windows x64 and Ubuntu
24.04 x64**. Work substantially completed by M15–M17 and M12 is credited below,
as requested. This closes the measurement, optimization-review and release-audit
milestone; it does not claim every future optimization was implemented or waive
the remaining numerical, architecture and hardware gates.

The production engine is unchanged from M12. All 251 production source hashes
match the qualification records on all three hosts. The package uses the exact
macOS M12 Release assembly, SHA256
`9d27bd0453ad152bdd975bc2990b5fd4bd6ea2b73bd98f57f88c0400f14689f4`, with the
already-qualified macOS/Linux OS shims. Its portable managed assembly is also
tested and timed on Windows/Linux. No replacement native SQLite backend is used.

## Checklist disposition

| M13 task | Completion evidence and retained limits |
| --- | --- |
| Small paired recurring workloads | New `tools/run-m13-performance.py`: 28 cases covering prepare/point lookup, scan/aggregate, sort/join, seven indexed-write controls, batched and single NORMAL/FULL commits, FTS4/FTS5 and RTREE. Full 448 identities remain separate. |
| Raw measurements and slowdown by platform/mode | Two independent runs on all three hosts, seven measured pairs per process. Raw times, allocations, GC where collected, SQL/checksums and hashes are retained in `benchmarks/results/m13-*-*.json`; [report](../performance/performance-m13.md). Missing/unqualified measurements are never zero or passing. |
| Matched fixtures and separated phases | Existing C-batch harnesses retain data/SQL/parameters, transaction boundaries, page/cache/mmap sizes, threads, native compiler metadata and checkpoint rules. Preparation and execution remain separate. M15–M17 cold/default-runtime/first-row controls remain separate histories. |
| Warmup, alternating order, dispersion, tails and resources | Existing 3/4 warmups and seven alternating pairs; second process sweep reverses family order. New report publishes MAD and all raw samples. M12 pager has actual 128-transaction p50/p95 distributions, WAL bytes and GC; M17 [FTS metrics](../performance/performance-m17-fts-c16-metrics.md) and [late qualification](../performance/performance-m17-late.md) preserve per-operation latency, allocations/GC, I/O and ownership evidence. Batch dispersion is not transaction p95; some native allocation/I/O-time fields are unmeasured. |
| Checkpoint inclusion and native boundaries | M12 pager foreground plus subsequent checkpoint samples are recomputed into inclusive medians in the M13 report. SQL foreground-only results are labelled. [Benchmark methods](../../benchmarks/README.md) distinguish standalone native baselines, C-batch adapters and per-call interop diagnostics. |
| Profile before optimizing and rerun affected tests | M15–M17 source comparisons, work counters, allocation/CPU profiles, rejected pilots, correctness/fault runs and before/after archives cover codecs, dispatch, UTF, caches, sorter, ownership, locks and batching. [M17 source review](../performance/performance-m17-source-review.md), [FTS work](../performance/performance-m17-fts.md), [query/builtin work](../performance/performance-m17-execution.md), [late work](../performance/performance-m17-late.md). M13 changes packaging/tooling/docs, so it makes no new optimization claim. |
| Regression budgets and noise | Repeated comparable >10% ratio increases on macOS/Windows trigger investigation; Linux >30% follows the current priority. New runner validates comparison platform/runtime/harness/native identities and workload filters; use the same controlled host. MAD and managed/native time changes remain visible. Shared CI is informational; the M12 isolated Windows numeric-affinity timing watchpoint remains open. |
| M11 extension optimization pass | M15–M17 substantially fulfill this pass against `fts3_write.c`, `fts5_index.c`, `rtree.c`: complex FTS5 iterators, native doclist seek-index writing, bounded caches, streamed FTS4 compaction, tombstones, persisted merge state, shadow-SQL/cursor/node reuse and source-matched RTREE split/underflow work. Constant/changing writes, inserts/deletes, WAL NORMAL/FULL, cold and larger fixtures are retained. Remaining active/write memory and finer persisted continuation targets stay open below. |
| Retained feature/opcode/API/PRAGMA/platform audit | New machine-readable audit (`benchmarks/results/m13-release-audit.json`) covers every inventory entry, concrete implementation and test-family links, handler presence, managed dispatch and platform evidence; `tools/audit-m13.py --check` detects drift. This is an inventory/acceptance-evidence audit, not exhaustive branch or upstream-test coverage. |
| Examples, conversion/recovery, support and provenance | [API contract](../reference/api-contract.md), compiled [examples](../examples/ApiExamples.cs), [package guide](m13-package.md), [source provenance](../../vendor/sqlite/upstream.json), [M12 reliability](../testing/m12-qualification.md), and reproducible commands below. Stale Linux/default-platform and M12-status wording is corrected. |
| Measured targets and a verified distributable | Local NuGet preview, strict payload/dependency/import audit, same-package JIT/trim/AOT consumers on three hosts. Common operation safeguards and the unchanged <1.2× objective are documented in [performance evidence](../performance/performance-m13.md). |

## Inventory and semantic adaptations

| Inventory | Entries | Evidence boundary |
| --- | ---: | --- |
| Public native declarations, types and constants | 957 | Generated concrete managed/excluded mapping, ownership/result contracts, implementation paths, 28 named test families |
| Compile guards | 141 | Pinned source/preprocessor evidence; runtime-off defaults and explicit product exclusions distinguished |
| Grammar productions | 416 | Canonical parser source plus parser/DML/query and imported parity families; parse acceptance does not enable excluded settings |
| Native-visible function overloads | 183 | Registry metadata and builtin/JSON/callback/extension differential suites; metadata is not execution proof by itself |
| PRAGMAs | 67 | Every retained name has a concrete handler; runtime/configuration/schema tests cover the families |
| Modules | 10 | Nine retained modules/adaptations plus excluded public FTS3 alias; virtual-table and extension suites |
| Managed VM/projection instructions | 28 | All 14 VM and 14 projection instructions have dispatch and execution-family evidence |
| Native VDBE cases | 189 | Reference inventory; PumaDB intentionally uses typed query/DML pipelines and its own instructions, not SQLite opcode numbers or a binary-compatible EXPLAIN program |
| Host configurations | 3 | macOS arm64/APFS, Windows x64/NTFS, Ubuntu 24.04 x64/ext4 VM; separate evidence per host |

The [API matrix](../reference/api-matrix.md), [feature matrix](../reference/feature-matrix.md),
and `ScopePolicy` retain intentional differences: WAL-only writable persistence,
NORMAL/FULL durability, schema format 4, safe managed ownership and resource budgets,
managed callback/module APIs, no raw pointer ABI, no native extension loading,
no shared cache, no historical DQS/legacy settings, and no compile-disabled exotic
extensions. Foreign keys, recursive triggers, URI handling, mmap and other retained
runtime-off defaults are configurable, not incorrectly excluded.

## Reliability and package validation

M12's full Debug **and** Release evidence remains applicable: **4,075 / 4,060 /
4,078 engine passes** on macOS/Windows/Linux respectively and **13,611 parity
passes per host/configuration**, 3,072 fuzz inputs per host, modeled fault
histories, process termination, four actual VM crash/restart cases and deployment
callback/lifetime coverage. See [M12](../testing/m12-qualification.md) for exact
exclusions and durability boundaries.

A fresh M13 macOS Release run again passes **4,075 engine and 13,611 parity tests**.
The 188 parity exclusions are unchanged and individually listed in
[SkippedTests.md](../../tests/PumaDB.SqliteParityTests/SkippedTests.md).
Platform-specific and explicit experiments remain separately attributed;
raw validation (`benchmarks/results/m13-qualification/test.json`) retains
the counters, skip names, commands and TRX hashes.

The actual `.nupkg` is restored through **PackageReference only**, without a
production ProjectReference or native oracle, into an isolated package cache.
The consumer executes away from the source and reference-library directories.
JIT, trimmed and NativeAOT pass in NORMAL and FULL on all three hosts, exercising
CRUD/indexes, snapshots, rollback, incremental BLOB/backup, images, callbacks and
destructors, cancellation/errors, sort, JSON, FTS4/FTS5, RTREE, checkpoint and reopen.
The packaged managed assembly hash and selected native RID assets are checked.
Results: macOS (`benchmarks/results/m13-package/macos/validation.json`),
Windows (`benchmarks/results/m13-package/windows/validation.json`),
Ubuntu (`benchmarks/results/m13-package/linux/validation.json`).

Exact-package timing retains a one-process Windows point-lookup outlier at
1.527× and a full unchanged-binary confirmation at 1.255 / 1.263×. It does not
repeat the >10% budget crossing. No common/indexed family has a repeated
platform-threshold candidate against M12; no numerical performance goal is
closed merely because that regression check passes.

The package has only `lib/net10.0/PumaDB.dll`, two RID-specific OS shims, README
and provenance files, plus standard NuGet metadata. Its nuspec has no dependencies.
Compiled assembly inspection finds **47 OS/shim imports** and only framework
assembly references; no SQLite imports. The shim hashes are bound to M12 AOT
qualification. Package manifest: payload and import audit (`benchmarks/results/m13-package/package.json`).
NuGet uses the standard [portable RID](https://learn.microsoft.com/en-us/dotnet/core/rid-catalog)
and `runtimes/<rid>/native` asset layout.

The first macOS verification encountered a restricted global NuGet cache, then
sandboxed trimming stalled. The verifier now uses an isolated writable cache;
the same package passed with host access. These incomplete attempts are retained
as environment-attempt records (`benchmarks/results/m13-package/macos/earlier-attempts.json`),
not counted as successful qualification.

## Remaining targets and release limits

- **Performance:** the original 448 cases still include significant FTS/query
  outliers. Large FTS4 fallback materialization, active immutable borrowers and
  pending-write/undo graphs are not all bounded by the cache-owner limits.
  Finer FTS5 within-term persisted continuation and exact native work quanta remain
  optimization work. These do not become complete merely because M13 is checked.
- **RTREE:** reusable mutation nodes, buffer ownership, split ordering and
  height-preserving underflow reinsertion were improved and tested. Pinned
  `rtree.c` defines `RTREE_REINSERT` but does not use insertion-time forced
  reinsertion; adding that algorithm was rejected as a nonmatching optimization.
- **Coverage:** 1,196 upstream public test paths are inventoried; imported cases
  associated with 289 paths are not equivalent to completing all those files.
  Unimported public cases and unavailable TH3 remain unqualified. The audit checks
  family evidence, not every possible argument/overload/state transition.
- **Platforms and deployment:** native macOS x64, Windows/Linux arm64, musl,
  single-file packaging and arbitrary filesystems are unqualified. AOT deployment
  tests establish functionality, not AOT performance parity.
- **Durability:** process/model/VM crashes do not prove physical host/device
  power-loss behavior. Those M12 hardware gates stay open. NORMAL explicitly
  permits loss of unsynced commits; FULL depends on truthful filesystem/device sync.
- **API and distribution:** M14 async API work was open at this checkpoint.
  The M13 local preview preceded adoption of the [MIT License](../../LICENSE).

## Reproduce the checkpoint

Use the qualified source/binaries and exact Linux shim from the Ubuntu build.
`package-m13.py` refuses source or qualified-binary drift and never silently
labels a new engine with old evidence. Requalify new source before a future release.

```sh
python3 tools/generate-inventories.py
python3 tools/audit-m13.py --check
python3 tools/package-m13.py --linux-shim /path/to/qualified/libpumadb_vfs.so --output artifacts/release/m13-next/package
python3 tools/verify-m13-package.py --package artifacts/release/m13-next/package/feed/PumaDB.0.1.0-preview.m13.nupkg --output artifacts/release/m13-next/verification
python3 tools/run-m13-performance.py --prefix m13-host-next
python3 tools/qualify-m12.py test --configuration Release --output artifacts/m13-next-tests
```

Outputs must be new directories/prefixes. Use `python` and the configured MSVC
environment on Windows, and `tools/linux/enter-env.sh` on Ubuntu. A local compiler
is required for the NativeAOT consumer; ordinary package consumers require no
C compiler. The [package guide](m13-package.md) explains usage, conversion and
recovery. Keep the archived package hash and raw qualification/performance reports
with each candidate; benchmark and test before changing release targets.
