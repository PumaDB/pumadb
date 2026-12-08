# M19.3–M19.4 corrected implementation

This work completes all eight corrected tasks and closes the retained populations
identified by the [source-selection audit](m19-query-schema-verification-20261024.md).
The final evidence covers every remaining source review, actual named-owner
execution, the full parity suite and affected performance checks. Passing a
probe alone does not close a source or add a passing test.

## Progress receipts

All reports below are under `artifacts/m19-reopened-implementation/`. Failed
pre-fix runs remain available alongside the successful runs.

| Sources | Original assertions | Evidence |
| --- | ---: | --- |
| trans2, savepoint2, tkt-18458b1a, tkt-a7debbe0, tkt-f777251dc7a, trustschema1 | 687 | admission-06.json; complete paired admission |
| where4, minmax3, collate4 | 195 | counters-02/counters-after.trx; 390 named NORMAL/FULL cases |
| errofst1, collate9, descidx3 | 39 | closure-12.json; complete paired admission |
| collate3, tkt-b75a9ca6b0, tkt-78e04e52ea | 102 | closure-15.json; complete paired admission |

The remaining closures are recorded in `closure-19.json`, `closure-23.json` and
`closure-51.json`. The independent selection audit now reconciles all **704
candidate sources**, with **zero open or unaccounted M19.3/M19.4 reviews**:
547 have recorded ownership evidence, 147 retain specific later tasks, five
retain historical complete owners and five have explicit build-profile guards.
Later work is not credited as passing coverage.

The current ledgers contain **448 directly admitted source files / 108,499
original assertions**, including 835 existing exclusions, and **154 manual
entries / 5,723 original assertions / 11,446 NORMAL/FULL owners**. Compared
with the reopened starting point, this adds 8,918 direct assertions and 2,194
manual owners. The complete macOS Release parity suite passes **135,550 tests /
1,043 unchanged skips / zero failures**. These source counts are unrelated to
the separate 448-scenario performance inventory.

The ledger-delta audit (`artifacts/m19-reopened-implementation/admission-delta-final-89.json`)
checks that all 431 previous direct source entries and all 130 previous manual
entries are unchanged. The additions are 17 direct sources and 24 complete
manual schedules; no prior owner was replaced to obtain a passing result.

The last 21 complete manual schedules preserve 902 retained assertions. Their
original populations and per-assertion dispositions are in
`mixed-source-reviews.json`: the six crash schedules and 76 sync-call checks in
`trans.test`, and `main-2.0` corrupt-open timing, keep their later owners/tasks;
24 `savepoint.test` JOURNAL OFF/rollback-journal assertions are explicitly
outside WAL. `collate1` allocation injection and mixed API/fault sections in
`misc7` retain exact source-patch boundaries and later routes. No adjacent SQL
or original loop is sampled.

The counter schedules execute their complete native originals, including private
MoveTo/Next goldens. Managed equivalents preserve all SQL and independently
bounded public scan work; private counts are not fabricated. Bounds account for
the managed counter including the first row, and for original deliberately
unindexed cross joins. Both repeated upstream IDs retain separate occurrences.

`collate9` retains exact corruption diagnostics from both engines and the original
boolean corruption-detection assertion, followed by unchanged REINDEX recovery.
`descidx3-4.1` sorts its result in the original Tcl helper; qualification compares
the complete typed multiset there and preserves every other ordering assertion.
EQP profiles retain original scan/search/sort patterns and semantic result tests.

## Disposition of all 41 reopened sources

Counts below are original assertions, before NORMAL/FULL parameter expansion.
Direct sources execute their pinned original scripts on both engines. Manual
schedules retain independent original native goldens and compare every retained
modern SQL/typed observation on both engines under each durability mode. Exact
patches, source spans, repeated-ID occurrences and owners remain in the
manual ledger (`tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json`)
and [mixed-source reviews](../../tests/PumaDB.SqliteParityTests/UpstreamM19/mixed-source-reviews.json).

