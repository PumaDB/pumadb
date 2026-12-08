# M11 performance and completion evidence

This is the original M11 completion snapshot. See [optimization 1](performance-m11-optimization-1.md)
for current implementation changes, 3,246-test validation and 342 scenario measurements.

M11 implements managed FTS4, FTS5 and RTREE with native-compatible shadow/index formats
and the retained tokenizer, auxiliary and callback APIs. **All 3,224 tests pass**
(87 new extension cases, including eight process-crash cases); Release builds have
zero warnings/errors. Generated grammar/Lemon, function/runtime catalogs and pinned
Unicode tables pass their checks. Development and measurements remain local macOS
arm64: Apple M4 Max, macOS 26.6.2, .NET 10.0.12, untiered Release JIT.

**The overall 1.2× performance objective is not achieved.** Functional completion
includes explicit managed algorithm adaptations: eager posting caches, complete
compaction instead of page-budgeted incremental merging, and RTREE split/layout
choices. [Implementation and source comparisons](../milestones/milestones-m11.md) describe those
limits. M12 reliability/platform qualification and M13 performance work remain open.

## Final extension measurements

Every ratio is **managed median elapsed / native SQLite median elapsed**; smaller is
better. Ranges contain two independent runs, each with three warmups and seven
alternating samples. Setup/open/prepare are excluded; binding, result consumption,
reset and commit/index flush are included. These are small, warm, 1,000-row fixtures,
not large-index or cold-cache qualification. WAL modes and transaction profiles stay
separate. FULL ratios include variable local sync latency; a lower FULL ratio is not
proof that CPU work became cheaper.

| Scenario | FTS4 | FTS5 | RTREE |
| --- | ---: | ---: | ---: |
| Term | 2.85–2.90× | 3.21–3.22× | — |
| Phrase | 1.87–1.89× | 2.98–2.98× | — |
| Prefix without prefix index | 3.56–3.60× | 3.00–3.06× | — |
| Prefix with prefix index | 2.77–2.79× | 3.23–3.26× | — |
| Rowid point | 5.36–5.45× | 4.34–4.41× | 2.40–2.44× |
| Bounding-box range | — | — | 3.61–3.64× |
| Original constant update | 2.01–2.09× | 2.16–2.19× | 10.16–10.17× |
| Changing update | 1.70–1.70× | 2.03–2.10× | 10.30–10.51× |
| Insert | 8.06–8.10× | 9.65–9.67× | 10.86–10.87× |
| Delete | 6.65–6.70× | 10.02–10.06× | 8.19–8.27× |
| Snippet | 4.24–4.30× | 3.40–3.40× | — |
| Rank top 10 | — | 2.44–2.48× | — |
| NORMAL update batch | 1.72–1.75× | 1.91–1.95× | 9.72–10.09× |
| FULL update batch | 1.71–1.72× | 2.06–2.09× | 9.56–9.88× |
| NORMAL individual commits | 3.59–3.64× | 1.68–1.70× | 2.77–2.85× |
| FULL individual commits | 2.29–2.44× | 1.37–1.46× | 1.75–1.79× |

The [complete tables](performance-m11-scenarios.md) include both engine times,
operations and managed allocations for all **39 extension scenarios**, plus all
**291 prior-layer controls/phases**. The machine-readable summary (`benchmarks/results/m11-summary.json`)
and 180-report evidence manifest (`benchmarks/results/m11-evidence-manifest.json`)
retain the measurements, earlier checkpoints and follow-ups. Native allocation is
not measured. Query and independent final-state checksums agree in every final case.

Prefix indexing lowers managed elapsed time even where its ratio is higher: SQLite's
own prefix-index path also becomes faster. Use the absolute times in the detailed
table when comparing different scenarios. Snippet allocations are per query, including
hundreds of output rows, not per individual snippet.

## Improvements measured during implementation

