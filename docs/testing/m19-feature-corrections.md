# Corrected M19.5–M19.9 completion

The gaps identified by the [coverage verification](m19-feature-verification.md)
are closed on local macOS. M19.5 and M19.6 now own the standalone formatting
regression; M19.7 owns the shared expression populations; M19.9 has an actual
auxiliary-column deletion fault supplement. M19.8's verified coverage remains
intact. Final platform confirmation remains M19.14.
The completion receipt (`artifacts/m19-corrections/completion-036.json`)
records the final engine hash, counts and evidence hashes.

## Formatting and API source review

`M19SnprintfTests` preserves both original `test/c/snprintf1.c` capacities,
**17 and 16**, with the original 32-byte buffer, `%.3f`, `2023.0` and
`2023.000`. The public span formatter must return eight bytes, append NUL,
and leave every subsequent sentinel byte untouched. The same NUnit owners
compile and execute the unchanged C program against the pinned native library;
the standalone native receipt (`artifacts/m19-corrections/snprintf-002/report.json`)
records both original passing calls.

The strict built-ins/API audit (`artifacts/m19-corrections/builtins-audit-029.json`)
accounts for **424 sources with no open or unaccounted source**. The 48 explicit
later routes remain assigned to their other milestones. `malloc1.c` retains its
native allocator ABI boundary; `changeblob1.c` retains its disabled SESSION
boundary. Neither receives invented managed assertion credit.

## FTS expression coverage

The full seed-zero `fts3expr2` generator still produces **499 iterations × four
variants = 1,996 occurrences** before classification. Selection depends only on
explicit optional AND/NOT syntax, never on whether PumaDB passes a query.

| Population | Occurrences | Contract |
| --- | ---: | --- |
| Retained, identical native enhanced/basic golden | 908 | Original query and tree remain exact |
| Retained, different basic-grammar result | 306 | Original enhanced golden plus independently captured basic golden |
| Explicit enhanced AND/NOT | 782 | Individually recorded profile exclusion; complete native original executes |

The **1,214 retained occurrences** include all 321 parentheses-only variants,
all eight plain OR/implicit-AND precedence differences, and two basic-parser
errors. The 908 exact matches exceed the audit's initial 885-case lower bound.
Every changed query and original golden is checked before applying its basic
contract. The checked-in input ledger is also reconciled against all 1,996
assertions from the independently executed, unchanged original.

`fts3expr3` retains **four** shared singleton/two-term OR/four-term OR assertions
with exact original goldens. Its worker calls the actual managed parser and
production balancing routine. The remaining **325 ordinary occurrences** all
contain explicit enhanced AND/NOT or grouped AND/OR, including the 3,999/4,999
term boundaries and depth-17 generator. Another **1,202 native allocation-fault
positions** operate on an enhanced 12-by-12 AND/OR expression. Each exclusion
has an occurrence-specific branch rationale; duplicate names remain distinct.

The complete original produces **1,531 passing named assertions**. An independent
untraced execution reports **1,532 tests**, including the native harness's final
check. The initial traced attempt exposed a harness defect: its JSON/row tracing
used SQLite allocations while failure injection was active. The corrected
runner suppresses SQL/row tracing only inside this source's native fault block.
Original helper bodies, injected failures and post-injection verdicts remain
unchanged. The independent untraced run confirms the result; no managed allocator
equivalence is claimed.

FTS2 qualification (`artifacts/m19-corrections/fts2-qualification-017.json`)
and FTS3 qualification (`artifacts/m19-corrections/fts3-qualification-018.json`)
require both native and managed WAL/NORMAL and WAL/FULL populations, complete
typed traces, original goldens and source hashes. All **2,436 named managed
parameter owners** pass. The strict FTS audit (`artifacts/m19-corrections/fts-audit-030.json`)
now records 241 reviewed sources, three whole-source profile exclusions, one
driver and no open source. Ninety-two manual schedules supplement the 118
admitted source owners and 31 fault owners. Existing FTS5 coverage is unchanged.

## RTREE auxiliary deletion and recovery