| Sources (`test/*.test`) | Direct assertions | Manual assertions | Boundary |
| --- | ---: | ---: | --- |
| collate1 | — | 58 | Allocation injection 9.1 remains M19.10; adjacent SQL retained. |
| collate3 / collate9 | 72 / 22 | — | Complete; corruption diagnostics retain the original boolean detection contract. |
| collate4 / minmax3 / where4 | — | 107 / 47 / 41 | Full native private counters and bounded managed work. |
| descidx1 / descidx3 | 14 (descidx3) | 51 (descidx1) | Modern descending indexes and checkpointed format 4; original native header goldens retained. |
| errofst1 / exists | 3 / 72 | — | Complete error locations and separate-process CREATE/DROP observers. |
| existsexpr | — | 102 | All SQL and original native plans; managed result and work invariants. |
| fordelete | — | 19 | Original native opcode checks and actual managed B-tree payload injection. |
| main | — | 93 | Only main-2.0 corrupt-open timing remains M19.6/M19.10. |
| merge1 | — | 4 | Original balanced and unbalanced generated compound-query inputs. |
| misc7 | — | 14 | All independent SQL; API/fault/journal boundaries listed below. |
| quote | — | 29 | Single-quoted identifiers retained; explicit DQS literal has standard literal syntax. |
| savepoint | — | 115 | Full native 139-assertion original; 24 JOURNAL OFF/rollback-reader contracts excluded. |
| savepoint2 / savepoint6 | 181 / 8,006 | — | Complete loops, including all four 1,000-iteration savepoint6 schedules. |
| subjournal | 3 | — | Complete SQL prefix; live incremental-backup/rollback remainder stays M19.6. |
| tempdb / temptrigger | — | 5 / 76 | SQL/rollback and all retained trigger schedules; descriptor instrumentation stays M19.10. |
| tkt-18458b1a / tkt-a7debbe0 / tkt-f777251dc7a | 8 / 36 / 9 | — | Complete SQL and callback rollback. |
| tkt-b75a9ca6b0 / tkt-78e04e52ea | 22 / 8 | — | Complete collation and mutation cases. |
| tkt-9f2eb3abac | 2 | — | Complete retained SQL prefix; saved-image/OOM schedule stays together in M19.10. |
| tkt-2a5629202f / tkt-99378177930f87bd / tkt3757 | — | 8 / 15 / 2 | Stored expressions, bounded plans and indexed IN work. |
| tkt-c48d99d690 / tkt-f67b41381a / tkt1644 | — | 3 / 9 / 7 | Complete retained mutation, legacy-setup and transfer equivalents. |
| tkt3442 / tkt3718 / tkt3841 | — | 5 / 40 / 1 | Full original schedules and modern typed results. |
| tkt3810 | 7 | — | Complete two-connection stale-schema/TEMP-trigger schedule. |
| trans | — | 246 | All 40 growth/rollback iterations; six crash and 76 sync-counter assertions remain M19.10. |
| trans2 / trustschema1 | 407 / 46 | — | Complete seeded transactions and schema-trust callback flags. |

For `misc7`, sections 7.1/7.2/both 7.3, 9, 14, 15, 18 and 22.1/22.2 are
retained, including the original 256-row cache-pressure fixture. API/virtual-table
sections 1–4, 8, 10–13 and 19–21 remain M19.6; descriptor/I/O/permission/corrupt-root
sections 6, 12, 16, 17, 23 and 24 remain M19.10. Journal-specific 5, 7.0 and
22.3/22.4 are outside the WAL profile. These dispositions neither add NUnit
skips nor credit pending work as passing tests.

## Corrections against SQLite

The comparison uses the pinned SQLite source, including
[`select.c`](../../vendor/sqlite/source/src/select.c) (`substExpr`,
`existsToJoin`), [`expr.c`](../../vendor/sqlite/source/src/expr.c)
(collation selection and stored-expression lookup),
[`delete.c`](../../vendor/sqlite/source/src/delete.c) (truncate eligibility),
[`build.c`](../../vendor/sqlite/source/src/build.c) (complete index KeyInfo),
[`attach.c`](../../vendor/sqlite/source/src/attach.c) (detached TEMP registrations),
[`trigger.c`](../../vendor/sqlite/source/src/trigger.c) (prepared TEMP targets
and orphan registration), [`pragma.c`](../../vendor/sqlite/source/src/pragma.c)
(`invalidateTempStorage`), and [`vdbe.c`](../../vendor/sqlite/source/src/vdbe.c)
(`OP_Column`, transaction snapshots and rollback invalidation).

