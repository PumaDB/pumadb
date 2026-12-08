# M19.13 permutations and whole-corpus reconciliation

This pass closes the remaining orchestration, runtime-setting, public workload,
mixed-source and foreign-binding reviews for the pinned SQLite 3.54.0 corpus.
The original 448 performance identities are unchanged. Fresh complete-suite and
three-platform qualification remains M19.14; discovery and historical receipts
are explicitly distinguished from fresh execution here.

The production change fixes `FtsFunctionContext.ColumnTotalSize(column)`: a
column equal to the table's column count previously read an internal totals
slot. SQLite's `fts5ApiColumnTotalSize()` delegates to
`sqlite3Fts5StorageSize()`, which rejects that index. PumaDB now checks the
public column boundary before reading totals, retaining negative indices for
the all-column result. Original JNI FTS5 schedules exposed the defect. Their
40 SQL/golden/error calls, auxiliary registration/destruction, phrase and
instance iteration, tokenization and query-phrase callbacks now pass in both
WAL modes. This is a PumaDB defect, not an upstream SQLite bug.

## Corpus accounting

[`corpus-reconciliation.json`](../../tests/PumaDB.SqliteParityTests/UpstreamM19/corpus-reconciliation.json)
joins the frozen source inventory to final case/guard/contract ledgers. It
accounts for all 2,284 archive entries: 1,798 reviewed sources and 486 remaining
implementation/build/documentation entries. All 1,539 inventoried scripts have
owners: 1,537 `.test` files plus `mptest/crash02.subtest` and
`test/temptrigfault.tes`. All 259 inventoried support files are reviewed.
There are no unowned scripts or unresolved mixed-assertion routes. These are
accounting totals, not claimed test passes.

The original admission denominator remains 372,368 identities across 641
sources: 371,531 retained and 837 named exclusions. The independent ownership
audit checks every expanded body/golden, occurrence and complete native/managed
trace, using 211 retained reports. Manual equivalents add 126,164 durability
parameter owners. NUnit discovery must contain all 498,532 source/manual owners
exactly once; a source split between distinct manual test classes does not
license duplicate case ownership.

The admission exclusion-file hash was stale after M19.12 added seven exclusions
in `dbfuzz001` and `fuzz-oss1`. This pass rebases that hash to the actual reviewed
file. Neither source belongs to the 641-source admission set; no admitted case,
body, golden or comparison profile changed.

Whole-file optional guards, helper implementations and foreign-language wrapper
checks receive zero execution credit. The ledgers preserve their hashes and
complete assertion/loop sites without inventing runtime expansion counts.
Earlier per-milestone execution is preserved, not relabeled as a fresh run of
the current assembly.

## Original aggregate campaigns

`run_native_campaign.py` runs the original `soak.test` or `mallocAll.test`
parent under the pinned native testfixture. The default soak is an actual hour,
not a sum of selected child durations. It preserves `fuzz`, `fuzz_malloc`,
`trans`, `corruptC` order, the original clock and first-error boundary.
`mallocAll` executes all 30 original Tcl dictionary-sorted selections, including
`misuse.test`.

The modern native harness needs three compatibility adaptations: the historical
`clock_seconds` spelling aliases the current `clock_second`; the once-only
`tester.tcl` guard requires restoring the initial `db` between closed children;
and `mallocAll` needs the current `finish_test_precleanup` behavior which its
historical empty `finish_test` replacement bypasses. Each child is checked
against the real native VFS open-file counter **before** any driver counter
reset. Nonzero errors, leaked files, failed dispatch or incomplete events fail
the campaign immediately.

Managed NORMAL and FULL retain that original parent clock, selection and order,
dispatching each child into a supervised fresh worker. They exercise the
reviewed managed resource-fault counterparts; they do not claim the native
shared-interpreter allocator, pointer ABI or continuous PRNG lifetime. All
original per-child default/quick populations are retained. At every child
boundary, actual owned files, connections, statements, BLOBs, backups and
B-tree handles must all be zero **before worker exit**. The full native campaign
separately exercises the original shared interpreter and C allocation faults.

