# M17.12–M17.14: lock ownership, bounded codecs and final qualification

Implementation and qualification on local macOS arm64, .NET 10.0.12 / SDK 10.0.401 and
pinned SQLite 3.54.0. The immediate anchor is `m17-late-c23` (`ee3150d7`);
the fixed M17 anchor remains `m17-c10-control` (`3dba8898`).
Numerical gates are closed only from complete clean paired measurements.
All five cumulative counts require both unrounded ratios below the threshold.

**Ten of fourteen checklist items are complete.** The three-lock numerical
gate, two-codec numerical/protected-control gate, regression gate and global
448/448-under-2× gate remain open. C3 retains the safe lock and continuation-bit
changes; C2, C4 and C5 experiments are rejected. This is not full milestone
completion or a no-regression certification.

## Lock source comparison

SQLite `os_unix.c:unixLock` returns immediately when a handle already holds a
sufficient database lock. Its inode `nShared` ownership path can reuse an
existing process reader without acquiring the pending byte again.
`pager.c:pagerLockDb` and the WAL read/write/checkpoint lock paths preserve
separate database, read-mark, writer and checkpoint windows.

PumaDB's production `TryLockDatabaseShared` has the same process-reader reuse.
Its generic byte-range API has a different observable obligation: an explicit
pending-byte lock must detect an external pending-byte owner even when another
local reader owns the shared range. Replacing that request with database-lock
reuse would change the generic API's result. No identity, pending-byte, WAL
read-mark or writer/checkpoint call is removed from its required window.

C1 removes the redundant disposed-state test after a volatile live ownership
proof, combines conflict/coverage scans and updates exact owner intervals in
place. Fragmented native reconciliation uses at most 32 stack endpoints, with
one checked array for larger owner sets, instead of allocating a sorted tree.
Dispose clears the published ownership proof before closing the descriptor;
partial unlock invalidates it. Generic locking retains exact lock-type
semantics, including downgrades.

The first clean 28-case comparison (`docs/performance/performance-m17-finish-c1-locks-scenarios.md`)
contains every original VFS control, pager policy and maintenance case.
Already-held generic locks improve about 11%; production database churn is
approximately 1.7–1.9×. First-reader acquisition/release stays about 1.08×.
The generic churn diagnostic remains approximately 56×, around 510 ns versus
9 ns per iteration; all are zero-allocation operations.

Observed kernel counters (`docs/performance/performance-m17-finish-c1-syscalls.md`) distinguish
actual process-wide syscall totals from public dispatch counts. Both engines
show four kernel calls per first-reader acquire/release, and neither production
churn path adds calls above the empty observer window. Generic managed churn
adds two per iteration. The external pending-owner test confirms why these
calls cannot be omitted under the original contract. These instrumented
measurements do not replace clean timings or waive the original numerical miss.

The first batch passes 86 focused ownership, VFS, WAL-failure, moved-file,
SHM and storage-fault tests. New tests cover eight-owner randomized ranges,
dispose/reopen, partial unlock, exact downgrade, native byte-by-byte probes
of fragmented ownership, deferred descriptor closes and external pending owners.
Native probes cover both the bounded stack and larger-array reconciliation.

The ARM64 comparison (`benchmarks/results/m17-finish-c3-code-comparison.json`)
captures the frozen native driver and both complete managed VFS families.
The native `pumadb_vfs_run` hoists mode selection before the held-lock loop;
managed `Managed` returns to its switch each iteration and retains interface
dispatch. Both paths use indirect calls. Native `unixLock` checks its held
level before establishing a stack frame, while the managed hot methods retain
a frame. These are observed instruction differences, not measured percentages
of total CPU time. Generic `TryLock` shrinks from 436 to 96 bytes after extracting
the slow helper; `TryLockDatabaseShared` shrinks from 84 to 52 bytes. Those are
individual method sizes, not totals for all reachable slow paths.

