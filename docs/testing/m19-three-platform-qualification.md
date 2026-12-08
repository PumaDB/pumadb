# M19.14 three-platform qualification

**M19.14 is complete: macOS, Windows and Ubuntu qualification, performance review and independent evidence verification pass.**
The selected snapshot contains 6,025 pinned inputs. Full historical executions
and complete current affected-code replays are joined by exact test identity;
no earlier execution is relabeled as a fresh full-corpus run of v315.
Final source and publication audits preserve this distinction and the exact
inputs used for each platform.

The historical chronology (`artifacts/m19-final/qualification-history-v374.md`)
retains every earlier checkpoint, defect investigation, rejected implementation,
failed run, correction and storage operation. Its archive receipt (`artifacts/m19-final/qualification-history-v374.json`)
also pins the exact original document bytes. Status statements in that history
describe their original checkpoints.

## Coverage and execution scope

| Host | Whole-corpus configuration | Passed owners | Explicit exclusions | Current qualification |
|---|---|---:|---:|---|
| macOS arm64 | Release and Debug, each | 866,458 | 1,081 | Complete |
| Windows x64 | Release and Debug, each, under SSH | 864,072 | 3,467 | Complete |
| Windows x64 with verified elevated supplement | Release and Debug, each | 864,077 unique | 3,462 remaining | Five symlink owners supplied separately |
| Ubuntu 24.04 x64 VM | Release | 866,470 | 1,069 | Complete |

Each completed census accounts for **867,539 discovered owners**, with no missing,
extra or unresolved failed owner. The Windows raw SSH-run exclusions include
five tests that passed in the independently verified elevated supplement; those
five are credited exactly once. Their v186 execution retains its actual v142
engine and v159 harness identity. The unchanged relevant host sources justify
that supplement; later expression changes are not silently attributed to it.

Ubuntu's full-corpus requirement is Release. Debug standards, affected-source
replays, companions and hour campaigns are distinct evidence; this qualification
does not claim a complete Ubuntu Debug corpus run.

Current v315 validation on all three hosts includes:

- Full Release/Debug engine suites: **5,204 passes / 15 exclusions** on macOS and
  **5,169 passes / 50 exclusions** on Windows, plus **5,207 passes / 12 exclusions**
  on Ubuntu; 99 sample and 72 async tests pass per configuration on every host.
- All **55,279 selected parity owners** per configuration: 54,742 passes and
  537 retained exclusions. Each configuration has all 170 complete source
  captures; native and managed traces, harness bytes and terminal status are
  verified.
- All **8,834 original `fuzzdata5.db` inputs** in four complete
  configuration/durability profiles. Their two file-level owners bring the
  current affected replay population to **55,281 per configuration**.
- Twelve small-stack controls per configuration, unchanged complete discovery,
  package tests, and JIT, trimmed and NativeAOT deployment checks.

The macOS qualification (`artifacts/m19-final/full-current-qualification-v323.json`)
and independent current-build proof (`artifacts/m19-final/expressions-qualified-v319.json`)
pin actual engine hashes and source inputs. Windows has passed the same final
checks; its complete export is independently verified and published locally.
Ubuntu's final qualification (`artifacts/m19-final/linux-v323-final-evidence/full-qualification.json`)
and independent current-build proof (`artifacts/m19-final/linux-v323-final-evidence/current-standard-proof.json`)
also pass, including complete v315 Release/Debug replays, standards, fuzz
profiles, deployment, final matched performance review and the census supplement.

## Corpus versions, ownership and exclusions

The engine/native reference remains pinned to **SQLite 3.54.0**, source ID
`2026-10-09 15:46:58 be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3`.
[Upstream provenance](../../vendor/sqlite/upstream.json) records archive and
amalgamation hashes. Each host's native build must match the reviewed feature
profile and limits, with explicit compiler/platform differences.

The [whole-corpus ledger](../../tests/PumaDB.SqliteParityTests/UpstreamM19/corpus-reconciliation.json)
accounts for all **2,284 archive entries**: 1,798 reviewed sources and 486 other
implementation/build/documentation entries. All **1,539 scripts** and 259 support
files have dispositions. The admission inventory has 372,368 identities across
641 sources: 371,531 retained and 837 named exclusions. Manual equivalents add
126,164 durability-parameter owners; all 498,532 source/manual owners must occur
exactly once. These source-accounting totals differ from the complete NUnit
inventory and from expanded runtime-loop assertions.