- Abort a callback immediately after schema rollback, before a discarded TEMP
  page can be read. This follows SQLite's schema-rollback cursor invalidation.
- Apply schema-trust and direct-only restrictions to persistent schema contexts;
  retain TEMP callback behavior. Validate unsafe CHECK functions at preparation
  so failure does not reset the preceding changes count.
- Decode only required virtual generated columns, including their dependency
  closure. Unused generated callbacks must not execute while reading other columns.
  Keep the evaluator closure in a separate generated-column helper so ordinary
  scan/join rows retain their previous allocation bounds.
- Preserve implicit column collation through derived-table flattening and
  predicate pushdown, matching `select.c/substExpr`'s implicit COLLATE handling.
  Requalify the bound alias when flattening a self-join so source ownership
  and LEFT JOIN null-extension remain correct.
- Retain unresolved custom collation identities in loaded schema metadata, like
  SQLite's unpopulated CollSeq. Projection and UNION ALL can proceed; comparison,
  ordering, grouping, index creation and affected mutations require the callback.
  Resolve collation-needed callbacks before integrity checking starts execution.
  A table-specific check resolves only its own indexes; an unrelated missing
  callback and an unopened TEMP database cannot make that check fail.
  Creating an index on a WITHOUT ROWID table also validates the appended
  primary-key collations, including a constant declared index expression.
- Clear whole tables and their indexes without comparing keys when row-level
  semantics are unnecessary, following `delete.c`'s OP_Clear path. Triggers, FK
  work, RETURNING and callback/authorization paths preserve their row handling.
  Explicit loops keep eligibility checks allocation-free on point-delete paths.

Additional corrections and controls:

- Keep TEMP-trigger targets in metadata, preserving original stored SQL and
  existing bindings when a same-named TEMP table is created. Rebind missing
  targets after external schema changes, and retain orphan schema rows.
  ALTER validates and rewrites the resolved target without adding qualifiers.
  DETACH retains the trigger name for DROP without leaving it executable on a
  same-named TEMP table; a real schema reload reparses the declaration.
- Accept SQLite's historical one-byte zero-header record in column decoders;
  reject extra payload and truncated headers. The original `fordelete` owners
  insert the actual raw record through each engine's B-tree fixture.
- Allow `temp_store` changes in a transaction before TEMP storage exists, and
  reject them once it exists. Authorize transaction/savepoint controls during
  preparation, including DENY and IGNORE behavior.
- Release schema-inspection reads without releasing database snapshots actually
  used by the transaction. Cached FTS lookups explicitly retain their snapshot.
- Use a correlated lookup for eligible simple WHERE EXISTS predicates, following
  SQLite's `existsToJoin` cost rationale. The original 1000-by-100 fixture drops
  from 96,050 visits to at most 1,100. Controls cover NULL, IS, bound parameters,
  reset, rollback and the deliberately unindexed fallback.
- Estimate a known small IN-subquery cardinality when choosing index probes.
  The 4,096-row companion to `tkt3757` now searches its declared index.
- Reuse stored index expressions in grouped aggregate operands. Group-sort and
  spill layouts retain those cells. All five original aggregate shapes avoid
  callback recomputation; a no-index control observes every real callback.
  Dense output slots hold each physical expression key once, rather than
  appending every index key position to each logical row. A 6,000-row control
  with two distinct expressions and repeated uses requires zero spill at the
  unchanged 2 MiB budget, real spill at 1 KiB, typed native parity and zero
  callback recomputation under NORMAL and FULL. MIN/MAX shortcuts use the same
  logical slot mapping.
  `indexexpr2-3.3.3` retains its original native exact graph and a managed graph
  differing only by the actual COVERING qualifier. A populated JSON companion
  requires typed native parity, zero scan steps, one group sort and an observed
  NOT INDEXED fallback under both WAL policies.
