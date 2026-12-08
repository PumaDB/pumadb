# PumaDB development roadmap

The completed [M20 roadmap](archive/todo-m20-2026-11-02.md) is archived with all
81 task states and its evidence. [M20 qualification](testing/m20-provider-completion.md)
completes the declared thin managed-provider profile; its broader compatibility
boundaries remain explicit. The [M18–M19](archive/todo-m18-m19-2026-11-01.md) and
[M0–M17](archive/todo-m0-m17-2026-10-21.md) archives retain earlier work and open
gates. Archiving does not complete any unresolved numerical or platform goal.

## M21 — Explore larger performance gains without slowing basic operations

Improve the original **448 synchronous engine scenarios**, aiming for **at least
241 below 1.2× and 361 below 1.6× SQLite on macOS**. These carry forward M18's
still-open goals; the long-term aim remains <1.2× for common scenarios. Explore
bolder representations, reuse and **bounded memory-for-speed tradeoffs**, while
preserving the overall engine design, API/ownership contracts and WAL/NORMAL and
WAL/FULL behavior. Reject solutions that significantly increase complexity or
slow basic reading/writing and currently fast scenarios.

Develop, profile and run routine tests on **local macOS only**. At milestone end,
confirm the same frozen source on macOS arm64, the configured Windows x64 machine
and the dedicated Ubuntu 24.04 x64 VM. Linux remains lower priority for tuning;
unexpected >30% slowdowns require investigation. Keep **at least 20% free disk
space** on every testing host and backing volume. Do not start routine remote
iteration before the final qualification phase.

The [initial research](performance/performance-m21-plan.md) compares current C#,
pinned SQLite and retained M15–M20 findings, including failed pilots. The
[planning inventory](performance/performance-m21-planning-inventory.md) contains
all 448 identities and target distances. These use **existing M20 observations,
not a new M21 run**. The completed [M21.0–M21.1 foundation](performance/performance-m21-foundation.md)
now supplies the fresh baseline, attributed queue and experiment contracts.

| Latest retained M20 sweep | Measured / population | <1× | <1.2× | <1.6× | <2× | <5× |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| macOS | 448 / 448 | 72 | 163 | 261 | 331 | 440 |
| Windows | 447 / 448 | 74 | 117 | 217 | 308 | 443 |
| Ubuntu 24.04 VM | 448 / 448 | 53 | 109 | 191 | 233 | 429 |

Counts are cumulative; both unrounded independent ratios must be **strictly**
below a threshold. Windows' unavailable native `canonical_path_has_moved` case
stays in the denominator. The macOS goals need **78 additional <1.2× passes and
100 additional <1.6× passes**, net of losses, from this historical starting point.

| Fresh M21 starting sweep, 2026-11-02 | Measured / population | <1× | <1.2× | <1.6× | <2× | <5× |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| macOS | 448 / 448 | 74 | 152 | 255 | 328 | 441 |

The foundation goal distances were **89 additional <1.2× passes and 106 additional
<1.6× passes**. M20/M21 engine bytes are identical; these historical count
movements are not optimization results. The [fresh ledger](performance/performance-m21-foundation-ledger.md)
preserves every gained/lost pass and all raw flags. Routine development stayed
on macOS; the completed Windows/Linux confirmation appears below.

| M21.2 matched macOS sweep, 2026-11-02 | Measured / population | <1× | <1.2× | <1.6× | <2× | <5× |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Same-session baseline | 448 / 448 | 74 | 159 | 260 | 335 | 441 |
| Accepted preparation changes | 448 / 448 | 71 | 163 | 260 | 334 | 441 |

After M21.2, the distances were **78 additional <1.2× passes and 101 additional <1.6×
passes**. The [M21.2 report](performance/performance-m21-preparation.md) preserves
every lost pass, original regression flag and follow-up; companion timings do
not replace these counts. M21.3's generated semantic pilot was rejected.

| M21.4–M21.5 matched macOS sweep, 2026-11-02 | Measured / population | <1× | <1.2× | <1.6× | <2× | <5× |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Same-session M21.2 baseline | 448 / 448 | 75 | 153 | 258 | 330 | 441 |
| Accepted execution/JSON changes | 448 / 448 | 75 | 162 | 261 | 337 | 441 |

The M21.4–M21.5 distances were **79 additional <1.2× passes and 100 additional <1.6×
passes**. The [implementation report](performance/performance-m21-execution-json.md),
[all 448 results](performance/performance-m21-ej-full-scenarios.md) and
[regression/threshold review](performance/performance-m21-execution-json-review.md)
preserve the matched baseline, gains, losses and unfavorable follow-ups. Larger
sort/JSON working sets and default-runtime companions do not replace these counts.

| M21.9–M21.10 matched macOS sweep, 2026-11-02 | Measured / population | <1× | <1.2× | <1.6× | <2× | <5× |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Same-session M21.6–M21.8 baseline | 448 / 448 | 77 | 163 | 260 | 339 | 441 |
| Accepted RTREE/BLOB changes | 448 / 448 | 78 | 163 | 263 | 337 | 441 |

