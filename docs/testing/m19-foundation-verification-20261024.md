# M19.0–M19.2 verification — 2026-10-24

The corpus, admission infrastructure and scope reconciliation have been checked
against pinned originals, execution receipts and actual NUnit owners.
**No missing admitted original assertions were found.** The review corrected
weaknesses in completeness checks, current-source mappings and two scope
descriptions. Completion of these milestones does not establish completion of
the later feature, corpus, permutation or platform tasks.

## Corrections

- **Complete populations in both directions.** Previously, source tests checked
  every requested ledger case but did not reject an executed assertion whose
  owner had been removed from the ledger. Each source now compares its entire
  native and managed populations with the ledger, including repeated IDs and
  exclusions. The TRX audit also rejects unowned original/equivalent names and
  skips without reasons. New negative controls demonstrate these failures.
- **Explicit current mappings for all 93 non-verbatim spans.** Per-file notes
  now have individual current lines, hashes, identities and reviews, preserving
  the old evidence. These distinguish trailing whitespace in the 30-case FTS5
  loop, changed RTREE inputs/goldens, aggregate/constraint errors, renamed date
  cases and the second historical `intpkey-11.1`. Mappings add no pass credit.
- **Page-cache sources are not Windows-only.** `pcache.test` and `pcache2.test`
  had inherited the generic Windows description. Their reviews now retain
  cache pressure, pinned/dirty-page lifetime, recycling, allocation isolation
  and SQL, with native allocator/statistics boundaries separated. Execution
  work remains routed to M19.6/M19.10.

The historical-owner reconciliation additionally verifies all 103 old file/span
hashes and unique current source locations. Ambiguous replacements and excluded
cases offered as retained replacements are rejected.

## All 15 task checkboxes

| Task | Verification |
| --- | --- |
| M19.0: recursive source/support inventory | All 2,284 release files match the archive. All 1,539 scripts are inventoried, including `.tes` and `.subtest`; 259 support files have separate entries. Direct engine ownership stays separate. |
| M19.0: old release provenance/drift | All 9,712 historical SQLite assertions and 3,178 distinct setup spans verify against 3.53.4. The 59 additions, 135 changed scripts and 33 changed owned files/1,717 ports reconcile. |
| M19.0: catalogs and reproducible audit | The 622-file SLT catalog, 65 selected fixture hashes, sampling remainders, eight fuzzdata databases and 28-entry test-dbs manifest remain preserved. The historical audit regenerates exactly. |
| M19.0: actual SLT manifests/originals | Both official Fossil pins verify: each has 622 tests and 30 other files. The original manifest matches the import receipt. Only bundled SQLite C/header files differ between pins. |
| M19.0: test-dbs/supplemental inputs | All 28 bodies pass Fossil and SHA-256 verification, including both endian-specific database/WAL pairs. In-tree generators, helpers, fuzz payloads and runner inputs are present. Private TH3/dbsqlfuzz-generator boundaries remain explicit. |
| M19.0: frozen corpus/profiles/import | Corpus and default/enabled/testfixture profile checks pass. Original import fixture/provenance checks pass. Acquisition, routing and execution remain separate counts. |
| M19.1: dynamic identities/setup | Both receipts for all 415 admitted sources in 151 frozen reports were independently streamed: exactly 98,943 assertions per backend, matching IDs, occurrences, order, lines and body/golden hashes. Three named prefixes retain explicit open remainders. |
| M19.1: ledger/discovery | 98,108 retained direct assertions, 835 direct exclusions and 9,252 manual parameter owners reconcile. The original 13,743-case import is checked separately. Complete-population checks reject missing executions and unowned extra assertions. |
| M19.1: harness contracts | Golden/native comparison, typed observations, REAL bits, errors, callbacks, unordered multiplicity, invalid adaptations, failures and retries remain covered. All 46 admission controls, 15 execution-audit controls and seven receipt-audit controls pass. |
| M19.1: lanes/sharding/budgets/resume | Five lane budgets, stable path-hash sharding, seed 0, frozen runner/worker resume and full selection populations are enforced. Partial, failed, over-budget and missing-shard evidence cannot qualify; a shard does not establish global completeness. |
| M19.2: inherited scope | All 359 former blanket exclusions are reviewed without pass/exclusion credit. FTS4/shared internals, FTS5 callbacks/locale/token data, managed extensions and supported platforms stay retained. The two page-cache descriptions are corrected. |
| M19.2: 103 historical missing owners | Old file/span hashes and unique current locations verify. There are 102 retained replacement owners and one disabled `SQLITE_LEGACY_JSON_VALID` branch. The absent historical owner file contributes no coverage. |
| M19.2: release mappings | All 1,717 mappings verify, including 186 relocated spans and all 93 non-verbatim counterparts. Original hashes/goldens remain intact. Newly added assertions and current execution have separate identities. |
| M19.2: additions/recovered suffixes | All 59 additions and two previously missed suffixes reconcile: 52 optional-module source exclusions and nine retained routes covering FTS5, virtual tables, schema/mutation and WAL/fault/Windows work. |
| M19.2: skips/engine equivalents | All 188 inherited skips and 853 new source-exclusion records reconcile: 835 direct-source and 18 separately owned private-helper exclusions. All 661 references to managed equivalents resolve; all 21 inherited legacy-PRAGMA skips have modern owners. Six `wal-2.*` assertions retain their NORMAL/FULL engine owner without duplicate parity credit. |