The early RTREE checkpoints exposed repeated node/mapping work, generic callback
wrappers and unplanned UPDATE scans. Bounded node caching, dirty-node/mapping tracking,
BestIndex for virtual DML and direct built-in cursor calls remove those costs. FTS
checkpoints exposed eager match-position construction, hash-set phrase/prefix joins,
redundant content-version index reloads and sparse FTS5 pages. The retained changes
use lazy positions, ordered posting joins, prefix indexes, cache version tracking and
packed multi-term leaves with reusable encoding buffers. Hidden columns and callback
closures are omitted when the query does not need them.

RTREE checkpoints 1 (`benchmarks/results/m11-rtree-checkpoint-1.json`) and
2 (`benchmarks/results/m11-rtree-checkpoint-2.json`),
checkpoint 3 (`benchmarks/results/m11-checkpoint-3.json`),
4 (`benchmarks/results/m11-checkpoint-4.json`),
5 (`benchmarks/results/m11-checkpoint-5.json`),
6 (`benchmarks/results/m11-checkpoint-6.json`),
7 (`benchmarks/results/m11-checkpoint-7.json`) and
8 (`benchmarks/results/m11-checkpoint-8.json`) preserve development measurements.
Checkpoints 1–4 used the earlier JIT setup, while 5–7 used untiered execution;
the expanded V2 harness adds durability, mutation and state checks. **Do not subtract
ratios across those different harness/JIT configurations as a pure code improvement.**
Checkpoint 7 also retains the rejected overly aggressive FTS4 compaction threshold,
which increased its constant-update ratio to 27.06×; the threshold was corrected.

The final controlled comparison uses identical harnesses for engine `99a0e3df…`
(packed FTS5 pages, before pending-term undo/rowid lookup fixes) and the final engine:

| Retained change | Evidence from the final matched pairs |
| --- | --- |
| Journal pending-term changes instead of flushing at every statement savepoint | FTS4 insert elapsed time falls 88.8–88.9%; FTS5 falls 83.1%. Native-compatible segments still flush at commit/threshold/maintenance boundaries. |
| Push FTS rowid constraints into indexed shadow SQL, and skip posting load for content-only reads | Rowid point elapsed time falls about 97%; FTS4 changing updates fall 89.9%, FTS5 85.4–86.0%; deletes fall 90.5% / 87.4%. The update/delete gains combine this change with pending-term journaling. |
| Retain full rollback ownership with immutable pending entries and a change journal | Failed multirow statements and nested/repeated rollback across flush/rebuild/optimize match native results. Ordinary statements record changed entries instead of copying the pending index. |
| Guard the planner's second column-usage walk | Long PRAGMA preparation had risen 8.9–9.1% versus M10. Recompute only when constraints were omitted: final long runs are −0.3% / +0.9%. All extension/framework tests remain passing. |

The extension baseline already contains the earlier query/page-packing improvements;
its query times are generally stable in the final comparison. Final term/prefix/phrase
changes include small increases up to 7.8%, so this is not a claim of zero overhead.
Original constant-update controls remain beside changing updates, inserts and deletes.
The original rowid-lookup deficiency and earlier candidate timing flags are retained,
not replaced with easier fixtures.

## Current earlier-layer state

These use the completed M10 optimization at commit `b1b0d8b` as baseline. Native
slowdowns below are final-engine observations; the detailed tables preserve managed
time changes, original fixtures and distinct native-owned diagnostics.

