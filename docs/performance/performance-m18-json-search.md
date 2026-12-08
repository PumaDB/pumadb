# M18.4–M18.7: JSON ownership and extension execution

M18.4–M18.7 implementation, source review and testing are complete on local macOS
arm64. Retained changes reduce JSON edit copies, FTS position ownership and phrase
maps, and repeated RTREE node access. Rejected experiments and remaining timing
watchpoints are explicit below; this is not a claim that all performance gates
pass. Three-platform confirmation remains M18.11. The original synchronous 448
identities, native binaries, fixture sizes, warmups, result checks and runtime
policy are unchanged.

## Current 448 scenarios

Both unrounded independent ratios must be strictly below each threshold. The five counts
are cumulative and unweighted. Only the original untiered 448 contribute; default-runtime
and supplemental histories never replace a row or a lost pass.

| Threshold | Matched C6 | R13 | Gained | Lost | Net |
| --- | ---: | ---: | ---: | ---: | ---: |
| <1× | 84 | 85 | 6 | 5 | +1 |
| <1.2× | 173 | 175 | 11 | 9 | +2 |
| <1.6× | 257 | 260 | 11 | 8 | +3 |
| <2× | 344 | 343 | 6 | 7 | -1 |
| <5× | 442 | 442 | 0 | 0 | +0 |

The M18 goals still require **66 net additional <1.2× passes** and **101 net additional <1.6× passes**.
Threshold movement is not proof of a general speedup. The [full inventory](performance-m18-r13-full-scenarios.md),
machine ledger (`benchmarks/results/m18-r13-full-ledger.json`) and
[loss/regression review](performance-m18-r13-regressions.md) retain every observation.

| Population | Cases | <1× | <1.2× | <1.6× | <2× | <5× |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Primitive controls | 69 | 41 | 55 | 67 | 67 | 69 |
| Storage controls | 37 | 7 | 21 | 27 | 33 | 36 |
| Shared SQL preparation | 107 | 4 | 24 | 50 | 72 | 107 |
| Ordinary SQL and DML controls | 35 | 7 | 29 | 35 | 35 | 35 |
| Query and aggregate execution | 30 | 7 | 12 | 15 | 22 | 30 |
| JSON and scalar execution | 33 | 0 | 5 | 16 | 30 | 33 |
| Managed callbacks and API | 14 | 2 | 4 | 9 | 14 | 14 |
| RTREE | 10 | 1 | 2 | 5 | 9 | 10 |
| FTS reads | 62 | 14 | 14 | 16 | 29 | 62 |
| FTS writes and merge | 39 | 2 | 8 | 12 | 21 | 34 |
| Transfer and maintenance | 12 | 0 | 1 | 8 | 11 | 12 |

### JSON, search and callback measurements

Original fixtures; ratios and managed changes are run 1 / run 2. Allocation is per
complete benchmark operation, using the same operation unit before and after.

| Operation | C6 × | R13 × | Managed change % | Allocation before → after, B |
| --- | ---: | ---: | ---: | ---: |
| jsonb_extract / execute | 1.478 / 1.482 | 1.454 / 1.450 | 2.0 / 2.4 | 278,528 → 278,528 |
| json_mutate / execute | 1.909 / 1.922 | 1.915 / 1.905 | -0.8 / -2.6 | 2,184,568 → 2,007,536 |
| jsonb_mutate / execute | 1.909 / 1.879 | 1.806 / 1.779 | -5.7 / -6.1 | 1,468,248 → 1,064,960 |
| json_each / execute | 2.620 / 2.411 | 2.489 / 2.439 | -1.1 / -0.0 | 57,736 → 55,688 |
| json_tree / execute | 1.615 / 1.503 | 1.572 / 1.578 | 0.6 / 3.1 | 72,296 → 71,272 |
| fts4 / phrase | 1.777 / 1.765 | 1.491 / 1.464 | -15.3 / -16.2 | 102,060 → 60,492 |
| fts5 / phrase | 2.843 / 2.846 | 2.302 / 2.328 | -16.7 / -17.2 | 101,732 → 60,164 |
| rtree / range | 1.897 / 1.843 | 1.781 / 1.790 | -4.1 / -3.3 | 3,683 → 3,683 |
| rtree / point | 1.898 / 1.889 | 1.805 / 1.881 | 1.0 / -0.8 | 2,808 → 2,808 |
| multiple_window_callbacks | 1.342 / 1.291 | 1.429 / 1.443 | 6.0 / 13.5 | 1,552,620 → 1,552,620 |

