# M19 original-source exclusions

These exclusions are separate from the 188 inherited cases documented in
[`../SkippedTests.md`](../SkippedTests.md). They are not passing coverage.
The source-hashed reviews are in [`exclusions.json`](exclusions.json).

M19.9 RTREE branch exclusions are recorded separately in
[`rtree-reviews.json`](rtree-reviews.json): `rtreefuzz001-601` and `-602`
require optional ENABLE_GEOPOLY; SQLITE_RTREE_INT_ONLY alternative-build
branches are outside the default profile. Both float RTREE and `rtree_i32`
generators remain active. The quick generators are not selected because the
complete originals execute. Native rollback-only observations have explicit
WAL equivalents; these are not additional passing or skipped NUnit cases.
See the [RTREE contract review](../../../docs/testing/m19-rtree-implementation.md)
for precise source-level adaptations and the two inert upstream fault blocks.

Final M19.0–M19.4 run 1879 reports **1,043 skips**: 835 direct-source exclusions,
188 inherited exclusions, 18 private rename-helper cases and two M19.6 backup
geometry cases. The execution audit (`artifacts/m19-implementation/execution-audit1887.json`)
contains every skipped test name and its actual reason. No skipped result is
counted as a pass, and retained SQL/work equivalents have separate named owners.

The separate [mixed-source review](mixed-source-reviews.json) records CLI/JNI,
legacy ALTER, optional multiplex/quota VFS and removed-generator boundaries.
Its 478 retained identities have named SQL/API equivalents; 201 identities are
routed to later M19 tasks and 723 are scope-exclusion records. These are branch
review counts, **not additional NUnit skips or passing assertions**. The retained
dump/diff/schema SQL, modern ALTER, FK and ordinary multi-connection schedules
remain tested under both WAL policies. Two `temptable2` backup page-geometry
assertions remain explicit M19.6 work; fault permutations remain M19.10 work.

