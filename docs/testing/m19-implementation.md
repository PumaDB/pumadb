# M19 public-test implementation evidence

This preserves the original implementation record for M19.0–M19.4 and the
2026-10-24 verification. The subsequent
[corrected implementation and validation](m19-reopened-implementation.md)
records the recovered populations and current results. The
[original audit](sqlite-public-test-audit.md) is an immutable planning snapshot.
**M19.3–M19.4 were reopened by that verification.** The
[2026-10-24 verification](m19-query-schema-verification-20261024.md) found omitted
source populations that passing registered tests could not detect. The historical
completion receipt (`artifacts/m19-implementation/completion1888.json`)
reconciles its admitted source and manual-parameter owners; its milestone-wide
completion claim is superseded. The completed M19.0–M19.2 foundation work and
prior engine fixes remain valid within their documented boundaries. The earlier
full parity result was **123,749 passes / 1,043 skips / zero failures**; the
engine result was **4,294 passes / 12 skips**. Current verification results are
reported separately rather than rewriting those receipts. Later built-in, API,
FTS, fault, corpus/permutation and platform tasks also remain open.
That verification passed **124,399 registered tests / 1,043 unchanged
skips / zero failures** and retained 41 open M19.3–M19.4 source reviews.

## Source and execution boundaries at the 2026-10-24 verification

The [corpus manifest](../../tests/PumaDB.SqliteParityTests/UpstreamM19/corpus.json)
freezes all 2,284 SQLite 3.54.0 release files. Both acquired SQL Logic Test pins
contain the same 622 tests and 30 supporting files. All 28 public test-dbs bodies
have their Fossil hashes verified, including the matched database/WAL pairs.
Private TH3 and the dbsqlfuzz generator are outside the obtainable public corpus;
public regressions attributed to them remain retained inputs.

The [bridge README](../../tests/PumaDB.SqliteParityTests/UpstreamM19/README.md)
describes reproduction, resource lanes, native build profiles and admission.
Unmodified original Tcl executes against independent native and managed workers.
Every admitted assertion must satisfy its original golden and the paired typed
SQL trace. Integers, REAL bits, text, BLOBs, NULLs, duplicate rows, errors,
callbacks and connection counters remain observable. Unknown helpers, timeouts,
process failures and incomplete executions fail admission.

The admission ledger (`tests/PumaDB.SqliteParityTests/UpstreamM19/admission.json`)
then contained **431 source entries / 99,581 expanded original assertions**:
**98,746 retained** and **835 admitted scope exclusions**. That verification
registered 16 previously omitted populations, with 638 assertions and no new
exclusions. These include 535 previously unowned identities and 103 inherited
overlaps; the prior chronological receipts retain their original counts. Native executes all
835 excluded assertions; managed discovery exposes them as named skips, not
passes. See [the exclusion list](../../tests/PumaDB.SqliteParityTests/UpstreamM19/SkippedTests.md).
Admitted entries execute their complete recorded population. The `triggerA`
entry is explicitly bounded after all 17 ordinary assertions; its remaining
malloc fault loop belongs to M19.10. The former `select1.test` prefix is complete. This is execution of the recorded native profile, not all compile
options or permutations. Each assertion has a discoverable NUnit owner and
source, command, expected-result, helper and execution hashes. Historical owners
are linked: adding these counts to the old 13,743 cases would double-count
overlapping coverage.

The separate manual ledger (`tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json`)
mapped **4,626 qualified original assertions to 9,252 named executions** across
130 source/owner entries. Most owners exercise both WAL/NORMAL and WAL/FULL;
the two deserialize assertions retain their in-memory image contract. Native
original commands and goldens remain independently checked, with explicit
source-only provenance for the unavailable legacy generator and JNI programs.
The ledger preserves actual SQL, full original populations, typed rows,
callbacks, effects and work invariants when native instrumentation, legacy
settings or physical representations require a managed equivalent.

The completed mixed-source review adds 478 original identities / 956 WAL
executions. Its 20 source reviews also record 201 later-task routes and 723
scope-exclusion identities; those review counts add no execution or skip credit.
The final three cost-plan equivalents preserve branch-specific covering reads,
bounded index work, NULL/range/affinity boundaries and deduplication instead of
changing real query diagnostics to match native plan text. Detailed source and
validation receipts follow chronologically below.

The [reconciliation ledger](../../tests/PumaDB.SqliteParityTests/UpstreamM19/reconciliation.json)
resolves 103 historical missing-owner references: 102 executing replacement
owners and one named legacy-JSON exclusion. It records 33 changed owned files,
1,717 existing spans, the added/recovered files, 188 inherited named skips and
six existing WAL owners. The [359 policy reviews](../../tests/PumaDB.SqliteParityTests/UpstreamM19/scope-reviews.json)
revoke blanket filename exclusions and route mixed files by retained contract.
Those routing reviews add **zero** passing or excluded assertions.
The separate whole-source guard ledger now contains **22 boundaries**: 19
compile-disabled profiles, two batch-atomic build/device guards, and the inactive
`alias.test` proposal. The batch-atomic reviews hash both the C runtime probe and
Unix/F2FS device-flag implementation; they are not mislabeled as Tcl compile
checks. Guard validation 850 and its subsequent `--check` add no passing or
skipped assertions.

## Defects found and corrected

C138 continues the original WHERE review. The 24 `whereD` counter cases exposed
unnecessary table fetches: all OR arms shared the entire predicate's demanded
columns. Each safe single-table arm now retains its own demanded columns and
evaluates its residual before rowid deduplication, following `wherecode.c`.
Correlated/callback/window/mutation paths retain their conservative fallback.
Focused1702 reproduced 22 failures; focused1708 passed 518 OR/WHERE controls.
An initial cost change regressed two broad covering scans in focused1706; pricing
branch filtering and deduplication restored those plans before acceptance.

Original `where-25.*` found dangling-index discrepancies. Matching corrupt
rowid index entries now raise the native primary CORRUPT error during DELETE
and UPSERT. WITHOUT ROWID secondary reads skip missing primary rows, as native
`OP_NotFound` does; conflicting UPSERT retains its distinct native corruption
message. Original six-case schedules pass under both WAL policies (focused1712).
`where-30.1` reuses the existing CTE materialization owner, preserving its exact
native SCAN golden and SQL. Empty, 36-, 128- and 1,024-row checks pass (1715).

The complete `where.test` and `whereD.test` sources qualify in 1720 and 1717:
234 and 37 retained assertions, with 88 and 24 explicit representation
exclusions. Plan-pattern assertions still run independently on both engines;
only internal EQP identifiers and estimates are normalized.

The complete `where8.test` adds 2,024 retained assertions and 27 explicit
counter/tie-order exclusions (qualification1736). All 2,051 native assertions
pass, including 1,005 original SELECTs across five index configurations and
their 1,005 comparisons. Typed whole-row multisets preserve more information
than the original helper's flattened-cell `lsort`; labels, types, duplicates,
REAL bits and counters remain exact. No generated queries were sampled.

Its 54 named WAL work owners first failed ten cases (focused1727). The planner
considered only the first OR group, hiding usable indexes on inner join inputs.
It now visits every conjunctive OR group, as `whereLoopAddOr` does. A shared
resolved-subquery dependency proof also admits safe correlated scalar index
keys, following `whereexpr.c:exprSelectUsage`; those keys remain execution
dependent. Original scans fall from 10/20/40/110 visits to 0/0/10/10 where
appropriate, including 4,096-row growth controls. Focused1734 passes 338 tests,
covering aliases, self-correlation, outer joins, nested scopes, aggregate filters,
bindings, reset and rollback. The exact lookaside-disable call in `where8-5.1`
has a tested, source/case/occurrence-limited adapter; it fabricates no arena
statistics. The remaining-source receipt (`artifacts/m19-implementation/remaining1738.json`)
lists eight known sources, plus the still-open mixed branches and large lanes.

C94 corrects the singleton join-order proof exposed by full parity 1100:
that run passed 108,455 tests, skipped 583 and failed 319 source owners because
96 original `tkt-4dd95f6943` assertions returned rows in the wrong order.
Unqualified columns are now resolved to their actual source before the planner
uses a singleton guarantee. Focused tests fail in 1102 and pass all 60 in 1103;
original replay 1104 passes all 319 native and managed ticket assertions.
That correction supersedes C93 correctness, while its timing receipts remain
historical observations.

Complete `rowvalue5.test` now qualifies all 15 assertions in 1114. The test-only
Tcl module invokes the original xConnect/xBestIndex/xFilter callbacks. Managed
planning splits tuple equality into independently owned terms, exposes safe
inclusive first-field tuple bounds and uses paired, deduplicated query-backed
IN inputs without inventing Cartesian tuples. Partial constraints and all-at-once
column sets retain the full tuple residual. The query-key set observes the
memory budget and spills; all-at-once API argument collections still own their
materialized arrays. Correlated subqueries keep the existing residual path.
Controls retain NULLs, rebinding, empty inputs, early reset, spill reporting,
rollback and cursor cleanup (98 passes in 1113).

The original `nulls1` invalid declaration cases now reject explicit NULL
placement in index, PRIMARY KEY, UNIQUE and UPSERT targets, including stored
trigger steps. Validation follows SQLite build.c/insert.c/trigger.c and leaves
trigger names/functions unresolved until execution. Preparation errors preserve
schema, rows and counters. Tests 1120 capture the old error mismatch; 1121 passes
all 101 adapter/tuple/declaration controls. Original replay 1122 improves nulls1
to 112/119: remaining order ties and index-order work are still open.

All eleven `rowvaluevtab` assertions have separate native-original and managed
work owners in 1127 (24 focused tests pass). Both occurrences of 1.3/1.3f and
all 10,009 backing rows survive. Native still checks actual VFilter p4 text;
managed controls inspect real plan strings, bound filter arguments and backing
cursor visits, including tuple BETWEEN's two prefix bounds and residual tails.
Typed results, parameter rebinding, mutation and rollback run under both WAL
policies. No managed VFilter opcode is fabricated, and the original rejected
Tcl receipts remain available. This is a complete manual source owner, like
`indexexpr3`, rather than a claimed passing original-Tcl replay.

Engine 1124 passes 4,283 tests with 12 platform skips; build 1123 has no warnings
or errors. Freeze 1125 records C94, with affected/common performance validation
in progress. M19.3/.4 remain open for the listed mixed/helper, optimizer and
large-workload populations.

C93 admits complete cost, join2 and unionall in 1090 and window1 in 1099:
495 original assertions, 491 retained and four reviewed architecture boundaries.
Simple LEFT-view columns now flatten into physical probes while the view's
filter remains inside ON. Private aliases preserve self-view resolution and
diagnostics; expression/constant projections keep their NULL-extension owner.
The original work control fails in 1070 and passes with all 146 selected
join controls in 1072. A distinct outer ordering prefix can now be completed
by an indexed inner loop, using the same proof for costing and execution.
Eight initial ordering failures are recorded in 1077; 1079 passes all 136
ordering/join controls, and engine 1081 passes 4,283 with 12 platform skips.

The original join2 VM-work bound has two independent WAL owners: native still
must execute at most 2,000 instructions, while managed work requires no
automatic index and at most the complete 100-row outer scan. Window1 and
unionall's two incidental outer-order assertions retain exact native goldens,
typed multisets and explicit ORDER BY/NULL/duplicate/reset/rollback controls.
Window1-71.0 originally accepts any rejection message. Its separate owner pins
native's secondary vector-width diagnostic and managed's aggregate-owner
diagnostic, requires SQLITE_ERROR during preparation and unchanged state, and
tests valid window companions. All three focused contract checks pass in 1098.
No production SQL-message special case was introduced.

Admission 1089 passes 35 positive/negative controls. The six window sort-count
assertions preserve their original helper's exact count, both generated graph
commands and the preceding EXPLAIN SQL. Reviewed EQP regex assertions still
check their original access patterns independently; random duplicate expression
labels in unionall-4.3 retain every value and their original raw names.
Build 1086 passes and 1087 freezes C93. Affected/common measurements 1088/1091
and the 1092/1094 join supplements record execution gains and added planning
cost separately; the transfer repeat 1095 preserves the original alert.

C92 preserves private nested-FROM references after NATURAL/USING hides duplicate
public names. Repeated qualifiers exported by a nested join now receive the same
private-alias treatment as repeated direct inputs. NATURAL joins ignore virtual
hidden arguments on either side while retaining generated columns. Tests 1044
and 1047 retain the two-stage failure; 1048 passes 109 focused controls and
engine 1049 passes 4,283 with 12 platform skips. Original unionall improves to
44/45 in 1053; its remaining incidental traversal order is still open.

Complete insert2 and update now qualify in 1046/1056: 172 original assertions,
160 retained and 12 explicit contract exclusions. Eleven legacy count_changes
assertions have 22 WAL owners replaying every original SQL call in their
expanded prefixes against original native, default native and managed engines.
The separate update-21.12 owner retains the exact native graph and actual
managed window lookup work: one 2,048-row automatic index for 256 targets,
bounded scan visits, exact rows/counters, reset and rollback. Receipt 1050
shows the missing UPDATE subquery diagnostic; 1051 passes all 54 selected
controls after reporting its actual owned SET/WHERE plans.

Fractional estimated output now survives join-path multiplication, following
wherePathSolver's signed LogEst output. Rowid seeks apply residual filtering
when costing joins; their ordinary point path stays separate. Four new native
controls fail in 1055 and pass in 1057 (107 focused checks). Complete where3
qualifies all 105 assertions in 1061, preserving both original commuted program
comparisons through the exact explain_no_trace helper boundary. Admission 1060
passes 34 negative/positive controls. The full-source optimizer replay 1058
improves cost to 41/42; the other incomplete sources remain open. Engine 1062
passes 4,283 with 12 platform skips; build 1063 passes and 1064 freezes C92.

C88–C90 correct failed/same-integer binding invalidation and avoid repeated
partial-order proofs. Rejected oversized TEXT/BLOB binding now clears the old
partial-index proof, and identical integer rebinding preserves a compiled plan.
The block sorter reuses its allocation across prefix groups; resident full sorts
retain the faster table-scan plan. Multi-index OR now considers every searchable
leaf, retaining overlap/NULL deduplication and unindexable-arm fallback. Focused
1010 passes 120 tests; engine 1014 passes 4,283 with 12 platform skips.

The reviewed optimizer-mask bridge now executes the real supported managed
all-off/single-on controls for join2, window1, unionall, where3, selectB and
transitive1. It does not claim unmapped private native flags. Adapter 1012 passes
92 tests. Complete transitive1 (50 assertions) and selectB (170) qualify in
1013/1023. The latter preserves each engine's two exact opcode-list observations
and SQL hashes; it does not claim that generic coroutine opcodes prove native
flattening work. The 32 admission contract checks pass in 1022. Qualification
receipts now refuse overwrites; 1013's first overwritten rejection has an
explicitly labelled reconstructed record, separate from original execution data.

C91 window work is under validation. Original window1 improves from 337/348 in
1013 to 345/348 in 1027 and 347/348 in 1036. Corrected RANGE arithmetic retains SQLite's cursor-side
offset, inclusive unshifted comparison and REAL offset type; large positive and
negative integers, 2^53 boundaries, overflow, text/NULL/BLOB peers and both
sort directions have independent native controls. Window partition/ORDER BY
aggregates now classify their owning SELECT; explicit nested COLLATE reaches
result ordering without inheriting an implicit function-argument collation.
New focused tests show 28 failures before and 134 window passes after (1025/1026).
Engine 1028 passes 4,283 with 12 platform skips. Window1 still has one open
traversal-order assertion; no incomplete source is admitted. UPDATE FROM now
uses the existing window pipeline, buffering assignments before mutation as in
update.c's SRT_Table/SRT_Upfrom paths. Ordinary targets deduplicate identities;
views and virtual tables preserve every input. Focused 1035 passes 258 checks,
including shadowed rowid names, WITHOUT ROWID, small-budget spills, triggers,
RETURNING, rollback and RTREE. Compound ORDER BY failure handling now validates
nested source names before reporting an unmatched ordering term. Build 1037
passes, and 1038 freezes C91 for full parity and performance qualification.

Full Release parity 1039 passes **107,926 tests / 567 named skips / zero
failures** in 10m58s. C91's affected and common performance checkpoints
1041/1042 have no repeated >10% alert; their subset counts, residual ratios
and smaller timing watches are retained in the performance record. The new
legacy mutation owners pass all 40 selected mutation/delete controls in 1044;
that same run records two failing nested NATURAL JOIN controls for the next fix.



C87's planner qualification adds all seven original `eqp2` assertions in
983/984 and revalidates all 39 `orderby5` assertions. Directly bound integer
zero/one now receive SQLite's residual-selectivity estimate, with typed
reprepare dependencies, QPSG and unary-parameter boundaries. Built-in
`likely`/`unlikely`/`likelihood` terms now expose their real index constraints
and SQLite-quantized probability; application replacements remain callbacks.
Range estimates retain the closed-range 1/64 rule and small-population floor.
Partial ORDER BY prefixes can select the existing bounded block sorter,
including its real spill, reset, rollback and LIMIT behavior. Diagnostics
report the actual number of remaining sort terms.

Receipt 969 records 26 new failing controls; 972 passes 184 focused checks.
Partial-order receipt 974 records 16 access failures. Receipt 975 also retains
eight rejected supplemental LIMIT assumptions: SQLite itself chooses a full
top-K sort for the one-of-three prefix, while choosing block sorting for the
two-of-three prefix. Corrected 976 passes 116 tests. Full parity 980 reports
**107,531 passes / 40 failures / 567 named skips**. Those failures identify two
interactions: an equal-cost full scan displacing a bounded partial-index seek,
and a selective hint making table-scan-plus-sort cheaper than a noncovering
ordered scan. Whole-file qualification exposes the latter as 39 named failures,
although its underlying original failure is `orderby5-2.1b`. Both are corrected;
981 retains three isolated failures and five controls, and 982 passes all
**168 focused controls**. This is not a claim that the failed full run passed.
C87's final engine run 985 passes **4,283 tests / 12 platform skips / zero
failures**; solution build 986 has zero warnings/errors and all 31 Python
admission controls pass. Its performance receipts 988–995 remain separate:
supplemental repeated binding and full partial sorting expose regressions,
so C87 is not performance-qualified. Receipt 994 is a rejected invocation
with invalid family names and contributes no measurements.

The next binding controls in 996 fail all eight cases: rebinding an identical
integer needlessly recompiles, and an oversized text/BLOB replacement clears
the parameter without expiring an old partial-index proof. The fixes follow
`sqlite3_bind_int64` and `vdbeUnbind` in `vdbeapi.c`. Block sorting now reuses
the sorter between groups, following `sqlite3VdbeSorterReset`, and stores only
the unsorted key suffix. Focused run 997 passes **104 tests**, including the
eight red controls, both WAL policies, typed rebindings, LIMIT/reset, mutation
rollback, small-budget spills and the original hint boundaries. Full engine
and paired performance qualification of this candidate remain pending.

The two `eqp2` raw-plan patterns have a narrow existing-format comparison
review for numeric node IDs/estimates. Both original positive access-order
patterns still pass independently; typed SQL and counters stay exact. The
separate binding tests exercise actual rows and bounded scan work in both WAL
modes. `cost.test` remains open at 39/42 for its OR and multi-loop plan gaps.


The complete C86 parity run **963** passes **107,513 tests / 567 named skips /
zero failures** in 11m06s. Engine run **962** passes **4,283 tests / 12 platform
skips / zero failures**. Solution build **964** has zero warnings or errors.
These totals describe the admitted and existing suites, not completion of the
remaining M19.3/.4 source and helper gaps.

Complete `alter2.test`, `alter3.test` and `alterqf.test` qualify in 960/961:
**119 native goldens, 88 retained assertions and 31 reviewed exclusions**.
Twenty original boundary assertions have **40 independent WAL owners**.
The original native legacy-header fixtures require their original main-file
setup: the initial WAL injection hid raw header edits and made SQLite itself
fail. Receipt 920 preserves those rejected observations; the corrected oracle
923 passes all 105 `alter2`/`alter3` native assertions. Managed connections
remain modern format-4 WAL files. The test-only helper performs real schema
cookie changes, checkpoints, header reads and connection reopening; it never
fabricates a legacy format. Unknown helper operations fail closed. The specific
non-SQL `alter2-6.1` reopen has an exact-body/owner/helper-receipt admission rule
and negative controls; 951 passes all **31 Python admission controls**.

The native `alter3-9.*` cases expose invalid rejection of generated NOT NULL
columns and incorrect ALTER constraint error codes/messages. Following
`alter.c`, generated values are validated row by row without a default-value
requirement. Actual CHECK/NOT NULL/type failures become the native generic
ALTER error, with ABORT semantics; ordinary ADD COLUMN retains its no-scan
path. Receipt 921 preserves **18 failures**, and 922 passes **116 focused
tests**. Main/TEMP/attached schemas, STRICT, savepoints, failure ordering,
counters and rollback are covered. Engine 928 passes **4,283 / 12 platform
skips / zero failures**. C85's paired results and the independently repeated
FTS timing anomaly are recorded in the performance document.

`alter2` then exposes missing column affinity on defaults read from short
records: numeric text stayed text in INTEGER columns, numeric defaults stayed
integers in TEXT columns, and trigger OLD values inherited those wrong types.
Following `update.c/sqlite3ColumnDefault`, only absent fields now receive
default affinity; existing stored values and STRICT ANY retain their types.
The common stored-field copy loop avoids the absent-field branch. Receipt 938
preserves **eight failures** across both WAL modes, STRICT/non-STRICT and both
table layouts; 939 passes **162 focused checks**. Full original default, BLOB,
index, view and trigger callback goldens now pass. Engine 944 passes all
**4,283 applicable tests** before the additional VACUUM correction.

Typed trace qualification catches two further issues that the Tcl goldens
alone do not expose. The bridge must fetch column labels after Step's possible
schema reprepare, including empty results. VACUUM must remove recreated
table/index SQL terminators, as native `vacuum.c` does through CREATE; views,
triggers and virtual definitions retain their copied SQL. Rare repairs are
applied during the existing image rebuild, including VACUUM INTO, without a
second catalog write. The unordered, discarded catalog SELECT in
`alter2-10.1` has a specific full-row multiset review; SQL text, root pages,
types, duplicates and counters remain exact. Receipts 954–957 also preserve
rejected supplemental assumptions about malformed trailing whitespace in
stored view/source SQL; corrected valid-terminator checks pass in 959.

`alterqf` retains its public CREATE/rename behavior using five reviewed
standard string literals. Eleven private quote-repair calls remain excluded.
The TEMP-trigger target has an explicit schema-text contract: SQLite retains
an unqualified ON spelling with an internal resolved target, while PumaDB
persists `ON "main"."x1"` to retain that binding across catalog reload. Named
owners assert both complete schema strings and real TEMP shadowing, CHECK,
partial/expression index, mutation and rollback behavior. No production
trigger behavior is replaced with a diagnostic imitation. Failed provenance
and invalid supplemental INDEXED BY assumptions remain in 946/947; the corrected
owners and provenance checks pass in 949. M19.3/.4 remain open for the other
sources and optimization/helper gaps.

Complete `index9.test` is admitted in 912/913: **four retained setup assertions
and 19 exact-opcode exclusions**, each with two independent WAL work owners.
All **23 original native goldens** pass. The managed planner previously ignored
bound values when proving partial-index membership. Following
`expr.c/exprCompareVariable`, it now registers a reprepare dependency and compares
simple literal values without applying column affinity or converting numeric
text. QPSG retains binding-independent planning. EXPLAIN now propagates the
inner program's binding sensitivity instead of losing the reprepare flag.
The owners preserve the original empty fixtures, SQL, OpenRead root-name
goldens and Tcl types, including out-of-range bignums bound as text; populated
companions cover reset, cleared bindings, signed boundaries, numeric/text
distinctions, real index access and sort work. Receipt 905 preserves
**16 failing adaptive / 16 passing QPSG controls**. Receipt 908 passes **143**
focused tests. Receipt 910 preserves a test-only compilation error; 911 passes
**172** original/companion/bridge/provenance checks after correcting its value
conversion and source-span boundaries. Complete engine validation 914 passes
**4,283 / 12 platform skips / zero failures**.

Complete `autoindex1.test` is admitted in 906/907: **28 retained assertions
and 11 reviewed exclusions**, all **39 native goldens** passing. Ten exclusions
have 20 independent WAL owners for original loop/build counters and exact
native graphs; the remaining one observes SQLite's process-global native log
callback. Managed counters deliberately count every visited/built row, while
the original native counters use N−1 conventions. The owners assert both
expectations explicitly, preserve unchanged SQL and verify real automatic
construction, correlated reuse, derived range accesses, reset and populated
results. The complete source retains its 4,096-row ten-way join and mutation
callback fixture. Validation 900 passes **124** focused owners/bridge controls.
Receipt 901/902 correctly rejects unreviewed accompanying EQP display text;
906 preserves every original regex invariant with the explicit display review.

The mixed `dbdata`/`dbpage`/`stat` review adds **16 original assertions / 32
WAL owners**. These retain ordinary SQL, original small-page fixtures, random
payload lengths, VACUUM, ATTACH, stored counters and integrity independently
of the optional native inspection modules. They do not close the remaining
module-dependent assertions. The original `stat-9.1` reveals incorrect DROP
handling for an unknown schema: SQLite resolves this as an absent object,
including IF EXISTS. Managed lookup now follows `sqlite3LocateTable` and
`sqlite3DropTable`; it no longer reports a schema lookup error or protects a
nonexistent `nosuchdb.sqlite_schema`. Receipt 884 preserves four failing
original/supplemental owners; 885 passes all **123** focused checks.

The `autoindex1` review exposes another real planner gap: repeated correlated
queries over a physical table could not build a reusable equality index.
Preparation now carries the estimated outer invocation count, applies SQLite's
bounded loop-cost estimate and physical N-log-N setup cost, and reuses the
existing execution-owned automatic index. Single probes, NOT INDEXED, explicit
index hints, selected declared indexes and extremum shortcuts remain controls.
The direct aggregate scan must also reject an automatic path so it cannot
silently bypass the chosen index. Eighteen new owners exercise scalar,
aggregate, IN and EXISTS queries, rebound parameters, two interleaved readers,
NULL/missing keys, reset, rollback, retained values and actual spill under
1 KiB versus 2 MiB budgets. The physical input is built once per execution.
Receipt 889 preserves the initial 18 failures, including four incorrect native
EXISTS plan-spelling expectations; 890 isolates the aggregate bypass. Receipt
891 passes **191** focused checks. Complete engine validation 892 passes
**4,283 / 12 platform skips / zero failures**. Full parity 893 passes
**107,231 / 506 named skips / zero failures** in 10m54s. The complete solution
build 895 has zero warnings/errors; C83 is frozen in 896 for separate paired
performance qualification.

Complete `autoindex3.test` is admitted in 868/869: **seven retained originals
and two reviewed graph-display exclusions**; all nine original native goldens
pass. The five original AUTO/no-AUTO patterns pass independently on both engines.
The raw numeric plan IDs/cost estimates use the existing narrowly scoped EQP
comparison profile. Admission correctly rejected 865 before that explicit review;
867 was canceled before completion because qualification was still unresolved.
Neither receipt is passing evidence.

The six failing range/skip-scan controls in 853 exposed a planner defect:
`PlanAccess` never considered an automatic equality tree when a range or
skip-scan index already existed. SQLite `whereLoopFindLesser` permits that
competition and reserves unconditional precedence for a normal declared equality
index. The managed planner now preserves the selected declared access as a
fallback, builds a complete automatic input, and compares build/probe work with
the number of outer probes. The new alternative uses SQLite's 20-row fanout
estimate and N-log-N build cost, normalized to the existing table-scan scale;
existing indexless/derived candidate estimates remain unchanged. Singleton
probes, explicit index hints and declared equality indexes retain their paths.
A mistaken supplemental assumption that INDEXED BY forbids an automatic index
on *another* table was rejected in 855 using both actual native and managed
plans; the corrected control pins the intended table with CROSS JOIN.

The independent `autoindex3-310` owner then exposed a second defect: recursive
JOIN arms bypassed ordinary join ordering, and the current queue row could be
indexed as if it were a completed CTE. The first fix removed 127 pointless
one-row automatic builds but still left **540,893 full-scan observations** in
860/861. Each recursive self-reference is now explicitly identified, estimated
as the single current row, and its recursive arm goes through normal join
planning. This follows `select.c`'s `isRecursive` distinction and `wherecode.c`'s
single-row pseudo-cursor. The owner now proves actual `children → x1(pid,rx)`
access, zero automatic builds and fewer than 1,024 scan observations with the
original nonselective statistics, cycles and 2,000 disconnected rows. Ordinary
consumers of a completed recursive CTE still build their automatic index once.