### Common SQL operations

These are the separate 28-operation watchlist, not additional threshold passes.
All original-policy controls (`docs/performance/performance-m18-r13-common-untiered-scenarios.md`) and
default-runtime controls (`docs/performance/performance-m18-r13-common-default-scenarios.md`) are retained.

| Operation | C6 × | R13 × | Managed change % |
| --- | ---: | ---: | ---: |
| prepared_primary_key_lookup / NORMAL | 1.033 / 1.037 | 1.113 / 1.048 | 1.4 / 0.3 |
| batched_insert / NORMAL | 1.161 / 1.189 | 1.198 / 1.071 | -1.5 / -2.6 |
| batched_insert / FULL | 1.076 / 1.095 | 1.087 / 1.124 | 0.7 / 1.5 |
| single_insert_commits / NORMAL | 1.453 / 1.459 | 1.437 / 1.429 | 0.1 / -2.6 |
| single_insert_commits / FULL | 1.310 / 1.243 | 1.200 / 1.194 | 7.7 / -3.1 |
| indexed_update_same_rowid / NORMAL | 1.043 / 1.029 | 1.051 / 1.062 | 0.2 / -0.2 |
| indexed_update_interior_all_values_changed / NORMAL | 1.055 / 1.058 | 1.077 / 1.066 | 0.5 / -0.2 |
| update_with_unaffected_index / NORMAL | 1.167 / 1.159 | 1.190 / 1.150 | -0.1 / 0.5 |
| scan / execute | 0.779 / 0.780 | 0.765 / 0.810 | -1.1 / 7.7 |
| aggregate / execute | 1.563 / 1.600 | 1.629 / 1.522 | 2.7 / 1.2 |
| join / execute | 2.303 / 2.297 | 2.543 / 2.529 | 12.8 / 9.1 |

The regression review also retains all 81 historical faster-than-native identities,
default-runtime flags, first preparation/first execution and supplemental lifecycle costs.

### Cold and repeated extension ownership

The separate 20-workload original-policy (`docs/performance/performance-m18-r13-lifecycle-untiered-scenarios.md`)
and default-runtime (`docs/performance/performance-m18-r13-lifecycle-default-scenarios.md`) histories
use the same native-written image, complete result checks and two AB/BA process
observations. Their 40 prepare/execute rows are **not** additional original scenarios.
There is no repeated >5% warm managed-time or ratio flag in either primary history.
First preparation, first complete execution and later admission remain separate.

| Operation, original runtime policy | C6 slowdown × | R13 slowdown × | Managed change % | Allocation before → after, B |
| --- | ---: | ---: | ---: | ---: |
| Long text JSON, five sequential edits | 3.836 / 4.010 | 3.691 / 3.880 | −6.9 / −3.3 | 2,234,840 → 1,955,360 |
| Long JSONB, five sequential edits | 3.193 / 3.184 | 2.842 / 2.821 | −13.9 / −12.6 | 1,435,168 → 1,155,688 |
| Original cold common-term scan | 3.325 / 3.252 | 3.276 / 3.471 | +0.5 / +3.4 | 1,832,184 → 1,233,496 |
| Original cold LIMIT/OFFSET | 3.059 / 2.902 | 2.944 / 2.846 | −3.9 / −3.3 | 2,892,400 → 1,974,936 |
| Original reverse complete scan | 2.492 / 2.436 | 2.513 / 2.363 | +0.5 / +0.1 | 7,527,600 → 6,190,160 |
| Later phrase after encoded admission | 4.679 / 4.917 | 4.650 / 4.665 | −2.6 / −4.9 | 588,632 → 532,664 |
| Later dense highlight, 20 rows | 0.461 / 0.481 | 0.466 / 0.464 | −0.7 / −2.0 | 418,672 → 418,672 |

