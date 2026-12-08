# M16.6–M16.10 execution and storage transfers

Implementation and assessment complete; final C24 qualification and residual gates are in the [completion report](performance-m16-execution-completion.md). Baseline is committed M16.0–.5 C14 (`7158cf5c61d3efa8875718414d9a75e5aae7f4c3ea444c018ae0a8dde968505e`) at commit `4229315`. Local macOS arm64, pinned SQLite 3.54.0. All builds, tests and elapsed jobs run serially. The original 448 denominator and previous supplemental/startup controls remain unchanged.

## Checkpoints

- C1: bounded integer/NULL projection execution and temporary lifetime reuse. Two new tests found a NULL accessor mistake and an active-registration disposal mistake in the test; fixed in C2. Failed TRX and source archive retained.
- C2: 26 focused tests passed. Numeric pairs (`docs/performance/performance-m16-execution-c2-numeric.md`): long/dense arithmetic ~10–13% faster; mixed fallback near baseline. Three repeated preparation flags led to removal of unnecessary compiler hash/set/list bookkeeping.
- C3: bounded numeric hash grouping, preserving prefix accumulator state and sorting only the remaining tail on exhaustion; no replay or partial floating-sum merging. Descending grouping contiguity and direct covering operands. 42 focused tests passed. Pairs (`docs/performance/performance-m16-execution-c3-groups.md`): low-cardinality 10k groups 0.939/0.998×, ~75–77% faster; descending groups 1.810/1.808×, ~91% faster; no repeated >10% flags.
- C4: projected ORDER BY ordinals share result storage; accepted top-K replacements recycle private evicted owners. Hidden keys, PMA envelopes, subtype tags and custom comparisons retain the general paths. 21 focused tests passed. Pairs (`docs/performance/performance-m16-execution-c4-sort.md`): reverse input top-100 ~15–16% faster, 2,170,472→23,384 B/op at 10k. Other shapes smaller gains; 10k window control +6% requires final recheck.
- C5/C6: packed owned RTREE snapshots, byte-accounted branch/leaf LRU, lazy demanded-coordinate reads, bounded-depth ordinary traversal and existing scored queue semantics. C5 integrity/rollback tests exposed stale-cache reads; corrected by rechecking image version at integrity entry/read boundaries. C6 passed all 11 existing RTREE tests. Pairs (`docs/performance/performance-m16-execution-c6-rtree.md`): broad 10k ~31% faster, LIMIT 1 ~62% faster; empty/selective/point regressions were not accepted and prompted C7 changes.
- C7: removed duplicate RTREE cache checks, queue allocation on ordinary reads, per-candidate ticks and repeated SQL-cell comparisons. Added synchronous record metadata projections for length/octet_length/typeof with complete record validation and owned public results. New tests covered UTF-16, short ALTER records, owned BLOBs, tiny/zero RTREE caches and corruption. 31 tests passed; one test expected the wrong exception class for invalid encoding, corrected afterward.

The first supplemental fixture run failed because unordered RTREE LIMIT 1 selected different rowids; the fixture now projects constant 1. Original failed log and incomplete manifest are retained. No unordered rowid identity is asserted.

## Source comparison

Static numeric execution follows SQLite `vdbe.c` integer arithmetic and existing `IntegerArithmetic` overflow helpers, with private scratch and commit-on-success. Unsupported types/overflow execute the original projection without callback speculation. Register lifetimes follow `expr.c` temporary release. The alternative NumericProgram assumes boxed VM values, which this implementation does not use.

Grouping reuses `ScanAggregate`/`SumAccumulator` (`func.c` sumStep semantics), rather than alternative boxed register states or whole-input replay. The charged prefix holds at most 128 groups and at most half the operator budget / 256 KiB; the remaining sorter receives the unused budget. Ordered/percentile/custom paths remain separate.

Sorter ownership adapts alternative shared projected-key positions and survivor recycling to the current stable-sequence heap and PMA spool. Packed RTREE nodes own shadow scalar data; recyclable pager spans are never retained. Mutation nodes remain decoded copies with existing mapping owners, height-preserving underflow reinsertion and split logic.