- Match SQLite's first-collated-argument rule for scalar min/max/nullif, including
  missing callbacks detected before execution and an allocation-free hot path.
  Application replacements for these names do not inherit the built-in's
  `SQLITE_FUNC_NEEDCOLL` flag. A frozen C146 probe exposed the over-validation;
  the final guard and NORMAL/FULL controls require native parity and one actual
  callback invocation while retaining the original built-in rejection.

The complete savepoint6 admission retains all four 1000-iteration schedules and
8,006 assertions. Its incidental OFF setup maps to WAL/NORMAL; original native
OFF execution remains independent evidence. Streaming qualification checks every
SQL/typed-row/error/counter event and the actual complete-source terminator.
Negative controls reject missing iterations, permutations, completion events,
reused call IDs, sequence gaps and changed values. Separate-process controls
verify the selected child engine, merged SQL/rows and observer visibility; a
missing child event must fail the parent run. The paired manual harness
also sets NORMAL/FULL on every reopened/reset/new connection, with explicit
controls verifying actual `PRAGMA synchronous` values.

Only the exact `savepoint-11.8` checkpoint observation normalizes frame totals:
busy must be zero, log frames positive and every frame checkpointed. The original
exact post-rollback database size remains checked. Cache-pressure page counts
retain their original lower bounds and all original rows. Wrong scope and
incomplete/busy checkpoints fail negative controls.

## Roadmap task mapping

Existing CTE/window, `altercons3`, `expridx2`, conflict, FK and transfer owners
remain part of the complete suite. The corrected selection work supplements
those populations instead of replacing them with smaller representative tests.

| Corrected task | Evidence added in this pass |
| --- | --- |
| M19.3: remaining expressions, queries, affinity and errors | All 41 reopened sources receive retained owners or exact later boundaries; complete collation, quoting, error-location and query-ticket populations. |
| M19.3: aggregate, ordering, CTE/window and generated schedules | Complete `merge1`, `minmax3` and `existsexpr`, including balanced/unbalanced inputs, NULL/correlation/bounds and repeated identities; prior CTE/window owners retained. |
| M19.3: semantics versus private plan representation | All 195 counter-schedule assertions and original native plan goldens, with independently bounded managed scans/sorts and stored-expression callback controls. |
| M19.3: engine corrections and read/prepare performance | Collation/flattening, generated projections, EXISTS/IN access and grouped stored expressions; frozen C143/C147 affected and common controls plus the full inventory. |
| M19.4: schema, index and generated-column boundaries | Descending-index, TEMP-trigger, schema-trust and two-process CREATE/DROP cases; existing ALTER/STRICT/WITHOUT ROWID populations retained. |
| M19.4: mutation, triggers, FK, counters and transfers | `fordelete`, `temptrigger`, transfer/trigger tickets, actual short-record injection, row-level DELETE controls and inherited full conflict/FK/transfer schedules. |
| M19.4: rollback, nested savepoints, ATTACH and observers | Complete `savepoint6`, `savepoint2`, `trans2`, retained `savepoint`/`trans`, callback rollback, independent-process visibility and lazy snapshots on attached databases. |
| M19.4: engine corrections and write/durability performance | Rollback invalidation, resolved TEMP targets, transaction authorization and safe whole-table clearing; protected point/indexed/bulk writes and unchanged NORMAL/FULL policies. |

## Validation checkpoints

The final C147 Release engine is
`7ae01764ffa7f4594c785cf7d7484343926c7205f4a0dc61186a9710c0143ba1`.
The complete parity suite, owner audits and supporting suites pass; serial
performance qualification is complete, with residual costs documented. The
completion receipt (`artifacts/m19-reopened-implementation/completion-final-120.json`)
checks all eight roadmap tasks, source/native/test hashes and local evidence links.

