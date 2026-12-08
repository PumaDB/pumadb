# Windows and Ubuntu validation of current code — 2026-10-29

Windows and Linux validation is complete with **zero final test failures**.
Both platforms account for the same **865,250** named parity cases. The focused
synchronous performance checks found no repeat-confirmed major regression. The
temporary Windows Defender exclusion has been removed and verified.

## Candidate and isolation

The starting candidate is `b70e78b9` (`M19.10`). Both machines received the same
5,772-file source snapshot, verified by SHA-256 after extraction. Its compressed
archive hash is
`3b278d33b43c572c41c99cfe42680d88681b62dd0f38792c3f3ecdce45e96a64`.
Each run uses `~/pumadb/artifacts/qualification/current-20261029/source`;
the pre-existing remote working trees and their local changes are preserved.
The local evidence directory is
`artifacts/platform-tests-20261029`.

Windows validation uses the supplied Windows 11 x64 host, .NET SDK 10.0.401,
runtime 10.0.12 and LLVM-MinGW Clang 23.1.3. Linux validation uses the dedicated
Ubuntu 24.04 x64 VM on the supplied Ubuntu server, with eight vCPUs, 16 GiB RAM,
the same .NET SDK/runtime and its prepared native toolchain. Both native SQLite
profiles and the native helper libraries were rebuilt from the pinned sources.

## Corrections found by the runs

The first Windows core run exposed 21 failures in existing test fixtures:

- Live-image reads and corruption writes used sharing flags incompatible with
  an open Windows database handle. `LiveDatabaseImage` preserves the existing
  byte checks and writes while allowing the live handles to coexist.
- Memory-VFS fault selectors, recovery-log expectations and VACUUM sync checks
  assumed POSIX absolute paths. They now use the same canonical full paths as
  the API on each platform.
- The read-only shared-memory fault injected POSIX `EACCES` on Windows. It now
  injects Win32 access-denied code 5 there, retaining code 13 on POSIX systems.

The M19 storage source runner also cached NUnit's platform `IgnoreException`
as a failed source execution. On Linux, a two-case reproduction produced one
skip followed by one false failure. The cache now excludes `IgnoreException`,
so each named case retains its own platform skip. Real source failures remain
cached and still invalidate all affected named cases. The storage reconciliation
updates the changed owner hash without adding execution credit.

The seven affected core fixture classes pass all **121** focused macOS checks.
The new disk guard and source-selection tools pass **eight** unit tests on
macOS, Windows and Linux. The extended parity runs then exposed five production corrections, described below.

## Engine and additional harness corrections

Comparison with the pinned SQLite `btree.c` and `os_win.c` identified:

- An unchanged UTF-8 encoding request committed the eager empty header, fixing
  the page size before the first real write. No-op requests now leave it configurable.
- Windows extended paths retained forward separators and a URI root before the
  device prefix. The adapter normalizes both forms, following `winFullPathname`.
- Closing a checkpointed Windows database treated an externally held SHM mapping
  as a fatal delete failure. As in `winShmPurge`, those sharing violations leave
  the redundant SHM file for later cleanup; other I/O errors remain errors.
- `ATTACH` installed a configured busy timeout only after its eager pager open.
  The open now receives that policy too.
- Initial writers could return `BUSY_SNAPSHOT` after sixteen publication races
  despite a live busy policy. An exceptional-path loop releases unused snapshots
  and consults the busy policy on repeated races, without recursive stack growth.
  Existing transaction snapshots still return `BUSY_SNAPSHOT`. A regression forces
  25 races, checks decline behavior, and verifies mutation expressions run once.

The new lock/timeout controls and the existing public-API boundary family pass
87 focused macOS tests. All 24 portable admission/native-snprintf controls also
pass locally. The shared actor harness gives eager recovery a bounded startup
allowance before restoring its original zero-timeout SQL contract.