| Source | Original assertion | Reason |
|---|---|---|
| `test/cost.test` | `cost-3.2`, `cost-6.2`, `cost-7.2` | Exact native OR-plan graphs use noncovering index labels. Six named WAL owners retain the native goldens and original SQL while checking PumaDB's real branch-specific covering reads, required noncovering residual, NULL/range/affinity and duplicate results, bounded work, 4,096-row growth, reset and rollback. Complete source qualified in receipt 1867. |
| `test/where.test` | 86 private search-counter assertions plus `where-1.1.5` | Named WAL owners retain complete 100-row fixtures, native goldens, actual bounded seek/full-scan work, reset, 4,096-row growth, rollback and counters. Native 99 advances versus managed 100 visits are explicit. The complete source is admitted in qualification1720. |
| `test/where.test` | `where-30.1` | Native top-level CTE SCAN representation. Original native golden and exact SQL remain; named WAL owners verify empty and 36/128/1,024-row results, indexed/materialized work, bounded growth, spill budget, reset and rollback. |
| `test/whereD.test` | 24 private search-counter assertions | Original native goldens and all SQL retained; 48 WAL owners assert actual covering/table/rowid branches, bounded work and growth, typed rows, reset and rollback. Complete source admitted in qualification1717. |
| `test/where8.test` | 13 private-search-counter and 14 scan-unit/undefined-tie assertions | All original goldens and SQL retained; 54 WAL owners check typed rows, required ORDER BY keys, real visits/sorts, bounded indexed work, 4,096-row growth, reset and rollback. Full 2,051-assertion source, including 1,005 SELECTs across five index configurations and their 1,005 comparisons, admitted in qualification1736. |
| `test/misc8.test` | `misc8-1.8` | Deprecated empty_result_callbacks pragma. Named NORMAL/FULL owners replay the complete prior rollback/mutation schedule, preserve the original native golden, and remove only the pragma for modern native/managed typed comparisons. SQL NULL remains the result. |
| `test/where2.test` | `where2-2.5`, `2.5b`, `2.6`, `2.6b`, `6.1.1`, `6.1.2`, `6.2`, second `6.5`, `6.6`, `6.12`, `6.12.2`, `6.12.3`, `6.21`, `6.22`, `6.23`, `9.2` | Native program/access representation. Sixteen originals have 32 named WAL owners in `M19WhereWorkTests`: complete preceding SQL and bindings, native goldens, typed rows, actual indexes/sorts, bounded progress, mutation/rollback and final counters. The 1,000-row prefix defect in `9.2` is fixed with guarded OR-to-IN seeks. |
| `test/where7.test` | `where7-1.1.1`, `1.3`, `1.4`, `1.14`, `1.15` | Legacy count_changes return rows and native scan advances versus managed row visits. Ten named WAL owners retain all original SQL, both golden contracts, exact actual scan counts, sorts, bounded work, rollback and counters. The legacy mutation body still executes for following assertions. |
| `test/where9.test` | `where9-1.2.2`–`1.2.5`, `1.3.2`–`1.3.4`, `2.7`, `2.8`, `3.1`, `3.2`, `4.6`, `6.2.4`, `6.3.5`, `6.3.7`, `6.6.1`, `6.6.3`, `6.7.1`, `6.7.3` | Nineteen native OR graphs/scan-counter contracts have 38 named WAL owners with complete preceding SQL/bindings, native goldens, typed rows, actual bounded OR indexes or exact scan visits, sorts, mutation rollback and final state. Mutation bodies remain in the original schedule. Seven forced-index failures were fixed and are not excluded. |
| `test/fkey2.test`, `test/without_rowid3.test` | In each file: `14.2.1.1`–`14.2.1.3`, `14.2tmp.1.1`–`14.2tmp.1.3`, `14.2aux.1.1`–`14.2aux.1.3` | Eighteen calls to the private `sqlite_rename_table` function enabled by native test control. All original native goldens pass; `M19ForeignKeyOriginalTests` retains every public ALTER, FK, mutation, BLOB and transaction schedule (2,395 originals / 4,790 WAL executions). Legacy count_changes result rows use documented modern equivalents; private seek counters have actual-work companions; cascade authorization compares all distinct actual requests. These adaptations do not omit retained SQL. |
| `test/distinctagg.test` | `distinctagg-3.1.1`–`3.10.1`, `4.1.1`–`4.8.1`, `5.1.1`–`5.10.1` including both `5.2.1` occurrences | Native `OpenEphemeral` and `OpenRead` root representation. All 29 positive/negative native goldens and complete original SQL fixtures have 58 WAL owners in `M19DistinctAggregatePlanTests`; managed plans, rows, mutation/rollback, actual temporary spills, NULL/custom-aggregate, collation, encoding and index-invalidation behavior remain checked. Original EXPLAIN bodies still execute. |
| `test/fkey8.test` | `fkey8-1.1`, `1.2.1`–`1.2.3`, `1.3`, `1.4`, `1.5.1`–`1.5.3`, `1.6.1`–`1.6.4` | Private VDBE `usesStmtJournal` flag. Original schema and prepare/finalize SQL still execute; 26 WAL owners in `M19ForeignKeyStatementTests` preserve every native flag golden and compare populated parent/child/grandchild actions, trigger effects, error codes, changes counters, statement rollback and enclosing savepoint rollback. No managed flag is fabricated. |
| `test/orderbyB.test` | `orderbyb-1.1a`, `1.2a` | Native coroutine/materialization graph topology. Four named `M19DerivedOrderTests` owners preserve original graph goldens and all original SQL, with actual bounded prefix sorts or no outer sort, NULL/collation boundaries, mutation/rollback, LIMIT/spill, reset and disabled-optimization controls. The three original data assertions remain directly admitted. |
| `test/bloom1.test` | `bloom1-2.1`, `3.2`, `3.4`, `7.3` | Native Bloom/coroutine graph strategies. Eight `M19BloomPlanTests` owners preserve exact native graphs, recursive index work, RTRIM/BINARY DISTINCT and filtering, all 10,000 big/100 small rows, bounds, reset and WAL rollback. Original EXPLAIN SQL remains executed in the source bridge. |
| `test/minmax2.test` | `minmax2-1.2`, `1.4`, `1.6`, `1.8`, `1.10`, `2.1`, `2.3`, `3.1`, `3.3`, `11.111`, `11.112`, `11.121`, `11.122` | Native seek/advance counter units differ from managed row visits. `M19MinMaxWorkTests` preserves all native goldens and the complete preceding SQL timeline, requires actual endpoint work or full scans, and checks index removal, reset and WAL rollback in both policies. The four statement-status bodies still execute their SQL. |
| `test/indexA.test` | `indexA-6.3`, `indexA-6.5` | Native Bloom-filter plan text; four WAL owners in `M19PartialIndexConstantTests` preserve the original native goldens, full schema/STAT1, typed results, covering index access, partial-index membership work, reset and rollback. The LEFT query retains its nullable WHERE/ON distinction. |
| `test/seekscan1.test` | `seekscan1-3.1.2`, `seekscan1-3.2.2`, `seekscan1-3.3.2` | Native `SeekScan` instruction representation. `M19SeekScanPlanTests` retains each native opcode/index-use golden, all original tuple SQL and rows, and actual bounded composite seeks, duplicate/NULL inputs, a 4,096-row unrelated tail, rebind and rollback in both WAL modes. |
| `test/skipscan1.test` | `skipscan1-8.1eqp`, second `skipscan1-3.2` | Native ANY(x) OR choice and the extra managed SKIP-SCAN annotation. `M19SkipScanPlanTests` retains the exact original native goldens and complete fixtures, actual bounded OR searches plus a real skip-within-OR companion, nullable-key DISTINCT, all typed rows and NORMAL/FULL rollback controls. |
| `test/join2.test` | `join2-12.2.1` | Native VDBE and managed fused-driver instruction counts use different units. `M19LeftViewFlattenTests` retains SQLite's original ≤2,000 instruction bound and rows, and requires managed physical primary-key probes, zero automatic-index rows and bounded outer scan visits, with reset, metadata, disabled-flattening and WAL rollback controls. |
| `test/unionall.test` | `unionall-2.2.3` | Incidental outer traversal order without an outer `ORDER BY`. `M19UnorderedDerivedJoinTests` retains the exact native golden and every typed managed row with duplicates, plus explicit ordering, NULL/duplicate inputs, counters, reset and rollback. |
| `test/window1.test` | `window1-73.3` | Incidental outer traversal order without an outer `ORDER BY`. Independent owners retain the native golden and all window/join values with duplicate multiplicity; explicit ordering, NULL/duplicate inputs, counters, reset and rollback remain checked. |
| `test/window1.test` | `window1-71.0` | Diagnostic wording after invalid correlated-aggregate/vector compilation. Native's secondary `2 columns assigned 1 values` and managed's `misuse of aggregate: sum()` are both pinned. `M19WindowErrorContractTests` preserves the original wildcard rejection, preparation phase, error code, complete SQL, empty/populated inputs, counters, valid window companions and rollback. |
| `test/insert2.test` | `insert2-1.1.1`, `insert2-1.2.1`, `insert2-1.3.1` | Legacy `count_changes` result rows/settings. `M19LegacyMutationTests` replays all 31 original SQL calls in the expanded prefix against original native, default native and managed WAL; original goldens/typed receipts, every mutation, counters, errors, stored rows, reset and integrity remain checked. |
| `test/update.test` | `update-3.7`, `update-3.9`, `update-3.11`, `update-3.13`, `update-4.6`, `update-4.7`, `update-5.6`, `update-5.6.1` | Legacy `count_changes` result rows/settings. Independent original/default-native and managed WAL owners retain all 65 prefix SQL calls, errors, native typed receipts/goldens, mutations, counters, stored rows, reset and integrity. |
| `test/update.test` | `update-21.12` | Native coroutine/Bloom graph representation. `M19MutationSubqueryPlanTests` preserves the original native graph and UPDATE SQL, requires one actual 2,048-row lookup for 256 targets with fewer than 6,000 scan visits, and checks empty/populated rows, counters, reset and WAL rollback. |
| `test/pushdown.test` | `pushdown-3.6`, `pushdown-3.8`, `pushdown-6.1`, `pushdown-6.2`, `pushdown-6.3` | Native coroutine/consumer, scalar-count and IN-list/Bloom graph vocabulary. `M19UnionPushdownTests` retains every original native graph and typed SQL, checks both complete composite index searches or real B-tree page counting, and adds populated/bound/NULL/duplicate, callback, materialization, reset and rollback controls under NORMAL/FULL. |
| `test/indexexpr2.test` | `indexexpr2-4.200`, `indexexpr2-4.210`, `indexexpr2-4.220` | Native `Open*` opcodes from the optional explain module. `M19IndexOpenWorkTests` preserves each native opened-root golden, all original rows/indexes and actual UPDATE SQL, and independently checks managed WAL page writes, typed rows, counters and rollback under NORMAL/FULL. |
| `test/indexexpr2.test` | `indexexpr2-4.900` | Regression solely in the optional, default-disabled explain virtual table's rowid constraint handling. Native still executes the original assertion. |
| `test/indexexpr1.test` | `indexexpr1-2100`, `indexexpr1-2110`, `indexexpr1-2120`, `indexexpr1-2140` | Six legacy DQS literals. `M19LegacyIndexFixtureTests` retains the original native goldens and complete strict native/PumaDB equivalent, all four indexes, every mutation, counters, rollback and integrity under both WAL policies. |
| `test/indexexpr1.test` | `indexexpr1-2200` | Incidental outer row order without ORDER BY. `M19IndexGroupOrderTests` retains the original native golden, every typed row and duplicate in both engines, plus explicit order, index lifecycle, NULL/populated and rollback controls. |
| `test/e_expr.test` | `e_expr-16.1.2` | Enables excluded legacy `case_sensitive_like`. |
| `test/e_expr.test` | `e_expr-16.1.3` | Requires the enabled legacy case-sensitive LIKE setting. |
| `test/e_expr.test` | `e_expr-16.1.3b` | Requires that setting with ESCAPE. |
| `test/e_expr.test` | `e_expr-16.1.4` | Exercises LIKE inside the same enabled-state block. |
| `test/e_expr.test` | `e_expr-16.1.4b` | Exercises LIKE/ESCAPE inside that enabled-state block. |
| `test/e_expr.test` | `e_expr-16.1.5` | Restores the excluded legacy setting. |
| `test/altertab2.test` | `altertab2-2.2` | Enables `legacy_alter_table=1` and asserts the legacy rename contract. |
| `test/altertab2.test` | `altertab2-2.3` | Continues that legacy block with foreign keys enabled; the next fixture resets the connection and database. |
| `test/altercol.test` | `altercol-14.2` | Calls the private `sqlite_rename_column` implementation hook enabled by native `SQLITE_TESTCTRL_INTERNAL_FUNCTIONS`; public ALTER and default function inaccessibility remain retained. |
| `test/altercol.test` | `altercol-22.0`, occurrence 2 | Explicitly enables legacy double-quoted string fallback. The fixture is isolated by the original connection/database resets. |
| `test/alter4.test` | `alter4-10.1` | Explicitly enables `LEGACY_FILE_FORMAT` before testing DESC-index ALTER compatibility. The next original `reset_db` isolates this legacy-format assertion. |
| `test/in.test` | `in-8.4` | Explicitly enables DQS string fallback for the `"hello"` IN-list value; the single-quoted counterpart and all subsequent strict SQL remain retained. |
| `test/expr.test` | `expr-13.8`, `expr-13.9` | Legacy empty double-quoted string comparisons after enabling DQS; no data or counter side effects. |
| `test/window6.test` | `window6-6.1`, `window6-6.2` | Explicit legacy DQS/empty-alias grammar block; strict LIKE and later reset fixtures remain retained. |
| `test/expr.test` | `expr-16.100`, `expr-16.101`, `expr-16.102` | Private `implies_nonnull_row` expression-proof hook, enabled only through native test control. |
| `test/alter.test` | `alter-9.1`, `alter-9.2.1`, `alter-9.2.2`, `alter-9.2.3` | Direct malformed-input calls to private native rename helpers. Public ALTER and default function inaccessibility remain retained. |
| `test/values.test` | `values-11.0`, `values-11.1` | Isolated FTS3-module fixture, outside the FTS4/FTS5 profile. Native originals still pass; `M19ValuesPlanTests` covers the same VALUES insertion through FTS4. |
| `test/values.test` | `values-15.4`, `values-15.5`, `values-15.7`, `values-16.3`, `values-16.5`, `values-16.7` | Exact native coroutine/EQP graph text. Manual owners execute the same SQL and verify typed results, counters, VALUES group sizes, window count, zero sorts/spills, and WAL rollback. |
| `test/altertab.test` | `altertab-7.2` | Private native `sqlite_rename_table` NULL-argument helper ABI. Public ALTER remains retained. |
| `test/altertab.test` | `altertab-16.0`, `16.10`, `16.20` occurrences 1 and 2, `16.22`, `16.23`, `16.24`, `16.25`, `16.30`, `16.40` | Original FTS3 module fixture. `M19ShadowSchemaTests` executes every original native FTS3 golden and the complete FTS4 equivalent under both WAL modes, including defensive shadow names, VACUUM and rename. |
| `test/count.test` | `count-2.1`, `count-2.5`, `count-7.3` occurrence 2, `count-7.4` | Native Count opcode/EQP representation. The original assertion bodies still execute, retaining schema/data side effects. `M19CountPlanTests` checks native goldens, actual managed B-tree counting, typed results, bounded work, zero scans/sorts and WAL rollback. |
| `test/insert.test` | `insert-5.3` | Native OpenEphemeral representation. Original EXPLAIN still runs; the manual owner verifies self-copy buffering before any write, exact rows/counters and rollback. |
| `test/update2.test` | `update2-5.2` | Native single NotExists opcode. Original EXPLAIN runs; its absent native opcode-array element has an exact reviewed inspection error. The manual owner verifies covering candidate access, zero full scans, one assignment per queued row and rollback. |
| `test/trigger7.test` | `trigger7-2.1` through `trigger7-2.6` | Native trigger-body string markers, including all negative controls. Original bodies run; manual owners verify selective compilation on empty input, rejection of an accidentally compiled nonmatching body and actual trigger side effects. |
| `test/analyze.test` | `analyze-1.5.2` | Enables excluded legacy `empty_result_callbacks`. Adjacent ANALYZE and all later statistics observations remain retained. |
| `test/rowvalue4.test` | `rowvalue4-5.1` | Exact RHS materialization/Bloom graph. `M19TuplePlanTests` retains the original SQL/native golden and bounded managed tuple/scalar membership work under WAL/NORMAL and WAL/FULL. |