Validation 863 passes **85 focused owners/controls**, including both WAL modes,
NULL/IS, integer/text/BLOB keys, BINARY/NOCASE, retained payloads, 1 KiB spill and
2 MiB memory budgets, rebound parameters, reset and rollback. Complete engine
validation 864 passes **4,283 / 12 platform skips / zero failures**. The two
manual graph owners retain exact original native plans and SQL; no Bloom or
expanded recursive diagnostic nodes are fabricated. Full parity 870 passes **107,109 / 495 named skips / zero failures** in
10m57s on this production engine. The additional WITHOUT ROWID review in 871
passes both WAL modes: its full input already uses `SourceIterator` because
`PrepareAccessColumns` does not apply rowid projection to this table layout.
No speculative storage-path change was made.

Complete `autoindex4.test` is admitted in 874/875: **42 retained originals and
11 reviewed exclusions**, with all **53 original native goldens** passing.
One exclusion preserves the exact native ORDER BY +b golden while the managed
owner checks b order and the multiset inside each unspecified y tie. The other
ten invoke SQLite's private all-bits optimization-disable mask. The native owner
executes that actual mask; the managed owner explicitly disables its supported
rewrites and verifies the original SQL, NULL extension, typed duplicate rows,
stored tables, counters, integrity and reenable behavior. The bridge applies
that subset only inside the ten named excluded assertions; it does not claim
native all-bits equivalence. All ten original loop parameterizations remain.
Validation 873 passes **65 focused controls/owners**. These test-only additions
do not alter the engine validated by 870.

Complete `colname.test` is admitted in 845/846: **47 retained assertions and
20 reviewed legacy-label exclusions**, all **67 original native goldens**
passing. Its 40 independent WAL owners replay the complete original SQL
prefix, including CREATE VIEW under each original setting; default-native and
managed metadata/results, reset, stored schema, counters and integrity agree.
Receipt 841 correctly rejects the first review because `colname-5.1` retained
incidental legacy sqlite_schema labels; that original row/metadata assertion
now has its own equivalent. Receipt 844 passes all **75** naming/ledger checks.

`colname-9.410` exposes RAISE error ordering: name/function resolution must
visit the message before `expr.c` checks trigger context. The corrected
semantic pass preserves that order and never invokes the message callback
during invalid preparation. Native CTAS reports this at Prepare; the existing
managed ControlCommand binds its input at Step, before catalog/row publication.
Tests explicitly retain that API-phase difference and trigger statement rollback.
Receipt 836 preserves a test compilation failure; 837 has **28 failures / ten
passes**, including the corrected CTAS phase assumption. Receipt 839 passes
all **235** naming, RAISE, join, bridge and provenance controls.

Engine 831 exposes a real intermittent WAL publication race, with **4,272
passes / one failure / 12 platform skips**. A writer can be between the two
WAL-index header copies without performing recovery. Following
`wal.c/walTryBeginRead`, managed readers now probe the RECOVER byte, retry
ordinary publication with bounded backoff, and preserve BUSY_RECOVERY when
recovery actually owns that byte. I/O errors remain errors; 100 unsuccessful
protocol retries return SQLITE_PROTOCOL. No busy callback is substituted for
this protocol. Deterministic receipt 834 has **eight failures / two passes**;
835 passes **50** WAL/read-only/fault/native-process concurrency controls.
Full engine 842 passes **4,283 tests / 12 platform skips**.

Complete `selectA.test` and `join5.test` are admitted in 832/833: **277 retained
assertions / five exact-graph exclusions**, all **282 native goldens** passing.
Ten independent WAL owners preserve the native graphs, both original
50,000-row join fixtures, bound searches, OR duplicate suppression, LEFT/CROSS
join behavior, NULL extension, reset and rollback. The UNION owner retains
the original four-row result and callback count. `StreamCompound` sorts each
complete arm and then merges; partial-key sorting remains an optimization
target. Four additional companions exercise owned text/BLOB/NULL values,
LIMIT/OFFSET, 1 KiB versus 2 MiB budgets, actual spill, reset and rollback.
Receipt 827 catches two incorrect one-sort expectations; 828 passes **107**
focused controls after matching the actual two-arm sorting work. Receipt 830
rejects unreviewed adaptation routing; fresh 832/833 qualifies both sources.

Rare USING-ambiguity construction is now a separate helper, keeping temporary
merge state out of ordinary name-resolution loops. The C80 preparation and
protected UPDATE warnings remain in the performance record pending the next
paired comparison. The above additions do not close M19.3/.4's remaining
optimizer/helper, mixed-source and large-workload gaps.

Complete `select1.test` is admitted in 818/819: **181 retained assertions and
17 reviewed legacy metadata-setting exclusions**, all **198 native goldens**
passing. The 34 independent WAL equivalents preserve original typed results
and labels, supported default labels, reset and counters. The one standalone
reset to default naming has exact SQL, preceding/following assertion anchors,
no-row and counter checks; 30 admission controls pass in 804. It cannot hide
other setup SQL or a failed execution.

The newly reached `select1-20.10` exposes a qualified USING-name defect.
`resolve.c/lookupName` merges matches even when repeated aliases/table names
match a qualifier. PumaDB now retains the relevant source join kinds and
merges only the sources matching that qualifier and schema. INNER/LEFT keep
the left match, RIGHT selects the right, and FULL coalesces them. Real
ambiguity remains an error. Receipt 812 has **26 red controls**; 813 passes
64, while 814 catches two longer-chain over-merges in the initial pilot.
The corrected source-specific proof passes **118** controls in 816; the
failed pilot and compilation receipt 815 are preserved.

The Tcl bridge now follows `tclsqlite.c/dbEvalRowInfo` for empty results and
step errors: it publishes actual column metadata once per statement, without
inventing rows or invoking a row callback. Callback changes to array metadata
remain owned by the caller. Receipt 817 passes **145** naming, join, bridge
and ledger checks, including empty/multiple result sets, callback ownership,
step/prepare errors and all original row shapes. Engine 820 passes
**4,273 tests / 12 platform skips**. Complete parity 821 passes **106,650
tests / 468 documented skips / zero failures** in 10m49s, including the
previously failing membership-plan owners and all new metadata/join checks.

Join-loop selection now includes the cost of an unsatisfied ORDER BY, following
`where.c/wherePathSolver` and `whereSortingCost`. The bounded search retains
whether a singleton prefix can still establish order, and separates accumulated
loop cost from its sort charge. Candidate reuse also distinguishes that order
requirement. The existing executor independently proves final order.
Eight controls fail in 789: an unnecessary full join sort hides intervening
DELETEs from live readers. Receipt 790 passes all **102** mutation/reentrancy/
index controls; 791 passes **4,273 engine tests / 12 platform skips**, and 794
passes **181** ordering controls. Original `delete-9.2` through `9.5` now pass
in 792. Other optimizer invariants and legacy fixture failures remain recorded;
none of the nineteen sources in that replay qualifies as complete yet.
C79 is frozen in 796 after a clean solution build.

Complete `delete.test` is admitted in 801/802: **58 retained assertions and
nine individually reviewed legacy-counter exclusions**, all **67 native
goldens** passing. The 18 independent WAL owners replay all **6,785 expanded
SQL calls** through their applicable original endpoints, preserving the complete
200/3,000-row fixtures, original legacy count goldens, modern typed results,
errors, exact counters, table contents and integrity. Receipt 800 passes all
19 owner/provenance checks. Only the excluded `count_changes` setting/result
contract differs; its SQL mutations remain executed in the source bridge.

Denied writable main-file opens now retry read-only for access/permission
failures, following `os_unix.c/unixOpen` and `os_win.c/winOpen`. The VFS remains
strict; the pager records actual read-only access and rejects writes before
mutation. Unrelated open/I/O failures are not retried. Four native-first
NORMAL/FULL and ordinary/URI controls fail in 774; 775 passes **29** focused
tests, including preserved main-file bytes, rejected no-match DELETEs, writable
TEMP/attached schemas and negative injected I/O controls. Cross-platform
execution remains reserved for M19.14; this validation is local macOS.

Full engine 778 passes **4,273 / 12 platform skips**. Original replay 776
then finds a DDL-specific read-only message mismatch; the pager now uses
SQLite's standard message, and 779 again passes all 29 focused tests.
Complete `temptable.test` is admitted in 780/781: **62 original assertions,
no exclusions**. The reviewed fixture cleanup removes WAL sidecars only after
these sources explicitly close and delete their main file; upstream's
DELETE-mode reset otherwise leaves a read-only `-shm` behind. Native `delete`
now passes all 67 goldens; its managed legacy-counter and live-read cases
remain open, with the failed 776 receipt preserved.

Nine independent assertions from mixed optional sources now have **18 WAL
owners**: all six ordinary `closure01` recursive-CTE comparisons with the
complete 4,096-row tree, its standalone `7.1` table fixture, `intarray-1.0`
with all 999 autocommit inserts and copied rows, and `dbpage-100` with all
100 variable-length payloads and original integrity golden. Receipt 775
passes their exact native goldens, typed results and extra integrity/counter
controls. The optional-module remainder of each source is still separately
reviewed; these owners do not claim whole-file completion. The early SQLLOG
guard is also reviewed in 760, bringing source boundaries to **20**, with
zero added passing or excluded assertions.

Default index cardinalities now follow `build.c/sqlite3DefaultRowEst`: an
unanalyzed equality prefix estimates 10, 9, 8, 7, 6, then 5 matches, instead of
dividing a million-row table guess by ten per column. Actual STAT1 estimates,
unique full keys and partial-index population estimates remain separate.
This removes table scans for small IN inputs. Two controls fail in 746; 749
passes 124 focused checks and 751 passes **4,273 engine tests / 12 skips**.
Full parity 753 has **106,252 passes / 442 skips / two failures**, both in the
old `in3-4.4` scan-and-probe expectation. Its updated owner now requires the
actual covering search and one deduplicated RHS store, matching native SQLite;
all original goldens, duplicates, visit bounds and resets remain required.
Receipt 756 passes all **131** focused and ledger checks. Clean build 757 and
freeze 758 preserve C77; the full-suite receipt is retained as failed, not
rewritten. Replaying eighteen remaining optimizer sources in 752 closes none;
their unresolved invariants remain open.

Compound filtering/counting follows `select.c/pushDownWhereTerms` and
`countOfViewOptimization`. Compatible key restrictions can cross an unrelated
literal output column; pure, uncorrelated IN sources retain one shared RHS
owner. Unsafe callbacks, correlation, LIMIT, DISTINCT and materialization
boundaries remain protected. Simple UNION ALL counts sum B-tree cell counts
without decoding rows or unused projections. Ten new controls fail in 728;
731 passes 142 focused controls and 732 passes 470 engine query controls.
Full engine 738 passes **4,273 / 12 platform skips**.

Complete `pushdown.test` is admitted in 736: **23 retained / five reviewed
graph exclusions**, all **28 original native goldens** passing. Ten independent
WAL owners preserve each native graph and the exact original SQL/fixture,
requiring complete composite key searches, a shared three-row membership
input, or real page counts. Populated/reset/rollback companions are separate
from the original empty membership fixture. Receipt 735 correctly catches a
stale admission hash and six overly strict new scan expectations that omitted
the three-row RHS; 737 passes all 25 owner/ledger controls after fresh admission.
C76 is frozen in 740; targeted and broad performance are recorded separately.

The grouped-order fix follows `select.c/orderByGrp`: only a complete matching
GROUP BY/ORDER BY list can reuse grouping order, and an index must separately
prove its physical order. Hash-group output and spill merging retain requested
directions without changing group equality. Original `indexexpr2` sorter
failures pass; 28 dedicated NORMAL/FULL controls exercise indexed/table input,
512 groups, NULLs, NOCASE, mixed directions, LIMIT, reset, empty/rebound input,
and disabling/re-enabling the optimization. Receipt 698 passes 161 focused
checks; 699 passes **4,273 engine tests / 12 platform skips**. C74 is frozen in
704 and measured in 706/707, with no repeated >10% affected/common flags.

Complete `indexexpr2.test` is admitted in 711: **123 retained assertions / four
reviewed exclusions**, all **127 native goldens** passing. Three native opcode
assertions have independent owners preserving the exact six-column table and
three indexes, native opened-root goldens, actual managed WAL page writes,
mutations, counters, rollback and integrity. The fourth tests only the optional
explain module. Complete `indexexpr3.test` has **13 manual originals / 26 WAL
executions**: every native opcode/plan golden remains a native assertion, and
managed owners check original typed builtin results, covering access, observable
extraction callback counts, subtype boundaries, bound values, errors and reset.
The bare-column/SUM query permits PumaDB's valid covering plan beyond SQLite's
plan shape. Receipt 709 passes all 32 new index-work executions; 712 passes 63
owner, grouped-order and ledger checks. The original failed Tcl receipts remain
preserved and are not admitted as passes.

Predicate scheduling follows `wherecode.c`'s index-covered, ordinary and
correlated-term passes. Pure index prefixes reject entries before table lookup;
callbacks retain the existing owned/live-row machinery and run in their proven
class order. Scalar subqueries and EXISTS follow ordinary restrictions; IN
membership retains its access-loop timing. Receipt 713 has four red controls;
714/715 pass 166, while 716 exposes an overbroad IN reordering. The narrowed
rule passes all **174** controls in 717, including recursive updates/deletes,
REAL/NULL values, callback multiplicity, OR boundaries and resets. Full engine
718 passes **4,273 / 12 platform skips**; full parity 719 passes **106,207 /
437 named skips**, zero failures. Build 720 is warning/error free; freeze 721
records C75. Its affected/common measurements and preparation-repeat warning
are retained in the performance record.

Six further source guards are reviewed in 727: both cursor-hint scripts, both
scan-status scripts and both UPDATE/DELETE LIMIT scripts require compile
options absent from every frozen native profile. In `wherelimit`, the complete
assertion block is inside the positive guard, with only an uncalled helper
definition outside it. These hash-checked reviews add no passing or skipped
assertions. The other mixed optional/legacy sources still require branch review.

The current update-dependency fix follows `update.c/indexColumnIsBeingUpdated`
and `indexWhereClauseMightChange`. Schema-owned syntax dependencies include
expression inputs, partial predicates, generated-column dependencies and row
identity. Unaffected indexes skip key callbacks and unique probes; syntactically
assigned keys still evaluate even when their values do not change. Six new
native/managed controls fail in 685 (an unrelated UPDATE invokes 12 managed
callbacks instead of zero); 688 passes all **194** selected dependency, stored
expression, WAL-publication, reentrant and mutation-work controls. The controls
include ordinary/point updates, generated columns, partial and unique indexes,
rowid changes, reset, rollback and index drop/recreation. Receipt 689 passes all
4,273 engine tests with 12 platform skips. C73's 73 update controls have no
repeated >10% elapsed increase. The default-tiering RTREE warning is isolated
in 710: C72→C73 untiered point/read/update changes stay within −0.5% to +2.8%,
with unchanged allocation. All ratios and older watches remain in the
performance record.

Pure date functions now preserve `sqlite3NotPureFunc`'s active function and
schema context in their runtime errors. The restriction is restored after
failure, and malformed deterministic dates still return NULL. Receipt 639
retains 122 red cases; 646/647 pass all 122 under both WAL policies, including
partial/expression indexes, CHECK, virtual/stored generated columns, both
`timediff` arguments, reset, rollback and subsequent ordinary date evaluation.
The error state shares the previous flag storage instead of enlarging every
date value. C69 is frozen after a clean full-solution build (650/651).

Complete `whereN.test` is admitted in 649: its original empty fixture and
statistics remain unchanged. The native exact coroutine graph has one reviewed
architecture exclusion, owned by two WAL equivalents. Both require the same
three named index searches and sorter, and add separate sparse/dense/empty/
rebound populations with typed rows, real work limits, reset, rollback, counters
and integrity. The optional large population in the original source is a
comment, not a workload claimed as executed. Receipt 645's metadata-generation
error and 646's missing-registration failures are retained; 647 passes all 125
selected controls. Admission 648 correctly refused an unregistered adaptation;
the explicit review and fresh replay 649 qualify the source.

Complete `indexexpr1.test` is admitted in 679: **111 retained assertions / five
reviewed exclusions**, with all **116 original native goldens** passing. Four
legacy literal assertions have independent WAL owners preserving all four
indexes and every intervening mutation; strict replacement literals use no-op
unary plus because SQLite's `sqlite3StringToId` interprets a bare quoted index
term as a column name. A fifth owner preserves the original grouped-input join
and native golden, comparing full typed multisets where the SQL promises no
outer order, plus explicit ordering and index/drop/recreate/rollback controls.
Receipts 660/662/664 retain failed strict-fixture attempts; 665/678 verify the
correct equivalent. No source SQL or golden was changed.

Stored expression-index reads follow `whereIsCoveringIndex` and
`sqlite3IndexedExprLookup`: matching expressions populate private execution
registers, including dependent join probes and compiled projections. Public
metadata and aggregate identities still use original expressions. Subtype
consumers retain their original inputs; numeric aggregates may consume stored
JSON values. Nullable outer inputs, grouping/windows, DISTINCT and mutation/OR
candidate residuals keep conservative table-backed paths. Receipt 656 found
mutation regressions, fixed and checked in 658. Expanded controls include
subtypes, callback counts, reprepare/rebinding, integer register arithmetic,
formatted top/partial sorts and OR arms. Receipt 673 passes 228 focused tests;
678 passes 83 source-owner/companion checks. Full engine 667 and 681 each pass
**4,273 tests / 12 platform skips**. C70/C71 performance exposes and corrects a
formatted-projection regression; preparation alerts and the prior non-covering
ordering regression remain tracked. The next candidate rejects impossible
expression-covering indexes using cached syntax dependencies before doing full
query comparison (680: 187 focused passes; 681: full engine passes).

Complete `orderby2.test` and `orderby5.test` are admitted in 635: all **50
original assertions pass, with no exclusions**. The original positive/negative
sort and index patterns still pass independently; only accompanying raw EQP
node IDs, estimates and diagnostic text have a reviewed comparison profile.
Following `wherePathSatisfiesOrderBy`, a fixed column can occur anywhere in an
order, and GROUP BY/DISTINCT require adjacent equal tuples rather than the
written key permutation. Collation and affinity must agree; IN and volatile
residuals retain conservative fallback. An inner ordered scan is usable after
a proven single-row physical outer prefix, including a nullable unique-key
negative control. Ordered non-covering scans receive their existing cost
discount without applying LIMIT's residual-column restriction to full results.

Receipt 628 preserves **32 failures / 22 passes** before these fixes. Receipt
629 passes 106 controls; 634 passes **227** expanded ordering, NULL, covering,
partial-index and join controls, including bound NULL/integer/text/empty results
and index-drop/recreate reprepare. Full engine 632 passes **4,273 / 12 platform
skips**. Replay 631 also confirms complete `aggorderby`, `distinct2`, `join`
and `select3`; `distinct` and `distinctagg` remain open with real planning and
native-program assertion gaps. Preflight 630 rejected a nonexistent groupby
source before executing tests; its failed selection receipt is retained.

Full parity 638 records **105,686 passes / two failures / 427 explicit skips**.
Both failures are obsolete imported diagnostic overrides for `tkt1514-1.1`
and `tkt3508-1.1`: the corrected resolver now emits their unchanged native
`misuse of aggregate: ...` goldens. Those two managed-only exceptions are removed,
and both original cases pass in 639. The other 122 tests in 639 deliberately
capture the next schema date-diagnostic defect; they are not part of C68's full
run. Keep the failed full-run receipt rather than presenting it as a clean pass.

Timing runs 640/641 overlapped accidentally and are invalidated. Original
manifests and raw data are retained; the reporting/resume tools now reject an
explicitly invalidated manifest. Fresh isolated prefixes replace those runs.

Complete `join.test` replaces its earlier prefix in replay 621: **196 retained
assertions / two reviewed exclusions**, with all 198 original native goldens
passing. Following `whereOmitNoopJoin`, unused LEFT joins are removed only when
their cardinality or unordered DISTINCT proves them redundant. Collation,
affinity, nullable unique keys, outer dependencies, callbacks and retained
ORDER BY expressions keep their conservative boundaries. A narrow wrapper-view
rewrite exposes unused outputs without crossing LIMIT, grouping or windows.
Nested INNER/LEFT loops preserve a complete ordered outer key, avoiding the
extra sort in the original chained-view fixture. Fifty-two direct companions
retain both positive and negative cases, callback counts, reset and rollback.

The two manual equivalents preserve the complete original fixtures: `join-7.1`
compares native legacy double-quoted literals with strict native/PumaDB spellings;
`join-35.1` retains native's internal RIGHT-JOIN subroutine limit and the managed
iterator result, plus the valid native boundary one join below it. All four WAL
executions pass (613/617). No public SQL limit is invented to imitate a native
code-generator field. Native expectations and exact SQL hashes remain recorded.

Detailed trace qualification exposed a star-expansion diagnostic difference.
`select.c` qualifies generated star references with their actual catalog schema;
the resolver now does likewise, including duplicated aliases and attached views.
An initial fix incorrectly accepted duplicate-source stars and lost an attached
view's schema (618); those failures are preserved. The corrected focused suite
passes **272 tests** (620). Build 622 has zero warnings/errors; full engine 624
passes **4,273 tests / 12 platform skips / zero failures**. C67 and its paired
performance receipts retain the exact checked engine. Full parity confirmation
of these latest additions remains required.

The current callback checkpoint admits complete `eval.test` (10 assertions,
564) and `types3.test` (18 assertions, 567), with no new exclusions. The latter
retains Tcl's actual integer/REAL/BLOB/string representations, requests public
text/integer/REAL conversions before returning each original immutable value,
and preserves the original comparison SQL. Its lone Tcl 8.5 `format` internal
tag spelling is normalized identically on both workers; the raw observation
and typed SQL result remain recorded. A real bridge bug returned a cached Tcl
`string` object for NULL; it now creates the same fresh display string as
`tclsqlite.c`, including custom NULL text.

Recursive callback writes now restore active physical rows before subsequent
column reads. Previously evaluated values remain captured, materialized inputs
stay owned, and a WITHOUT ROWID cursor restores by primary-key columns rather
than by its changed non-key payload. Independent index/table identities retain
SQLite's deferred-seek error boundary. The public companion covers 84
scan/point/IN/index/reverse/covering/primary-key-move/predicate/join/correlated/
repeated-write/materialized cases across NORMAL and FULL. Native and managed
errors, typed rows, callback order, counters, successful reset/rollback and
integrity are compared. Native CORRUPT cases close after checking visible state;
SQLite may also reject rollback of their affected savepoint.

Receipts retain the initial failures (540, 546, 553, 556). Run 543 is explicitly
invalid: an unbounded WITHOUT ROWID fixture hung and briefly overlapped a build;
it was terminated and replaced by bounded regressions. The complete engine
suite passes **4,273 / 12 platform skips** (560); 165 focused callback/adapter
tests pass (563). The corrected observer excludes nested SQL found only inside
a string literal while retaining public batch statements, using SQLite's own
completeness lexer. Full parity receipt 574 passes **105,175 tests with 422
explicit skips and zero failures**, before the following resolver/legacy-prepare
additions. Final confirmation of those additions remains required; these
admissions do not complete M19.3/.4.

Compound ORDER BY now follows `resolve.c/resolveOrderByTermToExprList`: each
arm resolves its own column identities, including INTEGER PRIMARY KEY/implicit
rowid aliases, before comparing expressions. A text signature had rejected
valid aliases and accepted invalid qualifiers/ambiguous expressions. Original
failures are preserved in 576 (26 failures); 577 passes all 46 initial cases,
and 578 passes 64 expanded compound cases plus 190 statement regressions.
The original `where9-6.5.4` mutation/rollback no longer fails resolution.
Replay 580 qualifies seven complete scripts and **37,227 retained assertions**;
`selectA`, `where9` planner/work gaps and `window1` optimizer-control setup remain
open. This is not whole-file coverage for those three sources.

Aggregate aliases now retain the `misuse of aliased aggregate` diagnostic before
substitution. ORDER BY and aggregate-query WHERE distinguish resolution errors
from `expr.c`'s unowned aggregate diagnostic. Correlated nested aggregates are
checked after their owner is known and identify the offending inner call.
Receipt 584 records 18 failures; 585 narrows them to two inner-call diagnostic
failures; 586 passes all **130** focused aggregate/window/compound tests. Empty
and nonempty inputs, reset, counters and both WAL policies are covered.

The follow-up compound controls (592–598) distinguish explicit aliases from
generated output labels and retain pre-fold expression identity while still
executing folded constants. They cover nested COLLATE clauses, wildcard
expansion and aliases beyond column 64. A VALUES label expectation was corrected
against the pinned native engine; the previous failed receipts remain. Replay
596 caught a newly introduced `aggnested-3.15` regression: SQLite rejects a
syntactically nested aggregate before assigning its correlated owner. That
check now remains distinct from substitution of an outer aggregate alias.
All **333** compound/aggregate/statement controls pass (598), and replay 599
qualifies **13 complete scripts / 37,640 retained assertions / 27 existing
exclusions**. A two-second solution build accidentally overlapped the end of
that replay; the workers used their immutable snapshots and no elapsed timing
from that replay is performance evidence. The complete engine suite then ran
in isolation: **4,273 passed / 12 platform skips / zero failures** (602).
C66 is frozen as
`aa44471e5a84cb05ceea2f3ea23896d8e82734c2a5dca44fc1a2d3e34054973c`.

Complete `misc4.test` is admitted in 582: **21 retained / 3 excluded** original
assertions. The three exact legacy `sqlite3_prepare` v1 expiration assertions
(`misc4-1.2.1`, `misc4-1.5`, `misc4-1.6`) have independent native-v1 goldens and
six named modern native/PumaDB equivalents. They retain the full DDL rollback,
temporary-table creation, DROP/reset/re-execute, finalize, row/counter/schema
and integrity observations under both WAL policies. The managed API owns SQL
and automatically reprepares like `sqlite3_prepare_v2`; it does not fabricate
legacy Step ERROR/Finalize SCHEMA results. All six equivalents pass in 581.

| Area | Corrected behavior | SQLite reference / verification |
|---|---|---|
| Expressions and binding | Parenthesized IN retains all rows; tuple searches preserve operand collation; nested USING and outer joins retain visible/qualified columns and unmatched virtual rows; correlated aliases retain lexical scope. | `expr.c`, `resolve.c`, `select.c`; original IN/join/select tests and `M19QueryTests` |
| Compound queries | Set compounds use SQLite 3.54 merge ordering, mixed UNION ALL suffixes append correctly, and compound result affinity survives CREATE TABLE AS. | `select.c` multiSelect/multiSelectByMerge; all 631 `e_select.test` assertions and compound companions |
| Windows and aggregates | Distinct window sorts run from the innermost window outward, including stable ties and disk spills; volatile GROUP BY keys are reused; aggregate ORDER BY observes the column limit. | `window.c`, `select.c`; original windows/aggregate cases, in-memory and spill companions |
| Schema | CREATE collision errors, canonical catalog table names, ALTER references with quoted identifiers, reserved names and active-reader DROP locking match retained native contracts. Derived collated columns retain schema names without changing top-level labels. | `build.c`, `alter.c`; `tkt2820.test`, schema and CTAS tests |
| Mutation | REPLACE checks run in native order; trigger NEW.rowid allocation and FK-failure last-rowid state match native; mutation index hints are validated; INSERT SELECT rejects wrong widths even for empty sources. | `insert.c`, `update.c`, `delete.c`, `trigger.c`, `fkey.c`; original conflict/trigger/transfer cases and explicit companions |
| RETURNING and FK | Top-level changes counters publish at DONE/reset/finalize, while trigger changes remain observable earlier; an earlier immediate FK violation overrides a later FAIL conflict and rolls back the statement. | `vdbeaux.c`, `fkey.c`; all `changes2.test`/`fkey7.test` assertions; both WAL durability modes and transaction/autocommit companions |
| Index work | Generic updates avoid deleting/reinserting unchanged same-rowid index records, with an encoded-key replacement path and safe fallback for changed keys. | `update.c`; eight original `expridx2.test` assertions and managed work checks under both WAL modes |
| Diagnostics and boundaries | Boolean IS survives COLLATE; full malformed JSON paths are retained; SQL preparation catches trigger binding and missing FTS vocab targets consistently. | `expr.c`, `json.c`, `fts5_vocab.c`; original goldens and typed/error comparison |
| Ordered access | Non-covering indexes can supply ORDER BY without sorting, with the same forward/reverse eligibility checks as covering access. | `where.c`; all 536 `e_createtable` goldens, paired rows and real zero-sort companions |
| Trigger mutation | BEFORE UPDATE/DELETE reload the target after nested mutation; removed/moved rows do not produce outer AFTER/RETURNING work. Index REPLACE protects its pinned update cursor without incorrectly pinning rowid REPLACE. | `update.c`, `delete.c`, `insert.c`, `btree.c`; complete `conflict3`, `conflict4`, and `triggerC` sources |
| Trigger compilation | The complete reachable trigger chain binds before any outer mutation; recursive compile cycles terminate, and depth failures preserve prior counters. | `trigger.c` rowTrigger/trigger-chain depth checks; original `triggerC-18.*` and the complete source |
| UPDATE FROM | Same-named tables in different schemas remain distinct; USING/NATURAL RIGHT/FULL JOIN keys retain merged visibility in mutation expressions. | `select.c` sameSrcAlias/USING handling; all 42 `upfrom3` and eight `upfrom4` assertions |
| Encodings and text | BLOB numeric CAST uses the connection's UTF-16 encoding. The bridge preserves raw UTF-8 text bytes and Tcl connection rename ownership, including malformed byte sequences. | `vdbemem.c`, `tclsqlite.c`; all retained `e_expr` and `cast` assertions |
| Live cursors and VACUUM | A live join reloads an outer row after a nested write; VACUUM's final logical-schema INSERT publishes its native last-rowid effect while retaining changes counters. | `vdbe.c` cursor restoration and `vacuum.c`; complete `delete2`/`e_totalchanges`, public-statement companions |
| ALTER binding | Column renames bind real source identities across views, CTEs, window clauses and trigger bodies; TEMP references and quoted declarations are rewritten correctly. Name-only validation follows the current stored schema SQL and preserves invalid entries under writable_schema. | `alter.c` rename token maps/`IN_RENAME_OBJECT`; all retained `altercol`, `altertab2`, and `altertab3` assertions |
| Trigger validation | WHEN programs compile before mutation; failed compilation preserves prior changes/last-rowid state. EXPLAIN DML publishes zero changes at completion, including early finalization. | `trigger.c`, `vdbeaux.c`; original `insert3`/`trigger9`, explicit BEFORE/AFTER and statement-lifetime companions |
| FK and attachments | foreign_key_check resolves TEMP/attached names and validates parent keys even for empty children. Schema changes do not retroactively enforce unrelated old FK violations. ATTACH errors and anonymous database filenames match native. | `fkey.c`, `pragma.c`, `attach.c`; all `fkey5`/`attach3` assertions and transaction companions |
| Search work | BETWEEN bounds commute independently with original collation precedence; secondary index rowid suffixes participate in bounded equality seeks. Generic mutations use index bounds and keep the complete row reload before assignments/triggers. | `whereexpr.c`, `where.c`, `update.c`, `delete.c`; original `between` and work/counter controls over 512-row mutations and 2,048 duplicate keys |
| EXISTS planning | Unused ORDER BY terms bind for diagnostics but are removed before EXISTS access-path selection. | `select.c` SRT_Exists; all nine `existsexpr2` assertions, including complete within-engine program equality |
| REAL storage | Stored REAL-affinity columns and index keys use compact integer serials for exact values through six bytes; generic REAL/BLOB/ANY records retain their types. REAL affinity canonicalizes negative zero before RETURNING and trigger evaluation. | `vdbe.c` applyAffinity/OP_MakeRecord; all 55 `types.test` originals, 18 storage/type/interoperability controls and the complete engine suite |