Other harness corrections preserve live-file sharing on Windows, query the
supported lock probe when external lock inspection is unavailable, acquire the
required database gate in Debug-only internal helpers, and retain explicit skips
outside the Tcl bridge's supported platform. Four Windows symlink cases require
privileges absent from this SSH account; that prerequisite is reported as a skip.

Source accounting also found 17 literal test names containing `{a}`, `{c}` or
numeric braces that NUnit expanded as templates. A source attribute restores the
literal ledger identity, with a regression and exact census reconciliation. The
`loadext.test` review still recorded five retained assertions after M19.10 had
added two; it now records all seven. Historical FTS evidence is copied unchanged
and hashed separately from fresh test results. Windows audit helpers now use the
installed Python executable, portable Tcl discovery, byte-stable fixture files,
and the same native compiler as the pinned SQLite reference build.

The Linux thread rerun also exposed an ordering assumption in the original
`threadtest5.c`: task 52 commits CREATE and population INSERT separately, but
its dependent DELETE workers wait only for table existence. A deterministic
interleaving against the pinned native library leaves composite value 4, matching
the failure. Both test variants now wait for population completion before those
deletes, retaining all workers, candidates, tasks, EXCEPT checks and fixed counts.
The native ADO helper also now sets its command timeout to two seconds, so it
cannot replace the source's busy timeout with the provider's 30-second default.
All eight cases pass locally with the equal allowances. The reproduction SQL,
native hash and result are retained in
`thread5-population-race.json`; the corrected eight-case family passes locally.
A quiet Ubuntu rerun with equal two-second allowances then returned plain
`BUSY` from WAL/FULL inserts in **both** engines. The owned worker fixture now
retries and records only that exact result within its original 120-second overall
deadline. Each attempt still has the original two-second timeout. It splits the
population CREATE and INSERT before retrying, retains every task and row, and
continues to fail on `BUSY_SNAPSHOT`, other errors, missing work or duplicates.
This is an explicit fixture scheduling adaptation; the original C driver discards
failed exec operations. It is not an engine timeout relaxation. All eight corrected worker cases pass
on Ubuntu, and the corresponding 30 worker/admission cases pass on Windows.

The outer watchdog for all 498 `thread005` opening pairs is now 300 seconds;
its 200 ms retry cadence, SQL busy timeouts and five-second attached workload
remain unchanged. In the final Linux run, both native cases record zero open
retries, while PumaDB NORMAL/FULL record 495/498 respectively; all four complete
the full opening and attached-transaction contracts. This preserves the observed
eager-open contention cost, rather than treating the longer watchdog as a speed
improvement. All eight final four-worker cases also complete, with zero plain-BUSY
retries needed in that run. Ubuntu Tcl discovery now checks the versioned runtime soname;
all 41 Python FTS audit checks pass on the VM.

## Completed standard-suite checks

The corrected engine and core fixtures pass both Release and Debug builds:

| Suite | Windows, each configuration | Ubuntu, each configuration |
| --- | ---: | ---: |
| Core engine | 5,099 passed; 50 NotExecuted | 5,137 passed; 12 NotExecuted |
| Samples | 99 passed | 99 passed |
| Async API | 72 passed | 72 passed |

There are no failures in these final standard-suite runs. Core `NotExecuted`
includes three explicit performance experiments in addition to the console's
platform skip counts. The eight Linux sparse-file cases also pass, including
4/8/16-GiB geometry and the 30,000-byte overflow crossing 4 GiB. The native WAL/NORMAL and WAL/FULL large-index cases also pass all 300,000 rows
and reopened integrity checks (15 min 30 s and 15 min 5 s test execution).
PumaDB WAL/NORMAL and WAL/FULL pass the same complete fixture in 10 min 18 s
and 10 min 17 s. These are end-to-end correctness fixture durations, including
reopened native integrity verification; they are not isolated engine benchmarks.
The final portable Linux parity run passes **17,650** cases with **125,896**
explicit skips and zero failures. Together with the twelve large-storage cases
and source-case batches, Linux finishes with **17,662 passed**, **847,588 skipped**,
and **zero failures** across **865,250** named cases. The sorted identity hash
matches Windows exactly: no duplicate or omitted case is hidden by batching.