[Whole-corpus reconciliation](m19-permutations-reconciliation.md) explains the
SQL Logic Test and public database/fuzz pins, full workload companions, original
aggregate campaigns and 768 supported runtime combinations. Running that
matrix does not imply rerunning every source under every combination.
[Host ownership](../../tests/PumaDB.SqliteParityTests/UpstreamM19/storage-host-owners.json)
identifies Windows/POSIX schedules and original source guards.

Exclusions retain exact names and reasons. Journal-only contracts, disabled
optional features, private C allocator/ABI behavior and original platform
branches receive no managed passing credit. Mixed files retain their applicable
assertions. The [reviewed source exclusions](../../tests/PumaDB.SqliteParityTests/UpstreamM19/exclusions.json)
and [imported-test dispositions](../../tests/PumaDB.SqliteParityTests/SkippedTests.md)
remain distinct from platform execution exclusions. Complete macOS execution
lists are available for Release (`artifacts/m19-final/candidate-v129/artifacts/m19-final/qualification/census-release-skipped-tests.json`)
and Debug (`artifacts/m19-final/candidate-v129/artifacts/m19-final/qualification/census-debug-skipped-tests.json`).
Windows execution lists are published for Release (`artifacts/m19-final/windows-v323-final-evidence/skipped-tests-release.json`)
and Debug (`artifacts/m19-final/windows-v323-final-evidence/skipped-tests-debug.json`);
their five separately credited symlink owners remain in the raw SSH lists.
Ubuntu's complete Release exclusion list (`artifacts/m19-final/linux-v323-final-evidence/skipped-tests-release.json`)
is published with its verified export. Named standard-suite exclusions
are separately available for macOS (`artifacts/m19-final/final-macos-standard-exclusions-v375.json`)
and Windows (`artifacts/m19-final/final-windows-standard-exclusions-v375.json`),
plus Ubuntu (`artifacts/m19-final/final-linux-standard-exclusions-v375.json`),
including both configurations and every reason.

## Defects found and corrected

The full qualification uncovered three later engine defects, each preserved
with its failing original and complete passing replacement:

| Defect | Correction and verification |
|---|---|
| Failed preparation leaked an unreturned statement when ending an idle read failed; later inode reuse could report `READONLY_DBMOVED` on another file | End the idle read before constructing/linking the statement, matching SQLite's failed-prepare ownership. Eight fault-position tests fail before the change and pass afterward; full pager-fault sources retain all native assertions and 6,811 NORMAL / 7,431 FULL managed positions per configuration. [Tests](../../tests/PumaDB.Tests/M19PrepareCleanupTests.cs) |
| Context-dependent boolean defaults, exposed by `fuzz4` during UTC hour zero | Preserve stored default expression context, IS-boolean semantics, name shadowing and FK action defaults. Fifteen deterministic tests, complete affected fixtures and all original `fuzz4` profiles verify the correction. [Tests](../../tests/PumaDB.Tests/M19DefaultBooleanTests.cs) |
| Four original `fuzzdata5` inputs exhausted Windows Debug stacks | Reduce recursive binding/evaluation frames, reject unsupported bound operators before recursive allocation, and reuse bounded evaluation for deep value chains. Original bytes, NULL behavior, row overrides and callback order remain intact. Twelve controls include a 1 MiB stack; full fuzz and affected-source replays pass. [Tests](../../tests/PumaDB.Tests/M19ExpressionStackTests.cs) |

SQLite's preparation cleanup, expression walker and VDBE evaluation guided these
changes. The selected v315 dispatcher lets the JIT choose inlining; forcing the
enlarged dispatcher inline had introduced a first-use penalty. The rejected
v253/v288 performance observations remain historical evidence. No SQL expression
limit or worker stack budget was increased to hide the engine failure.

Earlier qualification also fixed TEMP-trigger error precedence, Tcl variable
ownership in FTS grammar guards, and FTS5 shadow-table preparation/reprepare
errors. The complete [port record](m19-tcl-cross-platform.md) and archived chronology
retain those tests and their actual versioned replays.

Harness corrections preserve the underlying assertions: Windows Tcl threading
macros and UTF-8 transport; sharing access while inspecting a live WAL; owned
process termination and cleanup; bounded retries for directory-replacement
sampling races; and exact source locations across Tcl versions. Persistent
permission errors still fail. The Windows final audit also corrects the
sampler/fuzz owner population and verifies multiclient source-location mappings
with 360 negative controls. Original failures are retained and accepted only
through narrow, independently checked replacement predicates.