The dense 1,000-document fixture contains 80 occurrences of each term per row.
Its separately timed admission before highlight falls from **1.746/1.931 ms to
0.471/0.418 ms**, or **4.235/3.336× to 1.120/1.164× SQLite**, with allocation
**2,961,320 → 467,872 B**. Default-runtime admission falls from **3.545/2.791 ms
to 1.072/0.912 ms** (**8.835/4.472× → 1.796/1.586×**). The subsequent cold
highlight is **+0.9/−3.2%** original policy and **+5.4/−4.5%** default, with
unchanged output allocation. Admission is not moved outside the reported work.

Lower ownership allocation does not make every cold scan faster. Ordinary cold
and reverse scans remain approximately flat; their cursor/continuation overhead
is still a future target. Default repeated long JSONB edits improve **9.8/11.3%**,
and later phrase execution **18.6/23.4%**. These workload-specific improvements
are not an application-wide speedup.

The final 52 identical-native-image FTS controls (`docs/performance/performance-m18-r13-images.md`)
also retain first-row, completion and warm-history costs. No managed-time change
exceeds 5% in both observations. Four ratio flags remain, driven by faster native
samples: OR first-row, phrase OFFSET, FTS4 prefix and FTS5 large update. Phrase
OFFSET's managed time changes **−0.05/−0.97%**, while its ratio rises
**50.7/41.7%**; both observations stay in the report. Cold phrase allocation falls
**3,141,384 → 2,542,704 B**, OFFSET **1,620,784 → 1,162,080 B**. The native-written
images and harness bytes are identical for both engines.

## Regression and first-use review

The [33 primary identity reviews](performance-m18-r13-regressions.md) retain every
lost threshold pass and all nine repeated >5% flags. **76 of 81** historical
faster-than-native identities remain below 1× in both final observations; all 81
remain protected. New passes never cancel a lost pass. Follow-ups do not replace
the primary 448, even when a later ratio improves.

Prepared point reads and ordinary/indexed writes have no repeated >5% flag in
either 28-case common history. The original-policy join control initially rises
**12.8/9.1%** (ratio **10.4/10.1%**). Its matched follow-up is **+15.0/+0.2%**;
identical R13 binaries change **−11.8/−2.1%**, spanning the same approximately
**0.53–0.61 ms** timing states. Join code is unchanged. Default RTREE changed
update initially rises **19.7/17.7%**, then changes **+1.7/−24.1%**; identical R13
itself rises **21.6/10.8%**. These controls do not establish a stable new common
operation cost, but the initial flags remain visible.

Multiple-window callbacks retain **+6.0/+13.5%**, and **+8.2/+6.9%** in the
complete-family follow-up. Their callback/window implementation and allocation
are unchanged after the register-borrowing pilot was withdrawn. This smaller
non-common timing watchpoint remains open; it is not described as fixed. The
FTS `rare-small` primary flag changes **−24.0/+11.9%** in the follow-up.
The new follow-up `common-limit-deleted` flag is **+17.9/+10.1%**; identical R13
changes **−16.5/−5.9%** on the same operation. Identical lookup binaries also
produce a **+43.2/+11.2%** `rare-cold` flag. These short histories remain sensitive
to process state; no specific JIT cause is inferred from elapsed time alone.

The separate 228-row default history flags FTS4 prefix **+53.9/+90.1%** and RTREE
delete **+12.4/+10.5%**. The prefix follow-up is **+4.8/+87.0%**; identical R13
prefix observations change **+16.7/−14.5%**. Default RTREE insertion varies
**1.20–2.24 ms** even in identical R13 processes, covering the new follow-up flag.
Identical default FTS term controls show **+267/+393%**. The default observations
remain open history-sensitive watchpoints, not a clean claim that every default
path is regression-free. No extra warmups or blanket tiering policy were added.