C7 paired RTREE/record checks have no repeated >10% flags. Broad RTREE is 1.585–1.608×, coordinates 0.995–1.001×, and LIMIT 1 1.315–1.452× at 10k. Selective reads recovered to baseline or faster. Metadata reads cost 0.720–0.874× with zero per-query allocation, versus 2.8 MB/op before; full owned-BLOB controls remained stable.

C8 adds bounded ascending literal-IN probes, reusing a validated leaf and falling back to a rooted seek for gaps or any image change. The complete engine suite caught integer-coordinate precision loss in a conditional expression (`int`/`float` common type); C9 explicitly widens the integer to double before selection. The failing test/source/log remain preserved.

C9 passes 3,697 engine tests and 13,611 parity tests with the unchanged 188 parity
skips. C10–C12 investigate dynamic compilation and tighten static register reuse.
C13 restores the old RTREE cache byte envelope independently of sorter memory;
an explicit zero cache disables admission. C14 fixes a newly reproduced UTF-16
hash-prefix/spilled-tail ordering defect. The failing UTF-16LE/BE tests returned
four groups instead of three; both comparers now use the connection encoding.
C14 passes 3,699 engine tests and the same parity suite.

The C14 combined cohort (`docs/performance/performance-m16-execution-c14-layers.md`) retains long
numeric gains of 11–14%, low-group gains of about 74%, descending-group gains of
about 90%, and 32–35% faster bounded rowid sets. Its repeated sparse-scan and
empty-RTREE flags remain recorded. The default-runtime cohort (`docs/performance/performance-m16-execution-c14-layers-default.md`)
also flags the short empty and exact-point RTREE cases. C15 scans rejected packed
cells locally, storing a continuation only on yield/descent, and avoids an
intermediate array for the exact-point shadow lookup. The original rows remain
separate from subsequent qualification.

C15 also tests the deferred-record shortcut before ALTER TABLE adds a missing
stored field, then separately checks the default-value fallback. All three
encodings exercise the shortcut directly. The full suites pass unchanged.

The C15 JIT diagnostic (`docs/performance/performance-m16-execution-c15-tier-diagnostic.md`) reproduces
numeric default-runtime costs with fresh native/control/candidate processes.
ARM64 attribution (`benchmarks/results/m16-execution-c15-jit-attribution.json`)
shows the new numeric loop at 2,516 bytes in instrumented Tier0, with 30 profile
helper sites and three patchpoints, versus 976 bytes in Tier1. The projected-key
comparer has 16 profile sites and one patchpoint in its 1,556-byte Tier0 version,
versus 976 bytes in Tier1. This is generated-code/JIT evidence, not a sampled
percentage of total CPU. Instrumented times do not replace clean qualification.

C16 requests optimized compilation only for the new bounded numeric loop,
projected-key comparison and ordinary RTREE kernels. It reads constraints by
reference and inlines packed coordinate loads. Its clean paired pass removes
the preceding numeric and empty-RTREE execution flags, while long-expression
preparation, default full-sort history and point controls remain under review.
The 15-case spill cohort has no repeated flag. Qualification stops before the
original 448 run to address preparation; the incomplete tiny-budget cohort
retains its single baseline receipt and is excluded from acceptance.

C17 removes quadratic constant/binding scans from temporary release: expression
kind directly supplies lifetime, including COLLATE wrappers. It selects exact
RTREE constraints during argument binding rather than copying them through
LINQ, and requests optimized compilation of projected sorter admission.
Collated constants and independently rebound parameters remain covered. All
3,699 engine and 13,611 parity tests pass, with the same 188 parity skips.

C18 retains projected keys only for top-K: repeated default-runtime full-sort
increases outweighed the small untiered saving. Matching ANALYZE estimates now
bypass hashing for mostly unique group prefixes. This retains the low-cardinality
hash gain while restoring the established high-cardinality sort path. A new test
changes group cardinality, refreshes ANALYZE and supplies inaccurate statistics
through one retained statement; results remain correct. The RTREE byte allowance
is restored exactly to its previous independence from pager cache_size, including
zero/tiny settings; the intermediate zero-secondary-cache policy is not retained.
C18 passes 3,700 engine tests and 13,611 parity tests, with 188 unchanged parity
skips and no build warnings/errors. Final qualification is running on this engine.

## Static versus optional dynamic compilation