The M21.9–M21.10 distances were **78 additional <1.2× passes and 98 additional <1.6×
passes**. The [locality report](performance/performance-m21-locality.md),
[complete 448 results](performance/performance-m21-locality-full-scenarios.md)
and [regression review](performance/performance-m21-locality-review.md) retain
the lost <2× passes, default-runtime controls and memory/first-use limitations.
Historical M21.6–M21.8 counts of 72/156/259/339/441 remain in that slice's report;
they are not this simultaneous baseline. Numerical and platform goals were still
open at the end of M21.10; final platform confirmation appears below.

| M21.11 final combined macOS sweep, 2026-11-03 | Measured / population | <1× | <1.2× | <1.6× | <2× | <5× |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Same-session M21 starting engine | 448 / 448 | 71 | 159 | 263 | 333 | 441 |
| Final combined candidate | 448 / 448 | 76 | 166 | 271 | 340 | 441 |

The current numerical shortfalls are **75 additional <1.2× passes and 90
additional <1.6× passes**. The [final report](performance/performance-m21-final.md)
retains gains, losses, regressions and unchanged memory budgets. Final-source
Windows and Ubuntu confirmation is complete. Their cumulative results are
**74/113/223/308/443** and **54/114/194/237/428**, respectively; the
[three-platform inventory](performance/performance-m21-final-inventory.md)
preserves each host's matched baseline without substituting for macOS results.

### Shared acceptance rules

- Compare current C# with pinned SQLite source before each change. Attribute
  actual CPU/allocation/I/O work; an old TODO, a cache hit rate or a smaller
  allocation count alone is not evidence of a speedup. Rank by shared impact,
  absolute cost, realistic threshold movement, memory and implementation risk.
- Use one existing owner/execution path wherever possible. Reject another
  parser/evaluator/planner, global result cache, generic allocation framework,
  broad borrowed-object lifetime mode or a collection of workload-specific
  switches. A bolder replacement must retire the superseded representation;
  prototype failure is a valid research result, not a reason to ship complexity.
- Preserve the original 448 identities, workloads, fixture sizes, explicit
  options, native reference, full result consumption and runtime policy. Report
  default-runtime, first-use, provider, async and alternative memory profiles
  separately. Never substitute favorable companion rows or exclude a hard case.
- For every accepted slice, retain two independent matched before/after pairs
  with reversed order, absolute managed/native times, both slowdown ratios,
  before/after percentages, allocations and relevant retained/peak memory,
  GC, first-row and completion costs. Record gained **and lost** threshold passes.
- Keep original-budget results when testing more memory. A larger-capacity
  profile needs explicit caps, complete same-identity results and a separate
  time/space comparison. Opt-in-only gains do not satisfy the default-policy
  goal. A justified new default must pass all gates and retain the old-policy
  comparison; never override an explicit fixture budget or hide extra residency.
- Protect the 28 common engine controls in both original and default runtime
  policies, 13 common synchronous provider controls and all affected fast paths.
  Cover point/index/range/scan reads, bind/step/reset/reprepare, ordinary and
  indexed insert/update/delete, changed rowids, commits/batches, NORMAL/FULL,
  rollback, checkpoint and BLOB access. Preserve the provider's thin wrapper.
- Investigate repeated >5% managed-time **or** ratio flags on macOS/Windows and
  every lost threshold. An unexplained repeated >10% regression blocks acceptance
  across the primary population. **Any established causal slowdown in basic
  reads/writes or protected fast cases is rejected**, even below those screening
  thresholds. Linux's >30% investigation floor does not permit a known regression.
- Keep identical-binary controls, native-denominator changes, GC/IO distributions
  and unfavorable follow-ups. Fixed-history companions may explain variability;
  forced GC, discarded pauses, changed warmups or deferred checkpoint/close work
  may not improve the primary result. Do not weaken validation, locking or durability.
- Add differential tests with each accepted implementation. Use affected M19
  public-corpus cases, corruption/lifetime/fault controls and real API consumers.
  Record a source/identity mapping and an explicit retained/rejected/deferred
  disposition. Delete failed production pilots and temporary benchmark shortcuts.

### M21.0 — Freeze the starting point and reproduce the macOS baseline

- [x] Freeze current source, engine/harness/native hashes, SQLite source/build
  options, SDK/runtime/JIT policy and workload identities. Preserve M20 results
  and open regression histories; verify the planning inventory against its inputs.
- [x] Run fresh complete 448-case macOS sweeps with both independent observations,
  plus the 28 common controls under both runtime policies and 13 common provider
  controls. Reconcile any movement from M20 using matched/identical binaries;
  do not attribute historical count changes to new code.
- [x] Rebuild the disjoint opportunity ledger: both ratios, absolute times,
  allocation, ownership caveats, current threshold bands, reductions needed,
  target owners and protected controls. Preserve every unavailable identity.
- [x] Profile representative slow and already-fast paths using existing work
  diagnostics and separate uninstrumented timing. Rank concrete candidates by
  removed work, net threshold opportunity, memory cost and simplicity; name
  existing optimizations so completed work is not proposed again.

Acceptance: reproducible starting evidence, all 448 identities accounted for,
and an attributed candidate queue. The planning review alone does not close this task.