The code changes retain the current engine architecture. No native SQLite SQL
execution substitutes for a managed test result. Original files and goldens are
not edited to accommodate PumaDB failures.

## Validation and remaining work

C61 (`b427d60a385e901f77f2d44e3a827c2bda06ca07f9382263f8b3f962503ea35f`)
reuses the existing record encoder's private buffer for spilled row-store writes.
The B-tree consumes each span before reuse; scratch retained between writes is
capped at one eighth of the configured budget, with a 1 KiB minimum and 64 KiB
maximum. Oversized records release scratch immediately. It preserves the prior
record size limit and temporary pager, cache and undo budgets. All **4,265 engine
tests pass / 12 platform skips** (537), including new varying-size overflow,
replacement and owned-value/cleanup controls. Failed supplemental fixture
receipts 525/526 remain recorded: their counter population and physical-value
comparison were corrected without changing original goldens. The corrected
focused runs pass 134 parity/adapter tests (528), 145 spill/window tests (529),
and 88 EXPLAIN/search/adapter tests (535).

Complete `select2.test` qualifies in 530: all 20 native originals, 17 retained
managed originals and three named search-counter equivalents. Both original
30,000-row insertion loops execute; each manual owner keeps the full 30,000-row
population under both WAL policies and tests actual index/scan work, reset and
schema reprepare. The native counter is never fabricated. Complete `misc3.test`
qualifies in 536: 42 retained assertions and two native program-display
equivalents with typed constant/default/order, spill, reindex and rollback
companions. The other **31 sources in fresh replay 536 remain open**; this
32-source selection is a refresh of known gaps, not the complete remaining
M19.3/.4 inventory. The two prefix suffixes and helper/resource lanes remain.

The C60→C61 insert supplement (532) saves approximately 5.7 MB per buffered
10,000-row operation; trigger input elapsed time improves 8.27% / 7.10%, while
self-input improves 0.80% / 0.52%. The earlier C59→C60 bounded-spill cost remains
visible. Direct C59→C61 confirmation (541) finds repeated indexed and buffered
trigger regressions. The C62 cursor continuation pilot (547–550) improves
resident/indexed input versus C61 but retains a +15.59% / +12.27% indexed
cumulative regression. Broad affected/common confirmation remains pending.
These five supplement identities do not alter the historical
448-scenario counts. See the [performance record](../performance/m19-parity-fixes.md).

C60 (`601453b46bb45b052001734462ee0c68a5b0219dc544a1bf3df93122f7d998b3`)
follows SQLite `insert.c`'s SELECT-coroutine versus temporary-input decision.
Disjoint input streams into the destination; destination reads through scalar,
EXISTS/IN, view, CTE, compound, LIMIT or OFFSET dependencies and insert triggers
keep a complete input snapshot. That snapshot now uses the existing bounded
`EphemeralRowStore`, including spill and error cleanup, instead of an unbounded
list. The decision belongs to the prepared insert binding and is refreshed on
schema/trigger invalidation; ordinary VALUES inserts do no new query analysis.

Ten new tests fail on C59 (receipt 508: six callback-order and four spill
failures). C60 passes 145 focused insert/transfer/mutation/bridge tests (512),
then 50 insert tests including reprepare and ABORT/FAIL callback boundaries
(515). The complete solution builds cleanly (516), and the full engine suite
passes **4,263 / 12 platform skips** (518). Complete INSERT5 qualifies in 513:
four retained assertions and eight native-program equivalents, each with both
WAL modes. IN4 is requalified in the same receipt after clarifying that its
profile normalizes raw diagnostics following independent original invariant
checks. The complete parity suite passes **104,984 tests / 417 named skips /
zero failures** (519). Paired insert/common performance is in progress; the
first insert supplement retains a repeated buffered-trigger slowdown for
investigation, rather than accepting the allocation and spill cost unchecked.

C59 (`16ef0600a40b61016e33c988ec9ea54236165542d43d3cb8c258ca9a10cd5939`)
passes all 4,263 engine tests / 12 platform skips (`validation503`) and 178
focused IN, tuple, source and provenance tests (`validation498`). Complete IN4
qualifies in 504: 78 retained originals and five explicit native-program/graph
equivalents. Redundant DISTINCT keeps complete-program equality separately in
each architecture. Four negative EQP patterns remain original independent
goldens; a reviewed profile handles only their accompanying raw diagnostics.
Receipts 499/501 preserve the unqualified architecture representation differences.

The sparse-prefix cost rule follows `whereLoopAddBtreeIndex`: with real stat1
estimates, a second independent IN list stays as a membership filter when
scanning the already selective prefix beats multiplying seeks. The actual
collation-comparison companion falls from 61,028 to 1,721 comparisons (native
1,076). Scalar IN constraints now retain their enforcing expression identity,
avoiding redundant membership evaluation, and uncorrelated RHS inputs permit
covering access. Scalar subqueries inside literal IN-key lists can drive an
index after their complete input is evaluated; callback tests prove that no
first result escapes before that evaluation. Correlated inputs remain on the
existing path. Original IN4 opcodes stay independently asserted alongside
typed rows, duplicate/NULL keys, zero sorts/spills and 8,192 irrelevant-key
controls. The complete parity checkpoint remains C57 below, with broader
confirmation of the following insert fix in progress. C59's 199 affected
scenarios have cumulative counts 12 / 47 / 101 / 150 / 197, and the 28 common
controls 3 / 7 / 8 / 9 / 15. The default FTS4 term flag, identical-binary
variation and stable untiered controls remain in the performance report.

C58 (`8d4f75dddc96e04c6727495f726a247b3848fb57583c5acbeddf2a8e323be637`)
passes all 4,263 engine tests / 12 platform skips (`validation480`) and 160
focused IN/provenance tests (`validation476`). Complete IN7 qualifies in 477:
43 retained original assertions and 17 explicit native-program/graph owners.
The managed scalar aggregate tuple RHS now costs at most one row, and both
index iterators stop after a proven non-NULL unique key. Duplicate NULL keys,
partial tuple keys, ASC/DESC indexes, independent statements, bound resets,
HAVING/LIMIT/empty/grouped/compound inputs and live collation work remain tested.
The current expanded owners are in `M19InLoopTests` and `M19InIndexTests`.
The performance report retains the COUNT preparation watchpoint, variable
RTREE default timings and separate compilation-history controls.

C57 (`74a786bd43a4393a9d361c555a2d8cf6a88db05ec27641733c94bc1a7d115ca5`)
passes the complete Release engine suite: **4,263 passed / 12 platform skips**
(`validation467`), and complete parity suite: **104,751 passed / 387 named skips /
zero failures** (`validation468`). The skips comprise 188 inherited exclusions
and 199 admitted M19 dispositions. The focused source, boundary and provenance
set passes 121 tests (`validation464`). These are a checkpoint for the admitted
population; the remaining M19.3/.4 source routes and prefix suffixes remain open.

Rounds 451/453/459 admit complete `in5`, `analyze7` and `in3` sources. All seven
IN5 and all 26 IN3 positive/negative native temporary-index assertions have
managed execution-work owners under both WAL modes. Scalar membership reuses
compatible existing rowid/index keys; unique RHS iteration avoids copying and
deduplicating keys already proven unique. The source proof follows
`expr.c/sqlite3FindInIndex`, with explicit affinity, collation, NULL, correlation,
LIMIT and schema/mutation boundaries. ORDER BY without LIMIT does not evaluate
its unused sorting callbacks. Redundant DISTINCT shares the same execution and
diagnostic proof; incompatible DISTINCT collations still materialize. The IN4
complete-program equality regression is fixed and independently tested in each
engine, but the rest of IN4 is still under review. ANALYZE7 executes its original
256-row wholenumber virtual-table fixture; only raw EQP numeric identifiers have
a reviewed comparison profile. Its original access-pattern goldens remain.

C54 (`d522db337b3ec0e1d62bbed6455d587d730d2cd9d338aaf113a980f5a41aeba4`)
passes all 4,263 engine tests (12 platform skips, `validation431`) and 28 focused
source/work controls (`validation432`). The complete `validation434` run has
104,595 passes, 354 skips and two failures in the same `widetab1-110` manual
owner. Its expected managed diagnostic omitted the newly reported `LEFT-JOIN`
marker; the actual covering access and work/row assertions were unchanged.
The exact expectation now includes the marker and the focused query-plan owners
pass in `validation435`. That targeted correction does not turn the earlier
full run into a clean receipt; the prior full-suite result below stays historical.

Rounds 428/433 admit all 175 `gencol1`, 27 `whereF` and nine `whereI` native
assertions: 201 retained managed assertions plus ten separately mapped originals.
No original golden changed. The public deserialize owners decode the exact
8192-byte image and retain successful acceptance, caller-buffer ownership and
`writable_schema` recovery. SQLite's `build.c/sqlite3EndTable` nulls a failed
generated expression and the following generated-expression suffix while
preserving valid predecessors; the managed binding now follows that rule.
Ordinary CREATE validation remains strict. Generated columns with different
affinities retain the original positive/negative covering checks and typed rows.

The original four-by-1,000-row `whereF` fixture exposed an unhoisted OR-arm
condition. The false arm visited all matching inner keys, producing 8,021 managed
progress callbacks. The branch now evaluates pure terms available from its left
prefix before seeking, following `wherecode.c`'s separate OR subloops. Work falls
to 25 callbacks, while the unguarded 4,000-result control remains at 12,017.
Native `<200`/`>1000` opcode bounds and typed counts 4/4000/4 remain independent.
Tests cover repeated bindings, NULL, overlapping keys, outer joins, both storage
layouts and inner-column shadowing. No native opcode count is fabricated.
Actual OR access branches now appear in diagnostics, allowing both `whereI`
original graphs to pass unchanged. The GLOB factoring owner preserves the
original negative opcode test natively and checks real managed results/work
across matching, nonmatching and NULL outer values. Two legacy JSON-path
literals use exact source-hashed single-quote equivalents with independent
native DQS-on, native DQS-off and managed owners.

The immutable failed receipts (`validation414`, `416`, `418`, `420`, `424` and
unqualified `generated422`/`wheref430`) retain the rejected assumptions, missing
recovery behavior, original excess work and review-boundary mismatches. The
corpus, reconciliation and source-guard checks pass in round 430; all 29 admission
unit tests pass. Performance evidence for C53 and the C54 follow-up remains in
[the performance record](../performance/m19-parity-fixes.md).


The C47 full Release checkpoint (`validation370`/`validation371`) passes
**4,263 engine tests** with 12 platform skips and **104,195 parity tests** with
344 documented skips (188 inherited plus 156 M19 dispositions), with no failures.
This includes the expanded native callback-order/frame matrix and the CHECK
function validation fixes. Its frozen engine hash is
`73e3b7deaab4f54a54b9dbc3540829422eab1f6b3822868fc1431e19542b57d2`.
The new covering-scan and wholenumber adapter work began after that run and is
not covered by this receipt. M19.3/.4 remain open.

The subsequent C49 checkpoint passes all 4,263 engine tests (12 platform skips)
and 99 covering/width/adapter tests (`validation380`). All 15 original
`coveridxscan.test` assertions qualify in `covering381`, without exclusions.
Bare projections now consult the existing index planner before selecting the
table-only executor; smaller covering candidates use declared/statistical row
widths. Rowid point reads retain their existing fast binding. The two wide EQP
assertions still require their original positive patterns independently on both
engines; the reviewed comparison profile normalizes only diagnostic observations.
Four supplemental WAL NORMAL/FULL cases verify all 119 data columns, appended
primary keys, reset behavior and zero sort work. The frozen C49 hash is
`dfd879d7aa2704860eb7a1608aae99ec1444bada695d1ab7d623509600b19793`.

The new test-only wholenumber adapter preserves the original module's range
selection, integer coercions, rowids and unusual out-of-range behavior. Its
positive and fail-closed controls pass. Fresh full-source discovery in
`index-fixtures379` reaches 73 `index6` and 44 `index7` assertions, but those
sources remain open (five and two failures respectively). `where3` reaches 85
of 105 native assertions before an unmapped optimizer mask. Original goldens,
failed qualification and complete receipts remain preserved. The next retained
fixes concern lazy TEMP DROP resolution, missing partial-index statistics and
noncovering partial scans; these are not treated as architecture exclusions.

Rounds 387–408 resolve those partial-index failures. Both complete originals
now qualify: **index6 73 / index7 44**, with **zero exclusions** (`partial408`).
Original positive/negative access patterns still pass independently; scoped
profiles compare their diagnostic observations without requiring identical
numeric EQP identities/costs. The failed earlier receipts are preserved.
All **45 focused partial-index, covering and statistics tests** pass in round
405. Conditional DROP now opens the lazy TEMP schema consistently. Partial
full scans are admitted and priced by their actual index population plus table
lookups; membership terms no longer incorrectly block ordered access, including
literal/column commutation. Nullable outer rows retain their predicates, and
the actual LEFT loop is identified in query diagnostics.

The statistics fix was checked against `build.c/sqlite3DefaultRowEst`,
`whereLoopAddBtreeIndex` and `whereLoopAdjustCost`, including a separately built
native debug trace (`partial-cost403.c/.log`). SQLite 3.54 records `0 0` for an
empty partial index: its seek should not pay a nominal large-index startup cost.
When that statistic is subsequently deleted, SQLite raises the table estimate
to at least 1,000 and uses default equality cardinalities. Its subset adjustment
prevents an unconstrained primary-index scan from defeating the covering seek
solely because the two estimates have different provenance. Differential tests
retain the exact stat1 contents, ordinary and WITHOUT ROWID layouts, inserts,
ANALYZE reloads, resets, and zero full-scan work for the bounded search.

Covering-scan performance is recovered at C52: the schema generation now owns
only reusable index facts, while each statement owns its selected path, cursor
and registers. C49–C51 regression histories and the C52 affected/common controls
remain in the [performance record](../performance/m19-parity-fixes.md). The
partial-index changes after C52 still require their own performance checkpoint
and broader parity confirmation; M19.3/.4 remain open.

The full parity run before the latest statement/schema additions passed
**72,179 tests**, with **188 explicit inherited skips** and no failures
(`m19-parity-round30.trx`). The subsequent engine run passed **4,160 tests**,
with **12 platform skips** and no failures (`m19-engine-round38.trx`).
The focused statement/query/conflict/boundary/admission run passed **81 tests**
(`m19-targeted-round38.trx`). These receipts are under
`artifacts/m19-implementation/`; later changes require a fresh full run.

Later focused verification passes **95 tests** in round 44 and **77 tests** in
round 50 (different selections; do not sum them). The engine run in round 51
again passes **4,160 tests**, with 12 platform skips. Paired source receipts in
`fix-round48`, `semantics-round49`, and `fix-round50` verify the additional fixes
above. Round 48 admits all 16,612 retained `e_expr` assertions, including its
generated parameters; six legacy pragma assertions are explicitly excluded.

Round 51 isolated 1,439 failures to fixture paths in lossless text-byte cells.
The corrected normalization passes all six affected sources (1,439 assertions)
in `path-round52`. Later original-source rounds admit all `windowerr`, `types2`,
`altercons`, `trigger1`, `upsert4`, `alterdropcol2`, `subquery2`, `selectH`,
`strict1` and `strict2` assertions. The full engine run in round 60 passes
4,160 tests with 12 platform skips. Full parity round 60 reported 92,233 passes, 55 failures and 194 skips.
The failures were one FILTER liveness defect (36 dependent owners), 18 stale
managed diagnostic exceptions now matching pinned native, and one manual-span
metadata error. The corrected build passes all 201 focused statement/manual
checks and all original `filter1`, `alterdropcol`, `whereE` and `whereH` assertions
in round 61. The complete parity rerun passes **92,411 tests**, with **194
explicit skips** and zero failures (`m19-parity-round61.trx`). The latter two sources retain
the original positive/negative planner invariants on each engine while preserving
raw architecture-specific EQP text in receipts. Open work includes exact
optimizer/work invariants, recursive-query boundaries, retained portions of
mixed legacy/optional files, schema mutation edge cases and native helpers
requiring real managed counterparts. A successful golden alone does not admit a
source whose typed trace or side-effect counters differ.

[Performance evidence](../performance/m19-parity-fixes.md) records affected
families and protected controls separately. These are macOS runs. Neither the
448-scenario numerical gate nor three-platform M19.14 confirmation is claimed.

## Later original-source and work checks

Round 73 passes 4,160 engine tests with 12 platform skips. Its source receipts
admit every retained `altercol` (255 + two explicit exclusions), `attach3` (45),
`between` (22), `existsexpr2` (nine), and `fkey5` (64) assertion. The latter two
use narrowly reviewed comparison rules: original full-program equality is
checked independently within each architecture, and the original sorted
foreign-key result retains all typed rows and duplicate multiplicity. Both
rules have negative controls; 20 admission contract tests pass.

Round 75's focused suite passes 77 statement, work-invariant, expression-index
and admission tests. The full engine suite again passes 4,160 tests / 12 skips.
New controls verify concurrent ordinary preparation during token-mapped ALTER,
actual bounded rowid-suffix work, generic indexed mutation candidates, preserved
complete rows/RETURNING values, and paired native counters/integrity. The full
round-75 parity run reported 93,195 passes, 198 skips and three failures. Two
were stale managed diagnostic exceptions after the binder fixes; the third was
a view used as a foreign-key parent. Round 77 corrected all three and passed
their focused checks. The newer full-suite receipt supersedes that checkpoint.

The recheck of previously near-passing sources additionally qualifies all 28
`delete4`, 27 `resolver01`, and three `wherelimit3` assertions; admission follows
the active full-suite run. This recheck also retains unresolved source results;
no failed semantic, optimizer or helper case is converted into passing coverage.


## Query and schema recheck through round 91

The admission count above includes complete original `countofview`, `emptytable`,
`joinH`, `orderby9`, retained `alter4`, `view3`, retained `in`, `without_rowid2`,
`without_rowid5`, retained `expr`, and retained `window6` executions. A preexisting
prefix owner is replaced when the complete source qualifies; counts must come
from the ledger, not the sum of historical run totals. There are 23 individually
reviewed new exclusions overall, of which 19 belong to admitted sources. Four
private ALTER-helper assertions remain in a source whose retained failures are
still open.

Additional corrections and controls:

- Empty ordinary inner-join leaf roots halt preceding Cartesian work, following
  `wherecode.c`'s Rewind-to-halt path. The probe uses the current transaction,
  preserves LEFT rows and later RIGHT/FULL unmatched rows, and is not cached.
  The original 100-row six-way workload passes; the separate WITHOUT ROWID
  companion uses three rows because native SQLite does not short-circuit that
  index-root workload. Its smaller population is not substituted for an original.
- Nested outer-join sources retain native exported duplicate labels, merged
  USING values and rowid shadowing. Trigger pseudo-columns retain affinity and
  collation. Ordinary function lookup ignores their empty schema marker.
- ORDER BY reuses a matching volatile result expression once, as `resolve.c`
  does. Distinct expressions still execute separately. `orderby9` preserves its
  original sorted/unsorted assertions; the reviewed comparison checks INTEGER
  bounds, 100 rows, duplicate identity, SQL/body hashes and all counters before
  normalizing independent random values.
- Empty IN predicates avoid scans but still finalize ungrouped empty aggregates.
  Rowid IN probes use sorted unique RHS keys. Original work counters and direct
  scalar/aggregate/outer-join companions cover these decisions.
- ALTER accepts literal defaults through casts/unary signs and allows empty-table
  definitions that cannot be applied to existing rows. Expression-index conflicts
  name the index. Generated dependency ordering walks expression nodes, ignores
  CAST type/collation names, and rejects cycles during CREATE preparation before
  publishing the table. Standard type names match `build.c` metadata.
- A memoized reference-count walk rejects exponential view expansion before
  allocating the expanded plans. Executable view state remains independently
  owned. The original overflow/progress fixture passes, with controls for CTE
  shadowing, attached schemas, circular views and volatile calls.
- FILTER remains an ordinary alias unless followed by an aggregate filter clause.
  Window frame offsets follow `sqlite3WindowOffsetExpr`: nonconstants become
  NULL before name resolution; frame execution reports the correct offset error,
  while ranking functions that ignore the frame retain their behavior.
- REINDEX resolves declared collations and collation-needed callbacks before the
  statement becomes active. Named index rebuilds do not rebuild unrelated
  indexes. `REINDEX expressions`, unknown-object diagnostics, unqualified schema
  precedence and the reserved ATTACH `temp` name follow `build.c`/`attach.c`.
- The Tcl bridge uses real public deferred-FK status, filename and collation-needed
  APIs. Rejected BLOB opens use the real API; successful channels still fail
  closed until a complete channel adapter exists. NORMAL is configured at open
  through pager options, avoiding an eager schema-loading setup PRAGMA.

Release builds and full engine rounds 86, 89 and 91 each pass **4,160 tests with
12 platform skips**. Round 90 passes all **106 statement companions**. Round 91's
broader focused selection passes **383 checks**; its sole failure correctly
caught the exclusion-ledger hash before fresh source qualification refreshed
that provenance. Full parity round 92 found eight obsolete historical diagnostic/column-label exceptions. Removing those exceptions restores the unchanged native expectations; round 93 passes **94,719 tests / 207 explicit skips / zero failures**. Later changes below require fresh full-suite confirmation.
Python admission negative controls pass **22 tests**. These are different
selections and must not be summed into a unique coverage count.

Remaining M19.3/.4 work is substantive: retained mixed-file branches, complete
optimizer/work equivalents, recursive-query boundaries, remaining mutation/schema
edge cases and adapters for private helpers with public equivalents. Passing
80,724 admitted assertions does not complete those tasks. Failed, unsupported and
unqualified receipts remain under `artifacts/m19-implementation/`; they are not
counted as passes or scope exclusions.


## Schema and index suffix work through round 98

The ledger additionally admits retained `alter` (118 + four private-helper
exclusions), `index3` (11), and `without_rowid1` (82). All 23 individually reviewed
new exclusions now belong to admitted sources. The original malformed UTF-8
ALTER fixtures execute through a byte-preserving `sqlite3_exec` helper adapter;
its raw byte offsets are mapped from PumaDB's documented normalized SQL offsets.
Independent adapter controls cover callback text, NULL/BLOB conversion, multiple
statements, NUL termination, error side effects and unsupported escape rejection.

ALTER now validates added expressions even for empty tables and reports STRICT
default errors in native order. CHECK expressions can bind hidden rowid aliases;
generated columns cannot. Corrupted schema SQL follows prepare.c's CREATE-prefix
check and diagnostic separator. writable_schema permits reserved schema object
names when defensive mode is disabled; internal schema cleanup uses the actual
rowid or WITHOUT ROWID storage layout.

Secondary indexes on WITHOUT ROWID tables now use their stored primary-key
suffixes for equality/range bounds and ordering, preserving declared collation and
direction. The original six bound-pattern assertions pass, as do companion
bounded-progress/zero-sort checks over 2,048 duplicate secondary keys. The first
full engine rerun caught an out-of-range statistics lookup when sqlite_stat1
omits those suffix fields. The correction extrapolates missing cardinalities
from the last supplied estimate; subsequent verification is recorded separately.

Uncommon named-window/schema-label metadata now shares one immutable optional
plan owner to remove common-plan pointer overhead. This change still requires
fresh affected-family and common-control measurements; C15 does not cover it.


## Small-page, row-value and mutation checks through round 113

The Tcl bridge now gives both engines the native testfixture's 1 KiB default
page size. Production defaults and performance fixtures retain 4 KiB pages.
This exposed real storage defects: a page-1 root has 100 fewer usable bytes than
its child, so pruning its last separator cannot always copy that child into the
root. The managed balancing path now preserves the single child until its
contents fit, including deletion of the final record and savepoint rollback.
This follows `btree.c`'s root/header free-space condition.

Round 111's full parity run failed: 94,309 passed, 1,067 failed, 219 explicit
skips. Source-level failures affected many assertion owners. Its receipts remain
unchanged. Follow-up fixes correct:

- ALTER table-source mapping through actual parsed/resolved sources, including
  comma joins, while leaving the discarded operand of an empty IN list alone.
  Native `alter.c` records resolved token identities for the same purpose.
- Virtual-table catalog recognition without mistaking a table named `virtual`
  for a `CREATE VIRTUAL TABLE` declaration.
- Root-page capacity during deletion, including schema cleanup at 1 KiB.
- SELECT versus DML row-width diagnostics. `resolve.c` compares widths before
  DML subquery star expansion; later scalar code generation has its own error.
- Empty AUTOINCREMENT inserts, table-level `PRIMARY KEY(id AUTOINCREMENT)`,
  malformed sqlite_sequence validation, and the writable-schema INSERT guard.
- FTS5 implicit external/contentless rowid reservation through an actual docsize
  INSERT, matching `fts5StorageNewRowid`, and explicit savepoint publication
  before opening pager undo, matching `fts5SavepointMethod`/`OP_Savepoint`.
  Internal managed statement checkpoints retain their existing pending-term undo.

The paired round-112 source run passes all 1,127 original assertions in ten
affected files, with matching typed traces and counters; these include newly
admitted `fkey6`. `rowvalue.test` remains open at 300/307. No failed assertions
were admitted from that source. Round 113 passes all 157 focused statement
companions. Its engine suite passes the existing 4,160 tests with 12 platform
skips, but two new small-page fixtures fail to reach their intended branch; the
fixture was corrected in round 115 to construct the exact oversized-child boundary.
All 12 structural-delete checks then pass, including native reopen/integrity.
The round-120 full engine receipt passes **4,162 tests with 12 platform skips**,
including the corrected structural fixtures. Subsequent changes require a fresh run. The
full round-114 parity rerun passes **95,427 tests**, with **219 explicit skips**
and **zero failures** (`m19-parity114.trx`, 6m04s). All 24 Python admission
negative controls and the offline corpus/reconciliation/scope checks also pass.

The current 275-source ledger includes complete `schema6`, `altertrig`, and
`autoinc` admissions. The remaining prefix owners are `join-1.3.10` and
`select1-1.13`. Helper-dependent and optimizer/work assertions, mixed legacy
files, recursive-query cases and other retained semantic gaps keep M19.3/.4 open.

## Callback, schema and tuple-query checks through round 127

The current ledger additionally admits `schema2`, retained `altertab`, retained
`count`, and all 307 `rowvalue` assertions. The six original rowvalue plan
patterns pass independently on each engine; numeric EQP ids/estimates remain in
the raw receipts. No failed plan invariant is normalized into a pass.

The new fixtures uncovered and verify these fixes:

- Failed BUSY function/collation replacements retain the prior registration
  owner. Disposing the last function arity removes its name, preserving the
  native missing-function diagnostic. The Tcl adapters use actual owned public
  registrations, including failed deletion and subsequent retry.
