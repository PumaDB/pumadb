# M11 optimization 5: decoded cursor bounds and reverse-leaf reuse

This pass removes work caused by query history: after a complete FTS5 scan had
populated the decoded cache, descending LIMIT copied and sorted the entire
posting list, while rowid and column filters materialized every matching row.
Cold streams already avoided that work. A second change reduces repeated
streaming reverse setup. Development remains local macOS arm64, Apple M4 Max,
.NET 10.0.12 Release with tiered compilation disabled. The overall 1.2× goal
remains open; production execution remains managed.

The baseline is optimization 4, commit `84ecf0f`, using its verified `8b2a9e85`
engine. Final comparisons use identical frozen harnesses and pinned native SQLite
3.54.0. See the [complete scenario tables](performance-m11-optimization-5-scenarios.md),
summary (`benchmarks/results/m11-opt5-summary.json`), and
hashed evidence (`benchmarks/results/m11-opt5-evidence-manifest.json`).

## SQLite comparison and implementation

| Cause | SQLite reference | Managed change |
| --- | --- | --- |
| A complete decoded-cache hit sorted/copied all rowids for descending LIMIT. | `fts5CursorFirst`, `sqlite3Fts5ExprFirst` and `fts5FilterMethod` in [fts5_main.c](../../vendor/sqlite/source/ext/fts5/fts5_main.c) carry cursor direction and endpoints. | Borrow the immutable ascending rowid array and retain a direction, current index and exclusive endpoint. Ascending and descending cursors can share the same entry. |
| Cached rowid bounds visited every row and allocated a filtered array. | Native expression/index iterators seek to the first permitted rowid and stop at the far bound. | Binary-search each endpoint; intersect multiple constraints before returning rows. Integer and noninteger comparisons preserve SQL affinity, exact integer/real comparison and storage-class ordering. NULL and contradictory constraints produce an empty interval. |
| Column and initial-token filters tested all positions before returning LIMIT. | Native phrase/position iteration checks the current candidate. | Test positions lazily within the bounded interval. Auxiliary functions keep the same row's positions; skipped candidates still tick cancellation/progress. |
| Cached cursors rebuilt/sorted rowids when a write forced reseek. | `fts5TripCursors` / `fts5CursorReseek` reopen and seek past the returned row. | Reuse a new immutable packed entry when available, seeking strictly past the last row in the requested direction. Other index representations retain their existing reseek path. |
| Repeated streaming DESC parsed the same reverse offsets on each statement. | `fts5SegIterReverseInitPage` / `fts5SegIterNext_Reverse` in [fts5_index.c](../../vendor/sqlite/source/ext/fts5/fts5_index.c) retain one leaf's offsets per iterator. | Share immutable offsets and the final rowid for selected starting leaves within one snapshot/revision. This cross-statement cache is a managed adaptation; SQLite's cited array belongs to an iterator. |

The decoded cache remains limited to 128 entries / 8 MiB of estimated payload.
Reverse metadata has a separate eight-entry / 64 KiB offset-payload cap, plus
bounded dictionary/queue/object overhead. It is distinct from the existing
eight-block / 64 KiB encoded cache. Leaves with fewer than 32 records are not
admitted. Only initial or seek leaves are admitted; full reverse traversal reuses
private scratch storage on subsequent leaves. Cache keys include segment/page,
posting start and boundary, distinguishing terms that share a leaf. Entries are
immutable, and active cursors can retain evicted entries. Pager-image/module
revision changes replace the source. These are retained-cache bounds, not a
complete engine-memory limit.

## Checkpoints and benchmark contracts

The initial diagnostic retains the optimization-4 engine with the new harness:
descending cache-history queries measured 79.50× native and allocated 493 MB per
1,000 statements; column-filtered descending measured 141.81× and allocated
526 MB. These are diagnostics, separate from the matched final pairs.

Checkpoint 1 isolates decoded cursor changes. Across two matched runs,
descending cache-history time falls 99.4%, rotating lower/upper-bound cases
fall about 95.2% / 98.9%, and the column-filtered case falls 99.5%.
Current slowdown is 0.48–0.50×, 0.61–0.62× / 0.20–0.21×, and 0.71× respectively.
Completed ascending scan controls remain stable. The checkpoint passes 104 FTS5
tests. Raw reports use the `m11-opt5-cp1-*` prefix.