Completed 2026-11-02: [foundation report](performance/performance-m21-foundation.md),
[all 448 identities](performance/performance-m21-foundation-ledger.md) and
verified qualification receipt (`benchmarks/results/m21-foundation-qualification.json`).
Fresh 448 sweeps, both runtime control policies, 202-case identical-binary
calibration, eight conditional probes and three allocation/thread profiles are retained.

### M21.1 — Establish experiment, memory and complexity gates

- [x] Define one small experiment record per candidate: hypothesis, C#/SQLite
  source locations, affected identities, removed/added state, owner/lifetime,
  invalidation, memory envelope, correctness controls and stop/revert criteria.
  Use existing runners/reporters rather than a new benchmark framework.
- [x] Add only missing attribution companions: fixed-operation/WAL histories,
  first prepare/row/full consumption, merge-to-completion, longer GC histories
  and clean-process controls. Keep original warmups and timed work unchanged.
- [x] Measure current live/retained/peak managed and native bytes, allocation,
  GC and RSS separately. Inventory pager/query/undo, FTS, RTREE and JSON owners,
  including active borrowers, pooled capacity and temporary build/rollback state.
- [x] Specify equal-budget and larger-budget experiments with absolute caps and
  component-specific current/2×/4× ladders where justified. Test 1/8/64 connections,
  concurrent statements, cold/hot/rotating/unique inputs, pressure, reset/disposal
  and exceptional exits; retain the original-budget series and native-budget
  companions where a corresponding SQLite setting exists.
- [x] Require a worthwhile measured target gain before a larger refactor, normally
  >10% or a broad shared-path saving, with no significant complexity growth or
  protected regression. Decide explicitly whether a passing policy belongs in
  the default, an opt-in setting, or neither; remove rejected production state.

Acceptance: experiments can distinguish cheaper work from extra residency,
history effects and deferred work. No unbounded retention or silent budget increase.

Completed 2026-11-02: [12 experiment records and budget/complexity gates](performance/performance-m21-experiments.md),
26 managed/native memory histories, nine nested FTS ownership histories,
63-workload lifecycle observations under both runtime policies, 32 first-row
companions, fixed WAL/merge-completion/long-GC and clean-process controls.
Measurement limits and recovered tooling launches are explicit in the
[foundation report](performance/performance-m21-foundation.md). Every candidate
was unadopted at that snapshot; subsequent decisions are recorded below.

### M21.2 — Reuse preparation facts and schema-derived metadata

- [x] Attribute the 107 preparation scenarios across tokenization, semantic
  construction, scope/type/dependency/column-demand walks, virtual setup and
  planning. Compare `QueryPreparation`, semantic validation and bindings with
  `sqlite3SelectPrep`, `resolve.c`, `where.c` and `sqlite3_prepare` lifetimes.
- [x] Prototype compact preparation-owned facts and immutable catalog-owned
  descriptors that eliminate repeated resolution/traversal. Extend existing
  metadata and revision ownership; keep callback-bearing virtual setup,
  authorization and binding-sensitive decisions at their original boundaries.
- [x] Implement only passing replacements and retire duplicate structures/passes.
  Test schema/ATTACH changes, function/collation/authorizer replacement, parameter
  rebind, reset/reprepare, trigger/CTE/outer scopes, concurrent active statements
  and failure cleanup. Never cache query results or hide fresh prepares behind
  a global SQL cache.
- [x] Measure every preparation family, first and repeated execution, short CRUD
  prepare, long UTF-8/full SQL/tail ownership and memory across many distinct
  statements. Record gains/losses and reject shifted first-step or startup costs.

Acceptance: less preparation work at unchanged semantics, with bounded retained
metadata and no penalty on simple statements or already-fast execution.

Completed 2026-11-02: [implementation, measurements, memory and validation](performance/performance-m21-preparation.md),
[107-case attribution](performance/performance-m21-p3-preparation-attribution.md)
and [all 448 results](performance/performance-m21-p3-full-scenarios.md).
Retained existing-column binding reuse and lazy per-table index membership in
the existing schema owner. Many-table preparation improves 11–14% at 32 tables
and 30–32% at 128; its small one-time construction cost and retained memory are
explicit. All 28 common engine and 13 provider controls pass the repeated 5%
gate under both runtime policies. Final tests: 5,217 Release passes (12 existing
skips), 383 affected Debug passes and 122 affected M19 parity passes. Historical
and prototype qualification are separately labelled. Broader dependency/demand
walk replacement remains a future target, not a new cache layered over the planner.

### M21.3 — Assess a single semantic parse/build path

- [x] Quantify the remaining token/AST second-pass cost against SQLite's Lemon
  semantic reductions. Review generation sources and all 412 pinned productions,
  public lossless parsing and diagnostic/error ordering before choosing a pilot.
- [x] Prototype a representative generated semantic-construction slice outside
  the shipping path. Compare total parse/bind time, code size, startup, allocation
  and maintenance burden; cover common SELECT/DML plus windows, CTEs and errors.