The unchanged original fixture remains the acceptance contract. Its operation
switch and call costs are particularly visible at approximately **1.78 ns**
managed versus **0.89 ns** native for held locks. No benchmark edits or overhead
subtractions turn those cases into passes. The higher generic-churn ratio has
a separate kernel/ownership cause, confirmed by the pending-owner test.

## Codec source comparison and experiments

SQLite `util.c:sqlite3GetVarint` uses unrolled XOR continuation removal;
`sqlite3VarintValue` omits consumed-length computation when the caller does not
need it. The native reader assumes accessible input. PumaDB's public span
reader must additionally reject every truncated prefix without reading the
following page. Record readers also retain serial-type, width and payload
validation, signed values, byte order and owned-result contracts.

ARM64 output shows that the JIT already removes the apparent duplicate first
byte read in the former short-span fallback. The remaining path duplicates
the long and short decode bodies and branches on nine-byte availability;
short spans then test each continuation length. Caller array-index and span
construction checks also remain in the unchanged representative benchmark.
Generated-code runs preserve the complete primitive family and are diagnostic
only; incomplete listings do not supply claimed code sizes.

C2 tested one bounded XOR decoder shared by `Read` and `TryRead`, allowing
constant nine-byte callers to discharge individual checks. It was **rejected**:
the exact-span improvement came with **19.8 / 26.3%** more managed time for
six/seven-byte decoding. Its complete 84-case record (`docs/performance/performance-m17-finish-c2-codecs-scenarios.md`)
remains available.

C3 retains both original bounded paths and explicitly tests continuation bits.
Generated ARM64 now uses `tbz` where the former code used a compare plus branch.
The [complete 84-case ablation](performance-m17-finish-c3-codecs-scenarios.md)
has no repeated >10% time or ratio flag. Exact-span decoding is **1.610 / 1.753×**;
packed headers improve to **2.302 / 2.268×** and remain above the gate.
Prepared narrow ordered/unordered SQL scans improve about **5–8%**; index-prefix
seeks are essentially unchanged. Owned B-tree scans retain a small **4.9 / 5.1%**
time increase for review; there is no claim of uniform consumer speedup.

C4 moved two-byte termination before the nine-byte guard. It was **rejected**:
packed-header gains were inconsistent, exact-span decoding crossed 2× in one
pair, and wide numeric record encoding increased **16.9 / 16.3%**.
The complete C4 record (`docs/performance/performance-m17-finish-c4-codecs-scenarios.md`) includes
those findings and native-ratio flags. The final source restores C3.

Native differential tests cover width boundaries, random/noncanonical bytes,
every truncated prefix and untouched short destinations. The new Darwin
guard-page fixture places exact and truncated spans immediately before
inaccessible memory. All 253 affected codec/B-tree cases pass. Public record
decoding already bypasses generic varint dispatch for one-byte serial types;
SQLite's `getVarint32` macros likewise specialize those fields. Therefore the
packed microbenchmark's ratio is not a whole-record or SQL throughput ratio.

The original checked fixture still constructs one span per value from several
arrays. Removing fixture indexing in its existing diagnostic does not reliably
improve packed headers, so caller validation alone is not established as the
cause. Safe remaining targets are a bounded sequential header reader and
caller-code layout/inlining investigation with complete-family controls.
Neither a larger input span nor unchecked access is an acceptable substitution.

## C3 complete qualification

The clean C3 engine is
`96d37f2105787b9d725fec69ca663e1353cd0cbce0977fd007745e0bad538e08`.
The complete correctness suites pass **4,005 engine / 13,611 parity tests**.
Eight engine cases are new. The three explicit engine experiments and 188
parity exclusions are unchanged by name against the preceding C23 test receipts.
Release builds have zero warnings and errors.

| Cumulative threshold | C3 fixed history / 448 | Fresh C10 / 448 | C3 immediate history / 448 | Fresh C23 / 448 |
|---|---:|---:|---:|---:|
| <1× | 82 | 78 | 81 | 77 |
| <1.2× | 176 | 163 | 174 | 176 |
| <1.6× | 257 | 232 | 256 | 254 |
| <2× | 342 | 284 | 338 | 343 |
| <5× | 440 | 437 | 440 | 439 |