Managed/native allocation assertion counts deliberately differ. `malloc4`
retains all 14 successful public API stages and the original long metadata/text
fixture; native malloc/NULL-return injection remains native. `malloc5` retains
its original optional memory-debug/memory-management guard, with no invented
managed assertions. Enhanced FTS3 grammar and native NULL-handle contracts stay
explicit exclusions. The complete child adaptations, source and harness hashes
are retained in each `selection.json`.

[`campaign-qualification.json`](../../tests/PumaDB.SqliteParityTests/UpstreamM19/campaign-qualification.json)
records all six completed campaigns. `qualify_campaign.py` independently reads
every losslessly compressed child event stream, verifies paired assertions,
exact IDs/occurrences, cumulative counters, the original selection and duration,
and every real cleanup count. Early exploratory receipts with an incorrect
identity-summary digest remain preserved; final campaign receipts use the
correct IDs and need no correction. All supervisors enforce at least 20% free
disk space plus a 2 GiB reserve; no successful campaign is resource-limited.

| Campaign | Backend | Child executions | Assertions | Wall seconds |
| --- | --- | ---: | ---: | ---: |
| Default one-hour soak | SQLite | 1,304 | 34,258,295 | 3,605.651 |
| Default one-hour soak | PumaDB NORMAL | 300 | 7,520,025 | 3,600.672 |
| Default one-hour soak | PumaDB FULL | 300 | 7,520,025 | 3,600.072 |
| Complete `mallocAll` selection | SQLite | 30 | 88,425 | 51.987 |
| Complete `mallocAll` selection | PumaDB NORMAL | 30 | 20,525 | 81.625 |
| Complete `mallocAll` selection | PumaDB FULL | 30 | 21,242 | 83.595 |

Every child ended with zero actual tracked resources. These differently
instrumented campaign totals are correctness evidence, not engine slowdown
measurements. The lowest observed free-disk fraction in the final managed
hour campaigns was 37.75%.

File tracking also covers raw-open, B-tree and backup-file entry points. Two
new controls demonstrate positive live-file/open counters at these entry
points and zero resources after cleanup. The full managed malloc campaigns
were rerun after that harness extension. The hour campaigns use a frozen
worker from before the extension; their four sources use the regular open
entry point, which was already tracked. Their engine includes the FTS5 fix.

## Supported permutations

[`permutations.json`](../../tests/PumaDB.SqliteParityTests/UpstreamM19/permutations.json)
contains actual Tcl-expanded membership of all 63 suites, 26 native build
profiles, 53 routing records and 343 `main.mk` target declarations. Runtime
settings, native compiler/allocator/debug profiles, optional modules and
obsolete journal/API contracts have separate explicit dispositions.

`M19PermutationTests` exercises all 768 combinations of NORMAL/FULL; UTF-8,
UTF-16LE and UTF-16BE; 512/1,024/4,096/65,536-byte pages; 2/64-page caches;
FILE/MEMORY temp storage; disabled/256 MiB mmap; foreign keys off/on; and
recursive triggers off/on. Each combination verifies the setting values,
128 Unicode rows, indexed reads/writes, live prepared reset, savepoint rollback,
TEMP data, trigger recursion, FK cascade, integrity and native reopen of the
managed file. Two further cases exercise every mapped optimizer-control mask.
Existing owned-connection, thread, process and host-VFS schedules supply lifetime
coverage. This is not a claim to rerun every source under all 768 combinations.

The original `queryplanner` selector names `test/tkt-94c04eaadb.test` and
`test/where8m.test`, neither of which exists anywhere in the pinned official
archive. Both are recorded as stale upstream selector entries, not passing or
skipped tests. Native C flags, sanitizers and allocator layouts do not map to
CLR compiler switches; their retained public behavior maps through the runtime
matrix and complete source owners.

## Public workloads and remaining source cases

All companions preserve original populations and execute in NORMAL and FULL.
Their instrumentation and invocation contracts differ from the established
benchmarks, so their elapsed ratios are separate diagnostics.

