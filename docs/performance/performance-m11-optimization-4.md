# M11 optimization 4: doclist seeks and reverse streaming

This pass targets large rowid bounds, descending LIMIT, and repeated limited
FTS5 queries. Development and measurements remain local macOS arm64, Apple M4 Max,
.NET 10.0.12 Release with tiered compilation disabled. The overall 1.2× objective
remains open. Production execution remains managed.

The baseline is optimization 3, commit `6a22239`, using its verified `1133f1c5`
engine. Each pair uses identical frozen harnesses; native SQLite remains pinned
to 3.54.0 and the existing verified native helper. The
[complete scenario tables](performance-m11-optimization-4-scenarios.md),
summary (`benchmarks/results/m11-opt4-summary.json`), and
evidence manifest (`benchmarks/results/m11-opt4-evidence-manifest.json`)
retain checkpoints, ratios, allocation measurements and regression controls.

## SQLite comparison and implementation

Reference code is in [`fts5_index.c`](../../vendor/sqlite/source/ext/fts5/fts5_index.c)
and [`fts5_main.c`](../../vendor/sqlite/source/ext/fts5/fts5_main.c).

| Cause | Native implementation | Change |
| --- | --- | --- |
| A lower rowid bound walked all preceding postings. | `fts5DlidxIterInit`, `fts5DlidxLvlNext`, `fts5SegIterNextFrom`. | Read the optional multi-level doclist index, descend the selected branch, then scan within the selected leaf. Integer bounds seek all inputs before rebuilding merge order. |
| Descending queries materialized and sorted an entire posting list. | `fts5SegIterReverse`, `fts5SegIterReverseInitPage`, `fts5SegIterNext_Reverse`. | Locate the last relevant leaf, retain only that leaf's position-header offsets, and merge signed rowids in descending order. Position bytes remain lazy, including oversized positions. |
| Native-written and managed-written indexes have different optional accelerators. | `fts5SegIterReverse` scans leaf headers when no usable doclist index exists. | Preserve the leaf traversal fallback, including secure-delete version 5. New benchmarks explicitly disable optional accelerators on identical leaf layouts. Managed writers still omit doclist indexes. |
| Repeated LIMIT rebuilt shadow-query state and copied the same encoded leaves. | `fts5DataRead` reuses its BLOB handle and pager buffers. | A snapshot/revision-scoped source caches at most eight owned encoded blocks, totaling 64 KiB, and one term of at most 2 KiB with at most 64 segment split results. Reads still enter ordinary SQL; an owned scalar accessor avoids parameter/result arrays. |
| Reverse completion could publish incorrectly ordered cache entries. | Native iterator direction does not change posting ordering on disk. | Publish only completed scans, normalizing rowids and per-row position ranges to ascending order. Limited, bounded and interrupted scans never publish incomplete decoded entries. |

The encoded working set is separate from the existing 128-entry/8 MiB estimated
decoded-posting cache and bounded tombstone-page cache. Metadata and active cursor
buffers are additional. Evicted blocks remain valid for active cursors because
they own immutable memory. Pager image changes and FTS revisions replace the
source; merge writers do not retain this query page cache.

## Checkpoints

Checkpoint 1 (`m11-opt4-cp1-*`) implements seeking and reverse iteration before
encoded-page reuse. Paired lower-bound results improve from 35.96–38.59× native
to 2.51–2.68×; descending LIMIT improves from 273.08–305.41× to 2.61–2.68×.
Managed time falls 93.0–93.9% and 99.2–99.3%, respectively. Full ascending scans
rise 1.2–2.8%; repeated ascending LIMIT improves 2.5–2.9%. These measurements
remain distinct from the final frozen-engine matrix.

## Lookup measurements

Slowdown is managed median elapsed / native SQLite median elapsed. The 39 lookup
cases retain all 27 previous controls and add repeated descending LIMIT, all
detail modes, contentless tombstones, multiple segments, full descending scans,
descending bounds, multi-level doclist indexes and no-index fallbacks. Each pair
runs both engines in both orders, with three warmups and seven alternating
managed/native samples per run. Open, prepare, BEGIN and fixture creation are
outside timing; bind, step, reset and first-MATCH work are inside timing.