- Table rename rewrites TEMP views/triggers by resolved source identity, including
  attached schemas and statement/savepoint rollback. Name-only ALTER validation
  does not require application collations. Trigger UPDATE OF columns and UPDATE
  FROM ON-clause rename tokens retain SQLite's distinct resolution rules.
- Defensive CREATE/ALTER rejects reserved shadow-table names. All 20 FTS4
  shadow-schema equivalents pass in round 122, retaining the preceding original
  fixture and original native FTS3 error goldens.
- Tuple IS can use equality seeks; tuple inequalities use inclusive first-column
  bounds while retaining the full residual comparison. Compatible inner-join
  column equalities propagate literal/parameter ranges, matching `whereScanNext`.
  Controls retain NULL, mixed affinity, explicit collation and outer-join barriers
  and prove bounded work over 2,048 rows.
- UPDATE FROM retains aggregates owned by the joined mutation scope, following
  `update.c:updateFromSelect`. It completes aggregation before queuing mutations;
  empty ordinary targets cannot become rowid 0, views retain their INSTEAD OF
  behavior, and virtual targets retain native empty-aggregate insertion. Tests
  cover both storage layouts, hidden rowid aliases, both WAL modes and overflow
  rollback. RTREE shadow-write totals and callback last-rowid restoration retain
  the existing documented module-logical boundary, with explicit assertions of
  both engines' histories instead of claiming identical physical work.

The count equivalents preserve the original empty/single-row setup and add a
2,049-row work companion; the original source retains its full larger populations.
Repeated exclusion ids are occurrence-specific, and reviewed excluded plan bodies
still execute their original SQL. Admission rejects missing/changed SQL traces;
the adapter control verifies that intervening retained occurrences still run.

Round 125 passes 13 focused controls and every original UPDATE FROM source.
Round 127 passes **4,162 engine tests / 12 platform skips**. Its original-source
plus focused selection reports **81,970 passed / 117 failed / 46 skipped**;
the separate remaining-parity selection reports **14,101 passed / one failed /
188 skipped**. These selections overlap and must not be added. The failures
identify two defects: lost qualified-star identity during ALTER (116 owners
share the failed `altertab3` source receipt), and a virtual aggregate input whose
cursor did not request the target rowid. Follow-up changes preserve the star's
resolved source and request the representative virtual rowid. Failed receipts
remain intact. C21 was archived before these failures finished and is withheld
from performance qualification; C20 predates these production changes.


Round 128 resolves both round-127 defects. The six affected original sources
pass **887 retained assertions plus 15 reviewed exclusions**; seven focused
aggregate/rename companions pass. The complete parity suite passes **95,985
tests / 234 documented skips / zero failures** in 6m23s, and the engine suite
passes **4,162 / 12 platform skips / zero failures**. These are complete suite
receipts (`m19-parity128.trx`, `m19-engine128.trx`), not summed selections.
C22 freezes this validated engine and its reconstructable sources; C21 remains
withheld. Later test and production changes require their own qualification.


Round 131 admits the complete `insert` (82 + one representation exclusion),
`update2` (33 + one) and `trigger7` (four + six) sources: **119 retained
assertions plus eight reviewed exclusions**. `M19MutationPlanTests` contributes
16 WAL/NORMAL and WAL/FULL manual executions. Native retains the original
OpenEphemeral, single NotExists and all positive/negative trigger-marker
goldens. Managed checks execute the original mutations, verify self-copy input
buffering before writes, covering indexed candidate access, selective trigger
compilation on empty tables, typed rows/counters and rollback. Observer variants
prove the work without fabricating SQLite opcodes. The indexed UPDATE companion
adds 2,048 nonmatching rows and still performs zero full-scan work.

The Tcl adapter now distinguishes scripts from word lists. A reviewed missing
native opcode array element may end an excluded inspection only with the exact
source-hashed error; every original SQL call must still execute. Missing,
changed or duplicated error receipts and changed/missing SQL are rejected.
Round 131 passes all **25 focused mutation/adapter/ledger tests**; the independent
Python admission controls pass **26 tests**. No production changes are included
in this test-only round. The later CTE work requires fresh validation.


## CTE cardinality and binding validation through round 138

Positive literal LIMIT now bounds derived/CTE cardinality for join costing; the original one-row CTE fixture selects the indexed probe and performs at most one full-scan step. Recursive, nonrecursive, zero, negative, signed/text/real LIMIT and OFFSET companions retain typed results. Declared CTE width and compound source/expression binding retain SQLite's error precedence, with 17 independent native error controls.

Round 138 passes **96,146 parity tests / 242 documented skips / zero failures** in 6m16s, **4,162 engine tests / 12 platform skips / zero failures**, and **214 focused statement/mutation/adapter tests**. The 26 Python admission controls and corpus/reconciliation/scope checks also pass. C23 freezes this fully validated build; subsequent materialization changes need their own validation.


## Query-plan work equivalents and materialization through round 145

Round 141 admits complete `with3`, `unionall2`, `widetab1` and `indexedby`: **116 retained original assertions / seven representation exclusions**, backed by 14 WAL-mode manual executions. The native graphs and all 31 named INDEXED BY plan invariants still pass unchanged. Manual tests execute the original million-row CTE, build exactly one bounded spill lookup, and preserve all 900 typed results; the singleton variant probes the index instead. Covering wide-column joins retain both index bounds and NULL-extension/duplicate results. The UNION counterpart uses one lookup of seven selectively indexed rows, with 4,096 nonmatching base rows excluded. The lookup candidate counter also includes emitted matches; these are not extra base-table scans.

A new `with1-24.1` observer companion demonstrates **78 aggregate-input calls before / 6 after**, matching native SQLite. The existing execution-owned materialization store now supplies independent readers for repeated unchanged aggregate views. Filtered aliases get separate once-per-execution stores; schema identity and pushed predicates prevent unsafe sharing. Reset, savepoint rollback, small-budget spills, independent active statements, attached same-named views, outer joins and LIMIT/OFFSET controls pass. No global cache or new executor is introduced. The original OpenDup assertion remains a reviewed representation boundary with an independent native golden.

`with1-22.1` now rejects exponential logical CTE cursor expansion with SQLite's diagnostic. A bounded, memoized count follows the existing CTE graph instead of constructing exponential copies. It saturates at the connection's expression-depth limit and allocates only for WITH preparation. Round 143 retains the three failing native-comparison controls before the fix; round 145 passes **22 focused materialization/CTE-limit/ledger tests**, including limits immediately below, at and above a 30-cursor boundary. The unchanged original with1 source reaches **115 retained passes**, with two exact representation counterparts under final qualification.

Remaining `with2` work includes recursive-reference diagnostic precedence and seven transfer-counter assertions; `with6` needs work equivalents and a reviewed optimization-control mapping. `withM` is a VFS fault schedule for M19.10. Those sources are not admitted by these receipts.


Round 146 admits all **115 retained with1 assertions plus two reviewed representation exclusions**, with four WAL-mode manual equivalents. The complete Release parity suite passes **96,412 tests / 251 documented skips / zero failures** in 6m20s; the complete engine suite passes **4,162 / 12 platform skips / zero failures**. The ledger now contains **287 source entries, 82,232 retained originals and 63 exclusions**, plus **131 manually mapped originals / 262 WAL-mode executions**. Receipts are `m19-parity146.trx`, `m19-engine146.trx`, and `fix-round146/report-0-of-1.json`. C24 freezes this validated engine for separate performance review.


## Statistics and mixed-join CTE fixtures through round 153

`analyzeC` is now admitted in full: **24 retained originals**. The range planner honors `unordered` (including native prefix matching), retains equality/IN seeks, and accepts explicit `sz=` row-width hints when comparing covering indexes and tables. Unknown annotations remain ignored. Width calculations follow `build.c`; cost adjustments use `where.c` relative logarithmic widths on the existing managed cost scale. Unannotated plans retain their costs. Round 147 preserves five failing new statistics controls; round 149 passes all 22 statistics/CTE controls, including prepared-plan invalidation and an observer proving all forced-index inputs are visited. The managed scan counter reports published candidates after index filtering, not internal index advances.

The C24 cursor-budget preparation regression is addressed by storing saturated counts on existing bound CTE owners and traversing expression children without temporary dictionaries, sets or iterator allocations. Nested boundary controls and all original WITH sources through with5 pass, including the newly reached with2 depth-limit assertions. This change still needs a fresh performance checkpoint. Duplicate direct recursive references now receive SQLite's diagnostic before expression name resolution; nonrecursive compound prefixes retain their original diagnostic order.

Round 153 admits complete `with2`: **64 retained originals / seven native-counter representation exclusions**, with 14 WAL-mode manual executions. Original native xfer counter goldens and SQL traces remain required. The managed adapter permits only the reviewed helper's zero reset and reports an exact excluded inspection error; unrelated reads/writes remain unsupported. Native RowCell/RowData verifies raw-copy eligibility. Managed counterparts preserve full typed transfers, duplicates/NULL/BLOB/REAL values, mutation counters, reset, savepoint rollback, integrity, and 261 observer calls for 261 source rows. CTE scan counters additionally include the 261 derived rows. Failed new-counter assumptions in round 150 remain recorded.

The original with2-9.2 series-driven CTE exposed a real planner failure: a later LEFT JOIN prevented all earlier inner inputs from reordering, leaving virtual input bounds unusable. The existing bounded loop search now reorders only the inner prefix, retaining the fixed outer/CROSS suffix and its ON clauses. Prefix ON terms join the unconditional predicate; WHERE terms on nonnullable prefix sources can feed their actual loop. A test-only series module implements original hidden equality bounds, signed stepping, rowid and ordering through the public virtual-table API. It retains the pinned native testfixture's `SQLITE_SERIES_CONSTRAINT_VERIFY=1` behavior; other predicates remain engine residuals. It does not add a production series extension.

Round 152 passes 411 focused engine query/virtual tests; round 153 passes all 22 focused adapter/statistics controls and the complete with2 source. Larger full-suite and performance qualification follow. The current ledger contains **289 source entries / 82,320 retained originals / 70 reviewed exclusions**, plus **138 manually mapped originals / 276 WAL-mode executions**. Remaining mixed sources and optimizer/helper gaps keep M19.3/.4 open.


Round 154 qualifies the complete Release suites: **96,531 parity passes / 258 documented skips / zero failures** in 6m22s, and **4,162 engine passes / 12 platform skips / zero failures**. All 26 independent Python admission controls and reconciliation checks pass. The series adapter also retains signed 64-bit endpoints, zero-step verification, correlated bounds, NULL-extension, INNER ON terms, right-side WHERE filters and LIMIT/OFFSET. Receipts are `m19-parity154.trx` and `m19-engine154.trx`. C25 freezes this build for serial affected-family and common-control measurements.


## CTE materialization and metadata through round 160

The complete `with6` source is admitted: **15 retained originals / 14 exact-plan representation exclusions**, with **28 separate WAL-mode equivalents**. Native still executes all 29 unchanged goldens. Every excluded graph has an owner that executes its original SQL and checks typed results and actual work. The two large CTE pipelines also run over populated data, require real indexed ranges and automatic lookups, and retain bounded visits. FULL JOIN companions cover duplicate matches, both unmatched sides and NULL USING keys. The original graph with the native `order-by-subquery off` control runs through the actual native testfixture helper.

SQLite `select.c` (`isSelfJoinView`, `fromClauseTermCanBeCoroutine`, `OP_Once`/`OP_OpenDup`) exposed three avoidable execution costs. Nonflattenable inner derived inputs now use the existing execution-owned stores; self-joined NOT MATERIALIZED inputs may share materialization; uncorrelated CTE definitions share one store even when their consumers are correlated. Observer counts improve **14 → 6**, **14 → 2** and **6 → 2**, respectively, matching native. An outer LIMIT 1 keeps the faster managed stream (**3 evaluations versus native 5**); truly correlated definitions retain distinct outer-row owners and their existing **3 versus native 6** behavior. No global cache is introduced.

New controls exercise resets, simultaneous active statements, spill and memory budgets, savepoint visibility, shadowed CTE names, pushed predicates, LEFT/FULL joins, NULLs and duplicate multiplicity. The tests also exposed column-origin lookup attempting to resolve materialized inputs as physical tables. Metadata now follows the exposed result ordinal into the original query, including explicit CTE column renaming. Three red controls in round 159 pass after this correction.

The managed `QueryOrderPrefix` does not infer consumer ordering from a derived input. Therefore the **single source-specific disabled** order-by-subquery control maps to its existing behavior. A native/managed adapter companion verifies two actual sorts and identical rows; enable requests, other optimizer toggles and other source names still fail closed. This does not add or advertise a product optimizer-control API. Query-plan diagnostics now report shared NOT MATERIALIZED inputs as actually materialized.

Round 155 retains the initial new work-test failures; rounds 158/159 retain supplemental expectation/metadata failures. The added FULL JOIN fixture correctly has eight native rows: four duplicate matches and four unmatched rows. No upstream golden changed. Round 160 passes **89 focused tests** and the complete original with6 source; full-suite qualification follows. The ledger now has **290 source entries / 82,335 retained originals / 84 exclusions**, plus **152 manually mapped originals / 304 WAL-mode executions**.


Full round 160 passes **96,597 parity tests / 272 documented skips / zero failures** in 6m21s, and **4,162 engine tests / 12 platform skips / zero failures** in 34s. The 26 Python admission controls and reconciliation check pass. Receipts are `m19-parity160.trx`, `m19-engine160.trx`, `admission160.log` and `reconcile160.log`. C26 freezes SHA-256 `377f634f33d83f8c881cad82f833e884003f4215df665ef2c6b04bcf5b68d1b4` for serial affected-family/common-control timing.


### OR virtual bounds and unordered grouping — rounds 162–166

SQLite `whereexpr.c/whereCombineDisjuncts` derives an inclusive virtual bound
from compatible disjunctions such as `a>p OR (a=p AND b>q)`. PumaDB now does
this while retaining the entire original residual predicate. Collations,
commuted operands, bound values, NULLs, volatile functions and correlated alias
identity are independently checked. All 24 new controls pass; `rowvalue2.test`
retains all 3,834 assertions and `whereK.test` all 11 (round163).

The planner also prices avoiding a GROUP BY sorter with a noncovering ordered
index, following SQLite's contiguous-group ordering rule. ASC/DESC indexes,
STAT1 unordered annotations, prepared-statement invalidation and restored
statistics pass. The original `unordered.test` now qualifies with 13 retained
assertions and two individually reviewed max-plan wording exclusions. Four
manual executions preserve the 128-row fixture in NORMAL/FULL and require one
endpoint candidate for ordered max versus all 128 candidates when unordered.
The initial manual expectation of zero was corrected to the documented PumaDB
candidate-count contract after inspecting AggregateShortcutValue; no product
counter was changed. Duplicate/NULL inserts, reset, rollback and native
integrity are additionally checked. Focused166 passes 5 tests including the
complete manual-ledger integrity check. Full regression/performance validation
for this batch is still pending.

Round166 full validation passes **100,485 parity tests / 274 documented skips / zero failures** (6m35s) and **4,162 engine tests / 12 platform skips / zero failures** (34s). Admission unit checks pass all 26 tests and the reconciliation check passes. These results include all three newly admitted sources and all four unordered-index manual executions. The ledger totals above now include this batch. Performance checkpoint C27 follows against the unchanged M19-start harness and engine baseline.


## Round 177 — tuple IN and independent EXISTS filters

All 95 expanded assertions in `rowvalue9.test` now pass their original native
and managed goldens and independent typed traces. Only the two wildcard EQP
assertions normalize raw graph vocabulary; both original SEARCH invariants
still pass. Admission is now 294 source entries, 86,817 retained assertions and
86 named exclusions. No new exclusion was introduced by this batch.

SQLite `whereexpr.c` and `wherecode.c` retain a common owner when projecting IN
tuples into index fields. PumaDB now follows that pairing across partial,
reordered and interleaved indexes, deduplicates complete projected keys with
bounded spill storage, and retains the full tuple predicate. It estimates one
RHS population per tuple rather than multiplying its component cardinalities.
The 26 new controls retain NULL, storage-class, collation, rebinding, correlated
input, volatile callback and spill/reset behavior.

A pure correlated EXISTS can now run as soon as its proven outer dependencies
are available. Its residual selectivity affects join output costing, as in
SQLite `whereLoopOutputAdjust`. Local shadowed aliases and attached schemas
remain distinct; nested/derived/volatile forms without the proof keep their
original evaluation path. Fourteen controls check the dependencies and join
barriers. In the populated independent-filter case, FullScanSteps falls from
64,832 to 1,021, within the explicit 1,024-step bound.

Validation: build177 passes **100,620 parity tests / 274 documented skips** in
6m39s and **4,162 engine tests / 12 platform skips**, with zero failures. The 26
Python admission checks and historical reconciliation pass. Receipts are
`artifacts/m19-implementation/m19-parity177.trx`, `m19-engine177.trx`,
`m19-focused176.trx`, and `vector-round177/qualification.json`. C28 freezes
engine `2533a8ef098c440dd2ec92fbf97ca4e5391f58c6cdf004f1d8a0196d8eb9d504`.
The four supplemental diagnostics (`docs/performance/performance-m19-c28-tuples-exists.md`)
compare this engine with validated C27, separately from the unchanged 448 identities.
M19.3/.4 remain open, including tuple range bounds and the other unadmitted sources.


## Tuple range and original helper qualification through round 182

Matching consecutive index fields now bound row-value inequalities and BETWEEN,
following `whereRangeVectorLen` and the inclusive seeks in `wherecode.c`. The
full tuple remains a residual predicate. Mixed directions, incompatible affinity
or collation stop extension at the safe prefix; NULL tails retain their SQL
semantics. Sidecar metadata is created only for the chosen vector access path.
The scalar seek-term layout and covering fast path are unchanged.

All 27 new tuple-range companions pass, including strict/inclusive and commuted
bounds, rebinding, NULL tails, descending/reverse scans, equality prefixes,
correlated tail values, mixed-direction partial keys and WITHOUT ROWID primary
and secondary indexes. The broader 96-test round-180 selection also passes.
All 3,834 original `rowvalue2` and 95 `rowvalue9` assertions still pass.

`rowvalue4` now qualifies all 296 retained assertions and one individually
reviewed native graph exclusion. Its original ten index layouts and twelve
predicates use `lsort -integer $result`; admission matches each sorted assertion
to its exact adjacent SQL hash and preserves the complete typed multiset,
labels, duplicate counts and side effects. Unordered SQL elsewhere is unchanged.
The five original vector-bound SEARCH patterns pass independently. The combined
membership graph has a separate original-SQL companion under both WAL modes,
checking repeated/NULL RHS tuples, savepoint rollback and bounded actual seeks.
Python admission checks now pass 27 tests, including negative controls for the
new sorted-setup comparison.

A test-only `x_count`/`legacy_count` adapter follows `test1.c` overload, NULL,
step-error and final-error behavior. Its eight original/native comparison
assertions pass. This permits complete execution of `windowE`: 14/15 assertions
pass, with the remaining collation/index ordering failure still open. The
complete retained `analyze` source also qualifies: 39 original assertions plus
one named legacy `empty_result_callbacks` exclusion.

Full regression and range performance confirmation are recorded in the next
checkpoint; these focused receipts alone do not complete M19.3 or M19.4.