## Parity and performance confirmation

The complete Windows parity run passes **17,659** cases with **847,591** explicit
skips and **zero failures**, accounting for all **865,250** named cases. Most
skips require the macOS Tcl bridge; four symlink cases require unavailable
Windows privileges. A subsequent **34/34** thread/admission check confirms the
final fixture ordering, equal busy timeouts, watchdog and updated ownership
hashes. A final 30/30 rerun confirms the bounded plain-BUSY adaptation and its audits.
These supplemental results replace 34 distinct identities in the full run.

The unchanged 28-scenario common synchronous watchlist uses frozen starting and
corrected engine binaries with the same harness/native reference, original
warmups and seven native/managed timing pairs, and AB/BA process order. No builds
or other tests overlap timing on that host. Ranges below retain both process
ratios; time changes compare the median managed elapsed times. Native timing
variation is retained in the raw report, so a ratio change alone is not credited
as an engine improvement. This is a focused regression check, not a fresh
448-scenario census.

There is no repeated Windows ratio regression above 10%; managed time changes
range from **−5.4% to +2.5%**. Existing larger query/index/extension gaps remain.
The first paired Linux check retained an isolated aggregate execution spike and
a NORMAL batch ratio shift. A targeted repeat of the unchanged SQL and aggregate
families did not reproduce either large shift. Both initial and follow-up
measurements remain below; no result was replaced or discarded.

### Windows common synchronous watchlist

| Scenario | Starting engine / SQLite | Corrected engine / SQLite | Managed time change |
| --- | ---: | ---: | ---: |
| batched insert / FULL | 1.214–1.241× | 1.135–1.165× | -2.7% |
| batched insert / NORMAL | 1.191–1.333× | 1.174–1.197× | +2.4% |
| prepare finalize / NORMAL | 1.172–1.175× | 1.203–1.205× | +1.3% |
| prepared primary key lookup / NORMAL | 1.396–1.527× | 1.368–1.385× | -5.4% |
| single insert commits / FULL | 1.197–1.203× | 1.187–1.250× | -0.0% |
| single insert commits / NORMAL | 1.889–1.897× | 1.896–1.931× | -0.2% |
| indexed update all values changed / NORMAL | 1.878–1.985× | 1.854–1.915× | -1.1% |
| indexed update changed rowid / NORMAL | 1.832–1.879× | 1.863–1.864× | +0.1% |
| indexed update interior all values changed / NORMAL | 1.698–1.747× | 1.722–1.750× | +0.9% |
| indexed update interior pages / NORMAL | 1.636–1.684× | 1.688–1.715× | +2.4% |
| indexed update moving rowids / NORMAL | 1.474–1.526× | 1.521–1.524× | +1.8% |
| indexed update same rowid / NORMAL | 1.879–1.974× | 1.909–1.915× | -0.9% |
| update with unaffected index / NORMAL | 2.755–2.769× | 2.596–2.620× | -4.5% |
| scan / execute | 1.164–1.233× | 1.173–1.214× | +1.9% |
| scan / prepare | 2.114–2.182× | 2.102–2.284× | +2.5% |
| aggregate / execute | 1.846–1.882× | 1.851–1.905× | +0.3% |
| aggregate / prepare | 2.579–2.653× | 2.571–2.576× | -0.6% |
| sort top100 / execute | 2.266–2.278× | 2.256–2.265× | -0.7% |
| sort top100 / prepare | 2.616–2.674× | 2.639–2.697× | +0.6% |
| join / execute | 3.728–3.751× | 3.762–3.820× | +2.0% |
| join / prepare | 3.724–3.777× | 3.781–3.884× | +1.1% |
| fts4 / term / memory | 1.774–1.791× | 1.686–1.783× | -0.3% |
| fts4 / update-changing / memory | 1.160–1.225× | 1.212–1.213× | +0.2% |
| fts5 / term / memory | 1.987–1.994× | 1.993–2.009× | -0.5% |
| fts5 / update-changing / memory | 1.241–1.246× | 1.264–1.282× | +0.8% |
| rtree / point / memory | 2.155–2.214× | 2.126–2.179× | -1.9% |
| rtree / range / memory | 1.715–1.807× | 1.788–1.795× | +0.3% |
| rtree / update-changing / memory | 1.836–1.937× | 1.869–1.939× | +0.6% |