The original `rtree3.test` stays untouched. Its inert prep, incomplete auxiliary
INSERTs and impossible deletion predicate receive no deletion coverage credit.
The separate supplement starts with 101 rows and two owned auxiliary columns,
then deletes **exactly 60 rows** using satisfiable bounds. It tests both explicit
rollback after a successful deletion and committed deletion, with transient and
persistent faults at every reached resource boundary through terminal success.

Every trial verifies exact row counts, rowid sums, auxiliary values and lengths,
the preserved first row, the empty/restored deleted interval, reopened state,
`rtreecheck` and `integrity_check`. Every reopened connection explicitly asserts
its WAL and synchronous policy. Native allocations and managed resource
boundaries remain separate fault models.

| Fault population | NORMAL | FULL |
| --- | ---: | ---: |
| Native auxiliary supplement, including final harness check | 13,337 | 13,341 |
| Managed original fault assertions | 565 | 632 |
| Managed auxiliary assertions, six blocks per mode | 126 | 134 |

The fault qualification (`artifacts/m19-corrections/rtree-faults-015/qualification.json`)
requires all six auxiliary blocks and both native WAL profiles. It retains the
unchanged independent 24,287-test native original receipt. Managed fault coverage
is now **1,457 assertions**, 174 more than the previous 1,283.

All 26 ordinary RTREE sources were also freshly rerun, including every randomized
input: **117,833 original occurrences**, each compared with native and managed
WAL/NORMAL and WAL/FULL execution. The 27-source audit (`artifacts/m19-corrections/rtree-audit-025.json`)
qualifies **235,666 managed source assertions** against the current engine.

## Validation and limits

| Current macOS Release validation | Passed | Existing exclusions |
| --- | ---: | ---: |
| New formatting/FTS owners plus all RTREE NUnit owners | 2,465 | 0 |
| Established fast parity lane | 14,099 | 21 |
| Full core suite | 4,778 | 12 platform skips |
| Python source/admission/fault audit controls | 151 | 0 |

The core TRX additionally records three unchanged explicit performance experiments
that were not selected. The execution reconciliation (`artifacts/m19-corrections/execution-033.json`)
uses fixture class plus test name, preserves every prior fast result and the exact
skip set, and requires every new FTS identity. Fast and targeted runs overlap in
the two formatting cases: their union is **16,562 distinct passing parity tests**
and 21 unchanged skips, not their naive sum.

This is targeted completion plus broad regressions, not a new unfiltered run of
every historical slow/stress corpus or a three-platform completion claim. No
production-path defect was exposed by these additions. The library change only
adds a balancing option to the internal test formatter. A
compiled-method comparison (`artifacts/m19-corrections/il-027.json`)
finds **10,220 unchanged method bodies/signatures** and that one changed helper.

Performance controls and the unchanged historical 448-scenario accounting are
recorded in the performance section below. Failed/partial diagnostics retain
their artifacts: the initial traced native allocator attempt (001), unqualified
adaptation receipts (009/010), interrupted broad NUnit name selection (012), and
the display-name-only reconciliation (032) receive no final completion credit.
The final reconciliation uses class-qualified identities; the final fault
receipt (015) supersedes the preliminary default-journal supplement run (007).

## Performance controls

The prior C201 engine and rebuilt C202 use exactly the same frozen benchmark
harness and native SQLite libraries. Slowdown is managed median divided by
native median. Two before/after pairs reverse engine and family order. These
28 filtered common controls are separate from the established 448 identities.

The first default-runtime run 031 (`benchmarks/results/m19-corrections-common-031-summary.json`)
recorded RTREE point-read managed-time increases of **13.5% / 25.4%** and
slowdown increases of **14.0% / 21.6%**. Its start overlapped the end of the
source audit, so it is retained as diagnostic evidence. A clean repeat
034 (`benchmarks/results/m19-corrections-common-034-summary.json`) and the
established untiered profile 035 (`benchmarks/results/m19-corrections-common-035-summary.json`)
both have **zero >10% time or ratio regressions repeated in both pairs**. All
28 untiered allocation-per-operation results match their paired baseline.