Checkpoint 2 compares reverse-leaf reuse against checkpoint 1, with identical
harnesses. Repeated streaming DESC improves 67.6–67.9%, from 1.19–1.21× to 0.39×,
and allocation falls from 51,343,200 to 34,358,664 bytes per 1,000 queries.
It passes 107 FTS5 tests. Cold small-page/detail cases have isolated timing spikes;
the final implementation also excludes leaves with fewer than 32 offsets from
admission. Raw reports use `m11-opt5-cp2-*`; the final engine is measured separately.

Ten new cases extend the lookup matrix to 49, retaining every preceding case.
Nine `cached-*` LIMIT cases execute one complete scan followed by 999 limited
queries using the same statement. The parameter sequence is
`1 + (i * 7919 % 60000)`; LIMIT is -1 only for the first operation. Bound cases
use a first inclusive bound that includes the complete term, then rotate the
bound. Both engines execute identical SQL/bindings and checksums must agree.
The first full scan is included in elapsed time, allocation and first-statement
latency. `cached-desc-scan` executes 50 complete descending scans. Existing
`common-desc-warm` executes 1,000 limited streams and never populates the complete
decoded cache; the two histories remain separate.

Each final pair uses three warmups and seven alternating native/managed samples,
then repeats with reversed engine order. Open, prepare, BEGIN and fixture creation
are outside timing; bind, step, reset and the first MATCH are inside. Allocation
is total managed allocation over the recorded operation count. Retained heap
deltas are process-wide GC observations, not peak memory or exact cache occupancy.

## Final lookup measurements

Slowdown is managed median elapsed / native SQLite median elapsed. Managed time
change compares the old and new managed engine under the same harness.