Original-family first-use controls retain all **63 workloads** in both runtime
policies. First ordinary JSON mutation improves **2.1/1.3%** original policy and
**16.2/16.3%** default (**4.580/4.879 → 3.836/4.084 ms**). Default JSONB aggregate
first execution improves **13.7/8.9%**; the earlier text-aggregate cold increase
does not repeat (**+0.3/−0.1%** original policy, **+2.9/−0.0%** default). The
original JSONB extraction cold flag **+13.6/+6.7%** becomes **−0.5/−2.6%** in an
isolated original-SQL control. Default JSON-tree first preparation/execution
flags become **+0.2/−0.7%** and **−0.8/−0.9%** in its isolated control. Both
original and isolated histories are retained; neither replaces the other.

Two less common startup effects are specifically accounted for:

- Supplemental long-JSON first preparation increases from **0.019/0.021 ms to
  0.270/0.228 ms**, and repeats. Separate JIT/GC attribution records **one Gen0
  collection in each candidate preparation, zero in C6**, identical preparation
  allocation and **zero methods compiled** in all four observations. Reduced
  earlier allocation shifts a collection into this boundary. The collection cost
  remains reported; no forced GC or artificial allocation is used to hide it.
  Isolating this supplemental SQL without earlier workloads gives preparation
  **−0.9/+12.2%**, rather than the repeated >900% family-boundary increase.
- The first dense FTS scan under the original untiered policy rises
  **25.6/23.8%**, then **11.1/12.3%** in the repeat. Diagnostic attribution shows
  first use of the long-list validation path compiling **four methods / 594 IL
  bytes / 0.91 ms**, versus **two / 444 / 0.49–0.53 ms** before. This exceptional
  startup compilation cost is retained alongside the much faster later admission,
  not erased by it. Default first dense execution improves **34.3/52.3%** in the
  clean repeat. Avoiding the extra first-use compilation without slowing short
  lists or complicating the decoder remains a future target.

The extra first later phrase compiler work is also visible: **11 → 12 methods**,
**3,246 → 3,610 IL bytes**, approximately **0.4–0.5 ms** more compilation in the
untiered diagnostic run. Warm later phrase execution improves, but cold auxiliary
and phrase results remain charged to their consumers. Default long-edit histories
vary even for identical R13 (**3.03–6.56 ms**). All diagnostic JIT timings are
attribution evidence, never substituted for clean acceptance timings.

These investigations complete the assigned implementation/review tasks. The
remaining startup exceptions, smaller window flag and default timing histories
must remain in M18.10's final regression review. Neither the M18 numerical goals
nor its final qualification gate is closed here.

## Reproduction and correctness

The before engine is the accepted M18.0–M18.3 C6 build,
`2164be60568da158972d3c4db6b1f4c8ef17e645be8b57f0ffa784894822eded`.
The final R13 engine is
`79fb268eea9d479dfca49e95159d7cf9df57c3d358542da4c3b96cd0bd02eaf8`.
Frozen archives and source copies are `artifacts/performance/m18-c6[-source]`
and `artifacts/performance/m18-r13[-source]`. The original six Release harnesses
and native libraries are unchanged. The retained M18 starting-source archive
supports reconstruction; every paired manifest records production, harness and
native hashes, environment and raw report hashes. The local toolchain remains
.NET SDK 10.0.401/runtime 10.0.12 and pinned SQLite 3.54.0 on macOS arm64.
The exact clean lifecycle runner is preserved at
`artifacts/performance/m18-r13-lifecycle/run-source.py`; its generated harness
source and native-written image are hashed by the manifests. The current runner
adds optional first-preparation JIT/GC attribution only when `--jit-info` is set.
The [qualification reporter](../../tools/report-m18-extension-qualification.py)
recreates the loss review and verifies the linked manifests. Both diagnostic
and clean histories retain their own source hashes.