| `test/with3.test` | `with3-3.1.2`, `3.1.3`, `3.2.2`, `5.1` | Native coroutine/setup/Bloom/tree representation. Original million-row and singleton queries execute; manual owners check typed results, indexed probes, one bounded spill lookup and shared materialization work. |
| `test/unionall2.test` | `unionall2-3.6` | Flattened native versus derived managed plan shape. Both indexed arm bounds remain required; populated duplicates/NULLs and bounded lookup/full-scan work are checked. |
| `test/widetab1.test` | `widetab1-110` | Derived-query/LEFT-JOIN graph labels. Both covering index choices and bounds, wide columns, aggregate results and bounded visits remain checked. |
| `test/indexedby.test` | `indexedby-4.2` | Exact native join order. The managed owner requires the forced index, one linear scan plus indexed probes and complete typed join results. |
| `test/with1.test` | `with1-19.1b`; `with1-24.1`, occurrence 2 | Exact CTE graph/OpenDup representation. Original SQL still executes; native goldens and manual shared-result, typed-row/counter, rollback and actual-work assertions remain required. |

| `test/with2.test` | `with2-5.2` through `with2-5.8` | Native raw-transfer instrumentation. All original INSERT bodies run; native counter goldens remain required. Manual owners verify raw-copy eligibility natively and typed transfers, mutation counters, reset, rollback and one linear source pass in PumaDB. No managed native-counter value is fabricated. |