Round 183 completes full validation after tuple-range admission: **100,985 parity
passes / 276 named skips / zero failures**, **4,162 engine passes / 12 platform
skips / zero failures**, and 27 passing Python admission controls. C29's frozen
range, affected-family and common-control measurements are in the
[performance record](../performance/m19-parity-fixes.md#c29--consecutive-tuple-range-bounds).


## Window input ordering and RANGE boundaries through round 190

Original `windowE` (15 assertions) and `windowB` (68 retained assertions plus four
native coroutine-graph exclusions) now qualify. Each excluded graph has an
original-SQL, typed-row, actual scan/sort and reset companion under both WAL
modes. The original native graph remains independently checked. `window1` remains
open: 269 of 270 reached assertions pass before an unmapped optimizer control;
the remaining aggregate-ownership mismatch and later branches are not admitted.

The implementation follows `sqlite3WindowRewrite` input ordering and
`windowCodeRangeTest` monotonic frame cursors. Index/reverse/virtual input order is
proved separately from outer SELECT order. Compatible windows reuse traversal,
while incompatible orders still sort; diagnostics count the sorts actually run.
RANGE boundaries retain text/NULL keys and cap PRECEDING at the current peer
group. Tests cover low-memory spills, mixed storage classes, NULL ordering,
exclusions, changed collation callbacks before/after REINDEX and exact diagnostic
context. The initial failures and subsequent corrections remain in rounds
184–189; no upstream SQL or golden was changed.

Round 189 passes 30 focused window/manual-provenance tests. Full round 190 passes
**101,097 parity tests / 280 explicit skips / zero failures** and **4,162 engine
tests / 12 platform skips / zero failures**. Admission's 27 Python contract tests
and reconciliation also pass. Candidate C30 is frozen as
`fcda38578f2331d80e1e861245338c1bc6062c9a5470bd87a426dcd0a0f2d4af`.
Its performance checks are separate from this correctness qualification; a
repeated supplemental multiple-window regression remains under investigation.


## Window filters, optimizer controls and nested names through round 202

The test adapter now maps five native optimizer-disable bits to actual
connection-local managed paths: flattening, covering-index scans, transitive
constraints, predicate pushdown and skip scans. Masks replace prior state, as
in `test1.c`; unknown masks and unsupported enable/complement forms fail closed.
Controls check actual visits, prepared-statement stability, connection isolation
and invalid-mask atomicity. These controls do not extend the public API.

`windowpushd` now qualifies all 35 original assertions. Following
`select.c/pushDownWindowCheck`, a predicate can move below a window only when it
selects whole identical BINARY partitions. Aggregate partition expressions move
to HAVING; the outer residual remains. NULLs, NOCASE, global windows, different
frames, volatile callbacks, LIMIT barriers, rebinding and low-memory execution
retain independent typed-result/work controls. The failed round-195 experiments
and passing rounds 196/197 remain recorded. This newly optimized workload is an
opt-in performance diagnostic, separate from the established 448.

The original `selectD` now qualifies all 31 assertions, including both enabled
and disabled-flattening executions and every column label. SQLite `parse.y`
expands an unaliased leading parenthesized FROM list directly; `select.c`
represents a nested USING value separately from the qualified origins. PumaDB
now follows those rules instead of assigning one label to both identities.
This also preserves the original USING-list order and deeper duplicate suffixes.
The 24 focused label controls include explicit aliases, qualified stars,
NULL extension and a native error for a nested alias used as an origin star.
The broader rowid test caught an intermediate label regression in round 199;
round 200 passes all 73 selected metadata, query, window-filter and optimizer
controls after its correction.

WITHOUT ROWID diagnostics now name the actual table primary key and list every
skipped prefix as ANY(column), following `whereExplainOneScan`. Original
`without_rowid6` qualifies all 21 assertions. Round 203 also admits all 24
`skipscan2` assertions after the final narrowly reviewed numeric EQP-id
normalization. No result labels or SQL outcomes are normalized.

At round 203 the admission count is **302 sources / 86,817 retained assertions /
92 exclusions**. Manual equivalents are **159 originals / 318 WAL executions**.
Full round 202 passes **101,222 parity tests / 280 skips**, and **4,162 engine
tests / 12 platform skips**, with zero failures. Python admission and reconciliation
also pass. C33's serial performance runs and all confirmation measurements are
recorded in the [performance record](../performance/m19-parity-fixes.md).
M19.3/.4 remain open for the other mixed-file, optimizer and helper gaps.


## NULL constraints and correlated input gates through round 210

The original `notnull` and `notnull2` sources now qualify **114 retained semantic
assertions / 20 instruction-contract exclusions**. All excluded `Next` and native
VM-step assertions have manual equivalents under NORMAL and FULL: **20 original
assertions / 40 executions**. These preserve the exact native golden or step
bound, typed SQL results, full 1,000-row fixtures, populated nullable/type/duplicate
controls, reset/rebind, savepoint rollback and managed actual scan/progress bounds.
The original EXPLAIN bodies still execute. Generated native/managed counter
assertion bodies are separately hash-pinned; neither backend's counter is faked.

Round 206 exposed 14 actual-work failures: several ostensibly small filters
visited 1,001,000 rows. The fixes follow `select.c` tag-select-0220 and `expr.c`
`sqlite3ExprImpliesNonNullRow` / `sqlite3ExprCanBeNull`. WHERE-only proofs reduce
LEFT/RIGHT/FULL joins; schema NOT NULL facts cannot cross a remaining outer-join
boundary or a derived global aggregate. Projection expressions remain intact for
the NULL row synthesized by an empty aggregate. Pure outer-only correlated
predicates are bound at preparation and evaluated against the current outer row
and bindings before opening the inner input. The complete residual remains.

| Original work control | Before managed row scans | After row scans | After progress callbacks |
| --- | ---: | ---: | ---: |
| `notnull2-1.1.1.1`, impossible outer join | 1,001,000 | 0 | 6 |
| `notnull2-1.1.2.1`, nullable join control | 1,001,000 | 2,000 | 4,006 |
| `notnull2-1.2.1.1`, derived NOT NULL filter | 1,000 | 0 | 6 |
| `notnull2-1.3.1.1`, direct NOT NULL filter | 1,000 | 0 | 6 |
| `notnull2-1.4.1.1`, nested NOT NULL test | 1,000 | 0 | 6 |
| `notnull2-1.5.1.1` / `1.5.2.1`, correlated filters | 1,001,000 | 1,000 | 2,009 |

The nullable direct/derived/nested controls still scan all 1,000 rows. Native
VM-step counts remain a different unit and are recorded separately. The
correlated NOT NULL case still visits the outer input, whereas SQLite can avoid
it; propagation of outer schema facts into the nested filter remains a possible
optimization, not a claimed parity gain.

Round 208 preserves two failed supplemental controls whose callback-count
expectation incorrectly assumed SQLite would not hoist an outer-only expression.
The revised control depends on the inner row, so both engines must call it for
that row. Round 209 passes **50 focused tests**, including actual disabled-join
optimization work, outer NULL rows, OR/coalesce/NOT IN barriers, aggregate empty
rows, shadowed aliases, changed bindings and volatile callback counts. Python
admission passes **28 controls**, including counter-body/bound drift rejections.

Current admission: **304 source entries / 86,931 retained assertions / 112
exclusions**. Manual equivalents: **179 originals / 358 WAL executions**. Full
round-210 parity validation passes **101,406 tests / 300 named skips / zero
failures**, and **4,162 engine passes / 12 platform skips / zero failures**.
C34 serial timing is recorded in the [performance report](../performance/m19-parity-fixes.md#c34--null-schema-proofs-and-outer-only-input-gates).
It exposed a further NOT INDEXED join-order work gap, which remains open for
the next fix. M19.3/.4 remain open: the
known unadmitted-file review still has 91 entries, in addition to mixed/permutation
routing and two admitted-prefix suffixes.

## Unindexed residual selectivity through round 214

The C34 NOT INDEXED timing exposed a further quadratic join-order gap.
SQLite `where.c/whereLoopOutputAdjust` separates scan cost from output
cardinality; PumaDB now makes the same distinction for pure available residual
filters before costing nested loops. It retains physical scan cost and the
separate automatic/virtual/OR estimates. Both WAL modes preserve typed results
through bound OR alternatives and repeated resets: work falls from 1,001,000
rows to 1,000, or 2,000 when one alternative matches. Round 212 retains the
original failing control; all 115 focused controls pass in round 213.

Full round 214 passes **101,412 parity tests / 300 named skips / zero failures**
and **4,162 engine tests / 12 platform skips / zero failures**. It also qualifies
the four separate `schema4` manual executions: original native FTS3 goldens and
retained native/managed FTS4 behavior under NORMAL/FULL. Source admission still
requires the stateful mixed-file fixture adaptation and its counter checks.
C35's [serial measurements](../performance/m19-parity-fixes.md#c35--residual-filter-cardinality-before-nested-loops)
reduce the nullable NOT INDEXED join probe from about 4,932–4,997× to 3.98–4.10×.
The cumulative preparation and default-runtime FTS watches remain explicit.

## Quoted names, aggregate ownership and RETURNING through round 230

The original `triggerE`, `schema4`, `select7`, `returning1` and `subquery` sources
now qualify. Rounds 217/220/230 retain every failed earlier receipt. `schema4`
and `select7` preserve stateful FTS3/DQS original fixtures through separately
hashed retained replacements and native-original/native-retained/managed WAL
owners. Missing exclusion scope metadata rejected the first schema4 admission;
round 220 supplies it and passes. Unknown helpers still fail admission.

SQLite `resolve.c` retains quoted-token flags for unresolved-name diagnostics
and prevents quoted TRUE/FALSE from becoming literals. PumaDB now stores that
rare syntax fact beside the quoted spelling without enlarging ordinary name
nodes. `select7-6.6` and six direct DQS-disabled diagnostic companions pass.
`triggerE` uses actual engine shutdown/initialize operations with zero live
connections; its discarded native lookaside prelude is explicitly reviewed.

RETURNING fixes follow `trigger.c/sqlite3ExpandReturning`, `resolve.c` catalog
aliases and `build.c`'s `OP_FkCheck` before the output buffer is rewound:

- Virtual INSERT stars omit virtual hidden columns; ordinary generated columns
  remain visible. Expansion occurs once during preparation.
- Schema-table qualifiers bind to the canonical runtime frame without changing
  cached catalog names or adding per-row alias work.
- An invalid INSTEAD OF trigger takes precedence over an invalid RETURNING
  expression. Successful preparation keeps the established trigger lifetime.
- Immediate foreign-key violations reject the first Step before any output row.
  Deferred keys keep their autocommit/transaction boundary. Twelve direct native
  Step comparisons cover INSERT, UPDATE and DELETE; six were red in round 226.

The last defect escaped the final Tcl error golden but was rejected by the
independent typed trace in round 223. Round 230 admits all **90 returning1**
assertions only after that observation order matches. The fixture-only
`affinity(column)` helper reads actual bound metadata and remains unavailable to
ordinary connections and unsupported expression shapes.

Outer aggregate aliases now follow `resolveAlias/incrAggFunctionDepth`: copied
calls retain their original aggregate owner. Calls collected for one SELECT
share an accumulator regardless of the reference's lexical distance, preserving
volatile argument evaluation. A callback companion observed **8 versus native
4 calls** before the latter fix, and four on both afterward. Nested aggregate
arguments reject an aggregate owned by the enclosing aggregate's query while
independent inner aggregates and legal window arguments remain valid.

`subquery` admits **79 retained assertions / two exact-graph exclusions**. Four
manual executions preserve both native graphs and the original SQL under
NORMAL/FULL. Populated controls require one 2,048-row automatic index, a selective
`x11` lookup, and bounded recursive indexed work over 2,112 rows, with typed rows,
reset, rollback, counters and integrity. Its negative `t4i` plan invariant still
passes independently on both engines; only diagnostic representation is
normalized. Focused round 230 passes **32 tests**, and all **29 admission
contract tests** pass. The subsequent full-suite and performance checkpoint is
recorded separately; these focused results do not close M19.3/.4.

Full round 231 passes **101,697 parity tests / 305 named skips / zero failures**
(6m55s). The engine run then finds two failures (4,160 passing / 12 platform
skips), so frozen C36 is **not performance-qualified**. Its quoted-name record
formatting loses the spelling, and an older engine-only FK test assumes the
incorrect immediate-error boundary. The formatting fix restores the existing
record-copy/deconstruction contract. The FK fixture now explicitly defers its
constraint, with independent native interleaved-repair results in autocommit
and explicit transactions; the immediate-error cases remain covered separately.
C36 and its failed engine receipt are retained without benchmark claims.

C37 changes only quoted-name `ToString()` after that full parity pass; no SQL
binding or execution changes follow the round-231 parity run. Full engine round
232 passes **4,163 / 12 platform skips**, and **63 affected parity controls** pass
against the final C37 binary. Its frozen SHA-256 is
`a3e6de8dc30757a8504327b4588b60589bd2ec564d3df01bce5752fdd572c80e`.
The refreshed remaining-source selection is
`artifacts/m19-implementation/remaining-round231.json`: **86 known unadmitted
sources**, before the still-separate mixed-file/permutation and prefix-suffix
reviews. Round 232 refreshes six of those sources without claiming admission.

## Rounds 233–249 — HAVING work, attachment binding and WAL ownership

SQLite `select.c/havingToWhere` and `expr.c/IsConstantOrGroupBy` identify
BINARY group predicates that can filter input before aggregation. The red
round-233 controls observed **1,024 managed aggregate calls versus 64 native**;
the fix performs 64, including expression keys, explicit BINARY collation,
reset/rebinding and missing groups. Nonbinary groups, volatile functions,
correlated aggregates and empty global aggregation retain their original phase.
Outer predicates pushed into grouped derived inputs use the same proof. This
is preparation-time rewriting, with no added per-row evaluator or cache.

The complete `having` source admits **12 retained assertions / nine exact
program exclusions** in round 236. Eighteen manual executions check unchanged
native opcode/p1/p2/p3/p4/p5 comparisons and managed grouping work on both the
original and populated fixtures. Round 235's incorrect test comparison option
is retained; round 236 passes all **25 focused controls**.

`upsert1` admits **33 retained / two legacy count_changes exclusions** in round
237. Every mutation and subsequent SELECT remains executed, with exact
original/replacement SQL hashes. Four NORMAL/FULL manual owners independently
check the original native count row, all four final rows, counters, prepared
reset and savepoint rollback. The legacy output-row setting is not enabled in
the library.

`attach.c/resolveAttachExpr` exposed missing prepare-time argument binding.
ATTACH/DETACH now retain bound arguments on their own command type; ordinary
control commands do not grow. Bare identifiers keep their string contract,
while names, functions, scalar widths and child SELECTs resolve before Step.
The original malformed DETACH reports its missing table before RAISE. Short
database headers and competing WAL writers now expose SQLite's diagnostic
text. The URI bridge maps the existing public Uri option and checks decoded
fixture ownership before opening any file. It preserves original URI text,
mode/cache parameters, encoded names and literal `-uri 0` paths.

Importantly, `attach-3.13` was **not** a rollback-only difference. SQLite's
`OP_Transaction` acquires the target writer even for a zero-row mutation. Eight
independent NORMAL/FULL INSERT/UPDATE/DELETE controls failed in round 244
because PumaDB allowed another writer. Ordinary table mutations now enlist
before evaluating row predicates/arguments; views and virtual-table callbacks
retain their own transaction paths. The controls verify blocked callbacks stay
at zero, rollback releases ownership, reset succeeds, and counters agree.
Round 245 passes **63 focused controls**; round 247 passes **25 attachment and
source-ownership controls**. Preliminary test-construction failures in 238, 241,
243 and 246 remain recorded alongside the genuine red results.

The complete `attach` source admits **109 retained / three scope exclusions**
in round 249. Native retains EXCLUSIVE rollback-reader errors and the original
9,000-character shared-cache URI. Six manual equivalents check the retained
WAL reader visibility before rollback/commit and the entire private-cache URI,
rows, counters, reset and rollback. The source's successful WAL ATTACH is
followed by a reviewed DETACH so later database_list assertions see the original
fixture state; those later assertions pass unchanged. Round 247's misplaced
fixture adapter and round 248's rejected zero-SQL exclusion are preserved.
Only the pure legacy error-code getter omits its managed body; stateful bodies
and exact SQL hashes remain mandatory.

There are **83 known unadmitted sources** after these three admissions, plus
remaining mixed-file/permutation and prefix-suffix reviews. M19.3/.4 remain
open. Full-suite and performance results for this batch are recorded separately.

### Round 250–251 — writer reservation and statement rollback

The first full run of this batch found **24 failures** (101,882 passes and
319 explicit skips). Early writer acquisition incorrectly marked a proven
single-row write as having reached storage mutation. An ordinary ABORT
constraint error then took the transaction-abort path intended for a storage
failure without statement undo. This also erased rows inserted before the
failed statement and invalidated SQL savepoints. The failed TRX and log remain
in `artifacts/m19-implementation/` and this candidate was not benchmarked.

Writer reservation now retains schema/lock ownership without marking an
undo-free statement as having reached its first mutation. The existing mutation
paths still enlist at that boundary; statements requiring undo still capture it
before evaluating their bodies. This preserves both SQLite's early writer
ownership and its statement-versus-transaction rollback distinction. Twelve
new NORMAL/FULL controls cover UNIQUE, NOT NULL and CHECK errors, with and
without an earlier transaction write; they check rows, counters, integrity,
competing-writer BUSY, successful commit and retry. Round 251 passes **124
focused tests**, including the existing harness and savepoint failures.

The corrected full round 251 passes **101,918 parity tests / 319 explicit
skips / zero failures**, plus **4,163 engine tests / 12 platform skips / zero
failures**. Release builds without warnings, all 29 Python admission tests pass,
and reconciliation is unchanged. C38 freezes engine SHA-256
`f820676df21a3dd4ba434d29273cd9e43ad089f78f7334e3d4df8e43cd21dbde`
after those checks; performance receipts compare that corrected engine.

## Correlated automatic-index ownership, rounds 252–260

The fresh round-252 paired replay selected all 83 then-unadmitted sources;
none qualified. Native completed 82 sources (7,498 passing and 46 failing
assertions); PumaDB completed 83 (4,538 passing and 899 failing assertions).
Helper/branch and qualification failures remain failures even when a worker
reports completion. The updated `remaining-round260.json` retains these
receipts for the 82 sources left after the admission below. Mixed-file,
permutation and the two prefix-suffix reviews remain additional work.

`autoindex5.test` now retains all eight unchanged original assertions. SQLite
`where.c/constructAutomaticIndex` builds an independent derived input under
`OP_Once` and probes it with each correlated outer key. PumaDB now uses an
execution-owned bounded `EphemeralLookup` for that case, with separate owners
for simultaneously active statements. Ordinary equality excludes NULL keys;
`IS` retains them. Reset/rebinding rebuilds the input, and spill storage follows
the existing query memory budget. Truly correlated definitions stay separate.

Round 253 preserves the red work test: 33,792 managed callback invocations
instead of 512 for two active statements. The corrected controls cover memory
and spill, early reset, NULL/number/text/BLOB keys, NOCASE/BINARY probes,
rebinding and negative correlation. Round 256 retains the initial positive-EQP
failure; round 257 passes all original goldens independently but fails raw-plan
qualification. Only then was the existing `query-plan-text` profile scoped to
the exact positive index assertion. Round 258 qualifies and admits the source;
native's additional bloom/graph nodes remain in the raw receipts.

The first full round 259 reports **145 failures, 101,792 passes and 319 skips**.
Most are dependent owners of a real missing-key-binding crash in DML scalar
subqueries. The iterator now retains the existing join iterator's evaluated-key
fallback when a runtime plan has no prepared key ordinals; a new native-paired
mutation control covers repeated execution after changing the source values.
Two manual plan controls also reflected old diagnostic accounting: automatic
lookup matches are searches, and plan text now names the actual equality keys.
Their exact expectations now check the more precise diagnostics while retaining
the original SQL/native results, automatic build counts and spill assertions.
Round 260 passes **185 focused checks / two documented skips**, including all
original `with1` assertions and those controls. Complete revalidation passes
**101,938 parity checks / 319 documented skips**, plus **4,163 engine checks /
12 platform skips**, with zero failures. Release builds without warnings;
29 admission controls, reconciliation and scope drift checks pass. C39 freezes
`3ab2d0d9c574b441e598cde26e4dfac6d4a1aafd35451cb0b6bbbe773c3ffb16`
for serial performance measurements.

The same candidate removes a duplicate pager entry from early writer reservation.
An explicit mutation-started flag preserves the validated SQL ABORT versus
storage-failure rollback distinction. Round 259 passes all 177 focused controls
and **4,163 engine tests / 12 platform skips**, but its failed full parity run
prevents a candidate freeze or a performance claim at that point.

## View affinity and schema boundaries, rounds 261–263

Round 263 qualifies all **122 unchanged `view.test` assertions**, with no
exclusions or result profiles. The ledger reaches **314 source entries /
87,451 retained originals / 131 exclusions**, alongside the unchanged separate
198-assertion manual ledger. `remaining-round263.json` tracks the 81 known
unadmitted replay sources; it is not the complete scope boundary.

SQLite `sqlite3SubqueryColumnTypes` distinguishes expression affinity NONE from
an ordinary untyped column's BLOB affinity. PumaDB now preserves that bit through
view, derived-table, CTE, bound-name and runtime-row metadata. It fixes original
text/aggregate comparisons and VALUES-CTE IN comparisons without applying
affinity to stored result cells. Mixed compound view metadata reports BLOB;
physical CTAS declarations still omit a BLOB type, as `createTableStmt` does.
Twelve native-paired, rebound controls retain ordinary untyped-column cases
beside computed aggregate/arithmetic cases.

The bridge maps the public view-enable setting and parses Tcl boolean spelling.
Disabled persistent views retain the native named diagnostic; temporary views
stay usable. View-column nesting uses the expression limit. The first added
limit test found a further difference: after successful resolution at limit 8,
native permits a later limit-7 prepare using the resolved column metadata.
`view-nesting-native261.json` preserves that sequence. A catalog-generation
resolution marker reproduces `Table.nCol`'s limit behavior without caching
executable bindings. Failure cleanup and subsequent successful preparation are
tested. Round 261 preserves its one failure before this correction.

DROP resolves the shared table/view namespace and diagnoses wrong object kinds
and qualified missing names at preparation. CREATE INDEX rejects views before
binding columns; malformed view column lists retain native diagnostics. DROP's
real statistics deletion is authorized at preparation, and dropping statistics
tables remains allowed. Normalized invalid view schema SQL is rejected by schema
reload, preserving native CORRUPT and rollback rather than an earlier generic
syntax error. Seven native-paired controls check error phase and unaffected rows.
Round 262 preserves the initially incorrect qualified-name formatting; round
263 passes **90 focused checks** and the complete original view source.

To address C39's measured 1 KiB automatic-index spill regression, temporary
lookup pages now scale from 512 bytes up to the existing 4 KiB layout. This lets
one dirty page fit the existing half-budget; budgets of 8 KiB and above keep
4 KiB pages. Four new storage controls cover duplicate/collated keys, overflow
payloads, misses and cleanup at 1/2/4/8 KiB. The complete engine suite passes
**4,167 tests / 12 platform skips / zero failures**. Full round 263 passes
**102,083 parity tests / 319 documented skips / zero failures**. C40 freezes
engine SHA-256 `02b488295413e288b53b2cb79c4d7132507e8e5524a84362e7bcddc84a8faa1e`.
Two reversed C39/C40 diagnostic pairs reduce the 1 KiB spill workload's managed
time by **73.1% / 74.3%**, with slowdown **7.079 / 7.866×** and first-row time
**1.4621 / 1.3976 ms**. The ordinary-memory control stays **2.778 / 2.716×**;
its managed changes are **+19.6% / +2.5%**, so the isolated first-pair increase
remains visible. These two supplemental workloads do not change the 448-case
denominator. Broader affected/common controls are recorded separately.

The additional routing inventory (`additional-routing263.json`) lists 291 audit
routes outside that 81-source replay list, including later API/storage/optional
families and still-unported core SQL. Three sources already have complete manual
owners (`changes`, `expridx2`, `where6`); absence from `admission.json` alone is
not missing ownership. The remaining routes, feature guards, mixed branches and
prefix suffixes require review before M19.3/.4 can be checked complete.

## Table definition boundaries and wider SQL routing, rounds 264–266

The 13 new native-paired table controls initially all fail (round 264). SQLite's
`sqlite3ExprIsConstantOrFunction` accepts constant function syntax in DEFAULT
without resolving the function. Resolution occurs only when INSERT or a
NOT NULL REPLACE path uses that default. PumaDB now follows that distinction:
unused unknown/aggregate/wrong-arity defaults no longer reject CREATE, explicit
values or unrelated UPDATEs; used invalid functions fail during preparation.
The constant walk still rejects names, parameters, subqueries, RAISE, FILTER and
OVER where native does. Native probe receipts retain scalar DISTINCT/ORDER BY,
empty-IN folding, deferred function registration and REPLACE error boundaries.

`parse.y` treats deferral as a separate column constraint; `build.c` updates the
table's most recent foreign key. Standalone and repeated clauses now retain
those semantics, including NOT DEFERRABLE resetting an earlier deferred state.
Inline REFERENCES cardinality errors keep the native column/table diagnostic.
DROP follows `OP_Destroy`'s connection-wide active-reader protection, including
other attached schemas; creation while reading remains allowed.

Round 265 passes all 13 new controls and **95/96** original `table.test`
assertions. The last failure reveals a real CTAS difference: native reserves
an all-NULL sqlite_schema row before running SELECT, then overwrites it with
the finished definition. PumaDB now reserves that actual row and root within
the statement's existing undo scope. Controls cover main/temp/attached schema
visibility, reads of a different schema, rollback after expression overflow,
preserved explicit-transaction rows and successful retry. Round 266 passes
**58 focused table/view controls**. Broader validation is still pending.

The additional round-266 replay selects 32 full sources, including `table.test`,
from the wider SQL/schema routing inventory. It preserves unsupported-helper,
semantic, exact-diagnostic and resource failures separately. In particular,
the entire generated `rowhash.test` population completes (10 assertions); the
native `sort3.test` run hits the slow lane's resident-memory budget and remains
incomplete. This replay does not silently narrow the applicable corpus.

Thirteen reviewed whole-source guards are now separately recorded in
[`source-guards.json`](../../tests/PumaDB.SqliteParityTests/UpstreamM19/source-guards.json):
12 STAT4-only files are outside all three frozen build profiles; `alias.test`
unconditionally returns before its proposed future expectations. Each records
the original source and guard hashes. `tools/m19/source_guards.py --check`
detects source/profile drift. These reviews add **zero passing assertions and
zero skipped assertions**; they do not turn zero-case execution into admission.

Round 266 qualifies four complete sources: `aggerror` (6), `e_dropview` (48),
`rowhash` (10), and `table` (96), for **160 retained originals and no new
exclusions**. The ledger reaches **318 entries / 87,611 retained / 131 excluded**.
The other 28 selected sources remain open; `failure-inventory268.json` preserves
all 1,375 failed native/managed assertion receipts from that replay.
`remaining-round268.json` merges those pending sources with the earlier replay
list and removes admitted sources and separately reviewed guards: **107 known
unadmitted replay sources**, with their original receipt provenance. Additional
mixed-file/permutation routing remains outside that list.

Five added default-limit controls expose three failures in round 267: function
argument limits and two expression-height boundaries. The constant syntax walk
now enforces both without prematurely resolving functions. Round 268 passes all
**63 table/view controls**. Literal defaults avoid the recursive rewrite's
closure allocation. Full-suite and performance confirmation remain pending.

The full round-268 engine run passes **4,167 / 12 platform skips**; all 29
admission controls and reconciliation/scope/guard checks pass. The paired guard
replay executes zero assertions in all 13 reviewed sources; qualification
correctly admits none. Full parity268 records **102,282 passes / one failure /
319 skips**. The one failure is a stale managed-only RTREE diagnostic mapping:
both the unchanged upstream golden and native now agree with PumaDB's quoted
duplicate-table name. Removing that obsolete mapping changes no engine code or
original expectation. Round 269 passes both original RTREE owners and all 40
new table controls (**42 focused passes**); a clean full rerun is in progress.

### Round 269–273: C41 validation and the next boundary controls

Full `parity269` passes **102,283 / 319 skipped / zero failed** after removing the
obsolete RTREE quote adaptation identified by `parity268`. C41 is frozen at
`e461f2dbe86cc0992aefe96930a0e0552860efd543526e76af22e98596148650`.
The engine suite remains 4,167 passed / 12 platform skips. The incremental
performance receipts in rounds 270/271 compare C40 and C41 without other builds
or tests running; neither the 199 affected scenarios nor the 28 common controls
has a repeated >10% managed-time or ratio alert.

New native-backed boundary controls (`boundaries272`) reproduce **62 failures /
8 passes**, including local trigger order, incoming-key validation, DROP with
SET NULL/SET DEFAULT/CASCADE, deferred missing-parent COMMIT, and suspended
RETURNING root ownership. The first fix passes 64/70 in `boundaries273`; three
remaining assertions incorrectly compared provider-wrapped messages to raw
messages, and three require the established explicit dual error phase: native
compiles trigger bodies at prepare; PumaDB binds them at Step, before any outer
row or trigger side effect (see `TriggerProgramTests` and `PrepareDmlTriggers`).
Neither native expectations nor original-source assertions were altered.

### Rounds 274–276: trigger/FK fixes and complete-source replay

The 70 native-backed boundary controls pass in `boundaries274`. The new Tcl
adapters pass all 37 adapter tests (`adapters275`): literal `exec_printf` retains
batch mutations, first-row metadata, NULL spelling, cells and real SQL errors;
its native calls are independently traced. Nonliteral formats and encryption
calls still fail closed. `types` uses only the exact empty-key non-codec prelude;
`join8` uses the already-tested series fixture with all eight 256-row inputs.

The complete five-source `boundary-sources276` replay qualifies **e_droptrigger
(66) and laststmtchanges (27)**, adding 93 original assertions with no exclusions.
The other complete replays remain open: e_fkey 925/930 (three fixed EQP goldens
and two legacy ALTER assertions), join8 104/108 (bloom work plus three USING
ambiguity errors), and types 51/55 (four raw B-tree record-size helper assertions).
Native passes all five complete files. The dynamic e_fkey assertions were flagged
for paired trace review; that review below distinguishes their actual SQL from
the helper's misleading name.

Round 278's full engine run caught six virtual-table DROP regressions
(4,161 pass / 6 fail / 12 skips). `OP_Destroy` compares active readers against
`nVDestroy+1`: a module's outer destruction program must not block its own shadow
DROP statements. The correction marks only the active destruction scope, clears
it in `finally`, and leaves unrelated suspended readers/writers protected. Six
native-backed FTS4/FTS5/RTREE controls cover both other readers and RETURNING
writers; round 279 passes all **113** boundary/adapter controls. The Release
solution builds with zero warnings/errors. Full engine/parity confirmation is
required before freezing C42; the failed round 278 remains preserved.

### Rounds 279–286: affected foreign-key columns

Full `engine279` passes **4,167 / 12 platform skips** and `parity279` passes
**102,458 / 319 explicit skips**, with no failures. Further native probes
(`schema-native280`, `fk-native281`, `fk-native284`) expose a narrower preparation
rule: an UPDATE, including an UPSERT UPDATE arm, binds only foreign keys whose
actual columns may change. An INSERT arm still checks its outgoing keys. A
possible REPLACE deletion must also bind the conflicting row's keys.

The first 18 paired controls produce **7 failures / 11 passes** in round 282.
Following `fkey.c`'s `fkChildIsModified` and `fkParentIsModified`, preparation now
filters untouched keys, including malformed references to an absent parent
column. Cascades skip untouched parent keys before constructing comparison
rows or scanning children. FK-off preparation retains its early return. Twelve
additional native controls protect UPDATE/REPLACE with changed and unchanged
unique keys, and eight controls exercise cached child-index binding.

Round 285 passes **114** affected-key, trigger, FK and active-DROP boundaries.
The complete Release solution builds with **zero warnings/errors** in round
286; `engine286` again passes **4,167 / 12 platform skips**. Full `parity286`
passes **102,496 / 319 explicit skips / zero failures** in 9m39s. Candidate C42
is frozen for separate affected-family and common-control measurements.
The failed native probe 283 is retained: its setup
enabled FKs before inserting through a declared REPLACE constraint; corrected
probe 284 loads that fixture with FKs off and tests the intended UPDATE boundary.

Reviewing `e_fkey.test` lines 27–35 and the retained round-276 SQL events resolves
one routing concern: its local `eqp` helper does **not** prepend EXPLAIN. The six
`e_fkey-26.[2–4].[1–2]` assertions execute actual empty-table mutations with empty
goldens, not query-plan comparisons. Their original SQL, completion, counters
and native traces remain retained; no plan normalization or exclusion is needed
for those six assertions. The three literal EXPLAIN assertions 25.3/27.3/27.4
still need independently observed managed work equivalents.

### Rounds 289–303: schema/parser, outer joins and original FK work

Native schema-limit probes and the original source replay exposed four retained
boundaries. Persisted CREATE SQL now validates the exact UTF-8 tail after its
final semicolon, including whitespace/comments; public first-statement/tail
preparation is unchanged. Schema object limits include the schema table and
WITHOUT ROWID's implicit primary index and abort excess DDL before publication.
Raw index term limits run before WITHOUT ROWID folding, with native error
precedence. FK and CTE identifier-list diagnostics match `build.c`/`parse.y`.
RIGHT/FULL queries reject ambiguous unmerged left USING names as
`select.c/sqlite3ProcessJoin` does, while ordinary LEFT joins retain compatibility.

The new native/managed boundary controls initially report **50 failures / 84
passes** (291). After the first fixes, round 293 catches three diagnostic-order
errors (151 passes); corrected round 294 passes all **154**. The B-tree adapter
uses a real independent pager/cursor and actual payload lengths, including the
500,004-byte overflow fixture. It exposes an outstanding integral-REAL storage
packing defect in `types-2.2.3`; that golden is not excluded or rebased.

All 18 added manual WAL executions pass in round 297, with their provenance
control (19 total). Round 296's four failures caught native auto-vacuum setup
after the first WAL header had already been created; moving that native setting
before WAL restores the original 5KiB goldens. The full source replay 298 admits
all retained `createtab`, `join8` and `parser1` assertions. Its FK goldens pass,
but the typed trace exposes missing TEMP visibility after ALTER. Native probe
299 and red controls 300 (3 failures / 1 pass) locate the effect in `alter.c`'s
TEMP schema rewrite/check. Successful table/column rename and column DROP now
open the real temporary schema. ADD COLUMN retains its prior behavior. Round
301 passes **170** boundary/adapter controls. Full `e_fkey` replay 302 qualifies
all **925 retained / 5 reviewed exclusions**, including complete subsequent
fixture state and counters. Original native executes all 930 assertions.

These admissions add **1,107 retained originals and 11 explicit exclusions**.
The separate nine-assertion manual mapping adds 18 WAL executions. M19.3/.4
remain open; the REAL packing defect and remaining replay/helper/optimizer
sources are not certified by these additions. Full-solution build 303 succeeds
with zero warnings/errors; full engine/parity and C43 performance receipts will
be recorded after they finish.

Full engine303 passes **4,167 / 12 platform skips**. Full parity303 records
**103,618 passes / 118 failures / 330 skips**; all 118 failed owners share one
original `alter-1.8.7` failure. The new top-level index resolution had lost the
owning attached schema while ALTER reparsed an unqualified stored CREATE INDEX.
`build.c` retains that owning context, with TEMP shadow precedence. Round 305's
first companion fixture incorrectly expected native ALTER to accept a TEMP
shadow with incompatible columns; the expanded twelve-case matrix retains
native's actual rejection as well as successful main/attached bindings.
Corrected round 306 passes **125** parser/join/admission controls.

The targeted complete replay 307 qualifies all **17** selected sources (16
ALTER/schema files and the FK source): **2,176 retained / 27 reviewed
exclusions**, with no open files. This is focused correction evidence for the
failed full run, not a claim that parity303 passed. Release build308 has zero
warnings/errors. C43's frozen engine SHA-256 is
`cc6d72065fd2a053ab72a3f3bd459fbe5c26a165e687a36fdb4db29e29a873c5`.
`remaining-round304.json` retains **101** previously attempted, unadmitted source
files, with historical receipts explicitly labelled; the additional routing
inventory and untested permutations remain separate.

## C44 — REAL-affinity records and fresh remaining-source replay

Original `types-2.2.3` exposed a REAL-affinity `0.0` record occupying ten bytes
instead of SQLite's two. The stored-record encoder now selects integer serials
only for REAL-affinity fields with exact values in the six-byte integer range.
The generic codec keeps REAL serial 7, preserving BLOB/STRICT ANY and expression
value types. Index keys compact only mapped REAL-affinity columns. The same
native affinity path also canonicalizes negative zero before RETURNING and
BEFORE/AFTER trigger reads; explicit REAL casts and BLOB/ANY retain negative zero.

The first companion incorrectly required identical physical bytes after every
expression-index update. SQLite's intervening OP_RealAffinity can change
MEM_IntReal back to MEM_Real, so either representation is valid for a REAL column.
The corrected companion compares complete stored fields, normalizing only those
explicit REAL-affinity ordinals, and independently opens checkpointed PumaDB
files with native SQLite to check table/index values and integrity. Exact wide
record-byte controls and the original payload-size goldens remain unchanged.
All red/partial receipts 311–314 are retained; **18 controls pass in 315**.

The complete 101-source replay `remaining316` admits **all 55 original types
assertions**, with no exclusions, after original-golden and typed-trace checks.
The other **100 sources remain open**. Its native resource failure and incomplete
helper/legacy runs are retained; `failure-inventory316.json` records current
failed commands, expected results and errors. This inventory is separate from
the additional unattempted mixed-file routes and permutations.

Release build317 succeeds with zero warnings/errors; engine318 passes **4,167
tests with 12 platform/opt-in skips**. Frozen C44 engine SHA-256:
`db4c007b9c7c1da008ecb3572cb0048150bf0c4f75e7b93fac33cdd7688d4556`.
Full parity319 passes **103,821 tests / 330 explicit skips / zero failures** in
9m47s, including complete confirmation of the earlier attached-index correction.
Matched codec, affected-family and protected common-control performance checks
are complete. The [performance record](../performance/m19-parity-fixes.md)
preserves the alternating-NULL encoder alert and subsequent confirmation and
identical-binary histories; no performance conclusion is inferred from the
correctness passes.

### Rounds 323–345: VACUUM, CHECK and window-aggregate boundaries

The new invalid-output and stored-schema controls expose nine VACUUM failures
in round 326 (five companion passes). Following `vacuum.c`, the managed rebuild
now validates stored table SQL before index SQL, reading actual schema records
instead of potentially stale cached definitions. VACUUM INTO validates an
existing destination before compiling the source. Both durability modes,
ordinary/INTO, exact lexical errors, unchanged source/output bytes, subsequent
repair and integrity are covered. This is syntax preflight, not a claim to
reproduce every possible semantic error in arbitrary corrupted schema SQL.
Round 328 passes all 32 VACUUM/REAL-storage/API-contract controls.

The complete round-329 replay admits `e_reindex.test` (114 retained plus one
diagnostic-contract exclusion) and `misc5.test` (37 retained plus one open-phase
exclusion). Independent owners retain both exact integrity diagnostic lists,
missing/orphaned keys and complete REINDEX repair; invalid-file owners retain
the original 29-byte payload, error code/message, documented API phases and no
sidecars. Neither native assertion is rebased. `misc4-7.1` now passes; its four
legacy-prepare failures remain open.

`check.test` uses two legacy double-quoted string literals in one CREATE fixture.
The scoped bridge changes only those two spellings, checks exact original and
replacement SQL hashes, and preserves all subsequent statements. Its independent
original-native/strict-native/managed owners pass under both WAL modes. Complete
replay333 then exposes two retained bugs: missing stored CHECK functions used the
wrong error, and database qualifiers were incorrectly resolved in CHECK clauses.
Round 337's added controls fail seven cases and pass seven. The fix follows
`expr.c` function code generation and `resolve.c`'s CHECK/partial-index rules:
affected CHECK functions are validated before writes, while untouched UPDATE
columns and ignored checks remain exempt. Only syntax identities are cached;
registrations are looked up again on binding. CHECK/partial-index database
qualifiers are ignored while table/column identity and stored SQL are retained.
Round 340 qualifies **108 retained / one reviewed exclusion**, all 109 original
native goldens passing. The erroneous test compilation in round 336 is retained.

Native probes 339/341 explain `window1-59.1`: `window.c` does not lift an outer
aggregate out of a scalar subquery when an intervening window rewrite leaves it
without its owning aggregate frame. Reversing the window order or using matching
frames can make the query valid. Round 342 records six failures and eleven
passes. Cold validation now follows distinct native window-frame groups and
built-in frame coercion, reusing existing expression comparisons; queries without
outer aggregates do not enter that walk. Round 344 passes **40** CHECK/window
controls, including function removal/re-registration, explicit/default NULL
ordering, window-order reversal and compatible/incompatible frames.
The exact original prefix through `window1-59.1` passes **267/267** on both
engines in round 345. Its later optimizer-control suffix remains open and this
prefix is not added as whole-file admission.

M19.3/.4 remain open. These three new complete-source admissions do not resolve
the remaining optimizer work assertions, legacy stateful fixtures, native helper
adaptations, large sorting workloads or unreviewed mixed-file/permutation routes.

## C46 full validation and performance checkpoint, rounds 346–349

The frozen C46 engine is
`5b6454b57bc0638b489f3bf8fdb9e58b35e566503bba5c8dd61c88c37b272d4b`.
The complete engine suite passes **4,167 tests / 12 platform skips**, and the
complete parity347 run passes **104,134 tests / 333 documented skips**, with
zero failures. The latter includes the complete admitted CHECK source and all
current manual provenance/negative-admission controls. Inputs remained fixed
through that run; subsequent unadmitted test work is not part of its evidence.

The C45/C46 affected comparison contains 199 scenarios and no repeated >10%
managed-time or ratio alert. The 28 common controls use C43 as their baseline
to retain earlier watchpoints. They also have no repeated >10% alert, and all
seven indexed-write controls are below 1.063× in both pairs. The changed-rowid
control is **1.0506/1.0627×**, so its prior one-pair 1.2568× result does not
repeat. FTS default-runtime samples still show large phase-dependent variation,
and the expression-index and RTREE range controls have smaller repeated
increases above 5%; every raw observation remains recorded. Codec confirmation
is separate. These overlapping subsets are not a new 448-scenario sweep.

## Rounds 350–362: stored CHECK functions and owned window fixtures

The new CHECK differential controls exposed missing zero-argument `f(*)`
normalization, registered REGEXP binding and unreachable-function validation
in CHECK predicates. The fix follows conditional code generation in `expr.c`;
scalar expressions keep their separate semantics. All 14 focused controls pass
(353/356). Full engine validation 357 caught an extra observable argument-list
read introduced by normalization; that change was corrected and 358 passes
4,167 tests with 12 platform skips. The failing receipt remains.

The `test_window.c` fixture now uses owned public window registrations, original
Tcl state and text callbacks. Error tests exposed eager whole-partition result
delivery, including compatible callbacks and early LIMIT. Callback cleanup and
window-final error behavior are checked separately from ordinary aggregate final
errors. The original complete `window5.test` passes all seven native assertions,
with six retained managed assertions and one explicit C-null-pointer misuse
exclusion. `window-fts361` retains the complete source and binary receipts.

The `orderby7.test` FTS3 fixture has ten independent manual-equivalent owners,
each in WAL/NORMAL and WAL/FULL. The complete original SQL/goldens run against
native FTS3, then against native/managed FTS4 with only the module token changed.
Every result, duplicate, DISTINCT/MATCH join, ordered output, reset, table state
and integrity result agrees. Counter histories are separately exact: native FTS3
`6/21/6`, native FTS4 `6/35/6`, PumaDB FTS4 `6/29/6` for
`changes/total_changes/last_insert_rowid`. SQLite's `fts3_write.c` calls
`fts3UpdateDocTotals` per FTS4 update; PumaDB `FtsModule.Flush` writes totals once
at flush. Seven inserts therefore account for the six-write difference. The
documented module-logical counter boundary is retained rather than fabricating
physical writes. All 20 equivalents pass in 356; the ten original source cases
are explicitly excluded from direct FTS3 comparison and mapped to these owners,
not counted as retained direct assertions.

Admission after 361: **330 source entries, 89,131 retained assertions and 156
admitted exclusions**, plus **220 manual originals / 440 WAL executions**.
M19.3/.4 remain open: these new owners do not close the remaining optimizer,
legacy fixture, helper or semantic sources. The shared-window work following
361 still requires final full validation and performance measurement.


### Rounds 1133–1147: split NULL traversal, trigger phases and primary-key work

The original `nulls1.test` now passes all **119 assertions**, with zero exclusions
(1136 native/managed execution, qualification 1138). SQLite's `WHERE_BIGNULL_SORT`
splits the first varying index field into NULL and non-NULL ranges. C95 applies
the same bounded traversal after scalar, IN and skip-scan prefixes, in either
direction. It keeps tuple-IN, range-bound and unproved order cases on their
existing paths. Reverse reads stream spilled key sets instead of buffering them.
Focused controls cover covering/noncovering and WITHOUT ROWID storage, collations,
stored expressions, REAL affinity, NULLs, rebind/reset, LIMIT/OFFSET, spill budgets,
mutations and rollback. The engine suite passed 4,283 tests / 12 platform skips
in 1137. Performance qualification is recorded separately when complete.

Full parity 1139 passed **108,963 / 583 skipped**, with eight failed source owners
from `triggerG.test`: two original assertions exposed a newly introduced error
phase regression, so all eight source owners failed admission. C94's trigger
syntax check rejected an oversized hexadecimal value at CREATE instead of when
the stored body was used. The C95 correction follows `parse.y` and
`expr.c/codeInteger`: syntax-only literal placeholders leave the original SQL
untouched; ordinary compilation still checks the full value. Trigger binding
retains PumaDB's established first-Step boundary before outer writes, versus
native preparation. Focused red 1141 and green 1143 retain both boundaries,
unchanged direct SELECT errors, invalid conflict-target syntax and empty tables
after failure. Original `triggerG` passes all eight assertions again. The full
1139 failure receipt remains intact; 1143 is a focused confirmation, not a new
full-suite result.

`intpkey.test` passes all **107 native assertions** and **87 retained managed
assertions** in 1144/1145. Twenty exact native search-counter checks have explicit
boundaries; their SQL still executes in the original harness. Forty independent
WAL owners preserve every expanded setup/mutation/error call, original typed
rows and changes counters, then check real indexed equality/range work, a
2,048-row larger population, reset and rollback. They never fabricate the
private counter. Receipt 1141 initially caught text-encoding representation
mismatches in the new owner; strict UTF-8 conversion fixes the receipt adapter,
without changing any SQL or expected value. All forty owners pass in 1143.
Qualification 1144's raw EQP node-ID mismatch is retained; qualification 1145
admits only after the exact original equality-search pattern independently
passes on both engines. Unknown search-counter calls still fail closed.


Round 1147 passes **355 / 20 named exclusions** across original `nulls1`,
`intpkey`, `triggerG`, the full adapter controls, manual provenance and focused
NULL/primary-key owners. Release build 1146 has zero warnings/errors. C95 is
frozen and its independent NULL, 183 affected and 28 common performance receipts
are 1148/1149/1150; the linked performance report preserves preparation costs,
threshold losses and one-process timing increases as well as execution gains.


### Rounds 1151–1159: reverse grouped scans

C96 follows `select.c/orderByGrp` and `wherePathSatisfiesOrderBy`: a complete
GROUP BY/ORDER BY match can consume a reversed index. Covering aggregate and
percentile scans now seek and advance in that direction, retaining bookmark
restoration after suspended output. General noncovering and rowid paths use
the existing reverse access iterator. The result pipeline consumes the proved
order directly. Partial proofs and explicit nonstandard NULL placement keep
their separate result sorter; forward grouping retains its existing loop.

Sixteen new reverse cases fail in 1151. Round 1153 initially still found sixteen
redundant sorts because the result pipeline consumed only forward properties;
1154 fixes that dispatch and passes all 77 selected controls. The expanded
1156 run passes **162 tests**, including specialized median, NULL groups,
mixed directions, covering/noncovering and WITHOUT ROWID layouts, range bounds,
LIMIT/OFFSET, resets and writes between results followed by rollback. Full engine
1158 passes **4,283 / 12 platform skips**. Original `orderbyA.test` qualifies
all **98 assertions**, with zero exclusions, in 1155. C96 source/engine freeze:
`2972320c6233859e728db59ea530a7db670b0b310ef16259485ff7d7c82262eb`.

The `whereL` test-helper registration is now reviewed: none of its SQL invokes
the optional `test1.c` functions. The existing public value-conversion fixture
is tested for that source while original builtins are unchanged. Replay 1152
executes all **27** originals: **23 pass**, and four planning/work graphs stay
open. Literal/parameter propagation and the compound view still need actual
bounded-work fixes; these failures have not been converted into admissions.


C96 performance receipts 1159–1163 retain the reverse covering/median/mixed-order
execution gains, stable forward control, preparation costs, initial backup alert
and its smaller +6% repeat watch. The common-write follow-up does not reproduce
the all-values UPDATE increase; an isolated changed-rowid threshold loss remains
visible. Full paired tables and counts are in the [performance record](../performance/m19-parity-fixes.md).

### Rounds 1165–1167: flattened scopes and random rowids

Eighteen new WAL-mode cases fail in 1165. C97 preserves resolved source identity
when flattening a view would expose a conflicting hidden rowid or base column,
following `select.c/substExpr`. Ordinary nonconflicting names retain their path.
The rare maximum-rowid fallback now uses the selected VFS entropy source,
SQLite's positive 62-bit mask and 100-attempt limit (`vdbe.c/OP_NewRowid`).
Normal allocation and AUTOINCREMENT exhaustion retain their existing hot paths.
The managed entropy stream is not claimed to reproduce SQLite's internal PRNG.

Focused 1166 passes **104 tests**, including invalid/ambiguous name controls,
filter/group/order/having bindings, savepoint rollback, rowid endpoints, success
on the hundredth attempt, exact exhaustion and untouched ordinary allocation.
Original replay 1167 passes **248/248 native** and **145/248 managed**: both actual
view-binding defects are fixed; two private-counter and 101 PRNG-helper assertions
remain open for explicit fixture/work mapping.


Rowid admission 1177 retains **246 originals and two named native-counter
boundaries**; four independent WAL owners replay all 98 prefix SQL calls and
check original typed rows/counters, bounded indexed joins, larger populations,
reset and rollback. All 101 original PRNG assertions execute through real managed
inserts, with a test-only VFS entropy stream for the private native save/restore
controls. The comparator verifies all 100 distinct positive 62-bit allocations,
each count and counter, initial ordered rows, and final SQLITE_FULL; only the
independent random values are normalized. Thirty-six admission contract tests
pass, including missing-iteration, duplicate/out-of-range rowid, wrong counter,
changed SQL/binding, wrong-row and false-success negative controls.

Receipts 1168 (stale worker), 1173/1174 (exact Tcl error spelling), 1175 (row
observer ordering), and 1176 (test counted the setup PRAGMA row) remain intact.
1175 exposed a harness defect: buffered eval emitted typed rows after all nested
callbacks. The worker now reports each row immediately after Step, before the
next callback, while retaining eval's buffered return values. It does not change
production execution or normalize away the ordering difference. The original
source now passes complete native/managed trace reconciliation.


Round 1178 passes **377 tests / two named exclusions**, including all admitted
rowid owners and the complete adapter suite; engine 1180 passes **4,283 / 12
platform skips**. C97 is frozen as
`8e5f55261ae624fb6c54f61a6b8cd75aad2672d883f7702ffb9038b878d13180`.
Affected/common receipts 1182/1187 retain protected read/write timings. The
index-creation alert in 1182 does not reproduce in isolated maintenance 1184;
all raw timing and native-normalized threshold changes remain recorded.

### Rounds 1181–1189: constant equality chains

Eight new work tests fail in 1181. C98 follows `select.c/constInsert` and
`propagateConstantExprRewrite`: immutable parameters and pure builtin constants
can propagate through equality chains. Added predicates retain original
residuals and cross differing affinities only into numeric comparisons; TEXT
and BLOB destinations still require equal affinity. Explicit collations,
casts/subtypes, application callbacks and volatile expressions retain their
original boundary. Range propagation keeps its equal-affinity rule.

The changes remove unnecessary sorts and skip the large unindexed input when
an earlier unique key is absent; bound equality reaches both UNION arms.
Round 1185 passes **116** focused controls, including 450 original/commuted
SQL combinations per WAL policy across all 25 affinity pairs, numeric extremes,
NULL/BLOB/text, NOCASE, duplicate values, parameter reset and rollback. The
first callback companion in 1183 expected identical deterministic invocation
counts; native propagation calls its deterministic function three times while
PumaDB retains its existing once-per-execution constant cache. 1185 verifies
those separate existing counts and exact volatile/short-circuit counts. No
production callback behavior was changed to satisfy that test.

Four manually mapped original whereL graph owners pass in 1189. Native retains
both exact original empty-schema graph goldens; PumaDB retains actual bounded
coroutine searches and the same volatile scan/two unique seeks/sorter, with
populated, binding, reset and rollback companions. The graph layout is the
explicit boundary; query results and execution work are not excluded.


Original whereL replay 1190 and qualification 1192 admit **25 retained assertions
and two exact-graph boundaries**. The initial qualification 1190 remains recorded:
it rejected the newly reviewed source until its exact-plan adapter was added to
the source-specific allowlist. The four original graph owners plus all new
constant-propagation controls and manual provenance pass in 1189 (17 tests).

Full Release parity 1195 passes **109,554 tests / 607 named skips / zero failures**
on C98. This includes every currently admitted source and inherited suite owner;
it does not admit the 43 remaining known sources or complete M19.3/.4.

C98's first constant-chain performance supplement exposes a real regression:
matching literal/builtin joins become 50–60% slower despite the missing-key and
UNION gains. Receipt 1196 adds two failing NORMAL/FULL allocation guards:
**858,880 B** for a one-row result over a 2,048-row scan. The next candidate
allows only deterministic builtin constants with non-retaining arguments into
the bound pipeline, using the existing lazy per-execution function cache. Pure
cursor-local restrictions run before combined-row construction, and outer part
references are copied once per outer row, refreshed after callback mutation.
Receipt 1197 passes all **116** focused allocation, constant, callback,
flattening, live-row and join controls. The allocation guard is below 64 KB;
performance qualification remains pending.

Engine 1198 catches a newly added constant-error timing case: SQLite's
`where.c` False-WHERE-Term-Bypass evaluates a deterministic row-independent
WHERE term before a missing first key. The managed pipeline now checks those
already-partitioned terms before opening input loops, retaining LIMIT 0 and
short-circuit behavior. Application callbacks and subqueries are not moved by
this new constant proof. Complete engine 1199 passes **4,289 / 12 platform
skips**; complete solution build 1200 has zero warnings/errors. C99 is frozen
in 1201; its matching-join timing correction and remaining preparation costs
are recorded in the performance overview.

Original `skipscan3.test` exposes a missing middle-key skip alternative:
`a=? AND c=?` over `(a,b,c)` scans the whole fixed `a` prefix, although
`+a=? AND c=?` already skips. Four NORMAL/FULL rowid/WITHOUT ROWID work tests
fail in 1207. C100 considers the gap using real STAT1 estimates, retaining every
displaced predicate as a residual. All **104** focused tests pass in 1208 and
the complete engine passes **4,289 / 12 platform skips** in 1211.

Replay 1209 passes all **10 original skipscan3 assertions** on both engines.
Qualification 1210 correctly rejects differing node ids/estimates and the extra
SKIP-SCAN annotation. An individually reviewed comparison profile retains all
four unchanged original ANY(a)/ANY(b) goldens on both real plans, then normalizes
only their diagnostic text. Qualification 1212 admits **10 retained / zero
exclusions**. The same replay leaves ten skipscan1 and one whereG assertions
open. `remaining1212.json` records **42 known sources**, apart from mixed routes.

C100's first performance supplement catches an absent-leading-key regression:
the new skip cursor probes every prefix even when a WITHOUT ROWID lookup can
finish at its first seek. C101 retains scalar literal/bound leading constraints
as a bound on prefix enumeration and creates the suffix cursor only after a
prefix survives. Its actual query plan reports the additional PREFIX constraint.
The extended test has 50 distinct leading keys and checks bounded actual work,
NULL/rebound/missing inputs and rollback, rather than only output rows. Receipt
1216 retains a nullable-analysis build failure; 1217 passes **204** focused
controls after that correction. Performance qualification remains pending.

Engine 1218 passes **4,289 / 12 platform skips**. Original skipscan3 replay
1219 and requalification 1220 retain all ten assertions; the admission tool's
36 contract tests pass. NULL/rebind/provenance controls 1221 pass **130** tests,
and solution build 1222 has zero warnings/errors. Freeze 1223 records C101;
its matching and missing-prefix improvements, common-control observations and
confirmation receipts are in the performance overview.

### Rounds 1227–1231: join predicate evaluation boundaries

Six new tests fail in 1227: pushing a local rejection before an earlier LIKE
expression can hide its error or skip a registered LIKE/collation callback.
The cursor-local proof now accepts only safe bound operators and is disabled
when application collations are registered. Round 1230 fixes the LIKE error
and collation cases but retains two registered-LIKE failures. Resolution turns
an overloaded LIKE into a function call; the old inner-join partition puts
volatile functions after all loop filters, allowing a later rejection to skip
them. Such terms now retain their original order in the final inner loop,
where all input columns exist. Outer-join post-filters retain their boundary.

Round 1231 passes **58** tests, including all eight error/LIKE/scalar/collation
cases, both predicate orders, repeated execution, constant/allocation controls,
skip prefixes and NULL ordering. No new source admission is claimed by these
additional regression tests.

Engine 1232 passes **4,289 / 12 platform skips**, and solution build 1233 has
zero warnings/errors. C102 freeze 1234 has engine SHA-256
`1192fb14de85f73104c6cb3b1a4a9d8d2093931b3a90c4bd92ba09d8e754fe9a`.
Complete Release parity 1235 passes **109,578 / 607 explicit skips / zero
failures** in 9m16s.

Two supplemental tests then expose an overbroad fallback in 1236: correlated
subqueries must still follow ordinary restrictions, even when the subquery
appears first in SQL. SQLite's `wherecode.c` TERM_VARSELECT pass supplies the
reference. C103 keeps query-containing expressions in the existing post-join
phase and moves only ordinary volatile calls into their original final-loop
order. Error and registered-callback tests cover both predicate orders and
repeated execution in NORMAL/FULL. Focused 1237 passes **36** tests. These are
additional regression controls, not new original-source admission credit.

Engine 1238 passes **4,289 / 12 platform skips**; solution build 1239 has zero
warnings/errors. C103 freeze 1240 is
`200383f9d01ff070ebc9226597f3a2538bce3cecb46eb285aa3f66a3a62b2db2`.
Paired constant, affected-family and common controls are retained in rounds
1241/1243/1245, including the generated-transfer alert under confirmation.

### Rounds 1242–1248: ordered skip and IN prefixes

All twelve new order/work tests fail in 1242. C104 shares the existing ordered
IN-set traversal with the ordinary index iterator; it proves the complete
requested direction/collation before removing sorting. Fixed leading keys
bound both forward and reverse skip enumeration. Tuple permutations and
unproven mixed orders keep their existing sorting path. Focused 1244 passes
**50** tests. Original-source replay 1246 fixes all eight skipscan1 no-sort
failures (**53/55** assertions now pass), while skipscan3 retains **10/10**.
The two remaining skipscan1 plan failures, three seekscan1 private-opcode
assertions and three TPC-H plan assertions remain open, with their receipts.

Supplemental empty-loop tests expose early IN-subquery evaluation in 1247.
The shared prefix builder now initializes each IN source only after its outer
prefix exists, retaining the native nested-loop error/callback boundary and
per-execution ownership. Focused 1248 passes **52** tests. No new original
source is yet admitted by these intermediate results.

Round 1250 passes **44** ordered-prefix, NULL and bounded-skip tests, including
real spill reporting, independent active statements and rollback. Complete
engine 1252 passes **4,289 / 12 platform skips**. Round 1253 passes **24**
focused owner/provenance tests. The two remaining skipscan1 plans have four
named WAL executions: native retains the exact DISTINCT graph and ANY(x) OR
golden; managed verifies actual bounded OR access and a skip-within-OR companion,
and retains nullable-key DISTINCT and all original rows.

Qualification 1255–1258 preserves the rejected wrapper/provenance attempts.
The existing exact-plan wrapper moves the original query inside the assertion
and compares the original graph as Tcl words; its reviewed command/SQL/golden
hashes are now explicit, with native's prior `set {} ok` receipt preserved.
Fresh replay 1259 and qualification 1260 admit all **55 skipscan1 assertions**:
**53 retained and two native diagnostic exclusions with executing manual
equivalents**. Skipscan3 retains its ten admitted assertions.

The separate [optional-source reviews](../../tests/PumaDB.SqliteParityTests/UpstreamM19/source-boundaries.json)
close 21 complete source applicability reviews, adding zero passing/excluded
assertions. These cover base encodings, CARRAY, CSV, decimal/ieee754,
normalization, STMTVTAB, swarm/union virtual tables, spellfix, ZIP modules,
the quota filename/stdio helpers and the analyzer tool. Each record preserves
the full source and profile hashes and explains why no independently asserted
retained SQL branch exists. Testfixture-only CARRAY/STMTVTAB support is
explicitly distinguished from the product profiles. The remaining mixed
CLI, legacy, VFS, helper and SQL sources remain open.


### Rounds 1261–1270: ordered-prefix qualification and SeekScan

Focused 1261 passes **105 checks / two explicit diagnostic skips**. Solution
build 1262 has zero warnings/errors. Freeze 1263 records C104 engine SHA-256
`71ba33e364aea653e0fe1f3fe57685c2e9246b4d83d1535cc8ccd9114c211dca`.
The ordered-prefix and shared NULL-prefix comparisons (1264/1266), together
with 183 affected-family controls (1269), retain all checksums and have no
repeated >10% alerts. Their full ratios, smaller watches and remaining common
control checks are recorded in the performance overview.

The three original SeekScan opcode assertions now have six named WAL owners.
They retain all three RHS index layouts, SQLite's actual SeekScan opcode and
negative t2idx invariant, all five/four original rows, ordered tuple results,
and full composite managed seeks. A 4,096-row unrelated tail, duplicate/NULL
RHS values, bound changes, reset and rollback verify bounded physical work.
Focused owner/provenance 1265 passes **10 checks**.

Fresh complete-source replay 1267 passes **34/34 native** and **31 retained
managed assertions / three reviewed opcode exclusions**. Qualification 1268
correctly rejects unordered typed row order: the original `do_unordered_test`
helper sorts its results. A six-ID review now compares complete typed row
multisets while retaining all labels, values, duplicates, counters and original
sorted goldens. Qualification 1270 admits the full source; the rejected receipt
is preserved. Current totals are **384 sources / 92,690 retained / 424
exclusions**, plus **524 manual originals / 1,048 named WAL executions**.


### Rounds 1271–1288: equivalent join paths and star-query costs

The four new TPC-H tests fail in 1271 on the original bad join ordering,
including both WAL policies and additional populated fixtures. C105 follows
`where.c/wherePathSolver`: equivalent used-table sets compete before the
N-best bound. It preserves distinct unfinished ordering states and keeps the
existing eight-path bound. This prevents multiple permutations of the same
cheap dimensions from evicting every useful fact-first path. Round 1272
passes 18 join controls; original replay 1273 fixes both TPC-H ordering
regressions, leaving only revenue-graph identifier case. Solution build 1275
has zero warnings/errors; engine 1276 passes **4,289 / 12 platform skips**.
C105 freeze 1277 is
`c0537fc6e504421697f7bdeb7b14aec2d97a77199b42fa7c006b970f6d0ef017`.

C106 adds the separate `computeMxChoice` star-query principle: a physical
inner-join input with at least three independently searchable dimensions raises
only those dimensions' full-scan costs slightly above its scan cost. Search
costs and row estimates are unchanged. Normal constraint proofs preserve
collation, affinity, declared index hints and WITHOUT ROWID access; self-joins,
outer/CROSS barriers, derived/virtual sources and partial-index-only dependency
proofs stay outside this conservative implementation. The actual StarQuery
test-control bit enables/disables this rule. No wider search beam is added.
Original replay 1281 passes **all nine starschema1 assertions**, including
4-to-64-table plans and all 126 original indexes/statistics.

The complete TPC-H source now retains all four original schema/order assertions.
The two saved-graph regexes are tied to the exact first query and unchanged raw
graph before normalization; 37 admission contract tests pass in 1282. Its sole
case-only revenue-graph exclusion has two named WAL owners retaining the exact
native graph, identical managed search order/constraints/sorts, original empty
fixture and populated rows with no full scan. Fresh replay 1285 and admission
1286 add **13 retained assertions / one diagnostic exclusion** across the two
complete sources. Neither source loses its original optimizer golden.

Supplemental star tests preserve duplicate dimension fanout, NULL input,
mutation/rollback, bounded actual full scans and progress, and real optimizer
control behavior. Receipts 1284/1287 preserve two overly strict test expectations:
native can choose one dimension scan instead of a fact scan, and a reset
statement can reprepare after rollback. The corrected checks require one real
scan, bounded work and preservation of an active reader's plan. Round 1288
passes **12 supplemental/owner/provenance checks**. These supplemental cases
add no original-source coverage credit. Solution build 1289 has zero warnings
or errors; engine run 1290 passes **4,289 / 12 platform skips**. C106 freeze
1291 is `91b0d99ee570e4aea063dd7e369905b98289ef54152c9ad2c148bf7e72e5124a`.
Full parity 1292 passes **109,712 / 613 explicit skips / zero failures** in
9m25s. Paired performance qualification remains separate.


### Rounds 1294–1307: partial-index constants and original indexA coverage

`where.c/wherePartIdxExpr` proves a missing column from a partial index's
constant equality when comparison is BINARY and column affinity is not BLOB.
C107 applies that proof to literal constants only, applies the declared
column affinity, and supplies values through ordinary/reverse/NULL-ordered
covering scans and aggregate consumers. RIGHT/FULL inputs, generated columns,
BLOB affinity, non-BINARY comparison and unevaluated constant expressions
remain conservative. Preparation never invokes a callback to obtain a constant.

Round 1294 records an invalid NUnit parameter expansion; corrected round 1295
exposes 16 covering-plan failures with 10 controls passing. Round 1297 exposes
a real deletion-from-callback lifetime mismatch: native retains a nonnullable
input's constant even when its current index entry disappears. C107 preserves
that value and guards nullable LEFT inputs separately. Round 1298 passes all
192 partial/expression-index and reentrant-row tests. Supplementary tests cover
rowid/WITHOUT ROWID, TEXT/NUMERIC/REAL affinity, BLOB/NOCASE controls, aggregate,
median, grouping, reverse and NULL ordering, mutation/rollback and reset.

Whole-source replay 1299 fixes the two actual covering-plan regressions in
`indexA.test`, leaving only its two native Bloom-plan diagnostics. Four named
WAL owners preserve these original native goldens and complete original setup,
plus typed results, index work and nonindexed controls. Receipts 1300/1301
retain overstrict control expectations: the LEFT query cannot push nullable
WHERE `z IS c` into ON, and an unrestricted inner control can reorder to avoid
repeated scans. The corrected control fixes the outer order with CROSS JOIN;
the original queries remain unchanged. Round 1303 passes all 33 new owner and
provenance checks. Fresh replay 1302/admission 1303 admits **146 retained
original assertions / two diagnostic exclusions**. Original indexA affinity,
outer-join, WITHOUT ROWID and all 148 native assertions still execute.

Solution build 1304 has zero warnings/errors; engine 1305 passes **4,289 / 12
platform skips**. Freeze 1306 records C107
`178378ffb65cea83e5e2f8c6e0a48841d6436d1337357b9381309e0ee5e2f32f`.
The complete known-source remainder is 38 in `remaining1303.json`; mixed-source
reviews remain separate. Performance receipt 1307 uses frozen C106/C107.

### Rounds 1308–1327: join planning reuse and min/max access work

C108 reuses access candidates only when the tables referenced by their atomic
constraints are unchanged. A full source-order key remains for opaque or
correlated subqueries; first-loop versus later-loop automatic-index eligibility
remains distinct. This follows SQLite's prerequisite masks without changing
PumaDB's bounded join search or star cost. Join row buffers allocate after a
first left input arrives, preserving cursor and automatic-index setup phases.
Twenty new dependency controls cover scalar, expression, OR, tuple and
correlated predicates, two source orders, both WAL policies, NULL/duplicate
rows, parameter reset, rollback and index removal. Focused rounds 1309/1312
pass 76/154 tests. Original starschema1 and tpch01 replays in 1318 still pass.
Freeze 1315 is C108; its 12 paired preparation/execution controls are in 1316.

The complete minmax2 source exposed two real work gaps in round 1317, alongside
the expected difference between native advance counts and managed visited-row
counts. C109 follows select.c/minMaxQuery's expression-order proof and reads the
stored index-expression register, preserving deterministic callback reuse. It
also follows whereexpr.c's prerequisite analysis: an uncorrelated scalar query
can supply a seek bound; correlated queries retain the conservative path. The
original 22-row scalar-bound query now avoids scanning the outer table, and the
five-row expression extrema stop at an endpoint. General expression scans and
callback timing remain checked rather than substituted with index labels.

Round 1319 passes 117 focused tests. Round 1320 passes another 102, including
NULL/empty and multirow scalar subqueries, rebinding, correlated fallback,
callback invocation phase, ascending/descending stored expressions, reset and
rollback. Original replay 1321 passes all 63 native assertions and all 50
retained managed assertions. Qualification 1322 admits the complete file with
13 named native-counter exclusions and 26 separately executing WAL owners.
Those owners replay every preceding original SQL call and typed result, check
the native counter goldens, actual managed endpoint/full-scan work, index-drop
negative controls, reset, mutation and rollback. No native count is fabricated.

Admission now records **388 sources / 93,339 expanded assertions / 92,899
retained / 440 exclusions**; the manual ledger has **540 assertions / 1,080
named executions**. The original minmax file is still separate and open.
Build 1323 has zero warnings/errors; freeze 1324 is C109
`ec2635c4c0647f91a3cf959fc1ed35f9a0a09c29f85145724849766e94e00441`.
Engine 1326 passes **4,289 tests / 12 platform skips**. Full parity 1327 passes **110,011 tests / 628 named skips / zero failures**
in 9m16s. Supplemental extrema timing 1325 and C107/C108 control confirmations
are retained in the [performance record](../performance/m19-parity-fixes.md).
The historical 448 counts remain unchanged; supplemental scenarios are separate.


### Rounds 1328–1348: complete minmax, Bloom owners and endpoint execution

All **109 original minmax assertions** now have manual owners under both WAL
policies. They preserve every original SQL call from the actual reset boundary,
all typed result sets and counters, full 20/22/40-row and 1,024-NULL fixtures,
and repeated original IDs. Native linked counters still run in the original
Tcl source. Nine private counter reads and six comparison assertions have real
managed visit/progress checks, with index-drop negative controls and rollback.
Using driver VmSteps as an indexed-row proxy failed in round 1330; the corrected
progress observer exposed four actual work failures in round 1332. Those failed
receipts remain. This is complete manual coverage, not a partially admitted
source with the difficult counter reads omitted.

C110 follows select.c's single-accumulator endpoint exit for bare columns,
wrapped results and duplicate occurrences of the same min/max. It preserves
representative-row tie behavior, residual filters, NULL-skipping and the
all-NULL fallback. Twenty-six supplemental tests cover ASC/DESC, stored
expressions, wrappers, bindings/reset, mutation/rollback, index invalidation,
multiple aggregates and noneligible FILTER/HAVING/grouping. Round 1332 retains
28 failing controls before the fix; round 1334 passes all 291 focused checks.
Engine round 1338 passes 4,289 tests with 12 platform skips. C111 reuses exact
stored-expression coverage facts to remove repeated locality/expression walks;
round 1343 passes 295 focused and admission checks, and solution build 1345
has zero warnings/errors. Freeze 1346 identifies C111. A new full engine/parity
confirmation after C111 remains pending; the prior full parity receipt is 1327.

The four exact Bloom graphs in bloom1 have eight separate WAL work owners.
They preserve the full original setup, including 10,000 big and 100 small
rows, native graph goldens, recursive duplicate/cycle handling and RTRIM/BINARY
DISTINCT behavior. Added index-drop negatives, unrelated populations, NULLs,
case/space keys, reset and rollback check actual work. Focused round 1339 passes;
original round 1340 passes all 27 native and 23 retained managed assertions.
Qualification 1341 rejected an unreviewed wrapper adaptation; reviewed source
allowlisting and fresh qualification 1342 admit 23 retained / four exclusions.
No source or golden was changed. Counts are now **390 admitted entries /
93,366 expanded assertions / 92,922 retained / 444 exclusions**, plus **653
manual assertions / 1,306 named WAL executions**. The known remainder is 35
sources in remaining1342.json; mixed files and large workloads remain open.

Paired projected-endpoint measurements 1337/1347 retain both the initial
preparation watch and its reduced C111 overhead. Broad controls 1329/1331,
isolated maintenance 1333 and identical-binary control 1348 are recorded in the
[performance overview](../performance/m19-parity-fixes.md). Same-size backup's
repeated timing alert remains visible despite the identical-binary variability.
No new complete 448-scenario sweep has run.


### Rounds 1349–1367: CTE binding and derived ORDER BY reuse

The complete orderbyB source had correct final rows but two remaining graph/work
gaps. Round 1349 reproduces all four WAL owner failures. Following
where.c/wherePathMatchSubqueryOB exposed a separate correctness defect: a simple
CTE restored an unresolved ORDER BY after binding a provisional anchor. Ordinals,
projection aliases and prepare-time errors could therefore be lost before LIMIT.
The original outer sort masked this in orderbyB-1.2. Supplemental round 1353
reproduces all six CTE materialization/order regressions plus the four work gaps.
Simple noncompound/non-VALUES CTEs now use ordinary SELECT resolution; recursive
and compound anchors retain their existing path.

C112 proves forward derived ordering by bound source/result-column identity,
collation, direction and NULL placement. Recursive/compound inputs, automatic
probes, unmatched RIGHT/FULL suffixes and explicit outer COLLATE boundaries stay
conservative. A pure joined consumer can sort one equal-prefix group through the
existing bounded PMA/top-K sorter, including every lookahead source part in its
reservation. The single physical-source fast sorter stays separate. The actual
OrderBySubquery optimizer bit now supports the original with6 disabled path;
the previous adaptation that described an always-disabled planner is historical.

Round 1354 passes 128 focused checks. Round 1355 retains eight overstrict test
failures: installing a progress handler invalidates existing programs, so those
checks did not actually retain a previously prepared plan. Registering once
fixes the observer without changing production behavior; 1356 passes 131 tests.
These include full 1,024-row/32-group joins, 1 KiB spilling, early LIMIT/OFFSET,
reset/early disposal, disable/restore controls, NULL/duplicate mutations, rollback,
three CTE materialization spellings and LEFT/RIGHT/FULL order boundaries.

Fresh original replay 1361 and qualification 1362 pass all orderbyB, with1, with2
and with6 inputs. Exact orderbyB native topology has four named work owners;
three data assertions remain direct, with two named graph exclusions. Earlier
qualification receipts 1359/1360 reject exclusion-review drift and remain kept.
The bridge preserves original graph SQL and word-list goldens inside each
assertion instead of a backend-dependent `set {} ok` helper body. Admission is
**390 entries / 93,371 assertions / 92,925 retained / 446 exclusions**, and the
manual ledger has **655 assertions / 1,310 WAL executions**. The known remainder
is 34 sources in remaining1362.json, separate from mixed/large lanes.

Focused/provenance round 1363 passes 74 tests; solution build 1364 has zero
warnings/errors. Freeze 1365 records C112
`83fe556a262f142804764375744c7124c803e5fe7703edbccf9e32a7a2c1e1d8`.
Engine round 1366 passes **4,289 / 12 platform skips**. Full parity 1367 reports **110,322 passed / 634 named skips / four failures**
in 9m21s. All four failures concern existing empty-CTE width-error precedence;
the new simple-CTE path bypassed that check. Round 1369 restores the shared
error-only check and passes all 91 focused CTE/ordering controls. This failed
full-suite receipt is retained; a fresh full confirmation remains required.


### Rounds 1368–1371: complete conflict policy and WITHOUT ROWID schedules

The full conflict and conflict2 sources have **153 + 139 original assertions**.
They now have 584 separate WAL/NORMAL and WAL/FULL owners, plus provenance and
supplemental controls. Each owner replays every SQL call from its real reset_db
boundary, all sixteen close/reopen events, all INSERT/UPDATE policy matrices,
50-row IGNORE/REPLACE and 128-row rollback fixtures. Every original expected
assertion runs in fresh pinned native Tcl, including the private temporary-open
counter. Immutable native SQL, typed rows, errors and connection counters are
checked against independently executed original and modern native references.
The modern reference removes only deprecated count_changes result-row settings;
all mutations and counters remain. A forwarding VFS checks actual managed
non-database opens for the small-statement assertions, with a positive bounded
sort-spill control proving the observer sees real temporary I/O.

Round 1370 passes 566 checks and exposes 20 failures caused by one parser gap:
table-level CHECK accepted no ON CONFLICT clause, blocking conflict-16.2 and its
later fixture. Following parse.y's tcons CHECK rule, the parser now consumes but
does not apply that action. Column-level CHECK still rejects it. Ten supplemental
NORMAL/FULL tests cover every declared policy, statement INSERT/REPLACE abort,
explicit INSERT OR IGNORE and rejection of the column-level clause. The original
2026 datatype-mismatch INSERT/UPDATE OR REPLACE rollback regressions also pass.

Round 1371 passes **826 tests / zero failures**, including all original owners,
CTE/statement error boundaries and admission provenance. The manual ledger now
has **947 assertions / 1,894 named executions**; direct-source admission remains
390 entries / 92,925 retained / 446 exclusions. The complete manual conflict
owners add no direct-source skips. The known remainder is 32 in
remaining1371.json, with mixed/helper and large-sort workloads still separate.

### Rounds 1372–1391: broad controls and balanced-index costing

Build 1372 and freeze 1373 retain C113. The paired derived-order measurements
1374 show the limited prefix-sort query falling from 195–201× SQLite to
3.38–3.41×, with no repeated alert across its 12 supplemental measurements.
The 183 affected controls in 1375 have no repeated >10% alerts; the 28 common
controls in 1376 retain healthy point/indexed reads and writes but expose large
FTS term-query shifts under default tiering. Isolated confirmation 1378 does
not reproduce the large shifts; untiered diagnostic 1379 stays within about
5%. The original alert, both confirmations, all threshold losses and distinct
timing policies remain in the [performance record](../performance/m19-parity-fixes.md).

The original `whereG-5.3.1` exposed a fixed 2*N noncovering index cost that
preferred a full scan for two equally frequent keys, including an absent
bound key. SQLite where.c prices relative index-row width separately from
table lookups and deliberately favors the seek without STAT4. Before any
cost change, identical-binary measurement 1377 verifies that the actual
managed index is faster for both matching and absent keys on all original
200 rows. Six new WAL controls reproduce the missing seek in 1381, and retain
NULL/integer/text bindings, reset, high-probability scan hints and index-drop
invalidation. The first correction prices only analyzed candidates; 1382
correctly rejects that inconsistent scale in six existing `cost-9.3` controls.
Applying the same width scale to analyzed and unanalyzed candidates passes all
58 focused controls in 1383. The other 1,145 focused tests in 1382 passed.

Original replay 1384 passes all 42 `cost` and 58 `whereG` assertions. Admission
1385 retains the initial rejection of architecture-specific raw EQP fields;
the reviewed 17 original regex/glob invariants still execute independently on
both actual plans. Fresh replay 1388 and qualification 1389 admit the complete
`whereG` source with no new exclusion. Counts are now **391 source entries /
93,429 assertions / 92,983 retained / 446 exclusions**, plus **947 manual
assertions / 1,894 named executions**. remaining1389.json removes `whereG`
from the known remainder, leaving 31 sources; mixed files and large workloads
remain separate.

Build 1386 has zero warnings/errors. Freeze 1387 records C114
`894a8c0daecfa01f9a40e6eb6be76343e44de16653fed1e20d5b4445f55c1716`.
Engine 1390 passes **4,289 tests / 12 platform skips**. Full parity 1391 passes
**110,933 tests**, skips **634**, and fails **53 owners**, all from the same
`skipscan1` replay (9m46s). Two original low-selectivity plan assertions fail;
the remaining owners correctly fail with their source's incomplete admission.
The preceding CTE error-precedence and conflict fixes pass this complete run.
C114 remains unqualified until the missing skip-scan uncertainty factor is
corrected and independently verified. The failed receipt remains preserved.

The revised estimate restores where.c's 1.375 uncertainty factor for each
skipped key on the adjusted noncovering path. Focused 1393 and original replay
1394 catch the complementary missing cost fact: an ordered skip scan already
has a correct execution proof but was not credited for avoiding a sort until
after access selection. Reusing that proof while comparing candidates resolves
the new ordering failures without weakening the original assertions. Focused
1395 passes **98 tests**. Replay 1396 and qualification 1397 pass all five
`cost`, `whereG`, `skipscan1/2/3` sources: **187 retained assertions / two
existing architecture exclusions**. The inactive STAT4 sources `skipscan5/6`
still have zero executed cases; 1394 does not turn their discovery into coverage.
Build 1398 has zero warnings/errors; freeze 1399 records C115
`2db41e5759b14a83a792c3ad522dc37cb225b2d064be6b02f45d0adddd8626fa`.
Paired measurement and a fresh full parity confirmation remain required.

Paired selectivity measurement 1400 confirms the expected access gains: matching
keys improve by 21–24% to 1.44× SQLite and missing keys by 95.6–95.7% to
5.18–5.27×. The 183 affected controls in 1401 have no repeated >10% alert.
Common controls still need confirmation, including the retained FTS and backup
watches. A measured 72 B increase per forced-index preparation comes from two
interface-enumerator boxes in the width calculation. C116 uses indexed access
to the same lists; it changes no estimates. Build 1402 has zero warnings/errors,
and freeze 1403 records
`8297655a78290b0ef6d8de76da1b92b84b2e5e5a011c2251b2f89298ebec5567`.
Engine 1404 passes **4,289 / 12 platform skips**. Full parity 1405 passes **110,986 tests / 634 named skips / zero failures**
in 9m47s. Allocation/performance confirmation of C116 remains pending.

### Rounds 1406–1410: IN early-out and foreign-key statement owners

C116 allocation confirmation 1407 removes the measured 72 B per forced-index
preparation. The 28 common controls in 1408 have no repeated >10% alert; all
seven indexed writes remain below 1.2×. Default-tiering FTS timings remain
variable and are explicitly retained in the performance record.

New original-source owners retain all 10 `in6` assertions, all 12 SQL calls,
the complete 100-row fixture, original statistics override and connection reset
boundaries under both WAL policies. Native still checks its 0/39 linked-counter
goldens and negative opcode assertion. Supplemental text/collation cases expose
actual B-tree comparisons. Red run 1409 passes 48 tests but fails all four
missing-key work cases: 117–149 comparisons against native-based bounds 72–90.
The same run passes 26 original `fkey8` preparation owners, which retain all
13 native private-flag goldens and add populated FK/trigger/statement-rollback
comparisons. These pending owners are not yet counted as closed sources.

The IN correction follows wherecode.c/VDBe SeekHit and IfNoHope: only after a
failed full-key probe does it test the shorter prefix, abandoning a suffix loop
when no record can match. Successful probes establish the prefix without an
additional seek. Literal/parameter RHS inputs are eligible; callback, subquery,
vector, ordered-prefix and skip-scan paths retain their existing contracts.
Focused validation 1410 passes **262 tests / zero failures**. Build 1411 has
zero warnings/errors. Complete original `fkey8` replay 1412 and qualification
1413 retain 24 direct assertions and 13 reviewed private-flag exclusions.
The manual ledger now has **970 assertions / 1,940 named executions**.
remaining1413.json closes `in6` and `fkey8`, leaving 29 known sources plus
the separate mixed/helper and large-sort remainder. Direct admission is
**392 source entries / 93,007 retained / 459 exclusions**. Freeze 1414 records
C117 `ea125eabdeb249dc290497c6f85e2aa6ea5e864d47861e72560495819702c19c`;
paired IN-loop measurements are pending.

### Rounds 1415–1423: IN-loop measurements and original DISTINCT work

C117's first paired 12-case IN measurement (1415) cuts missing fixed-prefix
execution by 72–76%, to 0.60–0.65× SQLite, and missing middle-prefix work by
39%, to 1.27–1.32×. Its single-IN prepare/execute controls raise repeated
12–14% elapsed alerts. Confirmation 1417 does not reproduce those alerts,
but matching suffixes remain 6.7/7.9% slower. Both receipts are retained.
The full engine suite 1416 passes **4,289 tests / 12 platform skips**.

C118 also uses a real record's matching leading fields as positive prefix
proof. It never infers absence from a later-key mismatch. Build 1418 is clean;
freeze 1419 records `dc7f523a6c8c609fc3ad4ffedfbe05def2b3b1b121d8170c7e65604e91b5af4d`.
Measurement 1420 retains the missing-key gains, eliminates 152 B from the
matching fixture, and has matching elapsed changes −2.8/+3.5%, with no repeated
>10% alert. Point execution is 0.995/1.044×; its small elapsed times remain a
watch at +7.9/+2.8%. Focused 1421 passes **271 tests**, including the new
lower-key/failed-suffix negative controls, source admission and explicit
unreviewed-helper rejection. The 183 affected controls are running as 1422.

A separate pending fixture set retains all 29 original `distinctagg` positive
and negative temporary-set/open-root assertions, including the repeated
`5.2.1` identity, with both full original populations. New owners compare
native program invariants, managed plans, typed rows, mutation/rollback and
actual bounded-memory spill work. These pending owners are not yet included
in the admitted manual count of 970.

### Rounds 1424–1436: ordered aggregate DISTINCT

The first new `distinctagg` owners fail 16 of 69 checks (1424): six bounded
spill checks and ten native-derived plan invariants. The initial execution
proof removes the spill failures but leaves ten access-cost failures (1426).
SQLite `select.c` uses ordered/unique DISTINCT registers instead of an ephemeral
set and asks `where.c` to favor the ordered outer loop for a single DISTINCT
accumulator. The managed implementation now follows those same decisions.
It retains one owned prior value with the argument collation and connection
encoding, rejects unsafe join/group-sort paths, and keeps the existing bounded
set for unordered input. The original private-program observations now have
actual managed plan, spill, typed-row, reset and mutation/rollback owners.

Focused 1427 passes 102 tests; 1428 passes 202, adding UTF-8/UTF-16, managed
aggregate callback, first-NULL, collation and index-drop reprepare controls.
Selection 1429 names a nonexistent `count2.test` and executes nothing; that
failed receipt is preserved. Corrected replay 1430 and qualification 1431 pass
all eight selected original sources, retaining 311 assertions and 33 reviewed
exclusions. `distinctagg` contributes 41 direct assertions and 29 explicit
private-VDBE exclusions, all backed by 58 WAL equivalents. Admission is now
**393 sources / 93,048 retained assertions / 488 exclusions**, plus **999 manual
assertions / 1,998 named executions**. The known remainder is 28 sources,
separate from mixed-file and full large-sort workloads.

Build 1432 is clean; freeze 1433 records C119
`390251b1d57cbb244a7181e1ac08113ef57a8c94ea31d376b4011b2e033988f5`.
Engine 1434 passes **4,289 tests / 12 platform skips / zero failures**.
Measurement 1435 cuts ordered DISTINCT execution by 56–61% and grouped execution
by 36–40%. It also exposes repeated preparation alerts (11/22% ordered and
20/20% joined); these remain open for correction rather than being hidden by
the execution gains. Full parity 1436 passes **111,182 tests / 676 named skips / zero failures** in 9m50s.

The preceding C118 affected sweep 1422 has no repeated >10% alert and counts
13/52/104/144/181 across its 183 scenarios. Common sweep 1425 also has no
repeated alert, with 2/7/8/8/15 across 28 default-runtime controls. All seven
indexed writes remain below 1.2×. Single-process bulk/backup variation and
lost threshold passes remain documented in the performance record.

### Rounds 1437–1453: preparation cost and schema-client coverage

C120 removes temporary ordering arrays and avoids rebuilding aggregate metadata
for rejected single-accumulator join candidates. Focused 1438 passes 168 tests;
build 1439 is clean. Paired 1441 retains the DISTINCT execution gains but leaves
a 13–14% joined-preparation alert. The original 1435 alerts are preserved.
C121 additionally avoids the redundant window-expression walk when the validated
query has exactly one ordinary DISTINCT accumulator and no HAVING/ORDER clause.

New 1442 owners expose six DISTINCT work failures: four missing uniqueness
proofs for a fixed column in a UNIQUE index, plus two redundant duplicate sets
when the complete ORDER BY can perform deduplication. The other 84 DISTINCT
owners pass. These 45 original mappings remain pending. The same red run finds
a schema-text mismatch after all 22 original transitions succeed: CREATE INDEX
was trimming trailing whitespace that SQLite build.c retains. All 88 schema
owners correctly fail with their shared incomplete schedule.

The CREATE correction preserves index and table-option text through the native
closing-token boundary. Focused 1445 passes 166 tests including all 88 original
schema owners, with actual child-process readers and same-process connections.
Additional Unicode/comment/terminator/STRICT/WITHOUT ROWID controls expose five
corresponding VACUUM mismatches in 1447. The VACUUM correction reuses parsed
token boundaries, preserves table-before-index error ordering, and leaves copied
view/trigger definitions unchanged. Focused 1448 passes **187 tests**.

The bounded-text adapter retains the native static pointer binding and maps
managed binding to an owned exact-length UTF-8 prefix. Original 1443 fails closed
on unmapped fixture-input globals; the reviewed input mapping passes all four
original assertions in 1444, admitted by 1446. Unicode, embedded NUL, native
conversion size caps and rejection outside the reviewed source pass separately.
The ordinary `triggerA` prefix passes all 17 original assertions in 1449 and is
admitted by 1450. Its malloc loop is explicitly routed to M19.10 without pass
or exclusion credit. remaining1450.json retains 25 known sources plus mixed
files and the full large-sort workloads.

Build 1451 is clean and freeze 1452 records C121. Paired DISTINCT measurement
1453, affected-family controls and common read/write verification are pending.


## DISTINCT and stale expression-index closure, rounds 1457–1485

The complete DISTINCT source qualifies in 1472: 36 direct assertions and 50
explicit exclusions, each with an executing native golden and a passing manual
owner under both WAL policies. The 47 plan/program owners cover all 45 original
uniqueness/storage checks and both >64-column EXPLAIN regressions. Three owners
retain complete unordered tuples or ordered ASCII NOCASE groups with actual
input-member checks. They do not prescribe incidental traversal/representative
bytes. Focused 1470 passes 109 checks. The schema3 span guard also caught a
newline-normalization hash error; the stored span now hashes the literal original
bytes rather than Python's newline-normalized text.

C122's sort-all implementation failed performance qualification (1462): full
DISTINCT +13.5/+17.4%, LIMIT 10 +52.5/+60.1%. C123 reuses the existing key set
for unlimited natural ascending order, while LIMIT/descending/UTF-16 retain
the existing sorter. The complete original private storage invariants still pass.
Its independent 1467 controls show no repeated alert: full DISTINCT
1.549/1.535×, −6.4/−1.5%, allocation 813,920 → 534,328 B; LIMIT 10
1.677/1.714×, −3.0/+0.7%; point execution 1.090/1.065×, −0.6/−1.7%.
The rejected receipt remains available.

`expridx1.test` now qualifies all **41 original assertions without exclusions**
(1483). The fixture aliases actual existing index roots with transient WITHOUT
ROWID metadata; every mutation runs through the normal SQL/storage engine.
Four setup root-page inputs have a narrow reviewed handle comparison because
B-tree packing assigns different page numbers. The gate requires every exact
query and immediately consuming CREATE, positive integer shape and original
owner; raw values remain in receipts. Missing/mutated inputs fail its new negative
controls (38 Python admission tests pass).

The first valid fixture run (1477) exposed orphaned entries after deleting stale
expression keys and missing floating-point drift diagnostics. Recovery follows
`sqlite3VdbeFindIndexKey`: only after an exact miss, search nearby entries, then
scan the index if necessary, ignoring only computed/virtual fields in the first
64 positions while preserving stable key fields. Ordinary missing index keys
raise CORRUPT_INDEX unless writable_schema permits them. Integrity checks retain
SQLite's two-ULP distinction and table-scan row ordinals. All 41 goldens pass
in 1480. Additional NORMAL/FULL, descending far-key, generated-column UPDATE,
rollback, ordinary corruption and writable_schema controls exposed a borrowed
page lifetime bug under a one-page cache (1484). Owning the recovery candidate
before comparisons fixes it; focused 1485 passes **117 checks**. No broad
performance or full-suite completion is inferred from these focused results.

Engine 1488 passes **4,289 tests /12 platform skips /0 failures** in 43 seconds after the stale-index fix. C124 is frozen for protected read/write and affected-family performance qualification; those results are pending.


## Schema lifecycle and full-size index rebuild, rounds 1498–1508

Schema qualification1503 admits 24 direct original assertions and 27 explicit
legacy prepare/finalize exclusions. All 27 have passing NORMAL/FULL equivalents
that retain the complete 51-case schema, callback and statement-lifetime schedule.
Independent native prepare_v2 confirms the modern expectations before managed
comparison; the unmodified native source retains all 51 original legacy goldens.
The tests found incomplete authorization diagnostics. The cold denial path now
follows auth.c's main/temp/attached qualification and catalog names. Focused1498
passes 62 checks. Receipt1500's rejection is preserved: finalize-only assertions
issue no new SQL and needed a strictly scoped non-SQL-body gate. Its negative
controls bring Python admission checks to 39.

The full original index5 prefix retains 100,000 100-character values, CREATE/DROP
and the original 1,024-byte page setup. Both engines pass (1501). Harness-inclusive
wall times are 7.47 s native /20.18 s managed (2.70×); this is fixture execution,
not an isolated engine benchmark. The new index5-1.2 equivalent retains reopen
and the complete second index build under both WAL policies, then checks all
table/index rows, lengths, integrity and rollback. The original native VFS test
and all three native goldens execute separately. Physical main-file xWrite order
(index5-1.3) remains assigned to M19.10, with no passing credit here. Focused1508
passes all 62 schema/index/admission checks in 1m10s. Prefix admission must be
refreshed after the scope-ledger change (1504 preserved as rejected).

C124 affected/common performance is now recorded in the performance report,
including the generated-transfer alert, repeat and identical-binary controls.
The changed-rowid default-tiering timing loss reproduces with identical C124
binaries; it remains visible rather than being removed from the result. C125
(the authorization diagnostic fix) is built cleanly in1506 and frozen in1507;
paired preparation/execution measurement1509 is in progress.


## Automatic index constraints and ownership, rounds 1511–1522

The original index source exposed a real constraint-policy defect: automatic
indexes shared by UNIQUE/PRIMARY KEY kept the first default ABORT even when
a later equivalent constraint declared ROLLBACK. Schema parsing now follows
`build.c/sqlite3CreateIndex`: track explicit policies, merge compatible duplicate
keys, reject conflicting explicit clauses, retain the first key's directions,
and keep INTEGER PRIMARY KEY separate from a declared UNIQUE index. Collation
resolution now occurs once per key rather than twice for UNIQUE keys. Exact
catalog/name-collision/automatic-index DROP diagnostics are also corrected.

Focused1511 passes NORMAL/FULL transaction-state, explicit ABORT/FAIL/IGNORE,
three-constraint, collation, INTEGER PRIMARY KEY and WITHOUT ROWID direction
controls. The original source passes 119 assertions directly; index-11.1's
private seek/Next counter has two passing owners preserving every original
50-row insert and query, an additional 5,050-row work bound, full-scan negative
control, reset, updates, rollback and counters (focused1516, 14 total passes).
Qualification1518 admits the complete 120-case source with one explicit private
counter exclusion. Qualification1514 admits the one-assertion index5 prefix;
its second index build already has the two full-size semantic owners, with only
physical xWrite ordering routed to M19.10.

C126 builds cleanly and is frozen in1519. Engine1520 passes **4,289 /12 platform
skips /0 failures**. Affected1521 covers183 unchanged scenarios and flags shuffled
CREATE INDEX raw managed time (+57.3/+96.9%), while its native baseline slows
more and the ratios improve to1.007/1.068×; confirmation remains required.
Common1522 has no repeated alert and all seven indexed-write controls remain
below1.2×. EQP has40 pending graph equivalents with populated actual-work
controls; their original SQL/setup/plan spans are recorded but have no passing
credit until validation completes.


## Original EQP graphs and DISTINCT join ordering, rounds1524–1536

The40 differing EQP graph assertions now have80 passing NORMAL/FULL owners.
All64 native original goldens execute independently. Each equivalent retains
the complete captured SQL setup and original query; populated fixtures verify
typed NULL/duplicate rows, explicit ordering groups, reset, rollback and actual
work for MIN/MAX endpoints, fast counts, correlation, shared subqueries, compound
linear traversal and the complete Fossil LIMIT26/OFFSET5 query. A controlled
fixture clock prevents sequential wall-clock values from corrupting the populated
Fossil comparison. Original empty-input SQL and native optimizer off/on controls
remain unchanged. Endpoint FULLSCAN_STEP accounting is documented as native
advances versus one actual managed visit; its constant work bound remains tested.

The populated EQP2.2.6 query exposed unnecessary sorting. DISTINCT joins were
excluded from both join-order costing and the complete output-order proof. C127
uses the existing complete proof; removing duplicate rows preserves its order.
An identical full projected order permits adjacent deduplication. Partial-order
DISTINCT retains the general sorter, with distinct collation metadata preserved.
Focused1527 passes189 checks including all preceding DISTINCT controls; focused
1533 passes87 with the new UTF-8/UTF-16le/UTF-16be, join-barrier, outer-join,
collation-mismatch, LIMIT and index-drop/reprepare boundaries. Qualification1534
admits24 direct assertions and40 exact-graph exclusions with passing equivalents.
Receipt1531's missing allowlist rejection is retained.

The remaining1534 receipt records19known source gaps plus mixed-file and full
large-sort workloads. M19.3/.4 remain open. C127 is frozen in1535; full1536
parity validation passed: **111,811 passes / 794 documented skips / zero failures**
in 11m49s. No fresh448-scenario result is implied.

## Foreign-key binding, authorization and BLOB channels, rounds1538–1562

C128 corrects ADD COLUMN error precedence using `alter.c`: a nonempty table
with foreign keys enabled rejects a REFERENCES column whose default is not
literal NULL before checking whether the default is constant. CURRENT_TIME,
CURRENT_DATE, CURRENT_TIMESTAMP and CAST(NULL AS TEXT) retain independent
native expectations; literal NULL and empty-table cases still succeed.

The Tcl bridge now uses real PumaDB BlobHandle instances for reflected binary
channels. Read/write/seek/close, read-only access, foreign-key write rejection
and persisted bytes pass independent native comparison. This replaces the
earlier rejection-only probe without introducing a fake file implementation.

C129 follows `fkey.c`, `update.c` and `pragma.c` for authorizer-masked parent
lookups, cascade child authorization, deferred-counter rollback boundaries and
old-image schema binding. Foreign-key action programs validate their dependent
schema even on empty tables. Affected UPDATEs bind every incoming parent index
required by sqlite3FkOldmask; unaffected keys retain their previous fast path.
Ignored reads preserve NULL exemptions. Rare authorizer bookkeeping is lazy,
and default connections allocate none of it. The new tests caught an incorrect
test expectation about defer_foreign_keys=OFF: native clears both deferred
counters, including declared-deferred keys. Failed1550 is preserved; corrected
focused1552 passes **79/79**. Builds1551/1558/1561 have no warnings or errors.

Prototype1553 executes all **1,207 rowid / 1,188 WITHOUT ROWID** retained
foreign-key assertions successfully on both engines. The unmodified native
originals separately retain **1,216 / 1,197** goldens. Nine private
sqlite_rename_table calls per file are explicitly excluded; all public ALTER
and mutation schedules remain. Twenty-five exact source patches per file
document count_changes equivalents, private-counter work equivalents and the
unique set of actual cascade authorization rights. Permanent owners are being
validated under both WAL modes; prototypes alone do not increase admitted
coverage. The first permanent comparison caught isolated PRAGMA database_list
directory names, now normalized only at the worker-root prefix.

Focused1563 passes **4,801 / zero failures**, including all **4,790 named WAL
executions** of the two full schedules, ten authorization controls and the
manual provenance audit. All modern typed rows, errors, SQL, counters and
statement lifetimes compare. Additional 1,024-child fixtures require bounded
parent-insert work, deferred failure/repair, rollback and final integrity.

The qualified checkpoint is now **401 entries / 93,314 retained / 606 admitted
exclusions**, plus **3,557 manual assertions / 7,114 named WAL executions**.
The eighteen private helper exclusions remain separately reviewed and named.
Remaining1563 closes both FK sources, leaving seventeen known source gaps plus
mixed-file and full large-sort workloads. M19.3/.4 remain open.

## Unique-order tails and complete transfer schedules, rounds1567–1582

C130 is a rejected planner pilot: where2-7.1 catches an unqualified inner-loop
column incorrectly attributed to a unique outer loop. C131 requires resolved
table and alias identity before accepting a stable local ORDER BY suffix.
Rowid, non-NULL unique-index and singleton order proofs now avoid unnecessary
sorts. Nullable UNIQUE, mixed directions and inner-loop suffixes retain their
sorters. Focused1571 passes54 checks and engine1573 passes4,289 with12 platform
skips and no failures. Original replay1575 fixes17 where assertions and three
where2 assertions; neither source is yet complete.

All95 original insert4 assertions now have190 passing named WAL owners.
The unmodified native schedule preserves the original private transfer-counter
goldens. Thirty-one exact patches replace only those counter observations with
bounded actual progress work; every SQL/constraint/error/conflict/RETURNING
assertion remains. Additional128/1,024-row companions execute all15 original
schema pairs, requiring linear work, reset, savepoint rollback, counters and
integrity. Focused1580 passes194 checks, including four full-FK-schedule
representatives after extracting their shared trace verifier. No transfer
production change was needed. The checkpoint is **3,652 qualified manual
originals /7,304 named WAL executions**, alongside401 direct entries,
93,314 retained direct originals and606 admitted exclusions. Eighteen private
FK rename-helper exclusions remain separate. Remaining1580 has sixteen known
source gaps, plus mixed-file branches and full large-sort workloads.

C131's149 affected controls and28 protected common controls have no repeated
regression alert; isolated large timing changes and threshold losses remain
visible in the reports. These subsets do not replace the historical448 result.

## OR alternatives and original WHERE work, rounds1583–1611

The complete where7 population exposes eight wide-index OR queries that scan
instead of seeking. SQLite's whereLoopInsert keeps only searchable OR arms;
the previous managed arm selection could replace a bounded search with a full
covering scan. Covering full-scan costs also applied the short-seek half-cost
discount after their width factor was already normalized against table scans.
Both errors are corrected. Original forced INDEXED BY cases catch a pilot
regression: an unsearchable arm must reject the union and retain the valid
outer index scan, not reject the query. Focused1593 passes147 checks and
engine1594 passes4,289 with12 platform skips.

C132 is nevertheless **not performance-qualified**. Its three selective OR
supplements improve over99%, but broad overlapping ranges regress88.1/90.3%.
The frozen candidate and all timings remain. C133 prices the identity-set and
overlap overhead when a union competes with a covering scan, preserving that
fast scan alternative. A new4,096-row control prevents losing it again.

The new original where2-9.2 owner catches an additional real defect: the
two-result composite-index query visits a1,000-row prefix. Following
whereexpr.c, same-column equality disjunctions now supply a single IN constraint
with matching affinities and comparison collations. NULL/duplicate bindings,
opposite operand order, descending indexes, outer aliases, incompatible
affinities, IS NULL and volatile expressions retain dedicated controls.
Already-enforced disjunctions no longer require redundant OR-arm planning.

Focused1608 passes171 checks, including **38 original equivalents /76 named
WAL executions**, provenance, the original full native where2/where7/where9
schedules, typed rows, exact managed scan visits, sorting, bounded work, reset,
mutation, rollback and connection counters. The five-row scan bound was
corrected to allow actual driver progress in addition to its five exact row
visits; the1,000-row prefix defect was fixed rather than loosening its bound.
Engine1609 passes4,289 with12 platform skips. C133 is frozen in1611; its
performance checks remain in progress. Direct source qualification is still
pending strict random-order/helper-sort trace and stateful legacy-counter
reconciliation. No source is closed by its passing assertion summary alone.


## Strict WHERE admission and per-loop ordering, rounds1612–1634

WHERE7 and WHERE9 are now directly qualified:2,021+70 retained originals and
5+19 exclusions (qualification1623/1625). Native EXPLAIN node IDs remain
independent; original index-search regexes still execute. Helper-sorted integer
rows preserve every typed value and duplicate; random-order fixtures preserve
all50 rows and require different adjacent permutations. Empty Tcl list
whitespace and exact graph-wrapper command indentation were corrected in the
strict comparator; failed1619 is preserved. Forty-one admission unit checks
pass. Stateful legacy mutations preserve following changes counters.

Negative native opcode assertions in where2-2.6/2.6b had passed vacuously on
the managed fused program. Two new original work owners require actual zero
sorting on their full50-row constant ORDER BY queries. Baseline1628 fails all
six new constant-order checks; C134 reuses resolver constant-function facts
instead of interpreting instruction names. Volatile and row-dependent terms
retain sorting; constant errors such as abs(INT64_MIN) are eliminated only
where the independent native engine also eliminates their unused ORDER term.

C134 follows wherePathSatisfiesOrderBy/wherecode's revMask: each physical join
loop can traverse in its independently proved direction. One mask on existing
query properties replaces no executor or cursor API. LEFT null-extension,
WITHOUT ROWID, opposite outer/inner directions, original where-14.2, LIMIT and
OFFSET, reset, mutation and rollback have controls. The new reverse baseline
fails26 work checks; focused1630 passes309 checks, including every original
WHERE equivalent and all existing Tcl adapters. Engine1632 passes4,289 with12
platform skips. The native order-by-idx-join control now disables the actual
managed proof, with the same64 bit and replacement-mask behavior. A simplified
new native fixture failed its own no-sort assumption (1633); the test uses the
original three-column fixture instead. No original golden was changed.

Qualified manual ownership is3,692 originals /7,384 named WAL executions;
direct admission is403 entries /95,405 retained originals /630 exclusions.
Eighteen private FK rename-helper exclusions remain separate. Fourteen known
source gaps, mixed-file branches and full large-sort workloads remain open.
The [performance report](../performance/m19-parity-fixes.md) retains C132's
rejection, C133's selective and broad-OR results, affected/common checks and
default-runtime FTS variability. C134 performance qualification is pending.


## Remaining ordering work and complete ORDERBY1, rounds1637–1653

Original ORDERBY1 now qualifies in full:64/64 retained assertions, zero
exclusions, including its full10,000-row/500-byte random-BLOB sort with cache
size5. Its original callback sum remains5000. The comparator retains all row
types, widths, group counts, BLOB ordering and duplicate patterns, normalizing
only independent random byte identities to sorted ranks. Raw bytes remain in
both receipts. Forty-two admission checks include negative controls for missing
rows, changed SQL/bindings, types, labels, widths, order and duplicate patterns.
All original optimizer disable/enable permutations execute real managed controls.
The source's singleton and two-arm constant queries revealed actual unnecessary
sorts, rather than merely diagnostic labels; both execution and plans are fixed.

The original where-6.14 chooses an ordered noncovering three-row scan over a
complete covering scan plus sort. LIMIT costing now uses the proven input
bound only for an unfiltered, non-DISTINCT, nonaggregate single source with a
positive literal limit and known offset. Residual filters, unknown/negative
limits and DISTINCT retain full-input estimates. Original where-31.2/31.4 now
seek through a literal-false OR branch; actual columns named false remain row
dependent. Baseline1644 has22 failed work checks and4 passing fallbacks;
focused1650 passes all227 focused checks. Build1645 failed from a local-name
collision;1646 consequently used the older binary and is not qualification.
The corrected1647/1649 builds are clean. A volatile function-override boundary
is being checked before C135 is frozen or performance-qualified.

C135 also derives reverse direction during the original order-prefix proof,
avoiding the pilot's repeated forward/backward traversal. Performance remains
pending. Direct admission is404 entries /95,469 retained originals /630
exclusions;3,692 manual originals remain separately qualified. Thirteen known
source gaps plus mixed-file and full large-sort work remain.

## C135 qualification, WHERE counters and interstage regression, rounds1655–1687

The volatile-function boundary is fixed: constant-order elimination uses the
resolved function's flags; a user override of `current_date` cannot inherit
constant status merely from its name. The failing native-first1655 controls
pass in1657, including callback counts, preprepared statements, sorting and
reset. Engine1660 passes4,289 with12 platform skips. Complete WHERE2 qualifies
with90 retained assertions and16 explicitly reviewed work/representation cases.

Eighty-seven new WHERE counter owners retain all original expanded prefixes,
100-row fixtures and native goldens under both WAL policies. They measure real
bounded access or full-scan work, reset, 4,096 additional nonmatching rows,
rollback and counters. Native FULLSCAN_STEP counts99 advances where PumaDB
counts100 visits; both actual units are asserted. No native private counter is
invented. Focused1667 passes175 checks. WHERE itself remains open for four
corrupt-index-root checks and one CTE graph/work assertion; its87 counter
exclusions are not yet included in the admitted direct-source count.

Full1672 completes with119,442 passes,852 skips and5 failures. Three are stale
historical diagnostic mappings: the corrected ALTER REFERENCES-default error
now agrees with native SQLite. Removing those mappings restores the original
assertion without changing the engine or golden. The other two are the NORMAL/
FULL whereN work owners. Reverse-order traversal had enabled an expensive
ordered scan that the old planner could not choose. SQLite's
`whereInterstageHeuristic` protects an initial equality-search prefix from
becoming full scans merely to avoid sorting. C136 implements that protection;
focused1675 passes214 checks and engine1678 passes4,289 with12 platform skips.
The full failure remains recorded; a new full run is still required.

MISC8's entire SQL prefix through4.1 now qualifies:14 original assertions and
one explicit legacy-pragma exclusion. Its named1.8 equivalent preserves the
complete preceding reentrant SQL/rollback schedule, the original native golden,
and modern native/managed typed observations under both WAL modes. The optional
`eval.c` helper is a test-only fixture, with all-statement/cell execution,
NULL/separator/NUL rules, four-level nesting and direct-only restrictions.
Focused1680 passes60 checks, including negative source-scoping and all three
previously stale ALTER mappings. MAINDBNAME API assertions4.2/4.3 are explicitly
routed toM19.6 without pass or exclusion credit.

Current direct admission is406 source entries /95,573 retained originals /
647 exclusions. Qualified manual ownership is3,780 originals /7,560 named
executions;18 private FK rename-helper exclusions remain separate. The
remaining1687 receipt records11 known source gaps, mixed-file branches and full
large-sort work. M19.3/.4 remain open. Performance receipts and the C136
preparation follow-up are recorded in the performance report.

## Attachment and miscellaneous schedules, rounds1752–1782

`misc1.test` completes with 89 direct original assertions and four explicit
legacy/journal/private-control exclusions (qualification1762). Four named WAL
owners retain the original prefix through line648, every modern column label,
cwd transaction visibility, counters and integrity. The original sleep cases
call the actual public managed API; unreviewed durations/guards fail closed.

`attach2.test` completes with 28 direct original assertions and42 reviewed
legacy/journal boundaries (qualification1779). All70 original native DELETE
profile goldens pass. The84 named NORMAL/FULL equivalent executions pass
(focused1782), retaining the complete prefix, SQL, values, counters, failure
phases, snapshots, autocommit state and multi-database DDL commit/rollback/reopen.
WAL permits the write at4.4 while a reader holds its old snapshot, so later
counters and rowids legitimately differ from the rollback-journal schedule.
The independent modern native run checks those exact values; they are never
erased to make the original profiles match. Native debug lock names and
master-journal filenames remain excluded representations. Legacy prepare's
generic step error has a separate prepare_v2 owner.

The admitted totals are411 source entries,97,985 retained assertions and832
exclusions; manual equivalents own3,876 original assertions in7,752 named WAL
executions. Six known sources remain:sort,sort2,sort3,sort4,sort5,temptable2,
plus mixed-source branches and the complete large populations. M19.3/.4 remain
open. No production engine changes were needed for these two schedules.


## Sort and temporary storage closure, rounds1791–1815

The direct ledger now has **415 source entries / 98,111 retained original assertions /
832 reviewed exclusions**. Independent manual owners cover **4,145 original assertions /
8,290 named WAL executions**. The six previously open sort/temp sources are covered;
retained mixed-file branches and final whole-suite confirmation still keep M19.3/.4 open.

- sort.test: all98 original assertions; sort2.test: all12, including both million-row
  iterations. `ENABLE_MISUSE=1` enables the original safe large-input branch now guarded
  by test1.c's sanitizer helper; no input size or loop is reduced.
- sort3.test: all6, including the2.2million-row/>2GB sort. The original 256×5000-byte
  BLOB checksum, lexical order, exact population and reuse across both sorter-mmap
  settings are independently checked before comparing nondeterministic bytes.
- sort4.test: all10, with all seven configurations×10 repeats, 100,000 populated rows
  and **2,442,200 consumed typed rows**. The native C helper remains unchanged. The
  managed helper steps exactly the original read limit, finalizes early, then compares
  the complete LIMIT result. Payload lengths/types, integer endpoints, ordering and
  full sequence equality are retained. Only independent random bytes, compiler options
  unrelated to the actual worker guard, and real wall-clock epoch values normalize.
  Qualification1805 admits both full sources; all46 admission contract controls pass.
- sort5.test: all15 native original VFS/PMA assertions plus30 named WAL equivalents
  pass focused1809. The managed VFS records real temporary writes; six original page/
  cache configurations use explicit equivalent query budgets and full10,000-row
  results. The2,000×2,000-byte index build also remains. Native version-1 VFS lacks WAL
  shared memory; modern owners preserve disabled database mapping through the actual
  supported VFS, without claiming that the ABI or PMA representation is identical.
- temptable2.test: all256 original native goldens execute. All254 retained SQL assertions
  pass under both WAL policies in focused1815, including100,000-row initialization,
  complete cache-pressure/rollback/savepoint workloads, both18-cycle churn schedules,
  mmap/temp WITHOUT ROWID, and integrity checks. The exact native physical page-count
  ranges become actual >10-page cache pressure or full row-count assertions; source
  patches/hashes and old goldens remain. Both original journal iterations retain their
  full work in WAL. Two backup page-geometry error cases (8.3/8.6) remain **pending
  M19.6**, because PumaDB currently repacks into destination geometry whereas the native
  temporary-database contract reports READONLY. These are named skips, not passes.

Whole Tcl harness runtimes are **not benchmark slowdown ratios**: source bridges,
trace volumes and sorter memory/configuration representations differ. In1796 sort3
ran native10.55s/managed20.47s, and sort4 native54.99s/managed289.50s. In1791 sort2 ran
native2.90s/managed92.07s. Its tiny10KiB query budget plus worker fan-out creates many
small run files; native PMA allocation is per-worker, whereas the managed budget is
shared. A future bounded worker-owned spool can reduce file churn without increasing
the budget. No performance improvement is claimed from these correctness runtimes.

The additional deferred-FK regression fails allfour new cases in1800 and passes after
C141. `defer_foreign_keys=OFF` now clears both logical counters even with physical debt;
repairs honor native OP_FkIfZero, committed old debt cannot contaminate a later
transaction, and savepoint/statement rollback retains its snapshot. The rare state
remains absent from ordinary connections. Expanded focused1815 passes525 tests with
only the two named M19.6 routes; focused1809 passes47 with no failures.

### Rounds 1817–1854: mixed-source closure and recursive-trigger safety

The remaining mixed sources now have **478 independently named original
identities / 956 WAL NORMAL/FULL executions**. Focused 1854 passes all **958**
checks, including manual-source provenance and the new mixed-review validator.
These extend the prior 4,145 qualified manual assertions to **4,623 / 9,246
named executions**. Direct admission remains **415 source entries / 98,943
expanded assertions: 98,111 retained and 832 explicit exclusions**.

The [mixed-source ledger](../../tests/PumaDB.SqliteParityTests/UpstreamM19/mixed-source-reviews.json)
records every reviewed original identity, command/golden hashes, named owners
and later-milestone destinations. Twenty complete source reviews contain
478 owned, 201 routed and 723 scope-excluded recorded identities. These are
**review dispositions, not additional passing tests or NUnit skip counts**.
`python3 tools/m19/mixed_review.py` detects source drift, missing/ambiguous owners,
changed expectations and loss of either WAL policy. The original 359-file
scope review has also been corrected: `alterlegacy` does contain independent
modern behavior, including section 6 without a local legacy pragma.

| Source group | Newly owned original identities | Retained work |
| --- | ---: | --- |
| shell1/2/3/5/6 and sqldiff1 | 65 | Exact generated dump/schema/INSERT/diff SQL, complete rows and sequence state, parser errors, quoted identifiers, CHECK continuation and all 11 FK-index schemas |
| multiplex | 315 | All 95 payload/chunk/journal loop identities as WAL SQL counterparts, full payload sizes, cross-connection schema changes and mutations |
| multiplex2 | 8 | Complete 512-row 10/4,000-byte growth, observer visibility, DELETE/VACUUM and regrowth schedule for both original client permutations |
| quota | 4 | Two databases with two real connections each and the original four independent inserts |
| alterlegacy | 35 | Eight independent pre-rename SQL assertions plus 27 modern virtual-table, attached-FK, TEMP-trigger and RTREE/schema assertions |
| JNI sanity | 6 | Original SELECT/NULL/error, JSON, multiple results and column labels; no JVM or renderer execution claim |
| obsolete genfkey tool | 45 | Complete preceding RESTRICT/CASCADE/SET NULL SQL, composite/null keys, quoted names, errors and cleanup through current built-in FK APIs |

Native originals run independently. Receipt 1821 runs complete alterlegacy,
multiplex2, shell1–shellB and sqldiff1 scripts with the pinned CLI/tool binaries.
The launcher rejects managed execution of CLI sources, so native subprocess
results cannot masquerade as managed coverage. Complete optional-VFS attempts
1836 have interrupted trace sequences during injected allocation failures;
those receipts remain incomplete. Fresh bounded prefixes 1839/1840 retain
**776 multiplex / 76 quota native goldens** before the fault branches. The later
fault and maintenance schedules remain explicit M19.10/M19.6 work.

The old `.genfkey` command is unavailable in current SQLite. Its original
52 bodies/goldens remain recorded: seven pure tool-invocation/output assertions
are excluded, and 45 semantic counterparts use built-in FK enforcement.
Original generic generated-trigger errors explicitly become the independently
checked native `FOREIGN KEY constraint failed`; result values and the IPK
`datatype mismatch` stay unchanged. Cleanup alone disables FK checks when
dropping the generator's old tables. This is an explicit API equivalent, not a
claim to have run the removed tool. Similarly, JNI renderer glob/null-marker
annotations do not inflate the six named SQL identities into extra cases.

The first mixed run 1826 exposed a real **process stack overflow** in the original
unbounded `shell2-1.3` recursive UPDATE. C142 guards deep managed trigger,
preparation and FK-action recursion so the statement returns a SQL nesting
error and unwinds. Trigger 1828 passes all 15 controls, including a 512 KiB thread
stack, configured depth boundaries, rollback/reuse and valid bounded recursion.
The full mixed run no longer crashes. The subsequent shell6 failures in 1829
were adapter setup duplication, corrected by executing the exact generated
index golden; no engine exception was ignored or converted into a pass.
The host-stack boundary can precede the configured numeric SQL depth for very
deep finite chains; SQLite's heap-frame execution remains a future counterpart.

Focused 1848 passes 925 checks; after the final independent SQL additions,
1854 passes 958. Build 1853 has zero warnings/errors. C140–C142 affected-family,
repeat and common-path performance results are recorded in the
[performance overview](../performance/m19-parity-fixes.md#c140c142-scalar-rowid-access-deferred-fk-state-and-recursive-trigger-safety).
The complete parity run 1855 retained unchanged build/admission inputs. Its
failures and subsequent corrections are recorded below; it is not a passing run.

### Rounds 1855–1879: complete-run failures, correlated filters and final confirmation

Full parity 1855 reports **123,696 passed / 44 failed / 1,040 skipped**. Two
failures expose a retained-behavior defect: the join planner evaluated an
overflowing correlated scalar before an ordinary rejection at the same input
loop. SQLite `wherecode.c:2652–2721` emits index-covered, ordinary and finally
`TERM_VARSELECT` residual passes. C143 applies the ordinary-before-correlated
order within each eligible join loop, preserving order inside each class and
inside OR/CASE. Scalar-only paths skip the extra classification.

Extended boundary tests in 1861 exposed a second issue: non-deterministic
callbacks inside a simple outer-correlated query were deferred past a later
inner-row rejection. Filter placement now uses the query's resolved cursor
dependencies even with volatile scalar callbacks. Access-key and selectivity
proofs keep their deterministic-only boundary. Original callback/error order,
scalar/EXISTS/OR forms, accepted and rejected rows, outer-loop evaluation,
reset and both WAL policies are tested. Focused 1863 passes **223** checks,
including existing correlation, index-key, OR-covering and WHERE work controls.

The other 42 failed owners in 1855 share one `cost.test` replay: only three
native EQP goldens differ. PumaDB's C138 branch-specific covering reads are
real and retained. `cost-3.2`, `cost-6.2` and `cost-7.2` now have explicit native
graph exclusions and six named WAL owners. These independently check the
complete native original source, exact empty-table native graphs, original SQL,
populated NULL/duplicate/range/affinity results, actual covering/noncovering
branches, bounded work, 4,096 nonmatching rows, mutation, reset and rollback.
No managed graph label is falsified and no SQL behavior is discarded.

Fresh source replay 1864 passes all **42 native / 39 direct managed assertions**;
qualification 1867 admits the complete source with **three representation
exclusions**. Receipt 1865 preserves the first admission rejection for the
missing explicit adaptation review. Six passing equivalents retain the three
original SQL/work contracts. Direct totals become **98,108 retained / 835
excluded**; the manual ledger becomes **4,626 originals / 9,252 named executions**.

Release build 1862 has zero warnings/errors. Whole engine 1866 passes **4,294**
tests with **12 skips** and no failures. All **46** admission negative controls
pass in 1868; the mixed-source validator still reports 20 reviewed sources with
zero execution credit. Final focused 1878 passes all **27** metadata, cost-plan
and callback/error checks. Frozen C143 has engine SHA-256
`d08e91398d049192662f60ec3726d9d37585df313e44f2d3b51da1f7540c819a`.
The [performance review](../performance/m19-parity-fixes.md#c143-correlated-filter-order-and-final-regression-controls)
retains every initial alert, matched repeat, identical-binary control and runtime
policy. Full parity confirmation 1879 passes **123,749 tests / 1,043 skips /
zero failures** in 23 minutes 28 seconds, with unchanged engine, tests, admission
and harness inputs. This closes the requested M19.0–M19.4 scope.

The final execution audit (`artifacts/m19-implementation/execution-audit1887.json`)
matches all **108,195** expected source/manual owners: **107,360 passed owners**
and **835 explicit source exclusions**, with no missing, duplicated or mismatched
parameter execution. The broader suite has 123,749 passes; these overlapping
counts are not added together. Every one of the 9,252 manual parameters passes.
The audit also retains the complete **1,043-name skip list and reasons**:

| Group | Named skips | Disposition |
| --- | ---: | --- |
| Direct source ledger | 835 | Individually reviewed scope/native-representation contracts; retained SQL has direct or named equivalent ownership |
| Inherited suite | 188 | 170 original-source and 18 platform/contract exclusions, unchanged in this task |
| Private rename helpers | 18 | Native test-control-only functions in fkey2/without_rowid3; public schedules retained |
| Temporary backup page geometry | 2 | Explicit M19.6 API work: temptable2-8.3 and temptable2-8.6 |

[`audit_execution.py`](../../tools/m19/audit_execution.py) rejects absent owners,
retry duplicates, retained tests silently skipped, excluded tests counted as
passes, incomplete summaries, counter drift and failures outside its owned
cohort. Its **13 negative controls** pass in 1887. It rejects actual failed
run 1855 in receipt 1885, then accepts the final run. VSTest leaves the ignored
test counter at zero in these TRX files; the audit derives skips from individual
results and checks `total − executed`, rather than losing those cases.
The completion receipt (`artifacts/m19-implementation/completion1888.json`)
confirms frozen production sources and engine bytes are unchanged and records
all remaining prefix/mixed-source routes. No current M19.3/.4 source candidate
remains open. M19.5 onward, optional profiles, fault permutations and final
platform qualification keep their explicit roadmap scope.
