# Current performance status

**Latest completed three-platform inventory: M19.14 v315**, including the
failed-prepare, DEFAULT boolean and small-stack expression corrections. Two fresh
observations per engine use fixed benchmark and native inputs. Counts are
cumulative: both unrounded managed/native ratios must be strictly below each
threshold. All three platform qualifications and independent evidence exports pass.

| Platform / original population | <1× | <1.2× | <1.6× | <2× | <5× |
| --- | ---: | ---: | ---: | ---: | ---: |
| macOS v44 matched baseline / 448 | 72 | 164 | 258 | 329 | 440 |
| macOS v315 / 448 | **72** | **164** | **262** | **330** | **441** |
| Windows v44 matched baseline / 448 | 73 | 111 | 219 | 309 | 442 |
| Windows v315 / 448 | **73** | **114** | **216** | **306** | **443** |
| Ubuntu v44 matched baseline / 448 | 53 | 103 | 190 | 238 | 427 |
| Ubuntu v315 / 448 | **52** | **101** | **188** | **244** | **430** |

macOS and Ubuntu measure all 448 identities. Windows measures 447, with native
`SQLITE_FCNTL_HAS_MOVED` unavailable; its denominator remains 448. The goals of
at least 241 below 1.2× and 361 below 1.6× remain open. macOS shortfalls are 77 and
99; Windows shortfalls are 127 and 145; Ubuntu shortfalls are 140 and 173.

The [macOS inventory](performance-m19-final-macos-scenarios.md) retains all ratios,
14 threshold losses, 18 primary regression flags, full-family follow-ups,
first-use/default-runtime controls and separate async checks. Prepared point
reads are 1.140× / 1.137× SQLite. Short FTS and default-runtime RTREE variability
remain profiling targets.

The [Windows inventory and review](performance-m19-final-windows-scenarios.md)
retains 17 threshold losses and 16 primary flags. Prepared SQL point reads are
1.343× / 1.338× SQLite; point reads and batch writes improve. Common controls
show no sustained regression. A rare metadata-only residual remains about
11–12%, or 0.4 ns/call, at 0.50× SQLite; expression process variability and
GC-sensitive FTS tails stay explicit. All measured rows and the unavailable
identity are published after independent local export verification.

The [Ubuntu inventory and review](performance-m19-final-linux-scenarios.md)
retains 28 threshold losses and 26 primary flags, 322 warmed follow-up identities,
30 first-use follow-up identities, and 16 additional DML comparison/control
processes. No primary, common, cold or follow-up population has a repeated >30%
time or ratio increase. Prepared SQL point reads are **1.489× / 1.476× SQLite**.
The extra indexed-update flag does not reproduce; smaller neighboring update,
FTS rowid-lookup, 24-index preparation and cold JSONB costs remain explicit.
FULL commit wall times vary with native I/O timings. The
[qualification record](../testing/m19-three-platform-qualification.md) links the
complete versioned corpus, current replays, named exclusions and verified exports.

## M19.5–M19.6 historical checkpoint

**Earlier macOS inventory: M19 C162**, after the M19.5–M19.6 built-ins/API ports
and engine fixes. Both independent unrounded managed/native ratios must be
strictly below each threshold; the counts are cumulative.

| Platform / original population | <1× | <1.2× | <1.6× | <2× | <5× |
| --- | ---: | ---: | ---: | ---: | ---: |
| macOS C162 / 448 | **75** | **155** | **260** | **331** | **441** |

Prepared point reads are **1.104/1.098×**. Of the 35 ordinary
SQL/DML controls, **21** are below 1.2× and
**35** below 1.6×. The 241-below-1.2× / 361-below-1.6×
goals remain open; the shortfalls are **86 / 101**.

The [complete built-ins/API qualification](performance-m19-builtins-api.md)
retains every scenario, absolute time, allocation and threshold movement. Its
fresh matched C147 baseline counts are **74 / 162 / 262 / 335 / 440**; the
[earlier C147 inventory](performance-m19-reopened.md) remains historical.
None of the 35 ordinary SQL/DML cases has a repeated >10% time or ratio alert.
A rare BUSY retry had changed ordinary-row JIT instrumentation; removing its
hot-path back edge resolves the intermediate scan/R-tree regression. Traced
scans, compound preparation, cold FTS and default-runtime FTS transitions retain
explicit costs and watchpoints. Supplemental repeats do not replace full-sweep
values or justify a blanket no-regression claim.

The full parity suite passes **413,993 tests / 1,043 skips / zero failures**.
All 398,317 source/manual owners reconcile; the
[implementation record](../testing/m19-builtins-api-implementation.md) retains
the exact skip changes, corrected test names, supporting suites and failed/aborted
attempts. The unchanged skip total includes two resolved backup placeholders and
two newly imported ABI-only exclusions; it is not an unchanged skip list.
Windows and Ubuntu were not rerun for these local changes; their latest
measurements below remain on C143.

## Historical C143 three-platform inventory

**M19 C143, measured on all three platforms on
2026-10-24 (Pacific time).** Two independent runs retain all 448 synchronous
identities, SQLite 3.54.0 and the established untiered .NET 10.0.12 policy.
These five counts are cumulative; both unrounded ratios must pass each threshold.

| Platform / original population | <1× | <1.2× | <1.6× | <2× | <5× |
| --- | ---: | ---: | ---: | ---: | ---: |
| macOS / 448 | **75** | **168** | **261** | **331** | **441** |
| Windows / 448 | **76** | **124** | **218** | **305** | **442** |
| Ubuntu 24 VM / 448 | **65** | **112** | **199** | **240** | **434** |

Windows measures 447 cases and retains one unavailable native `HAS_MOVED`
control in the denominator. All measured benchmark contracts/checksums pass.
Production source maps and all six timed harness DLLs match across hosts;
native inputs, raw reports and frozen engines are hash-verified. This is a fresh
performance inventory; full correctness suites and default-runtime/async checks
were not rerun. No production code was changed for this measurement request.

Prepared point reads are **1.086/1.102×**, **1.322/1.266×** and **1.301/1.318×**
on macOS, Windows and Ubuntu respectively. All 35 ordinary SQL/DML controls
remain below 1.6× on macOS. Indexed writes still have substantial platform gaps:
same-rowid long-batch updates are **1.125/1.108×**, **1.717/1.722×** and
**2.311/2.633×** respectively. The 241-below-1.2× / 361-below-1.6× goals remain
open; macOS is short **73 / 100** passes.

Compared with the previous full M18 sweep, the <2× counts change by
**−12 / −15 / −19** on macOS / Windows / Ubuntu. Dated sweeps do not isolate
implementation effects. A separate **116-case matched macOS** comparison confirms
preparation overhead and a **+41.7/+29.8%** scalar-callback scan cost, with no
repeated >10% flag in its selected prepared-execution/common-write controls.
A **23-case matched Windows** comparison retains roughly **+10%** trigger-audit
insert and short unaffected-index update costs. Windows' full-inventory scan
flag (**+20.6/+31.4%** managed time) was outside that matched follow-up.
Ubuntu retains **12 historical >30% flags**, concentrated in preparation,
scalar callbacks and INTERSECT; these have no fresh matched Linux comparison.
Original observations and follow-ups remain separate.

See the [complete fresh platform report](performance-fresh448-20261024-platforms.md)
for all scenario groups, representative reads/writes, every paired timing,
absolute-time CSVs, historical changes and matched follow-ups.

## Earlier M19 development controls

