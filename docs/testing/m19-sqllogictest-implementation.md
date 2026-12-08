# M19.11: complete SQL Logic Test corpus

The complete acquired SQL Logic Test corpus now has executing owners under
`tests/PumaDB.SqliteParityTests`. Each file runs in source order against PumaDB
and pinned SQLite 3.54.0, in WAL/NORMAL and WAL/FULL. The original SQL, complete
data populations, mutations and goldens are retained. The 4,031 projected tests
remain useful fast regressions; they are a subset of this coverage, not an
additional source-case population.

## Source and coverage accounting

The inherited revision is `db57eba95d7c412bb413da5480c8be24109a8faf`. The separately
acquired `ab599cbdd0976a63c5cfc7755588f716a7621f27` revision has identical test and
generator/helper inputs: only its bundled SQLite C/header files differ. The
bundled engine is not used as the oracle. Copyright and attribution remain in
the acquired originals and the existing `Upstream/SQLLOGICTEST-COPYRIGHT.md`.

| Population | Count |
| --- | ---: |
| Catalogued test files | 622 |
| Test input bytes | 1,116,799,996 |
| Original records, including controls and conditional records | 7,421,339 |
| SQLite-active queries | 5,729,093 |
| SQLite-active statements | 210,786 |
| Expected-error statements, included above | 30 |
| Active hash-threshold controls | 616 |
| SQLite-inactive records | 1,480,844 |
| Existing projected owners reconciled | 4,031 |
| Additional support/generator/license files pinned | 30 |

| Source family | Files | Active queries | Active statements |
| --- | ---: | ---: | ---: |
| evidence | 12 | 318 | 171 |
| index/between | 13 | 122,771 | 1,847 |
| index/commute | 52 | 507,515 | 6,806 |
| index/delete | 14 | 40,525 | 120,417 |
| index/in | 13 | 130,065 | 2,842 |
| index/orderby | 31 | 310,620 | 2,335 |
| index/orderby_nosort | 49 | 490,986 | 4,181 |
| index/random | 26 | 198,234 | 9,934 |
| index/view | 16 | 53,490 | 55,739 |
| random/aggregates | 130 | 1,290,790 | 1,560 |
| random/expr | 120 | 1,198,926 | 1,440 |
| random/groupby | 14 | 133,170 | 168 |
| random/select | 127 | 1,242,799 | 1,524 |
| select1–5 | 5 | 8,884 | 1,822 |

One catalogued file, `test/index/view/10/slt_good_0.test`, is empty. It retains an
explicit zero-record owner; it does not count as a query or assertion. All ten
source `halt` records are SQLite-conditional. There are no new feature/resource
exclusions among SQLite-active records. Conditional records remain individually
visible with their original source spans and reasons; they are not counted as
executed queries. A skipped labelled query still participates in the original
driver's golden-label consistency check.

The five formerly partial files now execute all **25,342** pending queries,
including the **19,535** sampled-out generated queries. All other **603** files
are included. The current pin adds no test files.

The checked-in [corpus inventory](../../tests/PumaDB.SqliteParityTests/UpstreamM19/slt-corpus.json)
records every file hash, source record count, controls, statements, errors,
queries and deterministic coverage digest. The
[existing-owner reconciliation](../../tests/PumaDB.SqliteParityTests/UpstreamM19/slt-existing-owners.json)
maps all 65 fixtures and 4,031 owners to original source spans and exact ordered
setup fingerprints. Repeated identical records retain their equivalent source
locations and a distinct canonical source owner. Nothing is admitted by a
filename/count match alone.

## Execution and protocol contracts

`SqlLogicCorpusPorts` exposes **1,244 NUnit file/mode owners** across 16 stable
shards. `SqlLogicCorpus` uses the public managed `Database.Prepare`, `Statement.Step`
and owned value APIs and the independent native prepare/step/column APIs. It
never executes PumaDB SQL through the native engine. Each file owns two separate
databases, with its original record order and transaction boundaries. Setup is
not batched into an added transaction, sampled, or replayed independently for
each query.

The runner checks:

- Original inline or MD5/hash-count goldens after native SLT `I/T/R` rendering.
- Exact typed native/managed rows, row boundaries and duplicates, preserving
  order for `nosort` and comparing multisets for the two sorting modes.
- Expected statement errors, extended error codes and prepare/step phases.
- Mutation counters and autocommit state after successful and failing records.
- Stacked case-insensitive engine guards, active/inactive threshold changes,
  file-local labels (including actual empty results), and `halt`.
- Sequential execution of multi-statement `statement` records, including
  mutations before an expected error. A `query` executes its first SQL statement,
  matching `slt_sqlite.c`; a query tail is not an additional script.

The historical `slt_lang_aggfunc.test:480` overflow case remains its already
reviewed adaptation: both modern engines must report `integer overflow` with no
rows. The old adapter silently ignored this step error and recorded an empty
golden. Other unexpected query errors fail the run.

The bounded projected reader and complete-file reader share one grammar. Their
limits remain separate: projected fixtures keep their existing 1 MB/2,000-record/
10,000-value budgets; original files allow 8 MiB/50,000 records/1,000,000 values.
The largest original hashed result has 94,080 values. These limits admit complete
source populations without reducing data or silently dropping records.

Workers have a one-hour file deadline, a 2 GiB RSS budget, and a supervisor that
checks disk space every half second. It stops above the 20% free-space floor,
with 2 GiB extra headroom. Each campaign freezes its binaries. Incomplete,
failed, timed-out or resource-stopped runs cannot become passing evidence.
Passing workers dispose all owned databases and retain compressed per-record
receipts, source-span hashes, original result hashes, binary identities and
supervision measurements. Resume accepts only complete matching evidence.

`qualify_slt_corpus.py` independently parses the original inputs in Python and
matches every C# receipt's ordinal, original line range, byte-span hash, active
state, outcome and golden digest. It also checks the full record population,
frozen binaries, compressed event hashes, cleanup and disk reserve. Missing,
extra or reordered records fail qualification. Full-file counts alone cannot
qualify a run.

## Issues fixed

1. **Lost rows in indexed OR queries.** An OR branch pruned columns enforced by
   its index seek even when the shared WHERE predicate still needed them.
   Expressions containing an IN list used this shared-predicate path. Four
   original generated files exposed ten lost-result queries per durability.
   `PlanAccess` now retains predicate columns for these unfiltered OR branches;
   branches that evaluate their own residual retain their existing pruning.
   SQLite's `wherecode.c` OR subroutine and `untestedTerms` handling provided the
   comparison. Regression controls cover both index directions, commuted
   comparisons, NULLs, a matching IN arm and an explicit scan comparison; they
   assert that both engines actually choose `MULTI-INDEX OR`.
2. **Duplicate view/trigger error phase.** Existing-name checks ran only during
   schema execution. They now also run during preparation, as in SQLite's
   `build.c` and `trigger.c`, with the existing error text and IF NOT EXISTS
   behavior. ALTER's internal reparsing is exempt; TEMP/schema resolution is
   retained. The two original evidence files and ordinary/TEMP regressions
   cover the change.
3. **Runner script ordering.** A new end-to-end protocol test caught the initial
   ADO runner preparing an entire script before executing its CREATE statement.
   Direct prepare/step loops now preserve `sqlite3_exec` ordering, partial
   mutation effects before an error and the first-statement-only query contract.

## Validation and performance

The final local macOS campaigns passed **all 1,244 file/mode runs in Release
and all 1,244 in Debug**. Each configuration executed 11,458,186 query pairs and
421,572 statement pairs against both engines, and retained 14,842,678 original
record receipts including controls/conditionals. Independent qualification
matched every receipt to its exact original source span and golden.

| Validation | Release | Debug |
| --- | ---: | ---: |
| Complete original file/mode runs | 1,244 passed | 1,244 passed |
| Independent receipt reconciliation | 14,842,678 records | 14,842,678 records |
| Full-corpus NUnit owners plus protocol/engine regressions | 1,265 passed | 1,265 passed |
| Existing selected SLT owners | 4,031 passed | 4,031 passed |
| Engine suite | 5,134 passed, 15 not executed | 5,134 passed, 15 not executed |

