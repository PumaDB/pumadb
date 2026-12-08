# M17.9–M17.11: RTREE, callbacks and maintenance

Implementation and qualification on local macOS arm64, .NET 10.0.12 / SDK 10.0.401,
pinned SQLite 3.54.0. The immediate engine anchor is `m17-fts-c16`
(`4215c6c26deaffe78714520bf7ce7400621239e09f13daa3b1b3218a4273bef7`);
the fixed M17 ledger anchor remains `m17-c10-control`.
All **12 M17.9–M17.11 checklist items are complete**. The broader M17.1
regression obligation and the overall <1.2× goal remain open.

Ratios are managed elapsed time / native SQLite elapsed time. Paired reports
run complete frozen families in opposite engine orders, with the original
warmups, repetitions, fixtures and policies. Their five counts are cumulative:
both **unrounded** paired ratios must be strictly below 1×, 1.2×, 1.6×, 2× or
5×. A partial-family count is not a replacement for the 448-scenario count.
Instrumented work and I/O runs are separate from clean timing acceptance.

## Current C23 numerical qualification

Both complete original 448 histories pass all **7/7 RTREE**, **3/3 API** and
**2/2 matching original maintenance** targets below 2× in both unrounded pairs.
All **24 additional clean matched maintenance endpoints** also pass. All 22
integration populations, separate default-runtime families, work profiles,
maintenance I/O and pager diagnostics are complete. Broader regression findings
remain distinct from these numerical target gates.
See [all fourteen assigned targets and matched endpoints](performance-m17-late-c23-targets.md).

| Cumulative threshold | Current, fixed history / 448 | Fresh fixed anchor / 448 | Current, immediate history / 448 | Fresh immediate anchor / 448 |
| --- | ---: | ---: | ---: | ---: |
| <1× | **76** | 76 | 79 | 78 |
| <1.2× | **173** | 157 | 179 | 178 |
| <1.6× | **259** | 231 | 255 | 251 |
| <2× | **341** | 284 | 344 | 331 |
| <5× | **440** | 437 | 440 | 439 |

The [fixed 448 ledger](performance-m17-late-c23-ledger.md) closes **60/165**
original >2× misses and retains **105**. **281/283** original controls remain
below 2×. Two formerly passing FTS controls cross the threshold in one pair:
`common-desc-none` (**2.019 / 1.900×**) and `common-rowid-multilevel`
(**1.804 / 2.016×**). Their original observations remain in the ledger.
Eight scenarios miss <5×. These counts do not establish the overall <1.2× goal.

Cross-page backup retains its different output contract: SQLite adopts the
source page size in a DELETE destination; PumaDB honors the requested size
through a WAL rebuild. The original 1024→4096 case remains **2.046 / 1.474×**
in the immediate history. It is not relabelled as an equivalent conversion or
removed from the 448. Broad FTS, runtime-history and primitive regression flags
remain recorded; passing the assigned numerical gates does not close the global M17.1
regression obligation.

| Selected case | Current slowdown ×, immediate pair | Managed time change |
| --- | ---: | ---: |
| RTREE point | 1.881 / 1.850 | −19.5 / −19.3% |
| RTREE changing update | 1.661 / 1.602 | −46.1 / −47.2% |
| RTREE insertion | 1.868 / 1.763 | −34.2 / −37.9% |
| RTREE deletion | 1.958 / 1.858 | −32.4 / −36.7% |
| Aggregate callback | 1.920 / 1.909 | −23.4 / −22.2% |
| Custom-collation sort | 1.934 / 1.906 | −18.9 / −21.1% |
| Custom-collation DISTINCT | 1.674 / 1.772 | −44.1 / −41.9% |
| VACUUM INTO, 1,024-byte output | 1.885 / 1.898 | −29.3 / −29.3% |

The [complete populations and per-family counts](performance-m17-late-c23-overview.md),
[all API, geometry, large-tree and startup controls](performance-m17-late-c23-metrics.md),
[work attribution](performance-m17-late-c23-work.md),
[clean maintenance phases](performance-m17-late-c23-maintenance-clean.md),
maintenance I/O (`docs/performance/performance-m17-late-c23-maintenance.md`) and
pager contracts (`docs/performance/performance-m17-late-c23-pager.md`) retain the full measurements.
No fixture, cache envelope, warmup, collection or durability policy was changed
to obtain the passing counts. Default runtime remains a separate execution
history: for example, aggregate callbacks are **11.145 / 11.409×** there.
The untiered acceptance gate is not a claim that every runtime history is below 2×.

## Historical C16 complete matrices

The frozen late C16 checkpoint completed both original 448-scenario histories.
These are historical counts. Subsequent rejected and retained candidates are
documented below; the C23 counts above are the current complete matrices.
Its complete integration populations are listed in the
22-cohort overview (`docs/performance/performance-m17-late-c16-overview.md`).

| Cumulative threshold | Current, fixed-anchor history / 448 | Fresh fixed anchor / 448 | Current, immediate-anchor history / 448 | Fresh immediate anchor / 448 |
| --- | ---: | ---: | ---: | ---: |
| <1× | **79** | 74 | 78 | 80 |
| <1.2× | **178** | 160 | 181 | 176 |
| <1.6× | **260** | 231 | 250 | 252 |
| <2× | **347** | 285 | 344 | 324 |
| <5× | **439** | 437 | 439 | 439 |

The fixed 448 ledger (`docs/performance/performance-m17-late-c16-ledger-ledger.md`) closes **64 of 165**
original >2× misses and retains **101**. All 283 original controls remain below
2× in that history. Nine cases still miss <5×. These counts are neither
workload-weighted nor evidence that the overall <1.2× goal has been reached.
The immediate comparison (`docs/performance/performance-m17-late-c16-qualification-scenarios.md`)
and fixed comparison (`docs/performance/performance-m17-late-c16-fixed-scenarios.md`) retain
every original row, absolute batch time, allocation and flag.

## Implementation checkpoints