Full Debug and Release each pass **17,930 tests**: 4,148 engine, 13,611 native
parity, 99 samples and 72 async-consumer tests. There are **42 new cases** beyond
C6. All 203 not-executed identities match C6 exactly; no new exclusion is added.
The validation receipt (`docs/testing/results/m18/validation-r13.json`) records
both configurations, source/test hashes and eight compressed TRX files.
The failed development-candidate reproductions (`docs/testing/results/m18/editor-correction-reproductions.json`)
retain the JSONB scratch-retention and subtype failures, including the corrected
invalid array-insert test control. They are not final-candidate failures.

New tests cover sequential JSON/JSONB edits, header-size transitions, malformed
and nonminimal input, duplicate/escaped labels, independent retained outputs,
bounded backing arrays and text/binary subtypes. FTS coverage adds encoded-list
validation, independent consumers, native-written signed rowids, subsequent
phrase/NEAR/NOT/prefix/rank/auxiliary calls, reset, rollback and lazy denied-column
behavior. RTREE tests exercise one/two/five dimensions, zero/tiny caches, broad
and selective reads, changed/unchanged mutations and native integrity checks.
Callback tests retain UTF-8/UTF-16, nested SQL, reset, cancellation and owned
results. The complete existing corruption, shadow-schema, language/synonym,
external/contentless, interleaved-reader and callback-error suites also pass.

## Implementation and SQLite comparison

### JSON

SQLite's [`jsonBlobEdit` and `jsonAfterEditSizeAdjust`](../../vendor/sqlite/source/src/json.c)
modify a private JSONB allocation and adjust ancestor sizes. PumaDB previously
allocated a replacement for every ancestor on every path/value pair, then copied
binary output again. [`JsonBinary.Editor`](../../src/PumaDB/Json/JsonBinary.Editor.cs)
now owns one mutable output for the call. It copies on the first actual change,
grows within the existing allocation limit, moves changed tails in place and
hands the private buffer to the final binary result. Large removals compact only
when backing slack exceeds both 128 bytes and the result size; retained output
therefore does not pin an arbitrarily larger scratch allocation. The initial
allocation follows the edited output size. Parsed/cached input and
caller-owned input remain immutable. There is no second retained document graph.

Ancestor size changes, zero-delta nonminimal headers, native overwrite padding,
sequential path semantics and per-edit SQL length checks remain in place. A small
child editor constructs missing nested paths. Text output still uses the existing
renderer. Escaped path labels are decoded once per object level, and JSON virtual
table root lookup consumes the original UTF-8 path instead of converting the
already-decoded CLR root back to UTF-8. The root string remains available for
visible path columns. Cache capacity and input-validation boundaries are unchanged.

The first output-buffer pilot used a heap editor and excess initial slack. It
was replaced by a value-type editor, eight bytes of initial growth room and
direct final buffer ownership. The separate vector string-scan experiment
improved long documents but repeatedly slowed short JSON calls by roughly 5–6%.
It was withdrawn. The final parser remains the existing implementation.

An additional regression came from putting two mutable editor locals into the
shared `JsonFunctions.Execute` method. ARM64 prologues show a **432 → 640-byte**
stack frame, with extra clearing even for extraction. A mutation-only `Modify`
helper restores **432 bytes**. The read-only JSONB increase of **7.3–9.0%** in R9
falls to **0.1/2.2%** versus C6 in the R10 paired check; JSONB edits retain their
**5.6/6.2%** gain. This is a private helper within the existing dispatcher, not a
second evaluator. The disassembly reporter rejects whole-method hashes for these
large listings; the frame observations use the displayed prologues, not an
unverified code-size total.

First mutation initially retained a separate startup regression. R11's recursive
`EditNode` listing is **Tier0-FullOpts**: its stack-allocated header scratch
forces full optimization of the large traversal at first use. Moving that
five-byte scratch into `ResizeHeader` restores normal tiering. In R12 the
traversal starts as **Instrumented Tier0**, the header helper as **Tier0**, and
both later reach Tier1. The paired R11/R12 pilot reduces first ordinary JSON
mutation from **7.107/6.497 ms to 4.662/4.701 ms**. Warm mutation changes only
**+1.1/+0.3%**, while binary mutation changes **+0.8/+0.4%** versus R11.
No heap editor, extra result representation or JIT-policy attribute is needed.
The before (`benchmarks/results/m18-r11-editor-codegen-codegen.json`) and
after (`benchmarks/results/m18-r12-editor-codegen-codegen.json`) listings,
clean cold comparison (`benchmarks/results/m18-r12-first-use-default-cold-summary.json`)
and original-policy pilot (`docs/performance/performance-m18-r12-json-scenarios.md`) are separate
from final qualification.