| Check | Result | Receipt under `artifacts/m19-reopened-implementation/` |
| --- | --- | --- |
| Complete final parity suite | 135,550 passed; 1,043 unchanged skips; zero failures | `parity-114/parity.trx` |
| Complete M19 and inherited-owner audit | All 133,708 owners reconciled; zero missing/duplicate/unaccounted owners | `cohort-final-116.json` |
| Reopened schedules and semantic/work controls | 1,834 passed | `reopened-controls-82/controls.trx` |
| Original indexexpr2, trigger1 and without_rowid7 owners | 258 passed; four existing exclusions | `regressions-87/regressions.trx` |
| Final collation, dense slots and aggregate controls | 209 passed; built-in rejection and application callbacks both checked | `controls-112/controls.trx` |
| Final core suite | 4,295 passed; 12 platform skips; three unselected explicit experiments | `PumaDB.Tests-115/tests.trx` |
| Final async and sample suites | 72 / 99 passed | `supporting-results-final-118.json` |
| Python harness controls | 81 passed | `python-controls-final-89.log` |
| Original receipt ownership | All 108,499 owners reconciled | `ownership-final-89.json` |
| Corrected source selection | 704 sources; zero open/unaccounted reviews | `selection-final-79.json` |

The C145 (`parity-84`) and C146 (`parity-102`) complete checkpoints pass
135,544 and 135,548 tests respectively, with the same 1,043 skips. C146's
owner audit (`artifacts/m19-reopened-implementation/cohort-checkpoint-112.json`)
remains independent evidence. Its queued timing was
cancelled (`artifacts/m19-reopened-implementation/supersession-111.json`)
after the application-comparator boundary was found; no C146 full inventory
is claimed. C147 then passed all 209 focused controls before its final full run.

Failed and cancelled attempts remain separate. The full `parity-70` run exposed
the grouped covering qualifier, detached TEMP registration and appended
WITHOUT ROWID primary-key collation cases. The broad `regressions-80` attempt
retains its obsolete exact-plan qualification error and was cancelled before
the final complete run; it receives no passing execution credit. The narrower
`regressions-87` run passes every retained owner from all three affected sources.
Exact graph assertions use upstream's own comparison; no regex-plan
normalization is applied to the changed covering qualifier.

The complete cohort audit (`artifacts/m19-reopened-implementation/cohort-final-116.json`)
contains every skipped test name and reason: 835 direct-source exclusions,
188 inherited exclusions, 18 private-helper exclusions and two pending M19.6
backup-geometry cases. All 1,043 names and reasons match the previous verification.
The M19 execution audit (`artifacts/m19-reopened-implementation/execution-final-116.json`)
separately reconciles all 119,945 current direct/manual owners. Beyond those
registered source owners, the suite executes the existing semantic, API and
harness controls, plus 39 controls added during this corrected pass. This is
**11,151 additional passing parity tests** compared with the previous
124,399-pass verification. The independent
named-test population audit (`artifacts/m19-reopened-implementation/test-population-final-122.json`)
compares the complete multiset of names and outcomes, including controls outside
the source ledgers: every previous execution remains, with no removed or changed
outcome and exactly 11,151 additional passing executions.

## Performance checkpoints

The [final performance qualification](../performance/performance-m19-reopened.md)
contains all **448** original scenarios, their absolute times and all five
cumulative counts: **80 / 168 / 262 / 334 / 440** below **1 / 1.2 / 1.6 / 2 / 5×**.
The final matched common and affected subsets have **0 / 0**
repeated >10% alerts. Separate follow-ups and preparation tradeoffs remain
visible in that report, including unresolved cold FTS rowid-limit timings and
the smaller affected-family watchlist. These local macOS results do not replace
the historical C143 Windows/Ubuntu measurements.

C144 freezes the first four corrections. Two independent AB/BA observations
compare it with C143, using slowdown ratios against native SQLite in each run.

| Checkpoint | Scenarios | Repeated regressions >10% | Both observations <1× / <1.2× / <1.6× / <2× / <5× |
| --- | ---: | ---: | --- |
| m19-c144-common01 | 28 | 0 | 3 / 7 / 8 / 8 / 14 (unchanged) |
| m19-c144-affected02 | 99 | 0 | 10 / 35 / 65 / 79 / 99 (before: 8 / 35 / 65 / 79 / 99) |