| Area | Representative final native slowdown | Remaining issue |
| --- | --- | --- |
| M1 dense / alternating wide records | Encode 2.22× / 2.14×; decode 1.01× / 0.84× | Wide encoding and generic bounded decoding remain open; NULL-heavy header encode/decode 0.79× / 0.92×. |
| M1 short UTF-16→UTF-8 | LE 1.57×; BE 1.54× | Short conversion ownership/work remains above target. |
| M2 VFS | I/O/path/lock transitions 1.02–1.10× | Database lock-owner churn 2.44×; generic ownership diagnostic 60.28× is a separate contract. |
| M3 reads | Caller-buffer hot 0.97×; owned hot lease 1.94×; cyclic 1.06–1.10× | Lease ownership costs remain. |
| M3 WAL | NORMAL batch 0.93×, growing 1.32–1.35×; FULL batch 1.01×, growing 1.17–1.25× | Growing WAL and I/O variation remain visible; conservative-PSOW controls retained. |
| M4 B-tree/index | Original seek 1.29×, scan 1.70×, index-prefix seek 1.44× | General/owned cursor paths remain above target. Native-owned controls are separate at 0.99× / 0.59×. |
| M5 preparation | Point 1.59–1.66×; original UTF-8 long tails 2.84–2.93×, quoted tail 3.48–3.61× | Longer follow-ups: long tail 2.32–2.38×, quoted 2.78–2.89×. Full SQL/tail contracts remain unchanged. |
| M6 execution | Expressions/lookup/narrow scans 1.00–1.12×; wide projection 0.59× | Near-target common scalar/scan paths retained. |
| M7 sustained DML | 1.01–1.14× | Original short, sustained, moving-rowid and NORMAL/FULL cases retained. |
| M8 queries | Execute 0.53–5.08×; prepare 1.47–11.43× | Join, materialization, general query iteration and preparation costs remain. |
| M9 built-ins | Execute 0.96–3.04×; prepare 1.74–13.72× | JSON/virtual-table preparation and some formatting/iteration remain. |
| M10 APIs | Scalar callback 1.55–1.59×; aggregate 3.01–3.06×; window 1.68–1.69×; collation DISTINCT 2.98× | Callback/collection work remains. Bind/columns 0.87–0.92×, metadata 0.29–0.30×; all fourteen scenarios retained. |

## Regression review

The initial final-candidate matrix flagged ADD COLUMN, JSON-tree execution, JSONB-each/
PRAGMA preparation and ranking-window timings. Follow-ups did not consistently reproduce
those increases, except PRAGMA preparation. Source comparison identified the redundant
planner walk; the long before/after diagnostic confirmed its removal. The final suite
and all matrices were rerun against that corrected engine.

The corrected final matrix has isolated short-sample flags: aliased-expression and
UTF-8 tail preparation, JSONB-tree execution (+23.2%) and UNION ALL execution (+26.5%).
Longer matched runs retain the same SQL/contracts: 32× preparation counts and 64× query
execution counts. Preparation changes range −3.8% to +2.1%; JSONB-tree execution is
−1.2% / −6.0%, and UNION ALL is +3.9% / +2.3%. JSONB-tree preparation is still +7.1% /
+8.8%, a visible smaller increase. A CREATE INDEX sample rises 121.7% managed and
128.0% native, with slowdown 1.02×; this is shared timing variation, not evidence of
an engine-specific doubling. No final API or extension scenario rises over 10% in
either full matched pair.

There is **no established repeatable >10% engine-specific regression** after the
planner fix. This is not a zero-regression guarantee: short-sample flags, smaller
changes and all earlier observations remain in the reports. The same controls should
continue on a controlled runner; local timings do not certify other hardware, cold
caches, concurrent load or release performance budgets.

## Next optimization targets