### FTS5 position ownership

SQLite's [`fts5_index.c`](../../vendor/sqlite/source/ext/fts5/fts5_index.c) carries
encoded position lists through doclist iteration and decodes them for position
consumers. PumaDB's complete rowid-only scans previously constructed eight-byte
position structs during cache admission even though the current operation only
needed rowids. The retained change validates and owns the encoded position slice,
not the backing leaf, inside the existing bounded posting entry. Rowids and
offsets retain their current representation. Independent consumers use a local
[`Fts5Positions`](../../src/PumaDB/Extensions/Fts5Positions.cs) decoder.

The 8 MiB/128-entry read-cache limits remain unchanged. Admission now checks
actual collection capacities; the retained charge includes the encoded array.
Entries contain either encoded positions or the existing decoded positions,
never two retained representations. Small completed streams still use the
existing decoded index. Interrupted streams do not publish a partial entry.
The earlier lazy expression-stream admission policy is unchanged.

Validation remains charged to admission, including varint, column, signed-range
and increasing-column checks. A bounded run of bytes 2–127 can be checked in bulk:
each byte is a complete delta, cannot introduce a column marker, and the worst
possible sum is checked before taking that path. Mixed and larger lists use the
checked decoder. Subsequent phrase/rank/auxiliary decoding is charged to the
operation requesting it; cache memory savings alone are not reported as CPU gains.

### FTS4 phrase maps and content

SQLite's [`fts3DoclistPhraseMerge`](../../vendor/sqlite/source/ext/fts3/fts3.c)
intersects ordered doclists before publishing matches. PumaDB now borrows the
existing token posting maps and publishes only complete exact-phrase hits.
It removes the intermediate partial-hit map, copied key vectors and per-row
removal closures. General prefix/synonym unions keep their necessary current
representation; there is no second iterator layer or new query executor.

The one-term case retains its original direct hit loop. Phrase arrays and
multi-term checks live in a private `MatchExactPhrase` helper, so simple searches
do not traverse empty phrase-loop state or repeatedly test a nullable hit list.
The R12/R13 common-control pilot improves original-policy term throughput by
1.5–1.9%; the complete-family phrase controls retain their gains. Default-runtime
observations remain separate and variable; this change is not credited with
eliminating every timing-history flag.

Native `fts3CursorSeekStmt`/`fts3CursorSeek` retain a positioned content statement.
PumaDB already caches prepared shadow statements, but ordinary point existence
and content projection remain separate. Eagerly selecting every content column
would change PumaDB's established lazy authorization and unused-column behavior.
New denied-column tests preserve that boundary. Retaining a borrowed storage
cursor across virtual callbacks would require a broader lifetime contract and
is deferred rather than added as another cursor mode.

The safe duplicate-read removal is in mutation processing: an owned content row
is reused for missing-index existence, no-docsize token counts and byte counts.
The first content read remains at its prior lazy boundary. This benefits empty
documents and no-docsize paths; it does not claim to fix ordinary SELECT point
latency. External/contentless handling, shadow errors and reentrant ownership
remain covered by the existing suites.

### RTREE and callbacks

SQLite's [`rtreeStepToLeaf`](../../vendor/sqlite/source/ext/rtree/rtree.c) holds the
packed node bytes while scanning cells. PumaDB now obtains the node byte span
once per ordinary traversal loop and passes it into constraint evaluation.
Coordinate predicates, cell visits, mutation/split policy, callbacks and cache
allowance are unchanged. This removes repeated value-to-span access, not required
coordinate tests or storage work.

