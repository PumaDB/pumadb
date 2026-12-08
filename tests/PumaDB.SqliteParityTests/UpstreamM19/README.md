# M19 source admission

This directory is separate from the immutable alternative-project import in
`../Upstream/` and the historical audit in `../UpstreamAudit/`.

The parity project expands `parity-ledgers.zip` and `fts-counter-contracts.zip`
into this directory when it builds. Before running a standalone Python audit
from a fresh checkout, run this target from the repository root.

```sh
dotnet msbuild tests/PumaDB.SqliteParityTests/PumaDB.SqliteParityTests.csproj -t:RestoreParityFixtures
```

For a Python-only environment, run `python3 -m zipfile -e ARCHIVE .` for each
archive from this directory. After editing the expanded files, run
`python3 tools/m19/pack_fixtures.py` from the repository root to update the
tracked archives. Every expanded file has the original contents and path.
In `mixed-source-reviews.json`, three historical observations use `<checkout>`
and `<account>` for machine-specific paths.

The [M19.13 reconciliation](../../../docs/testing/m19-permutations-reconciliation.md)
joins every acquired script/support input to its final case, guard or contract
owner. `corpus-reconciliation.json` accounts for all 1,539 inventoried scripts
(including the `.subtest` and `.tes` files), all 259 support entries and seven
external-payload ledgers. No mixed assertion remains routed to later work.
This source accounting does not substitute for case execution.

`permutations.json` retains actual membership of all 63 original suites, 26
native build profiles, 53 routes and 343 make targets. The executable runtime
matrix has 768 setting combinations plus two optimizer-control cases.
`remaining-source-reviews.json`, `binding-source-reviews.json` and
`support-reviews.json` record final remaining-script, 130-group foreign-binding,
helper/generator and optional-contract dispositions.

`campaign-qualification.json` and `companion-qualification.json` pin the full
default-hour soak, complete 30-source mallocAll campaign and full public speed
companions. `M19OrchestrationTests` executes these in full by default. An explicit
`PUMADB_M19_RECONCILIATION_EVIDENCE` manifest switches those owners to verification
of previously completed frozen executions and their raw input/receipt hashes;
that mode is never fresh-engine execution. The native allocator and owned
managed resource-fault schedules have deliberately distinct assertion counts.

`tools/M19Discovery` uses NUnit's actual assembly builder, including literal
brace identities, to produce complete discovery without console rendering of
hundreds of thousands of names. `tools/m19/audit_reconciliation.py` verifies
all 498,532 source/manual parameters exactly once, new Debug/Release executions,
the 16 complete companion owners, and all 17 historical expanded-name repairs.
The final proof is `execution-reconciliation.json`. M19.14 retains fresh full
suite and cross-platform qualification; none of these indexes manufactures
execution credit for a helper or an excluded native ABI.

The [M19.9 RTREE record](../../../docs/testing/m19-rtree-implementation.md)
owns all 27 extension scripts. `rtree-schedules.json` and the compressed
`rtree-populations/` preserve every original assertion occurrence, command
hash and golden for 26 complete sources; `rtree-reviews.json` additionally
owns the fault source, guards and helpers. `M19RtreeScheduleTests` executes
complete originals and both WAL modes. Run `tools/m19/audit_rtree.py --output
artifacts/m19-rtree/new-audit.json` to check the source population and receipts.
Full generators are intentionally in `SqliteSlow`, not the fast import lane.

The [M19.3–M19.4 verification](../../../docs/testing/m19-query-schema-verification-20261024.md)
found unregistered source populations and reopened those milestones. The
[corrected implementation](../../../docs/testing/m19-reopened-implementation.md)
records their complete ports, engine fixes, explicit later boundaries and
validation receipts; the [roadmap](../../../docs/todo.md) carries acceptance status.
`query-schema-reviews.json` records source-selection gaps, later routes and
verified inherited/profile boundaries independently of passing suite totals.
`python3 tools/m19/audit_query_schema.py` verifies that accounting;
`--require-complete` additionally rejects unfinished M19.3–M19.4 source reviews.
Neither command treats a source's presence in a ledger as proof that every
conditional branch or permutation has been ported.

The [M19.5–M19.6 built-ins/API implementation](../../../docs/testing/m19-builtins-api-implementation.md)
adds generator and API schedules, owned managed equivalents
and independently asserted native contract differences. Its separate
`builtins-api-reviews.json` now accounts for 424 candidate sources, including
explicit later fault/platform work and native ABI boundaries. Check that review
with `python3 tools/m19/audit_builtins_api.py`. Its `--require-complete` gate
now passes after porting both standalone `test/c/snprintf1.c` cases.
Reviewing or excluding a source adds no passing assertions. The execution audit
below must still reconcile every named retained owner with a complete test run.

