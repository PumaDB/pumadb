# M19.3–M19.4 verification — 2026-10-24

**M19.3 and M19.4 were not complete. Tests were missed.** Passing the admitted
suite proved execution of registered owners, but did not prove that all
applicable original sources had been selected. Both milestones are reopened in
[the roadmap](../archive/todo-m18-m19-2026-11-01.md#m193--complete-sql-expressions-planning-and-query-execution-ports).
This supersedes the milestone-wide claim in `completion1888.json`, while
preserving its valid execution results and the earlier engine fixes.

The review found **57 sources with unfinished retained work**. This verification
registers complete, independently qualified populations from **16** of them:
**638 original assertions**, including **535 previously unowned identities**
and **103 identities linked to inherited tests**. **41 sources remain explicitly
open.** No new exclusions were added, and no production code changed.

## Verification of all eight tasks

| Task | Finding and remaining work |
| --- | --- |
| M19.3: remaining SQL, affinity, errors and tickets | Incomplete. The old selection omitted ordinary `collate*`, `existsexpr`, `where4`, descending-index and ticket populations. Some are registered by this verification; the remaining files have explicit open reviews. |
| M19.3: aggregate, ordering, CTE/window and complete generated fixtures | Incomplete. Existing aggregate/window/CTE owners remain valid, but `minmax3`, balanced/unbalanced `merge1` inputs and EXISTS/LIMIT/correlation fixtures were absent. The full 293-assertion UNION/LIMIT ticket is now registered. A passing subset cannot establish this task's completion. |
| M19.3: semantic versus optimizer/work assertions | Incomplete. `where4`, `minmax3` and `collate4` still need real work equivalents for native search counters. `existsexpr` needs explicit EXISTS-to-join/plan invariants. Native graph/opcode differences must not discard their SQL. |
| M19.3: defects, SQLite comparison and performance protection | Previous corrections and C143 measurements remain valid. Newly exposed cases still need diagnosis and, where necessary, fixes against SQLite, followed by affected-family and protected point/indexed-read checks. Reopened pending that work. |
| M19.4: schema, indexes, generated/STRICT/WITHOUT ROWID | Incomplete. Existing `altercons3`, expression-index, STRICT and WITHOUT ROWID owners remain valid. Descending-index fixtures, schema trust and two-client CREATE/DROP/IF EXISTS schedules remain unfinished. |
| M19.4: mutation, conflicts, triggers, foreign keys and transfer | Incomplete. Full FK/transfer and existing conflict owners remain valid. `fordelete`, independent TEMP/attached-trigger sections and additional transfer/trigger tickets were missed. New qualified trigger/FK tickets are registered; others remain open. |
| M19.4: statement/transaction rollback, savepoints and observers | Incomplete. `tempdb`, the SQL prefix of `subjournal`, full `trans`/`trans2`, and `savepoint`/`savepoint2`/`savepoint6` remain unfinished. All eight `trans3` identities now have original-source owners; six lacked inherited owners. |
| M19.4: fixes, SQLite comparison and write-performance protection | Previous fixes and write/transfer/NORMAL/FULL controls remain valid. Callback rollback and TEMP-trigger differences exposed here require further investigation; the task cannot close before retained differences and affected performance controls are resolved. |

Reopening these tasks does not discard completed ports. It corrects their
acceptance status. The separate [M19.0–M19.2 verification](m19-foundation-verification-20261024.md)
established corpus, admission and inherited-scope integrity within its stated
boundary; it did not establish complete M19.3–M19.4 source selection.

## Independent source selection

The audit reconciles the original inventory's M19.3/M19.4 routes, scope-review
routes, and the explicitly required collation/savepoint families against direct
admission, manual equivalents, source guards, source boundaries and mixed-source
reviews. Historical owners are checked separately. The old filename router put
all `collate*` into M19.6 and all `savepoint*` into M19.10, although the current
tasks explicitly require their SQL semantics.

The resulting **704-source candidate set** is an accounting denominator, not a
claim that all 704 whole files belong to these two milestones. Its final
source-selection receipt (`artifacts/m19-query-schema-verification-20261024/source-selection-final.json`)
records:

| Disposition | Sources | Meaning |
| --- | ---: | --- |
| Existing modern evidence, including the 16 new registrations | 513 | At least one admission/manual/boundary/guard/review entry. Presence alone does not certify every branch. |
| Open M19.3/M19.4 work | 41 | Retained original populations or mixed-source sections remain unfinished. |
| Explicit later-task routes | 140 | API, built-in, extension, storage, fault, corpus or platform work; pending, with no pass/skip credit. |
| Complete inherited populations | 5 | Fresh complete native populations and paired qualification match existing named owners. |
| Whole-source optional-profile guards | 5 | Exact source guards require compile/debug features absent from all frozen profiles; no executed or skipped assertions credited. |
| Unaccounted candidate sources | 0 | Every candidate has evidence or an explicit disposition. This is not zero missing tests. |

The five inherited-complete files are `collate8` (23), `savepoint5` (3),
`savepoint7` (11), `tkt1514` (1) and `tkt3508` (1): **39 identities**, already
covered. They were not registered again. The five profile boundaries are
`8_3_names`, `hidden`, `icu`, `autoanalyze1` and `tkt-cbd054fa6b`; guard spans,
source hashes and absent compile options are checked.

Each remainder review in
[`query-schema-reviews.json`](../../tests/PumaDB.SqliteParityTests/UpstreamM19/query-schema-reviews.json)
records the full reviewed source hash/line count, disposition, task routes and
reason. The initial 57-file finding (`artifacts/m19-query-schema-verification-20261024/source-selection-validated.json`)
is preserved separately. These are source-selection records, not fabricated
assertion passes or exclusions. Static review cannot count every generated
assertion without executing its complete control flow.

## Missing populations registered in this verification

Every file below passed its unmodified original goldens on both engines and
independent typed SQL-trace reconciliation, with no prefix, missing helper,
budget truncation or exclusion. The
admission receipt (`artifacts/m19-query-schema-verification-20261024/new-admission.json`)
pins both complete probe reports and the before/after admission hashes.

| Original source (`test/`) | Registered assertions | Previously unowned identities |
| --- | ---: | ---: |
| `collate2.test` | 119 | 77 |
| `collate5.test` | 37 | 37 |
| `collate6.test` | 15 | 15 |
| `collateA.test` | 56 | 10 |
| `collateB.test` | 15 | 2 |
| `tkt-38cb5df375.test` | 293 | 293 |
| `tkt-7bbfb7d442.test` | 7 | 7 |
| `tkt-8454a207b9.test` | 7 | 7 |
| `tkt-b1d3a2e531.test` | 12 | 12 |
| `tkt-d11f09d36e.test` | 5 | 5 |
| `tkt2339.test` | 9 | 9 |
| `tkt2822.test` | 38 | 38 |
| `tkt3292.test` | 4 | 4 |
| `tkt3824.test` | 7 | 7 |
| `tkt3997.test` | 6 | 6 |
| `trans3.test` | 8 | 6 |
| **Total** | **638** | **535** |

For example, the old `collate2` port had 84 parameter owners but only 42
distinct original IDs; the original script has 119. Indexed/unindexed
parameters cannot be counted as additional upstream identities. Historical
links preserve all overlap without presenting it as new unique coverage.

The direct ledger now contains **431 source entries / 99,581 expanded original
assertions: 98,746 retained and 835 admitted exclusions**. The manual ledger
remains **4,626 original assertions / 9,252 named parameter executions**.
These populations must not simply be added to inherited totals to estimate
unique coverage.

## Remaining 41 sources

All names below are under `vendor/sqlite/source/test/`. Some mixed files contain
valid later routes or excluded legacy branches as well as retained SQL. Their
entire native populations are not being called missing applicable tests.

| Group | Open sources |
| --- | --- |
| Collation and descending indexes | `collate1`, `collate3`, `collate4`, `collate9`, `descidx1`, `descidx3` |
| Queries, bounds, aggregates and parser errors | `errofst1`, `existsexpr`, `main`, `merge1`, `minmax3`, `quote`, `where4` |
| Schema, mutation and observers | `exists`, `fordelete`, `misc7`, `tempdb`, `temptrigger`, `trustschema1` |
| Transactions and nested savepoints | `savepoint`, `savepoint2`, `savepoint6`, `subjournal`, `trans`, `trans2` |
| Query/work tickets | `tkt-18458b1a`, `tkt-2a5629202f`, `tkt-99378177930f87bd`, `tkt-9f2eb3abac`, `tkt-a7debbe0`, `tkt-b75a9ca6b0`, `tkt3757` |
| Mutation/schema/legacy-boundary tickets | `tkt-78e04e52ea`, `tkt-c48d99d690`, `tkt-f67b41381a`, `tkt-f777251dc7a`, `tkt1644`, `tkt3442`, `tkt3718`, `tkt3810`, `tkt3841` |

The review made **69 fresh paired source probes**. **21** qualified: the 16
registered above and five already-complete inherited sources. **48 did not
qualify**; failed/incomplete receipts remain intact and add no passing test
credit. The three qualification receipts retain exact rejection reasons:
first 14 (`artifacts/m19-query-schema-verification-20261024/missing-probe-qualification.json`),
next 41 (`artifacts/m19-query-schema-verification-20261024/probe-qualification.json`),
final 14 (`artifacts/m19-query-schema-verification-20261024/remaining-probe-qualification.json`).
`misc7` was reviewed from source without running its descriptor/fault-heavy
whole-file fixture; its independent ATTACH/DETACH cases are explicitly retained.

Important distinctions for the next implementation pass:

- `where4` has 41 original identities, including a repeated ID. Its 17 failures
  involve unmapped private search counts; `minmax3` similarly has 47 identities
  and 17 counter failures. `collate4` has 18 such failures out of 107. Keep all
  SQL and add actual managed work owners, preserving independent native goldens.
- `existsexpr` has 102 original assertions and 25 current golden failures,
  primarily EXISTS conversion/plan expectations. Preserve correlation, NULL,
  collation, wide-key and LIMIT/OFFSET cases; do not equate graph spelling with
  SQL correctness or silently discard the optimization invariant.
- `descidx1`/`descidx3` need correct native WAL/header qualification before
  admission. `descidx2` instead changes to legacy format 3 after initial header
  checks; those later goldens require DESC to be ignored. Its storage/legacy
  boundary does not justify omitting modern descending-index SQL.
- `temptrigger` stops at a shared-cache helper before reaching independent
  attached/TEMP-trigger sections 3–9. `tempdb` stops at an unmapped batch-atomic
  device guard. `trustschema1` needs test callback flags mapped. These adapter
  failures are not blanket feature exclusions.
- `trans2` executes 407 original assertions, but its 233 failures include the
  absent test-only `md5sum` function. This is not evidence of 233 transaction
  defects. Preserve the original 400-row seed, all 29 main iterations and
  integrity/rollback checks when mapping the helper. `savepoint6` exhausted
  the fast-lane budget on both engines; observed prefixes are not completion.
- `tkt-f777251dc7a` exposes a retained callback/rollback difference at
  `tkt-f7772-2.2`: PumaDB reports `Invalid B-tree page type.` where SQLite reports
  `abort due to ROLLBACK` after a callback rolls back a transaction that created
  the TEMP table. Preserve a minimal public-API reproduction and examine cursor
  invalidation/error precedence before admitting it.
- `tkt3810-3`/`-4` expose differing stale-schema/TEMP-trigger behavior: PumaDB
  rejects `CREATE TEMP TRIGGER` with `no such table: t1`, while the original
  native schedule retains an orphan trigger. Review the intended schema-refresh
  contract against SQLite before choosing a fix or an explicitly justified
  contract equivalent. The original expectations must remain visible.
- `collate9` passes the displayed goldens on both engines but fails typed-trace
  reconciliation on integrity diagnostic wording. Passing assertion totals
  alone must not qualify it. Legacy DQS/count_changes/prepare behavior in other
  tickets needs individual boundaries and retained modern counterparts.

## Safeguards, validation and performance

`audit_query_schema.py` now checks source selection independently of suite
totals. Eleven controls reject missing/duplicate reviews, lost ownership,
unaccounted added sources, invalid later routes, unsupported profile/historical
closure, and unknown dispositions. Explicit milestone families override the
coarse filename router. Recorded evidence cannot automatically erase an open
review. `--require-complete` deliberately fails while 41 retained reviews remain.
This is a necessary selection gate, not proof of every conditional branch.

The shared original-schedule runner now compares every named retained identity
with both full native and managed executions. Previously it compared the two
execution populations and their counts, but a removed named case could escape
that check. The same complete-population validator and its eight population
controls now cover FK, WITHOUT ROWID FK, transfer, temporary-database and
legacy ALTER schedules as well as direct source admission.

The Release build passed with **zero warnings and errors**. All **79 Python
controls passed**: 46 admission, 15 execution, seven receipt-ownership and 11
source-selection checks (control results (`artifacts/m19-query-schema-verification-20261024/control-results.json`)).
The completion-gate check (`artifacts/m19-query-schema-verification-20261024/completion-gate.json`)
confirms that the 41 open reviews prevent a completion claim.

The independent receipt audit (`artifacts/m19-query-schema-verification-20261024/ownership-audit.json`)
verified **431 sources in 153 frozen reports**, matching every one of the
**99,581 original assertions** against both complete backend populations:
98,746 retained and 835 excluded. The
admission-delta check (`artifacts/m19-query-schema-verification-20261024/admission-delta.json`)
reconstructs the exact prior admission hash after removing the 16 additions;
all 415 previous entries are unchanged.

The complete fresh macOS Release parity run passed **124,399 tests, with 1,043
skips and zero failures**, in **24m23s**:
TRX (`artifacts/m19-query-schema-verification-20261024/parity/parity.trx`).
The complete cohort audit (`artifacts/m19-query-schema-verification-20261024/full-cohort.json`)
matches all **122,596 expected owners**: **121,553 passes / 1,043 skips**,
with no missing, duplicate, orphaned or mismatched owners. The other 2,846 passes
are harness checks and supplemental regressions, not additional upstream-case
coverage. The narrower
M19 execution audit (`artifacts/m19-query-schema-verification-20261024/execution-audit.json`)
matches all 108,833 direct/manual owners: 107,998 passes and 835 exclusions.

The skipped-test names are unchanged from the previous complete run: **835
direct-source exclusions, 188 inherited exclusions, 18 private-helper exclusions
and two pending M19.6 backup-geometry cases**. Their actual names and reasons
are retained in the cohort receipt. No failed discovery probe was admitted or
converted to a skip. An initial filtered validation was cancelled before the
new admissions; only the final complete run above receives execution credit.

No production code was changed. All **287 C# / native-VFS / project files** in
the prior C143 production receipt still match. Consequently this audit does not
claim new performance gains or require a repeat benchmark to validate an engine
change. The [fresh three-platform 448-scenario report](../performance/performance-fresh448-20261024-platforms.md)
remains the measurement reference. Future fixes for the open cases must track
affected ratios and protect common point/indexed reads and writes.

## Reproduction

From the repository root, use new receipt paths so earlier failures survive:

```sh
python3 tools/m19/audit_query_schema.py
python3 tools/m19/test_query_schema.py
python3 tools/m19/audit_query_schema.py --require-complete
python3 tools/m19/reconcile.py --check
python3 tools/m19/audit_ownership.py --output artifacts/<new-ownership-receipt>.json
dotnet test tests/PumaDB.SqliteParityTests/PumaDB.SqliteParityTests.csproj -c Release \
  --logger 'trx;LogFileName=parity.trx' --results-directory artifacts/<new-run>
python3 tools/m19/audit_execution.py artifacts/<new-run>/parity.trx \
  --output artifacts/<new-execution-receipt>.json
```

The third command is expected to fail until retained selection gaps are closed.
No incomplete, helper-blocked, failing or budget-truncated probe is counted as a
pass. The M19 source bridge remains a local macOS lane; this verification does
not claim three-platform execution of the original Tcl corpus.
