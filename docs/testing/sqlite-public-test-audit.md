# Public SQLite test coverage audit — M19

Current reconciliation: [M19.13](m19-permutations-reconciliation.md) records the
completed source/case dispositions, actual aggregate campaigns, supported
permutations and full public workload companions. The
[M19.14 qualification](m19-three-platform-qualification.md) now includes complete
macOS and Windows Release/Debug reconciliation, Ubuntu Release reconciliation,
and current-build Release/Debug correction replays on all three hosts. Final
performance review and independent evidence verification pass. The text below
is the original audit and explains why M19 was opened.

**2026-10-22: applicable upstream coverage is incomplete.** The imported suite
accounts for the alternative project's supplied cases; it does not account for
every applicable public SQLite test. This pass inventories the public sources,
verifies existing provenance, identifies concrete gaps and creates the
[M19 implementation plan](../archive/todo-m18-m19-2026-11-01.md#m19--close-public-sqlite-test-coverage-gaps).
It does not implement new test ports or change the engine.

The [reproducible inventory](../../tests/PumaDB.SqliteParityTests/UpstreamAudit/inventory.json)
contains every pinned test script, its hash, prior classification, registered
owner files, active/skipped counts, release drift and M19 review task. It also
lists the separate SQL Logic Test catalog, native harness/support files, public
fuzz payloads, sample databases and unresolved historical owner references.
**A review task is routing, not a completed applicability decision.**

## Sources and limits of the audit

SQLite describes several independent test systems; the public Tcl tests are
only one of them. Its public fuzz regression inputs and SQL Logic Test repository
must be considered separately. TH3 and the dbsqlfuzz generator are not publicly
available corpora and are outside this review's obtainable inputs.
[SQLite testing documentation](https://www.sqlite.org/testing.html),
[quality management plan](https://sqlite.org/qmplan.html).

| Corpus | Pinned evidence and review performed | Remaining qualification |
| --- | --- | --- |
| SQLite source tests | Official **3.54.0**, source ID `be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3`; recursively inventoried all `.test`, `.tes` and `.subtest` files and 259 supporting files; verified local bytes against the release archive | Expand Tcl loops, helper calls, capability guards and permutations into applicable cases, then reconcile their assertions with managed owners |
| Original imported source | Fresh official **3.53.4** archive, SHA-256 `d18fa15aec74d8c17e1463f861095adc01b5ad190256acb4f91d22f0368d232b`; verified all 9,712 SQLite case file/span hashes and 3,178 distinct setup spans | Review current-version semantics and setup/control-flow differences; successful old-source ports do not cover additions |
| SQL Logic Test (SLT) | Retained catalog at revision `db57eba95d7c412bb413da5480c8be24109a8faf`, **622 files**; reconciled case/record reviews and verified all 65 selected fixture hashes | Fresh official manifest requests returned HTML browser verification, not a Fossil manifest. Current-head completeness and original full-file bytes for projected fixtures remain unverified; acquire/pin them in M19.0 |
| Public fuzzcheck data | All eight `test/fuzzdata*.db` files; read-only metadata counts and file hashes | Driver-aware payload expansion and managed execution; SQL payloads were not executed in this audit |
| Public sample databases | [Official test-dbs repository](https://sqlite.org/test-dbs/dir?ci=trunk), observed manifest date **2026-02-27**, 28 entries; retained the actual manifest | Bodies not downloaded/executed; inspect schemas/configuration before deciding applicability |
| C, process, generator and configuration tests | `main.mk`, `Makefile.msc`, `tester.tcl`, `permutations.test`, `testrunner*.tcl`, `mptest`, `threadtest*`, fuzz drivers, C adapters, generators, JNI/WASM and build-test support | Adapt relevant engine contracts and schedules; distinguish native ABI/binding tests from SQL behavior and managed equivalents |

The current source archive SHA3-256 is
`a5c29342ca185abcda332448fbb27c536661245be27e20199b46c49099b0e15e`.
Its source ID agrees with the [official release record](https://www.sqlite.org/releaselog/3_54_0.html).
No engine upgrade was performed. The retained test-dbs manifest has SHA-256
`57767d1c3c4daccc3118552baba10827f3337cac5224c4ec017907a3e3f3ff04`;
its computed Fossil artifact SHA3-256 is
`c87c1f65759eca4580a0574a682c0cd272fab44a5794263d1053a699a2f890de`.
That is an observed source snapshot, not a claim about future repository contents.

All script paths in the pinned release were reconciled. This is **not** a claim
that every expanded upstream test has been manually reviewed or executed. There
is no defensible denominator for “all applicable cases” yet. Static assertion
sites, files, corpus payload rows, NUnit cases and runtime loop iterations are
different units. For example, `test/round1.test` has two assertion sites inside a
50,000-iteration loop: 100,000 generated checks, not two cases. Exact final
coverage requires the case-level work in M19.1–M19.13.

## What is currently included

| Registered source | Cases | Source files represented | Interpretation |
| --- | ---: | ---: | --- |
| SQLite 3.53.4 ports | 9,712 | 269 | Individually recorded assertions/parameter combinations; 9,524 active, 188 skipped |
| SQL Logic Test ports | 4,031 | 19 of the known 622 | Selected records, with several files only partially represented |
| Total imported source cases | 13,743 | Separate corpus identities | 13,555 active source cases |
| Original harness/provider checks | 53 | Not an upstream-case denominator | 46 harness and 7 provider checks |
| Import audits | 3 | Not upstream SQL tests | Discovery, adaptation ownership and immutable fixture/provenance checks |

The established full parity result is **13,611 passed / 188 skipped**, including
the 56 harness/provider/audit checks. This audit does not report those historical
passes as a fresh full-suite run. The original
[case ledger](../../tests/PumaDB.SqliteParityTests/Upstream/cases.json),
[import manifest](../../tests/PumaDB.SqliteParityTests/ImportManifest.json) and
[skip list](../../tests/PumaDB.SqliteParityTests/SkippedTests.md) remain unchanged.

SQLite 3.54.0 contains **1,539 scripts: 1,537 `.test`, one `.tes`, one `.subtest`**.
Exactly **269** have registered parity cases; **1,270** do not. This is a file
inventory, **not** an applicable-test coverage percentage: some unrepresented
files test excluded features or orchestrate other scripts, and represented files
can still contain unported applicable cases.

| Directory | Scripts |
| --- | ---: |
| `test` | 1,197 |
| `ext/fts5/test` | 148 |
| `ext/rtree` | 27 |
| `ext/vec1/test` | 50 |
| `ext/rbu` | 44 |
| `ext/session` | 44 |
| `ext/recover` | 14 |
| `ext/intck` | 5 |
| `ext/expert` | 1 |
| `ext/jni/src/tests` | 3 |
| `mptest` | 5 |
| `tool` | 1 |

Existing engine tests provide additional relevant coverage, but are not silently
counted as parity ports. In particular,
[M12UpstreamWalTests.cs](../../tests/PumaDB.Tests/M12UpstreamWalTests.cs) owns six
current upstream assertions, `wal-2.1` through `wal-2.6`, under one test method
with NORMAL/FULL parameterizations. `test/wal.test` has no owner in the parity
ledger. M19 must explicitly link or relocate such owners, preserving their
assertions and avoiding duplicate claims. General FTS, RTREE, fault and fuzz
engine tests likewise do not prove exact source-case equivalence.

## Confirmed gaps and priorities

### Retained features absent or only partially represented

| File family | Public scripts | Scripts with parity cases | Registered cases | Required review |
| --- | ---: | ---: | ---: | --- |
| `test/fts3*.test` | 71 | 0 | 0 | Shared FTS4 behavior, tokenizer and matchinfo tests; exclude only actual FTS3-only branches |
| `test/fts4*.test` | 24 | 3 | 145 | Integrity, storage, merge, prefix, content and language-ID coverage |
| `ext/fts5/test/*.test` | 148 | 19 | 1,045 | Missing files and remaining sections, including tokenizer/locale, faults and maintenance |
| `ext/rtree/*.test` | 27 | 17 | 700 | Geometry/query callbacks, mutation, corruption and missing sections; geopoly remains excluded |
| `test/wal*.test` | 43 | 3 | 18 | Checkpoint, recovery, read-only, hooks and process schedules; six engine-suite assertions are separate |
| `test/alter*.test` | 23 | 4 | 213 | Retained ALTER/schema behavior and version changes |
| `test/window*.test`, `test/with*.test` | 31 | 16 | 808 | Remaining window/recursive CTE cases and generated inputs |
| `test/capi*.test` | 6 | 0 | 0 | Public managed API equivalents within mixed native/internal files |

These families illustrate the gaps; the machine ledger routes **every** script,
including ticket regressions and mixed files. Source inspection gives concrete
starting cases:

- `test/fts3matchinfo.test` creates **FTS4** tables and checks `matchinfo=fts3`,
  default matchinfo and option errors. Its filename is not a valid FTS4 exclusion.
- `test/conflict4.test` checks REPLACE/FAIL/IGNORE interactions with UPSERT,
  retained rows and integrity after failures. No parity source owner is recorded.
- `test/expridx2.test` checks unchanged JSON expression-index updates under WAL.
  Row/integrity and work-reduction assertions need managed equivalents; exact
  native page-write counts must not be mistaken for public API semantics.
- `test/altercons3.test` and `test/bestindexG.test` add constraint/schema and
  virtual-table planner cases. Their setup and callback contracts need exact
  adaptation rather than a simple SQL-text copy.
- `test/waliter.test` exercises multi-block WAL iteration/checkpoint schedules;
  `test/win32shm.test` requires a Windows lane. Neither is covered by a small
  generic checkpoint smoke test.
- `test/round1.test` needs its deterministic generated inputs and full workload
  retained. `fts5bigtok2.test` constructs a **1,080,000,000-character** input:
  review its length/build guards and provide an explicit large-resource lane
  when applicable; a reduced fixture cannot qualify the original case.

### Original exclusion rules are stale

The old imported inventory is historical evidence from the alternative project,
not the current scope policy. It classified 94 FTS3/FTS4-named files as excluded
features; three FTS4 files were subsequently ported even within that history.
It also broadly excluded native extension contracts and unsupported platforms.
PumaDB now has managed tokenizers, auxiliary/geometry callbacks, FTS5 locale and
token data, and Windows/Linux ports. Those classifications need per-case review
against [ScopePolicy.cs](../../src/PumaDB/Configuration/ScopePolicy.cs), the
[feature matrix](../reference/feature-matrix.md) and
[implemented M11 contracts](../milestones/milestones-m11.md).

Do not expand scope to optional modules solely because SQLite's **testfixture**
links them. `main.mk` adds many extensions and fuzz-specific compile flags that
are absent from the default amalgamation or PumaDB profile. Conversely, a C/Tcl
helper or runtime-off feature is not enough reason to exclude retained SQL/API
semantics. Distinguish managed equivalents from raw pointer ABI, allocator,
mutex, opcode-layout and exact native memory-accounting contracts.

The **188 current named skips** are a different population: **167** journal-mode,
rollback locking/recovery or rollback-exclusive schedules, and **21** legacy
PRAGMA cases. Keep the existing name/reason audit. New unported tests are a
backlog, not additional silently skipped passing tests. Applicable-but-unimplemented
behavior is a failing gap to fix, not a scope exclusion.

### Source-version drift and inherited owner gaps

The release comparison finds **59 added scripts, 135 changed scripts, no removed
scripts**. Of the 59 additions, 50 belong to optional vec1 and two to optional
RBU/session; the other seven are the FTS5, ALTER, virtual-table, conflict,
expression-index and WAL/Windows files noted above. `temptrigfault.tes` and
`mptest/crash02.subtest` existed in 3.53.4 but were missed by its `.test`-only
inventory; they are **not** new 3.54.0 tests.

Among existing ports, **33 changed files contain 1,717 cases**:

| Current source relationship | Cases |
| --- | ---: |
| Entire source file unchanged | 7,995 |
| Recorded span still matches at the same lines, in a changed file | 1,438 |
| Original span found verbatim elsewhere in a changed file | 186 |
| Original span no longer found verbatim | 93 |

The 93 span changes are in `rtreedoc.test` (47), `fts5porter2.test` (30),
`date.test` (13), `aggnested.test`, `altercons2.test` and `intpkey.test` (one each).
These are **review candidates, not 93 proven behavioral failures**. Identical
assertion text also does not prove unchanged setup, guards or helpers. M19 must
review additions in unchanged-owned regions and wholly unowned files too.

The inherited `legacy-reconciliation.json` references **103 owners in
`tests/PumaDB.Tests/UpstreamHardeningTests.cs`, which is absent here**. They cover
`json101.test` (65), `select1.test` (17), `join.test` (11) and `in.test` (10).
None has a matching source-path plus ID/source-label entry in the current parity
ledger. This does not establish that every behavior is untested elsewhere;
it establishes that the claimed historical owner is not usable as current
coverage evidence. M19.2 must locate equivalent assertions or create real owners.

### SQL Logic Test sampling

This historical sampling gap is closed by the
[M19.11 complete-corpus implementation](m19-sqllogictest-implementation.md).
All 622 acquired originals now have complete file/mode owners; the records below
describe the pre-M19.11 baseline, not the current unported population.

Originally only **19/622 catalogued files** had ports. The retained per-record reviews
already expose **25,342 unported records** in five of those 19:

| File | Registered records | Recorded unported remainder |
| --- | ---: | ---: |
| `test/select3.test` | 576 | 2,744 |
| `test/select4.test` | 477 | 2,355 |
| `test/select5.test` | 24 | 708 |
| `test/index/between/1/slt_good_0.test` | 240 | 9,760 |
| `test/random/aggregates/slt_good_0.test` | 225 | 9,775 |

The last two each contain 10,000 SQLite-active queries according to their pinned
reviews. The 25,342 count does not include the **603 unrepresented files**.
It is an explicit recorded backlog, not a freshly executed applicable-case total.
65 projected/batched fixture hashes match their selection records; those hashes
must not be reported as verification of all original full source files.

Complete these files and then the other catalog entries, preserving setup,
record order, `skipif`/`onlyif`, expected failures, labels, sort modes, NULL/type
rendering and hashes. Large files need bounded batches, resumable reports and
slow lanes. Existing `hold-resource` or `defer-sample-remainder` dispositions
cannot close an applicable-coverage gate.

### Public corpora and schedules beyond `.test`

The eight fuzzdata databases contain **35,932 `xsql` rows and 10,461 database
images**. These are payload counts, not test counts: fuzzcheck combines inputs
and interprets configuration. Its upstream build also enables out-of-scope
extensions. Preserve supported payloads and schedules, enumerate exclusions at
the payload/branch level, and execute in isolated bounded workers. Inspect
`dbfuzz2-seed1.db`, `fuzzinvariants.c`, `ossfuzz.c`, `optfuzz*` and Tcl fuzz
regressions as well. Session-only fuzz behavior stays outside the profile.
M12's 3,072 generated fuzz inputs are useful independent coverage, not a port
of this public corpus.

The 28-entry test-dbs manifest contains endian-specific WAL pairs, UTF-8/UTF-16BE
databases, BLOB/page-size data, JSON, RTREE, corruption and larger query fixtures,
plus seven RBU-specific files. Acquire actual bodies before claiming applicability
or coverage. Retain database/WAL pairing and compare integrity and typed results;
do not erase the tested WAL state by converting fixtures during setup.

Review `mptest`, `threadtest1`–`threadtest5`, `tt3_*`, `test/c/*`, Tcl generators,
native adapters and release-runner permutations. CLI/JNI/WASM/build-only behavior
does not require creating new PumaDB bindings, but embedded engine regressions
must be considered. Neither `veryquick` nor file-name grep alone establishes
complete public-suite coverage. Speed/stress programs can supply supplemental
correctness/workload checks without changing the original 448-scenario denominator.

## Reproduction and validation

With the existing pinned vendor source/archive and the separately acquired old
release archive, run:

```sh
python3 tools/audit-m19-upstream.py --check
```

If the old archive is absent, download the official bytes once; the audit rejects
an incorrect size/hash and makes no network requests itself:

```sh
mkdir -p artifacts/m19-upstream
curl --fail --location https://www.sqlite.org/2026/sqlite-src-3530400.zip \
  --output artifacts/m19-upstream/sqlite-src-3530400.zip
python3 tools/audit-m19-upstream.py
```

`--prior-archive /path/to/sqlite-src-3530400.zip` selects another local copy.
The generated inventory has no absolute workspace paths or timing-dependent data.
It keeps SQLite and SLT source identities separate, even when both use paths such
as `test/select1.test`. `--check` detects source/metadata/fixture drift and stale
output; it does not certify executed case coverage.

The focused existing import audits can be rerun with:

```sh
dotnet test tests/PumaDB.SqliteParityTests -c Release --no-build --no-restore \
  --filter FullyQualifiedName~ImportInventoryTests
```

Validation for this pass: the offline inventory reproduced exactly, population
invariants and local documentation links passed, and all **three existing import
audits passed** on macOS Release (zero failures/skips, existing unchanged test
binary). The full parity suite and public Tcl/fuzz/stress corpora were not rerun.
The focused TRX is retained at
`artifacts/m19-upstream/test-results/m19-import-audit.trx`.

No production code or benchmark was changed, so there is no new performance
claim. M19 requires local macOS iteration, measured regression checks whenever
engine fixes are needed, and final three-platform confirmation. Preserve the
original 448 synchronous scenarios and cumulative **<1× / <1.2× / <1.6× / <2× /
<5×** counts; supplemental corpus timings use their own denominator. M18's
numerical gate remains open.