| `test/with6.test` | `with6-101`, `111`, `121`, `131`, `141`, `151`, `161`, `171`, `211`, `311`, `321`, `331`, `400`, `410` | Exact native materialization/coroutine/FULL-JOIN/lookup graph representation. Original EXPLAIN bodies and every native golden still execute. Fourteen manual owners in both WAL modes verify original typed rows, single materializations, correlation, bounded indexed/automatic work and populated pipeline results. Reset, spill, shadowing, NULL-extension and active-statement companions remain required. |

| `test/unordered.test` | `unordered-1.ordered.4`, `unordered-1.unordered.4` | Native `SEARCH` wording for `max()`. Original bodies and native goldens execute; manual owners verify one ordered endpoint candidate versus 128 unordered candidates, exact maxima, statistics reload, reset and rollback under both WAL modes. |

All six expression assertions still execute natively and pass their original goldens. The
managed expression block performs no SQL data or counter mutations. Default LIKE assertions
before and after it remain retained, including `16.1.1/1b` and `16.1.6/6b/7/7b`.
The remaining 16,612 original expression assertions pass independently on both
engines. Retained failures elsewhere remain open; they are not additional skips.

The five additional schema exclusions are individually source/body/golden
hashed. Their native originals must pass before source admission. The legacy
ALTER block is discarded by the original `reset_db` before later retained cases;
the internal-function query has no data/counter side effects. Unimplemented
retained helpers and semantics remain open rather than becoming exclusions.