| Source | Retained population / observations |
| --- | --- |
| `speed1`, `speed1p`, `speed2`, `speed3`, `speed4`, `speed4p` | Full original Tcl loops; 23/23/30/4/11/14 speed stages respectively, paired native/managed content and integrity observations after every stage |
| `speedtest1.c` | Default size 100, all nine default mix1 groups; 85 stages, 644,440 expanded SQL calls and 300 real cold opens per policy; original native `--verify` retained separately |
| `wordcount.c` | All seven modes × rowid/WITHOUT ROWID × BINARY/NOCASE; entire pinned `genesis.tcl` caller input; 28 phases and 1,903,962 SQL calls per policy |
| `kvtest.c` | 1,000 records × 10,000 bytes, 1,000 operations; ascending/descending/original seeded-random order × SQL/BLOB × read/write × two WAL policies: 24 cases |
| `fp-speed-1.c`, `fp-speed-2.c` | All 100 original double constants and all 100 mantissas × 16 lengths × 401 exponents: 641,600 bit-exact conversion comparisons per policy |
| `startup.c`, `atrc.c` | Entire Fossil schema and real cold schema reopen; separately, original ALTER/undo generator on a valid dependency-rich caller database: 3 stages, 142 calls per policy |
| JSON monitoring sources | Unmodified seeded generator to its original ≥100,000,000-byte stop, both full text/JSONB q1 sources; 25,000-element arrays, five rows, four indexes and all three mutations; full final values, not only row counts |

Tcl speed companions remove native global allocator tuning, but retain every
original SQL population. Unrelated SQL PRNG streams are compared through counts
and integrity in those random stages; deterministic stages include full-content
digests. `speed3` rebuilds the initially empty WAL headers immediately after each
original auto-vacuum setting so its requested pointer-map layouts actually
apply. It does not substitute pager counters for correctness.

C companions replay every captured expanded SQL call, preserving outer
`ORDER BY` results, typed values, duplicate rows, complete result digests and
stage integrity. Their SQL `random`/`randomblob` fixtures are explicitly paired
and deterministic. Replaying expanded SQL does not claim the original C
prepared-statement reuse timings. The original `startup.c` Fossil schema has
unresolved application view references; `atrc` therefore uses a separate pinned
valid fixture with generated columns, indexes, FK, trigger and view. Shell
rendering, raw-file export modes and caller-selected timing repetition counts
are not managed-engine assertions.

[`remaining-source-reviews.json`](../../tests/PumaDB.SqliteParityTests/UpstreamM19/remaining-source-reviews.json)
contains 91 final source dispositions. The ticket `tkt-bdc6bbbb38` had escaped
the FTS filename router: all 12 basic-grammar cases now retain their original
commands and goldens in both modes, while its 16 enhanced-grammar cases are
listed individually. Independent FTS4/vocabulary cases in `amatch1`, FTS5 cases
in `alterlegacy` and JNI's SQL script, all five independent `shell9` SQL cases,
and three full 8,192-byte `shell2` image fixtures now have executable owners.
All 41 mixed-source reviews have final dispositions: 1,380 existing owned
identities, 251 public-contract counterparts and 780 scope exclusions, with
zero unresolved routes. These overlapping review classifications are not added
to the admission denominator.

[`binding-source-reviews.json`](../../tests/PumaDB.SqliteParityTests/UpstreamM19/binding-source-reviews.json)
pins all 130 named groups in the WASM tester and three JNI test classes. Each
group records original assertion/expansion sites and a named owned API
counterpart or foreign/optional boundary. New tests preserve original binding
vectors and UTF-8 tails, scalar/aggregate/window callbacks, virtual table rows
and LIMIT variants, metadata/reset ownership, FTS delete regression, readonly
recovery, transaction-state and limit changes, ATTACH controls, and all original
BLOB byte/range vectors. This does not claim that Java/JavaScript programs or
their pointer, object-identity, browser-VFS and JVM-buffer ABIs ran in C#.