| Candidate | Change | Evidence |
|---|---|---|
| C1 | Cache RTREE shadow SQL/constraint layouts; scalar mapping reads; coalesce deletion/reinsertion publication | 65 original scenarios (`docs/performance/performance-m17-late-c1-scenarios.md`) |
| C2 | One custom DISTINCT tree descent; recycle nonprojected top-N survivors; avoid unnecessary UTF-8 value copies; separate aggregate stepping from result conversion | 52 API/query scenarios (`docs/performance/performance-m17-late-c2-scenarios.md`) |
| C3 | Omit unchanged RTREE bounding-box publication; stream index/WITHOUT ROWID reconstruction; correct observable ROWS window callback ordering | 65 original scenarios (`docs/performance/performance-m17-late-c3-scenarios.md`) |
| C4 | Direct contiguous aggregate input registers; one cleared RTREE cursor lease; exclusively reuse decoded mutation nodes; batch shadow binding/cleanup under the existing connection gate | 91 scenarios (`docs/performance/performance-m17-late-c4-scenarios.md`) |
| C5 | Reuse encoded RTREE buffers; serialize only changed cell positions | 39 extensions (`docs/performance/performance-m17-late-c5-scenarios.md`) |
| C6 | Isolate RTREE shadow methods from FTS runtime history; read only required nonleaf endpoints; streamline aggregate step setup | 65 scenarios (`docs/performance/performance-m17-late-c6-scenarios.md`) |
| C7 | Retain validated parent mappings; remove virtual INSERT materialization overhead; keep full ordinary index leaves with a pending divider | 103 scenarios (`docs/performance/performance-m17-late-c7-scenarios.md`), 30 maintenance/I/O controls (`docs/performance/performance-m17-late-c7-maintenance.md`) |
| C8 | Direct coordinate comparisons; remove mutation search closures and redundant mapping argument arrays | 39 extensions (`docs/performance/performance-m17-late-c8-scenarios.md`) |
| C9 | Batch adjacent selected WAL frames/database pages during checkpoint, preserving observer boundaries | 36 pager/maintenance controls (`docs/performance/performance-m17-late-c9-scenarios.md`) |
| C10 | Direct prepared-shadow slots; batch contiguous private undo migration | 448 scenarios (`docs/performance/performance-m17-late-c10-qualification-scenarios.md`); rejected as a final candidate because FTS WAL/NORMAL batch updates regress |
| C11 | Restrict virtual INSERT input reuse to RTREE, restoring other modules' previous input materialization | 51 scenarios (`docs/performance/performance-m17-late-c11-scenarios.md`); the FTS regression persists, so this does not establish its cause |
| C12 | Scope checkpoint batching to fresh VACUUM output; restore general virtual INSERT improvement; unroll 2D area/containment and borrow the stable ChooseLeaf cell array | 63 scenarios (`docs/performance/performance-m17-late-c12-scenarios.md`), no repeated >10% flags |
| C13 | Skip unchanged mapping tests and clear only removed encoded tail cells; try additional rectangle length guards | 39 extensions (`docs/performance/performance-m17-late-c13-scenarios.md`); insertion still crosses 2× |
| C14 | Remove the extra rectangle guards; try a value-type split comparer | 39 extensions against C12 (`docs/performance/performance-m17-late-c14-scenarios.md`); insertion 2.003 / 2.008× remains open |
| C15 | Port SQLite's small dimension merge sort directly; retain equal-bound ordering without comparer/delegate dispatch | 65 original scenarios (`docs/performance/performance-m17-late-c15-scenarios.md`), no repeated >10% flags; broad qualification stopped after three cohorts for the cache-accounting fix |
| C16 | Retain and charge the decoded node's encoded buffer when its packed entry has been evicted | Both 448 matrices, 22 integration cohorts and maintenance controls complete; default window callback regression prevents final acceptance |
| C17 | Remove array-enumerator size accounting; extract the managed ROWS callback loop; correct FOLLOWING and empty-frame callback lifecycles | 3,982 engine tests pass; untiered windows improve 14–17%; full qualification stopped after one cohort for large-offset differential tests |
| C18 | Try optimized-on-first-use compilation for two callback drivers and two window evaluators | Rejected: first window query adds about 9 ms without sustained window gain |
| C19 | Retain normal tiering for the large evaluator, keep the three smaller first-use annotations | Rejected: no repeatable aggregate/window gain; first window query still adds about 1 ms |
| C20 | Restore normal JIT policy; preserve full 64-bit offsets for ROWS callback scheduling, clip only row positions | 3,985 engine and 13,611 parity tests pass; 448 checkpoint counts 78 / 172 / 260 / 337 / 439; qualification stops after 16 complete cohorts because insertion and one VACUUM pair cross 2× |
| C21 | Update last-published RTREE cell ownership without cloning immutable geometry | 103-scenario ablation (`docs/performance/performance-m17-late-c21-owner-ablation-scenarios.md`): insertion saves 72.8 B/op, changing updates save 40 B/op; no repeated >10% flags, no consistent insertion timing gain |
| C22 | Seek the rightmost node key instead of scanning a wrapped MAX aggregate; preserve borrowed buffer copies, trigger prepare policy and active mutation state | 103-case comparison (`docs/performance/performance-m17-late-c22-allocation-ablation-scenarios.md`) saves 331.2 B/insertion; 15 complete integration cohorts and the 448 checkpoint are retained; insertion 2.087 / 1.830× leaves its gate open |
| C23 | Start node publication at the first changed cell; invalidate the prefix proof on split/reorder and charge added metadata within the existing budget | 103-case ablation (`docs/performance/performance-m17-late-c23-suffix-ablation-scenarios.md`): insertion 1.819 / 1.759×, time −0.6 / −3.9%; 3,997 engine / 13,611 parity tests pass; both 448 histories and all 22 integration populations complete |

The clean archived production hashes are:

- C1: `c0050a2e47b8d2d5adc0257128dfc07da59fa0793e7e8bf752da411d4e355ab6`.
- C2: `263050e067d8396f5ba116be0ffb670f9bed6e195846227cc8a1d399e4ab5bd9`.
- C3: `3262fef3d0c15c0379ea7a124e0dabaa095ef442dcd7490b08a69041cdc905cd`.
- C4: `63d613788ec76bf94ade7d05e9d4925bfce8fd0c1c167e420abce6f1008853e9`.
- C5: `893ee3a431434218392f9c9e4ad886b2859b43132fc361ff95e0ff3568324c11`.
- C6: `f7cc00b2d1d03e481acd4a18763fd00c1abc26ca419c008eab83f639abbe6266`.
- C7: `d508509fa322c68a110c791a0783b4c25432f2a337959af943093669946d115e`.
- C8: `96034c5d80fbdfe6638d5a072b046312b9e4cab0fc99d3d30965a217aa0cdfe9`.
- C9: `ef71fc39f3d82450da5b7b6599c5a74a0f4c4b996e476cff61bac68290e22ccd`.
- C10: `16826f266f220ff242afb33bb306248034f5a90ca90bbd9477b8fc3417ee91cf`.
- C11: `cec6326f85565627785d1a34d3adb61e68961aa563fbf4846016c7185c344fe5`.
- C12: `a4fa3aeacf062979e38f824a4a9902163a5e64bf35e41eb7818397a4280094fe`.
- C13: `8659c640f92f7d80fa39b6280b3cf79536a315a9f1f9dd508c0d46eefde7593e`.
- C14: `1ba42fbb0095667e30a1d6f81f9393a8d1ef23b73f20968e5b31c7ba3ba0b6a0`.
- C15: `5a91b0e614ddc0e0c8bd63ec81ec066aefc9e3dbbc08bd4db1dddc15c1803d8c`.
- C16: `83e54d35004589f399cef072578f878c2afad2a0473079129e6217cc7ee927ad`.
- C17: `404076a1cf709440304bc0fc5397fba2351c7c358f67987ed0c1e25eee182532`.
- C18: `a83c334ff0105467e4608021c4358a2be41df08e0575a9f58bec782b34d98b38`.
- C19: `c66d2a72a7d5c86f6643b6e2e99520de7954335f3e40c64d262b0df979d96ed5`.
- C20: `868c306f5059f3bf781834b1be38e74841be4d1dd456c3e7696ad523b9d264dd`.
- C21: `3f88b399641f3061f0f6aade97ecfe5e11e6852d85a095e449388d9e61bcab73`.
- C22: `6902f388c1b13d0dfe87d47e401b8373f907160a70d84d8a0e89ec97a6ac7ab7`.
- C23: `ee3150d75f74cad30d98f8e4fae751d0c120d495792e072c0fdf4006dc6f8230`.

All six original harnesses are copied from the immediate FTS C16 anchor. Candidate archives, source
snapshots, native hashes, raw samples and reversed-pair manifests are retained
under `artifacts/performance/` and `benchmarks/results/`, with prefix
`m17-late-`. Failed build/test receipts are retained too.

C10's full 448 gives cumulative counts **80 / 180 / 255 / 342 / 438**;
the freshly paired immediate anchor gives **81 / 176 / 247 / 330 / 440**.
These are intermediate results, not final acceptance. FTS WAL/NORMAL batch
updates increase **52.9 / 51.2%** in managed elapsed time. Their timed allocation,
WAL bytes and index geometry are unchanged, but every current sample incurs
one Gen0 pause of approximately 1.2 ms; the anchor's timed batches have no
collection. Restoring FTS virtual INSERT materialization in C11 does not
resolve it (**50.2 / 51.1%**). Attribution must include setup/GC history rather
than treating an unchanged per-operation median as proof of no regression.

Complete 12-case causal histories narrow that regression to C9's general
checkpoint batching. C8 (`docs/performance/performance-m17-late-c8-fts-causal-scenarios.md`)
changes NORMAL batch time **+2.6 / −1.3%** without timed GC;
C9 (`docs/performance/performance-m17-late-c9-fts-causal-scenarios.md`) changes it
**+49.4 / +53.6%**, with the additional collection. C12 retains batching for
fresh VACUUM outputs and restores ordinary single-page checkpoints. C11's
duplicated virtual INSERT path is rejected because it did not address the cause.
No collection, warmup or fixture change is used in acceptance.
C12 removes the timed NORMAL batch collection in both runs and has no repeated
>10% flags across all 63 extension/FTS/maintenance cases. The additional
rectangle guards in C13 did not establish an improvement; C14 removes them.

### M17.9 source comparison and safeguards

SQLite `ext/rtree/rtree.c` retains prepared shadow statements and cached nodes.
PumaDB already cached programs, but rebuilt their SQL and parsed constraint
strings repeatedly. C1 removes that allocation while keeping normal statement
execution and invalidation. Point mappings no longer need result-row arrays.

`rtreeDeleteRowid` / `rtreeInsertCell` retain geometry and mapping ownership.
PumaDB published an intermediate deletion before inserting the replacement.
The private mutation now publishes its final node once. Conflicting-row
`UPDATE OR REPLACE` still publishes the first deletion: underflow may move the
second row's mapping. Choose, split, reinsertion and rounding are unchanged.

`fixBoundingBox` recomputes a union. C3 computes the same union on the stack,
compares its bits with the previous bounds and writes only changed parents.
It still visits/validates the ancestor chain. C3 changing-update ratios are
**2.151 / 2.183×**, versus **3.074 / 3.503×** in the paired anchor, with
allocation **6,679 B/op** versus approximately **11,214 B/op** previously.
NORMAL batches are **2.124 / 2.119×**; FULL batches **2.011 / 2.047×**.
Point/range, insertion and deletion remain open at this checkpoint.

Spatial readers own packed nodes. Mutations are excluded while any reader is
active; failed mutations discard cached state, and pager image changes
invalidate it. C4 can therefore borrow decoded mutation nodes exclusively.
The cursor pool retains one cleared ordinary cursor, without rerouting RTREE
through the reusable virtual iterator that previously regressed default-runtime
histories. Nested readers receive separate leases. The node cache byte envelope
and all pager/cache settings remain unchanged.

C5–C8 remove further work visible in `nodeOverwriteCell`, `nodeParentIndex`
and `rtreeLeafConstraint`: encode changed cell positions, reuse an acquired
parent relationship, and directly test the requested coordinate relation.
Parent mappings enter the cache only after a validated shadow read or successful
mapping publication. Direct shadow writes invalidate them through the pager image.
Nonexact large integers keep the general comparison. C10 indexes prepared
statements directly, with a disposal generation and ordinary schema reprepare;
no shadow SQL bypass or expanded node cache is introduced.