- [x] Make an explicit feasibility decision. Proceed to implementation only if
  one coherent generated path can replace duplicated semantic work without
  maintaining another grammar/evaluator or significantly increasing complexity.
  Otherwise preserve the evidence and defer the broader rewrite.
- [x] If admitted, complete grammar coverage and retire superseded semantic
  construction; run public parser/prepare parity, malformed-input/limit/UTF-8/tail
  cases, JIT/AOT consumers and all preparation/common controls. Preserve an
  independently useful public lossless view without duplicating SQL semantics.
  **Not applicable after the measured rejection: no shipping rewrite was admitted.**

Acceptance: either a fully validated simpler replacement or a documented
feasibility rejection. A partial second parser must not enter production.

Completed 2026-11-02 with a [documented feasibility rejection](performance/performance-m21-semantic-feasibility.md).
Reviewed all 412 productions and measured a 32-action generated semantic slice
outside the shipping path. The corrected direct-switch pilot passes 383 affected
tests, actually reuses generated expressions, but regresses all 107 preparation
scenarios in both observations and increases allocation/retained state. Keep the
single existing production parser and defer a coherent full rewrite; the
conditional full-grammar/JIT/AOT implementation work was not activated.

### M21.4 — Improve execution layout and bounded sort/aggregate working sets

- [x] Attribute join, correlated/derived, group/window/median, DISTINCT/OR/IN and
  sort costs to actual row copies, iterator transitions, decoding and comparisons.
  Compare existing bound frames/pipeline with VDBE registers and native sorters.
- [x] Prototype denser private execution slots, small reusable scratch storage
  and hoisted shared operations inside the existing executor. Consider internal
  batches only where first-row/cancellation/callback order remains unchanged;
  reject another vector executor or globally shared mutable scratch.
- [x] Evaluate compact keys, retained survivor capacity and larger explicit
  sorter/ephemeral budgets separately. Implement accepted representation changes
  and bounded memory policies; preserve stable order and the existing spill path.
- [x] Add differential lifetime, correlated reentrancy, mixed-type/NULL/collation,
  late-failure, first-row, small top-K and forced-spill tests. Include the earlier
  root-array and separate-join counterexamples, fast scan/INTERSECT and point DML.
- [x] Record full affected-family and common-control timings, allocations and
  peak/retained memory for first, repeated and complete consumption; reject a
  reduced-allocation change when elapsed time or protected behavior worsens.

Acceptance: measured reductions within one execution pipeline, with independent
owned outputs and no regression in basic or correlated operations.

Completed 2026-11-02: [implementation and SQLite comparison](performance/performance-m21-execution-json.md),
24-workload attribution (`benchmarks/results/m21-pipeline-attribution.json`) and
verified qualification (`benchmarks/results/m21-execution-json-qualification.json`).
Retained concrete private frame arrays; public outputs and reentrant ownership
remain independent. The extra 8 B per single-source frame is measured explicitly.
Top-100 sort improves 6.7/9.0% and full join 8.8/9.9% in the complete matched sweep.
The existing compact top-K/survivor representation remains; 2/4/8 MiB sort and
1/8/64-connection ownership experiments do not justify a larger default.
Both runtime policies retain 28 engine and 13 provider controls; initial default
FTS flags, identical-binary variation and unchanged-workload follow-ups remain
visible. No established causal common read/write regression was found.

### M21.5 — Reduce JSON ownership, path and changing-document work

- [x] Separate virtual-table preparation from execution and profile the existing
  four-entry parse cache, input conversion, path lookup, traversal and JSONB editor
  against native `json.c`. Retain short, long, repeated and unique input controls.
- [x] Prototype compact constant-path/child-offset metadata or a byte-capped
  wider working set inside the existing document/scope owner. Investigate UTF-16
  root conversion and long changing-document parse/render work; avoid another
  document graph, parser or cache layer.
- [x] Implement only repeatable wins; add tests for duplicate/escaped labels,
  malformed trailing input, JSON5, deep paths, subtypes, mutable inputs, retained
  outputs and nested calls. Verify memory release and pressure/eviction behavior.
- [x] Measure JSON/scalar execution, first use, changing/rotating cache misses,
  virtual controls and common reads/writes. Preserve the rejected vector-parser
  short-input controls and report extra-memory gains separately.

Acceptance: lower completed JSON cost with no short-call penalty, hidden
validation deferral or unbounded input retention.

Completed 2026-11-02: [JSON implementation, cache/budget decisions and measurements](performance/performance-m21-execution-json.md).
Reuse label headers, rendered next offsets and the UTF-8 root conversion inside
the existing document owner. Full-sweep mutation improves 3.5–4.4%; long-root
companions improve 12–17%. Rejected the wider 4/8/16-entry × 2/4/8 MiB cache
matrix and larger initial parse buffer because short unique/miss paths regress.
Default-runtime transitional long-JSON flags and their longer/identical controls
remain explicit; long changing-document parsing is still a future target.
Added 12 differential/lifetime cases. Final validation: 5,229 Release engine,
857 affected Debug, 14,228 SqliteFast parity and 1,893 provider tests pass,
with 12/0/21/24 existing skips respectively. The provider's immutable M20 source
freeze remains intact; its reviewed-change ledger records M21.2 and M21.4–M21.5.
All testing stayed on macOS with recorded free disk space above 24.79%; final
three-platform confirmation and the broader numerical goals remain open.