[`support-reviews.json`](../../tests/PumaDB.SqliteParityTests/UpstreamM19/support-reviews.json)
pins every helper's complete source, command definitions and caller references,
plus seven external-payload ledgers. A helper or build target does not acquire
test-pass credit merely because its consumer is registered. Remaining optional
modules, obsolete allocator drivers and foreign bindings are listed in
[the exclusion appendix](../../tests/PumaDB.SqliteParityTests/SkippedTests.md#m1913-corpus-boundaries).

## Evidence and reproduction

`tools/M19Discovery` uses NUnit's real assembly builder and writes every expanded
case, full name and run state directly to JSONL. It preserves test-assembly
context for copied expectation files. The slow console-list attempt and the
initial context-error manifest remain unqualified artifacts. The completed
manifest has no non-runnable tests. `audit_reconciliation.py` compares every
source/manual parameter with discovery and every new fast owner with fresh
Debug/Release TRX results.

The three literal-brace source filters run freshly: 452 complete-source owners
and 45 earlier individual ports, totaling 497 tests, including 338 names
containing braces. Both ledgers are reconciled independently. All 17 historically expanded names now execute with
their exact ledger identities; none of the old expanded aliases appears in
discovery. Their historical mapping is retained, not silently rewritten.

`M19OrchestrationTests` contains 16 executable owners for the six aggregate
campaigns, six Tcl workloads and four C/generated companions. By default they
run and requalify the full workloads. Explicit
`PUMADB_M19_RECONCILIATION_EVIDENCE` mode instead verifies completed frozen
receipts and all pinned source, binary, generator and raw-event files. This mode
prints that it is verifying prior execution and grants no fresh-engine credit.
The Tcl workloads use the pre-fix frozen engine; their paths do not call the
changed FTS5 auxiliary API. Final managed campaigns and ordered C companions
use the fixed engine. Final cross-platform re-execution remains M19.14.

The Python contract suite includes actual original-parent failure/leak controls:
the first bad child terminates the default-hour driver immediately. Other
negative controls reject shortened campaigns, reordered/missing events,
nonzero resources, duplicate or missing owners, stale source spans, missing
companion modes/stages/cold opens, changed literal identities and newly
unparsed JNI queries. A dedicated C# negative control rejects lost outer
ordering and duplicate-row substitutions.

Representative commands (use new output directories to retain old evidence):

```sh
python3 tools/m19/run_native_campaign.py soak --output artifacts/m19-reconcile/new-native-soak
python3 tools/m19/run_managed_campaign.py soak --durability Normal --output artifacts/m19-reconcile/new-managed-soak
python3 tools/m19/qualify_campaign.py artifacts/m19-reconcile/new-managed-soak --output artifacts/m19-reconcile/new-managed-soak.qualified.json
dotnet test tests/PumaDB.SqliteParityTests -c Release --filter 'TestCategory=M19Reconciliation|FullyQualifiedName~M19PermutationTests'
dotnet run --project tools/M19Discovery -c Release -- tests/PumaDB.SqliteParityTests/bin/Release/net10.0/PumaDB.SqliteParityTests.dll artifacts/m19-reconcile/new-discovery.jsonl
python3 tools/m19/reconcile_corpus.py
PUMADB_CORPUS_WORKER=tests/PumaDB.SqliteParityTests/Worker/bin/Release/net10.0/PumaDB.SqliteParityWorker.dll python3 -m unittest discover -s tools/m19 -p 'test_*.py'
```

Final counts and hashed execution receipts are retained in
[`execution-reconciliation.json`](../../tests/PumaDB.SqliteParityTests/UpstreamM19/execution-reconciliation.json).
The [performance report](../performance/performance-m19-reconciliation.md)
separates matched common-path checks from the new instrumented workloads.

| Validation | Result | Execution boundary |
| --- | ---: | --- |
| New fast/correctness owners | 846 pass in Debug and 846 in Release | Fresh native/managed comparisons and contract assertions |
| Affected Tcl adapter owners | 168 pass per build | Fresh; together with the above, 1,014 per-build passes |
| Campaign and companion owners | 16 pass | Verify full execution evidence; the actual workloads are recorded above and in the companion ledger |
| Literal-ID source filters | 497 pass | Fresh Release execution; all 17 historical aliases reconciled |
| Engine unit suite | 5,148 pass per build | Fresh Debug/Release; 12 other-platform skips and three explicit timing experiments remain unexecuted |
| Python harness/reconciliation contracts | 221 pass | Includes actual first-failure/leak driver controls |
| NUnit discovery | 867,456 cases; zero non-runnable | Discovery only; all 498,532 source/manual owners occur exactly once |
| Historical storage execution reconciliation | 349,499 required named results pass | Audited latest results from 324 retained TRX files; not a fresh full sweep |

No new executable M19.13 correctness owner is skipped. Existing optional-build,
foreign-ABI and unsupported-feature boundaries remain explicit in the ledgers
and exclusion appendix. M19.14 retains fresh complete-suite execution and the
three-platform performance/coverage confirmation.