The explicit kernel experiment does not measure SQLite slowdown or complete query
time. It compiles twelve independent delegates per expression, checks INTEGER,
NULL, REAL, overflow, text coercion and NaN results, then alternates seven measured
static/dynamic batches after warmup. Compilation and retained memory are recorded
separately. No dynamic compilation enters the library.

| Terms | Registers before → after | Static ns after | Dynamic ns | Median compile ms | Native code bytes/delegate | Break-even invocations |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 3 | 14 → 12 | 28.67 | 23.94 | 0.825 | 2,056 | 175,626 |
| 12 | 50 → 39 | 138.60 | 129.72 | 3.208 | 8,692 | 362,041 |
| 32 | 130 → 99 | 375.61 | 501.20 | 9.780 | 26,496 | No saving |

These are C11 kernel medians. Preparing constants/parameters once per execution
reduces the three-term static kernel from 44.86 to 28.67 ns. The 32-term typed
loop was slower than its C10 generic static path (347.95 ns), so C12 caps the
typed lane at 64 operations; larger expressions retain liveness reuse and generic
execution. The complete-query cohort includes a 95-operation/32-term control.
The C10 experiment retained 136,712/353,104/833,088 bytes for twelve delegates
at the three sizes; these GC heap observations exclude native code heaps.
ARM64 JIT listings independently show 2,056/8,692/26,496 bytes for each numeric
delegate. The JSON includes compilation allocations and JIT IL observations.
The alternative's 128-use threshold would be far too early here. Static execution
remains available on AOT and incurs no dynamic compilation cost or code cache.

C10 raw experiment (`benchmarks/results/m16-execution-c10-numeric-kernel.json`)
and C11 raw experiment (`benchmarks/results/m16-execution-c11-numeric-kernel.json`)
retain all samples; disassembly and exact-filter TRX receipts are under
`artifacts/performance/` and `tests/PumaDB.Tests/TestResults/`. The first broad
class-filter run did not execute the explicit experiment; it is not evidence
for these results.

## Independent sorter attribution

Two isolated engine builds remove one change at a time, using the same compiled
harness, data and reversed-pair schedule. Production source files are restored
before the normal build. These are ablations, not qualifying candidates.

- Disable survivor recycling (`docs/performance/performance-m16-execution-c12-ablation-recycling.md`):
  reverse-input top-100 at 10k allocates 1,290,584 instead of 23,384 B/op and takes
  6.4/3.5% longer. Other shapes have smaller timing changes.
- Then disable shared projected keys (`docs/performance/performance-m16-execution-c12-ablation-key-sharing.md`):
  reverse-input top-100 allocates 2,170,504 instead of 1,290,584 B/op and takes
  13.2/10.7% longer. Full sort grows from 1,546,216 to 2,426,136 B/op and takes
  4.8/2.5% longer. Ascending input is 3.4/5.1% faster without sharing, retaining
  a small rejection/comparison tradeoff for final qualification.

The existing stable sequence and reference-array sort already avoid copying full
rows during comparisons. Another merge-scratch representation was not adopted:
it would add charged storage without an established complete-query advantage.

Final qualification, work counts and task disposition are recorded in the
completion report once the complete cohorts finish.


## C18 complete sweep and follow-up attribution

The original 448 sweep records **153 / 231 / 284** cases below 1.2 / 1.6 / 2×
in both unrounded pairs, versus the freshly measured baseline's **155 / 230 / 281**.
All eighteen cohorts completed. The exact eight default startup controls have no
repeated >10% flag. These are checkpoint results; later qualification does not
replace their rows.

C18 retains RTREE identical-update +11% and changing-update +21% time flags.
Review against SQLite `nodeAcquire`/`nodeWrite` identified avoidable managed
bookkeeping: replacement cache entries allocated both a linked-list link and an
owner, and writes retained an encoded wrapper/dictionary alongside decoded nodes.
The next candidate reuses private bookkeeping links and materializes an encoded
read snapshot only when a reader needs it. Published owners remain immutable and
mutation remains copy-on-write, under the same byte budget.