C8 improves range **2.309 / 2.266 → 1.943 / 1.864×**, point
**2.380 / 2.421 → 1.854 / 1.893×**, deletion
**2.846 / 2.925 → 1.980 / 1.954×**, and changing updates
**2.923 / 3.157 → 1.691 / 1.700×**. NORMAL/FULL batches are
**1.679 / 1.724×** and **1.670 / 1.636×**. Changing-update allocation
falls **11,214 → 3,809 B/op**. Insertion remains **2.089 / 2.216×**
at C8 and therefore does not close the milestone's numerical gate.

C12–C14 additionally follow `cellArea`'s fixed-dimensional arithmetic and
`ChooseLeaf`'s stable two-pass selection. Array/list ownership and tie rules
stay unchanged. An encoded cell's identity proves both its coordinates and
published owner are unchanged, so Flush can omit its mapping checks too.
New buffers are zeroed; shrinking clears only the formerly occupied tail.
The common insert still narrowly misses the gate at C14, despite substantially
lower cost than the immediate anchor. These intermediate results do not
qualify a <2× claim.

C15 ports `SortByDimension` from
[`rtree.c`](../../vendor/sqlite/source/ext/rtree/rtree.c) directly. It recursively
merges dimension order, selecting the right half when both bounds are equal,
as before. A small stack scratch buffer replaces comparer/delegate dispatch;
large imported nodes use a bounded per-split array fallback. Split margin,
overlap/area selection, choose rules and publication remain unchanged.
Insertion reaches **1.958 / 1.875×** in the focused C15 comparison; all seven
assigned RTREE scenarios pass <2× there. Full histories still determine final
acceptance. Allocation per 250 inserted rows falls **511,624 → 507,952 B**
between C12 and C15; this small allocation reduction alone does not explain
the elapsed gain.

Review then found an eviction edge case: an unchanged decoded node could retain
its encoded array after its packed entry was evicted, but re-admission failed
to charge that array. A regression test fails on C15 with **1,944 B charged
instead of 2,392 B**. C16 reuses the existing encoded buffer for the readmitted
packed owner and charges it once. The same test and full suites pass. The budget
is unchanged; this repairs accounting rather than increasing the allowance.
C15's completed `layers`, `layers-default` and `spill` histories are retained,
with an explicit stop marker and without claiming a complete qualification.

C21 updates the cell's last-published owner tag after a successful mapping write,
instead of allocating another cell containing the same immutable ID and coordinates.
Its complete 103-case comparison with C20 saves **72.8 B/insertion** and
**40 B/changing update**. Insertion timing changes **+13.2 / −7.5%**, with
**2.061 / 1.960×** slowdown; this is an allocation improvement, not evidence of a
consistent elapsed-time gain or a closed numerical gate.

The retained C21 EventPipe capture runs the complete 39-case extension history.
Stacks below `RtreeTable.Split` include `GeneralAggregateRows`, query planning,
`SqlRow`, `RowPart` and projection arrays. The first node allocation per mutation
used `coalesce(max(nodeno),0)`, which bypassed the top-level MAX shortcut and
scanned the node table. Native `nodeWrite` lets the INTEGER PRIMARY KEY assign a
new node ID. C22 uses `ORDER BY nodeno DESC LIMIT 1` to obtain the existing maximum
without a scan or application-overridable aggregate names. Allocation still
checks the current shadow table on each mutation that needs a new node.
These are sampled allocation and macOS safe-point-biased thread-time stacks,
including setup and warmups; they are not exclusive CPU percentages or clean
acceptance timings.

The complete C22/C21 comparison retains all 103 original query, API, extension
and maintenance cases. Insertion reaches **1.766 / 1.837×**, saves another
**331.2 B/op** and changes elapsed time **−19.5 / −4.5%**. All seven assigned
RTREE cases and all three assigned API cases pass <2× in this scoped history;
that does not replace either complete 448 history. There are no repeated >10%
managed-time flags. Generated transfer with small pages has a ratio-only flag
(**+11.1 / +19.0%**), with managed time **+8.6 / +7.5%**; the observation remains
in the report and is not a demonstrated consequence of the RTREE change.

The buffer reuse review also found an ownership error: an encoded node buffer
was marked owned even though later mutations could overwrite it. C22 marks the
binding borrowed, retaining its synchronous Step/reset lifetime without an
unconditional copy. A callback's `OwnedCopy` now detaches it. Native
`rtreeSqlInit` prepares shadow statements with `PERSISTENT | NO_VTAB`; C22
preserves that policy through Step-time trigger compilation and trigger cache
reuse. Recursive writes are refused before mutation, and their savepoint
enlistment/rollback no longer clears the active outer mutation's nodes.

The new tests exposed these failures before the fixes. An attempted native
indirect recursive-write probe aborted the test host; its binary snapshot,
log and partial TRX are retained in `m17-late-c22-unsafe-native-probe`.
It is not parity evidence and is no longer executed. Direct shadow-trigger
restrictions are compared with native SQLite; the handled indirect recursion
test checks the managed busy-write and outer-publication contract.

C22 completes 15 integration cohorts through the original 448 matrix, plus the
103-case ablation and separate 91-case default-runtime control. Its original
cumulative counts are **80 / 172 / 255 / 346 / 439**. Insertion is
**2.087 / 1.830×**, so the candidate is not accepted as completing M17.9.
The first insertion pair has identical allocation (406,952 B/batch), one Gen0
collection among seven samples and several slower non-GC samples; these facts
do not justify excluding any sample or treating the ratio as a pass. All other
assigned matching targets pass in that history. The orchestration parent was
stopped from scheduling later cohorts; the complete running cohort finished
and its explicit stop marker was honored.

C23 addresses another source-level difference from `nodeInsertCell` and
`nodeOverwriteCell`: Flush scanned every existing cell to discover that its
encoded identity had not changed. A node now records the earliest changed slot.
Appends, deletion shifts and parent-bound updates lower that boundary; splits,
root reshaping and freshly decoded nodes start at zero. Publication still
compares identities in the changed suffix, writes the complete shadow BLOB and
clears removed tail cells. The extra eight bytes of decoded-node metadata are
charged without raising the cache budget. Direct shadow-edit/append/shrink/
rollback differential tests supplement the existing split and underflow tests.
The new publication-slot counter is instrumented-only and unavailable in older
receipts; it is not inferred to be zero there.