The [fixed ledger](performance-m17-finish-c3-ledger.md) closes **61/165**
initial misses, retains **104**, and records **two new misses** among the 283
original controls. Only **one of the five assigned lock/codec targets** passes
in both complete histories: exact-span decoding. Generic already-held locks
improve about 11%, but remain just above 2× in the full matrices. Packed headers
remain **2.496 / 2.401×** in the fixed history. No rounding is used to close a gate.

| Assigned target | Fixed-history current slowdown × | Immediate-history current slowdown × | Result across both histories |
|---|---:|---:|---|
| Generic already-held shared lock | 2.0027 / 2.0026 | 2.0082 / 2.0033 | Open |
| Generic shared-owner churn | 58.2102 / 56.2162 | 56.1026 / 57.4689 | Open; contract difference retained |
| Database already-held shared lock | 2.0014 / 2.0014 | 1.9980 / 2.0104 | Open |
| Packed record-header decoding | 2.4960 / 2.4014 | 2.5198 / 2.2697 | Open |
| Exact-span page-edge decoding | 1.6563 / 1.7433 | 1.9272 / 1.7597 | Below 2× |

All [22 retained populations](performance-m17-finish-c3-overview.md), the
separate 91-case default API/query/extension population, 92-case default
foundation population, 30 clean maintenance cases and 30 instrumented
maintenance cases are complete. Eight [pager probes](performance-m17-finish-c3-pager.md),
seven [kernel/dispatch observations](performance-m17-finish-c3-syscalls.md)
and 28 retained work profiles (`docs/performance/performance-m17-finish-c3-work.md`) remain
separate from clean acceptance. Pager foreground/checkpoint call counts,
requested bytes, WAL sizes and sync policies match C23.

The [review ledger](performance-m17-finish-c3-regressions.md) retains every
repeated >5% observation, >10% flag, cold increase and new threshold crossing.
The immediate original matrix flags alternating 143-column encoding at
**+15.7 / +15.2%**, several FTS lookups/merge steps, shuffled index creation and
generated-column transfer. This is **not** a no-regression qualification.

Attribution distinguishes the observations:

- Alternating-row allocation stays **312 B/op**, with **26 Gen0 collections**
  over each seven-sample measurement on both engines. Those totals do not
  explain the time gap; per-sample pauses were not measured by this fixture.
- FTS `step-1` has no measured GC pause. Generated transfer has similar
  recorded pauses before/after. Neither gap can be assigned to GC without
  further evidence.
- Shuffled index creation increases **70.4 / 100.2%** in managed time while
  its native ratio changes **−4.1 / +2.0%**: both engines became slower.
  The original timing flag remains, without claiming a PumaDB-only cause.
- Tiny-budget GROUP BY preparation increases from **2.728 / 2.734 µs** to
  **3.021 / 3.185 µs**. Its complete query times increase less than 1%;
  allocation and measured spill work are unchanged. LEFT JOIN preparation
  also has a separate flag.
- Default-runtime and cold histories are separate populations. Successful
  startup or clean maintenance follow-ups do not erase the original flags.

The original checkpoint evidence (`benchmarks/results/m17-finish-c3-checkpoint-evidence.json`)
is retained separately from the
final source/test/native/raw evidence (`benchmarks/results/m17-finish-c3-evidence.json`).
Unmet numerical and regression obligations remain open. This work does not
close M12–M16 obligations.

## Numeric-store follow-up