<!-- lookup-table -->
| Scenario | Prior slowdown | Current slowdown | Managed ms | Managed time change |
| --- | ---: | ---: | ---: | ---: |
| rare-small | 3.11–3.12× | 2.70–3.05× | 0.043–0.046 | +4.8% / -1.1% |
| rare-cold | 3.36–4.12× | 3.21–3.30× | 0.056–0.061 | +0.8% / -24.4% |
| absent-cold | 3.20–3.36× | 2.87–2.95× | 0.046–0.050 | -25.2% / -10.4% |
| rare-warm | 0.35–0.36× | 0.35× | 2.024–2.056 | -0.8% / -2.5% |
| rotating-terms | 2.16–2.19× | 2.02–2.06× | 13.103–13.250 | -7.7% / -5.8% |
| common-cold | 4.38–4.44× | 4.53–4.66× | 1.670–1.673 | +2.0% / +2.2% |
| common-warm | 2.99–3.06× | 2.98–3.03× | 52.015–52.954 | -0.9% / +0.4% |
| phrase-cold | 5.55–5.82× | 5.22–5.49× | 0.151–0.154 | -3.6% / +2.5% |
| phrase-warm | 0.21× | 0.21–0.22× | 2.632–2.679 | +1.8% / -0.2% |
| common-large-cold | 4.42–4.43× | 4.74× | 4.912–4.955 | +0.6% / +1.0% |
| common-large-warm | 3.01–3.13× | 2.96–3.08× | 153.141–155.209 | -4.3% / +1.7% |
| common-limit | 2.46–2.61× | 2.33–2.88× | 0.056–0.066 | -5.1% / +1.7% |
| boolean-cold | 2.77–2.90× | 2.41–2.90× | 0.072–0.075 | +2.9% / +9.0% |
| prefix-cold | 3.58–3.78× | 3.34–3.45× | 0.077–0.083 | -0.4% / -6.6% |
| prefix-indexed | 4.33–4.53× | 4.48–4.55× | 1.696–1.714 | +2.9% / +6.1% |
| rank-cold | 1.99× | 2.11–2.18× | 0.095–0.096 | +9.6% / +11.2% |
| detail-none | 2.99–3.42× | 2.83–2.95× | 0.047–0.054 | -1.3% / -7.7% |
| detail-column | 3.01–3.10× | 3.06–3.44× | 0.055 | +11.1% / +14.1% |
| contentless-deleted | 2.91× | 3.20–3.21× | 0.054–0.058 | +4.3% / +10.3% |
| common-limit-warm | 0.87–0.90× | 0.23× | 2.004–2.042 | -73.9% / -74.8% |
| common-limit-none | 2.00–2.50× | 1.99–2.06× | 0.060–0.064 | -0.5% / -17.7% |
| common-limit-column | 2.58–2.75× | 2.25–2.28× | 0.052 | -23.6% / -16.5% |
| common-limit-deleted | 2.48–2.63× | 2.67–2.77× | 0.064–0.067 | +1.4% / +2.9% |
| common-limit-segments | 1.68–1.96× | 1.73–1.77× | 0.074–0.082 | -12.1% / +10.1% |
| common-limit-offset | 4.28–4.48× | 4.42–4.60× | 3.317–3.382 | +3.4% / +5.1% |
| common-limit-rowid | 38.88–39.32× | 2.64–2.91× | 0.082–0.085 | -93.0% / -93.3% |
| common-limit-desc | 247.60–276.10× | 2.46–2.82× | 0.089–0.090 | -99.2% / -99.2% |
| common-desc-warm | 92.82–92.95× | 1.21–1.23× | 19.472–19.608 | -98.7% / -98.7% |
| common-desc-none | 197.72–219.45× | 2.07–2.12× | 0.091–0.097 | -99.1% / -99.1% |
| common-desc-column | 241.07–289.83× | 2.11–2.39× | 0.072–0.078 | -99.3% / -99.3% |
| common-desc-deleted | 281.23–288.13× | 2.40–2.66× | 0.084–0.091 | -99.2% / -99.2% |
| common-desc-segments | 162.57–173.02× | 1.83–1.84× | 0.106–0.107 | -99.1% / -99.0% |
| common-desc-scan | 6.84–7.01× | 3.09–3.12× | 6.945–6.994 | -55.6% / -55.3% |
| common-desc-rowid | 118.41–132.52× | 1.53–1.60× | 0.112–0.114 | -98.8% / -98.9% |
| common-rowid-segments | 22.32–22.38× | 1.97–2.00× | 0.103–0.108 | -91.4% / -91.7% |
| common-rowid-multilevel | 44.60–48.54× | 2.09–2.13× | 0.087–0.092 | -95.7% / -95.5% |
| common-desc-multilevel | 409.62–413.85× | 2.83–2.93× | 0.085–0.088 | -99.4% / -99.4% |
| common-rowid-no-index | 3.09–3.19× | 1.97–2.00× | 0.759–0.774 | -36.4% / -38.4% |
| common-desc-no-index | 183.99–185.54× | 2.22–2.51× | 0.118–0.136 | -98.8% / -98.9% |
<!-- /lookup-table -->