There are zero failures in these final runs. Debug's NUnit result combines the
1,265 new/contract owners and 4,031 existing SLT owners: **5,296 passed**. The
engine TRX files contain 12 existing platform skips and three explicit performance
experiments that are not correctness tests; these are unrelated to the SLT
corpus. Source accounting does not multiply coverage by the number of
durability modes, configurations, native/managed executions or duplicate fast
projections.

Final evidence:

- Release campaign (`artifacts/m19-slt/release-final/report.json`) and
  independent qualification (`artifacts/m19-slt/release-final/qualification.json`).
- Debug campaign (`artifacts/m19-slt/debug-final/report.json`) and
  independent qualification (`artifacts/m19-slt/debug-final/qualification.json`).
- Release NUnit owners/contracts (`artifacts/m19-slt/nunit-release-confirm/corpus-and-contracts.trx`),
  Release existing owners (`artifacts/m19-slt/existing-release/existing-slt.trx`),
  Debug combined owners (`artifacts/m19-slt/nunit-debug-final/corpus-contracts-existing.trx`).
- Release engine suite (`artifacts/m19-slt/core-release/core.trx`) and
  Debug engine suite (`artifacts/m19-slt/core-debug/core.trx`).
- Fresh NUnit execution (`artifacts/m19-slt/nunit-fresh-owner/fresh-owner.trx`)
  also passed in both modes without cached evidence; resuming its complete
  matching NORMAL receipt was verified separately.

The largest sampled worker RSS was **203.3 MiB**. The longest original file took
**14.42 seconds in Release** and **29.79 seconds in Debug**. The minimum free disk
fraction across final corpus campaigns was **22.91%**, above the required 20%.
These timings include harness work and are resource diagnostics, not engine
performance comparisons. All final workers cleaned their databases. Earlier
discovery/runner diagnostics remain separate from final evidence.

The unchanged 28-scenario recurring watchlist ran without competing test
workers, using the committed `ae686c16` engine rebuilt in an isolated source
snapshot and the fixed engine with the same frozen harness. Each case has two
process repetitions, seven alternating native/managed timing pairs per process,
and the existing warmups. All result validations passed. No scenario met the
repeated **>10%** managed-regression criterion; median managed-time changes were
**−2.6% to +3.8%**. Ratio shifts also reflect changes in native timings, so they
are reported alongside managed-time changes rather than treated as proof of a
managed regression.

For these **28 controls**, cumulative counts below **1× / 1.2× / 1.6× / 2× / 5×**
were **2 / 11 / 17 / 23 / 28** both before and after. This was a focused regression
check, not a fresh 448-scenario census; no 448 counts are inferred from it.

