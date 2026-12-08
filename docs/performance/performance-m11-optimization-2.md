# M11 optimization 2: selective FTS5 reads and reverse index seeks

This pass targets cold MATCH loading, retained query memory and the shadow-index
lookup used to locate FTS5 terms. It also fixes renaming native-created FTS5 shadow
tables. Development and measurements remain local macOS arm64, Apple M4 Max,
.NET 10.0.12, Release with tiered compilation disabled. **The overall 1.2× goal
remains open.**

The [complete scenario tables](performance-m11-optimization-2-scenarios.md),
machine-readable summary (`benchmarks/results/m11-opt2-summary.json`) and
evidence manifest (`benchmarks/results/m11-opt2-evidence-manifest.json`) preserve
absolute times, native slowdown ratios, allocations, checkpoint results and
regression follow-ups. The baseline is [M11 optimization 1](performance-m11-optimization-1.md).

## Root causes and SQLite comparison

The comparisons use the pinned sources in
[`fts5_index.c`](../../vendor/sqlite/source/ext/fts5/fts5_index.c),
[`fts5_expr.c`](../../vendor/sqlite/source/ext/fts5/fts5_expr.c),
[`btree.c`](../../vendor/sqlite/source/src/btree.c),
[`vdbe.c`](../../vendor/sqlite/source/src/vdbe.c) and
[`alter.c`](../../vendor/sqlite/source/src/alter.c).

| Cause | SQLite implementation | Retained change |
| --- | --- | --- |
| The first MATCH decoded every term, document and position, including unrelated prefix indexes. | `fts5IdxSelectStmt`, `fts5SegIterSeekInit`, `fts5LeafSeek` in `fts5_index.c`. | Seek the preceding `%_idx` split key, clamp to a trimmed segment's first page, and read only requested terms/prefix ranges and continuation pages. Preserve oldest-to-newest replacement/deletion precedence. |
| Reading a rare term decoded all contentless tombstones. | Native per-segment tombstone hash probing. | Probe the selected unsigned rowid hash page, including zero and signed/64-bit rowids. Retain at most sixteen hash pages of at most 64 KiB each. |
| Every new query could retain another unbounded logical index. | Native page/segment iterators retain a bounded working set. | Retain query postings in an LRU with 128 entries and an 8 MiB estimated-byte budget. Structure metadata lives with the validated read snapshot. Eviction leaves active cursors' immutable data valid. |
| A rare-first exact phrase decoded all positions of a common following token. | Native phrase iterators align rowids before testing positions. | When the first term identifies one document, restrict subsequent exact terms to that rowid. Cache restricted and unrestricted results separately; preserve bm25 and QueryPhrase semantics. |
| Split-key `ORDER BY term DESC LIMIT 1` scanned and sorted the matching segment's keys. | `OP_SeekLE`/`OP_SeekLT`, `sqlite3BtreePrevious`; native FTS5 uses this exact SQL shape. | Implement backward index seeks/traversal including interior keys; let eligible SQL ORDER BY/LIMIT use them. Keep scan direction local to the execution. |
| Large simple posting lists retained tree nodes, lists and backing arrays per document. | Native readers traverse packed doclists and decode positions on demand. | Compact sufficiently large simple results into immutable rowid/offset/position arrays; scan rowids directly and build auxiliary views only when requested. This still materializes the selected doclist initially. |
| Reconstructing every skipped prefix-compressed term allocated another byte array. | `fts5LeafSeek` compares and reuses its term buffer. | Reuse a growable byte buffer while preserving term-order and page-bound checks. |
| Native shadow-table SQL uses single-quoted declaration names. The rename rewriter skipped all STRING tokens. | `alter.c` tracks identifier tokens in parsed declarations. | Rewrite that declaration position while preserving string-valued defaults. Reproduce the failure on the unchanged baseline and retain native differential tests. |
| Reduced-detail auxiliary reconstruction omitted configured prefix keys and used auxiliary tokenizer mode. | `fts5ExprPopulatePoslists` retokenizes in DOCUMENT mode and matches prefix phrases. | Rebuild prefix positions in document mode. Native differential snippet tests reproduce the missing highlights on the baseline; custom token-data/synonym tests cover all detail modes. |