C5 tests exact one/two-byte stores in the private numeric staging writer.
SQLite's `OP_MakeRecord` intentionally uses eight-byte stores into its seven-byte
overrun area; the existing managed writer follows that design. The experiment
specializes common small integer widths to avoid a variable shift and stores
overlapping the next field, while retaining bounded eight-byte scratch stores
for other widths. It changes no serial type, header, owned result or buffer
suffix. Existing tests rotate every signed width through final payload
positions and check header/pool boundaries, late text fallback and size errors.
The complete 84-case comparison (`docs/performance/performance-m17-finish-c5-codecs-scenarios.md`)
rejects this experiment: dense numeric encoding increases **13.5 / 15.3%**
in managed time, and alternating rows increase **29.4 / 9.1%**. The additional
width branches do not establish an improvement over SQLite's wide-store design.
C5 is absent from the restored production source. All 253 affected tests pass;
the restored C3 engine and both complete-suite test assemblies match the
previously recorded hashes.

## Complete-family follow-up and remaining regressions

The additional [complete 448-case history](performance-m17-finish-c3-followup-scenarios.md)
uses the same C23/C3 engines, fixtures, warmups, native helpers and reversed
schedule. It does not replace either original qualification.

| Cumulative threshold | Follow-up C3 / 448 | Follow-up C23 / 448 |
|---|---:|---:|
| <1× | 79 | 81 |
| <1.2× | 185 | 181 |
| <1.6× | 257 | 259 |
| <2× | 344 | 341 |
| <5× | 440 | 439 |

| Original immediate-history flag | Original managed change % | Follow-up managed change % | Disposition |
|---|---:|---:|---|
| Alternating 143-column owned encoding | +15.7 / +15.2 | −3.7 / −0.9 | Earlier increase not repeated; retained |
| Shuffled index creation | +70.4 / +100.2 | −5.8 / −0.8 | Both engines slowed in original; cause unresolved |
| FTS absent cold | +10.0 / +29.0 | +1.5 / −6.8 | Earlier increase not repeated; retained |
| FTS rank cold | +24.2 / +12.8 | +7.8 / +13.9 | No repeated >10% follow-up; attribution unresolved |
| FTS common LIMIT with column | +19.2 / +26.0 | −5.4 / −11.2 | Earlier increase not repeated; retained |
| Generated transfer without index | +11.5 / +14.7 | −9.2 / −9.6 | Earlier increase not repeated; retained |

The restored encoder source is unchanged from C23. Complete separate-log
captures show the same validated sizes for individual/grouped `EncodeCore`
(4,404/5,632 bytes), `RecordBench.Managed` (404 bytes) and one-byte serial
writing (1,604 bytes). `WriteNumeric` fails the strict listing completeness
check and has no validated size. Equal sizes, unchanged allocation and a
successful repeat do not establish identical CPU behavior or prove the original
increase was harmless. The rejected narrow-store experiment is retained as
negative evidence against that proposed change.

Other flags remain or appear in the follow-up. Exact-span encoding increases
**15.5 / 12.2%** in time while still beating native (**0.757 / 0.655×**).
Boolean-cold and prefix-cold lookup times increase in both pairs. FTS merge
`step-1` and `step-column` retain repeated ratio increases; `step-16` and
native-resume ratios also increase. Several managed-time changes reverse
direction between pairs, while native time changes substantially. Generated
stored/narrow transfer has ratio flags. These observations remain open rather
than being assigned a speculative GC, syscall or code-layout cause.

The fixed ledger's two newly failing controls are growing-WAL FULL against
native-default (**2.977 / 1.188×**) and `common-desc-none`
(**2.070 / 1.825×**). Growing-WAL FULL has a **440 / 123 ms** managed batch
versus **148 / 104 ms** native in that history. Its immediate and follow-up
ratios are below 2×, and the conservative-PSOW comparison and pager work counts
remain near parity. The first fixed pair still fails: unchanged work does not
prove unchanged latency. The distinct backup page-size contracts also remain
explicit in the full matrix and maintenance reports.

Across **28 recorded populations**, the review ledger retains **88 repeated
>5% review candidates**, including **35 with a >10% field in both pairs**,
**25 newly failing <2× observations**, and **15 cold observations**.
Populations overlap; these are observations, not distinct original scenarios.
Preparation, elapsed time and native-ratio flags remain separately identified.
The regression gate cannot be closed from these histories.