Allocation totals refer to the recorded operation count. Retained heap deltas
are process-wide GC observations, not peak memory or precise cache occupancy.
No-index cases remove only optional accelerators from native-generated fixtures,
then run native integrity checking; they isolate the fallback and do not claim
to reproduce all managed writer page-packing choices.

## Merge controls

These retain the preceding eleven work-budget, completion, default/crisis insert,
and native-resumption cases. Step latency compares requested work budgets;
complete resumption and optimize compare equivalent final endpoints. Whole-term
overshoot and differing output page layouts remain possible.

<!-- merge-table -->
| Scenario | Prior slowdown | Current slowdown | Managed ms | Managed time change |
| --- | ---: | ---: | ---: | ---: |
| step-1 / WAL/NORMAL | 1.46–1.63× | 1.38–1.53× | 1.077–1.204 | +7.6% / -8.2% |
| step-16 / WAL/NORMAL | 1.21–1.57× | 1.33–1.60× | 1.122–1.218 | +7.9% / -40.1% |
| complete-16 / WAL/NORMAL | 2.49–2.52× | 2.48–2.49× | 8.564–8.595 | -3.0% / -5.4% |
| optimize / WAL/NORMAL | 2.50–2.74× | 2.57–2.75× | 6.407–6.484 | +3.4% / -13.4% |
| step-none / WAL/NORMAL | 1.64× | 1.82–1.98× | 0.857–0.945 | +2.0% / +20.0% |
| step-column / WAL/NORMAL | 1.47–1.48× | 1.32–1.55× | 1.202–1.235 | +15.4% / +5.7% |
| step-tombstones / WAL/NORMAL | 1.84–1.98× | 1.57–1.83× | 1.328–1.338 | +2.7% / +5.0% |
| resume-native / WAL/NORMAL | 1.19–1.47× | 1.04–1.06× | 1.136–1.852 | -21.2% / +43.5% |
| default-inserts-normal / WAL/NORMAL | 4.51–4.70× | 5.67–5.85× | 30.513–30.567 | +25.5% / +25.5% |
| default-inserts-full / WAL/FULL | 2.68–3.56× | 3.78–3.88× | 36.267–37.356 | +0.8% / -0.4% |
| crisis-inserts / WAL/NORMAL | 5.88–6.21× | 6.06× | 17.230–17.416 | -0.0% / +4.5% |
<!-- /merge-table -->

## Validation and regression analysis

The Release solution builds with zero warnings/errors. **3,322 tests pass, zero
failures/skips**, including the existing process-crash and interoperability suites.
Grammar/Lemon, function catalog, runtime catalog and FTS Unicode checks pass.
The tested production assembly is the same one used by every final comparison;
the evidence generator checks its hash, the test assembly/results and the source
hash recorded when the binaries were frozen.

The complete matrix retains **392 scenarios/phases**: 39 lookups, eleven merges,
twelve maintenance cases, 39 original extension cases, fourteen API cases,
60 built-in/38 query phases, and 179 earlier-layer controls. Every paired result
and state checksum agrees. Builds/tests do not overlap timed benchmark processes.
The final evidence includes **180 follow-up measurements and 151 hashed reports**.

The main timing flags remain in the evidence. Follow-ups use the same production
assemblies with matched diagnostic harnesses; longer runs and forced-GC controls
are labeled separately and do not replace the original conditions.

| Control | Main managed time change | Follow-up evidence |
| --- | --- | --- |
| Default NORMAL inserts, 128 commits | +25.5% / +25.5% | Isolated original-count pairs: −0.2% / −1.1%. At 512 commits: −5.8% / −6.5%. Controlled-GC: −3.1% / −1.5%. |
| Default FULL inserts, 128 commits | +0.8% / −0.4% | Isolated short pairs rise 21.9% / 18.7%; 512-commit pairs improve 7.1% / 4.8%, and controlled-GC changes −2.6% / +2.8%. |
| Contentless detail=column, 96 updates | +39.0% / +32.7% | Isolated pairs improve 18.5% / 17.6%; 384-update pairs improve 0.4% / 5.8%; controlled-GC changes +3.7% / −2.4%. |
| Contentless detail=none, 96 updates | +25.5% / −0.2% | At 384 updates: +0.0% / +0.6%; controlled-GC: −0.0% / +5.6%. |
| Contentless ordinary updates, 96 commits | +1.5% / −0.7% | Short follow-ups expose +66.3% / +23.8% spikes; controlled-GC changes +1.3% / −0.4%. At 384 updates, time improves 9.3% / 0.2%. |
| Cold detail=column lookup | +11.1% / +14.1% | Isolated pairs vary +27.1% / −23.4%; the flag does not repeat in both follow-ups. Other cold rank/segment cases retain isolated spikes. |
| One-page merge variants and native resumption | Isolated increases | Short follow-ups still include step/resumption spikes. Native I/O timing also varies; these are not a general latency guarantee. |
| M1 exact-span decode / numeric affinity | +13.1% / +12.5% | Decode repeats −7.5% / +3.7%; affinity repeats −11.2% / +2.3%. |
| M4 native-owned scan control | +15.0% | Repeats +1.3% / −3.9%. An isolated NORMAL insert follow-up rises 10.7% alongside a 23.9% native increase. |
| M5 unaliased / point preparation | Isolated +17.1% / +13.0% | Longer paired scenarios range −1.1% to +1.3%. |
| M7 CREATE INDEX with two existing indexes | +112.0%, native +138.3% | Repeats +2.4% / −2.9%. |
| API, built-in and advanced-query flags | Isolated increases | All selected longer/repeated controls stay within 10% in both follow-ups. |