Changes are in `Fts5Reader.cs`, `Fts5QueryCache.cs`, `Fts5PackedPosting.cs`,
`FtsQuery.cs`, `FtsModule.cs`, the auxiliary API, `BtreeIndexReadCursor.cs`, and the
query ordering/access pipeline. Production execution remains managed; additions to
the C helper are benchmark references only. Vendored SQLite is unchanged.

## Lookup measurements

Slowdown is **managed median elapsed / pinned SQLite median elapsed**. Baseline and
current engines use identical frozen harnesses. Each full comparison has two runs
in reversed engine order; each run has three warmups and seven alternating native/
managed samples. Both engines read the same native-generated database layout.

The new corpus contains 2,000, 20,000 or 60,000 rows, two indexed columns, distinct
per-document terms, common words, multilingual text and a four-character prefix
index. Merge settings remain native defaults except `deletemerge=0` in the deleted
contentless case. Each sample reopens the connection with a 483-page cache. The OS
cache is warm. Open, prepare, BEGIN and fixture creation are excluded; bind/step/reset
and all first-MATCH work are included. Warm cases include their first cold query.

<!-- lookup-table -->
| Scenario | Prior slowdown | Final slowdown | Managed elapsed ms | Managed elapsed change |
| --- | ---: | ---: | ---: | ---: |
| rare-small | 177.28–186.92× | 2.90–3.13× | 0.041–0.043 | -98.6% / -98.7% |
| rare-cold | 2,378.71–3,071.68× | 3.06–3.35× | 0.052–0.057 | -99.9% / -99.9% |
| absent-cold | 2,616.85–3,379.55× | 2.85–3.82× | 0.049–0.076 | -99.9% / -99.9% |
| rare-warm | 12.84–12.90× | 0.33× | 1.947–1.992 | -97.4% / -97.4% |
| rotating-terms | 11.78–11.83× | 2.07–2.09× | 13.520–13.529 | -82.2% / -82.4% |
| common-cold | 196.01–197.60× | 11.26–11.76× | 4.144–4.444 | -94.5% / -94.1% |
| common-warm | 8.71–8.72× | 3.20–3.26× | 55.287–56.274 | -62.9% / -62.5% |
| phrase-cold | 2,147.77–2,210.43× | 5.46–5.53× | 0.149–0.153 | -99.8% / -99.8% |
| phrase-warm | 7.55–7.75× | 0.20× | 2.616–2.620 | -97.3% / -97.3% |
| common-large-cold | 319.68–327.91× | 11.86–12.07× | 12.717–13.159 | -96.5% / -96.4% |
| common-large-warm | 14.80–14.86× | 3.14–3.17× | 162.474–163.631 | -78.5% / -78.5% |
| common-limit | 9,856.90–12,330.58× | 312.50–358.29× | 9.062–9.674 | -97.3% / -97.5% |
| boolean-cold | 2,050.07–2,323.16× | 3.13–3.30× | 0.075–0.076 | -99.9% / -99.9% |
| prefix-cold | 2,419.44–2,618.68× | 3.62–3.63× | 0.090–0.091 | -99.9% / -99.9% |
| prefix-indexed | 194.62–198.62× | 11.14–11.37× | 4.122–4.151 | -94.6% / -94.5% |
| rank-cold | 1,370.97–1,466.72× | 2.03–2.08× | 0.087 | -99.9% / -99.9% |
| detail-none | 2,739.32–3,115.30× | 2.84–2.96× | 0.045–0.050 | -99.9% / -99.9% |
| detail-column | 3,334.48–3,531.95× | 2.79–2.84× | 0.045–0.051 | -99.9% / -99.9% |
| contentless-deleted | 2,704.17–2,828.11× | 3.12–3.40× | 0.053–0.054 | -99.9% / -99.9% |
<!-- /lookup-table -->

The harness records per-statement first and p95 latency, managed allocation, and an
approximate retained-heap delta measured by GC before/after timing. GC calls are
outside the timed region. Retained deltas are process-wide, can be negative, and
are not an exact cache-size or peak-memory measurement; raw values are preserved.
The cache's byte budget is an accounting estimate, not a hard process-memory limit.
Native allocation is not measured.

Cold rare-term allocation falls from **64,006,648 to 74,248 bytes** per query.
Fifty 60,000-row scans allocate **9,479,448 bytes total**, compared with
212,284,112 in the baseline. Packing is independently visible against CP4:
663.720 ms and 419,651,728 bytes become 166.025 ms and 9,479,448 bytes in CP5
(about 75% less time and 97.7% less allocation). The final paired runs retain
that gain. Rotating-term allocation is still 35,146,024 bytes per 1,000 queries;
shadow SQL preparation, leaf ownership and decoded-posting construction remain
material costs even after removing the reverse-order sorter.