The [M19.5–M19.9 verification](../../../docs/testing/m19-feature-verification.md)
found omitted standalone C formatting and shared FTS4 expression cases. The
[corrected implementation](../../../docs/testing/m19-feature-corrections.md)
closes them, retaining 1,214 generated expression occurrences and four balancing
occurrences under both WAL policies. `fts-expression-contracts.json` pins the
complete 1,996-query original stream and independent basic-parser observations;
`test_expression_ports.py` rejects sampled inputs or changed goldens. The RTREE
supplement now owns actual auxiliary deletion, rollback and committed reopen
under native and managed WAL/NORMAL and WAL/FULL faults. Strict source audits
pass; no original source or preexisting skip was changed.

`corpus.json` freezes all **2,284** files in the official SQLite 3.54.0 source
archive, not only its 1,539 test scripts. This includes the Tcl helpers,
permutations, generators, C/process adapters, eight fuzzdata databases,
`dbfuzz2-seed1.db`, session-only payloads, and build inputs. The retained source
notices remain in the unmodified originals. Generated workloads are not counted
as executed merely because their generator source is available.

`slt-sources.json` records complete originals at the inherited SLT revision
`db57eba95d7c412bb413da5480c8be24109a8faf` and the separately acquired current pin
`ab599cbdd0976a63c5cfc7755588f716a7621f27`. Both have 622 test files and 30 other
files. **Only `src/sqlite3.c` and `src/sqlite3.h` changed**; no test or helper was
added, removed, or changed. The inherited manifest's SHA-256 matches the original
import receipt. Original copyright/license files are included in both exports.
The SLT repository's bundled SQLite is provenance, not our native oracle.

M19.11 adds `slt-corpus.json` for all 622 original files and
`slt-existing-owners.json` to reconcile the 65 projected fixtures and their
4,031 selected owners. `tools/m19/slt_corpus.py` regenerates both from immutable
originals, checking file hashes, source spans and ordered setup dependencies.
The complete executor and independent record-by-record qualifier are described
in [the M19.11 implementation record](../../../docs/testing/m19-sqllogictest-implementation.md).

`test-dbs-sources.json` records all 28 official sample-repository payloads,
including database/WAL pairs and seven RBU files outside product scope. Each
body is verified against its Fossil SHA-1 or SHA3-256 and also has a SHA-256.
Acquisition preserves their bytes and pair names; opening or converting them
is not part of acquisition. Execution/applicability remains M19.12 work.

SQLite's `main.mk` and `test/testrunner_data.tcl` enumerate the public fuzz and
sessionfuzz inputs within the release. Their bodies, runner configurations and
generators are in the full archive manifest. The separate SLT and test-dbs
repositories are acquired in full. TH3 and the dbsqlfuzz generator are not
publicly obtainable; public regression cases attributed to them remain in
scope. None of these boundaries permits dropping a retained engine assertion.

## Reproduction

Use the official Fossil client. On macOS arm64 the acquisition used Fossil 2.28
from `https://fossil-scm.org/home/uv/fossil-mac-arm-2.28.tar.gz`, with SHA3-256
`7b93271bc54345bbe26a3406a731f6e8448cab933d70435186dbbf3e17cfd522`.
Place the verified executable at `artifacts/m19-implementation/tools/fossil`.
Set `FOSSIL_HOME` to an owned directory under `artifacts/m19-implementation/`
and clone the public repository to
`artifacts/m19-implementation/acquisition/sqllogictest.fossil`:

```sh
artifacts/m19-implementation/tools/fossil clone \
  https://sqlite.org/sqllogictest \
  artifacts/m19-implementation/acquisition/sqllogictest.fossil --user anonymous
python3 tools/acquire-m19-corpora.py slt
python3 tools/acquire-m19-corpora.py test-dbs
python3 tools/native/build.py
python3 tools/m19/build.py
python3 tools/m19/freeze.py --check
python3 tools/acquire-m19-corpora.py slt --check
python3 tools/acquire-m19-corpora.py test-dbs --check
python3 tools/audit-m19-upstream.py --check
```

The exports are under `artifacts/m19-implementation/corpora/`, indexed by their
immutable revisions. Checks run offline after acquisition. Pin changes require
an explicit new review; the acquisition tool does not silently follow `trunk`.
The original HTML challenge receipts are historical failed acquisitions, not
input manifests. Fossil cloning is SQLite's recommended route for this corpus.