Default-runtime startup remains a separate limitation: in 034, prepared point
lookup is **5.081 / 4.954×**, and FTS4/FTS5 term reads are
**11.138 / 11.714×** and **14.401 / 14.757×**. The corresponding native and
managed absolute times, baseline variability and allocations remain in the
linked receipts. These short-process results are consistent with the previously
documented compilation/process-history sensitivity; they are not replaced by
the lower untiered timings or presented as a newly optimized cold path.

Untiered common controls (two independent pairs):

| Scenario | C201 × SQLite | C202 × SQLite |
| --- | ---: | ---: |
| sql: prepare_finalize / NORMAL | 1.111 / 1.128 | 1.154 / 1.215 |
| sql: prepared_primary_key_lookup / NORMAL | 1.113 / 1.094 | 1.190 / 1.148 |
| sql: batched_insert / NORMAL | 1.235 / 1.184 | 1.217 / 1.296 |
| sql: batched_insert / FULL | 1.241 / 1.234 | 1.196 / 1.184 |
| sql: single_insert_commits / NORMAL | 1.267 / 1.322 | 1.277 / 1.279 |
| sql: single_insert_commits / FULL | 1.081 / 1.139 | 1.149 / 1.002 |
| indexed-writes: indexed_update_same_rowid / NORMAL | 1.136 / 1.135 | 1.143 / 1.122 |
| indexed-writes: indexed_update_changed_rowid / NORMAL | 1.252 / 1.218 | 1.226 / 1.221 |
| indexed-writes: indexed_update_interior_pages / NORMAL | 1.094 / 1.102 | 1.083 / 1.115 |
| indexed-writes: indexed_update_moving_rowids / NORMAL | 1.047 / 1.070 | 1.040 / 1.069 |
| indexed-writes: indexed_update_all_values_changed / NORMAL | 1.155 / 1.141 | 1.132 / 1.139 |
| indexed-writes: indexed_update_interior_all_values_changed / NORMAL | 1.129 / 1.151 | 1.118 / 1.135 |
| indexed-writes: update_with_unaffected_index / NORMAL | 1.294 / 1.347 | 1.304 / 1.304 |
| query-scan: scan / prepare | 1.733 / 1.713 | 1.731 / 1.727 |
| query-scan: scan / execute | 0.791 / 0.771 | 0.776 / 0.768 |
| query-aggregate: aggregate / prepare | 2.687 / 2.778 | 2.730 / 2.746 |
| query-aggregate: aggregate / execute | 1.664 / 1.591 | 1.530 / 1.651 |
| query-sort_top100: sort_top100 / prepare | 2.126 / 2.094 | 2.138 / 2.069 |
| query-sort_top100: sort_top100 / execute | 1.923 / 1.918 | 1.919 / 1.948 |
| query-join: join / prepare | 4.592 / 4.679 | 4.465 / 4.742 |
| query-join: join / execute | 2.244 / 2.272 | 2.311 / 2.298 |
| fts: fts4 / term / memory / one batch transaction | 1.897 / 1.940 | 1.897 / 1.931 |
| fts: fts4 / update-changing / memory / one batch transaction | 1.028 / 1.011 | 1.035 / 1.042 |
| fts: fts5 / term / memory / one batch transaction | 2.451 / 2.571 | 2.425 / 2.436 |
| fts: fts5 / update-changing / memory / one batch transaction | 1.160 / 1.143 | 1.150 / 1.142 |
| rtree: rtree / range / memory / one batch transaction | 1.787 / 1.730 | 1.800 / 1.765 |
| rtree: rtree / point / memory / one batch transaction | 1.875 / 1.935 | 1.944 / 1.890 |
| rtree: rtree / update-changing / memory / one batch transaction | 1.773 / 1.766 | 1.743 / 1.804 |

No new full 448 sweep was needed for this internal test-helper change. The
latest full untiered census remains the [M19.9 C201 result](../performance/performance-m19-rtree.md),
reported here as historical evidence rather than fresh C202 measurements:

| Strict cumulative threshold, both pairs | Scenarios / 448 |
| --- | ---: |
| <1× | 74 |
| <1.2× | 163 |
| <1.6× | 262 |
| <2× | 336 |
| <5× | 441 |

The overall performance target and the existing cold/default-runtime costs
remain open. This work adds coverage and repairs the test harness; it makes
no engine-wide speedup claim.