The five additional DQS assertions are read-only and individually hashed. The
two out-of-assertion DQS enable controls are reviewed for these exact sources;
they do not enable a legacy mode in PumaDB. All subsequent ordinary SQL and
connection counters still compare. Seven additional native internal-helper
assertions have no data or counter effects; their shared setup remains executed.
At this earlier admission checkpoint there were **156 new exclusions**, all in
admitted sources; the current totals are recorded at the top of this document.
They remain named skips, with independently passing native originals. The six
VALUES and four count graph exclusions have executing semantic/work owners in
the manual ledger; their native graphs are preserved in the source receipts.
The ten FTS3 shadow-schema assertions have passing retained FTS4 equivalents.
Repeated assertion IDs are occurrence-specific: a neighboring assertion with
the same ID remains retained unless individually reviewed.

### windowB.test — native coroutine plan vocabulary

The exact `windowB-11.5`, `11.6`, `11.8` and `11.11` graph assertions have separate `M19WindowPlanTests` owners for both WAL modes. Native verifies each unchanged graph. Managed executes the exact original SQL and verifies all five typed rows, one full virtual scan, reset/reexecution, and the original zero/one-sort distinction. The original SQL remains executed in the source bridge. Only native coroutine node text is excluded.


### notnull.test / notnull2.test — native instruction units

`notnull-6.1` through `notnull-6.10` assert the presence/absence of native `Next`
opcodes. The original EXPLAIN bodies still execute. `M19NullPlanTests` checks
every native golden and the complete populated unique-index equivalent,
including multiple NULLs, text/integer keys, reset/rebinding, zero table scans,
bounded progress and savepoint rollback in NORMAL and FULL.

The ten generated VM-step assertions `notnull2-1.1.1.1`, `1.1.2.1`, `1.2.1.1`,
`1.2.2.1`, `1.3.1.1`, `1.3.2.1`, `1.4.1.1`, `1.4.2.1`, `1.5.1.1`, and
`1.5.2.1` compare native VDBE instruction counts. Those units differ from
PumaDB's fused driver instructions. The original SQL-result assertions remain
retained. The manual equivalents check the exact native instruction bound and
actual managed row scans/progress on the full original 1,000-row inputs, nullable
companions and rollback. Fourteen genuine managed work failures were fixed before
these reviews were admitted. Both generated counter bodies are separately
hash-pinned; no managed native-counter value is fabricated.

### Stateful legacy fixtures in schema4.test and select7.test

| Original assertion | Excluded contract | Retained owner |
| --- | --- | --- |
| `schema4-1.7` | FTS3 module spelling | `M19ShadowSchemaTests`: original native FTS3, retained native/managed FTS4, same-name trigger/table catalog, counters and reopen under NORMAL/FULL. |
| `schema4-1.8` | Continuation of that FTS3 fixture | The complete original DROP/mutation/log schedule and all three trigger rows remain checked through the FTS4 equivalent. |
| `select7-6.8` | Explicitly enabled legacy DQS empty-string spelling | `M19LegacyFixtureTests`: original native DQS golden and all 16 VALUES rows using standard single quotes on the retained pair, compound limit 10, typed cells, counters and rollback under NORMAL/FULL. |

These bodies cannot be omitted: later retained assertions observe their state.
The bridge executes the reviewed replacement, records the actual SQL, and
requires both exact original/replacement call hashes plus the manual owner.
Following retained traces still compare all rows and counters. The original
`select7-6.6` strict DQS-disabled diagnostic and `6.9` count of 16 remain retained.

### subquery.test — exact plan representation

`subquery-10.2` and `subquery-10.4` preserve their original native graphs and SQL.
`M19SubqueryPlanTests` runs both WAL modes: the selective `x11` lookup builds the
2,048-row grouped automatic index once, and the recursive dependency traversal
uses indexed probes through a 2,112-row fixture. Typed results, bounded scan
work, reset, rollback, counters and integrity remain required. Native Bloom
filter and coroutine graph vocabulary is the excluded contract. The separate
original negative `t4i` index assertion remains a retained passing assertion.

### having.test — original program identity

`having-2.1`, `2.2`, `2.3`, `2.5`, `2.6`, `2.7`, `2.8`, `3.1` and `3.2`
compare complete native VDBE programs. All nine original comparisons still pass
natively, including the two required inequalities, and both original EXPLAIN
bodies execute on PumaDB. Eighteen `M19HavingPlanTests` equivalents preserve
original and populated typed queries, aggregate argument work, volatile callback
frequency, reset, counters and rollback in both WAL modes. The managed fused
driver's bytecode identity is the excluded representation, not query semantics.

### upsert1.test — stateful legacy count_changes settings