The native `default` and `enabled` profiles retain their existing product
definitions. The Tcl `testfixture` has extra native test extensions and its
own page-size/configuration defaults, all recorded in `corpus.json`. Those
extensions do not expand PumaDB's feature scope. The test-only typed observer
uses public SQLite column APIs to record the rows returned by the Tcl caller's
SQL, excluding internal schema-reload SELECTs. Neither Tcl nor the observer is
a production dependency. Current execution is local macOS; M19.14 owns the
three-platform confirmation.

Both Tcl lanes use the native testfixture's **1 KiB default page size**. This is
a test profile: production defaults and the frozen performance harness remain
4 KiB. It exercises small schema roots and balancing without changing the
original fixture SQL. Connection configuration such as `writable_schema` can
precede malformed-schema loading, as in the original native tests. The reviewed
`autoinc`/`schema3` preludes disable native lookaside; the managed worker retains
ordinary owned allocations and does not invent lookaside counters.

The bridge preserves original SQL byte lengths and tails, including malformed
UTF-8, native v3 prepare flags and text bytes. Explicitly excluded EXPLAIN graph
assertions still prepare and execute the EXPLAIN statement where reviewed, so
its change-counter effects remain observable. Plan vocabulary exclusions need
separate semantic/work owners; unknown native helpers continue to fail closed.

## Coverage rules

Acquisition and discovery are distinct from admission. Original Tcl assertions
and control flow execute unchanged; native helpers without a managed mapping
fail closed. A complete file requires complete native and managed execution,
the original goldens, paired typed observations, and individually reviewed
exclusions/adaptations. Timeouts, protocol failures, source errors, and partial
shards remain incomplete. Do not turn them into skips or passing coverage.

## Executing and admitting original assertions

Build `tests/PumaDB.SqliteParityTests/PumaDB.SqliteParityTests.csproj` in Release,
then run original paths relative to `vendor/sqlite/source/`:

```sh
python3 tools/m19/run.py test/select9.test test/window3.test \
  --lane slow --output artifacts/m19-implementation/example
python3 tools/m19/qualify.py \
  artifacts/m19-implementation/example/report-0-of-1.json --admit
python3 tools/m19/test_admission.py
python3 tools/m19/reconcile.py --check
dotnet test tests/PumaDB.SqliteParityTests -c Release --filter TestCategory=M19
```

After a complete run, reconcile the actual NUnit results against the unchanged
source and manual ledgers:

```sh
dotnet test tests/PumaDB.SqliteParityTests -c Release --no-build \
  --logger 'trx;LogFileName=m19-full.trx' --results-directory artifacts/m19-final
python3 tools/m19/test_execution.py
python3 tools/m19/audit_execution.py artifacts/m19-final/m19-full.trx \
  --output artifacts/m19-final/execution-audit.json
```

The audit requires every recorded source and manual-parameter owner exactly
once, with its retained or excluded outcome. Missing tests, retries, unexpected
skips, failed tests outside the owned cohort, incomplete summaries and changed
counters cannot qualify. It hashes its inputs and includes the complete skip
list with reasons. A filtered or sharded subset cannot count as a complete run.
Fifteen negative controls exercise these rules, including unowned original
assertions and skips without reasons. This outcome reconciliation
supplements the original golden/native-trace admission checks; it does not
replace them. Use a new output path to preserve earlier audits.

An independent population audit also checks every saved native and managed
assertion against the ledger, including unowned extra assertions, repeated
occurrences, body/golden hashes, exclusions and frozen execution provenance.
It streams large receipts without keeping typed rows in memory:

```sh
python3 tools/m19/test_ownership.py
python3 tools/m19/audit_ownership.py --output artifacts/<new-ownership-receipt>.json
```

Ownership verification also checks the comparison-profile and exclusion-review
hashes before streaming execution evidence. A stale or missing review hash is
an error even when all saved assertion counts happen to match.

Fresh source tests require the entire executed population to equal the admitted
population. Checking only requested cases cannot detect an assertion removed
from the ledger. See the [M19.0–M19.2 verification](../../../docs/testing/m19-foundation-verification-20261024.md)
for corpus, mapping, scope and execution evidence.

Choose a new output directory for each run. `--resume` verifies and reuses the
original frozen runner, observer and worker binaries. It never substitutes a
new engine for an unfinished run. `--shard i/n` uses stable source-path hashes;
the report retains the entire selection population. `--until original-id`
admits an explicitly named original-source prefix only. Its remainder stays
open. `qualify.py` preserves every rejected source and its reason in
`qualification.json`; `admission.py` rejects an incomplete selection outright.