The C23/C22 full-family ablation measures insertion **1.819 / 1.759×** and
time **−0.6 / −3.9%**; deletion changes **−0.6 / −4.0%**. Additional allocation
is **0.288 B/insertion**, consistent with the added node field. These are small
incremental gains, not a new >10% claim. Generated transfer into a nonempty table
has a retained managed-time flag (**+17.3 / +20.2%**) and ratio flag
(**+15.2 / +10.8%**). The RTREE-only source delta does not itself explain that
observation; the complete immediate/fixed histories do not repeat that flag,
and the original ablation remains part of regression review. The numerical gates
now run before supplemental qualification so a
failed complete history stops further scheduling without discarding it.

### M17.10 source comparison and safeguards

SQLite's ephemeral index admission can reuse a search result. The custom
collation `SortedSet` previously did `TryGetValue` and then `Add` for every new
DISTINCT key. Non-replacing admission now uses `Add`'s result; replacement still
preserves the selected owned value and its memory charge.

`select.c`'s limited sorter discards losing candidates before record ownership.
PumaDB did that comparison twice and allocated arrays/entries for every
replacement. The nonprojected path now compares once and reuses an evicted
entry after removal from the heap. Stable ties, payload ownership, PMA fallback,
budgets and callback exception cleanup remain intact.

`vdbe.c` `OP_AggStep1` consumes step errors, while `OP_AggValue` / `OP_AggFinal`
produce and convert results. PumaDB now has the same separation: discarded step
results keep error/size checks without returning a `SqlValue` or transcoding.
Contexts, auxdata, destructor calls, recursion checks and finalization remain.
C4 borrows contiguous input argument registers only for synchronous steps;
DISTINCT and ordered aggregates retain independent arguments.

C2 improved aggregate callbacks **2.472 / 2.526 → 2.192 / 2.159×**,
custom-collation sort **2.368 / 2.391 → 1.867 / 1.909×**, and DISTINCT
**2.932 / 3.046 → 1.762 / 1.762×**. Sort allocation fell
**188,814 → 39,246 B/op**. All 14 API and all 38 query controls are included.
The C2 client-data ratio flag is retained; C3 did not reproduce a paired >10%
flag. It is not hidden by selecting only successful API cases.

The native callback audit also exposed an existing ROWS-frame ordering
difference. For a non-following start, inverse callbacks must run before the
next row's step, after the previous result. C3 corrects that ordering. Other
frame paths and built-in numeric accumulation are unchanged.

C7 measures all three assigned API targets below 2×: aggregate callback
**1.915 / 1.978×**, custom sort **1.970 / 1.902×**, custom DISTINCT
**1.775 / 1.782×**. Its full 103-case checkpoint has no repeated >10%
managed-time or ratio flag. This does not replace final qualification or default
runtime controls. The earlier C6 generated-transfer-no-index flag did not repeat
in C7 managed time (**+0.5 / +2.4%**); its native denominator still varies,
and original observations remain recorded.

C17 replaces two LINQ array-size sums with span accounting, removing **64 B per
input row** while retaining the same resident-byte charges. Its complete
untiered API/query/extension comparison (`docs/performance/performance-m17-late-c17-window-untiered-scenarios.md`)
against late C16 improves single-window time **16.9 / 16.1%** and multiple-window
time **14.1 / 15.4%**, with no repeated >10% flags across 91 cases. Aggregate
time changes **+1.2 / +1.2%**. Default-runtime histories remain sensitive to tier
promotion; their original observations are retained separately.

The additional C18 (`docs/performance/performance-m17-late-c18-api-history2.md`) and
C19 (`docs/performance/performance-m17-late-c19-api-history.md`) histories preserve all 14 API cases,
each with one first-operation observation and a separate 30-batch-warmup history.
They do not replace original warmups or any of the 448 cases, and do not establish
that every method reached a steady JIT tier. Native sub-resolution first operations
have a null ratio and retain their measured time; the first C18 reporting failure
is preserved. Forced optimized first-use compilation adds **9.4 / 9.5 ms** to
the first window operation in C18, without a sustained benefit. Limiting it to
smaller drivers in C19 still adds **1.2 / 1.0 ms**, without consistent improvement.
Both annotations experiments are rejected; production uses normal tiering.

`window.c` compares full frame-offset registers before subtracting FOLLOWING
offsets. Clipping both offsets to `Int32.MaxValue` can turn an always-empty frame
into a stepped one or change inverse ordering. C20 retains 64-bit offsets for
these decisions and clips only cursor positions, avoiding arithmetic overflow.
Three cases at 4–5 billion and `Int64.MaxValue` fail against C17 and pass after
the fix. Zero-step windows receive value calls without finalization, while their
managed state and auxdata are still disposed. Ordinary empty aggregates finalize.

### M17.11 source comparison and safeguards

`backup.c` copies pages, and native backup can adopt the source page size.
PumaDB's cross-size backup retains its destination page size and therefore also
rebuilds logical trees. Those original timings remain labelled as different
contracts. Equivalent-endpoint rebuild controls are additional evidence.

`vacuum.c` feeds ordered records into fresh trees. Rowid tables already streamed;
PumaDB still materialized every index and WITHOUT ROWID record before building.
C3 replaces that list with a page-sized destination buffer per level and one
pooled overflow-record scratch buffer. A bounded ancestor traversal reads source
nodes; an ownership set proportional to visited pages preserves duplicate-page
and overflow-cycle detection. This is bounded **payload** retention, not a claim
of constant total memory independent of page count.

An index divider is a real record, not a rowid-table separator. C7 retains one
encoded incoming divider until the following record proves a nonempty right leaf.
Ordinary leaves stay full. If the stream ends with that divider pending, the
builder promotes the old leaf's final key and places the pending record in the
new leaf. Interior levels retain a child before splitting to avoid a one-child
tail. Tiny leaf padding is removed when promoting
the encoded body. Overflow chains move with their key; first-overflow owners
and child pointer maps are updated at publication. Record bytes, collation
order and encoding are preserved without re-evaluating SQL.