`upsert1-400` and `upsert1-410` explicitly enable/disable excluded legacy
`count_changes`. Native still checks the original count row and all four UPSERT
result rows. The managed source body omits only those two pragma statements;
every table creation, insert, conflict update and SELECT executes. Four manual
WAL owners compare original native, retained native and managed data/counters,
prepared reset and savepoint rollback. Exact original and replacement SQL hashes
are mandatory; the fixture's later state is not discarded.

### attach.test — rollback-reader locking and shared-cache selection

`attach-8.3` and `attach-8.4` assert rollback-journal EXCLUSIVE reader blocking
and its error code. Native retains both originals. The managed body preserves
creation and the exclusive owner, then executes WAL ATTACH/DETACH to retain
later fixture state; only the pure legacy error-code getter is omitted. Four
manual owners verify native rollback errors and WAL reader visibility across
rollback/commit. `attach-11.1` keeps its original 9,000-character URI and complete
mutation/query schedule, replacing only shared cache with private cache; two
manual owners check the original native golden and native/managed private
equivalents, counters, reset and rollback. `attach-3.13` remains retained: its
empty-DML writer ownership defect was fixed, not excluded.

### e_fkey.test — plan representation and legacy ALTER

`e_fkey-25.3`, `27.3`, and `27.4` retain their original native plan details and
execute both original EXPLAIN bodies. Six `M19ForeignKeyWorkTests` owners check
real indexed or scanned child work on 1,024 rows, matching-child rejection,
rollback and typed results in both WAL modes. No fictitious native child-scan
nodes are added to the managed plan. The six `26.[2–4].[1–2]` assertions are
actual SQL mutations and remain retained, despite the local helper name `eqp`.

`e_fkey-61.2.2` and `61.2.3` enable/reset excluded `legacy_alter_table`. Native
still checks its original unchanged foreign-key schema. Managed replay omits
only that setting, performs the real modern rename, and restores FK enforcement.
Four `M19LegacyRenameTests` owners check the native original, the native/managed
modern schema and the following fixture's rollback, rows and counters. Both
original/replacement SQL hashes are mandatory; later state remains compared.

### join8.test — Bloom-filter strategy

`join8-7020` requires native Bloom-filter plan text. Both original plan bodies
execute, and native retains the original regex. Two `M19OuterJoinWorkTests`
owners retain all seven typed RIGHT/FULL-join rows, materialization and indexed
probes, statement reset, 1,024 additional misses and an unindexed work control.
PumaDB does not claim to implement the native Bloom-filter strategy.

### createtab.test — rollback main-file publication

`createtab-0.2`, `1.2` and `2.2` inspect the immediate main-file byte size under
rollback journaling. Native retains every golden. Six
`M19CreateTableStorageTests` WAL owners retain the original four-row/1KiB fixture,
all three auto-vacuum modes, logical page counts and exact physical byte counts
after a real checkpoint, under NORMAL and FULL. No file-size helper is faked.

### parser1.test — legacy persisted foreign-key syntax

`parser1-1.3` and `1.5` reopen persisted legacy FK lists with COLLATE/ASC and
require those keywords to be ignored. That legacy syntax is excluded. Native
executes both original goldens; managed retains the surrounding writable-schema
edits, modern syntax errors and all other 15 assertions. Stored-SQL tail
corruption and modern FK/CTE identifier-list diagnostics were fixed.

### misc5.test — eager file validation

`misc5-4.1` opens a 29-byte invalid database. Native defers its NotADatabase
error until the first CREATE; PumaDB rejects the file at Open.
`M19FileOpenContractTests` preserves both phases, the exact error message and
code, unchanged original bytes and absence of sidecars under both durability
options. The following original `reset_db` restores the fixture. This does not
make malformed input a passing open operation.

### e_reindex.test — integrity diagnostic representation

`e_reindex-1.3` checks native missing-index-key wording and traversal order.
`M19IndexIntegrityDiagnosticTests` asserts both complete six-message diagnostic
lists, the original corruption/reopen/mutation sequence, retained table rows,
REINDEX repair and both restored covering indexes under NORMAL and FULL.
The original source body still executes; only its native diagnostic vocabulary
is excluded from the paired representation comparison.

### check.test — legacy DQS setup spelling

`check-2.1` uses `"integer"` twice as a legacy string literal in a stored CHECK.
Native retains that exact golden. The managed bridge changes only those two
tokens to standard single-quoted strings and retains the complete CREATE and
following mutation fixture. `M19CheckLegacyFixtureTests` compares the original
native fixture and strict native/managed equivalents, typed rows, counters,
constraint failures, reopen and integrity under NORMAL and FULL. Original and
replacement SQL hashes are required. The other 108 source assertions remain
retained, including missing-function binding and database-qualifier checks.

### `window5-0.0` — raw C window-registration misuse

Four invalid combinations of null C callback pointers have no corresponding
managed ABI slots. The original native assertion remains pinned; owned
`WindowFunction` registrations and all six SQL/callback assertions are retained.

### `orderby7-1.0`–`orderby7-1.6`, `orderby7-2.1`–`orderby7-2.3` — original FTS3 fixture