| Lane | Per-worker wall deadline | Owned files | Process-group RSS |
|---|---:|---:|---:|
| fast | 60 seconds | 256 MiB | 768 MiB |
| slow | 600 seconds | 1,024 MiB | 1,536 MiB |
| stress | 3,600 seconds | 4,096 MiB | 3,072 MiB |
| large | 14,400 seconds | 32,768 MiB | 6,144 MiB |
| platform | 600 seconds | 1,024 MiB | 1,536 MiB |

SQL progress deadlines and result-byte/row limits supplement the outer process
watchdog. Native and managed workers have separate owned directories. Absolute
directory prefixes are compared as `${FIXTURE}`; relative names, storage types,
file contents and raw receipts remain unchanged. Tcl assertion observations use
their string representation, as the original `do_test` does; typed SQL events
separately preserve INTEGER/REAL/TEXT/BLOB/NULL and exact REAL bits. Text rows
use a `text-utf8` transport tag and the complete hexadecimal UTF-8 bytes. This
retains malformed sequences and embedded NULs without passing through .NET's
replacement decoder. The Tcl façade converts those bytes with Tcl's own string
constructor and follows `tclsqlite.c`'s NUL-termination behavior; the independent
typed trace still compares every byte. Native extended error codes come directly
from `sqlite3_extended_errcode()`: its test-only symbolic formatter does not
name every extended code and must not erase the subtype.

The managed adapter executes SQL, callbacks, collations, transaction scopes,
connection limits, errors and supported statement counters through public
PumaDB APIs. Native bookkeeping handles never execute managed test SQL. Unknown
C helpers and unmapped linked native variables fail closed. The sort counter
reads real `StatementStatus.Sorts`; native opcode and allocation counters are
not fabricated. Default connection setup uses WAL/NORMAL. Original assertions
which explicitly select other behavior retain that requirement and cannot
silently pass through this setup.

Prepared-statement helpers own real public statements through opaque fixture
IDs. Bind, step, column, reset, finalize, SQL tail and status observations remain
paired. Native `-static` BLOB fixtures use their original native binding; the
managed equivalent owns a copy, as required by the public managed API. Connection
command renames move the same connection owner. The injected test clock feeds
the supported database clock rather than rewriting SQL results.

`comparison-profiles.json` contains source-hashed, individually named reviews:
unspecified generated duplicate labels in `joinC`/`joinI`, optimizer invariants in
`select9`/`e_createtable`/`whereE`/`whereH`/`index8`, and unordered prepared-row
datasets explicitly sorted by the original `e_select` and `types2` helpers.
The latter admits only the named `SELECT rowid` assertions; parameters, storage
classes, duplicates and counters remain exact. Both original goldens still have to pass. The
original positive/negative plan patterns run independently on each engine's
real plan; raw plans, SQL,
counters, setup and ordinary typed rows are retained. SQLite does not emit
`SQLITE_TRACE_ROW` for EXPLAIN; the adapter identifies EXPLAIN per statement,
including inside mixed batches. No ordinary SELECT row is discarded.

`exclusions.json` reviews individual out-of-scope branches with source, expanded
command, golden, line and occurrence hashes. Native executes and must pass each
original excluded assertion. Managed discovery records it as **excluded**,
without executing or counting it as a pass. All retained setup, subsequent
effects, counters and rows still compare; undeclared or changed exclusions fail
admission. NUnit exposes these as named skips. See [the individually reviewed exclusions](SkippedTests.md).

Each admitted assertion becomes a discoverable `M19Source[path:id:occurrence]`
NUnit case. The source executes once per fixture instance, in original order,
then each case checks its own golden and source identity. A file-level paired
failure fails all of its owners. Original IDs repeated by loops are distinct
occurrences with hashed expanded commands, goldens and native execution
receipts. Historical owners are linked rather than counted as new unique SQL
coverage. Original default-profile control flow is **not** a claim that every
compile-time branch or test permutation has executed.

The admission negative controls reject changed storage classes, NULLs, REAL
bits, duplicate/missing/reordered rows, counters, callback order, source/parameter
drift, unsupported helpers, incomplete workers, retry duplication, missing
shards and invalid comparison profiles. Existing parity harness tests also
cover error phases, unordered multisets, crashes and resource limits. Exclusion
controls reject missing native goldens, changed bodies, managed execution of an
excluded branch, missing retained cases and hidden subsequent counter changes.