<!-- lookup-table -->
| Scenario | Prior slowdown | Current slowdown | Managed ms | Managed time change |
| --- | ---: | ---: | ---: | ---: |
| rare-small | 3.26–3.55× | 2.96–3.28× | 0.042–0.043 | -23.2% / -31.3% |
| rare-cold | 3.28–3.45× | 3.09–3.19× | 0.053–0.064 | +15.4% / +0.2% |
| absent-cold | 2.78–3.28× | 2.68–3.13× | 0.048–0.053 | +19.6% / -13.5% |
| rare-warm | 0.34–0.35× | 0.35× | 2.023–2.080 | +1.9% / +1.2% |
| rotating-terms | 2.05× | 2.08–2.10× | 13.139–13.234 | -1.1% / +0.8% |
| common-cold | 4.35–4.46× | 4.39–4.63× | 1.639–1.670 | -0.5% / -2.6% |
| common-warm | 3.01–3.04× | 2.99–3.04× | 51.463–51.972 | -1.3% / -0.8% |
| phrase-cold | 5.53–5.96× | 5.72–5.90× | 0.154–0.159 | +3.0% / -4.0% |
| phrase-warm | 0.21–0.22× | 0.21× | 2.615–2.672 | -1.7% / -2.2% |
| common-large-cold | 4.32–4.54× | 4.47–4.66× | 4.970–5.030 | +0.8% / +0.3% |
| common-large-warm | 2.97–3.06× | 2.97–3.03× | 153.311–153.607 | -0.7% / -2.4% |
| common-limit | 2.49–2.60× | 2.54–2.73× | 0.063–0.066 | +5.3% / -2.5% |
| boolean-cold | 2.67–2.81× | 2.84–2.92× | 0.068–0.073 | +9.6% / +0.9% |
| prefix-cold | 3.59–3.65× | 3.34–4.10× | 0.080–0.090 | +7.6% / -7.0% |
| prefix-indexed | 4.36–4.46× | 4.51–4.59× | 1.657–1.664 | +0.5% / -8.8% |
| rank-cold | 1.88–2.00× | 2.10–2.14× | 0.092 | +4.5% / +2.4% |
| detail-none | 2.74–2.86× | 2.93–2.97× | 0.048–0.050 | +7.1% / +3.9% |
| detail-column | 2.92–3.12× | 3.04–3.25× | 0.049–0.055 | -1.8% / +10.4% |
| contentless-deleted | 2.96–3.12× | 3.17–3.37× | 0.057–0.061 | +14.1% / +7.3% |
| common-limit-warm | 0.22–0.23× | 0.23× | 1.999–2.010 | -1.9% / +0.9% |
| common-limit-none | 1.94–2.15× | 1.89–2.06× | 0.059–0.060 | -10.2% / -2.3% |
| common-limit-column | 2.20–2.42× | 2.22–2.49× | 0.051–0.057 | +3.1% / -3.4% |
| common-limit-deleted | 2.80–3.27× | 2.72–2.81× | 0.065–0.070 | -17.5% / -2.8% |
| common-limit-segments | 1.64–1.70× | 1.69–1.77× | 0.076–0.078 | +7.5% / +4.4% |
| common-limit-offset | 4.38–4.61× | 4.71–4.76× | 3.391–3.512 | +3.8% / +0.4% |
| common-limit-rowid | 2.53–2.84× | 2.79–2.86× | 0.081–0.089 | +0.8% / -5.8% |
| common-limit-desc | 2.69–2.70× | 2.48–2.54× | 0.081–0.082 | -11.2% / -8.3% |
| common-desc-warm | 1.21× | 0.37–0.38× | 5.970–6.061 | -69.7% / -69.0% |
| common-desc-none | 2.09–2.27× | 1.97–2.25× | 0.087–0.097 | -3.6% / -3.2% |
| common-desc-column | 2.30–2.42× | 2.36× | 0.073–0.075 | -2.7% / -0.4% |
| common-desc-deleted | 2.55–2.63× | 2.72–2.85× | 0.090–0.094 | -0.6% / +0.6% |
| common-desc-segments | 1.97× | 1.91–1.96× | 0.103–0.110 | -0.5% / -6.4% |
| common-desc-scan | 3.24–3.27× | 3.15–3.23× | 7.215–7.226 | -1.2% / -1.1% |
| common-desc-rowid | 1.61–1.78× | 1.74–1.78× | 0.124–0.130 | +1.5% / +5.1% |
| common-rowid-segments | 2.06–2.14× | 2.08–2.09× | 0.111–0.119 | +9.2% / -6.0% |
| common-rowid-multilevel | 1.95–2.27× | 1.91–2.15× | 0.080–0.090 | +10.0% / -29.3% |
| common-desc-multilevel | 2.77–2.91× | 2.62–2.67× | 0.080–0.081 | -6.9% / -17.2% |
| common-rowid-no-index | 1.89–1.91× | 1.88× | 0.733 | -1.2% / -4.3% |
| common-desc-no-index | 2.29–2.41× | 2.23–2.29× | 0.125–0.126 | +0.4% / +3.1% |
| cached-desc | 78.68–79.38× | 0.47–0.49× | 8.850–8.954 | -99.4% / -99.4% |
| cached-asc | 0.76–0.77× | 0.75–0.76× | 8.341–8.405 | -2.9% / -1.1% |
| cached-rowid | 12.67–12.94× | 0.59–0.60× | 8.735–8.749 | -95.4% / -95.4% |
| cached-desc-rowid | 18.72–18.75× | 0.20× | 9.322–9.388 | -98.9% / -98.9% |
| cached-column | 131.22–133.03× | 0.71–0.72× | 13.157–13.299 | -99.5% / -99.5% |
| cached-prefix | 61.17–61.59× | 0.38× | 8.994–9.114 | -99.4% / -99.4% |
| cached-none | 68.48–68.61× | 0.40–0.41× | 8.550–8.615 | -99.4% / -99.4% |
| cached-column-detail | 134.01–134.36× | 0.72× | 13.184–13.206 | -99.5% / -99.5% |
| cached-deleted | 65.68–67.30× | 0.65–0.66× | 12.479–12.584 | -99.0% / -99.0% |
| cached-desc-scan | 2.85–2.88× | 2.00–2.02× | 222.494–222.510 | -28.3% / -28.6% |
<!-- /lookup-table -->

The cache-history gains include the initial full scan. For `cached-desc`, that
first statement takes 7.22–7.36 ms; subsequent statements have a 0.0015 ms p95.
The total 1,000-statement workload takes 8.85–8.95 ms. These results should not be
read as a cold-query improvement of the same magnitude. Full ascending 60k-row
scan time changes +0.8% / +0.3%; repeated ascending full scans change −0.7% / −2.4%.