## Checkpoints

The initial baseline and CP1–CP4 reports retain the original fifteen-case harness.
The final matched comparison adds warm phrases, 60,000-row broad searches and an
early-LIMIT case. An expanded-harness CP4 run isolates broad-query behavior before
packing. All checkpoint reports remain separate from the final matched pairs.
The earlier `verified`-named candidate passed the first 3,266-case suite; six extra
reduced-detail/tokenizer cases exposed the pre-existing prefix snippet bug. The
`final` archive includes that correction and has a fresh complete benchmark matrix.

<!-- checkpoint-table -->
| Checkpoint | Rare cold | Rotating terms | Rare-first phrase cold | Common warm, 20k | Common warm, 60k |
| --- | ---: | ---: | ---: | ---: | ---: |
| CP1: selected terms/cache | 3.63× | 4.57× | 99.39× | 3.67× | — |
| CP2: term-buffer reuse | 3.62× | 4.14× | 96.91× | 3.37× | — |
| CP3: unique-row phrase positions | 3.67× | 4.07× | 5.59× | 3.45× | — |
| CP4: reverse index seeks | 3.79× | 2.12× | 5.55× | 3.37–3.43× | 12.99× |
| CP5: packed simple postings | 3.02–3.06× | 2.07–2.09× | 5.37–5.39× | 3.20–3.21× | 3.26–3.27× |
| Final: auxiliary correctness fixes | 3.06–3.35× | 2.07–2.09× | 5.46–5.53× | 3.20–3.26× | 3.14–3.17× |
<!-- /checkpoint-table -->

An allocation-only diagnostic attributed about 54 KiB of a warmed rare-term
reader's 78–82 KiB allocation to the two split-key queries. Inspection of the SQL
access path showed forward range traversal and a descending sorter. Backward
index traversal removes that scan/sort; diagnostic instrumentation was removed
before validation and final timing.

## Regression controls and validation

The comparison retains the original 39 extension cases, twelve maintenance cases,
fourteen API cases, 98 query/builtin phases and 179 M1–M7 controls, alongside the
nineteen new lookup scenarios. Existing memory, WAL/NORMAL and WAL/FULL fixtures
retain their previous transaction profiles and verification checksums.

<!-- regression-summary -->
All **361 scenarios** completed their result/state checks. No >10% managed time
increase repeats in both full pairs of the lookup, maintenance, extension, API,
builtin or query families. No reported main-matrix allocation increase exceeds 10%.
The report retains **254 follow-up measurements** in two additional batches and
hashes **213 JSON reports**, including the earlier candidate and checkpoints.

The six single-run M1–M7 flags remain in the original tables. Declared numeric
affinity's +11.8% becomes −10.7% / −1.5% in the first follow-up. Table-point string
and UTF-8 held-read preparation's +14.6% / +17.1% becomes −1.0% to +1.2% across
longer paired runs. Pager copy-range's +14.2% becomes +6.6% / −3.9%, and 300 NORMAL
commits' +10.0% becomes +2.9% / +1.7%. The largest flag, 3,000 FULL commits, rises
26.5% while its native reference falls 73.6%; follow-ups give −2.6% / −3.6% managed
changes and 1.26–1.28× native slowdown. This I/O-sensitive flag is not discarded.

Two decimal-affinity cases rise 11.5–13.0% in both first follow-up runs even though
the full matrix did not flag them. The next reversed pair gives −15.0% / −2.0%
for UTF-8 and −2.6% / +5.0% for UTF-16LE; their production code and allocations
are unchanged. Longer `json_each` preparation and window-frame execution resolve
their isolated +11.8% / +16.4% flags to +0.3% / −0.4% and −4.4% / −2.1%.

RTREE mutation samples remain variable: original paired updates move roughly
+10–12% / −11–12%, while additional pairs give about +1% / +15% for memory
updates. NORMAL batch follow-ups give −1.8% / +18.7%; FULL individual commits'
+8.1% / +17.1% becomes +1.7% / −2.3%. Per-operation allocations are identical.
Both baseline and current processes show the slower timing cluster. This does not
establish a stable engine-specific regression, but isolated increases and smaller
changes remain unresolved variance for controlled-runner qualification. It is
**not a zero-regression guarantee**. FTS5 NORMAL batch updates and reduced-detail
maintenance flags also fail to recur in both follow-ups. All raw samples are kept.
<!-- /regression-summary -->