The original module name is outside retained scope. All ten assertions have
independent FTS4 equivalents in `M19FtsJoinFixtureTests`, in WAL/NORMAL and
WAL/FULL; no query, duplicate or ordering assertion is dropped. Original native
FTS3 and retained native/managed FTS4 results are checked against the original
goldens. Physical shadow-write totals are asserted separately: 21 / 35 / 29;
top-level changes and last rowid are both 6. The six FTS4 write difference is
per-row native totals updates versus one managed flush. Exact source, SQL and
replacement hashes are in `manual-equivalents.json` and `exclusions.json`.

| `test/gencol1.test` | `gencol1-15.10`, `15.20` | The managed public Deserialize API creates a new connection. Named image owners decode the exact original 8192-byte fixture, preserve native acceptance and writable-schema recovery results, and check input ownership under both requested durability policies. These are in-memory image contracts, not WAL transactions. |
| `test/gencol1.test` | `gencol1-23.3`, `23.4` | Native positive/negative table-cursor OP_Column assertions have independently retained native checks and managed actual covering-plan, typed-affinity, reset and sort controls under WAL/NORMAL and WAL/FULL. Original EXPLAIN SQL still executes. |
| `test/whereF.test` | `whereF-5.2`, `5.4`, `5.6` | Fused managed driver counts differ from native VM units. Named owners retain native <200/>1000/<200 bounds and bound actual managed progress work on the complete four-by-1,000-row fixture, with typed counts, resets and zero sorts in both WAL modes. |
| `test/whereF.test` | `whereF-6.3`, `6.4` | Two legacy double-quoted JSON path literals have exact source-hashed single-quote replacements. Native original DQS-on and native/managed strict equivalents retain all empty/populated correlated-query rows, mutations, counters and resets in both WAL modes. |
| `test/whereF.test` | `whereF-7.3` | Native negative Lt/Ge opcode assertion is retained independently. Managed equivalents verify actual correlated OR/GLOB results across matching, nonmatching and NULL outer values, bounded work, resets and zero sorts. Original setup and EXPLAIN body still execute. |

| `in5-2.3`, `2.5.1`–`2.5.3`, `3.3`, `4.3`, `5.3` | Seven native `OpenEphemeral` invariants have exact typed SQL and actual managed materialization owners in `M19InIndexTests`, both WAL modes. All four indexed negatives now avoid RHS copies; three unindexed positives still materialize. Complete source admitted in receipt 451. |
| `in3-1.2`–`1.17`, `3.2`–`3.7`, `4.2`–`4.5` | All 26 positive and negative native opcode counts retain actual managed work owners, typed rows and resets. `4.4` uses a bounded outer scan plus nonunique membership probes; its duplicate-row companion proves safe nonmaterializing semantics. Original full setup and 100-row loop remain retained. Complete source admitted in receipt 459. |
| `in7-1.1.1`–`1.1.12`, including both `1.1.3` occurrences | All 13 native table-root/Next counts are preserved in `M19InLoopTests`. The managed owners execute the exact empty fixture and SQL, then add nullable/duplicate keys, repeated parameter bindings, and 2,048 irrelevant keys to verify actual bounded index work. A live-collation companion proves that a non-NULL unique key does not advance to a following key; duplicate NULL keys remain visible. |
| `in7-6.3.4`, `6.3.5`, `6.4.4`, `6.4.5` | Native SEARCH/SCAN goldens remain independently asserted. Managed scalar COUNT/MIN aggregate tuples produce at most one RHS row, so both partial indexes can probe that row. Exact original four-row results, resets, and at most three RHS scan steps are checked under both WAL modes. The managed MIN index choice is an explicit architecture difference. Complete source admitted in receipt 477. |
| `in4-3.42`, `3.46`, `3.48` | Native positive/negative temporary-index opcodes remain exact. `M19InPlanTests` verifies actual managed indexed positive-IN and bounded one-/three-element NOT-IN comparison work, original typed rows, duplicate leading keys, NULLs, resets and zero sorts/spills under both WAL modes. |
| `in4-9.1` | The exact native graph remains asserted. Managed execution selects the other equivalent covering-index direction, constrains one IN source and uses the other existing rowid source for membership. Original statistics and empty fixture, populated/deleted/duplicate keys, actual materialization and progress bounds, plus a live-collation seek-count companion protect the intended avoidance of a Cartesian product. |
| `in4-11.2` | Native SeekScan remains independently asserted. The fused managed executor uses bounded index probes for the original scalar-subquery keys; typed results, resets, real scan/sort/spill bounds and 8,192 irrelevant rows remain covered. Callback companions enforce complete RHS evaluation before the first result. Complete IN4 source admitted in receipt 504. |
### INSERT5 temporary-input program ownership (M19, receipt 513)

`insert5-2.1` through `insert5-2.8` retain all eight original native
`OpenEphemeral` positive/negative goldens in `M19InsertSelectTests`. Their
managed Tcl opcode assertions are explicit architecture exclusions with named
WAL/NORMAL and WAL/FULL owners, not lost SQL tests. The owners execute the exact
original mutations and setup, check typed rows/counters, reset/savepoint state
and bounded scans. Companion tests observe interleaved reads/writes for disjoint
inputs, complete input before self/trigger writes, subquery/view/CTE/compound/
LIMIT/OFFSET dependencies, actual spill under the query memory budget,
ABORT/FAIL callback boundaries and reprepare after trigger/view replacement.
The other four originals replay unchanged; the complete source qualifies.

### SELECT2 search counters and MISC3 program display (receipts 530, 536)