C3 original rebuild allocation decreased **10–27%**, but its complete elapsed gains
were not consistent. All original ratios remain in the ledger. The original
same-size backup and seven generated-transfer controls are retained.

C7 I/O attribution explains why lower allocation alone did not close the
maintenance gap. For the matched 4,096→512 rebuild/NORMAL, native makes
**299 reads / 2,305 writes** while PumaDB makes **4,890 / 6,908**.
Managed undo staging, WAL publication and final checkpoint account for the extra
work; native VACUUM writes its output under SQLite's own output journal policy.
Native/managed output sizes are **2,300 / 2,299 pages**, so this gap is not an
inflated managed tree. NORMAL/FULL/fullfsync remain separate.

C9 batches only adjacent selected WAL frames whose page numbers are adjacent.
It retains the latest-image selection, safe read marks, WAL sync, main-file sync,
salt checks and backfill publication from `wal.c`'s checkpoint protocol.
Observer-enabled execution preserves single-page crash boundaries. C10 also
coalesces contiguous private undo slots during migration, preserving holes and
captured versions. Each operation uses at most **64 KiB of temporary workspace**;
resident cache/undo budgets do not increase. These are bounded I/O optimizations,
not a different durability mode. C12 narrows checkpoint batching to fresh
VACUUM outputs following the FTS regression described above; normal explicit,
automatic and close checkpoints retain their original per-page copying.

C9 original cross-size backup improves to **1.695 / 1.828×** and
**1.845 / 1.771×**, retaining its unequal endpoint labels. VACUUM INTO
4,096 is **1.833 / 2.030×** and 1,024 is **2.165 / 2.150×**.
At that checkpoint the latter still needed improvement; a lower backup ratio did not close it.
The 36-case C9 pager/maintenance checkpoint has no repeated >10% flags.

C15's 30 I/O histories (`docs/performance/performance-m17-late-c15-maintenance.md`) have no repeated
>10% regression flags. Plain 4,096→512 rebuild/NORMAL drops managed VFS writes
from **6,908 at C7 to 2,596**, with **2,610 reads**; native uses **2,305 writes /
299 reads**. Output remains **2,299 managed / 2,300 native pages**.
Two small FULL-mode instrumented cases cross 2× in one pair. These observations
remain recorded, including sample dispersion.

The additional 30 clean maintenance histories (`docs/performance/performance-m17-late-c15-maintenance-clean.md`)
disable both counting VFS wrappers, using SQLite's default VFS and the ordinary
managed MacOsVfs. Fixtures, page sizes, Steps, durability, warmups and repetitions
stay the same. All **24 matched endpoints pass <2× in both C15 pairs**, with no
repeated >10% flags across the complete 30 cases. The six rich cross-page
backups retain different-contract labels. This clean population is separate
from I/O attribution and does not replace the original 448 or erase its flags.

## Correctness receipts

- C1 RTREE/virtual cursor tests: **25 passed**.
- C2 callback/sort focus: **82 passed, 1 failed**; the new native callback audit
  found the ROWS ordering issue described above.
- C3 RTREE/API/streamed-maintenance focus: **100 passed**.
- C4 callback/RTREE/scope focus: **111 passed**.
- C5 RTREE focus: **26 passed**.
- C6 complete suites: **3,949 engine / 13,611 parity passed**.
- C7 virtual/FTS/RTREE/index-transfer focus: **278 passed**.
- C9 storage/maintenance/native-exchange focus: **365 passed**.
- C10 complete suites: **3,963 engine / 13,611 parity passed**; the three
  explicit engine experiments and 188 parity exclusions remain unchanged.
- C12 RTREE/checkpoint/fault/index-transfer focus: **94 passed**, including
  ordinary and batched checkpoint paths both with and without observers.
- C13 full engine suite: **3,967 passed**; three explicit experiments unchanged.
- C14 RTREE focus: **25 passed**.
- C15 complete suites: **3,971 engine / 13,611 parity passed**, with the same
  three explicit experiments and 188 parity exclusions. Four new 2D–5D
  equal-rectangle split/regrowth cases protect full-bound ties.
- C16 complete suites: **3,972 engine / 13,611 parity passed**, with the same
  exclusions. The cache accounting test demonstrably fails before the fix.
- C17 complete suites: **3,982 engine / 13,611 parity passed**, with the same
  exclusions. Its 237-case window/callback/spill focus passes after correcting
  two FOLLOWING-order and two empty-frame-finalization failures. Failed receipts
  are retained.
- C20 complete suites: **3,985 engine / 13,611 parity passed**, with the same
  three explicit engine experiments and 188 parity exclusions. All three new
  64-bit ROWS-offset cases fail before the fix; the 31-case callback focus passes
  after it. The final TRX stamp is `m17-late-c20-final`.
- C22 complete suites: **3,995 engine / 13,611 parity passed**, with the same
  three explicit experiments and 188 parity exclusions. This includes the repeated-move owner tests, node-allocation
  name overrides, retained BLOB copies, direct and handled indirect recursion,
  and prepare-policy cache switching. The final TRX stamp is `m17-late-c22-final`.
- C23 complete suites: **3,997 engine / 13,611 parity passed**, with the same
  exclusions. Both new direct-node-edit and publication-prefix/tail histories
  pass against native SQLite. The final TRX stamp is `m17-late-c23-final`.
- New tests cover 2D–5D mutation/underflow/regrowth, auxiliary columns, signed
  rowids, zero/tiny pager caches, rename/savepoint rollback, NORMAL/FULL injected
  failures, multiple active spatial cursors, native callback order/reset,
  UTF-8/UTF-16, custom collation ties/spills/groups/windows, nested callback writes,
  every supported destination page size, pointer maps, promoted overflow keys,
  small last-page boundaries, native writes after exchange, cancellation and
  repeated-child corruption.