### M21.6 — Improve cold FTS reads and repeated complex consumers

- [x] Attribute cold/large/LIMIT, prefix/synonym, phrase/rank and rowid/content
  costs after the existing encoded-position optimization. Compare current
  posting/merge/expansion/shadow work with `fts5_index.c`, `fts5_expr.c` and FTS3.
- [x] Prototype compact seek/rowid metadata, query-local expansion reuse and
  measured encoded-versus-decoded entry selection within existing ownership.
  Test larger bounded lookup working sets separately from first-miss improvements;
  charge admission and subsequent position use, including retained borrowers.
- [x] Investigate shared shadow positioning only within the existing private
  statement lifetime. Preserve lazy content authorization and error timing;
  reject eager unused-column reads or another cursor-borrowing lifetime mode.
- [x] Implement accepted changes with FTS4/5 tests for native-written indexes,
  signed/extreme rowids, reverse/no-index scans, prefix/synonym/NEAR/NOT, contentless
  and external content, changing writes, cancellation and independent consumers.
- [x] Measure cold first row, early LIMIT, full completion, warm reuse and later
  rank/phrase/snippet consumers; include all 62 read cases and fast warm controls,
  plus ingestion and common SQL guards. Keep actual retained/peak bytes visible.

Acceptance: better end-to-end reads without shifting decode costs to another
consumer, duplicating complete posting graphs or slowing warm/basic paths.

Completed 2026-11-02: [implementation and SQLite comparison](performance/performance-m21-fts.md),
[all 62 read identities and attribution](performance/performance-m21-fts-attribution.md),
verified qualification (`benchmarks/results/m21-fts-qualification.json`).
Retained existing packed entries as input to the existing expression cursor,
one query-local prefix expansion and ordinal position access. Complete cached
phrases improve 68–69% and repeated-prefix NEAR 32%; the original 62 read cases
retain the same threshold counts. Rejected earlier packing, extra reverse rowid
metadata, larger defaults and physical shadow-cursor sharing. The final 38
native/managed budget histories charge admission, later consumers, active evicted
borrowers, rollback and disposal; 8 MiB/128 entries remain the default.

### M21.7 — Explore a coherent replacement for pending FTS posting graphs

- [x] Profile token/key creation, sorted maps, position lists, document maps,
  undo and flush versus SQLite's append-oriented `fts5_hash.c`. Reconcile M16's
  rejected adapter and M19 large-posting growth fixes before selecting a layout.
- [x] Prototype one compact append-oriented store with dense offsets and bounded
  retained capacity. Require direct token producers, pending-query readers,
  update/delete, undo and flush consumers; reject a packed cache that still
  requires the complete graph or repeated encode/decode conversion.
  **Prototype rejected: pinned undo prevents bounded reclamation. The proposed
  general 16 MiB retained-buffer cap and native segment integration are not implemented.**
- [x] Compare current/equal-memory and explicitly larger pending thresholds.
  Track live/slack/dead bytes, oversized terms, rowid replacement and nested
  savepoint memory; define compaction/reclamation using existing ownership.
- [x] If the full slice passes the simplicity gate, integrate it and remove the
  replaced representation. Add FTS4/5 native-integrity, arbitrary tokenizer-byte,
  detail-mode, repeated-write, flush/failure, rollback/reopen and large-posting tests.
  Otherwise retain the prototype evidence and a precise rejection/defer reason.
- [x] Measure ingestion + pending query + commit/flush + later reads, all write
  families, small and changing transactions, NORMAL/FULL and peak memory. A
  token-only or reduced-allocation result cannot qualify the implementation.

Acceptance: a single maintainable producer/consumer representation with a
substantial complete-work gain, or an evidence-backed rejection of the approach.