The receipt audit (`artifacts/m19-verification-20261024/ownership-audit.json`)
checks the admission population against original executions rather than deriving
completeness solely from the discovery ledger. The
scope/owner cross-check (`artifacts/m19-verification-20261024/scope-ownership-final.json`)
records every new exclusion and its equivalent owners. In total, 790 exclusions
have an exact source/ID/occurrence match in the manual ledger, including all 661
explicit references; 63 are scope-only cases. Repeated IDs are matched by their
occurrence rather than assigned the first matching owner.

## Execution results

The focused macOS run passed **176 tests, zero failures and zero skips**.
Its TRX (`artifacts/m19-verification-20261024/focused/focused.trx`) covers
import inventory, M19 admission and Tcl adapters.

The fresh complete macOS parity run passed **123,759 tests, with 1,043 skips and
zero failures** in 24m11s: TRX (`artifacts/m19-verification-20261024/parity/parity.trx`).
The complete cohort audit (`artifacts/m19-verification-20261024/full-cohort.json`)
matches all **121,958 expected owners**, including the original import and every
explicit skip: **120,915 passed / 1,043 skipped**, with no missing, duplicate,
unowned or mismatched owners. The other 2,844 passing tests are harness checks
and supplemental regressions, not additional upstream-case coverage.

The skip list remains **835 direct-source, 188 inherited, 18 private-helper and
two pending M19.6 cases**. All names and actual reasons are in the cohort receipt.
Both existing WAL owner tests (`artifacts/m19-verification-20261024/wal-owners/wal-owners.trx`)
also passed, independently exercising the six `wal-2.*` assertions under NORMAL
and FULL. No engine fix or additional SQL port was needed for this verification.

The previous full result also passes the strengthened auditor: **108,195
expected M19 source/manual owners**, comprising **107,360 passes and 835
exclusions**, with no missing, duplicated, unowned or mismatched owners. The
complete run contained 123,749 passes and 1,043 skips. This is a
re-audit of existing execution (`artifacts/m19-verification-20261024/execution-audit-prior.json`),
not a fresh test result.

No production source changed; all 287 production files match the frozen C143
source snapshot. Tests, audit tools and evidence changed. The
[latest three-platform performance measurements](../performance/performance-fresh448-20261024-platforms.md)
remain the performance reference.

## Reproduction and boundaries

From the repository root:

```sh
python3 tools/m19/freeze.py --check
python3 tools/acquire-m19-corpora.py slt --check
python3 tools/acquire-m19-corpora.py test-dbs --check
python3 tools/audit-m19-upstream.py --check
python3 tools/m19/reconcile.py --check
python3 tools/m19/scope_review.py --check
python3 tools/m19/test_admission.py
python3 tools/m19/test_execution.py
python3 tools/m19/test_ownership.py
python3 tools/m19/audit_ownership.py --output artifacts/<new-ownership-receipt>.json
python3 tools/m19/audit_execution.py <complete-parity.trx> --output artifacts/<new-execution-receipt>.json
```

Use new output paths to preserve evidence. The ownership audit streams about
3.46 GB of saved events and verifies frozen harness hashes; it does not run SQL.
Fresh NUnit execution independently replays the paired SQL and typed traces.

Unadmitted sources, other capability branches/permutations, complete SLT and
fuzz/test-dbs execution, later feature/API tasks and M19 platform qualification
remain explicit M19.5–M19.14 work. None becomes a pass or exclusion here. The two
`temptable2` backup geometry skips remain pending M19.6, separate from the 1,041
scope exclusions.