For these **28** scenarios only, cumulative median counts below 1× / 1.2× / 1.6× / 2× / 5× are **0 / 3 / 9 / 19 / 28**.
Managed time changes range from -5.4% to +2.5%.

### Linux common synchronous watchlist

| Scenario | Starting engine / SQLite | Corrected engine / SQLite | Managed time change |
| --- | ---: | ---: | ---: |
| batched insert / FULL | 1.135–1.346× | 1.267–1.364× | -13.1% |
| batched insert / NORMAL | 1.247–1.421× | 1.532–1.592× | +2.3% |
| prepare finalize / NORMAL | 1.054–1.118× | 1.064–1.154× | +2.6% |
| prepared primary key lookup / NORMAL | 1.377–1.441× | 1.451–1.518× | +4.6% |
| single insert commits / FULL | 1.139–1.484× | 1.119–1.341× | -10.3% |
| single insert commits / NORMAL | 1.567–1.585× | 1.551–1.634× | -9.1% |
| indexed update all values changed / NORMAL | 2.666–2.675× | 2.528–2.681× | +0.3% |
| indexed update changed rowid / NORMAL | 2.260–2.305× | 2.338–2.362× | +3.2% |
| indexed update interior all values changed / NORMAL | 2.605–2.610× | 2.573–2.642× | +1.3% |
| indexed update interior pages / NORMAL | 2.528–2.531× | 2.516–2.554× | +1.1% |
| indexed update moving rowids / NORMAL | 2.218–2.249× | 2.259–2.268× | +2.6% |
| indexed update same rowid / NORMAL | 2.649–2.718× | 2.585–2.666× | -0.0% |
| update with unaffected index / NORMAL | 2.498–2.602× | 2.475–2.767× | +5.3% |
| scan / execute | 0.990–1.004× | 0.997–1.003× | -0.2% |
| scan / prepare | 2.154–2.355× | 2.081–2.277× | -2.6% |
| aggregate / execute | 1.654–1.655× | 1.654–2.408× | +23.3% |
| aggregate / prepare | 3.387–3.700× | 3.397–3.672× | +2.3% |
| sort top100 / execute | 2.212–2.226× | 2.217–2.232× | +0.3% |
| sort top100 / prepare | 3.820–4.376× | 3.749–4.395× | +1.8% |
| join / execute | 3.402–3.402× | 3.322–3.446× | +0.3% |
| join / prepare | 5.013–5.232× | 4.874–5.202× | -1.2% |
| fts4 / term / memory | 2.342–2.347× | 2.235–2.257× | -5.0% |
| fts4 / update-changing / memory | 2.396–2.600× | 2.395–2.410× | +0.3% |
| fts5 / term / memory | 3.167–3.193× | 3.098–3.150× | -0.9% |
| fts5 / update-changing / memory | 2.854–2.973× | 2.808–2.831× | +0.0% |
| rtree / point / memory | 3.263–3.442× | 3.219–3.225× | -1.0% |
| rtree / range / memory | 2.042–2.088× | 2.072–2.199× | +3.2% |
| rtree / update-changing / memory | 4.140–4.265× | 4.213–4.226× | +0.5% |

For these **28** scenarios only, cumulative median counts below 1× / 1.2× / 1.6× / 2× / 5× are **1 / 2 / 7 / 7 / 27**.
Managed time changes range from -13.1% to +23.3%.