The diagnostic merge harness now records GC collection counts and pause deltas.
For example, the first short FULL follow-up has about 3.13 ms of measured baseline
GC pauses versus 7.35 ms current; collecting before timing removes that increase.
Longer original-condition insert runs are faster, and their allocations are lower.
Maintenance setup also creates a large managed object graph. Collection counts
and background work depend on prior setup/verification allocation; pause duration
does not measure all background GC CPU. These observations support a setup/GC-phase
explanation, **not a claim that short latency has no regressions**. Original short
spikes remain visible and are a future allocation/scheduling target.

Repeated ascending LIMIT now allocates **7,858,424 bytes per 1,000 queries**, down
from 37,046,376 (78.8% less). Descending LIMIT allocates 51,335,200 instead of
495,152,928 (89.6% less). A single descending LIMIT allocates 106,480 instead of
9,643,048; the lower-bound case allocates 89,680 instead of 297,320. Completed
ascending 60,000-row scans allocate about 4.10 MB, close to the prior 4.12 MB.
The tradeoff is additional retained encoded data: the eight-block/64 KiB working
set and bounded split key described above. Approximate retained-heap observations
are included in the tables; they are not exact per-cache measurements. Repeated
descending setup and leaf-offset arrays remain allocation targets.

The new native differential tests cover all detail modes, signed rowids, multi-level
indexes, duplicate/deletion precedence, partial merges, reverse cache publication,
overflow position lists, bounds and secure-delete fallback. Corruption checks prove
that indexed seeks avoid unneeded leaves and reject malformed accelerator pages.
Cache tests retain active cursors through eviction, WAL snapshots, external commits,
same-connection writes and rollback.

The typed-bound audit also found a pre-existing compatibility difference:
`fts5BestIndexMethod` omits rowid equality while `fts5GetRowidLimit` ignores
noninteger operands, so native MATCH with `rowid='1.1'` can return an unbounded
result. This pass preserves the port's existing strict equality filtering.
Noninteger ranges remain native differential controls; noninteger equality is
not reported as native parity and remains a separate compatibility decision.

## Remaining targets

1. Cold shadow-query setup and per-cursor allocation still contribute to the
   remaining native ratio; preserve SQL authorization, snapshots and ownership.
   Repeated reverse streams still allocate leaf-offset arrays. A separate
   code-review target is descending LIMIT after a completed full scan has already
   populated the decoded cache: that path still sorts/copies cached rowids. The
   repeated-LIMIT fixture starts cold and never completes a full posting scan;
   it does not measure that different cache history.
2. Emit native doclist indexes from managed segment and merge writers, with
   write-amplification, merge-budget and native integrity controls.
3. Stream complex phrase/NEAR/boolean/rank expressions. Their selected-term
   materialization and auxiliary-function memory remain outside this pass.
4. Ordinary-content write-index materialization, FTS4 caching and RTREE mutation
   costs remain open, along with earlier-layer residuals.

M12 platform/reliability, M13 performance gates, and M14 async API work remain open.

## Reproduction

`tools/run-m11-optimization-4.py` runs frozen baseline/current archives serially.
`tools/run-m11-optimization-4-followups.py` selects isolated controls with `--only`;
the manifests retain their exact commands, environment and report hashes. The
final matrix uses `artifacts/performance/m11-opt4-final*`; diagnostic follow-ups
use `m11-opt4-followups-*`, with the same production assemblies. Run
`python3 tools/report-m11-optimization-4.py` after measurement to validate and
regenerate the tables, summary and evidence manifest. Native SQLite source ID is
unchanged from the preceding report, and no vendored source is modified.