**3,272 tests pass, zero failures/skips; Release builds have zero warnings/errors.**
Twenty-six new cases cover native leaf continuations, multiple segments, all detail
modes, signed/64-bit rowids, tombstones, column/prefix/phrase/NEAR/rank behavior,
snapshot retention, pending writes, nested/failed-statement rollback, cursor
reseeking, cache eviction and oversize admission, packed auxiliary functions,
selected-leaf corruption, reverse index ranges/interior keys/collations/NULLs,
LIMIT/OFFSET and native quoted-name renames. The complete existing fault,
interoperability and process-crash suites pass. Generated grammar/Lemon, function,
runtime and FTS Unicode tables pass checks; native source archives and extracted
files are verified before compiling the helper.

## Limits and next targets

1. Stream selected doclists and merge segment cursors rather than materializing
   every selected row before the first result. Broad cold MATCH with LIMIT remains
   a major gap; packed caching improves retention and reuse, not first-row work.
   Port native doclist-index seek accelerators and general phrase rowid alignment.
2. Implement resumable segment merges and native page-work budgets. Automatic
   thresholds still select full compaction, including deletion-threshold work.
3. Bound ordinary-content write/compaction indexes, FTS4 query caches, vocabulary
   enumeration and active-query/auxiliary materialization. The new read-cache
   budget does not cover these objects; oversized complex results are not admitted
   and may require repeated decoding. External writes and pager-version changes
   invalidate cached structures and postings.
4. Reduce shadow-query preparation and leaf-buffer ownership, virtual-row aggregate
   dispatch, complex boolean/prefix sets, ranking and snippet allocation. Reduce
   RTREE node/cell allocation and shadow SQL; evaluate native forced reinsertion
   separately.
5. Qualify larger/more varied corpora, sustained default maintenance, concurrency
   and controlled-runner budgets. Local measurements do not qualify other platforms
   or establish power-loss durability.

## Reproduction and provenance

Baseline commit: `3c58772` (M11 optimization 1). Rebuilt baseline engine:
`4ee58b0e6bdd3317886e9a4b105b193895aaac156e322e5a2230eb00ab72e1c8`.
Its assembly informational metadata includes that commit, so it differs from the
pre-commit `e33862e…` archive without changing production source. Verified engine:
`c5339688923c7c280d3c4a261575a5dbc79d373a14b4947e2fa2d302b4dc0f03`.
SQLite remains pinned to 3.54.0, source ID
`2026-10-09 15:46:58 be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3`.

```sh
python3 tools/run-m11-lookup.py --prefix local-lookup
python3 tools/run-m11-extensions.py --baseline artifacts/performance/m11-opt2-final-baseline --current artifacts/performance/m11-opt2-final --prefix local-extensions
python3 tools/run-m11-maintenance.py --baseline artifacts/performance/m11-opt2-final-baseline --current artifacts/performance/m11-opt2-final --prefix local-maintenance
python3 tools/run-m9-comparison.py --baseline artifacts/performance/m11-opt2-final-baseline --current artifacts/performance/m11-opt2-final --prefix local-sql
python3 tools/run-m10-api-comparison.py --baseline artifacts/performance/m11-opt2-final-baseline --current artifacts/performance/m11-opt2-final --prefix local-api
python3 tools/run-m8-controls.py --baseline artifacts/performance/m11-opt2-final-controls-baseline --current artifacts/performance/m11-opt2-final-controls-current --prefix local-controls
python3 tools/run-m11-optimization-2-followups.py --prefix local-followups
python3 tools/report-m11-optimization-2.py
```

Build/archive first; run benchmarks serially without builds or tests. Frozen
binaries are local ignored artifacts; tracked JSON retains measurements and hashes.
`PUMADB_FTS_LOOKUP_ONLY` selects diagnostic workloads; `run-m11-lookup.py --cases`
records a paired subset. The complete test command is
`dotnet test tests/PumaDB.Tests -c Release --no-build --no-restore`; its TRX is
`tests/PumaDB.Tests/TestResults/m11-opt2-final.trx`.