## Crash, process and host validation

The harness builds on all three hosts: macOS Tcl 8.5, Ubuntu Tcl 8.6, and MSVC
with Tcl 8.6.15 on Windows. [Build and run instructions](../../tests/PumaDB.SqliteParityTests/README.md#original-tcl-harness-on-all-three-hosts)
and [platform contracts](m19-tcl-cross-platform.md) describe the frozen native
fixture, observer and managed-worker identities.

All three hosts pass **8,184 abandoned-writer process cuts** across Release and
Debug. Windows uses actual `TerminateProcess` and POSIX uses `SIGKILL`; recovery
checks committed prefixes and native integrity. Windows native thread schedules,
Win32 storage sources and the separately elevated symlink cases retain their
original platform behavior. No antivirus exclusion or symlink privilege change
is pending.

Ubuntu's NORMAL `walcrash` JIT replay passes 2,970 assertions and 2,772 real
process positions in 3,039 seconds. Its FULL JIT replay reaches the unchanged
one-hour source deadline and receives no passing credit. A separately qualified
**v142-r2r** worker passes all 2,970 FULL assertions and **6,534 real process
positions in 3,062 seconds**, within that same deadline. The
independent proof (`artifacts/m19-final/linux-walcrash-qualified-v350.json`)
verifies all 792 groups, 5,742 interrupted positions, 792 successful terminals,
seeds, persisted prefixes and recovery results.

The ReadyToRun verifier checks 14,645 unchanged method bodies across five images,
metadata, initialized fields and framework references, with negative controls.
Actual compiled-image and original IL hashes stay separate. Precompilation
reduces repeated child startup; it does not modify the crash schedule, active
original workers or synchronous benchmark binaries. The ordinary JIT timeout
remains in the evidence. Ubuntu's complete `walcrash3` profiles pass in
10,032.9 seconds (NORMAL) and 10,107.8 seconds (FULL), within their unchanged
14,400-second source deadlines. All original storage sources have finished.
The quiet FULL `crash3` JIT replay reached the unchanged one-hour deadline after
980 passing assertions, leaving 11 unfinished. Its original 932-assertion
interrupted run and this quiet run both receive zero passing credit. The
independently verified ReadyToRun replay (`artifacts/m19-final/crash3-qualified-v388.json`)
passes all 991 assertions and 870 crash groups, including **3,000 real managed
process positions**: 2,130 interrupted positions and 870 successful terminals.
The complete managed source finishes in **1,499.2 seconds**, within the unchanged
3,600-second limit. Original/native and FULL/native references also pass; the
latter verifies all 870 groups across 2,700 positions. Both failed JIT histories
retain exact diagnostics and pass 9,910 rejection controls each. DLL/PDB hashes
are unchanged, and the compiled worker's five images pass a fresh IL audit.
These source-run timings are outside the synchronous performance census.

Ubuntu's `walslow` fixture exposed the worker's ten-second statement limit at
the final doubling insert, which makes 65,536 Tcl callback round trips while
growing the table from 32,768 to 65,536 rows. Both original managed profiles
retained the interrupted insert and dependent WAL-size failure. The existing
`M19_SQL_SECONDS=60` setting, scoped to a complete `walslow` replay, resolves
both failures without changing engine/worker/test binaries, SQL, callbacks,
assertions, row counts or the one-hour source deadline. All **7,444 owners**
and all five **3,722-assertion** profiles pass. The
independent proof (`artifacts/m19-final/walslow-qualified-v378.json`)
checks the complete originals, both large-WAL observations and 74,440 rejection
controls. Full managed source times are 164.9 / 186.2 seconds for NORMAL/FULL;
these concurrent correctness runs are outside the performance census.

A separate verifier correction (`artifacts/m19-final/late-occurrence-qualified-v381.json`)
accounts for both legitimate occurrences of `avtrans-5.23`, retaining the
original refusal and requiring all 628 complete replay owners. It passes 6,280
failure-signature controls plus four repeated-name controls. A missing verifier
dependency was restored with the identical TRX-reading function. New census
builders preserve the already pinned old scripts and both refusal logs.

The final batch composer also exposed eight historical source batches that use
`label` without the newer `planLabel` field. The metadata correction (`artifacts/m19-final/batch-label-qualified-v395.json`)
adds the identical planned identity only to the composed view, preserving all
original rows, TRX files, counts and the failed verifier log. Thirty-two controls
reject wrong or missing identities; complete owner reconciliation subsequently passes.
The compact-proof projection (`artifacts/m19-final/overlay-schema-qualified-v397.json`)
separately joins all 7,444 `walslow` replacement entries to their complete,
hash-verified TRX records. It reads actual names and diagnostics instead of
inventing omitted fields, preserves the original schema refusal, and passes
59,552 identity, outcome, engine, harness, path and budget rejection controls.
The resulting historical census passes with **866,468 owners and 1,069 named
exclusions** across all 867,537 original owners; no owner is missing or failed.
A verified hardlink (`artifacts/m19-final/census-alias-qualified-v399.json`)
supplies the planned filename expected by the unchanged downstream join, whose
original missing-path refusal remains recorded. The
current inventory reconciliation (`artifacts/m19-final/linux-census-continuation-v400.json`)
adds two separately tested sampler controls and passes with **866,470 owners and
1,069 exclusions** across all 867,539 identities. The complete final v315
affected-code replays also pass independent verification; these completed
historical/current-default joins retain their actual engine versions.

The Ubuntu expression verifiers also avoid rehashing the same engine
assembly for each of 55,281 owners per configuration. They reuse its verified
digest and rehash both assemblies before publishing. The
audit-only change (`artifacts/m19-final/verifier-hashing-qualified-v385.json`)
preserves the original helpers, exact differences and two mutation-rejection
controls. All test assertions and source checks remain intact; this change has
no effect on engine performance measurements.

## Performance

Slowdown is **PumaDB median / SQLite median**. Counts are cumulative and require
both unrounded independent observations to fall strictly below the threshold.
Default-runtime controls, first-use costs, follow-ups and async results do not
replace any primary observation or enter the original 448 denominator.

Ubuntu's queue retirement record (`artifacts/m19-final/retired-obsolete-performance-v391.json`)
omits only the unstarted performance sweep for the superseded v253 forced-inline
implementation. Its complete correctness tests and source replays pass, as
do all final v315 measurements against v44. The intermediate v221 sweep has
completed. Three idle coordinators were replaced with versioned continuations;
no active test, benchmark or frozen source input was changed, and the omitted
campaign receives no execution or performance credit.

The intermediate Ubuntu review data (`artifacts/m19-final/linux-performance-digest-v356-v221.json`)
retains all 448 paired identities: v44 counts are **52 / 105 / 190 / 243 / 428**,
and v221 counts are **52 / 105 / 189 / 240 / 425**. Its 18 threshold losses and
35 primary flags remain visible. All 72 warm follow-up processes, covering 346
identities, and eight first-use follow-up processes complete. No primary or
follow-up case retains a repeated >30% time or ratio loss. Smaller FULL-commit,
default-runtime NORMAL-commit, preparation and cold-start costs remain review
targets; this is not a claim of unchanged performance. Both eight-case async
runs force suspension and finish with zero outstanding requests, retained input
bytes or rejected requests. These are intermediate v221 measurements, not the
final v315 results below.

| Host / engine | Measured | <1× | <1.2× | <1.6× | <2× | <5× |
|---|---:|---:|---:|---:|---:|---:|
| macOS matched v44 baseline | 448 | 72 | 164 | 258 | 329 | 440 |
| macOS current v315 | 448 | 72 | 164 | 262 | 330 | 441 |
| Windows matched v44 baseline | 447 | 73 | 111 | 219 | 309 | 442 |
| Windows current v315 | 447 | 73 | 114 | 216 | 306 | 443 |
| Ubuntu matched v44 baseline | 448 | 53 | 103 | 190 | 238 | 427 |
| Ubuntu current v315 | 448 | 52 | 101 | 188 | 244 | 430 |

Windows' sole unavailable native operation is `SQLITE_FCNTL_HAS_MOVED`; its
inventory denominator remains 448. Final verification checks **447 measured plus
that exact exclusion**, and rejects any missing or additional identity.

The [macOS report](../performance/performance-m19-final-macos-scenarios.md) retains
all 14 threshold-losing identities and 18 primary >5% flags. Complete-family
follow-ups and additional comparison/identical-engine controls investigate
short FTS, maintenance and RTREE variability. Derived-query first-use cost is
resolved; variable short cases remain profiling targets.

The [complete Windows inventory and review](../performance/performance-m19-final-windows-scenarios.md)
retains all 17 threshold losses and 16 primary flags. Point reads and batch writes
improve; indexed DML and separate common-operation controls show no sustained
regression. Sparse metadata lookup remains an explicit rare exception: about
11–12% slower than baseline, **0.50× SQLite**, zero allocation and roughly
0.4 ns extra per call. Its captured instruction shapes are unchanged; the CPU
cause is unresolved. FTS GC shifts and prepared-expression process variability
remain visible, including individual losses in otherwise improving controls.
Its complete 447 measured rows, unavailable identity, raw times, allocations,
common controls and cold/async results are published.

The [complete Ubuntu inventory and review](../performance/performance-m19-final-linux-scenarios.md)
retains 28 threshold losses and 26 primary flags. Sixty-four warmed follow-up
processes cover 322 identities, and four first-use follow-up processes cover 30.
No primary, common, cold or follow-up population has a repeated >30% managed-time
or ratio increase. Prepared SQL point reads are 1.489× / 1.476× SQLite.
An additional indexed-update flag does not reproduce in 16 comparison and
identical-build control processes (+0.81% median time / −0.26% ratio).
Smaller neighboring update medians, FTS rowid lookup, 24-index preparation,
RTREE/short-FTS variability and cold JSONB costs remain explicit targets.
FULL commit wall-time variation tracks changes in native I/O timings; this is
not a claim that every timing is unchanged.

Each host retains 56 common runtime/identity controls, 98 first-execution
controls and two eight-case async runs. Async comparisons use managed synchronous
PumaDB as their denominator, not SQLite. The M18 targets of at least 241 cases
below 1.2× and 361 below 1.6× remain open.

## Evidence retention and disk reserve

The macOS export (`artifacts/m19-final/macos-v323-final-evidence.json`) contains
27,098 independently verified members, including 6,094 verified hardlinks, and
13,375 explicitly inherited files across five prior exports. Its
verification (`artifacts/m19-final/macos-v323-final-evidence-verified.json`)
accounts for all 40,253 qualification inputs. Archive size is 298,953,923 bytes;
SHA-256 is `33aab1db76108afc423e902277d2c7205c98218e611c11a6ba73f01ccda07bca`.

The Windows export (`artifacts/m19-final/windows-v323-final-evidence.json`) has
48,253 independently verified members, including 18,057 verified hardlinks,
and retains 2,047 large child traces by hash at their host paths. Its
local verification (`artifacts/m19-final/windows-v323-final-evidence-verified.json`)
agrees with the independent remote verification. All 36,575 final qualification
input hashes are accounted for. Archive size is 2,217,812,808 bytes; SHA-256 is
`cc459a5805a13c2102a0574cef928aaaedb6f303c47fdda5c91c98055ea811f7`.

The Ubuntu export (`artifacts/m19-final/linux-v323-final-evidence.json`)
contains 33,674 independently verified members, including 12,434 verified
hardlinks, and retains 1,987 large child traces by hash at their host paths.
Its local verification (`artifacts/m19-final/linux-v323-final-evidence-verified.json`)
matches the independent remote verification and accounts for all 27,142 final
qualification inputs. Archive size is 1,194,146,392 bytes; SHA-256 is
`b1fbf424d7fef082981740a2a4baa0a1f8a17771be110f22cd903b7067931cd6`.

Large child traces remain at pinned host paths; reports and manifests preserve
actual hashes and execution identities. Failed or interrupted prefixes never
receive passing credit. [Artifact retention](artifact-retention.md) documents
lossless compression, verified duplicate consolidation and the explicitly
approved historical trace transfer to `/Volumes/work` with preserved local
symlinks. That subset requires the external mount for later raw-trace reads.

Disk monitoring preserves the user's **20% minimum free space**; current guards
use additional headroom. The Ubuntu VM's disk was expanded to 640 GiB between
timing rounds while retaining its partition identity. Both engines in each new
comparison use the same VM configuration. The physical host is monitored too.
The recorded temporary 16 GiB Ubuntu swap file was removed (`artifacts/m19-final/linux-memory-headroom-removed-v331.json`)
after final tests, performance, census and export verification passed. The
cleanup verified sufficient available RAM and no active test processes, and
restored the prior swap state without changing boot configuration. Local export
receipt and extraction checks preserve 20% free space plus 5 GiB of headroom.
The final working-source audit (`artifacts/m19-final/main-source-audit-v334-final.json`)
and source-inventory audit (`artifacts/m19-final/source-inventory-v367-final.json`)
verify the qualified 6,025-input snapshot and the published documentation.
