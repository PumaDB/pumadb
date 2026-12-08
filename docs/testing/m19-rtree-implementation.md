# M19.9 RTREE coverage and corrections

This work owns all 27 original scripts in the pinned SQLite `ext/rtree` tree,
plus review of the suite driver and its helpers. Execution and timing are on
macOS arm64. M19.14 retains the final cross-platform confirmation.
Paired timings and remaining costs are recorded in the
[M19.9 performance report](../performance/performance-m19-rtree.md).

## Coverage model

The 26 ordinary sources contain **117,833 named assertion occurrences** per
run. Each executes independently against the original native fixture, then
against native SQLite and PumaDB under WAL/NORMAL and WAL/FULL. This includes
the complete 4,050-case `rtree2` and 112,470-case `rtree4` generators. No quick
generator or passing prefix receives completion credit.

`M19RtreeScheduleTests` has one NUnit owner per complete source, plus one fault
owner. These 27 NUnit cases are not counted as 117,833 independent NUnit tests.
The compressed population files retain every original name, occurrence number,
command hash and golden. Duplicate upstream names remain distinct. Full SQL
inputs, typed rows, errors, callbacks and physical counters have independently
qualified backend traces. SHA-256 receipts retain the raw events and binaries.

The current `rtreedoc.test` supplies all **284** assertions and replaces the
stale partial import's 47-case/source-span claim. Its 896-row population,
column limits, float/i32 bounds, application predicates and raw shadow-table
checks remain intact. The old small C# ports remain useful fast regressions;
they do not substitute for, or add to, this original-source population.

| Source group | Coverage |
| --- | --- |
| `rtree1`, `2`, `4`, `5`, `B`, `tkt3363` | Declarations, all 1–5 dimensions, both modules, randomized mutations, conflicts/replacement, rowid extremes, rounding and coercion |
| `rtree6`, `C` | Actual constraint strategies, large redundant predicates, joins, BETWEEN, ANALYZE, LEFT/CROSS boundaries |
| `rtree7`, `8`, `D`, `J`, `connect` | Real files, VACUUM/page sizes, nested readers, two-process concurrency, savepoints, rollback and schema reconnect |
| `rtree9`, `E`, `doc2`, `doc3` | Geometry/scored callbacks, context/destructor lifetime, levels, scores, queue counts and complete Tcl priority-queue model |
| `rtreeA`, `check`, `circ`, `F`, `G`, `H`, `I`, `fuzz001` | Corrupt images/mappings, exact integrity diagnostics, recursive triggers, auxiliary columns, ignored publication and row-value constraints |
| `rtree3` | All original fault blocks plus a working auxiliary-column supplement |

The native allocator reference runs unobserved. The current
corrected fault qualification (`artifacts/m19-corrections/rtree-faults-015/qualification.json`)
retains **24,287** original native tests and independently executes the auxiliary
supplement in WAL/NORMAL (**13,337 tests**) and WAL/FULL (**13,341 tests**).
Managed fault execution has **565/632** original assertions and **126/134**
supplementary assertions: **1,457 total**. There are 27 actual original fault
blocks and six supplementary blocks per durability; every reached failure
position through the terminal no-fault iteration is required.

Two upstream `rtree3-3.prep` legacy blocks are inert: SQL was supplied as an
option to `do_malloc_test`, so the intended auxiliary table never exists.
Fixing that invocation alone would expose five-value inserts into a seven-column
table. Its subsequent `x1 < f*10.0 AND x1 > f*10.5` predicate also cannot delete
rows for nonnegative `f`. Original files remain unchanged and those paths receive
no auxiliary-deletion coverage credit.

The [corrected supplement](m19-feature-corrections.md) creates the actual
seven-column table, inserts and updates owned values, and deletes exactly
60 of 101 rows. It checks both rollback and committed deletion under faults,
exact surviving values, reopen, RTREE integrity and database integrity. Every
reopened connection asserts the requested WAL policy. Native allocation and
managed resource counts remain separate models. The prior 1,283-assertion
insert/update checkpoint remains historical evidence; the correction adds
174 managed fault assertions and freshly requalifies all 26 ordinary sources.

## Engine corrections

- Query callbacks now follow SQLite's lazy search-point continuation: one
  accepted child at a time, with matching score/level ordering, queue counts,
  parent state and leaf rowid lifetime. Broad `LIMIT 1` no longer queues all
  siblings before returning its first result. Callback state is released on
  completion, reset and early disposal.
- Live cursor column/rowid access refreshes a changed node image and returns
  ABORT when a restored image no longer contains that cell. Constant-only
  projections preserve the native continuation behavior.
- `rtreecheck()` reads raw shadow bytes to report coordinate, parent, mapping
  and count damage instead of stopping at the ordinary reader's eager check.
  Cycle/depth guards bound damaged traversal. Missing shadow SQL propagates a
  SQL error, including failed `CREATE TABLE AS SELECT` without leftover DDL.
- Shadow tables use native creation order. Shadow write triggers are bound
  when connecting or changing schema, including programs not yet used by a
  small tree. Catalog identity caches the ordinary validation path.
- A suppressed node publication (`RAISE(IGNORE)`) fails with CORRUPT_VTAB and
  rolls back the split instead of publishing inconsistent mappings.
- BETWEEN supplies commuted bound constraints to the virtual planner while
  preserving the complete residual predicate when only one bound is usable.
  RTREE estimates use native default/minimum row counts and `sqlite_stat1`.
  Canonical statistics records use the core B-tree reader; authorization,
  tracing, progress callbacks, application collations and customized statistics
  schemas retain the SQL path. The cost calculation uses floating-point
  multiplication, including an INT64_MAX statistic without overflow.