| Allocation scenario | Before → after | Interpretation |
| --- | ---: | --- |
| Cached DESC, 1,000 statements | 493.04 → 13.40 MB | 97.3% less allocation; no per-query 60k-row copy. |
| Cached column DESC, 1,000 statements | 525.79 → 19.34 MB | 96.3% less; position filtering no longer materializes all rowids. |
| Cached lower bounds, 1,000 statements | 264.69–266.01 → 13.56 MB | About 94.9% less; endpoint searches replace filtered arrays. |
| Repeated streaming DESC, 1,000 statements | 51.34 → 34.36 MB | 33.1% less; leaf-directory and cursor setup allocation remains. |
| 50 complete DESC scans | 195.98 → 172.46 MB | About 12% less; returned-row/VM allocation remains. |
| One cold DESC LIMIT | 106,480 → 112,944 bytes | 6.1% more allocation to admit immutable offsets; elapsed time improves 8.3–11.2%. |
| Cold detail=none DESC LIMIT | 141,648 → 153,576 bytes | 8.4% more allocation; elapsed time improves 3.2–3.6%. |
| Cold reverse upper bound | 123,288 → 137,912 bytes | 11.9% more allocation; elapsed time increases 1.5–5.1%. Starting and seek leaves may both be admitted. |

MB above means decimal megabytes. Small-page reverse allocation remains almost
unchanged (69,568 → 69,616 bytes) after the admission threshold. Retained heap
observations vary across runs, including negative deltas and unrelated live-heap
changes; the explicit cache limits describe the memory tradeoff more reliably.

## Merge controls

Requested work budgets and final endpoints remain separate. Whole-term budget
overshoot and native/managed output layout differences remain visible.

<!-- merge-table -->
| Scenario | Prior slowdown | Current slowdown | Managed ms | Managed time change |
| --- | ---: | ---: | ---: | ---: |
| step-1 / WAL/NORMAL | 1.59–1.68× | 1.62–1.63× | 1.072–1.118 | +0.2% / -2.4% |
| step-16 / WAL/NORMAL | 1.41–1.46× | 0.97–1.59× | 1.011–1.124 | -0.5% / -9.0% |
| complete-16 / WAL/NORMAL | 2.45–2.46× | 2.55× | 8.625–8.683 | +0.6% / +2.2% |
| optimize / WAL/NORMAL | 2.68–2.70× | 2.26–2.39× | 6.206–6.448 | +0.7% / +0.2% |
| step-none / WAL/NORMAL | 1.61–1.78× | 1.81–2.32× | 0.845–0.969 | +14.9% / +6.2% |
| step-column / WAL/NORMAL | 1.58–1.69× | 1.90–2.17× | 1.358–1.391 | +12.1% / +22.8% |
| step-tombstones / WAL/NORMAL | 2.01–2.19× | 2.08–2.23× | 1.379–1.434 | +8.4% / +10.4% |
| resume-native / WAL/NORMAL | 1.19–1.36× | 1.26–1.48× | 1.192–1.259 | +1.0% / +8.2% |
| default-inserts-normal / WAL/NORMAL | 5.92–6.06× | 5.97–6.00× | 30.630–30.971 | +0.4% / +1.3% |
| default-inserts-full / WAL/FULL | 3.87–3.95× | 2.83–4.36× | 39.722–39.780 | +9.6% / +10.3% |
| crisis-inserts / WAL/NORMAL | 5.69–6.27× | 5.82–6.06× | 16.675–16.727 | -5.1% / -4.9% |
<!-- /merge-table -->

## Validation and regression analysis

The Release solution builds with zero warnings/errors. **3,334 tests pass, zero
failures/skips**, including twelve new decoded-cursor/reverse-offset cases and
the existing interoperability, corruption and process-crash suites. Grammar/Lemon,
function catalog, runtime catalog and FTS Unicode checks pass. The final evidence
verifies that tested and benchmarked production assemblies have the same hash.

The full matrix retains 402 scenarios/phases: 49 lookups, eleven merge cases,
twelve maintenance cases, 39 original extension cases, fourteen API cases,
60 built-in/38 advanced-query phases and 179 M1–M7 controls. Builds and tests
do not overlap timed benchmark processes. Follow-ups retain original flags
and use the same frozen engines.