## Remaining optimization work

| Target | Established evidence | Next bounded experiment |
|---|---|---|
| Packed headers | Continuation-bit branches help; one-byte record fields already bypass generic varints; safe span bounds remain | Sequential bounded header traversal and caller inlining/layout, preserving the complete 69 primitive controls and SQL/B-tree consumers |
| Held locks | The live-proof check is small; frame, interface dispatch and per-iteration driver switch remain | Measure production caller specialization and leaf-return code generation separately; keep the original driver and its gate unchanged |
| Generic ownership churn | Two extra kernel calls enforce an independently observable pending-byte request | Preserve the generic contract; optimize registry work only when native coexistence still passes. Production database reuse is already implemented |
| Encoding controls | Allocation/encoder source unchanged; narrow-store pilot loses | Attribute dispatch/layout and timed pauses before changing representation; retain dense, alternating and NULL-heavy controls |
| Regression controls | Original and repeated FTS/transfer/page-edge/WAL histories disagree in some cases; several ratio flags persist | Isolate complete-family work and native-time differences; require two-pair improvements and all protected controls before accepting another change |
| Largest remaining engine gaps | The fixed ledger ranks full FTS merge, descending/common scans and cold postings ahead of nanosecond primitives in absolute excess time | Resume bounded persisted merges and streaming postings under the existing M17.6–M17.8 gates |

In the fixed history, **176/448** pass the overall <1.2× goal and **257/448**
pass <1.6×. **342/448** pass <2×, leaving 106 misses including the two new
controls. Eight fail <5×. Counts are cumulative and unweighted; the result does
not imply a workload-wide speedup. The immediate history has fewer <2× passes
than its fresh C23 control, so the lock/codec improvements do not justify a
claim of overall performance improvement.

## Reproduction and evidence

All builds, tests, timings and profiles ran serially. Clean C3 binaries were
restored after the C5 rejection; the engine and both test assemblies match the
hashes used for the complete correctness run. Eight new test cases cover
ownership/native coexistence and bounded page-edge decoding. No test exclusion,
budget, warmup, checkpoint or durability setting changed.

```sh
dotnet build PumaDB.slnx -c Release --no-restore -p:UseSharedCompilation=false -nodeReuse:false -m:1
python3 tools/qualify-m17-finish.py --archive artifacts/performance/m17-finish-c3 --prefix m17-finish-c3
python3 tools/run-m15-foundations.py --baseline artifacts/performance/m17-late-c23 --current artifacts/performance/m17-finish-c3 --prefix m17-finish-c3-followup
python3 tools/report-m17-finish.py --prefix m17-finish-c3 --followup m17-finish-c3-default-foundations m17-finish-c3-maintenance-clean m17-finish-c3-maintenance m17-finish-c3-followup
python3 tools/report-m17-finish-code.py --prefix m17-finish-c3
```

Use a new prefix/archive to collect another history; existing completed
receipts are preserved. The qualification runner resumes completed populations
instead of overwriting them. [All 22 retained populations and family metrics](performance-m17-finish-c3-overview.md)
include preparation, first row, complete execution, cold samples, allocation,
GC observations and sample dispersion. The
original matrix (`docs/performance/performance-m17-finish-c3-qualification-scenarios.md`) and raw
sidecars retain transaction p95/p99 observations. These are separate from the
[pager](performance-m17-finish-c3-pager.md),
[kernel-call](performance-m17-finish-c3-syscalls.md), and
instrumented work (`docs/performance/performance-m17-finish-c3-work.md`) diagnostics.
SQLite source comparisons use the pinned
[`os_unix.c`](../../vendor/sqlite/source/src/os_unix.c),
[`pager.c`](../../vendor/sqlite/source/src/pager.c),
[`wal.c`](../../vendor/sqlite/source/src/wal.c),
[`util.c`](../../vendor/sqlite/source/src/util.c) and
[`vdbe.c`](../../vendor/sqlite/source/src/vdbe.c).