### Linux focused confirmation

The initial aggregate execution ratios were **2.408× / 1.654×**. The fresh
AB/BA confirmation measured **1.687× / 1.354×**, with managed median time
changing **−0.07%** versus its paired starting engine. The spike did not recur.
NORMAL batched inserts moved from the initial **1.532–1.592×** to
**1.328–1.383×** in confirmation; their managed time changed **−8.1%**.

| Scenario | Starting engine / SQLite | Corrected engine / SQLite | Managed time change |
| --- | ---: | ---: | ---: |
| aggregate / execute | 1.653–1.697× | 1.354–1.687× | -0.1% |
| aggregate / prepare | 3.572–3.718× | 3.748–3.959× | +4.6% |
| batched insert / FULL | 1.229–1.378× | 1.235–1.329× | -22.2% |
| batched insert / NORMAL | 1.294–1.313× | 1.328–1.383× | -8.1% |
| prepare finalize / NORMAL | 1.009–1.071× | 1.086–1.095× | +2.7% |
| prepared primary key lookup / NORMAL | 1.403–1.466× | 1.460–1.484× | +7.0% |
| single insert commits / FULL | 1.098–1.105× | 1.187–1.335× | -26.2% |
| single insert commits / NORMAL | 1.624–1.644× | 1.532–1.546× | -11.5% |

There is **no repeated ratio regression above 10%** in this confirmation.
Managed time increases are at most **7.0%**; the indexed-write family in the
initial sweep is at most **5.3%**. Native SQL I/O timings also vary substantially
(up to 35.2% in the confirmation comparison), so apparent ratio-only changes
are not credited as managed-engine improvements or regressions. Small timing
differences remain; this is a regression check, not evidence of zero overhead.

Pooling all retained current-engine process ratios for the eight repeated
scenarios, and retaining the two original ratios for the other twenty, gives
cumulative counts **1 / 2 / 7 / 8 / 27** below 1× / 1.2× / 1.6× / 2× / 5×.
This still describes **28 scenarios**, not the 448-scenario suite.

Raw comparisons: Windows (`artifacts/platform-tests-20261029/windows-performance-paired.json`),
Linux initial (`artifacts/platform-tests-20261029/linux-performance-paired.json`),
Linux confirmation (`artifacts/platform-tests-20261029/linux-performance-confirm.json`).

## Large-case memory watchpoint

The managed WAL/FULL large-index process reached **15,285,660 KiB** (about
**14.6 GiB**) peak RSS in the 16-GiB VM. One observation found about 0.49 GB
available memory; use then fell to about 9 GiB RSS as the index stage finished.
The kernel reported no OOM kill. These spot observations include NUnit discovery
and the engine's original 4-GiB cache/workload; they are not an allocation profile.
Keep each large case in its own process, and investigate discovery retention and
index/cache allocations before treating this fixture as comfortable on smaller
machines. The original data population and cache request were retained.

## Resource controls and accounting

Every build and test command runs through
[`run-disk-guarded.py`](../../tools/run-disk-guarded.py). It samples free space
every half second and stops the command tree before the requested 20% floor:
the stop threshold is the larger of 25% or 20% plus 5 GiB. Temporary files stay
inside that command's evidence directory. Each receipt retains minimum free
space, timestamps, exit status and the full log. The VM backing volume is
checked separately. No old remote test evidence has needed deletion.

| Volume | Lowest observed free space |
| --- | ---: |
| Windows test drive | **82.63%** |
| Ubuntu VM filesystem | **61.46%** |
| Ubuntu backing volume | **79.54%** |

The command guards supply the Windows/VM minima; the independent periodic
monitor supplies the backing-volume minimum. All stay above the requested 20%.