<!-- regression-analysis -->
The only main SQL-family increase above 10% in both pairs is the short
detail=column merge (+12.1% / +22.8%). Isolated original-condition repeats change
+8.9% / −14.0%; earlier preparation and SQL batch-insert flags also do not recur
in both follow-ups. No selected follow-up has an increase above 10% in both
paired repeats. Isolated cold-query and merge spikes remain, including a +42.8%
forced-GC merge sample-pair median. GC pauses do not explain the main column-merge
flag, and its cause is not established. This is evidence against a repeatable
regression in the covered cases, not a guarantee of unchanged latency everywhere.
<!-- /regression-analysis -->

| Control | Main managed time change | Follow-up evidence |
| --- | --- | --- |
| detail=column merge step | +12.1% / +22.8% | Isolated +8.9% / −14.0%, at 1.45–1.46× native. Collecting before timing gives +42.8% / −3.1%; changing GC conditions does not establish a cause. |
| detail=none / tombstone merge step | +14.9% / +6.2%; +8.4% / +10.4% | Original-condition repeats: +7.7% / +5.6%; +12.3% / +2.5%. |
| Default FULL inserts, 128 commits | +9.6% / +10.3% | Isolated +1.9% / −0.2%. At 512 commits: +10.4% / −3.9%. Longer NORMAL controls change −4.9% / +3.2%. |
| Rare / absent cold lookup | +15.4% / +0.2%; +19.6% / −13.5% | Repeats: −7.0% / −1.7%; −7.7% / +18.2%. |
| Cold detail=column / contentless-deleted | −1.8% / +10.4%; +14.1% / +7.3% | Repeats: +36.8% / +4.2%; −15.5% / +20.5%. Small first-query timings still vary substantially. |
| JSONB extract / JSON pretty preparation | +14.1% / −2.3%; +16.1% / −2.3% | Longer valid single-workload runs: +2.0% / +1.7%; +2.6% / −0.2%. Execution controls stay within 2.2%. |
| M5 aliased string held-read / string point autocommit preparation | +18.7%; +13.1% | Longer repeats: +0.9% / −1.5%; −0.0% / −2.5%. All paired input/transaction controls stay within 3%. |
| SQL NORMAL batched insert | +11.4% | Repeats: −11.6% / +7.1%; FULL and individual-commit controls remain within 10%. |

The other main original extension, maintenance, API and advanced-query controls
have no increases above 10%; no M1–M4, M6 or M7-specific control exceeds 10%.
The main column-merge median records no collections or pauses in either engine
version; allocation changes by only 96 bytes out of about 346 KiB. The merge
algorithm does not use the new reverse-offset or packed-query path. Follow-ups
retain that flag rather than attributing it to GC without evidence. Longer write
and forced-GC conditions are labeled diagnostics and do not replace the original
conditions.

The first JSON follow-up used an unsupported comma-separated selector and
produced zero measurements. Those four reports are retained as empty selections
in the evidence, excluded from measured counts, and rerun with separate valid
workload names. The follow-up runner now rejects an empty workload selection.

## Remaining targets

- Cold shadow-query setup, term-directory parsing and ordinary cursor allocation
  still contribute to first-MATCH latency and repeated reverse allocation.
- Complete broad scans still decode/copy positions to admit a complete cache
  entry; expression execution and per-row VM dispatch remain costs.
- Complex phrase/NEAR/boolean/rank queries still materialize selected doclists
  and expression results. Stream intersections/unions with current-row positions.
- Managed writers still omit optional doclist indexes. Add native-format output
  and compare managed-written layout, index bytes, seeks and merge work.
- Ordinary-content write caches, short write/GC variance, FTS4 and RTREE costs
  remain separate targets. A complete write index is a different representation
  from the immutable decoded cache optimized here.

The pre-existing native/managed noninteger rowid-equality difference remains:
native FTS5 may treat an omitted noninteger equality as unbounded, while the port
keeps exact SQL filtering. The new differential tests use the matching live
docsize rowids as the strict SQL oracle for equality. Typed ranges remain compared
directly with native MATCH.