`reconciliation.json` preserves the 3.53.4 import hashes, reviews the 33 changed
owned files/1,717 spans, routes added/recovered source files, resolves historical
orphan owners and records the 188 existing named scope exclusions. A revoked old
whole-file policy is a requirement for branch review, not a new exclusion or a
passing test. Feature and permutation remainders remain open until separately
admitted or individually reviewed.

### Mixed CLI, compatibility and optional-VFS sources

[`mixed-source-reviews.json`](mixed-source-reviews.json) records the branch review
of 41 mixed sources. It links 1,380 retained original identities to existing
owners, 251 identities to explicit public-contract counterparts, and records
780 scope-exclusion identities. No assertion remains routed to a later task. These review
records add **no execution, passing or skipped-test credit**; admission and the
manual-equivalent ledger supply execution ownership separately.

`M19MixedSourceTests` preserves original commands, expected results and source
hashes, then exercises public SQL/API equivalents with independent native
connections, complete typed rows, effects and transaction observations. Native
Tcl runs the original goldens before equivalents. Explicit prefix receipts for
fault-injection sources leave their fault suffixes in M19.10. Modern ALTER
equivalents remove the excluded legacy setting while retaining the complete
applicable schedule. JNI SQL assertions and the removed `genfkey` tool have
explicitly different provenance: their source commands/goldens are retained,
but executing their modern SQL counterparts does not claim the original JNI or
removed generator program ran.

`python3 tools/m19/mixed_review.py` checks source hashes, original identities,
unique manual owners, both durability parameters and later-task destinations.
The review retains CLI-only formatting, import, archive and process behavior as
separate boundaries instead of counting incidental setup SQL as an engine test.

### Deterministic native-testfixture data generators

For `insert3.test` and `trigger9.test`, both workers register a fixture-only
`randstr(min,max)` callback. It uses the original `test_func.c` alphabet and
0–999 length bounds, with an explicit seed-1 32-bit LCG in place of each engine's
unrelated PRNG state. The original loops/populations and SQL are unchanged.
Registration is recorded as an adaptation. Generator calls are not treated as
product built-ins or performance measurements, and a native assertion failure
still blocks admission. No generated-data source is admitted merely because
the helper can execute.

The manual-equivalent ledger also retains all original `where6` assertions in
both WAL modes, including within-engine bytecode equivalence and actual managed
scan/sort counters; all `changes` populations execute without sampling. See the
[implementation evidence](../../../docs/testing/m19-implementation.md).


Additional reviewed comparisons include bounded timer parameters in `selectG`,
Tcl infinity spelling in `literal`, independently checked complete program
identity in `existsexpr2`, original FK multiset assertions in `fkey5`, and the
sorted/unsorted random-result invariants in `orderby9`. Random normalization
retains duplicate identity, row count, type/range, SQL, command hashes and
connection observations; it does not replace either engine's PRNG. Raw values
remain in the receipts. Each comparison has negative controls.

The progress adapter combines the original callback schedule with the worker
watchdog. Deferred-FK status reads the actual managed status; native's unused
high-water output is zero for that status. Filename and collation-needed helpers
use public APIs. A rejected incremental-BLOB open uses `OpenBlob`; successful
Tcl BLOB channels remain unsupported and fail admission. Pager options establish
NORMAL at open without executing a schema-loading setup PRAGMA.

[`source-guards.json`](source-guards.json) separately records reviewed source
boundaries: 12 whole-file STAT4 guards, six cursor-hint/scan-status/UPDATE-DELETE
LIMIT guards, the SQLLOG guard and the unconditional upstream return in `alias.test`.
The two batch-atomic-write sources additionally require both the disabled
`SQLITE_ENABLE_BATCH_ATOMIC_WRITE` build option and a VFS advertising the
batch-atomic device characteristic. Their runtime probes and the native VFS
implementation are hashed separately; their rollback-journal contract does
not expand the WAL product scope. The complete ledger now has 140 reviewed
sources, including optional module and inactive upstream guards.
`python3 tools/m19/source_guards.py --check` verifies the original
guard/source hashes and the frozen profiles. These dispositions add no passing
or skipped assertions, and zero-case runs remain ineligible for admission.

[`source-boundaries.json`](source-boundaries.json) records 47 additional complete
reviews of optional-module or standalone-tool sources. Each review explains why
all asserted observations require the excluded component, including generated
loops and helper dependencies. Mixed sources remain outside this ledger.
`python3 tools/m19/source_boundaries.py` verifies complete source hashes and the
frozen profiles. In particular, CARRAY and STMTVTAB in the native testfixture do
not expand the default/enabled product profiles. These reviews add zero passing
or skipped assertions; they are source applicability evidence only.