Two test-fixture mistakes were corrected with their failed receipts retained:
initial cache-zero cases used the constructor's prohibited `CachePages=0`
instead of `PRAGMA cache_size=0`; an active-reader case expected continuation
after a failed RTREE write rolled back its virtual-table savepoint, whereas the
existing rollback epoch correctly aborts that reader. The corrected test checks
normal interleaved readers separately from rollback abort.

C9's first fault run also exposed two test assumptions: sync operations have
zero byte length, and the old matrix required exactly one write call per page.
The corrected matrix checks that each page is copied exactly once, runs both
batched and observer-preserved paths, and injects every observed mutation.
New short-read, torn multi-page write and failed undo-migration tests check
recovery and saved versions. The failed receipts remain available.

The final clean C23 source passes both complete suites with zero build warnings
or errors. Instrumented builds use isolated output directories and do not replace
the clean acceptance binaries. Their 28 work profiles and eight exclusive final
conversion phases retain separate hashes and timing labels.

## Regression investigation and retained histories

C16's separate 91-case default-runtime history (`docs/performance/performance-m17-late-c16-default-families-scenarios.md`)
finds a repeated `window_callback` regression: managed batch time increases
**250.7 / 32.6%**, with ratios **5.726 / 2.295×**. Pair 1 remains at
22.45–24.81 ms across its seven current samples, while the anchor falls from
27.68 ms to 5.36 ms. Current pair 2 falls from 25.71 ms to 5.98 ms.
Allocation falls from roughly **914,606 to 850,606 B/query** during promotion
in the histories that do optimize, a 64 B/input-row difference. This indicates
runtime-history sensitivity, but does not yet establish which compiled method
accounts for the extra work. Untiered success does not waive it; generated code,
sampled allocation stacks and complete-family follow-ups are retained below.

C16's complete 14-case EventPipe profiles identify
`Enumerable.Sum` → `SZArrayHelper.GetEnumerator` in the window input-size
callback. The ordered-partition size callback uses the same allocating pattern.
Untiered allocation is roughly 914,812 B/query; promoted default executions
can remove 64 B/input-row of enumerators. Sampled byte weights are allocation
quanta, not exact object sizes. The `ComputeWindows` stack filter captures no
samples because custom windows use `ComputeSpilledWindows`; that zero is not
evidence of zero window work. Disassembly validates C16's
`EvaluateWindowPartition` at **21,548 B in instrumented Tier0**, versus
**21,004 B** in the anchor, with multiple later OSR bodies. Code size alone
does not explain the entire timing difference.

C17 replaces both size callbacks with span-based `QueryMemory.ValueBytes`,
retaining the same resident charges, and extracts a small ROWS execution loop.
Offsets are computed once per partition, as `window.c` keeps them in registers.
No runtime, warmup, collection or benchmark setting changes. Native event-order
tests show that FOLLOWING/FOLLOWING initial fills must interleave inverse calls,
and always-empty frames issue values without steps or a final callback.
Zero-step windows still dispose managed state and auxdata. Nonwindow empty
aggregates retain their final callback. The new tests cover following,
unbounded, zero-offset, always-empty, FILTER-false and limited descending cases.
The C23 default-family history improves single-window time **37.0 / 56.8%** and
multiple-window time **5.6 / 59.3%** against the immediate FTS C16 anchor.
The original untiered API population has no repeated >10% managed-time or ratio
flag. Binding/column access remains **0.905 / 0.976×** and column metadata
**0.293 / 0.294×**. Default binding time changes **+81.8 / −30.1%**, so the
untiered result does not imply uniform default-runtime latency.

C23's immediate-anchor original matrix passes all twelve assigned matching
endpoints in both pairs; the two different-page backup contracts remain separate.
The cumulative counts are **79 / 179 / 255 / 344 / 440**, against a fresh
immediate anchor's **78 / 178 / 251 / 331 / 439**. The independent fixed-anchor
and all supplemental histories are also complete and retained above.

That matrix retains a **detail-none / memory** FTS batch regression of
**+37.7 / +37.2%**. The 96-operation batch medians rise from
**2.4142 / 2.4287 ms** to **3.3252 / 3.3330 ms**. Candidate median Gen0 pauses
are **0.925 / 0.909 ms**; the anchor has no timed collection. Non-GC candidate
samples remain around 2.4 ms, and per-operation p50/p95, allocation, index bytes,
segment count and tombstone bytes are comparable. The extra timed collection
accounts for the observed batch gap, but the reason for its different placement
within the complete history is not yet attributed. It is retained as a real
history regression, not removed by subtracting GC time or changing warmups.
Complete-family follow-ups are additional evidence and cannot erase this receipt.

The 142-case complete-family follow-up (`docs/performance/performance-m17-late-c23-regression-followup-scenarios.md`)
retains all primitive, FTS mutation/lookup and parity-maintenance cases from
those families. Detail-none memory time changes **+39.4 / +5.4%**, at
**3.050 / 2.349×**. Pair 1 again has a **0.922 ms** median timed Gen0 pause;
pair 2 has collections in three of seven samples and a zero median pause.
The original two-pair flag remains open. Generated nonempty transfer changes
**−17.1 / −8.9%** in this follow-up, after the C23/C22 ablation's **+17.3 / +20.2%**
observation. It still allocates **5,000,952 B** versus the immediate anchor's
**4,935,392 B**; elapsed improvement does not erase that allocation cost.

The fixed history's decimal exponent conversion flag is **+10.4 / +10.2%**
managed time. The immediate-anchor repeat changes **0.0 / −2.8%**; these are
different comparisons and neither replaces the other. The repeat additionally
flags owned wide numeric encoding at **+16.7 / +16.0%**, with **456 B/op** on
both managed versions, and prefix-cold lookup in ratio only
(managed **+26.3 / +5.3%**, ratio **+16.5 / +10.1%**). No exclusive CPU cause
has been established for these observations. Both formerly passing FTS controls
return below 2× in this repeat, but their original fixed-history crossings
remain in the 448 ledger.