| Priority | Source comparison / observed cost | Work to measure next |
| --- | --- | --- |
| 1 | Native FTS uses streaming segment/doclist cursors; this port eagerly loads managed posting maps. Native writes append compact pending doclists; managed inserts/deletes allocate term/row containers and shadow-SQL frames. | Bound the posting cache, add lazy term seeks and native doclist accelerators; benchmark cold first MATCH and much larger corpora. Reduce per-token/node and shadow-statement allocation while preserving rollback history. |
| 1 | Native FTS merge state budgets work across levels; the managed policy completely compacts qualifying indexes. Contentless-delete currently compacts on flush. | Implement resumable merge work and native origin/tombstone emission/threshold scheduling; measure write amplification, latency and memory across sustained writes. |
| 2 | RTREE mutations remain about 8–11× in memory; native keeps compact node/cell representations and cheaper internal statement/cursor state. | Reuse node/cell buffers, retain safe node state across edits, reduce shadow SQL work, and evaluate native forced reinsertion. Keep split/condense/native-round-trip and read-lock tests. |
| 2 | Simple FTS/range queries remain roughly 2–4×; rowid points 4–5× despite removal of the full scan. | Reduce virtual cursor/constraint setup, rowid-array materialization and nested content lookup overhead. Keep full predicate/affinity and auxiliary lifetime semantics. |
| 3 | Snippets/ranking retain per-row token/position/result allocation; the broader corpus is still small. | Reuse token/position scratch and rank state; add multilingual, long-document, sparse/common-term, synonym and custom-callback corpora. Preserve invalid UTF-8 byte output and reduced-detail contracts. |

The complete merge/cache/RTREE adaptations are described in [M11 coverage](../milestones/milestones-m11.md).
They are implementation tradeoffs with remaining performance work, not new exclusions
from the retained feature set. Process-crash tests verify atomic recovery with the OS
cache alive; they do not establish power-loss durability.

## Reproduction and provenance

Final engine SHA-256:
`bbd6baccc28592ad3a1816fd833965efae1b98931e09a8fa1645442e623fc69f`.
Core baseline SHA-256:
`e2f41c21b8188ce27f3163d3fc4f6adfe6a6a15d980a2397b05ebe77308129f6`.
Extension optimization baseline SHA-256:
`99a0e3df2745f664b3ac3ceb34448f930901e75815fbde6259c76325a0693ed3`.
The native helper uses unchanged SQLite 3.54.0 with `-O3 -DNDEBUG` and
`SQLITE_ENABLE_FTS4`, `SQLITE_ENABLE_FTS5`, `SQLITE_ENABLE_RTREE`.

Frozen local archives are `artifacts/performance/m11-complete` (extension harness),
`m11-complete-extension-baseline` (same harness with the earlier extension engine),
`m11-baseline` / `m11-complete-controls` (matched M1–M9 harnesses), and
`m11-api-baseline` / `m11-complete-api` (matched fourteen-case API harnesses).
The older general SQL archive has only ten API cases, so the API comparison uses its
own matched harness rather than mixing those versions. These ignored build archives
are local artifacts; tracked source and JSON hashes provide the durable evidence.

```sh
python3 tools/run-m11-extensions.py --baseline artifacts/performance/m11-complete-extension-baseline --current artifacts/performance/m11-complete --prefix m11-final-extensions
python3 tools/run-m8-controls.py --baseline artifacts/performance/m11-baseline --current artifacts/performance/m11-complete-controls --prefix m11-final-controls
python3 tools/run-m9-comparison.py --baseline artifacts/performance/m11-baseline --current artifacts/performance/m11-complete-controls --prefix m11-final
python3 tools/run-m10-api-comparison.py --baseline artifacts/performance/m11-api-baseline --current artifacts/performance/m11-complete-api --prefix m11-final
python3 tools/run-m11-followups.py --final-flags
python3 tools/report-m11.py
```

Run timing processes serially, without builds/tests running concurrently. The scripts
set `DOTNET_TieredCompilation=0`; all sample medians, counts, environment and exact
engine/harness/helper hashes are retained. Diagnostic archives use matching harnesses
with optional longer-run selectors; default workload counts stay unchanged. See
[fixtures](../testing/fixtures.md#m11-full-text-and-spatial-fixtures) for a fresh-build command
and the deterministic text/spatial corpus. The full test result is
`tests/PumaDB.Tests/TestResults/m11-planner-final.trx`; the evidence manifest records
its hash and the tested assembly/source identities.
