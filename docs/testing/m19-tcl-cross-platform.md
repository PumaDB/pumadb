# M19 Tcl harness on macOS, Windows and Linux

The original-source bridge builds and runs on all three qualification hosts.
Current v315 Release/Debug standards, affected-source replays, deployment and
performance review pass on all three hosts. Exact corpus reconciliation covers
Release/Debug on macOS and Windows, and Release on Ubuntu. The
[three-platform qualification record](m19-three-platform-qualification.md)
tracks current status, exclusions and final evidence exports. Historical
full-corpus executions retain their actual engine identities alongside complete
current correction replays. All final exports are independently verified;
checkpoint statuses in the historical sections below retain their original scope.

The pinned SQLite source is unchanged. macOS uses its Tcl 8.5 framework;
Ubuntu uses Tcl 8.6 development packages; Windows uses MSVC and Tcl 8.6.15.
Build instructions are in the [parity README](../../tests/PumaDB.SqliteParityTests/README.md).

## Native fixture contract

`tools/m19/build.py` supports macOS and Linux. Linux exports the fixture's
SQLite symbols for the observer shared object. `build_windows.py` links the
observer into the actual PE fixture and copies the required Tcl runtime.
The isolated crash helper retains the previously reviewed empty-write-list
repair in SQLite's test-only `test6.c`; it does not modify the SQLite engine.
The Windows helper additionally implements `writeDbFile`'s documented exclusion
of the 512 MAIN_DB lock bytes. A simulated torn sector can otherwise collide
with Windows mandatory locks before reaching its intended crash. WAL bytes and
other I/O errors remain unchanged. Original-source controls use the untouched
fixture; modern native crash schedules record the helper and its exact repair
receipt. The final corpus run includes these crash schedules; their completed
execution and exact owner reconciliation remain part of the qualification gate.

The Windows makefile originally enabled extra column-metadata, DBSTAT and
GEOPOLY options and limited trigger depth to 100. The port explicitly restores
the pinned feature profile and depth 1000. Validation permits only reviewed
compiler, mutex, atomic-intrinsic and `HAVE_ISNAN` differences. It rejects
changed features, limits, source IDs and source archives.

Windows' amalgamation generator can produce an unknown-origin header comment.
The verifier accepts precisely that comment substitution while requiring every
other byte to match the pinned amalgamation. It records both source hashes and
the explicit equivalence reason; it does not equate changed engine code.

Frozen execution directories include native metadata, observer sources,
executables, Tcl runtime, managed workers and process-supervision helpers.
Historical macOS receipts keep their original binary pin. New host builds must
prove their own profile rather than reuse a macOS binary hash.

Linux's full WAL crash schedule also has an explicitly qualified ReadyToRun
worker profile. Precompiling the existing five worker assemblies avoids repeated
JIT startup in thousands of short-lived crash children. The independent image
verifier requires identical metadata apart from relocated addresses, method IL,
stack/locals/exception handlers, initialized fields and resources. Both the
actual compiled-image hash and original IL hash remain in the receipt. The
existing `PUMADB_M19_FROZEN_HARNESS` option selects this isolated worker together
with the unchanged Tcl/native helpers; it does not replace active workers or
the synchronous benchmark binaries. The complete FULL schedule passes all
2,970 assertions and 6,534 process positions within the original one-hour source
budget. Its original JIT timeout remains separate evidence; see the
[qualification record](m19-three-platform-qualification.md).
The retained precompilation recipe (`artifacts/m19-final/precompile-linux-crash-worker-v346.py`),
harness preparation (`artifacts/m19-final/prepare-linux-r2r-harness-v348.py`),
complete replay (`artifacts/m19-final/replay-linux-walcrash-v349.py`) and
independent verification (`artifacts/m19-final/qualify-linux-walcrash-v350.py`)
record the exact worker, framework references, native helpers and source inputs.
These are versioned qualification recipes; the ordinary JIT invocation does
not inherit their ReadyToRun profile.