The retained correlated aggregate increased 48–50%, but a separate three-case
code-generation diagnostic measured 0.262 ms against 0.260–0.301 ms baseline.
Its generated aggregate iterator grew from 9,556 to 10,248 ARM64 code bytes.
This isolated result does not erase the complete-cohort regression or establish
its cause. An independently avoidable per-input empty-key comparison and duplicate
first representative copy are removed in the next candidate, following SQLite's
ungrouped `AggStep` loop.

The 74-case default-runtime JIT profile records the same C18 10k composite lookup
at 0.84 and 2.43 microseconds, with different compiled-method histories and no
compilation during the individual measured batches. Most short-query flags move
between histories; aggregate-control remains 31–34% slower. A longer-history
profile is recorded separately, not substituted for the original three-warmup
qualification. Native times, first row, preparation and all original flags remain
in their raw reports.


## C19/C20 mutation follow-up

C19 passes 3,700 engine and 13,611 parity tests (188 unchanged skips), including
stronger native comparisons immediately after RTREE mutations. The 77 original
query/extension controls show correlated execution improving 5.7/6.2%. However,
C19's lazy re-encoding regresses delete 28.8/17.6%, changing update 10.4/26.0%,
and WAL batch updates 12.8–32.6%. This candidate is rejected for qualification.

C20 retains the final encoded byte array that `Flush` already produced, alongside
the decoded mutation owner; it avoids re-encoding, the per-write dictionary and
wrappers for intermediate flushes. Cache-entry/link reuse remains. This retains
SQLite's reuse of an already encoded node image while preserving our immutable
read owners and decoded copy-on-write mutation algorithm. Fifteen RTREE tests pass.

The completed C18 100-warmup read-history diagnostic has **no repeated >10% flags**
(time, ratio or preparation). It confirms that the large short-history flags are
history-sensitive; it does not change the original 74-case default-runtime rows.
The original short-runtime contract is retained for the final candidate.


C20's complete 39-case original extension follow-up removes the large C19 mutation
flags; FULL-WAL batch updates retain a 12.0/13.6% time flag (ratio +11.4/+9.6%).
C21 additionally skips cache re-admission when a private mutation copy was loaded
but no `Flush` wrote it and an authoritative decoded snapshot already exists.
This preserves the unchanged owner rather than replacing it or changing its charge.
All source changes retain the previous memory budget and durability policy.
Final candidate `3d70e3a3` is frozen for complete qualification.


## C21 numeric startup investigation and C22 correctness fix

C21's new untiered 70 cases have no repeated >10% flag, but the default cohort
repeats numeric-long +50.8/+52.6%, dense +37.3/+28.4% and point +33.2/+31.8% at
1k rows. Qualification stopped after four complete cohorts (layers, default,
64 KiB spill, 1 KiB spill); it never started the original 448 sweep.

Focused code-generation profiles reproduce the long/point changes. The optimized
integer interpreter still makes an indirect call to `IntegerArithmetic.TryMultiply`.
That helper has 340-byte Tier0 and 372-byte instrumented Tier0 bodies before its
112-byte Tier1 form. The interpreter's earlier optimized-compilation annotation
alone therefore did not eliminate the startup cost. C22 adds aggressive inlining
to the shared helper, preserving its Int128 overflow semantics. The source-level
attribution and hashed disassemblies are in `m16-execution-c21-dispatch-attribution.json`.

Review also found that the integer lane rebuilt unchanged outputs and discarded
`FromBind`/`NoChange` metadata. A new API regression test fails against C21. C22
uses a one-based original-register source in the existing slot padding for input/
copy values; computed arithmetic still creates a new value. No full SqlValue is
carried through the numeric loop and the slot remains 16 bytes. An initial test
attempt used the wrong Bind overload and executed no matching test after a failed
build; that receipt is preserved and excluded. The corrected failing test is
`m16-execution-metadata-repro2.trx`.

C22 (`7a7a0b0c`) is frozen for new complete qualification. C18's full matrix and
all stopped/failed checkpoints remain historical evidence.


## C22 aggregate follow-up

Inlining fixes the new default numeric controls: long arithmetic improves
28.6–37.0% at 1k and 13.8–21.6% at 10k; dense arithmetic improves 26.9–34.8%
and 16.5–23.2%, respectively. The new untiered cohort has only one preparation
flag; the 64 KiB/1 KiB, overflow, three encoding, three RTREE cache/scale,
74 untiered read and twelve WAL cohorts have no repeated >10% flags.