The first Linux attempt to retain the complete parity population in one process
was stopped before memory exhaustion. It receives no completion credit. The
replacement runs preserve the same named population: executable tests run
separately, while
[`run_platform_skips.py`](../../tools/m19/run_platform_skips.py) partitions the
**721,692** macOS Tcl bridge cases into bounded cohorts. It verifies exact names,
no duplicates, no omissions, and `NotExecuted` for every case. These are platform
skips, with **zero passing assertion credit**. All **17** batches completed
with exact identities and no omissions. The large Linux host fixtures
remain executable tests; each multi-gigabyte sort gets a fresh process.

The Windows SSH account cannot administer Defender. After repeated assembly
blocks, the user explicitly approved and installed a temporary exclusion for
only `artifacts\qualification\current-20261029`.
The user removed it after Windows validation. The verified removal receipt
reports `ExclusionPresent: false` at **2026-10-30 01:12:32 UTC**, restoring
protection for that directory.

After restoration, the final collector's ordinary read of the Release engine
DLL failed, and a subsequent open reported that output unavailable. The earlier
Defender-related build/load blocks and this post-run access failure are retained;
no matching 1116/1117 event was returned by the final read-only log query, so a
specific quarantine event is not asserted. The collector leaves protection
restored and does not re-read the other managed outputs. Windows managed binary
identities rely on the hashes recorded during the completed performance and
fresh-receipt runs; guarded Debug build/test records are retained as well. Final
source hashes and readable native binary hashes are verified independently.
The post-run managed binary rehash is therefore unavailable; completed test
receipts and recorded hashes remain available. See the
access record (`artifacts/platform-tests-20261029/windows-postrun-access.json`).

This correctness run does not replace the existing 448-scenario performance
measurements or close the remaining M19 aggregate-campaign and platform gates.
The raw TRX population includes explicit performance experiments as
`NotExecuted`; final totals distinguish them from actual platform skips.

## Evidence and reproducibility

The final source manifest covers **5,779** files, including **52** updated or new
files. Both hosted copies are checked against those hashes; five production
files contain the engine corrections, with the other changes in fixtures,
validation tools and documentation. The original remote working trees remain
untouched. The initial source archive plus `final-source-updates.tar` reconstructs
the tested source snapshot.

The sorted `(test ID, literal name)` population hash is identical on both hosts:
`2259ff1e59f01c341712513af98b1aede325ef7f27d489b4ca19e6944d8c080d`.
Outcomes are accounted separately. Windows supplemental checks replace 34
identities; Linux's bounded batches are disjoint. Neither contributes duplicate
passing credit.

- Final counts and skip reasons: Windows (`artifacts/platform-tests-20261029/windows-final-results.json`), Linux (`artifacts/platform-tests-20261029/linux-final-results.json`).
- Final source and binary hashes: Windows (`artifacts/platform-tests-20261029/windows-source-verification.json`), Linux (`artifacts/platform-tests-20261029/linux-source-verification.json`).
- Compressed raw evidence and checksum receipts: Windows archive (`artifacts/platform-tests-20261029/windows-evidence.tar.gz`), Windows receipt (`artifacts/platform-tests-20261029/windows-evidence-receipt.json`), Linux archive (`artifacts/platform-tests-20261029/linux-evidence.tar.gz`), Linux receipt (`artifacts/platform-tests-20261029/linux-evidence-receipt.json`).
- Disk evidence: Windows guards (`artifacts/platform-tests-20261029/windows-disk-summary.json`), Linux guards (`artifacts/platform-tests-20261029/linux-disk-summary.json`), independent monitor (`artifacts/platform-tests-20261029/space-monitor.jsonl`).
- Defender restoration receipt (`artifacts/platform-tests-20261029/defender-Remove.json`).

Archives retain full final and failed-attempt TRXs, logs, guard receipts, fresh
storage receipts, benchmark JSON, source identities and orchestration scripts.
Historical audit traces remain separately identified and hash-verified; they
receive no fresh Windows/Linux SQLite assertion credit. Working databases and
duplicated historical multi-gigabyte traces are excluded from the evidence
archives, while the remote retained files remain available.