Completed 2026-11-02 with an [evidence-backed rejection](performance/performance-m21-fts.md#direct-pending-store-feasibility-experiment).
The direct producer/query/undo/encoded-flush model completes four histories
31–44% faster than its graph model, but allocates more in those ordinary cases,
has no large-posting time gain and retains dead/slack capacity under checkpoints.
Those are model ratios, not SQLite ratios; the experimental envelope is not a
persisted native segment. Two span-token comparer pilots also regress insertion
and are removed. Native/managed 1/2/4 MiB ingestion-through-read histories and
nine ownership/rollback histories justify keeping the current representation and
default. Conditional production integration was not activated.

### M21.8 — Reduce FTS merge work and assess finer continuation

- [x] Compare current FTS4/5 input iteration, encoding, leaf writing and persisted
  continuation with native merge writers; separate request latency, total work
  and GC/IO history. Retain rejected winner-state/checkpoint-batching controls.
- [x] Prototype reuse or batched encoding within the existing merge owner and
  evaluate bounded working-memory changes. Measure full ingestion/flush/merge
  completion and subsequent reads, including an unchanged/no-work request.
- [x] Assess intra-term continuation as a separate decision: native-compatible
  first-rowid rewriting, position/page state, footers/doclist indexes, tombstones
  and atomic publication must fit a simple coherent extension. Reject or defer
  it if state-machine complexity outweighs measured latency/completion benefit.
- [x] Integrate only admitted changes with native-started resume, rowless/large
  doclists, secure-delete, rollback/late failure, reopen and crash/integrity tests.
  Report requested versus actual pages/bytes, step tails and complete work for
  all merge/maintenance cases; do not count deferred work as a speedup.

Acceptance: lower total work or justified latency improvement with disclosed
completion cost, unchanged durability and no broad merge coordination framework.

Completed 2026-11-02: [writer changes and complete-work measurements](performance/performance-m21-fts.md#merge-decisions-and-completed-work).
Reuse the outer term boundary and reserve ordinary two-byte row headers once
inside the existing writer. Staged completion gains are about 1–4%; final full
work remains near 2× native. Keep existing buffers, publication and term-boundary
budgets. Both engines emit 33 pages for the request-1/16 large-term fixture;
intra-term continuation is deferred because native-compatible rowid/footer/index
repair and atomic trimming require substantially more state. Tails, actual output
bytes/pages, GC/I/O, native resume, no-work requests and FTS4 controls are retained.

Final M21.6–M21.8 validation: **5,246 Release engine, 617 affected Debug,
14,228 SqliteFast parity and 1,893 provider passes**, no failures. Release omits
12 platform cases and four explicit performance experiments; parity/provider
retain 21/24 existing exclusions. The pending prototype's explicit measurement
also passed separately. Added 17 ordinary differential/ownership cases.
Both runtimes retain 28 common engine and 13 provider controls; all primary and
follow-up flags remain in the [regression review](performance/performance-m21-fts-review.md).
No established causal protected point/indexed read/write regression was found.
The unchanged 448 scenarios measure **72/156/259/339/441** below
**1/1.2/1.6/2/5×**, versus matched **70/161/262/340/441**; worse counts are retained.
Overall M21 numerical goals and final three-platform confirmation remain open.

### M21.9 — Improve RTREE locality and attributed callback overhead

- [x] Profile RTREE node acquisition/validation, LRU bookkeeping, coordinate
  decoding and callback setup against native `rtree.c` and VDBE function calls.
  Distinguish already-implemented packed-node/span and aggregate-argument reuse.
- [x] Prototype compact per-node metadata or a larger bounded working set in the
  current cache. Separately assess callback boxing/conversion/context ownership;
  avoid eager query-specific structures and new callback dispatch systems.
- [x] Integrate qualifying changes and test dimensions, tiny/zero-cache pressure,
  broad/point/thrashing reads, mutation/splits, rollback, recursive callbacks,
  UTF-16 and retained values. Preserve independent snapshots and native integrity.
- [x] Measure all 10 spatial and 14 managed-API scenarios, first use, common and
  multiple-window controls. Protect fast RTREE unchanged updates/commits and
  reject revival of register borrowing that regresses window execution.

Acceptance: useful read/setup gains with bounded ownership and unchanged fast
mutation/callback behavior; source cleanup alone is not a performance claim.

Completed 2026-11-02: [implementation and measurements](performance/performance-m21-locality.md),
[SQLite/source attribution](performance/performance-m21-locality-attribution.md)
and [verified regression review](performance/performance-m21-locality-review.md).
Retain intrusive RTREE cache entries, one-span point search and removal of a
duplicate rowid refresh. Original range/point times improve 3.3–3.6%; original
fast mutation/commit paths remain. Callback/window ownership stays unchanged:
context-phase attribution does not justify another dispatch or borrowing system.
The 1/2/5-dimensional cold/pressure/retained-reader controls and native integrity
pass. Larger 2×/4× cache allowances help selected broad working sets but do not
change defaults; the JIT-attribute pilot is rejected. All ten spatial and fourteen
API cases, first use, windows and common/provider controls are retained. Short
default-runtime flags remain explicit, with identical-binary and longer-history
comparisons; this is not a claim that every default observation improved.

### M21.10 — Review storage, maintenance and shared primitive opportunities

- [x] Attribute remaining pager/index/owned-cursor, BLOB undo/backup, spill and
  codec costs against native B-tree, pager, WAL, backup and record code. Separate
  production locks from generic ownership diagnostics and native PSOW contracts.
- [x] Prototype additional cell/key metadata under existing resident-page versions,
  bounded cursor scratch, copy elimination or working-buffer/undo-budget changes.
  Measure equal-budget work first and larger-memory profiles separately; fills,
  eviction and write invalidation must remain cheap and local.
- [x] Implement only qualifying shared changes with moved-file, readmark, active
  lease, mutation/savepoint/rollback, corruption, short-IO/full-disk, backup and
  partial-BLOB failure tests. Preserve native file format, locks, validation,
  FULL sync/padding and checkpoint/close work.
- [x] Admit low-level SIMD/JIT/layout changes only for an attributed real-consumer
  win with a small portable fallback. Retain short/opposite-endian, NULL-heavy,
  dense/mixed/wide-record, caller-buffer/owned and cold/tiny-cache controls.
- [x] Measure complete storage/maintenance/primitive families, end-to-end reads
  and writes, BLOB/transfer and NORMAL/FULL tails. Reject broad checkpoint batching,
  weakened generic shared-owner contracts and speedups achieved by memory leaks.

Acceptance: measurable shared improvements without added basic-path overhead or
changes to the meaning of a benchmark/ownership guarantee.

Completed 2026-11-02: BLOB bookmark lookup now searches resident cell pointers
using existing full validation proofs, avoiding page copies and complete cell
arrays. Repeated local opens improve **51–52%**, overflow opens **20%**, with
about **89%/76% less allocation**. Ordinary SQL cursors gain no state. Full-chain
validation before writes, image refresh, leases and rollback remain. First
overflow use retains an approximately **1 ms JIT penalty**, reported separately.
No backup, WAL, generic shared-owner, undo-default or codec policy changes were
justified. The 1/2/4 MiB undo ladder, all primitive/storage/maintenance families,
complete transfers, NORMAL/FULL tails and all unfavorable confirmations remain
in the [report](performance/performance-m21-locality.md).

Final validation: **5,257 Release engine, 397 affected Debug, 14,228 SqliteFast
parity and 1,893 provider tests passed**, no failures/new skips. Eleven new cases
cover cache queues under real pressure, independent readers, dense BLOB pages,
active leases, mutation, splits, rollback and corruption; existing full-suite
fault, backup, callback and WAL controls also pass. The provider freeze remains
intact with four explicitly reviewed engine changes. The
qualification receipt (`benchmarks/results/m21-locality-qualification.json`)
verifies final hashes, all 448 identities, twelve primary regression flags and
subsequent controls. Counts are **78/163/263/337/441**, versus matched
**77/163/260/339/441**, strictly below **1/1.2/1.6/2/5×** in both observations.
Lost threshold passes are retained. Testing stayed on macOS; correctness runs
observed at least **24.818%** free disk. The subsequent M21.11–M21.12 qualification
and Windows/Linux confirmation are complete below; numerical goals remain open.

### M21.11 — Integrate accepted work and qualify the macOS candidate

- [x] Reconcile every experiment with retained/rejected/deferred evidence, removed
  production code, memory ownership and invalidation. Review combined code size,
  state/branch count and maintainability; remove experiment switches and reject
  interactions that require a new framework to remain correct.
  [Combined review](performance/performance-m21-integration.md): 12 experiments
  reconciled, unchanged memory defaults, no production experiment switches;
  33 production files, 293 added / 120 removed lines against the starting source.
- [x] Run the combined candidate versus the frozen starting build on all 448
  identities with two independent matched pairs. Report the five cumulative
  counts, disjoint bands, every gained/lost pass and all absolute/relative time
  changes; preserve original-budget and any proposed default-policy series.
  [Fresh macOS inventory](performance/performance-m21-final-macos-v1-full-scenarios.md):
  **76/166/271/340/441**, versus matched **71/159/263/333/441**, strictly below
  **1/1.2/1.6/2/5×** in both observations. Budgets are unchanged; follow-up
  controls do not replace these primary observations.
- [x] Run both runtime policies' common engine/provider controls and affected
  first-use/cache-pressure/steady-state/multi-connection histories. Resolve all
  regression flags with matched and identical-binary evidence, including existing
  M20 histories; reject causal protected losses instead of netting them against gains.
  [Final macOS review](performance/performance-m21-final-macos-regression-review.md)
  retains seven primary flags, all later flags, matched/identical controls,
  diagnostic source ablations and 26 isolated original SQL lifecycle cases.
  [Companions](performance/performance-m21-final-macos-companions.md) retain both
  runtime policies, 54 ownership/pressure processes, 42 provider and eight async
  cases. No established causal protected loss; primary counts remain unchanged.
- [x] Run Release/Debug engine, provider, parity, samples and async regression
  suites, affected unchanged M19 public Tcl/fault populations and relevant
  corruption/recovery tests. Verify JIT/trimmed/single-file/NativeAOT consumers
  affected by representation, callbacks or generated code; enumerate exclusions.
  Final provenance review found that fresh RTREE Python captures defaulted to
  the Release worker under Debug NUnit. All six macOS Debug sources pass again
  with corrected selection and per-capture engine-hash assertions. The new
  worker-selection control passes in both configurations; other selected public
  and fault groups already select the proper configuration. Superseded captures
  receive no Debug credit in the [correctness inventory](testing/m21-final-correctness.md).
  Coverage review added the complete `rtree3.test` allocator/owned-resource fault
  schedule; both macOS configurations pass with frozen-engine proofs.
  All 58 `fts5rowid` owners also pass in both configurations after allowing its
  complete 10,000-document fixture 60 seconds per SQL request; the Linux Debug
  run exposed the harness's former 10-second limit. No engine code changed.
- [x] Freeze the final source, packages, harnesses, native inputs, policy/budgets
  and reproducible macOS receipts for the cross-platform phase. Include separate
  42-case synchronous provider and small async checks, without adding to the 448.

Acceptance: a reproducible integrated candidate with no unexplained blocking
regressions. Numerical goal attainment is reported separately, even if still open.

### M21.12 — Confirm the final build on Windows and Linux

- [x] At milestone end, stage the frozen baseline and candidate on the configured
  [Windows host](testing/windows-development.md) and
  [dedicated Ubuntu 24.04 VM](testing/ubuntu24-vm.md). Verify source/native/runtime
  provenance and ≥20% disk reserve before and during work; use isolated artifacts
  and existing tools, not the older Ubuntu host as a substitute.
  [Frozen inputs and staging](testing/m21-final-reproduction.md): isolated
  checkouts, host-native dependencies, unchanged production source and verified
  historical audit inputs; 21% stop thresholds protect the 20% reserve.
- [x] Run Release/Debug correctness, affected public-corpus/fault cases and
  relevant package/JIT/trim/AOT consumers on both platforms. Reconcile platform
  exclusions by identity; do not claim earlier M19/M20 receipts test a changed build.
  Both hosts pass, including all six Debug RTREE sources, supplemental complete
  RTREE faults, FTS source confirmation and verified worker/engine hashes.
  The [correctness inventory](testing/m21-final-correctness.md) records 33 suites
  per remote host, all exclusions and retained same-engine crash campaigns;
  the deployment audit (`benchmarks/results/m21-final-deployment.json`) verifies
  package consumers and disk-guard receipts on all three hosts.
- [x] Run both observations for the original 448 identities on each platform,
  preserving the Windows unavailable capability. Compare each candidate with
  its same-host baseline, never macOS timings, and publish all five counts,
  gains/losses, absolute times, allocations and memory-policy differences.
  [Three-platform inventory](performance/performance-m21-final-inventory.md):
  macOS **76/166/271/340/441**, Windows **74/113/223/308/443**, Ubuntu
  **54/114/194/237/428**, strictly below **1/1.2/1.6/2/5×** in both observations.
  Windows retains one unavailable native identity; all other slots are measured.
  Every baseline pair, lost pass and unchanged budget remains in the inventory.
- [x] Confirm common engine/provider controls under both runtime policies and
  affected memory/first-use controls. Investigate Windows >5% flags and Linux's
  unexpected >30% slowdowns; reject established basic-operation losses on either.
  Keep separate provider and basic async results outside the engine denominator.
  [Final review](performance/performance-m21-final.md) retains matched/identical
  controls, isolated original SQL/write histories, generated-code comparisons
  and separate I/O attribution. All hosts run 54 ownership/pressure processes,
  42 provider cases against two native references and eight async checks.
  No established causal protected loss; lower-priority Linux default numeric/
  median directions remain explicit future targets. All original flags remain.
- [x] Fix any correctness/portability or blocking performance issue and repeat
  affected checks on all impacted hosts. If engine changes follow the frozen
  candidate, refresh final-source full-population receipts on all three hosts
  before declaring confirmation complete.
  Fixed historical PSOW fixture assumptions, Debug RTREE worker selection,
  the bounded FTS source allowance and Windows scratch-path/tool portability.
  Affected checks pass on all three hosts; all 342 production inputs remain
  identical to the frozen source. No engine change or full-sweep substitution.

Acceptance: one final source revision with complete, honest macOS/Windows/Linux
confirmation, available/unavailable accounting and no stale final-build evidence.

### M21.13 — Publish the outcome and preserve any open numerical gate

- [x] Publish a comprehensive final report covering all 448 scenarios by family,
  five cumulative thresholds, disjoint bands, both ratios and absolute times,
  gains/losses, protected controls, first-use/steady-state and memory tradeoffs on
  all three platforms. Separate provider/async and alternative-policy populations.
  [Final report](performance/performance-m21-final.md),
  [1,344 platform/identity slots](performance/performance-m21-final-inventory.md),
  [correctness and exclusions](testing/m21-final-correctness.md) and
  [reproduction guide](testing/m21-final-reproduction.md) are complete.
- [x] Reconcile adopted ideas with measured work reduction, code/state removed
  or added, memory caps and lifecycle tests; preserve rejected/deferred experiments,
  regression histories, exact commands/hashes and remaining optimization targets.
  The [combined review](performance/performance-m21-integration.md) records all
  12 decisions and the subsequent PSOW policy; the final reports retain the
  complete primary and follow-up observations, including unfavorable results.
- [x] Update architecture/API/configuration guidance for accepted default or opt-in
  memory policies, limits, ownership and deployment effects. Keep the provider
  thin and the SQLite/native-compatible behavior and supported scope explicit.
- [x] Evaluate **≥241/448 below 1.2× and ≥361/448 below 1.6× on macOS** using both
  unrounded final observations under the qualified shipping policy. Report old
  budget counts alongside any changed default. Mark numerical acceptance complete
  only if actually met; otherwise leave the gate open with the exact shortfall.
  The final macOS result is **166/448 and 271/448**, with unchanged budgets.
- [ ] **Numerical acceptance remains OPEN:** obtain at least **75 additional
  <1.2× passes and 90 additional <1.6× passes** under the shipping policy.

Acceptance: engineering/experiment completion and numerical success are separate
facts. No milestone is reported as meeting its performance goal through rounding,
discarded identities, opt-in-only results, hidden memory or slower basic operations.