The locally validated M19 C143 development candidate's
166 affected controls have cumulative counts **10 / 43 / 88 / 130 / 164** at
<1 / <1.2 / <1.6 / <2 / <5×; the separate 28 default-runtime common controls
have **2 / 7 / 8 / 8 / 15**. All seven default-runtime indexed writes are below
1.2×. Initial write/preparation alerts do not recur in confirmation; default FTS
has large process-to-process variation, including a +44.9% identical-binary
update observation. See the [complete M19 measurement and regression history](m19-parity-fixes.md#c143-correlated-filter-order-and-final-regression-controls).
These earlier subsets remain separate from the fresh full inventory above.

## Historical M18 complete three-platform comparison

**M18 implementation review and three-platform confirmation are complete; the
numerical gate remains open.** The final T4 candidate retains FTS scratch reuse
and removes redundant FTS4 term encoding, reducing FTS4 commit allocation **8.7%**.
The transfer-copy pilot was rejected because timing gains did not repeat.
Earlier M18 preparation, JSON, phrase and RTREE changes remain documented in their
original reports.

For the original **448 synchronous identities versus SQLite 3.54.0**, both
unrounded paired ratios must be strictly below each threshold. These are five
**cumulative** counts, with no weighting by application frequency:

| Platform / original population | <1× | <1.2× | <1.6× | <2× | <5× |
| --- | ---: | ---: | ---: | ---: | ---: |
| macOS / 448 | **82** | **180** | **259** | **343** | **442** |
| Windows / 448 | **76** | **135** | **231** | **320** | **441** |
| Ubuntu 24 VM / 448 | **68** | **108** | **201** | **259** | **434** |

Windows measures 447 identities plus unavailable native `HAS_MOVED`; that case
never counts as passing. Hosts are independent histories. The fresh matched
whole-M18 net changes are **+2/−1/+4/0/+3** on macOS, **+3/+7/+9/+8/0** on Windows,
and **0/+2/+2/+5/+2** on Ubuntu. They are threshold observations, not a general
speedup. Follow-ups do not replace original results.

macOS remains short **61 below 1.2× / 102 below 1.6×** of the required **241 / 361**.
Windows is short **106 / 130** and Ubuntu **133 / 160**; none meets those independent
counts. Ordinary macOS SQL/DML is **35/35 below 1.6×**, while shared preparation and
general FTS reads remain the largest opportunity groups. Broader compact-posting
work needs one bounded producer/query/undo/flush representation; another conversion
or cache would not meet the complexity constraint.

macOS common controls have no repeated >5% raw-time or ratio flag under either
runtime. Windows point reads and indexed writes also have no repeated >5% flag;
its default RTREE flag does not recur consistently in focused/identical-binary
histories. Linux has no repeated >30% flag, while default point reads and FULL
batched inserts retain **+10.4/+34.5%** and **+10.5/+40.5%** watchpoints. All three
hosts' six WAL companions have no repeated >10% flag. The uncommon macOS FTS5
step-16 request retains a measured **+23–25%** follow-up cost associated with
collection/I/O history; complete merging remains separately measured. Original
cold/JIT/GC costs and smaller multiple-window watchpoints remain explicit.

Full Debug and Release each pass **17,942 / 17,927 / 17,945 tests** on macOS /
Windows / Ubuntu, with **203 / 218 / 200** named exclusions. All three hosts pass
core JIT, trimmed and NativeAOT package smokes and a separate JIT async consumer.
Eight async/same-managed-sync checks remain separate from the synchronous matrix.

See the [complete implementation and qualification report](performance-m18.md),
[all platform groups, gains/losses and absolute-time CSVs](performance-m18-platforms.md),
[macOS regression review](performance-m18-final-macos-regressions.md),
[Windows review](performance-m18-final-windows-regressions.md),
[Ubuntu review](performance-m18-final-linux-regressions.md),
[correctness/exclusion audit](../testing/validation-m18.md), and [archived M18 roadmap](../archive/todo-m18-m19-2026-11-01.md).
The [M18.0–M18.3](performance-m18-preparation-execution.md) and
[M18.4–M18.7](performance-m18-json-search.md) reports retain their earlier evidence.

## Historical M14 macOS baseline

M14's optional `PumaDB.Async` delivery refreshes the **448 synchronous** comparisons
on local macOS. Both unrounded runs are below each threshold in the following
strict, cumulative counts:

| Scenarios | <1× | <1.2× | <1.6× | <2× | <5× |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 448 | 81 | 179 | 256 | 343 | 440 |

The [archived M18 roadmap](../archive/todo-m18-m19-2026-11-01.md) targets **≥361 below 1.6× and ≥241 below 1.2×**,
with macOS-only development/testing and final macOS/Windows/Ubuntu confirmation.
The [source review](performance-m18-plan.md) ranks shared preparation, query/JSON
execution and FTS read ownership, followed by RTREE/callback and measured maintenance
work. The [planning inventory](performance-m18-planning-inventory.md) derives the
required **105 / 62 net additional passes** from the existing results; it is not
a new benchmark run. Historical tasks remain in the [M0–M17 archive](../archive/todo-m0-m17-2026-10-21.md).

The [M14 report](performance-m14.md) records the full inventory, a 28-case
before/after synchronous gate and eight separate async/same-managed-sync checks.
Async ratios are not included in these counts. The new delivery is qualified on
macOS; the Windows/Linux numbers below remain the earlier synchronous M12 evidence.
Threshold changes between dated sweeps are not proof of an implementation effect;
use the matched before/after gate for that assessment. The overall <1.2× goal remains open.

The [macOS async follow-up](performance-m14-async-optimization.md) reduces single-read
elapsed time by 24–30%, 128-read batches by 8–11%, materialized scans by 9–10%, and
streaming by 11–13%. Final async/same-managed-sync ratios are 1.18–1.19× for batched
reads and 2.21× for streams; a tiny read still costs 15.3–15.6×. The synchronous core
is byte-for-byte and source-identical, so the historical M14 table retains those
measurements. A fresh 28-case synchronous check flagged historical point-read timing
drift; a focused control with identical binaries found no repeated >10% regression.

## Historical M12–M13 three-platform synchronous qualification

M13 adds a [28-case recurring release watchlist](performance-m13.md) and validates
the exact local preview package on all three hosts. M13 left production source unchanged;
the full three-platform inventory below remains M12 evidence. See the
[release audit](../releases/m13-release-audit.md) for package, correctness and scope details.

Three-platform qualification: **M12 on macOS arm64, Windows x64 and the dedicated Ubuntu
24.04 x64 VM**, SDK 10.0.401 / runtime 10.0.12 Release and pinned SQLite 3.54.0.
The [complete three-platform report](performance-m12.md) records all original
identities, common/indexed operations, all 28 families, before/after histories,
matched rechecks and remaining gaps.

| Strict cumulative threshold; both unrounded paired ratios | macOS / 448 | Windows / 448 | Ubuntu VM / 448 |
| --- | ---: | ---: | ---: |
| <1× | 81 | 74 | 69 |
| <1.2× | 183 | 131 | 111 |
| <1.6× | 261 | 224 | 203 |
| <2× | 346 | 312 | 256 |
| <5× | 440 | 441 | 432 |

Windows measures 447 cases; native `HAS_MOVED` is unavailable and never counts
as a pass. Counts overlap and have no frequency weighting. The three hosts
are separate performance histories, not cross-machine throughput comparisons.
Movement from the before counts is not evidence of a general speedup.

Prepared point lookup is **1.043–1.063× / 1.233–1.234× / 1.267–1.322×** on
macOS / Windows / Linux respectively. Batched FULL inserts are **1.048–1.089× /
1.117–1.156× / 1.165–1.176×**. Long indexed updates span **0.996–1.160× /
1.355–2.339× / 1.977–2.444×**.

M12 fixes idle interrupt reuse and malformed persisted-schema error handling.
Each Debug and Release run passes **4,075 / 4,060 / 4,078 engine tests** and
**13,611 parity tests** per host, with 3,072 fuzz inputs and successful
JIT/NativeAOT/trimmed deployment checks. See [qualification and exclusions](../testing/m12-qualification.md).

The five initial macOS and three initial Windows performance flags do not
reproduce in matched rechecks. Common Windows operations have managed increases
at most 2.64%; Linux has no joint >30% regression candidate. One additional
Windows primitive run remains an open timing watchpoint: numeric declaration
affinity rose 82.50% in one process, leaving +18.84% across four matched pairs.
It did not recur in confirmation; before/current JIT listings are byte-identical
and both final full-sweep ratios remain below 1×. Raw observations and the
assessment (`benchmarks/results/m12-regression-assessment.json`) are retained.

The overall <1.2× goal remains open. Earlier optimization obligations, existing
FTS mutation/planning gaps, generic lock-contract diagnostics and unavailable
native architecture/physical power-cut coverage are not closed by M12.

## Historical platform preparation

The dedicated [Ubuntu 24.04 VM](../testing/ubuntu24-vm.md#initial-vm-performance-baseline)
has a separate Clang 18 baseline: **66 / 113 / 205 / 253 / 433** of 448 scenarios
are below **1× / 1.2× / 1.6× / 2× / 5×** in both runs. See its
[complete ledger](performance-ubuntu24-vm-20261021-c1-scenarios.md). Production
source matches the Linux port; measure future regressions within the same VM
configuration, since its compiler and storage differ from the original host.

Linux x64 port measurements and macOS common-operation regression checks are
recorded separately in [the Linux port report](performance-linux-port.md): all
448 scenarios are measured twice, with **72 / 119 / 203 / 258 / 433** below
**1× / 1.2× / 1.6× / 2× / 5×** in both runs.
The earlier [Windows port report](performance-windows-port.md) retains its own
host and measurements.
The 448-case macOS history below retains its original host and measurements.

## Historical M17 revisit

Historical checkpoint: **M17 revisit**, local macOS arm64, .NET 10.0.12 / SDK
10.0.401 Release and pinned SQLite 3.54.0. Retained engine **C5 `8d71c6ac`**
removes unnecessary per-row FTS stream constraint checks. Five broader pilots
were rejected. The preceding finish C3 (`96d37f21`) is the immediate anchor;
fixed C10 (`3dba8898`) retains the historical comparison.

| Cumulative threshold; both unrounded paired ratios | C5 immediate / 448 | C5 fixed / 448 | C5 complete repeat / 448 |
|---|---:|---:|---:|
| <1× | **78** | **79** | **79** |
| <1.2× | **177** | **184** | **188** |
| <1.6× | **257** | **258** | **255** |
| <2× | **345** | **340** | **341** |
| <5× | **439** | **440** | **440** |

Counts overlap and are unweighted. Fresh immediate anchors have **344 / 342**
below 2× in the primary/repeat histories: the candidate gains one pass in the
first and loses one in the repeat. **This batch demonstrates narrow scan gains,
not a broad increase in <2× coverage.** The fixed ledger closes **59/165**
initial misses, retains **106**, and has two new cold FTS misses. No open
M17 numerical or regression task is closed.

The complete repeat measures broad/large cold FTS scans **4.7–5.7% faster**,
offset queries **5.6–9.0% faster**, and cold boolean queries **12.3–13.8% faster**.
They still run at approximately **3.46–3.57×**, **2.98–3.16×**, and **2.23–2.43×**
SQLite respectively. Warm-scan allocation/cache policy is unchanged.

Common-operation protection includes a separate **170-case repeat** covering
default execution, front-end/default front-end, WAL and writes: **no repeated
>5% time, ratio or preparation increase**. All **12 WAL / 44 write** cases
remain below 2×. In the full original repeat, SQL API point lookup is
**1.047 / 1.072×**, index-prefix seek **1.376 / 1.394×**, and seven long indexed
update variants span **1.005–1.167×**. These findings do not erase single-pair
outliers or the different growing-WAL history.

**4,033 engine / 13,611 parity tests pass**, including 28 new cases, with zero
build warnings/errors and unchanged three explicit engine experiments / 188
parity exclusions by name. All 22 retained populations, both primary original
448 histories, the complete original repeat, default/maintenance controls,
eight pager probes, seven kernel observations, 28 API/RTREE/maintenance work
profiles, and clean/instrumented identical-image FTS comparisons are retained.
All pager counts/bytes and kernel counts match the anchor; all **52 FTS I/O
cases** have unchanged preparation/execution counters. No durability or cache
allowance was weakened.

**Global regression qualification remains open.** Exact-span decoding rises
**10.7 / 30.5%** in the full repeat. Growing-WAL FULL/native-default records
**1.103 / 2.489×**, with large samples in both engines and no timed managed GC;
the separate conservative-padding reference remains **1.109 / 1.100×**.
Untiered FTS reverse/seek histories, default-runtime observations, codec and
different-page backup ratios remain in the ledger. The default shared-image
FTS and coverage follow-ups have no repeated major flag; earlier failures
are not deleted or waived. The overall <1.2× goal remains unmet.

See the [implementation, all five counts, rejected pilots and remaining targets](performance-m17-revisit.md),
[all retained populations](performance-m17-revisit-c5-overview.md),
[fixed 448 ledger](performance-m17-revisit-c5-ledger.md),
[regression histories](performance-m17-revisit-c5-regressions.md),
[identical-image FTS I/O](performance-m17-revisit-c5-fts-io-io.md), and
verified evidence (`benchmarks/results/m17-revisit-c5-evidence.json`).

## Historical M17.12–M17.14 qualification

Historical qualification: **M17.12–M17.14 implementation and measurement**, local
macOS arm64, .NET 10.0.12 / SDK 10.0.401 Release and pinned SQLite 3.54.0.
Final engine **C3 `96d37f21`** is compared with fixed M17 C10 (`3dba8898`)
and immediate C23 (`ee3150d7`). **Ten of fourteen checklist items are complete.**
The lock and codec numerical gates, regression gate and global 448/448-under-2×
gate remain open.

| Cumulative threshold; both unrounded paired ratios | C3 fixed history / 448 | Fresh C10 / 448 | C3 immediate history / 448 | Fresh C23 / 448 |
|---|---:|---:|---:|---:|
| <1× | **82** | 78 | **81** | 77 |
| <1.2× | **176** | 163 | **174** | 176 |
| <1.6× | **257** | 232 | **256** | 254 |
| <2× | **342** | 284 | **338** | 343 |
| <5× | **440** | 437 | **440** | 439 |

Counts overlap and are unweighted. The fixed ledger closes **61/165** initial
misses, retains **104**, and records **two new misses** among the 283 original
controls: growing-WAL FULL/native-default (**2.977 / 1.188×**) and
`common-desc-none` (**2.070 / 1.825×**). Eight original scenarios fail <5×.
A separate complete follow-up counts **79 / 185 / 257 / 344 / 440** for C3
versus **81 / 181 / 259 / 341 / 439** for C23. It does not replace either
primary history. The immediate primary history loses five <2× passes;
this qualification does not establish an overall performance improvement.

| Assigned target | Current fixed-history slowdown × | Finding |
|---|---:|---|
| Generic held shared lock | 2.0027 / 2.0026 | About 11% less managed time versus C23; strict gate still open |
| Generic owner churn | 58.2102 / 56.2162 | Two required pending-byte kernel calls; original diagnostic remains |
| Database held shared lock | 2.0014 / 2.0014 | Approximately 1.78 ns managed / 0.89 ns native; strict gate still open |
| Packed record-header decoding | 2.4960 / 2.4014 | Continuation-bit branches improve the targeted ablation; gate still open |
| Exact-span page-edge decoding | 1.6563 / 1.7433 | Passes <2× in both primary histories and complete follow-up |

Lock bookkeeping combines ownership scans, updates exact intervals in place
and reconciles small range sets without a sorted-tree allocation. The published
live-lock proof removes a redundant disposed check. Actual kernel counters
and external-owner tests distinguish generic pending-byte requests from
SQLite's process-level database reuse. Production database churn stays around
**1.7×**, first-reader lock/unlock around **1.08×**, with unchanged syscall counts.
The original held-lock benchmark retains managed switch/interface overhead;
native code hoists its switch. No fixture edit or overhead subtraction closes
the gate.

Bounded varint continuation checks now compile to ARM64 bit-test branches.
The complete 84-case C3 ablation has no repeated >10% time/ratio flag, but wider
qualification retains regressions. Three alternative decoder/encoder pilots
were rejected and reverted after losing protected controls. Guard-page and
native differential tests preserve truncated-input validation and ownership.

**4,005 engine / 13,611 parity tests pass**, with eight new engine cases,
zero build warnings/errors, and the same three explicit engine experiments
and 188 parity exclusions by name. All 22 retained populations, both original
448 comparisons, separate 91-case default families, 92-case default foundations,
30 clean and 30 instrumented maintenance cases, eight pager probes, seven
kernel observations and 28 work profiles are complete.

**Regression qualification remains open.** The full follow-up does not repeat
the earlier alternating-row encoding, shuffled-index or generated-transfer
time flags. It retains or adds exact-span encoding, cold FTS, merge-ratio and
generated-transfer ratio flags. Original histories remain visible. The 28
reviewed populations contain 88 repeated >5% review candidates, 35 with a
>10% field in both pairs, 25 newly failing <2× observations and 15 cold
observations; these overlapping populations are not distinct original scenarios.
Unchanged allocations/work and a successful follow-up do not waive a failure.

See the [implementation, native comparisons and remaining work](performance-m17-qualification.md),
[all retained populations and phase metrics](performance-m17-finish-c3-overview.md),
[fixed 448-case ledger](performance-m17-finish-c3-ledger.md),
[regression histories](performance-m17-finish-c3-regressions.md),
[complete follow-up](performance-m17-finish-c3-followup-scenarios.md),
[actual kernel observations](performance-m17-finish-c3-syscalls.md) and
verified source/test/native evidence (`benchmarks/results/m17-finish-c3-evidence.json`).
The overall <1.2× goal and earlier open milestone obligations remain unmet.

## Historical M17.9–M17.11 qualification

Historical qualification: **M17.9–M17.11 complete**, local macOS arm64,
.NET 10.0.12 / SDK 10.0.401 Release and pinned SQLite 3.54.0. Final engine
**C23 `ee3150d7`** is compared with the fixed `m17-c10-control` anchor
(`3dba8898`) and immediate FTS C16 (`4215c6c2`).
**All 12 checklist items are complete.** Both original 448 histories pass
all **7 RTREE**, **3 API** and **2 matching original maintenance** targets
below 2× in both pairs. All **24 additional clean matched maintenance
endpoints** pass. The two different-page backup contracts remain separately labelled.

| Cumulative threshold; both unrounded paired ratios | Current C23 / 448 | Fresh fixed anchor / 448 |
| --- | ---: | ---: |
| <1× | **76** | 76 |
| <1.2× | **173** | 157 |
| <1.6× | **259** | 231 |
| <2× | **341** | 284 |
| <5× | **440** | 437 |

Counts overlap and are unweighted. The fixed ledger closes **60/165** original
misses and retains **105**. **281/283** original controls remain below 2×;
`common-desc-none` (**2.019 / 1.900×**) and `common-rowid-multilevel`
(**1.804 / 2.016×**) cross in one pair. Eight scenarios miss <5×.
The independent immediate history counts **79 / 179 / 255 / 344 / 440**.
The original 1024→4096 backup remains **2.046 / 1.474×** there: native adopts
the source page size, while PumaDB rebuilds to the requested destination size.
Its failing pair is retained even though the matching maintenance targets pass.

| Selected case | C23 slowdown vs SQLite ×, immediate pair | Managed time change vs immediate anchor |
| --- | ---: | ---: |
| RTREE point | 1.881 / 1.850 | −19.5 / −19.3% |
| RTREE insertion | 1.868 / 1.763 | −34.2 / −37.9% |
| RTREE changing update | 1.661 / 1.602 | −46.1 / −47.2% |
| Aggregate callback | 1.920 / 1.909 | −23.4 / −22.2% |
| Custom-collation sort | 1.934 / 1.906 | −18.9 / −21.1% |
| Custom-collation DISTINCT | 1.674 / 1.772 | −44.1 / −41.9% |
| VACUUM INTO, 1,024-byte output | 1.885 / 1.898 | −29.3 / −29.3% |

RTREE insertion allocation falls **6,476 → 1,628 B/op** and changing updates
**11,214 → 3,770 B/op**. Custom sort falls **188,814 → 39,246 B/op**.
Fresh index/WITHOUT ROWID reconstruction streams payloads and preserves native
key promotion and pointer maps. The rich 1024→4096 rebuild allocates
**2.266 MB versus 9.124 MB** before. The visited-page ownership set still grows
with source pages; in-place VACUUM remains a separate materializing path.
Zero/tiny-cache auxiliary RTREE reads retain **8.8–9.3×** costs.

**3,997 engine / 13,611 parity tests pass**, including 85 additional engine
cases, with zero build warnings/errors. The three explicit engine experiments
and 188 parity exclusions are unchanged by name. All 22 integration populations,
the separate 91-case default comparison, 30 clean and 30 instrumented maintenance
cases, 28 work profiles, eight final-conversion probes and eight pager cases
are complete. Pager VFS counts, WAL bytes and sync/lock/identity policy match
the immediate anchor. No cache allowance, fixture, warmup or durability setting
was changed to pass a gate.

**Global regression review remains open under M17.1.** The immediate 448 matrix
retains FTS detail-none memory updates at **+37.7 / +37.2%** managed time; an
extra timed Gen0 pause accounts for the batch gap, but its history placement is
not attributed. The fixed matrix retains a decimal-conversion time flag.
Default FTS4 phrase time rises **60.2 / 12.9%** in its first complete history;
the follow-up remains variable. The original untiered API controls have no
repeated >10% flag, and binding/metadata remain below 1×, but default binding
retains a follow-up ratio flag. Further complete-family histories retain new
owned-wide-numeric and large-sort flags. Ten first-execution increases remain
separate from median acceptance. Neither successful follow-ups nor unchanged
allocations erase these observations. The overall <1.2× goal is not reached.

The [implementation and native source comparison](performance-m17-late.md),
[all 22 populations](performance-m17-late-c23-overview.md),
[fourteen original targets and matched endpoints](performance-m17-late-c23-targets.md),
[448-case ledger](performance-m17-late-c23-ledger.md),
[API, spatial geometry and startup controls](performance-m17-late-c23-metrics.md),
[work attribution](performance-m17-late-c23-work.md),
[regression histories](performance-m17-late-c23-regressions.md),
[clean maintenance phases](performance-m17-late-c23-maintenance-clean.md) and
verified evidence (`benchmarks/results/m17-late-c23-evidence.json`)
retain absolute samples, allocations, source/binary hashes and rejected candidates.

## Historical M17.6–M17.8 qualification

Historical qualification: **M17.6–M17.8 implementation and assessment**, local macOS
arm64, .NET 10.0.12 Release and pinned SQLite 3.54.0. Final FTS engine
**C16 `4215c6c2`** is compared with fixed M16 C10 `3dba8898` and immediate
M17 C21 `9de6f618`. **Eight of thirteen checklist items are complete; numerical
and regression gates and finer persisted FTS5 continuation remain open.**
All 22 integration populations are complete.

| Cumulative threshold; both unrounded paired ratios | Current C16 / 448 | Fresh fixed C10 / 448 |
| --- | ---: | ---: |
| <1× | **82** | 76 |
| <1.2× | **173** | 156 |
| <1.6× | **254** | 233 |
| <2× | **329** | 286 |
| <5× | **439** | 437 |

Counts overlap and are unweighted. Of 165 original misses, **47 pass <2× and
118 remain**. One original control, descending reduced-detail FTS lookup
`common-desc-none`, is now 2.036/2.012×. The independent immediate-anchor
matrix separately counts **78 / 176 / 254 / 332 / 439**. The 57 assigned
FTS targets require both complete histories: **5/34 reads, 1/18 writes and
0/5 merges** pass <2×. Nine original scenarios still miss <5× in the fixed
matrix; the ledger retains the eleven original <5× failures as well.

| Selected case; separate contracts | C16 slowdown vs SQLite ×, immediate-anchor pair | Managed time change vs C21 |
| --- | ---: | ---: |
| FTS4 rowid point | 3.938 / 3.903 | −22.0 / −21.1% |
| FTS5 rowid point | 3.062 / 3.007 | −26.9 / −27.3% |
| FTS5 snippet | 1.714 / 1.614 | −47.3 / −48.1% |
| FTS5 memory inserts | 7.272 / 7.219 | −19.1 / −19.5% |
| Cold common-term scan | 3.577 / 3.585 | −12.9 / −11.2% |
| FTS4 complete16, supplemental | 3.138 / 2.988 | −75.4 / −76.0% |
| FTS4 optimize, supplemental | 2.941 / 2.856 | −74.8 / −72.1% |
| FTS5 complete16 / NORMAL, original | 2.409 / 2.392 | −2.5 / −3.3% |
| NEAR completion, default runtime | 4.134 / 4.200 | −44.9 / −46.7% |
| Phrase completion, default runtime | 9.604 / 9.351 | −0.5 / −0.9% |
| Broad FTS4 phrase, supplemental untiered | 12.180 / 15.439 | +6.5 / −2.9% |
| Broad FTS4 prefix, supplemental untiered | 13.440 / 13.855 | −0.8 / +1.8% |

FTS4 complete16 includes its final optimize guard; allocation falls from
33.686 to 13.061 MB. Both supplemental request sizes pass <1.2×. All 44
supplemental write cases pass <2× without repeated flags. No cache, warmup,
collection, checkpoint or durability policy changes are used to obtain gains.
Broad FTS4 phrase/prefix materialization still allocates 23.944/9.437 MB;
its large supplemental slowdowns are not closed by faster point reads or merges.

**3,912 engine and 13,611 parity tests pass**, including 72 additional engine
cases. The three explicit engine experiments and 188 parity exclusions are
unchanged by name. Build warnings/errors: zero. Native differential tests also
correct NUL handling, empty NEAR phrases and auxiliary phrase numbering.

**Regression review remains open.** The immediate original matrix flags decimal
conversion, rare cold lookup and native merge resumption in managed time. The
fixed matrix flags VACUUM INTO and nonempty generated transfer; ratio-only
flags remain distinct. Supplemental histories flag a WAL affected-row update,
FULL backup/blob writes and cold NEAR LIMIT. Default RTREE remains sensitive
to execution history: broad scans are 2.77/3.01× against a 2.78/1.16× control.
The separate 52-case default comparison using identical images has no repeated
managed-time flags, and native-written reverse improves 2–7%; this does not
erase the earlier absolute-time flags or establish their exclusive CPU cause.
Full-family follow-ups retain the original observations and do not replace them.
The 180-case repeat retains three FTS time flags: contentless-deleted lookup
(+29/+17%), descending detail=none LIMIT 1 (+13/+10%) and column-detail merge
(+10/+28%). The 12 WAL cases repeat without flags. The 120-case supplement
does not repeat its earlier FULL backup/blob, skewed RTREE or NEAR LIMIT flags,
but flags NORMAL backup and native-written seek/reverse; the latter also show
large native elapsed increases, so their ratios improve. The fixed 12-case
maintenance repeat has no time flag and retains a no-index transfer ratio flag.
Earlier M15/M16/M17 numerical and regression obligations remain open.

The [implementation and native source comparison](performance-m17-fts.md),
[all 22 populations](performance-m17-fts-c16-overview.md),
[448-case ledger](performance-m17-fts-c16-ledger.md),
[57 assigned FTS targets](performance-m17-fts-c16-fixed-fts-targets.md),
[latency/GC/ownership and merge geometry](performance-m17-fts-c16-metrics.md),
[regression dispositions](performance-m17-fts-c16-regressions.md),
[65 work profiles](performance-m17-fts-c16-work.md),
[live pending/undo histories](performance-m17-fts-c16-ownership.md), and
verified evidence (`benchmarks/results/m17-fts-c16-evidence.json`)
retain raw samples, source/binary hashes, rejected pilots and future targets.
Packed pending storage and finer persisted FTS5 continuation are not implemented.

## Historical M17.3–M17.5 qualification

Historical qualification: **M17.3–M17.5 implementation and assessment**, local macOS
arm64, .NET 10.0.12 Release and pinned SQLite 3.54.0. Final engine **C21 `9de6f618`**
is compared with fixed M16 C10 `3dba8898` and immediate M17 C12 `1a723f97`.
**11 of 13 checklist items are complete. M17.3 is closed; M17.4 and M17.5
performance gates remain open.** All 22 integration populations are complete.

| Cumulative threshold; both unrounded paired ratios | Current C21 / 448 | Fresh fixed C10 / 448 |
| --- | ---: | ---: |
| <1× | **71** | 77 |
| <1.2× | **167** | 159 |
| <1.6× | **252** | 231 |
| <2× | **328** | 284 |
| <5× | **439** | 438 |

Counts overlap and are unweighted. Of 165 original misses, 46 now pass <2× and
119 remain. One original control now crosses 2×: descending detail=none FTS
lookup with LIMIT 1. The second complete comparison against immediate C12 separately counts
78 / 166 / 246 / 328 / 439. It does not replace the fixed-reference matrix.

**20 of 32 assigned M17.3–.5 targets pass both complete candidate histories:**
8/8 ownership, 9/12 JSON/functions and 3/12 queries/aggregates. Remaining targets
include JSON table traversal, joins, UNION ALL and filtered median. Near-2×
OR/IN and index-range median remain open because one history crosses the gate.

| Selected repeated execution | C21 slowdown vs SQLite ×, immediate-anchor pair | Managed time change vs C12 |
| --- | ---: | ---: |
| Long UTF-8 tail, full SQL consumed | 1.140 / 1.200 | −57.9 / −56.6% |
| JSONB construction | 1.213 / 1.234 | −52.6 / −51.3% |
| JSON patch | 1.936 / 1.872 | −30.2 / −30.6% |
| JSON window | 1.653 / 1.613 | −26.4 / −26.0% |
| PRAGMA enumeration | 1.336 / 1.417 | −45.7 / −43.6% |
| LEFT JOIN | 2.405 / 2.198 | −47.4 / −49.4% |
| Top-100 sort | 1.978 / 1.921 | −23.5 / −27.5% |

**3,840 engine and 13,611 parity tests pass**, including 57 new M17 cases.
The 188 parity exclusions and three explicit performance experiments are unchanged.
The clean build has zero warnings/errors. All 12 WAL and 44 supplemental write
controls remain below 2× with no repeated regression flags; pager VFS counts,
WAL sizes and sync behavior match the fixed control.

**Unresolved regressions are material.** The 228-case default-family history
retains JSON text extraction at +83.7/+131.8% and JSONB extraction at
+19.4/+51.6% managed time. Mixed DISTINCT/block costs repeat against immediate
C12. Broad RTREE's default 2.77/2.93× observation does not reproduce in the
70-case follow-up (1.11/1.11× on the unchanged engine), but remains recorded.
There are 20 paired >10% first-use increases across the two lifecycle histories;
for example, the first untiered join rises from about 8.8 to 17.3 ms while
repeated execution improves. No universal no-regression claim is made.

The [implementation and source comparison](performance-m17-execution.md),
[all 22 populations and original families](performance-m17-mid-c21-overview.md),
[32 assigned targets](performance-m17-mid-c21-targets.md),
[448-case ledger](performance-m17-mid-c21-ledger.md),
[ownership/GC report](performance-m17-mid-c21-ownership.md),
[regression/cold-cost review](performance-m17-mid-c21-regressions.md),
[work profiles](performance-m17-mid-c21-attribution-mid.md) and
verified evidence (`benchmarks/results/m17-mid-c21-evidence.json`)
retain absolute medians, samples, allocations, copied/decoded bytes, rejected
pilots and remaining optimization targets. Supplemental populations stay separate.

## Historical M17.0–M17.2 qualification

Historical qualification: **M17.0–M17.2 implementation and assessment**, local macOS
arm64, .NET 10.0.12 Release and pinned SQLite 3.54.0. Final engine **C12 `1a723f97`**
is compared with frozen M16 C10 `3dba8898`. All 22 integration populations are
complete. **11 of 13 checklist items are complete; regression resolution and
the shared-preparation numerical gate remain open.**

| Cumulative threshold, both unrounded paired ratios | Current C12 | Fresh paired C10 |
| --- | ---: | ---: |
| <1× | **72 / 448** | 77 / 448 |
| <1.2× | **170 / 448** | 159 / 448 |
| <1.6× | **239 / 448** | 233 / 448 |
| <2× | **307 / 448** | 283 / 448 |
| <5× | **439 / 448** | 437 / 448 |

Counts overlap, are unweighted, and keep the original 448 denominator. Of the
165 initial <2× misses, 26 now pass, 139 remain, and two former controls now
miss. Supplemental populations have separate denominators. Preparation accounts
for 22 of those 26 passes; **35 of its 57 initial targets still exceed the gate**.
Default-runtime and regression controls remain mandatory even where the original
untiered preparation ratios pass.

| Fresh preparation | Current slowdown vs SQLite × | Managed time change vs C10 |
| --- | ---: | ---: |
| Join | 4.206 / 3.976 | −44.5 / −47.7% |
| `json_each` | 5.055 / 5.153 | −47.2 / −48.7% |
| `json_tree` | 4.914 / 5.027 | −41.4 / −42.4% |
| Filtered JSON key | 4.978 / 4.929 | −46.6 / −47.4% |
| Core text functions | 2.157 / 2.170 | −37.8 / −38.6% |
| JSON text extraction | 1.732 / 1.784 | −34.3 / −35.0% |

Scope-owned metadata, bounded alias reuse, resolved column/function facts and
retained access decisions remove repeated preparation work. Subqueries own
their prepared child and statements retain private bindings and execution frames.
**3,783 engine and 13,611 parity tests pass**, with 188 unchanged parity exclusions
and three explicit benchmark experiments outside the ordinary engine suite.
Release builds have zero warnings/errors; all eight maintained benchmark/test
engines match the frozen C12 binary.

The [implementation report](performance-m17-preparation.md),
[all-22 overview](performance-m17-c12-overview.md),
[448-case ledger](performance-m17-c12-ledger.md),
[all-57 preparation/lifecycle table](performance-m17-c12-preparation-targets.md),
[regression review](performance-m17-regressions.md) and
verified evidence (`benchmarks/results/m17-c12-evidence.json`) retain
absolute times, allocation, GC, first-use/default histories and source comparisons.

The 44 supplemental write scenarios all pass <2× with no repeated regression
flags. This is not a universal no-regression result: original late-Unicode,
rare-small FTS and merge timing flags are retained, with complete-family
follow-ups and new correlated-execution/default flags. The inherited reverse
FTS increase does not reproduce on shared images; clustered/materialization and
default complete-phrase costs remain open. C13–C16 and the pipeline reversion
are rejected. No cache, warmup, ownership, fixture or WAL policy is relaxed.

## Historical M16.11–M16.15 qualification

Historical qualification: **M16.11–M16.15**, local macOS arm64, .NET 10.0.12 Release
and pinned SQLite 3.54.0. Final engine **C10 `3dba8898`** is compared with frozen
M16.6–.10 C24 `559b5a69`. The [implementation report](performance-m16-tail-completion.md),
[22-cohort overview](performance-m16-tail-c10-overview.md) and
[regression/history dispositions](performance-m16-tail-regressions.md) retain
source comparisons, all original families, new write/JSON/FTS4 controls,
preparation/first-row costs, allocations, dispersion and rejected experiments.

| Cumulative threshold, both unrounded pairs | Final C10 | Fresh C24 baseline |
| --- | ---: | ---: |
| <1.2× | **154 / 448** | 153 / 448 |
| <1.6× | **230 / 448** | 227 / 448 |
| <2× | **283 / 448** | 285 / 448 |

Counts overlap and have no workload weighting. At 1.2×, 280 cases are above in
both pairs and 14 cross. The [448 matrix](performance-m16-tail-c10-qualification-scenarios.md)
retains the unchanged population and frozen original harnesses. Supplemental
cohorts have separate denominators; the new 44 write cases count **9 / 41 / 44**,
22 untiered front-end cases **0 / 4 / 8**, default front-end **0 / 3 / 10**, and
four FTS4 controls **0 / 1 / 1** below the same cumulative thresholds.

**3,745 engine and 13,611 parity tests pass; 188 unchanged parity skips; zero
Release build warnings/errors.** Three explicit performance experiments are
outside the ordinary engine suite. The final
evidence inventory (`benchmarks/results/m16-tail-c10-evidence.json`) verifies
source, native, frozen/live engine, harness and test identities and exact skip
names. C11 compilation and C12 one-row/JSON pilots are rejected; final tests run
on the restored C10 engine, matching all 22 qualification populations.

| Scenario | Slowdown vs SQLite × | Managed time change vs C24 |
| --- | ---: | ---: |
| Ordinary affected CHECK update, NORMAL | 1.453 / 1.437 | −5.9 / −8.9% |
| Prepared generated/partial/expression-index update, NORMAL | 1.291 / 1.323 | −16.5 / −12.6% |
| Prepared indexed scalar-target DELETE, NORMAL | 1.269 / 1.257 | about −99.97% in both pairs |
| Ordinary FK cascade, NORMAL | 1.193 / 1.203 | −87.3 / −87.5% |
| Ordinary empty FK child probe, NORMAL | 1.045 / 1.035 | −92.7 / −92.9% |
| Constant json_each at 10k rows, untiered | 2.815 / 2.773 | −14.4 / −15.8% |
| Complete FTS5 phrase, untiered full family | 2.231 / 2.201 | −41.4 / −35.7% |
| Complete FTS5 phrase, default full family | 8.205 / 10.442 | −37.3 / −32.7% |
| FTS4 complete16 | 12.956 / 12.576 | −7.6 / −11.2% |

The DELETE gain removes repeated aggregate evaluation in
`id=(SELECT min(id) ...)`; it is not a general DELETE speedup. Prepared CHECK
allocation remains 61 B/update; ordinary CHECK falls 14,957 → 8,301 B. Prepared
generated-index UPDATE falls 2,439 → 663 B. FULL measurements remain separate in
the complete write table. Deserialize now preserves options in its actual pager;
matched cache budgets and durability policies are unchanged. The
[work](performance-m16-tail-c10-work.md) and
[pager](performance-m16-tail-c10-pager-phases.md) profiles are attribution only.

This is **not a universal no-regression result**. The original 448 has four
repeated ratio flags and no repeated >10% managed-time flag. Several original
flags do not repeat, but managed-written reverse FTS does (+21–24% time in the
full-family follow-up), and additional cold/history flags remain. Ordinary
generated-update allocation and FTS4 completion/optimize costs are explicit
tradeoffs. Default complete phrase, preparation histories and general <1.2×
gates remain open. [todo.md](../archive/todo-m0-m17-2026-10-21.md#m1611--extend-shared-write-fk-and-trigger-dependency-plans)
records **24 completed tasks and four open resolution/numerical tasks** in this
batch. M15 and M12–M14 are not closed by this qualification.

## Historical M16.6–M16.10 qualification

Historical qualification: **M16.6–M16.10**, local macOS arm64, .NET 10.0.12 Release
and pinned SQLite 3.54.0. The final engine is **C24 `559b5a69`**, compared with the
committed M16.0–.5 engine `7158cf5c`. The [completion report](performance-m16-execution-completion.md)
contains source comparisons, implementation, validation, gains, rejected prototypes
and regression dispositions. The [measured overview](performance-m16-execution-c24-overview.md)
retains all eighteen populations, every original family, preparation/first-row/cold
costs, allocations and every repeated movement above 5%.

| Cumulative threshold, both unrounded pairs | Final C24 | Fresh M16.0–.5 baseline |
| --- | ---: | ---: |
| <1.2× | **154 / 448** | 157 / 448 |
| <1.6× | **232 / 448** | 229 / 448 |
| <2× | **285 / 448** | 282 / 448 |

Counts overlap and are unweighted; they are not an overall workload speedup.
At 1.2×, 280 cases are above in both pairs and 14 cross the threshold. The
[original 448 matrix](performance-m16-execution-c24-qualification-scenarios.md)
keeps its unchanged denominator and frozen original harnesses.

**3,701 engine and 13,611 parity tests pass; 188 unchanged parity skips; zero build
warnings/errors.** The two explicit experiments are outside the ordinary engine
suite. Final evidence (`benchmarks/results/m16-execution-c24-evidence.json`)
verifies source/native/engine/harness hashes and exact skip names. C25 frame
compaction was rejected; all maintained final binaries were restored byte for byte
to the already tested C24 engine. An optional final dynamic-kernel rerun could not
launch because automatic approval review was at capacity; its earlier C10/C11
experimental measurements remain labeled as historical.

The implementation adds bounded integer/NULL execution and temporary reuse,
bounded hash grouping and descending covering aggregate inputs, shared/recycled
top-K survivors, owned packed RTREE reads under a byte-accounted cache, synchronous
record metadata reads and bounded rowid-set leaf reuse. At 10k rows:

| Scenario | Slowdown vs SQLite × | Managed time change vs baseline |
| --- | ---: | ---: |
| Long arithmetic | 1.813 / 1.827 | −13.0 / −13.6% |
| Low-cardinality GROUP BY | 0.903 / 0.997 | −77.3 / −75.2% |
| Descending covering GROUP BY | 1.587 / 1.513 | −91.7 / −91.4% |
| Reverse-input top-100 | 2.677 / 2.743 | −16.6 / −13.6% |
| Broad RTREE | 1.619 / 1.557 | −31.6 / −33.4% |
| RTREE coordinate scan | 0.997 / 0.992 | −21.9 / −20.8% |
| BLOB length metadata | 0.696 / 0.685 | −45.3 / −43.7% |
| Bounded rowid set | 1.360 / 1.370 | −33.7 / −35.1% |

Top-100 allocation falls from 2,170,472 to 23,384 B/query; small-BLOB metadata
reads allocate zero per prepared query instead of 2.8 MB. At 100k rows, RTREE
LIMIT 1 is 1.146/1.164× and coordinates are 1.160/1.181×. The new execution
70-case counts are **11/25/39**, and their default-runtime counterparts **14/26/38**;
these populations remain separate from the original 448. [Work profiles](performance-m16-execution-c24-work.md)
show zero coordinate arrays and bounded cache eviction, alongside the remaining
shadow BLOB and overflow-payload costs.

This is **not a universal no-regression result**. The original 448 retains one
short FTS managed-time flag and three additional native-ratio flags. The 120
retained controls and exact eight startup controls have no repeated managed-time
flag, but broader default FTS, preparation and shared-query costs remain. Whole-family
follow-ups repeat the indexed BETWEEN regression and cold NEAR/prefix costs;
other flags move with history. All original and follow-up rows remain visible.
C25's smaller frames did not establish a consistent complete-operation benefit
and are not retained. Wide/overflow and UTF-16 metadata/projection controls remain
well above target. M15 contentless-delete, complete-phrase, denser-leaf and callback/
maintenance obligations, along with M16.15 numerical gates, stay open in
[todo.md](../archive/todo-m0-m17-2026-10-21.md#m1615--qualify-gains-preserve-regressions-and-close-only-achieved-gates).

## Historical M16.0–M16.5 qualification

The following checkpoint and ratios are preserved as historical evidence.

Historical qualification: **M16.0–M16.5**, local macOS arm64, .NET 10.0.12 Release
and pinned SQLite 3.54.0. The [completion report](performance-m16-completion.md)
contains the current scenario/family overview, preparation and first-row costs,
allocations, regression investigations and remaining targets. The
[original 448-scenario matrix](performance-m16-c14-qualification-scenarios.md)
uses frozen original harnesses and the tested final C14 engine (`7158cf5c`).
The [implementation log](performance-m16-read-transfers.md) preserves earlier checkpoints.

| Cumulative threshold, both unrounded pairs | Final C14 | Fresh pre-M16 C6 baseline |
| --- | ---: | ---: |
| <1.2× | **154 / 448** | 154 / 448 |
| <1.6× | **227 / 448** | 229 / 448 |
| <2× | **279 / 448** | 279 / 448 |

Counts overlap and are unweighted. At 1.2×, 280 cases are above in both pairs and
14 cross the threshold. New M16 probes have separate denominators. These counts
do not establish an overall workload speedup or completion of the <1.2× goal.

**3,673 engine tests and 13,611 parity tests pass; 188 unchanged parity skips;
zero build warnings/errors.** One explicit Bloom prototype remains outside the
ordinary engine suite. Validation (`benchmarks/results/m16-validation.json`)
and hashed evidence (`benchmarks/results/m16-evidence.json`) retain the tested
binary, source/harness/native identities and unchanged skipped-test names.

The implementation adds CHECK dependency pruning, structural COUNT and ordered
extrema, uniqueness/ordered DISTINCT and block sorting, conservative partial-index
implication and UNION ALL pushdown, and compact automatic indexes with improved
join costing. Integration fixes remove iterator/proof overhead and correct skip-scan
seek costing. At 100k rows, narrow COUNT is **1.004/1.076×** and WITHOUT ROWID COUNT
**1.019/1.093×**. Four 10k wide-join cases measure **1.067–1.140×**, with 96–97% less
elapsed time; automatic-join allocation falls from about 725 MB to 4.68 MB/op.
The new range/BETWEEN controls improve 77–80%, while still costing roughly 4–5× native.

The 74-case untiered M16 cohort has no repeated execution-time or ratio flag;
12 preparation flags remain. The previous confirmed 10k top-K regression is reduced
to +3.6/+3.9%. All 120 retained supplemental cases have no repeated managed-time
flag; one RTREE native-ratio flag accompanies improved managed time. The exact eight
original default startup cases have no repeated flag. Their numerical counts remain
separate in the completion report.

This is not a universal no-regression result. The original 448 sweep retains a
short cold FTS time flag and a variable FULL-WAL native-ratio flag; the broader
default cohorts retain preparation/history costs and three extension/sort flags.
The original two flags do not repeat in the 62-case full-family follow-up; broader
follow-ups and isolated probes retain their own flags and histories. All original
rows and dispositions remain in the report. Ordinary
sixteen-CHECK affected updates allocate 14,685 versus 6,957 B/op, while prepared
CHECK execution falls to 61 versus 3,605 B/op. Preparation, default-runtime, M15
contentless-delete, complete-phrase and denser-leaf obligations remain open in
[M16 follow-up tasks](../archive/todo-m0-m17-2026-10-21.md#m166--fuse-pure-numeric-work-and-bound-temporary-registers).

## Historical M15.9–M15.12 revisit qualification

The following checkpoint and ratios are preserved unchanged as historical evidence.

Historical qualification: **M15.9–M15.12 revisit**, local macOS / Apple M4 Max, .NET 10.0.12 Release, 2026-10-18.
The [revisit report](performance-m15-extension-revisit.md) records SQLite source comparisons, C1–C6 checkpoints, all-family threshold counts, regression investigations and remaining work.

The subsequent [M16 alternative-engine review](performance-m16-alternative-review.md) adds source
comparisons, 18 bounded work probes and an implementation plan. It identifies a CHECK dependency
defect and query-work opportunities; it does not change the timing qualification or counts below.

| Cumulative threshold, both paired runs | Current | Paired starting engine |
| --- | ---: | ---: |
| <1.2× | **149 / 448** | 159 / 448 |
| <1.6× | **221 / 448** | 216 / 448 |
| <2.0× | **278 / 448** | 275 / 448 |

Counts use unrounded ratios and overlap. At 1.2×, 284 cases are above in both pairs and 15 cross the threshold. The below-1.2× count decreases by ten while the other two counts improve. All 448 cases, including labelled subsystem/ownership diagnostics, count equally; these are not production workload frequencies. Follow-ups never replace individual full-run rows.

**3,596 engine tests and 13,611 parity tests pass; 188 unchanged skips; zero build warnings/errors.**
The final C6 engine is `f4ecadb4` versus freshly measured starting engine `ed91d13f`, the prior M15.5–M15.8 result.
[All 448 original cases](performance-m15-extension-revisit-completion-scenarios.md), [76 supplemental controls](performance-m15-extension-revisit-supplemental.md) and hashed evidence (`benchmarks/results/m15-extension-revisit-evidence.json`) retain distinct contracts.

Slowdown is managed median / pinned native SQLite 3.54.0 median. Both reversed untiered pairs are shown.

| Original scenario | Slowdown vs SQLite × |
| --- | ---: |
| Dense 143-column record encode | 1.032 / 1.123 |
| Alternating-NULL 143-column encode | 1.032 / 1.148 |
| Database shared-owner churn | 1.683 / 1.843 |
| NORMAL 300 commits | 1.711 / 1.713 |
| Table scan, native caller storage | 1.595 / 1.630 |
| Index-prefix seek, native caller storage | 1.392 / 1.406 |
| Owned UTF-8 SQL and long tail, autocommit | 2.849 / 2.969 |
| Prepared primary-key lookup | 1.060 / 1.057 |
| Trigger/audit insert | 1.095 / 1.100 |
| Join preparation | 7.732 / 7.591 |
| Inner join execution | 2.952 / 2.818 |
| Left join execution | 4.397 / 4.280 |
| General aggregate execution | 2.050 / 2.214 |
| Top-100 sort execution | 2.735 / 2.718 |
| Materialized CTE execution | 2.238 / 2.256 |
| Unsorted median | 1.178 / 1.207 |
| Table median | 1.381 / 1.353 |
| Filtered covering median | 2.824 / 2.783 |
| Expression median | 2.133 / 2.247 |
| Range median | 2.348 / 2.237 |
| Multiple unsorted percentiles | 0.694 / 0.702 |
| Sliding-32 median | 0.666 / 0.666 |
| Generated stored-column transfer | 1.201 / 1.243 |
| Generated transfer without index | 1.273 / 1.486 |
| Generated transfer into nonempty destination | 1.407 / 1.318 |
| JSON each preparation | 9.809 / 9.657 |
| JSON each execution | 2.929 / 2.920 |
| JSON tree execution | 1.971 / 1.896 |
| Aggregate callback | 2.477 / 2.594 |
| Scalar callback full scan | 1.657 / 1.656 |
| Custom-collation DISTINCT | 3.169 / 3.057 |
| VACUUM INTO 4096 | 2.272 / 2.236 |
| RTREE identical-coordinate update | 0.822 / 0.791 |
| RTREE changing-coordinate update | 3.216 / 3.070 |
| RTREE insert | 2.898 / 2.853 |
| RTREE delete | 2.937 / 2.933 |
| RTREE NORMAL batch update | 3.159 / 3.008 |
| RTREE FULL batch update | 2.906 / 2.957 |
| FTS4 insert | 4.751 / 4.768 |
| FTS4 changing update | 1.254 / 1.246 |
| FTS5 insert | 8.943 / 8.711 |
| FTS5 delete | 7.036 / 6.915 |
| FTS5 rank top-10 | 1.700 / 1.722 |
| FTS5 complete16 merge | 2.413 / 2.544 |
| FTS5 optimize | 2.739 / 2.559 |
| Contentless FTS5 delete threshold | 4.333 / 4.213 |

The retained changes improve ordinary FTS5 leaf packing and BM25 document/frequency counting; RTREE retains immutable mapping owners, reinserts underfull subtrees at their original height, and uses native split ordering. Guarded prepared REPLACE follows SQLite’s overwrite path when there are no delete dependencies. Original RTREE changing updates improve 43–44%, inserts about 57%, deletes about 40%; FTS5 top-10 ranking improves about 27%.

Larger skewed 5D RTREE mutations improve about 71%, at 1.724–2.036×, with allocation falling from 181 MB to 13.8 MB. Small-page 2D/5D deletions improve 62–74%, but remain 2.543–4.033×. Their separate post-deletion range controls remain slightly faster. Complete16 merge allocation falls about 4%; timing differs with geometry-probe history, and complete merges remain well above target.

The main sweep has six repeated flags: four declared-affinity native ratios, a short UTF-8 preparation time and contentless delete-threshold time/ratio. The 56-case preparation/contentless follow-up does not repeat the preparation flag, but does repeat the delete-threshold flag (+19.9/+27.8%). Its allocation decreases while more collections fall inside the timed batch. This flag is retained; GC timing sensitivity does not establish a universal no-regression result. The 69-case primitive repeat has no repeated flag; the 68-case supplemental repeat does not reproduce its initial four flags, but flags a short cold OR time that does not repeat in isolation. Controlled deletion diagnostics stay within about ±2.5%; they do not replace the full-family history. Supplemental and default-runtime follow-ups are documented in the revisit report.

The exact original eight-case default-runtime startup cohort now has no repeated >10% flag: skewed 5D mutations improve 63–64%, at 2.532/2.606×. The broader cohort exposes an inherited complete-phrase gap (about 29–31 ms, versus 18 ms before streaming); its allocation is lower, but this default-runtime performance task remains open. Separate full-cohort and isolated repeats retain short seek/prefix timing variation and denser-leaf allocation costs. The final full default cohort does not repeat the seven initial prefix/seek flags; a different warm-phrase ratio flag accompanies faster managed time and remains in the report.

M15 numerical gates remain open. FTS4 compaction and historical external/no-docsize writes need bounded representations; broad FTS fallback matching, cold setup and complete scans still cost too much. Merge whole-term overshoot and completion ownership, RTREE shadow SQL/serialization and overflow-sized mutations remain targets. General query preparation/execution, JSON traversal, callbacks and maintenance gaps remain visible above. NORMAL/FULL/fullfsync policies remain separate.

M12 portability/reliability, M13 release and M14 async remain separate from this local synchronous pass. [M15 tasks](../archive/todo-m0-m17-2026-10-21.md#m150--baseline-attribution-and-acceptance-gates) retain the remaining work. Previous checkpoints: [M15.5–M15.8 revisit](performance-m15-query-revisit.md), [M15.0–M15.4 revisit](performance-m15-foundations-revisit.md), [first M15.9–M15.12 pass](performance-m15-extensions.md), [original baseline](performance-m15-baseline.md).

## Previous M11 optimization checkpoint

The following overview is **historical M11 optimization-5 evidence**, which passed
3,334 engine tests. All 402 scenarios have now been remeasured within the 448-scenario
M15.9–M15.12 revisit qualification above; use that inventory for current ratios. The old
measurements remain unchanged below.

[M11 optimization 5](performance-m11-optimization-5.md) removes decoded-cache rowid copies/sorts, binary-searches SQL bounds, checks positions lazily and reuses bounded reverse-leaf offsets. The [402 scenario tables](performance-m11-optimization-5-scenarios.md), summary (`benchmarks/results/m11-opt5-summary.json`) and hashed evidence (`benchmarks/results/m11-opt5-evidence-manifest.json`) retain every preceding control and both implementation checkpoints. Production execution remains managed.

Slowdown is managed median / pinned native SQLite median. Fresh comparisons use optimization 4 (`84ecf0f`, verified `8b2a9e85` engine) and the tested current engine with identical harnesses within each pair. Ranges below summarize the named fixtures. Transaction profiles, ownership contracts, phases and memory/file modes remain distinct in the complete tables. Older ratios are historical. These results do not qualify arbitrary larger indexes, concurrency or other platforms.

| Historical area | Slowdown vs native | Assessment |
| --- | --- | --- |
| FTS5 cached descending LIMIT | 0.47–0.49× | One complete 60k-row scan followed by 999 limited queries; the first scan is timed. |
| FTS5 cached ascending / descending rotating bounds | 0.59–0.60× / 0.20× | Binary-searched intervals replace complete filtering/materialization. |
| FTS5 cached column / indexed-prefix LIMIT | 0.71–0.72× / 0.38× | Position checks are lazy; immutable rowids preserve direction. |
| FTS5 cached none / column detail / deleted content | 0.40–0.41× / 0.72× / 0.65–0.66× | Separate reduced-detail and contentless cache-history controls. |
| FTS5 cached ascending LIMIT / 50 complete DESC scans | 0.75–0.76× / 2.00–2.02× | Retains the existing ascending fast path and measures full-result cost separately. |
| FTS5 repeated streaming ASC / DESC LIMIT | 0.23× / 0.37–0.38× | 1,000 LIMIT queries, including the first cold query; never populates a complete decoded entry. |
| FTS5 cold ASC / DESC LIMIT, 60k rows | 2.54–2.73× / 2.48–2.54× | Cold shadow and iterator setup remain costs. |
| FTS5 lower / reverse upper rowid bound | 2.79–2.86× / 1.74–1.78× | Native optional doclist indexes skip preceding leaves. |
| FTS5 multi-level lower bound / DESC | 1.91–2.15× / 2.62–2.67× | 64-byte leaves; small reverse leaves are excluded from offset-cache admission. |
| FTS5 no-index lower bound / DESC | 1.88× / 2.23–2.29× | Same native leaf layout with optional accelerators removed; managed writer geometry is separate. |
| FTS5 eight-segment lower bound / DESC | 2.08–2.09× / 1.91–1.96× | Deletion/replacement precedence retained. |
| FTS5 cold DESC none / column / deleted | 1.97–2.25× / 2.36× / 2.72–2.85× | Cold controls retain the extra allocation cost of offset admission. |
| FTS5 large OFFSET / complete cold DESC | 4.71–4.76× / 3.15–3.23× | OFFSET visits preceding results; full scans still decode positions for cache admission. |
| FTS5 rare / absent cold MATCH | 3.09–3.19× / 2.68–3.13× | Cold SQL/shadow setup remains above target. |
| FTS5 rare / phrase reuse; rotating terms | 0.35× / 0.21×; 2.08–2.10× | 1,000 queries; rotating keys exceed decoded-cache capacity. |
| FTS5 broad cold / 50 complete warm scans | 4.47–4.66× / 2.97–3.03× | 60k rows; per-row VM cost and position/cache construction remain targets. |
| FTS5 cold phrase / boolean / prefix / rank | 5.72–5.90× / 2.84–2.92× / 3.34–4.10× / 2.10–2.14× | Complex queries still materialize selected terms and expression results. |
| FTS5 one- / sixteen-page merge request | 1.62–1.63× / 0.97–1.59× | Requested work is equal; whole-term overshoot and output layout can differ. |
| FTS5 complete resumption / optimize / native-started | 2.55× / 2.26–2.39× / 1.26–1.48× | Completion endpoints and short-step latency remain separate. |
| FTS5 default NORMAL / FULL / crisis inserts | 5.97–6.00× / 2.83–4.36× / 5.82–6.06× | 128 short commits for defaults; GC/I/O-sensitive flags remain in the analysis. |
| Contentless FTS5 memory insert / update / delete commits | 5.23–5.31× / 5.13–5.22× / 2.66–2.73× | Separate from ordinary-content write caches. |
| Contentless FTS5 NORMAL / FULL individual updates | 1.82–1.93× / 1.79–1.85× | Thirty commits; original timing conditions. |
| Contentless FTS5 NORMAL / FULL batch updates | 7.73–8.04× / 7.10–7.73× | 250 updates per transaction. |
| FTS4 original warm term / phrase / prefix | 2.76–2.81× / 1.88–1.91× / 3.67–3.77× | Small ordinary-content fixtures; distinct from large cache-history cases. |
| FTS4 memory insert / delete | 8.24–8.38× / 6.57–6.63× | Eager/write-cache materialization remains a target. |
| FTS5 original warm term / phrase / prefix | 2.88–3.03× / 2.94–3.03× / 3.08–3.13× | Small ordinary-content fixtures; distinct from large cache-history cases. |
| FTS5 memory insert / delete | 9.49–9.56× / 7.59–7.94× | Eager/write-cache materialization remains a target. |
| RTREE range / point / memory mutations | 3.38–3.39× / 2.35–2.44× / 8.19–11.26× | Node reuse, shadow SQL and forced reinsertion remain targets. |
| M1 dense / alternating 143-column encode | 2.10× / 2.30× | Wide encoding remains above target; all NULL-heavy/constant controls are retained. |
| M1 dense / alternating decode | 0.98× / 0.84× | Ownership and generic bounded decoding contracts are unchanged. |
| M1 short UTF-16 LE / BE to UTF-8 | 1.49× / 1.37× | Short conversion overhead remains. |
| M2 VFS file I/O / length / path | 1.00–1.04× | Database owner churn is 2.27×; generic churn is 58.12×. Different ownership contracts. |
| M3 hot owned / caller-buffer reads | 2.02× / 0.98× | Cold/cyclic and native ownership controls remain in the complete tables. |
| M3 WAL NORMAL batch / growing commits | 0.98× / 1.63–1.68× | FULL conservative PSOW controls remain separate. |
| M3 WAL FULL batch / growing commits | 1.01× / 0.56–1.10× | FULL conservative PSOW controls remain separate. |
| M4 owned seek / scan / index prefix | 1.29× / 1.58× / 1.43× | Native-owned diagnostic contracts are separate. |
| M5 held-read point / wide-16 / named-64 | 1.56–1.61× / 1.37–1.45× / 0.62–0.63× | String and owned UTF-8 input are retained; autocommit controls are separate. |
| M5 full SQL/tail / quoted-tail preparation | 1.40–2.75× / 1.66–3.43× | Full SQL ownership and decoding contracts retained. |
| M6 expression / lookup / narrow scans | 0.99–1.15× | Wide projection: 0.60×. |
| M7 sustained / short DML | 1.02–1.21× / 0.92–1.22× | Core mutation implementation is unchanged in this pass. |
| M8 queries execute / prepare | 0.53–5.32× / 1.47–10.98× | Range across retained scenarios; query iteration/planning and JSON remain targets. |
| M9 built-ins execute / prepare | 0.97–2.86× / 1.78–14.25× | Range across retained scenarios; query iteration/planning and JSON remain targets. |
| M10 scalar / aggregate / window callbacks | 1.59–1.74× / 2.97–3.07× / 1.61–1.68× | All fourteen API controls retained. |

The evidence retains 402 scenarios, 58 follow-up measurements and 130 hashed reports. The only main SQL-family increase above 10% in both pairs is the short
detail=column merge (+12.1% / +22.8%). Isolated original-condition repeats change
+8.9% / −14.0%; earlier preparation and SQL batch-insert flags also do not recur
in both follow-ups. No selected follow-up has an increase above 10% in both
paired repeats. Isolated cold-query and merge spikes remain, including a +42.8%
forced-GC merge sample-pair median. GC pauses do not explain the main column-merge
flag, and its cause is not established. This is evidence against a repeatable
regression in the covered cases, not a guarantee of unchanged latency everywhere.

The decoded cache retains at most 128 entries / 8 MiB of estimated payload. Encoded pages and reverse offsets each have separate eight-entry / 64 KiB payload caps, plus metadata; one search key is limited to 2 KiB and 64 split results. Repeated reads allocate less, but reverse admission increases first-query allocation and retained memory. Active borrowers, oversized documents, auxiliary views, ordinary-content write indexes and FTS4 memory are outside these cache bounds. M12 platform/reliability qualification, M13 optimization/release gates and M14 async API work remain open.

## Historical M10 snapshot

The following tables preserve the prior M10 optimization checkpoint, **not current
M11 measurements**. Its full suite passed 3,137 tests; extension work was still pending.

The [first M10 optimization report](performance-m10-optimization-1.md) records
SQLite source comparisons, allocation/algorithm changes, exact hashes and
regression follow-ups. The [M10 checkpoint tables](performance-m10-optimization-1-scenarios.md)
cover fourteen API cases, 30 built-in and 19 query scenarios in both phases,
and all 179 M1–M7 controls. The evidence manifest (`benchmarks/results/m10-opt1-evidence-manifest.json`)
hashes the retained measurements. [API coverage and adaptations](../milestones/milestones-m10.md)
account for all 957 header symbols. The [completion report](performance-m10.md)
retains the previous measurements and its pre-M10 baseline.

Slowdown is managed median / native median. Changes below compare managed elapsed
times directly with **completed M10**, using identical archived harnesses.
Allocations are per query for scans/aggregates/windows/sorts and per API iteration
otherwise. Native allocations are not measured.

### M10 API scenarios at that checkpoint

| Scenario | Native slowdown, two runs | Managed time change, two pairs | Managed bytes / operation |
| --- | ---: | ---: | ---: |
| Scalar callback | 1.52–1.55× | −4.6% / −5.4% | 0.2 |
| Scalar callback full scan | 1.66–1.74× | −11.5% / −12.7% | 171.1 |
| Aggregate callback, 1,000 rows | 3.12–3.13× | −42.8% / −42.9% | 3,836.9 |
| One callback window | 1.73–1.76× | −14.9% / −12.7% | 915,229.2 |
| Two callback windows | 1.61–1.66× | −0.9% / −4.0% | 1,681,021.2 |
| Custom-collation top-16 sort | 2.37–2.41× | −19.3% / −18.4% | 189,092.5 |
| Custom-collation DISTINCT | 2.89–3.01× | −97.3% / −97.3% | 139,828.8 |
| Custom-collation window partitions | 1.56–1.59× | −96.3% / −96.2% | 1,143,774–1,144,186 |
| Bind and column access | 0.94–0.98× | +5.8% / +0.8% | 64.1 |
| Column metadata | 0.29× | −0.8% / −0.9% | 0.0 |
| Trace scan | 1.08–1.14× | −6.4% / −8.5% | 250.9 |
| Progress scan | 1.00–1.02× | −1.3% / −7.8% | 350.7 |
| Client-data set/get | 1.67–1.75× | +6.6% / −3.1% | 0.0 |
| Format helper | 1.47–1.65× | −25.3% / −29.9% | 216.0 |

Aggregate allocation falls 89.5%, single-window allocation 24.6%, and formatting
allocation 68.2%. Custom DISTINCT and partitioning had quadratic hash buckets;
ordered comparison paths reduce their baseline 106–107× and 41–43× slowdowns.
Custom partitioning allocates about 8% more, a measured tradeoff for its much lower
CPU cost. No API timing rises above 10% in either final pair.

### Earlier-layer overview at that checkpoint

| Area | Current native slowdown | Assessment |
| --- | --- | --- |
| M1 dense / alternating 143-column records | Encode 1.95× / 2.16×; decode 0.99× / 0.84× | Wide encoding remains open; NULL-heavy header 0.84× / 0.94×. |
| M1 conversion / bounded decoding | Short UTF-16LE/BE 1.46× / 1.46×; generic decoders 1.39–2.66× | Mixed-class follow-ups 1.26–1.32×; isolated timing flags remain visible. |
| M2 VFS | File I/O/path/transitions 1.01–1.09× | Database owner churn 2.20×; generic owner churn 59.67×. |
| M3 reads | Owned hot lease 1.99×; caller-buffer hot 1.02×; cyclic 1.08–1.11× | Distinct ownership contracts retained. |
| M3 WAL NORMAL | Batch 0.98×; growing 300/3,000 commits 1.68× / 1.64× | Managed changes −1.6% to +0.6%. |
| M3 WAL FULL | Batch 1.00×; growing 1.25× / 1.28× | Conservative PSOW 0.98–1.11×; I/O-sensitive. |
| M4 B-tree | Original owned seek 1.30×, scan 1.63×, index prefix 1.41× | Native-owned diagnostics separately 0.98× / 0.64× / 1.13×. |
| M5 prepare | Point 1.62–1.81×; wide-16 1.40–1.42×; named-64 0.61–0.63× | Long UTF-8 tail up to 2.55×; full SQL 2.60×; quoted 3.47×. Longer flagged point/tail follow-ups do not reproduce increases. |
| M6 execution | Expression/lookup/narrow scans 1.03–1.12× | Wide projection 0.60×; sparse parameters 0.34×. |
| M7 DML | Sustained 1.02–1.18×; short 0.93–1.25× | Sustained managed changes −1.2% to +0.6%; NORMAL/FULL retained. |
| M8 queries | Execute 0.53–4.93×; prepare 1.47–11.45× | Ranking windows improve 11.7–13.2%; aggregation 7.4–7.5%; ordinary frames 7.0–7.5%. |
| M9 built-ins | Execute 0.97–3.04×; prepare 1.76–13.44× | JSON/JSONB aggregation improves about 10%/9%; integer formatting 9.4–11.9%. |

Paired follow-ups do not reproduce the original >10% flags in JSON preparation/
construction, mixed comparison, long decimal conversion, UTF-8 point/tail prepare,
ADD COLUMN or CREATE INDEX. Additional codec runs have isolated flags in different
cases. A shuffled-index follow-up rises 83.9% in managed time while native rises
93.4%, with slowdown 1.00×. All flags and both engine times are retained. There is
no established repeatable engine-specific >10% regression; smaller changes and
allocation tradeoffs remain, so this is not a zero-regression guarantee.

Next targets are remaining aggregate dispatch and general query iteration,
custom-collation automatic joins/IN sets and persistent index binding, window
input/result retention, auxdata/result handling and direct formatting output.
Wide records, owned cursors, full UTF-8 SQL/tail ownership, growing NORMAL WAL,
advanced queries, JSON and virtual-table preparation remain open. These warm local
results do not qualify other platforms, cold caches or concurrent workloads.

## Historical M9 optimization snapshot

The tables below preserve the previous M9 pass for comparison. **They are not the
current M10 measurements.** Their baseline is the first M9 optimization pass; the
current tables linked above compare with the completed M10 engine. The
[second M9 optimization report](performance-m9-optimization-2.md) retains full context,
allocations and its 69-report manifest. That build passed 3,089 tests.

### Earlier layers at M9

| Layer/scenario | Current native slowdown | Assessment |
| --- | --- | --- |
| M1 dense / alternating 143-column records | Encode 2.21× / 2.04×; decode 0.99× / 0.83× | Wide encoding remains open; NULL-heavy header 0.84× / 0.93×. Original fixtures retained. |
| M1 numeric/text conversion | Decimal affinity UTF-8 1.04× / UTF-16LE 1.06×; short UTF-16LE/BE→UTF-8 1.50× / 1.45× | Source unchanged. Short/opposite-endian conversion remains open. |
| M2 VFS | File I/O/path/transitions 1.02–1.10× | Held database lock 2.00×, database owner churn 2.30×; generic owner churn 53.05×. |
| M3 reads | Caller-buffer hot/range 1.07× / 1.08×; owned hot lease 1.99× | Owned hot repeats 2.02–2.04×; cyclic owned read 1.12×. Ownership contracts remain separate. |
| M3 NORMAL | Batch 0.94×; growing WAL 1.34–1.37× | Growing transactions remain above target. |
| M3 FULL | Native-default batch 0.98×; 300 commits 1.16×; 3,000 commits 1.26× | I/O-sensitive. Conservative PSOW: 0.96× / 1.05× / 1.03×. All repeats retained in raw reports. |
| M4 original B-tree controls | Owned seek 1.26×, scan 1.57×, index-prefix seek 1.42× | Prefix repeats 1.40–1.41×. Native-owned diagnostics are separate: seek 0.98×, scan 0.63×, index 1.13×. |
| M5 preparation | Point query 1.59–1.63×; wide-16 1.39–1.41×; named-64 0.62–0.64× | String/UTF-8 and held-read/autocommit controls retained. |
| M5 original owned UTF-8 tails | Long tail up to 2.71×; full-SQL diagnostic 2.75×; quoted tail 3.45× | Complete SQL and tail bytes/offsets retained. Short batches remain GC-sensitive. |
| M6 execution | Expression/lookup/narrow scan 1.00–1.08× | Wide projection 0.61×; sparse parameter metadata 0.37×. |
| M7 sustained DML | 1.01–1.15× | All DML, maintenance, NORMAL and FULL controls retained. |

Hot pager reads and index-prefix seeks initially rose 14.7%/18.7% in managed time,
alongside native increases; their repeat changes were +0.5%/+0.0% and +0.9%/−0.2%.
Short shuffled index creation varied substantially in both engines. Additional pairs
gave −2.3%, −9.5%, +86.7% managed changes against −2.7%, −7.2%, +96.3% native changes;
their native slowdown ratios were 1.02–1.06×. The report retains every flagged run,
the earlier +15.8%/+8.3% follow-ups and other transient flags. No stable engine-specific
>10% regression is established; this is not a claim of zero variation.

### M8 query scenarios at M9

| Query | Execute slowdown | Prepare slowdown | Managed execute change primary / repeat |
| --- | ---: | ---: | ---: |
| scan | 0.71–0.71× | 1.63–1.71× | +1.8% / +4.4% |
| aggregate | 4.42–4.60× | 3.12–3.13× | +0.4% / +0.5% |
| sort_top100 | 2.57–2.58× | 2.10–2.12× | +1.0% / -1.6% |
| join | 2.83–2.86× | 10.86–11.14× | +1.2% / +1.7% |
| left_join | 4.31–4.40× | 5.37–5.55× | -1.3% / -0.5% |
| full_join | 1.56–1.60× | 4.22–4.23× | -0.1% / -0.3% |
| distinct_collation | 0.98–1.00× | 2.13–2.21× | +3.4% / -2.1% |
| covering_range | 2.07–2.19× | 3.61–3.62× | +1.2% / +0.9% |
| expression_index | 2.13–2.19× | 3.68–3.85× | -5.7% / -0.1% |
| partial_index | 2.65–2.74× | 3.92–3.93× | +2.8% / +1.0% |
| or_in | 3.46–3.50× | 3.72–3.77× | -0.7% / -2.1% |
| correlated_subquery | 4.79–4.99× | 4.06–4.13× | +0.6% / -0.3% |
| derived_table | 5.07–5.44× | 3.45–3.47× | +1.2% / -2.5% |
| union_all | 2.84–3.06× | 4.33–4.59× | -1.2% / -3.1% |
| intersect | 0.53–0.53× | 2.79–2.79× | -1.1% / +1.3% |
| cte_materialized | 4.22–4.24× | 3.90–3.95× | +1.8% / +0.1% |
| recursive_cte | 1.55–1.55× | 3.32–3.35× | +3.6% / +1.0% |
| window_rank | 1.84–1.92× | 1.48–1.49× | +3.6% / +0.9% |
| window_frame | 1.30–1.31× | 1.69–1.72× | +1.2% / +0.9% |

All M8 preparation allocations match the previous verified build. Complex query
execution and planning remain open targets; this M9 pass does not claim to resolve them.

### M9 built-in scenarios at M9

| Scenario | Execute slowdown | Prepare slowdown | Managed execute change primary / repeat | KiB/execution before → after |
| --- | ---: | ---: | ---: | ---: |
| core_text | 0.97–1.00× | 3.86–4.08× | +2.1% / +0.4% | 192.0 → 192.0 |
| core_numeric | 1.04–1.09× | 3.88–4.05× | -4.9% / -6.2% | 0.0 → 0.0 |
| concat | 1.00–1.01× | 2.87–3.01× | +4.3% / -0.5% | 208.0 → 208.0 |
| unicode | 1.31–1.37× | 3.80–4.11× | -14.2% / -14.2% | 944.4 → 320.4 |
| format_integer | 1.67–1.71× | 3.06–3.25× | -23.3% / -25.6% | 1936.3 → 784.0 |
| format_real | 2.37–2.40× | 2.62–2.84× | -0.9% / +1.0% | 1860.7 → 1860.7 |
| date_parse | 1.56–1.61× | 2.75–2.86× | +1.6% / -1.2% | 384.0 → 384.0 |
| date_format | 1.09–1.13× | 2.46–2.59× | -0.5% / -0.6% | 648.5 → 648.5 |
| date_diff | 1.16–1.22× | 2.79–2.92× | -0.0% / +0.0% | 0.7 → 0.7 |
| json_text_extract | 1.72–1.79× | 3.25–3.33× | +0.7% / -2.8% | 456.5 → 456.5 |
| jsonb_extract | 1.46–1.54× | 3.22–3.43× | -3.7% / -1.1% | 272.0 → 272.0 |
| json_operators | 1.77–1.80× | 2.25–2.32× | -1.5% / -3.4% | 1144.5 → 1144.5 |
| json_construct | 1.65–1.69× | 3.07–3.10× | -26.9% / -28.7% | 2992.0 → 800.0 |
| jsonb_construct | 2.48–2.58× | 3.00–3.27× | -16.1% / -16.7% | 3648.0 → 1456.0 |
| json_validate | 1.54–1.54× | 3.74–3.99× | -0.5% / -0.6% | 648.5 → 648.5 |
| json5 | 1.08–1.26× | 2.77–2.84× | +0.4% / +2.0% | 0.6 → 0.6 |
| json_mutate | 2.10–2.11× | 3.43–3.49× | -8.3% / -8.8% | 3285.4 → 2133.4 |
| jsonb_mutate | 1.98–1.99× | 3.34–3.44× | -15.6% / -16.6% | 2585.9 → 1433.8 |
| json_patch | 2.70–2.78× | 2.86–3.10× | -0.5% / +0.4% | 3330.2 → 3330.2 |
| json_insert_array | 1.93–1.96× | 3.40–3.46× | -10.2% / -13.7% | 3092.1 → 2004.0 |
| json_pretty | 1.99–2.02× | 5.14–5.84× | -16.1% / -16.0% | 204.5 → 118.5 |
| json_aggregate | 2.01–2.02× | 2.78–2.88× | -12.3% / -13.1% | 5636.2 → 4196.2 |
| jsonb_aggregate | 2.15–2.15× | 2.77–2.83× | -10.0% / -9.2% | 5684.2 → 4244.2 |
| json_window | 2.33–2.38× | 1.69–1.74× | -7.7% / -4.5% | 147.8 → 141.9 |
| json_each | 2.97–3.05× | 12.70–13.01× | -11.3% / -14.8% | 232.2 → 99.9 |
| json_tree | 1.89–1.99× | 10.96–11.33× | -12.0% / -10.5% | 192.9 → 89.3 |
| jsonb_each | 2.58–2.66× | 5.30–5.65× | -8.8% / -12.3% | 5.2 → 4.0 |
| jsonb_tree | 1.97–2.07× | 5.39–5.70× | -8.8% / -10.8% | 6.2 → 4.4 |
| pragma_tables | 2.73–2.75× | 3.40–3.56× | +1.2% / +3.6% | 11.6 → 11.6 |
| pragma_indexes | 1.36–1.37× | 4.33–4.48× | -0.6% / -1.7% | 8.6 → 8.6 |

Correlated `json_each` uses 64 TEXT documents; `json_tree` uses 32 JSONB documents.
The small `jsonb_each/tree` fixtures take constant TEXT input and select different
columns. They do not form a controlled input-format comparison. Tiny constant cases
retain their original short timing batches.

Remaining priorities are JSON path bytes and TEXT parsing/cursor pipeline costs,
single private JSON edit buffers and merge-patch member traversal, canonical JSONB
construction, bounded printf output storage, and aggregate operand frames. Integer
formatting still costs 1.67–1.71× and real formatting 2.37–2.40×; the exact floating
algorithm was preserved. Earlier priorities remain wide records, owned B-tree scans,
lock ownership and advanced-query planning/execution. Full source comparisons and
the next experiment for each target are in the optimization report. These warm local
measurements do not certify other platforms, cold caches or concurrent workloads.