SQLite's [`OP_Function`/`AggStep`](../../vendor/sqlite/source/src/vdbe.c) operate
on VM argument registers. PumaDB already reuses private aggregate argument
storage: the diagnostic API history records one million direct aggregate
arguments with no change in step counts. An additional scalar pilot borrowed
contiguous projection registers. Its roughly 2–4% scalar-scan gain came with a
repeatable 7–8% multiple-window callback regression, so it was withdrawn.
The prior callback implementation and guards remain. The added recursive SQL,
UTF-16, retained result, reset and cancellation tests remain useful controls.

## Attribution evidence

The build-only probe runner records inclusive phase time and allocation alongside
existing work counters. Nested phases must not be summed as exclusive percentages,
and instrumented elapsed time is not acceptance timing. Every probe copy has
source hashes; production builds compile work-counter calls out.

The C6/R9 diagnostic comparison records the following. Later retained changes
isolate JSON locals/header scratch, correct binary metadata and restore the
direct one-term FTS loop. These are pilot attribution totals, not fresh R13 totals:

| Work | Before | Pilot | Meaning |
| --- | ---: | ---: | --- |
| JSON parse calls | 1,026,837 | 1,026,837 | No skipped parsing |
| JSON cache hits | 663,471 | 663,471 | Same cache behavior |
| JSON edit phase allocation | 155,768,184 B | 116,387,928 B | Fewer private copies |
| JSON result calls | 1,327,590 | 829,926 | Final owned binary output avoids a second result copy |
| JSON adapter-filter allocation | 1,353,672 B | 1,099,656 B | Removes UTF-8 root round trip |
| FTS phrase-match allocation | 1,705,725,608 B | 1,289,771,816 B | Fewer intermediate hit collections |
| RTREE coordinate reads | 5,240,930 | 5,240,930 | Same required predicates |
| RTREE shadow reads/writes | 231,790 / 325,860 | 231,790 / 325,860 | Same storage work |
| Common cold FTS position bytes expanded | 200,000 | 0 | Encoded validation/admission replaces expansion |
| Common cold FTS position bytes validated/owned | 0 | 200,000 / 200,000 | Validation and ownership stay measured |
| Cold FTS LIMIT/OFFSET position bytes | 599,900 expanded | 599,900 validated/owned | No skipped offset work |
| Reverse FTS scan position bytes | 600,000 expanded | 600,000 validated/owned | Reverse ownership retained |

These figures establish work attribution, not final timing. R13's complete
timing and per-operation allocations are measured separately.
General extension content reads remain 542,400: the ordinary
fixture uses docsize and does not exercise the rare duplicate-read mutation path.

Evidence is retained in the C6 phase manifest (`benchmarks/results/m18-c6-extension-probes-manifest.json`),
R9 phase manifest (`benchmarks/results/m18-r9-extension-probes-manifest.json`),
JSON frame comparison (`benchmarks/results/m18-r10-json-codegen-codegen.json`),
and 52 identical-native-image controls (`docs/performance/performance-m18-r9-images.md`).
The image controls predate single-term frame isolation and have no repeated
managed-time increase above 10%; the AND first-row ratio flag remains in the
report. Their cold phrase allocation falls from 3,141,384 to 2,542,704 bytes,
and OFFSET from 1,620,784 to 1,162,080 bytes, while complete-call time is essentially
flat. These supplements are never added to the 448 denominator.

## Pilot evidence and remaining targets

All before/after reports preserve two observations and native ratios. Rejected
pilots remain in the repository; their improvements are not credited to the final
candidate.

- R1: first JSON output-buffer pilot, replaced after its allocation review.
- R2: value-type editor and owned binary output; JSONB mutation improves about
  5–6%, allocation 1,468,248 → 1,081,344 B per benchmark operation. Includes the
  later-withdrawn vector parser.
- R3: encoded FTS ownership reduces common cold allocations by about one third;
  the first writer abstraction adds CPU overhead and is replaced by the existing
  list storage plus bounded span copying.
- R4: complete affected families show approximately 15–17% phrase-query gains.
  Default lifecycle observations also expose timing-history regressions; those
  observations are retained and require separate follow-up.