These are affected-family and protected-control subsets. They do not replace a
fresh complete 448-scenario gate or change the latest three-platform report.

C145 qualification detected a real grouped-sort regression: unused stored-key
slots increased allocations from 6.09 MB to 18.60 MB per query and caused a
132,761-byte disk spill under the default 2 MiB budget. Its ordered layout
slowed from 18.14/18.23× SQLite to 43.77/43.19×. Diagnostic 4 MiB runs identified
the spill boundary; the fix keeps the original budget and compacts the cells.
The new regression test first failed in both durability modes at 2 MiB, then
all **207** targeted expression-index/aggregate/control cases passed after the
slot mapping and existing MIN/MAX shortcut were corrected. See
`dense-before-98`, `dense-after-99`, `dense-after-100` and
`group-spill-probe-96` for the full progression, including the intermediate
MIN/MAX failures.

The frozen C146 supplemental pilot retains all eight original analyzed SQL
identities and adds three explicitly unanalyzed EXISTS counterparts. The V1
fixture's global ANALYZE made both engines already choose a lookup; V2 keeps
those analyzed controls and adds the original unestimated input to measure the
actual costing fix. Both native and managed engines use the same newly created
fixture in each paired comparison. All raw V1 results remain unchanged.

C146's grouped-order execution is **27.8–29.9% faster than C143**, at
**12.92/13.71×** SQLite with **6.25 MB/query**; grouped-range execution is
**54.7–55.9% faster**, at **5.08/5.13×**. Unanalyzed EXISTS execution falls
from roughly **230–258× to 11.72–12.33×**, and the analyzed singleton IN case
falls from **10.02× to 0.020/0.021×**. These are remaining optimization targets,
not claims that every corrected path now meets 1.2×. The IN fixture deliberately
retains the original skewed statistics: SQLite scans while PumaDB now uses the
declared index. Its extreme ratio is specific to that plan choice, not a claim
about typical indexed reads.

The new preparation work costs about **0.4–0.6 microseconds per prepare** for
unanalyzed EXISTS and **1.5–3.5 microseconds** for the grouped layouts. Each
corresponding execution saves roughly **1.7–5.9 milliseconds** in these
fixtures. These bounded preparation tradeoffs remain explicit, including all
four repeated >10% preparation alerts; they are not suppressed from reports.
There is no repeated >10% execution alert in the 22-measurement pilot.

The remaining grouped-order gap is specific: SQLite's skip-scan preserves
leading-key group order and avoids a sorter; PumaDB's current group-order proof
rejects skip-scan and retains its sorter. Extending that proof needs separate
NULL, descending, multi-prefix and reset controls. The EXISTS gap is also
visible in the retained plans: SQLite flattens the eligible predicate into an
EXISTS join with a Bloom filter, while PumaDB retains a correlated subquery
with a cached automatic covering index. These are future optimization targets;
the corrected source assertions do not require a matching internal plan.

## Reproduction

Use a new artifact directory for each run; successful later runs do not replace
failed or incomplete evidence. On local macOS:

```sh
dotnet build PumaDB.slnx -c Release --no-restore
dotnet test tests/PumaDB.SqliteParityTests/PumaDB.SqliteParityTests.csproj \
  -c Release --no-build --no-restore --logger 'trx;LogFileName=parity.trx' \
  --results-directory artifacts/<new-run>/parity
python3 tools/m19/audit_execution.py artifacts/<new-run>/parity/parity.trx \
  --output artifacts/<new-run>/execution.json
python3 tools/m19/audit_query_schema.py --require-complete \
  --output artifacts/<new-run>/selection.json
python3 tools/m19/audit_ownership.py --output artifacts/<new-run>/ownership.json
python3 tools/m19/mixed_review.py
python3 tools/m19/scope_review.py --check
python3 -m unittest discover -s tools/m19
```

The ownership auditor validates the frozen original receipts; the full NUnit
run independently executes the current engine. Source-selection accounting is
a separate check. None of these alone proves all conditional capability
branches or the later M19 API, extension, fault, corpus and platform milestones.