- Geometry `within` state, declaration/rename/corruption diagnostics,
  function-list casing and prohibited recursive virtual-table diagnostics
  follow the original implementation. Function names fold ASCII only;
  non-ASCII spelling remains intact, as in SQLite's `callback.c`.

The comparisons use `rtreeStepToLeaf`, search-point heap operations,
`rtreeColumn`/`rtreeRowid`, `rtreeCheckTable`/`rtreeCheckNode`, `nodeWrite`,
`rtreeSqlInit`, `rtreeBestIndex` and `rtreeQueryStat1` in the pinned `rtree.c`.
The callback fixtures port `src/test_rtree.c` and `test_rtreedoc.c` through
PumaDB's public registration API; managed SQL never borrows native answers.

## Explicit contracts and exclusions

- Only `rtreefuzz001-601` and `-602` require optional ENABLE_GEOPOLY. They are
  excluded; their containing native image setup remains. Geopoly visual/SVG
  generators have no retained RTREE assertion population.
- SQLITE_RTREE_INT_ONLY alternative-build branches are outside the selected
  default profile. Both ordinary `rtree` and `rtree_i32` remain fully active.
  The Linux i686 floating-point guard is evaluated honestly, not simulated.
- Native statement-journal flags keep an independent original execution;
  modern conflict cases verify actual transaction state, errors and complete
  post-conflict rows. `rtreeD` retains its native rollback BUSY reference while
  both modern process permutations require WAL committed-reader visibility.
- Private index strings are translated to real column/operator constraints.
  Six reviewed join-cost alternatives preserve original native plans and
  populated SQL results. Eight documentation VM-count names use real bounded
  VM work or the original complete population/application-call count.
- `rtreeA-8.2` retains every packed byte but permits PumaDB's stronger invalid
  full-node rejection. Four fuzz outcomes permit strictly specified earlier
  CORRUPT errors. Successful controls and every original SQL input remain.
- Three `rtreeJ` queries abort earlier in PumaDB after rollback. Their first
  row, terminal ABORT and all restored rows match; backend-specific partial
  buffers are pinned independently. Other cursor results remain exact.
- Overflow-generated rowids in `rtreedoc-1-5.3` are inherently random. Only
  three LastInsertRowId observations use a constrained contract: positive,
  unused, below INT64_MAX and unchanged across the following two reads. The
  original four-row membership assertion and raw observed values remain.

The native WAL setup selects the originals' requested 512/4096-byte page
geometry before WAL creates page one. Original source bodies and node-count
goldens are unchanged. The native default-journal reference also preserves
that profile in its independently launched client process.

## Reproduction and evidence

```sh
python3 tools/m19/run_rtree_schedules.py --output artifacts/m19-rtree/new-run --verify
python3 tools/m19/run_rtree_faults.py --output artifacts/m19-rtree/new-faults
PYTHONPATH=tools/m19 python3 -m unittest tools/m19/test_rtree.py -v
python3 tools/m19/audit_rtree.py --output artifacts/m19-rtree/new-audit.json
dotnet test tests/PumaDB.SqliteParityTests -c Release --filter TestCategory=M19Rtree
```

NUnit can share a complete live capture through `PUMADB_RTREE_RECEIPT` and
`PUMADB_RTREE_FAULT_RECEIPT`. It first requires the receipt's frozen engine
hash to equal the loaded production assembly, then revalidates source,
population and execution contracts. Missing source/guard reviews, modified
goldens, missing SQL, changed counters, incomplete fault positions and
missing completion fail validation. Failed discovery receipts remain intact.

The original C201 completion source run is `artifacts/m19-rtree/schedules-063/report.json`;
qualification 066 and audit 068 pass every source and retained occurrence.
Fault receipt 064 uses the same final production assembly
`ba1464ae6b3ca6db21e0093ff1d21f19be9373846cf9e7947fc237c5abec83ce`.
The final qualification preserves all previously approved original execution
contracts and populations exactly; comparison receipt 067 records that check.

Unit receipt 065 passes **4,778 tests**, including all **19** focused M19.9
regressions. Its 12 platform-specific skips comprise nine Windows and three
Linux cases. Three explicit performance experiments are not selected; the raw
TRX therefore records 15 NotExecuted entries. All **27 RTREE NUnit owners**
pass in receipt 073, revalidating the full sources and fault positions against
the exact loaded engine. The complete fast-parity run 069 passes **14,097**,
with 21 existing skips. Receipt 074 reconciles **14,124 unique parity NUnit
passes**, zero failures and those same 21 skips. These NUnit totals are
separate from the **235,666 managed source assertions** and **1,283 managed
fault assertions** from that checkpoint. The later
[correction validation](m19-feature-corrections.md) reexecutes the original
populations against C202 and expands the auxiliary fault coverage to 1,457.

The earlier fast run exposed 17 obsolete RTREE diagnostic exceptions, now
removed and archived in receipt 051. The original “too few”/“too many” column
errors now match directly; no native golden was changed. All **146** Python
harness controls pass in receipt 047, including six RTREE negative controls.
The native function-name control in receipt 062 additionally confirms ASCII
folding with preserved non-ASCII characters. Failed discovery receipts and
the superseded, interrupted C200 source capture 061 remain preserved and
receive no completion credit.