- R5: narrow scalar dispatch and bulk position validation. Short-JSON and
  multiple-window controls still regress, so both optional parser/scalar pilots
  are withdrawn before R6.
- R6: full 448 run after withdrawing those pilots, retained as intermediate
  evidence. A subsequent ownership review finds oversized JSONB result retention.
- R7: moving escaped-label decoding into the path parser does not improve
  extraction timing (binary extraction +0.5/+1.8% versus R6); withdrawn.
- R8: two new tests first reproduce oversized backing-array retention on R6,
  including 131,088 bytes backing a four-byte result. Initial output sizing and
  bounded final compaction fix both cases. The focused JSON suite passes all
  436 tests before the next qualification attempt.
- R9: subsequent auxiliary use exposes general-varint call overhead in encoded
  cached positions. Like `fts5PoslistNext64`, the decoder reads one-byte deltas
  directly and retains the complete reader for multibyte values. All 208 focused
  FTS/M18 tests pass. The repeated default-runtime auxiliary regression clears;
  the full original matrix is rerun for this candidate.
- R10: generated-code review identifies shared JSON stack initialization as the
  remaining extraction overhead. Mutation-frame isolation clears the original
  runtime regression; the 436 focused JSON tests pass again. Default family
  histories are retained separately: R10 itself spans 4.15–8.36 ms for the same
  JSONB extraction batch across runs. An isolated matched default history has
  first execution −0.4/+0.7% and repeated execution −0.7/−2.3% versus C6.
- R11: final correctness review finds that edited JSONB results incorrectly
  received text JSON subtype 74. The prior result helper and SQLite return a
  BLOB with subtype zero. New differential tests reproduce the mistake and
  verify the correction for set/insert/replace/remove/array-insert, unchanged
  paths, text/binary input and nested JSON construction. R10's incomplete full
  sweep is explicitly marked aborted and receives no threshold-count credit.
  The five new tests supplement byte parity with metadata parity.
- R12: generated-code inspection isolates the remaining first-mutation cost to
  the recursive method's stack scratch. A small header helper restores normal
  tiering and removes roughly two milliseconds of first-use compilation in the
  clean paired pilot. All 454 focused JSON tests pass; the complete candidate
  is qualified again after this executable change.
- R13: keep the previous direct one-term hit loop and isolate multi-term scratch
  in `MatchExactPhrase`. All 330 focused FTS/M18 tests pass. The common-control
  pilot improves original-policy term time 1.5–1.9%; phrase gains remain. A
  first-row `rare-small` raw-time flag moves substantially with native time and
  remains in the pilot report instead of being claimed as an engine regression
  or a restored threshold pass.

Remaining candidates require a new attribution before implementation:

1. **JSON long changing documents.** Reduce existing parse/render work without
   slowing short extraction. Retain the first-use controls after the header
   helper removes the measured compilation penalty. The vector
   parser is rejected; its long-document improvement does not justify the
   short-call regression. Explicit UTF-16 virtual roots can still require two
   conversions and should be measured before changing path ownership again.
2. **FTS complex consumers.** Avoid repeated active-query expansion for complex
   ranking, then review generic prefix/synonym unions. The encoded cache must
   retain independent consumers, checked decoding and its existing byte budget.
   Ordinary cold scans now allocate less but still spend time in cursor,
   continuation and row-result work; allocation savings are not a CPU solution.
3. **FTS point content access.** Share positioning only if the existing lazy
   authorization and shadow-error contract can be retained. Eager all-column
   fetching is rejected; another borrowed-cursor lifetime mode is not justified
   by the current measurements.
4. **RTREE and callback setup.** Coordinate-span reuse is small; remaining node
   access, setup and callback boundary costs need fresh attribution. Retain the
   rejected scalar-register pilot as a multiple-window regression control.

No blanket JIT policy, larger cache, weakened validation or second evaluator is
introduced by this work. The M18 population goals and later storage/write work
remain open; a completed experiment is not a promise that every assigned ratio
has crossed its target.