The default 74-case read cohort still reports table aggregate-control +23–26%
at 10k. Source review identifies a new capturing LINQ lambda in grouped-index
preparation that hoists path, metadata and encoding into a closure shared with
the entire aggregate iterator, including ungrouped table scans. C23 replaces it
with a direct loop, keeping binding semantics and fallback unchanged. C22's
original 448 matrix is allowed to finish as a checkpoint; the orchestrator is
paused before starting retained supplemental cohorts. No checkpoint row is reused
as final C23 qualification.


C23 also selects a separate projected-key comparer at sorter construction. This
restores the original ordinary comparer method shape instead of adding a nullable
projected-key branch to every full-sort, aggregate and window comparison. Shared
key semantics and top-K recycling are unchanged; full-suite and default-history
controls will qualify the combined candidate.


## C23/C24 accumulator inlining

C23 builds without warnings and passes 3,701 engine/13,611 parity tests. The
closure removal reduces aggregate allocation from 3,848 to 3,824 B/query (the
baseline is 3,800), but 10k default-runtime table aggregates remain 25.6/31.9%
slower. This rejects closure allocation as a complete explanation.

A full-history JIT profile retains baseline/candidate aggregate iterator OSR
bodies (7,816/6,156 code bytes) and the accumulator Step helper's Tier0 forms.
C24 explicitly requests inlining for that small per-input accumulator method.
319 focused aggregate, percentile, window and M16 tests pass. The exact 74-case
default cohort then measures 10k aggregates **6.5/4.9% faster** than the frozen
baseline. The 1k history still disperses (+75.6/−4.7%); structural COUNT controls
retain two default time/ratio flags. Those original rows remain visible.

C24 (`559b5a69`) keeps the closure reduction, separate ordinary/projected comparers,
metadata correction, multiplication inlining and RTREE cache fixes. Full final
qualification is recorded separately from all earlier checkpoints.

## C24 qualification, follow-ups and C25 rejection

All eighteen C24 cohorts completed. The original 448 counts **154 / 232 / 285**
below 1.2 / 1.6 / 2× versus the fresh baseline's **157 / 229 / 282**. Its four
repeated flags comprise one FTS managed-time regression and three additional
native-ratio flags. Retained 120 has no repeated time flag; exact startup eight
has no repeated flag. All source-mapped cohorts and 68 repeated >5% movements
are retained in the [overview](performance-m16-execution-c24-overview.md).

Seven paired follow-ups preserve each original row. Sparse scanning's original
+11.0/+11.7% becomes +4.2/+3.3% in the whole 70-case repeat, but the short indexed
BETWEEN regression repeats at +17.6/+27.3%. A full 74-case ablation restoring only
the old shared query pipeline reduces that control by 9.8/9.1% against C24, while
sacrificing top-K allocation gains. The physical-access iterator's generated code
is unchanged in size; the general iterator grows from 7,696 to 8,420 ARM64 bytes.
Focused timings do not reproduce the full-history flag. Cold NEAR/prefix and
preparation costs remain in their own default-history follow-ups.

C25 replaces the retained ordinal reference with a boolean and puts optional
integer state in a separate owner. It reduces ordinary query allocation by
16 B, but increases eligible numeric allocation by 24 B/query and shifts
default sparse scanning to +15.9/+17.4%. BETWEEN still increases +8.5/+16.1%.
Four cohorts and its build are retained; the prototype is rejected. Two test
launches did not execute because automatic approval review was at capacity.
The exact 230 C24 source/project hashes and six maintained benchmark/two test
engine copies were restored and verified; no C25 behavior is in the final code.

Thirteen final work profiles confirm zero coordinate arrays for packed reads,
1,004 same-leaf set reuses and a 1,302,140-byte broad RTREE cache peak under the
unchanged 1,302,528-byte envelope. The separately built instrumented engine never
replaces ordinary Release outputs. An optional final numeric-kernel rerun also
could not launch because the approval service was at capacity; no bypass or new
measurement is claimed. Earlier C10/C11 kernel evidence remains historical.

The [completion report](performance-m16-execution-completion.md) documents every
remaining regression group and future target. M16.6–.10 implementation tasks are
complete; M16.15 and unmet numerical gates remain open.