On the qualification VM, run the complete large-WAL `walslow` source with the
existing `M19_SQL_SECONDS=60` worker setting, scoped to that source filter. Its
last doubling insert crosses the Tcl pipe 65,536 times; the ordinary ten-second
statement cap can interrupt it before the original WAL-size check. The full
one-hour source deadline, 65,536 final rows, every callback and all 3,722
assertions remain required. Both durability profiles and native controls pass
on unchanged binaries; the independent replay proof (`artifacts/m19-final/walslow-qualified-v378.json`)
retains both original failures and all 7,444 passing replacement owners.
The [parity README](../../tests/PumaDB.SqliteParityTests/README.md#original-tcl-harness-on-all-three-hosts)
includes the scoped command. This correctness setting does not affect benchmarks.

## Process and trace contracts

Windows runs use owned Job objects; POSIX runs use process groups. Controls
exercise descendant cleanup after launcher exit and count descendant memory.
Duplex Tcl/.NET pipes accept host input newlines and send LF protocol records.
The managed worker explicitly uses UTF-8 for redirected input and output.
Windows' console code page otherwise corrupts literal Unicode tokenizer
options, filenames and parameter names; escaped and literal JSON now agree.
Event IDs retain exact text even after Tcl caches a numeric representation,
including leading zeros and integers larger than the exact double range.

Abandoned writers use actual `TerminateProcess` on Windows and `SIGKILL` on
POSIX. Recovery checks inspect the persisted database and uncommitted WAL
frames. Windows receipts identify the actual termination method and status.

Tcl 8.6 labels SQLite test6.c's `exit(-1)` as an unknown signal on Windows.
An owned launcher records the child's real DWORD status, PID and creation
time. The creation time distinguishes a terminated child from an unrelated
process that later reuses its PID. Only
`0xffffffff` is translated to the schedule's status 255; ordinary success is
preserved and other failures are rejected. The unchanged native-original
scripts still run directly. Negative controls verify that unexpected exits
and reused receipts cannot pass as intentional cuts.

Trace comparison preserves raw SQL bytes and typed values. Only the owned
fixture directory is normalized, including Windows native, Tcl and escaped
spellings. Invalid UTF-8, NULs, different relative filenames and neighboring
directories remain distinguishable. Reviewed legacy reset comparisons now
verify the raw SQL-byte field before normalizing it.

Windows URI ownership checks use the same `/C:/` drive-path interpretation as
the actual VFS before checking the fixture boundary. The original URI still
goes to the public API. Complete `uri`/`e_uri` populations retain their original
Windows guards, with 56 NORMAL/FULL exclusions named separately. Ten focused
controls check absolute URI opens and reject escaped or outside-root paths.
The native API control disables `tclsqlite.c`'s filename translation, which
otherwise collapses the authority slashes before SQLite receives the URI.

The Win32 originals use the existing direct Tcl recorder. This keeps their
real mapping handles, optional native VFS choices and log reconfiguration
intact. The source scripts and goldens are unchanged. Native `win32shm`,
`win32lock`, `win32longpath`, and `win32nolock` pass 5, 128, 13 and 16 assertions
respectively in the initial host run; locking's iteration count depends on the
scheduler. `symlink2` reaches its original missing-privilege guard under SSH
and receives zero assertion credit in that run. The user-completed elevated v186
confirmation passes all thirteen original assertions and all four
native/managed NORMAL/FULL counterparts in both Release and Debug: five NUnit
owners per configuration. This receipt retains its actual v142 engine/v159
harness identity; later expression changes do not alter these host sources.
Both engines checkpoint the WAL seed before opening its alias, preserving the
original main-file starting state. The
[qualification record](m19-three-platform-qualification.md) links the exact
binaries, fixture sources and passing receipt. The elevated script changed no
system security settings.

Tcl 8.6 omits file information for some nested `ifcapable` and
`do_multiclient_test` bodies. The adapter locates the unique complete command
within its enclosing source frame, folding only Tcl backslash-newline
whitespace and mapping the offset back to physical source lines. Ambiguous or
missing matches are rejected. It does not substitute expected ledger lines.
Nested-helper controls retain the same locations on Tcl 8.5 and 8.6.

The original `date3` random-command generator also depends on Tcl's C `long`
width. On Windows, the test contract derives the exact narrowed integer from
the pinned original command and verifies both operands and the full SQL
template. The unchanged native and managed scripts must independently pass
their actual host goldens. This adapts command provenance without weakening
SQL-result checks.

## Defects found

The full corpus also caught three diagnostic/adapter regressions. Qualified
TEMP trigger names now fail before schema lookup or duplicate-name checks,
as in SQLite's `trigger.c`. The Tcl variable module temporarily removes and
restores the FTS grammar guard when reading a variable as an opaque SQL cell;
direct reads still enforce that guard. FTS5 now distinguishes an initial
NO_VTAB shadow-statement preparation failure (`SQLITE_CORRUPT`) from automatic
repreparation of a cached statement (`SQLITE_ERROR`). Failed initial prepares
are removed from the cache so retries and recovery after dropping the trigger
retain SQLite's behavior. These fixes pass focused native comparisons and the
three original scripts. Full-corpus confirmation remains open; paired final
v44 performance runs and their regression review are complete. Current-build
Windows and Ubuntu confirmation remains open.

The Linux fault lane exposed an unbounded retry when nonblocking `fcntl`
continually returned `EINTR`. Linux now follows SQLite `os_unix.c` lock-error
classification: nonblocking calls return once, while the connection's bounded
busy policy controls retries. `EINTR`, `ENOLCK`, `EBUSY` and `ETIMEDOUT` join
the existing busy cases; `EPERM` remains permission failure. Context-specific
lock/unlock and `fstat` I/O errors retain their actual errno. The fault lane
failed before the fix and passes afterward.

A separate harness bug cached native fault sources before validation finished.
Only successful native runs are cached now, so another durability parameter
cannot bypass a prior native failure.

The full corpus also exposed three engine issues:

- Error cleanup could replace a failed statement's diagnostic when a virtual
  table rolled back. The statement now restores its original diagnostic after
  cleanup, following the ordering of SQLite's `sqlite3VdbeTransferError` after
  halt. Both injected OOM and I/O errors retain their message and code.
- Valid deep `COLLATE` chains exhausted Windows' smaller thread stack. Binding
  now uses a small dedicated frame, and projection emission iterates through
  collation wrappers. Native-matched depth boundaries pass on dedicated 1 MiB
  threads in Debug and Release on all three hosts.
- Dropping an indexed column could report persistent-file corruption while
  validating the proposed schema. Only DROP COLUMN reparsing defers that index
  check to ALTER validation, preserving SQLite's SQL-error result and rollback.
  Ordinary persisted-schema loading keeps its corruption checks.

Existing FTS corruption contracts were recaptured where earlier validation
improvements changed the exact point or diagnostic of rejection. Every new
contract is backed by complete native and managed NORMAL/FULL traces. One
counter exception was retired because the engines now agree. The three-source
replay passes all 4,430 policy-parameterized cases; no arbitrary corruption
errors or omitted assertions are accepted. UTF-16 FTS callbacks now convert
their values to UTF-8 for Tcl transport while retaining the full SQL results.

Deployment validation additionally exposed a trimmed-build cleanup defect.
With the installed .NET 10.0.401 SDK, RID trimming of `PagePager.Dispose` folded
the Windows-only exception filter and removed nested `finally` handlers from
the resulting IL. The main database descriptor and its process lock survived
close; the ordinary JIT and NativeAOT smokes passed, but the trimmed smoke
reliably failed when reopening after incremental backup. The retained
before/after IL listings demonstrate the missing handlers independently of
timing. Resource release now lives in a separate method, preserving its order
and exception guarantees. The isolated trimmed smoke passes, and the platform
smoke additionally probes all 512 SQLite database lock bytes after the last
close, detecting shared-lock leaks that an ordinary reopen can miss.

## Historical validation checkpoints

The following checkpoints retain their original scope and status. Use the
[current qualification record](m19-three-platform-qualification.md) for final
platform status.

Evidence is under `artifacts/m19-final` locally and
`~/pumadb/artifacts/qualification/m19-final` on the two remote hosts. Interrupted
and failed exploratory receipts are retained separately from passing controls.

| Check | macOS | Windows | Ubuntu |
|---|---:|---:|---:|
| Expanded v2 harness controls | 191 pass | 189 pass, 2 POSIX skips | 191 pass |
| v3 source-line and host-population controls | 204 pass | 202 pass, 2 POSIX skips | 204 pass |
| v4 original-source owner controls | — | 25,479 pass, 46 exclusions | 25,481 pass, 44 exclusions |
| Expanded v29 harness/API controls | 257 pass | 255 pass, 2 POSIX skips | 257 pass |
| Complete URI schedules plus boundary controls, v32 | 348 pass | 292 pass, 56 original host guards | 348 pass |
| Python harness contracts | 235 pass | 235 pass | 235 pass |
| Engine suite, each Debug/Release, v31 | 5,153 pass | 5,118 pass | 5,156 pass |
| Current engine suite, each Debug/Release, v44 | 5,169 pass | 5,134 pass | 5,172 pass |
| Samples, each Debug/Release | 99 pass | 99 pass | 99 pass |
| Async, each Debug/Release | 72 pass | 72 pass | 72 pass |

The v34 macOS harness run adds eight URI adapter controls and passes all 265.
The table records distinct validation runs, not a single final frozen sweep.
The standard engine totals exclude explicit platform guards and three explicit
tests that are not part of the ordinary run. Final M19.14 reporting will
reconcile these independently from parity coverage.

Nine complete Windows source controls now pass independent trace admission:
`attach`, `date4`, `delete`, `insert`, `select1`, `select2`, `types3`, `update`
and `whereL`, totaling 25,523 original assertions. Linux passes the same complete
sources with 25,525 assertions. The two-case difference is precisely the Unix
permission branch in `attach`. Existing explicit feature
exclusions remain separate from passing managed assertions. Linux repeats the
same controls with its original expanded `date4` libc-format branch.

Windows uses Tcl's `wideInt` branch for exactly two `types3` cases because its
C `long` is 32 bits. Both original source locations and commands remain pinned.
The separate `storage-windows-contracts.json` pins every additional Windows
fixture edit: native pathname limits, LF bytes in the invalid-journal fixture,
rows from applicable `shared6` setup, directory-sync counts and crash-helper
executable aliases. Complete Windows populations are checked against the
portable ledger with only the explicitly reviewed original host guards removed.
Host qualification supplements cannot overwrite that portable ledger.

The preliminary five macOS full-duration soaks passed: native Release and managed
NORMAL/FULL in Debug and Release. Each ran at least one hour with actual
per-child resource checks. Fresh assertion counts are 28,375,295 native;
5,213,884/5,114,208 managed Release; and 4,110,947/4,110,947 managed Debug.

All thirteen preliminary macOS Release campaign/companion owners also passed.
The preliminary Debug run was superseded when final fixes changed the worker.
These preliminary runs do not substitute for qualification of the final fixes.

The v34 qualification snapshot pins 6,011 source/documentation inputs and the
host's native references. Its parent archive and subsequent five-file update
are retained. Redundant copied historical benchmark reports are omitted from
the execution tree; their originals and archive remain available. Remote
checkouts sit below older Git working trees, so enclosing Git HEAD values are
explicitly not treated as identifiers of the exported source. File hashes
identify the actual inputs. Candidate v37 retains those 6,011 inputs with a
separately hashed two-file update for pager cleanup and its deployment smoke.
Partial v34 runs were explicitly stopped with their owned process trees and
retained as partial evidence; they receive no full-run pass credit. Qualification
subsequently found three additional diagnostic/adapter failures in v37. The
corrected v44 snapshot pins 6,015 source/documentation inputs and is now being
qualified. Completed earlier checks remain observations of their own snapshots.

All runs are disk guarded above the required 20% free-space reserve. The
dedicated Ubuntu VM was increased from 16 to 32 GiB RAM before final paired
qualification; pre-fix and final performance runs must use that same setting.
M19.14 still requires the full applicable corpus and final execution
reconciliation. The [current qualification record](m19-three-platform-qualification.md)
supersedes the preliminary status above: v44 standard/package/AOT checks pass
on all three hosts, and matched performance qualification is complete. Full
corpus qualification remains in progress. Historical v37 soak and companion passes do not qualify the changed
engine. The full corpus gates remain open until exact discovery-to-execution
joins and the applicable current-host supplements pass.

The v60 harness restricts physical-line recovery to direct capability and
multi-client helper calls. Transforming outer helpers retain their enclosing
source location, matching the original `fts5multiclient.test` ledger. The
focused originals and helper controls pass 216 owners with two existing
exclusions per configuration on macOS and Windows; the broader focused set
passes 217 with four exclusions. Production engine bytes remain v44.

The v62 correction also resolves identical assertions in both branches of an
`ifcapable` call using the actual helper frame and literal body. It preserves
the public ownership lease while exposing the inactive fault fixture's built-in
tokenizer to the expression parser. This removes quadratic work from the
200,000-term depth control without bypassing active fault injection. The original
`rowid.test`, both `fts3expr.test` durability schedules and new resource controls
pass in Debug and Release on all three hosts: 262 passed and two existing
exclusions per configuration. The source-frame set passes 216 with two exclusions.
The new regression adds exactly one discovered owner, for 867,528 total; final
inventory reconciliation and complete-corpus coverage remain separate gates.

Two v64 controls bring the discovered population to **867,530**. They cover
the exact Tcl representation change for `fts4langid`'s literal language ID and
compiler-dependent BM25 accumulation in `fts5ag`. The latter validates every
complete ordering against fused or separate evaluation of the original formula
for the pinned corpus, then compares all callback values exactly. Original
rank-versus-BM25 assertions remain unchanged. Both configurations on all three
hosts pass all 729 focused owners without exclusions. These are harness changes only.

The later corruption correction recognizes SQLite's precise missing-content
`SQLITE_CORRUPT_VTAB` diagnostic for the deliberately corrupted `fts5corrupt4`
index. Its scope is restricted to the original table and rowids outside its four
unchanged content rows; all original mutation/query identities remain required.
The complete corruption suites plus the expanded negative control pass 7,863
checks in both configurations on all three hosts.
The large `fts3an` prefix-boundary fixture also receives a sixty-second statement
budget within its unchanged six-hundred-second source limit, preserving all
131,072 rows. All forty owners pass in both configurations on all three hosts.

The v72 correction also follows nested literal Tcl loops inside `ifcapable`
without changing the source anchor of transforming helpers. It resolves all
seventy `capi3e` location mismatches found by the Ubuntu full run. The expanded
source group passes 576 owners with four existing exclusions in Release and
Debug on all three hosts.

`fts4merge3` exposed mismatched test lock geometry: native `tester.tcl` moves
the pending-byte page to 64 KiB, whereas the managed mixed writer uses the
production 1 GiB offset. Windows mandatory locks then made native checkpoints
retry writes into that relocated lock range. Both modern connections now use
production geometry. The modern physical-size window moves from 1284–1325 to
1283–1324 pages because the relocated reserved page disappears; its width is
unchanged. The independent native original retains its 1284–1286 golden and
original geometry. Both full WAL schedules pass strict native/managed trace
comparison with the existing exact counter contracts. All 69 focused NUnit
owners pass in Release and Debug on all three hosts.

Native allocator positions in `fts3expr3` also differ by host. The complete
original executes every position to the helper's natural `nfail==0` termination.
Validation requires both contiguous fault sequences, their exact original
success goldens and all 329 ordinary assertion identities. It no longer equates
the Windows count with the historical macOS capture. Negative controls reject
missing positions, profiles or ordinary assertions and altered commands/goldens.
Two new controls bring current discovery to **867,532** owners; the five additions
since the frozen full-batch plan receive explicit focused execution credit.

The v74 mapper also preserves the raw physical command text at each nested
descent, avoiding accumulated line drift after continued golden lists in
`trigger2` and `without_rowid4`. The full trigger/shell group passes 275 owners
in both configurations on all three hosts. Original Windows CLI guards are
checked separately from the 38 retained shell SQL owners, which all execute.

The Windows Tcl worker uses an explicit 8 MiB thread to run the unchanged
depth-1000 trigger cases. Production trigger execution still uses managed call
frames and can report excessive nesting sooner on a smaller caller stack.
This is a documented resource limitation, not an engine change; replacing those
frames with an explicit heap stack remains future work. Existing constrained-stack
engine controls still require a safe error and preserved transaction state.

That same worker also passes the full `shared.test` source in Release and Debug
after the old Debug worker exhausted its 1.5 MiB main stack during the original
100-nested-cursor callback schedule. All 416 paired owners pass; independent
verification preserves both complete cursor/handle loops and clean closure.
The v135 correction evidence (`artifacts/m19-final/windows-v135-correction-evidence/received-sha256.json`)
uses unchanged source v129 and production v44. It qualifies the test worker's
explicit stack budget, without claiming arbitrary callback depth on a smaller
public caller stack.

The native `trans.test` population is 328 on POSIX and 252 on Windows because
the original explicitly guards 76 sync/fullfsync assertions with `platform==unix`.
Validation requires the exact identity set on either host. All 246 retained SQL
cases still have both WAL owners, and the independent original still executes
its six section-8 crash assertions. One new negative population control and the
shell-guard control bring v84 discovery to 867,534 owners on all three hosts. The scoped
transaction source budget is 600 seconds; the Windows 120-second timeout remains
preserved. The v78 complete schedule passes both configurations on macOS and
Windows and Release on Ubuntu. Ubuntu Debug hits the separate ten-second
SQL-call budget in iterations 39–40. The v84 correction permits sixty seconds
for calls from this full-size fixture while retaining all forty iterations,
37,849 final rows, checksum assertions, and the 600-second source deadline.
The complete corrected group passes all 597 owners in Release and Debug on
all three hosts; the failed trial receives no passing credit.

The v87 native trace observer removes repeated full-batch prefix scanning in
the six speed companions. Per-call state retains a validated statement boundary
and the last statement match, uses the original search as a fallback, and is
discarded at SQL-call completion. Eight focused controls pass in Release and
Debug on all three platforms, comparing complete observations across nested
callbacks, SQL quoting, trigger bodies, errors and repeated statements. The
new control brings discovery to 867,535 owners. An 8,000-statement probe is
5.20× faster with all 8,028 trace events identical; this measures harness
overhead, not engine throughput. Full confirmation of all thirteen companion
owners passes both macOS and Ubuntu configurations; Windows confirmation remains
in progress. Production binaries and
the established 448 performance results are unchanged.

The v89 corruption contracts retain two managed behavior differences exposed
by the full corpus: `corruptG` reports an exact malformed-record integrity row,
and `corruptN` rejects a write through duplicate index roots while preserving
all original rows, change counters and autocommit. SQLite's unchanged originals
and native goldens remain independent. All 22 original assertions and commands
remain owned, with no exclusion; only the two corresponding managed goldens
change in each WAL mode. The 45-owner corrected group passes Release and Debug
on all three hosts. See the
[qualification record](m19-three-platform-qualification.md) for the exact
contract boundary and retained failed trials.

The v90/v91 storage correction retains exact sector-protected WAL counts for
`e_walauto` and `mmap1`, and decodes `malloc3`'s numeric cleanup zero without
relaxing its zero-owner assertion. The 254 focused owners pass both configurations
on all three platforms. Windows native mmap counters have eight narrowly scoped
host goldens, following the original source's Windows mapping distinction;
all five complete source profiles pass. Portable SQL and managed counters are
unchanged by that host correction. The additional `superlock`/`walckptnoop`
physical counts retain 170 WAL owners and pass both configurations on macOS
and Ubuntu with v92.

The Windows superlock replay found a mismatch between the native helper's
64 KiB main-file lock range and the managed engine's production 1 GiB range.
The helper's final close could consequently acquire EXCLUSIVE and checkpoint
behind the still-open managed connection. The v93 runner aligns only that
Puma fixture's external helper with the managed range, retaining independent
native-original geometry. Its new regression checks blocking, lifetime,
header invalidation and recovery across both engines and WAL policies.
The complete 171-owner group passes Release and Debug on all three hosts,
with matching discovery, independent provenance and all 238 Python controls. The failed Windows trial and its exact
seven SQL diagnostics remain preserved. No production code or 448-scenario
performance input changes.

The v95 resource-fault correction restores the original close-before-restore
step in four WAL recovery preparations, which Windows requires before deleting
the fixture database. It also preserves the actual unchanged native TEMP-trigger
outcome: zero errors on Windows, exactly two reviewed allocator-dependent
count errors on POSIX. The allocation-neutral control still must pass on every
host. Complete Release/Debug replays and all 239 Python controls pass on all
three platforms. Every retained source block,
payload and ordinary SQL golden remains unchanged; see the
[qualification record](m19-three-platform-qualification.md) for the full captures.

The v98/v99 corrections update three physical WAL fixtures whose goldens
predate the existing sector-neighbor recovery protection. `walhook` retains
its original checkpoint and callback assertions; `waliter` retains every
leaf image and update; `walvfs` retains all fault, interruption and read-mark
checks. Its size-limit expectation now preserves the live recovery prefix,
as both engines require. All 114 affected owners pass complete source replays
in Release and Debug on macOS, Windows and Ubuntu. Native goldens and production
binaries remain unchanged; these are fixture corrections, not engine fixes.

The unchanged `fts3rnd` randomized FTS workload exceeded its 600-second
whole-source budget on Ubuntu. Full event inspection found no failed assertion
before either timeout. Its v104 owner now uses the existing 3,600-second stress
lane; all original SQL, random trials, fault blocks and exclusions remain
unchanged. Complete Release/Debug replays and all 239 Python controls pass on
all three hosts. Ubuntu's exact completed 5,039-owner batch is reconciled with
the two passing full-source replacements. The interrupted runs retain their
original status and receive no coverage credit; see the
[qualification record](m19-three-platform-qualification.md).

The public fuzzy-fault qualifier now pins the engine actually loaded from the
worker output directory. It regenerates every candidate through the original
Tcl generator and checks the entire acceptance sequence before joining all
120 accepted inputs to their 240 persistent/transient fault blocks. SQL
randomness can legitimately change which seeded candidates succeed, as a
2,000-run native probe confirmed. The historical 120 canonical inputs remain
separately owned; SQL bytes, acceptance results, fault positions and terminal
completion remain strict. No original source or engine behavior was changed.

The original `fts5secure6` secure delete crosses the Tcl/worker pipe at every
VM progress step. Its v117 test owner allows sixty seconds for this statement
on slower hosts, retaining the unchanged 600-second source deadline, all 1,000
rows and every callback. All 38 NORMAL/FULL owners and both public fuzzy-fault
owners pass Release and Debug on all three platforms. The current v117 harness
also passes all 245 Python controls on each host; discovery remains 867,537
owners per configuration.

The historical v129 macOS census accounts for all 867,537 owners in each configuration:
866,456 passed and 1,081 explicit exclusions, with no missing or unresolved
owner. Its 507 historical failures per configuration remain recorded alongside
strictly verified complete-source replacements. The
[qualification record](m19-three-platform-qualification.md) links both final
censuses and the independently verified archive. Windows and Ubuntu still
require their complete execution joins.

The macOS replacement uses smaller exact-owner batches after two disk-guard
interruptions. Completed batches retain complete TRX results; closed successful
traces can be archived locally with full decompressed SHA-256 verification.
Linux's portable corpus uses the same approach after all twelve isolated
large-file owners passed. The POSIX disk guard now also terminates descendants
that create separate sessions, with a real child/grandchild control.

Later Windows storage checks distinguish unavailable original Unix helpers
from their portable WAL counterparts. The native `lock5`/`unixexcl` guards and
legacy native thread/mapping guards must return exactly zero assertions; all
managed SQL, thread operations and mapping geometry remain required. `nolock`
copies the actual main file and WAL while the writer is active, excluding its
locked SHM file. `sync` setup goldens account for the three Unix directory syncs
absent on Windows. Subsequent commit counters, rows and integrity checks are
unchanged. `vtab2` matches the complete original host's Tcl environment, and
`wal-23.4` retains its exact recovery frame count with the host path separator.
All 1,442 affected owners pass in each Windows configuration.

The Windows `walbig` helper replaces only the raw marker write in SQLite's
`fake_big_file`: `FSCTL_SET_SPARSE` makes the 5,000 MiB fixture sparse, with the
original seed, zero-filled gap and all fourteen marker bytes verified before
continuing. Every SQL and index assertion in the original source still runs.
All eight owners pass Release and Debug on macOS and Windows. Linux retains
the original POSIX helper.

Linux's default native build excludes the optional `unix-flock` VFS. The v129
population check follows the original guarded branch: 23 native original
assertions and all 30 portable WAL assertions per backend/policy. Negative
controls reject missing modern cases and extra or missing original identities.
The Linux full-size index fixture receives a 600-second source allowance,
preserving all 100,000 individual inserts and complete typed comparisons.
Current v129 discovery remains 867,537; its 251 Python controls pass on all
three hosts. Ubuntu passes all 1,452 affected owners per configuration, with
all 110 original/native and modern source traces independently verified.
Its remaining full-corpus batches are still required. The v129
macOS full census is complete in both configurations with unchanged totals.

A subsequent Ubuntu pager-fault replay exposed a production prepare-ownership
leak; v142 moves read cleanup before statement publication. Eight new regressions
demonstrate the failure on the old code and the corrected ownership behavior.
Windows native Tcl builds now define `TCL_THREADS` explicitly so upstream test
helper mutexes are active, with compile-time and runtime checks. Live WAL
inspection in the abandoned-writer test now shares the anchor's writable file
handle. Current source replays and timing confirmation are tracked in the
[qualification record](m19-three-platform-qualification.md); the preceding v44
corpus and timing results remain identified as historical observations.