The separate 53-case default-family follow-up (`docs/performance/performance-m17-late-c23-default-followup-scenarios.md`)
has no repeated >10% managed-time flag. Its binding/column case has a ratio-only
flag: **+18.1 / +19.4%**, with managed time **+18.3 / +7.3%** and current
ratios **3.090 / 3.344×**. This does not establish stable default-runtime
performance. The first default 91-case history's FTS4 phrase flag is
**+60.2 / +12.9%** managed time, at **5.334 / 3.876×**. The follow-up changes
**+0.1 / +20.0%**, at **5.069 / 4.929×**. Original sample sequences change
substantially during execution, including a 64 B/op allocation difference in
one process, but the responsible compilation transitions have not been isolated.
These are retained runtime-history risks, not accepted waivers.

The original 68-case default retained history flags warm OR reads
(**+29.3 / +12.5%**), native-written reverse (**+15.0 / +36.8%**) and
managed-written unindexed reverse (**+72.9 / +11.9%**) in absolute managed time.
Their complete 68-case follow-up (`docs/performance/performance-m17-late-c23-default-retained-followup.md`)
does not repeat those paired flags, but adds a large-sort flag:
**+10.7 / +48.4%**, at **0.958 / 1.016×**. Allocation stays **11,116,752 B**;
pair 2 also increases native time from **18.081 to 24.369 ms**. The earlier
default retained sort changes **+1.4 / −1.7%**. These histories do not isolate a
managed CPU cause and none is selected to replace the others.

The four-case FTS4 completion history flags request1 at **+172.4 / +24.9%**
managed time, while native time also rises substantially and the ratios improve
to **1.029 / 1.126×**. Pair 1 native/managed medians move from
**0.839 / 0.879 ms** to **2.328 / 2.395 ms**, with managed allocation falling
by 336 B. The complete four-case follow-up (`docs/performance/performance-m17-late-c23-fts4-followup.md`)
has no repeated flag; request1 changes **+6.3 / −5.8%**, at
**1.022 / 1.057×**. The shared elapsed movement is evidence against attributing
the entire original increase to PumaDB alone, but does not identify its cause.

The 120-case retained population has one ratio-only flag for eight readers and
one NORMAL writer: **+47.8 / +58.2%**, while managed time changes **+10.5 / +2.6%**.
The exact eight-case startup population has no repeated median flag; it still
retains the one-sided **+31.9 / +0.5%** writer increase. All 12 WAL and 44
additional write controls pass <2× without repeated flags. The eight pager
attribution cases preserve all foreground/checkpoint VFS counts, requested
bytes, WAL lengths, lock/identity calls and sync policy. Instrumented phase
clocks remain diagnostics rather than clean timing acceptance.

There are ten repeated >10% first-execution observations across the supplemental
histories. For example, untiered `sort-hidden` rises from **0.335 / 0.293 ms**
to **0.696 / 0.692 ms**, and 10k-row mixed grouping rises from
**6.082 / 6.090 ms** to **7.189 / 7.159 ms**. These are one observation per
process, not steady-state confidence intervals. Their absence from median
regression flags does not remove their startup cost. The
[regression inventory](performance-m17-late-c23-regressions.md) retains every
flag and cold observation; unresolved attribution belongs to M17.1.

## Remaining optimization candidates

- **Runtime and GC history.** Attribute the extra FTS detail-none collection,
  default FTS4 phrase/binding variation, cold sorting/grouping and the owned
  wide-numeric and large-sort follow-up flags before claiming a universal
  no-regression result.
  Preserve complete histories, first use and both engine orders. The rejected
  C18/C19 first-use JIT annotations are evidence against forcing early compilation
  without measuring its startup cost.
- **RTREE auxiliary reads with almost no pager cache.** The unchanged zero/one-page
  controls still cost **9.086 / 8.789×** and **9.332 / 9.098×** in C23. Each
  auxiliary lookup still pays SQL shadow-table
  execution and page ownership costs. A future direct covering lookup needs the
  same authorization, schema refresh, callback and owned-value behavior; raising
  the cache allowance would not address this case.
- **Broad RTREE traversal.** At 100,000 rows, the broad scan is
  **1.808 / 1.789×**, coordinate projection **1.073 / 1.082×** and selective
  lookup **1.504 / 1.452×**. Packed coordinate loads and generic virtual cursor/
  aggregate dispatch remain candidates. All six scale controls pass <2× in both
  C23 pairs; empty queries retain their absolute microsecond-scale timings.
- **Callback dispatch and collation encoding.** The original three misses now
  approach 1.7–1.9× in the immediate history. Remaining connection guards,
  exception boundaries and UTF-16 conversion protect observable contracts.
  Further frame reuse must remain private to an execution, including reentrant
  callbacks, and keep the already-fast binding/column controls.
- **Maintenance staging.** Fresh index records no longer accumulate in a
  whole-tree list. In-place VACUUM still materializes source records; this work
  streams fresh destinations. The visited-page ownership set still grows with source
  pages; it detects duplicate pages and cycles. Source ancestors, one overflow
  record and destination pages per level remain live during transfer.
  Cross-page backup additionally stages a page image before logical conversion;
  native backup does not perform that equivalent conversion. Eliminating this
  staging requires a separate lifetime, restart and publication design.
- **Undo and checkpoint I/O.** Fresh output batching reduces write calls, but
  private undo reads/writes remain above SQLite's. Post-migration batching and
  reuse can be investigated under the existing resident budget, saved-version
  rules and fault tests. General checkpoint batching was rejected after the
  observed FTS GC regression; it is not an accepted next optimization merely
  because the fresh-output version is faster.

The supplemental 2D/5D underflow shapes remain identical to the immediate
managed anchor: **98 / 199 nodes**, versus SQLite's **108 / 209**. All four
trees pass integrity checks; the pre-existing geometry difference is retained,
not presented as a new spatial algorithm change. Clustered 3D and skewed 5D
read/changing fixtures retain the same native/managed node counts.

The verified evidence inventory (`benchmarks/results/m17-late-c23-evidence.json`)
ties the clean source, native libraries, six frozen harnesses, test assemblies,
unchanged exclusions, paired raw reports and instrumented source to C23.
It retains rejected candidates, failed tests and the aborted native experiment
without treating those receipts as acceptance evidence. The
validated generated-code report (`docs/performance/performance-m17-late-c23-codegen-validation.md`)
keeps incomplete/interleaved listings inconclusive rather than assigning them
another method's byte size.