`select2-3.2d`, `3.2e` and `3.3` retain the exact native search-operation
goldens **3 / 3 / 29,999**. The managed Tcl body executes every original SQL,
permits only the reviewed instrumentation reset, and rejects the unavailable
native counter read. `M19SearchCounterTests` preserves all 30,000 original rows
under both WAL modes, typed results, zero indexed scan work versus 30,000
managed scan visits (native public counter: 29,999 advances), zero sorts/spills,
reset and index creation/removal invalidation. Both original insertion loops
still execute in the complete source replay.

`misc3-6.10` and `misc3-6.11-utf8` retain native `SorterCompare`, the exact
split integer/REAL operands, the `hello` default and descending-key display.
`M19ExplainValueTests` executes the original empty schema/query and adds typed
integer extremes, REAL/text/BLOB/NULL/default values, ordered spilled results,
repeated prepared execution, unique REINDEX checks and rollback under both WAL
policies. Original EXPLAIN bodies still execute; their architecture-specific
text is the excluded observation. The UTF-16 display branch remains a separate
permutation outside this pinned UTF-8 receipt.


| `test/tpch01.test` | `tpch01-1.2` | Native diagnostic identifier case only; the exact native graph and identical managed access/sort work have two WAL owners in `M19TpchPlanningTests`. All original SQL, schema, STAT1 and empty/populated results remain checked. |

| `test/distinct.test` | 45 original no-op/temp-storage checks; `distinct-10.2`, `10.3`; `distinct-2.3.1`; `distinct-9.2.1` and `9.3.1`, occurrence 2 | Native opcode/storage representation, wide-program listing, unspecified row order and ASCII NOCASE representative bytes. All 50 native goldens remain exact; 100 passing named WAL owners retain actual uniqueness/storage work, wide-query compilation and execution, every original tuple or ordered collation group, input-member identity, reset, rollback, limits and spill. The remaining 36 assertions execute directly (qualification1472). |

| `test/schema.test` | 27 original legacy prepare/finalize invalidation assertions, listed individually in `exclusions.json` | All 51 unmodified native goldens execute. The complete modern prepare_v2 schedule passes independently on native SQLite and PumaDB under both WAL policies, retaining DDL, callbacks, resets, finalization, typed rows and counters (54 named equivalent owners; focused1498/1508). The remaining 24 assertions execute directly (qualification1503). |

`index5-1.3` is an open M19.10 physical-VFS write-order assertion, not a passing
case or scope exclusion. The full 100,000-row setup and second index build have
passing semantic owners (`M19IndexBuildFixtureTests`, focused1508).

### index-11.1 — private search counter

The complete native 120-case source remains exact. The managed body executes
all50 original inserts and SELECT before rejecting the unavailable private
seek/Next counter. Two passing NORMAL/FULL owners verify typed results and
actual bounded index work, reset, rollback, counters and a5,050-row full-scan
negative control (focused1516); the other119 assertions qualify directly1518.

### eqp.test —40 exact graph representations

All64 original native goldens remain exact. The40 differing graph assertions
have80 passing NORMAL/FULL equivalents retaining every original SQL/setup,
populated typed results and ORDER BY groups, reset/rollback, and measured work
for endpoints, counts, compound queries, correlation and sorting. UTF-16 and
join/collation boundaries also pass (focused1533). The other24 assertions execute
directly (qualification1534). An actual DISTINCT-join sorting gap was fixed
before admission; representation differences are not used to hide that work.

### misc1 and attach2 — explicit legacy and journal contracts

| Source | Original assertions | Retained equivalent |
| --- | --- | --- |
| `misc1.test` | `3.1`, `14.2b` | Four named WAL executions preserve the full original native prefix and modern default labels, transaction visibility and counters. Only deprecated full-column naming and the rollback-journal filename are excluded. |
| `misc1.test` | `19.11`, `19.12` | Private fault-install callback registration ABI; neither case has SQL or a public managed contract. |
| `attach2.test` | `3.1`; all lock-status checks in `4.*`; transaction assertions `4.4` through `4.15`; `5.3`, `5.5` | All42 identities are individually hashed in `exclusions.json`.84 named WAL owners preserve original native goldens and independently verify the complete modern schedule, including differing write success, rowids/counters, snapshot visibility, conflicts and DDL rollback/reopen. Exclusions are legacy prepare error representation, rollback blocking/debug lock state and master-journal filenames. |


## Temporary-storage API cases routed to M19.6 (not completed SQL ports)

| Original source/assertion | Disposition | Retained evidence |
| --- | --- | --- |
| `temptable2.test` 8.3 | Pending M19.6: backup stepping across incompatible temporary page geometries | Native original READONLY golden executes. Full surrounding SQL, destination rows/integrity/page size and both WAL schedules pass `M19TemporaryScheduleTests`. |
| `temptable2.test` 8.6 | Pending M19.6: repeat backup after destination mutation, with1000-page step | Native original READONLY golden executes. Existing managed backup repacks destination geometry; that API contract needs a separate review. No managed pass credit. |

`sort5.test`'s native version-1 VFS/PMA layout has supported API equivalents in
`M19SortStorageTests`: full original native goldens, real managed temporary writes,
all six page/cache configurations, unchanged full row populations, and both WAL
policies. Native VFS ABI and identical allocator/PMA representation are not claimed.