| Scenario | Before / SQLite | After / SQLite | Managed time change |
| --- | ---: | ---: | ---: |
| prepare finalize / NORMAL | 1.135–1.196× | 1.126–1.154× | +0.9% |
| prepared primary key lookup / NORMAL | 1.111–1.128× | 1.135–1.187× | +2.8% |
| batched insert / NORMAL | 1.215–1.258× | 1.328–1.350× | +0.7% |
| batched insert / FULL | 1.208–1.231× | 1.235–1.256× | +2.2% |
| single insert commits / NORMAL | 1.280–1.291× | 1.249–1.259× | -2.6% |
| single insert commits / FULL | 0.823–0.891× | 0.848–0.889× | +3.6% |
| indexed update same rowid / NORMAL | 1.163–1.185× | 1.163–1.171× | -0.6% |
| indexed update changed rowid / NORMAL | 1.245–1.257× | 1.238–1.245× | -0.6% |
| indexed update interior pages / NORMAL | 1.129–1.133× | 1.134–1.134× | +0.6% |
| indexed update moving rowids / NORMAL | 1.079–1.097× | 1.075–1.082× | +0.3% |
| indexed update all values changed / NORMAL | 1.160–1.176× | 1.162–1.162× | +0.2% |
| indexed update interior all values changed / NORMAL | 1.156–1.173× | 1.169–1.170× | +0.2% |
| update with unaffected index / NORMAL | 1.343–1.349× | 1.328–1.333× | -1.3% |
| scan / prepare | 1.647–1.746× | 1.705–1.725× | -0.2% |
| scan / execute | 0.791–0.841× | 0.765–0.768× | -2.5% |
| aggregate / prepare | 2.744–2.757× | 2.739–2.966× | +3.8% |
| aggregate / execute | 1.525–1.584× | 1.544–1.590× | -1.0% |
| sort top100 / prepare | 2.123–2.163× | 2.178–2.196× | +0.7% |
| sort top100 / execute | 1.948–1.974× | 1.920–1.951× | -1.8% |
| join / prepare | 4.554–4.651× | 4.469–4.611× | -0.6% |
| join / execute | 2.272–2.273× | 2.263–2.264× | -0.4% |
| fts4 / term / memory | 1.885–1.908× | 1.925–1.975× | +1.8% |
| fts4 / update-changing / memory | 1.027–1.033× | 1.051–1.060× | +1.3% |
| fts5 / term / memory | 2.397–2.500× | 2.396–2.624× | +0.9% |
| fts5 / update-changing / memory | 1.147–1.152× | 1.165–1.165× | +2.7% |
| rtree / range / memory | 1.736–1.802× | 1.731–1.801× | -0.7% |
| rtree / point / memory | 1.905–1.912× | 1.887–1.926× | +0.3% |
| rtree / update-changing / memory | 1.729–1.748× | 1.717–1.745× | -1.7% |

A separate two-process AB/BA check of the existing `or_in` query identity
validated the affected OR access family: preparation was **1.973–2.031×**
SQLite (**+1.0%** managed time); execution was **2.031–2.033×** (**−0.1%** managed
time). The original lost-row cases cannot support a before/after speed claim:
the old engine returned incorrect results. Their full replay and fast
regression tests establish correctness instead.

Performance evidence: before manifest (`benchmarks/results/m19-slt-before-manifest.json`),
after manifest (`benchmarks/results/m19-slt-after-manifest.json`),
comparison (`artifacts/m19-slt/performance-comparison.json`),
OR/IN runs (`artifacts/m19-slt/or-in-performance.json`),
committed-engine provenance (`artifacts/m19-slt/baseline-source/provenance.json`),
and disk supervision (`artifacts/m19-slt/performance-supervision.json`).
The standard SQL/FTS/RTREE performance identities and their denominators are
unchanged. These checks qualify local macOS; M19.14 retains the final
three-platform obligation.


## Reproduction

Acquire the immutable bodies using the instructions in
[`UpstreamM19/README.md`](../../tests/PumaDB.SqliteParityTests/UpstreamM19/README.md),
then build the pinned native oracle with `python3 tools/native/build.py`.

```sh
python3 tools/m19/slt_corpus.py
dotnet build tests/PumaDB.SqliteParityTests/PumaDB.SqliteParityTests.csproj -c Release
python3 tools/m19/run_slt_corpus.py --workers 8 --output artifacts/slt-new-release
python3 tools/m19/qualify_slt_corpus.py artifacts/slt-new-release
PUMADB_SLT_CORPUS_EVIDENCE=artifacts/slt-new-release dotnet test \
  tests/PumaDB.SqliteParityTests/PumaDB.SqliteParityTests.csproj -c Release --no-build \
  --filter TestCategory=M19SltCorpus
```

Use a new output directory for each build. Use `--configuration Debug` after a
Debug build for the assertion-enabled campaign. `--file test/select5.test`,
`--mode NORMAL`, or `--shard 0 --shards 16` select deterministic subsets without
altering the source. Such subsets are not whole-corpus completion evidence.
Without `PUMADB_SLT_CORPUS_EVIDENCE`, each NUnit owner performs a fresh supervised
execution; with it, the owner validates the retained matching binaries and
complete event digest. The 448-scenario performance denominator is unchanged.
