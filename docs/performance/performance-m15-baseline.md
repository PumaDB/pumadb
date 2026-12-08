# M15 performance baseline and optimization priorities

Measured **2026-10-17, 20:47:57–20:51:59 UTC**, on local macOS 26.6.2 arm64,
Apple M4 Max, .NET SDK 10.0.401 / runtime 10.0.12, Release with untiered JIT.
The current engine was rebuilt from commit `721ed76` after the median/transfer
optimization. No production engine code or benchmark workload was changed in this pass.

**The overall <1.2× goal remains open.** Of **448 scenarios**, **139** measure strictly
below 1.2× in both independent runs, **301** measure at least 1.2× in both, and **8**
cross the threshold. The counts include explicitly labelled subsystem/ownership
diagnostics, preparation phases and overlapping controls; they are not production
frequency weights or a percentage of the entire engine that is qualified.

The [complete inventory](performance-m15-baseline-scenarios.md) enumerates all 448
scenarios with both native/managed times, slowdown ratios, operation counts and
allocations. The summary (`benchmarks/results/m15-baseline-summary.json`) and
manifest (`benchmarks/results/m15-baseline-manifest.json`) retain machine-readable
results and 56 hashed raw reports. [M15 in the roadmap](../archive/todo-m0-m17-2026-10-21.md#m15--close-the-native-performance-gap-on-local-macos)
contains the implementation, testing and performance gates for the remaining work.

## Current state by scenario

Slowdown is **managed median elapsed time / pinned SQLite median elapsed time**.
Ranges below span the two fresh runs and, where named, the specified variants.
They are not confidence intervals. Preparation and execution are separate, and
NORMAL/FULL and ownership controls remain distinct in the complete inventory.

| Area / scenario | Slowdown vs SQLite | Implication |
| --- | ---: | --- |
| M1 dense / alternating-NULL 143-column encode | 1.96–2.17× / 2.17–2.24× | Wide encoding is still a common-path gap. |
| M1 corresponding dense / alternating decode | 0.97–1.01× / 0.83–0.84× | Preserve these fast owned decoders. |
| M1 generic bounded varint decode, all four distributions | 1.38–2.56× | Packed headers and exact-span edges are the largest cases. |
| M1 short UTF-16 LE / BE to UTF-8 | 1.49–1.63× / 1.35–1.53× | Short conversion setup remains visible. |
| M1 value comparison / eight-byte WAL checksum | 1.26–1.28× / 1.33–1.35× | Smaller residual targets; long checksum controls pass. |
| M2 read/write/length/path operations | 1.00–1.07× | Preserve native I/O boundaries. |
| M2 already-held database lock / database owner churn | 2.00–2.01× / 2.19–2.25× | Production ownership bookkeeping needs investigation. |
| M2 generic range-lock owner churn | 56.63–57.70× | Different operation contract; see qualification below. |
| M3 hot owned lease / caller-buffer read | 1.99–2.05× / 1.02–1.03× | Ownership costs are substantial; caller-buffer reads already pass. |
| M3 cyclic cache-miss owned / caller-buffer reads | 1.09× / 1.06× | Warm OS cache, not cold-disk I/O. |
| M3 NORMAL batch / 300–3,000 growing-WAL commits | 0.99× / 1.65–1.72× | Short-commit overhead matters even though batching passes. |
| M3 FULL batch / 300 commits / 3,000 commits, native-default | 0.98–0.99× / 1.26× / 0.97–1.32× | Long FULL result is noisy and crosses the target. |
| M3 FULL conservative PSOW batch / growing commits | 0.97–0.98× / 1.03–1.14× | Keep this durability control separate. |
| M3 basic page-1 NORMAL commit, checkpoint-inclusive | 1.63–1.65× | Checkpoint-inclusive subsystem gap remains. |
| M3 unchanged savepoint rollback | 0.23–0.25× | Preserve the existing fast path. |
| M4 owned table seek / scan versus native caller buffer | 1.24–1.28× / 1.64–1.74× | Includes owned result copies. |
| M4 same seek / scan versus native owned allocation | 0.98–0.99× / 0.67–0.68× | Different allocation/lifetime models; do not erase the original controls. |
| M4 index-prefix seek / owned-native control | 1.39–1.42× / 1.13–1.15× | General search and ownership remain separate targets. |
| M5 held-read point / 16-column projection prepare | 1.59–1.76× / 1.35–1.40× | Both string and owned UTF-8 variants included. |
| M5 named 64-column projection prepare, both transaction modes | 0.61–0.64× | Preserve the fast wide-name path. |
| M5 full SQL/tail materialization, owned UTF-8 | 2.58–2.78× | Full ownership/decoding contracts remain required. |
| M5 quoted-semicolon tail, owned UTF-8 | 3.38–3.56× | Includes correct first-statement/tail boundaries. |
| M6 all seven prepared execution controls | 0.31–1.12× | All pass the threshold in both runs. |
| M7 sustained DML / five maintenance controls | 1.02–1.17× / 0.28–1.19× | All pass; short transactions still need separate attention. |
| M7 short AFTER INSERT trigger audit | 1.75–1.76× | Explicit regression-isolation and optimization target. |
| M7 short update with unaffected index | 1.20–1.23× | Both unrounded ratios exceed 1.2×. |
| M8 join prepare / execute | 10.60–11.39× / 2.88–2.95× | Shared prepare/binding and query pipeline priority. |
| M8 derived table / correlated subquery execution | 5.29–5.73× / 4.87–4.88× | Planner/materialization and per-row work need source comparison. |
| M8 general aggregate / left join / top-100 sort execution | 4.44–4.62× / 4.62–4.69× / 2.67–2.70× | Common execution gaps, not uncommon exceptions. |
| M8 scan / INTERSECT / collation DISTINCT execution | 0.72–0.73× / 0.55–0.56× / 1.00–1.02× | Retain these controls during shared pipeline changes. |
| Median covering scan / table scan | 1.24–1.37× / 1.58–1.65× | Covering median is close, but neither consistently meets target. |
| Median FILTER / expression / index range | 3.93–4.04× / 3.34–3.39× / 4.95–5.05× | Extend the direct aggregate paths without weakening semantics. |
| DISTINCT median / three percentiles / grouped percentiles | 1.08–1.10× / 0.80–0.83× / 0.94–0.97× | Preserve the recent optimization gains. |
| Covering count/sum/avg control | 3.36–3.37× | Aggregate dispatch costs also affect ordinary aggregates. |
| Sliding median 32 / percentiles 128 | 1.68–1.69× / 2.18–2.25× | Input/frame/result ownership remains expensive. |
| M9 json_each / json_tree prepare | 13.52–13.56× / 11.97–12.39× | Largest common preparation gaps. |
| Filtered JSON traversal prepare / execute | 12.67–12.68× / 3.34–3.36× | Shared preparation plus traversal/materialization work. |
| M9 json_each / jsonb_each execution | 2.93–3.01× / 2.56–2.58× | Cursor/column ownership and dispatch targets. |
| Numeric / transcendental math execution | 1.72× / 1.84–1.86× | No per-query allocation in these loops; allocation alone cannot explain the gap. |
| M10 scalar / aggregate / window callbacks | 1.65–1.70× / 3.05–3.09× / 1.69–1.80× | Includes scan and multiple-window controls. |
| M10 custom-collation sort / DISTINCT | 2.43–2.44× / 2.92–3.03× | Comparator and query materialization costs. |
| Same-size backup / cross-page-size backup | 1.35× / 2.50–2.70× | Cross-size endpoints differ; retain explicit contract labels. |
| VACUUM INTO 4096 / 1024-byte pages | 3.16–3.26× / 2.68–2.91× | Rebuild/allocation work is still significant. |
| Original indexed generated-column transfer | 1.49–1.58× | Previous major gain retained, target still open. |
| Resident / narrow / overflow transfer | 1.48–1.51× / 1.44–1.50× / 1.36–1.40× | Keep all controls during preformatted-cell work. |
| No-index / nonempty-target / 512-byte-page transfer | 1.36–1.70× / 1.41–1.44× / 1.60–1.70× | I/O/layout and ownership differences remain visible. |
| FTS4 ordinary term / phrase / prefix | 2.82–2.85× / 1.98–2.00× / 3.81–3.90× | Original small ordinary-content read controls. |
| FTS5 ordinary term / phrase / prefix | 3.28–3.37× / 3.09–3.11× / 3.29–3.36× | Distinct from large cached-LIMIT fixtures. |
| FTS4 memory insert / delete | 8.14–8.21× / 6.47–6.57× | Large write-path opportunities. |
| FTS5 memory insert / delete | 9.62–9.65× / 10.37–10.46× | Ordinary-content writes are a first-priority gap. |
| Contentless FTS5 update batch, NORMAL / FULL | 7.63–7.79× / 7.08–7.10× | Preserve both durability modes. |
| Contentless FTS5 memory delete commits | 7.43–7.51× | Investigate historical deterioration with matched archives. |
| FTS5 cold 60k-row ASC / DESC LIMIT | 2.29–2.33× / 2.66–2.79× | Cold setup/iterator costs remain. |
| FTS5 broad cold / complete warm scans | 4.70–4.91× / 3.17–3.37× | Full-result costs are still above target. |
| FTS5 cold phrase / boolean / prefix | 5.23–5.30× / 2.82–2.96× / 3.57–3.67× | Streaming composition and lazy positions remain targets. |
| FTS5 large OFFSET / complete cold DESC | 4.62–4.86× / 3.17–3.31× | Retain full-work controls beside early-LIMIT gains. |
| FTS5 repeated streaming ASC / DESC LIMIT | 0.23× / 0.38× | Includes first cold query; preserve these fast paths. |
| FTS5 cached ASC / DESC LIMIT | 0.79–0.81× / 0.50× | Initial complete scan is included in cache-history timing. |
| FTS5 cached reverse rowid-bound / prefix LIMIT | 0.21× / 0.39–0.40× | Existing cache wins do not establish cold-query parity. |
| FTS5 complete merge / optimize | 2.52–2.62× / 2.59–2.74× | Completion endpoints need further work. |
| FTS5 default inserts NORMAL / FULL; crisis inserts | 4.96–6.09× / 3.80–3.95×; 6.14–6.17× | Ordinary GC conditions retained. |
| RTREE range / point queries | 3.36–3.43× / 2.25–2.36× | Node traversal, shadow SQL and result costs. |
| RTREE memory insert / delete / changing update | 10.59–10.79× / 8.29–8.41× / 10.06–10.10× | Large common mutation targets. |
| RTREE update batch NORMAL / FULL | 10.34–10.37× / 9.68× | Tree/mapping work is a major candidate for profiling. |

## Priority and source comparison

Large gaps require structural work. At fixed native timing, 13.56× requires more
than a **91% managed-time reduction** to get below 1.2×; 10.79× requires more than
88%; 5.05× requires more than 76%. Small allocation cleanups alone are unlikely to
close those gaps. Near-target median still needs roughly 4–12% lower managed time
across these runs; the original generated transfer needs roughly 19–24%.

These are code-grounded targets, **not new profiler attribution**. This pass collected
timings and reviewed the relevant source paths; M15 requires profiles and native
algorithm comparisons before each implementation change. The previous
[median/transfer profiles](performance-median-transfer.md#causes-and-implementation)
remain evidence for that earlier optimization, not fresh profiles of every workload.

| Priority / task group | Current evidence and concrete work | Native comparison |
| --- | --- | --- |
| P0: M15.0 baseline and regression isolation | Reproduce common slow cases; distinguish per-operation cost, setup, different ownership and noise. Bisect inherited trigger/FTS-delete increases using matched harnesses before assigning causes. | Same fixture, native plan, boundaries and result validation. |
| P1: M15.4–5 shared prepare/query work | `PrepareQueryTree` recursively walks expressions and creates binding/metadata structures. General aggregation retains iterator/row/state dispatch. Reduce repeated work, then specialize filtered/range/computed aggregates and joins with safe fallbacks. | [prepare.c](../../vendor/sqlite/source/src/prepare.c), [select.c](../../vendor/sqlite/source/src/select.c), [wherecode.c](../../vendor/sqlite/source/src/wherecode.c), [vdbe.c](../../vendor/sqlite/source/src/vdbe.c). |
| P1: M15.9 ordinary/contentless FTS writes | Ordinary `Remove` uses `Index()` and per-document term collections; pending dictionaries, shadow statements and merge scheduling remain substantial structures. Stream/bound write state and compare native deletion/merge work. | [fts3_write.c](../../vendor/sqlite/source/ext/fts3/fts3_write.c), [fts5_hash.c](../../vendor/sqlite/source/ext/fts5/fts5_hash.c), [fts5_storage.c](../../vendor/sqlite/source/ext/fts5/fts5_storage.c), [fts5_index.c](../../vendor/sqlite/source/ext/fts5/fts5_index.c). |
| P1: M15.11 RTREE mutations | Managed splitting repeatedly sorts and recomputes bounds over prefixes/suffixes; dirty flushes update node and rowid/parent mappings. Measure cumulative bounds, reusable buffers, fewer mapping writes and native subtree/reinsertion behavior. | [rtree.c](../../vendor/sqlite/source/ext/rtree/rtree.c): nodeAcquire, ChooseLeaf, SplitNode, rtreeInsertCell. |
| P1/P2: M15.10 FTS reads | Cold metadata/shadow setup and complex result materialization remain; warm LIMIT already passes. Stream phrase/boolean/prefix results and lazy positions, retain full-scan and cache-admission costs. | [fts5_expr.c](../../vendor/sqlite/source/ext/fts5/fts5_expr.c), fts5_index.c. |
| P2: M15.1–3 primitives/storage | Dense record encoding, bounded decode, owned leases/cursors and NORMAL commit costs can feed multiple higher layers. Improve demonstrated hot paths before adding top-level shortcuts. | [util.c](../../vendor/sqlite/source/src/util.c), [utf.c](../../vendor/sqlite/source/src/utf.c), [vdbeaux.c](../../vendor/sqlite/source/src/vdbeaux.c), [pager.c](../../vendor/sqlite/source/src/pager.c), [wal.c](../../vendor/sqlite/source/src/wal.c), [btree.c](../../vendor/sqlite/source/src/btree.c). |
| P2: M15.5–8 median/windows/JSON/API/transfer | Direct percentile binding excludes FILTER/computed operands; constrained ranges fall back. Transfers still copy into scratch and use ordinary insertion/index decoding. Improve these paths, window ownership, JSON traversal and callback dispatch while retaining full contracts. | [percentile.c](../../vendor/sqlite/source/ext/misc/percentile.c), [window.c](../../vendor/sqlite/source/src/window.c), [json.c](../../vendor/sqlite/source/src/json.c), [vdbeapi.c](../../vendor/sqlite/source/src/vdbeapi.c), [insert.c](../../vendor/sqlite/source/src/insert.c), sqlite3BtreeTransferRow / BTREE_PREFORMAT. |
| Continuous: M15.12 coverage/gates | Preserve all 448 cases and add larger/cold/spill/concurrency controls where changes need them. Require correctness and repeated improvement; individually close common scenarios only below 1.2×. | M13 measurement rules; M12 later platform/reliability qualification. |

Managed comparison points include [query preparation](../../src/PumaDB/Api/Database.QueryPreparation.cs),
[aggregates](../../src/PumaDB/Api/Database.Aggregates.cs),
[percentiles](../../src/PumaDB/Api/Database.Percentiles.cs),
[generated transfer](../../src/PumaDB/Api/Database.GeneratedTransfer.cs),
[FTS module](../../src/PumaDB/Extensions/FtsModule.cs) and
[RTREE module](../../src/PumaDB/Extensions/RtreeModule.cs).
Priority is based on common-case gaps and reuse across layers; the suite does not
provide production frequencies for a universal weighted ranking.

## Allocation, uncertainty and contract limits

The report preserves existing allocation measurements rather than inferring native
allocation. Examples per complete query are **54,792 B** for ordinary median,
**11,360 B** for filtered median, **117,016 B** for the general aggregate control,
**2,188,408 B / 3,946,192 B** for the sliding median/percentile queries and
**2,585,496 B** for filtered JSON traversal. Original generated transfer allocates
**19,449,112 B per transfer**. These are cumulative allocations, not retained heap.
Zero-allocation math still measures 1.72–1.86×, so profiles must also examine dispatch,
conversions, branch/code shape and native/managed math implementations.

Eight threshold-crossing cases remain unresolved: whitespace/exponent numeric parsing,
basic FULL page-1 commit, FULL 3,000-commit native-default WAL, short interior changed-value
update, framed window execution, trace scan and native-started merge resume.
FULL 3,000-commit managed medians are 129.13/133.91 ms while native medians are
97.58/137.43 ms; the ratio movement cannot be attributed to an engine change in this pass.
Short cold MATCH, merge and contentless write samples also show variability. Keep the
unrounded ratios/raw samples and lengthen independently cold repetitions where needed.

Historical reports are not substituted for this baseline. In particular, contentless
memory delete commits now measure 7.43–7.51×, versus 2.66–2.73× in the historical
M11 optimization-5 matrix; ordinary FTS5 deletes and the short trigger audit also look
worse than that older checkpoint. These are **investigation flags**, not a proven
regression attribution: the intervening parity-feature implementation and harness/native
provenance must be compared using fresh matched-archive runs. M15.0 explicitly tracks that work.

- Generic VFS churn explicitly acquires/releases byte ranges; native SQLite's database
  lock operation reuses an inode owner. Its 56.63–57.70× ratio is retained as a diagnostic.
  The production database-lock controls are separate, at 2.00–2.25× for held/churn cases.
- B-tree payload and pager lease APIs have managed ownership requirements. Native
  caller-buffer and native owned-allocation controls answer different questions; neither
  permits silently weakening the public managed lifetime contract.
- FULL native-default and conservative PSOW=0 controls remain separate. Managed padding
  and synchronization remain conservative. A lower ratio cannot justify reduced durability.
- Cross-size backup compares logical contents: native uses a rollback destination and
  adopts source page size; PumaDB rebuilds into the destination size through WAL. These
  are not equal physical work or an implemented managed journal-mode claim.
- One-/sixteen-page FTS merge requests can produce different output bytes and whole-term
  overshoot. Full resumption/optimize compare completion endpoints separately.
- Generated transfer retains original cache defaults: native default page cache versus
  PumaDB's 128-page public cache plus bounded undo storage. This is not equal total memory.
- “Cold” FTS fixtures concern connection/index-cache history; pager cache misses retain
  a warm OS cache. This does not measure device-cold throughput, arbitrary larger data,
  broad concurrency, other platforms, async behavior or all retained SQL/API combinations.

## Validation and reproduction

Fresh Release build: **zero warnings/errors**. Fresh tests: **3,446 engine tests pass**;
**13,611 parity tests pass, 188 existing skips**, zero failures and no new skips.
Every benchmark completed its existing checksum/content/integrity validation.
All 448 identities match across both runs, all raw report hashes validate, and every
reported ratio recomputes from its native and managed elapsed times.
See validation evidence (`benchmarks/results/m15-baseline-validation.json`).

The runner freezes six Release harness directories before measuring. It runs 23 jobs
serially per sweep, reverses family order for sweep two, clears diagnostic `PUMADB_*`
environment overrides, and preserves each harness's warmup/repeat and native/managed
pair order. Most SQL families use three warmups and seven alternating samples;
primitives/basic pager retain their documented variants, including native-first basic
resident-page reads. There were no overlapping builds, tests, profiles or benchmarks.
The native-only historical M0 runner and diagnostic investigation projects are not
added to the 448 count: they do not provide additional current paired production cases.

Engine SHA-256:
`f9bb13a99ceda9347e5398a60e309d2b98444616671f11aa4b925ff60b2dd11a`.
Native SQLite **3.54.0**, source ID:
`2026-10-09 15:46:58 be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3`.
Enabled native oracle SHA-256:
`c972993c7bd98b9c0c7aa8020bd4e3c93766945dbdee59a406e793b31569bdba`.
The manifest separately records all native helpers/build metadata and engine source
hashes. The initial sandboxed CPU probe was unavailable; a separate read-only hardware
probe confirmed Apple M4 Max, recorded in the validation evidence.

Build/test first, then run performance processes without simultaneous work that consumes
significant CPU or I/O. Use fresh names; the runner refuses to overwrite reports/archives:

```sh
dotnet build PumaDB.slnx -c Release --no-restore -m:1 -p:UseSharedCompilation=false
dotnet test tests/PumaDB.Tests/PumaDB.Tests.csproj -c Release --no-build --no-restore
dotnet test tests/PumaDB.SqliteParityTests/PumaDB.SqliteParityTests.csproj -c Release --no-build --no-restore
python3 tools/run-m15-baseline.py --prefix m15-next --archive artifacts/performance/m15-next
python3 tools/report-m15-baseline.py --prefix m15-next
```

`--only` selects named job families for a separately labelled follow-up. `--resume`
validates completed reports and frozen binaries before continuing an interrupted
manifest. The baseline is a current-state measurement, not an optimization result
or a claim that all historical performance regressions have been ruled out.
