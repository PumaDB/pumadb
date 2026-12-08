# M10 optimization 1 — callbacks, collations, windows and formatting

Measured 2026-10-16 on local macOS arm64 / Apple M4 Max / .NET 10.0.12 Release,
untiered JIT, against the pinned SQLite 3.54.0. **3,137 tests pass, zero failures
or skips; the Release build has zero warnings or errors.** This pass implements
the M10 follow-up targets and retains all earlier performance controls. The
overall 1.2× objective remains open.

The [complete scenario tables](performance-m10-optimization-1-scenarios.md) cover
14 API scenarios, all 98 M8/M9 preparation/execution phases, and all 179 M1–M7
controls. Machine-readable comparisons (`benchmarks/results/m10-opt1-summary.json`)
include elapsed times and allocations. The
evidence manifest (`benchmarks/results/m10-opt1-evidence-manifest.json`) hashes
the reports, production sources, tested binaries, native helper and test results.
Earlier [M10 completion measurements](performance-m10.md) retain their original
baseline and are not overwritten.

## Baseline and method

The baseline is completed M10, commit `d08e79c`, engine SHA-256
`59b1fa64188a12c0a4c3f91440d8a1087af90cc58f6d76388918d76deded101f`.
The optimized, tested engine is
`e2f41c21b8188ce27f3163d3fc4f6adfe6a6a15d980a2397b05ebe77308129f6`.

Slowdown means **managed median elapsed time / original SQLite median elapsed
time**. Managed time changes compare the two managed elapsed times directly;
they are not obtained by dividing slowdown ratios. API and SQL comparisons use
two serial pairs, reversing engine order. Each harness retains its original
warmups, alternating native/managed samples, operation counts and result checks.
All timing jobs run without concurrent builds, tests or other timing jobs.

The four added API cases run on both engines with the same expanded harness;
the original ten cases are unchanged. The frozen original harnesses run the
earlier controls with only the production DLL/PDB replaced. A rebuilt harness's
hash changed when its engine reference changed; the comparison guard rejected
that pairing before timing. The final API baseline archive contains the exact
same harness DLL as the optimized archive, with the old engine substituted.

API fixtures use 1,000-row private in-memory tables, with setup/open/close and
initial preparation outside timing. Native callbacks run in C, without per-call
interop. Progress-handler installation still includes its initial automatic
reprepare. An operation is a full query for scans, aggregates, windows and sorts;
otherwise it is one API iteration. Managed allocation excludes native malloc.
Metadata owns/reuses CLR strings; native getters borrow pointers. Formatting
returns an owned CLR string and uses a common SQLite SQL/C printf subset.
Separate file-backed controls preserve WAL/NORMAL and WAL/FULL durability.

## Results

| Scenario | Baseline native slowdown | Optimized native slowdown | Managed time change, two pairs | Managed bytes / operation, before → after |
| --- | ---: | ---: | ---: | ---: |
| Scalar callback | 1.68–1.72× | 1.52–1.55× | −4.6% / −5.4% | 0.2 → 0.2 |
| Scalar callback, full scan | 1.87–1.88× | 1.66–1.74× | −11.5% / −12.7% | 170.7 → 171.1 |
| Aggregate callback | 5.36–5.44× | 3.12–3.13× | −42.8% / −42.9% | 36,660.9 → 3,836.9 |
| One callback window | 1.97–2.01× | 1.73–1.76× | −14.9% / −12.7% | 1,214,101.2 → 915,229.2 |
| Two callback windows | 1.66–1.67× | 1.61–1.66× | −0.9% / −4.0% | 1,766,717.2 → 1,681,021.2 |
| Custom-collation top-16 sort | 2.91–3.02× | 2.37–2.41× | −19.3% / −18.4% | 189,076.5 → 189,092.5 |
| Custom-collation DISTINCT | 106.14–107.19× | 2.89–3.01× | −97.3% / −97.3% | 197,668.8 → 139,828.8 |
| Custom-collation window partitions | 41.17–42.54× | 1.56–1.59× | −96.3% / −96.2% | 1,060,858.4 → 1,143,774.4–1,144,186.4 |
| Format helper | 2.13–2.22× | 1.47–1.65× | −25.3% / −29.9% | 680.0 → 216.0 |
| Bind / column access | 0.96–0.98× | 0.94–0.98× | +5.8% / +0.8% | 64.1 → 64.1 |
| Column metadata | 0.30–0.31× | 0.29× | −0.8% / −0.9% | 0.0 → 0.0 |
| Trace scan | 1.19–1.24× | 1.08–1.14× | −6.4% / −8.5% | 250.9 → 250.9 |
| Progress scan | 1.08–1.12× | 1.00–1.02× | −1.3% / −7.8% | 350.7 → 350.7 |
| Client-data set/get | 1.73–1.82× | 1.67–1.75× | +6.6% / −3.1% | 0.0 → 0.0 |

Custom partitioning now trades about 8% more managed allocation for eliminating
quadratic comparison work. That tradeoff remains visible. Small bind/client-data
increases are also retained; the pass does not claim that every measured operation
became faster. Scalar, aggregate, window, custom-collation and formatting scenarios
remain above 1.2× and are not declared performance exceptions.

## SQLite comparisons and implemented changes

| Layer | Original SQLite design and identified managed cost | Change and safeguards |
| --- | --- | --- |
| Aggregate row loop | [select.c](../../vendor/sqlite/source/src/select.c), `updateAccumulator`, emits operand loads and `AggStep` directly in the scan; [vdbe.c](../../vendor/sqlite/source/src/vdbe.c), `OP_AggStep1`, retains the function context. Managed `QueryAggregate.Step` created a closure capturing the row even without aggregate ORDER BY, then traversed multiple iterator layers. | Move retained ORDER BY work into a separate helper: exactly 32,000 fewer bytes per 1,000-row aggregate. Eligible ungrouped table scans use one reusable row frame directly with bound arguments/predicates. Grouped, min/max bare-row selection, ordered aggregates, index and complex paths retain their general implementations. Callback SQL can invalidate a cursor; the loop reseeks its rowid bookmark. |
| Aggregate ownership and cleanup | SQLite retains independent DISTINCT/ordered records and finalizes created aggregate states on errors. | Copy admitted DISTINCT arguments before reusing the argument registers. Nonadjacent duplicates exposed the previous mutable-key defect. Dispose previously created states if a later aggregate factory fails. Tests include FILTER, ORDER BY, empty input, defaults, bare columns, nested SQL, errors, interruption and reset. |
| Window results | [window.c](../../vendor/sqlite/source/src/window.c) selects frame/peer work from the function and frame definition. The managed general path allocated a dictionary plus backing arrays for every single result and peer lists even for ordinary ROWS frames. | Store one result directly in a compact container, allocate a dictionary only for multiple calls, and allocate peer state only when required. Keep owned results and callback argument storage across spills. Include managed input spill bytes in diagnostics. Native-oracle tests cover multiple windows, FILTER, exclusion, large text, memory pressure and partial reset. |
| Custom collation binding | SQLite `KeyInfo.aColl` holds resolved callbacks; [vdbesort.c](../../vendor/sqlite/source/src/vdbesort.c) reuses its key metadata. The managed comparer repeatedly entered a concurrent registry during sorting. | Bind custom entries once in query order/key comparers. Check entry validity at invocation; replacement/close invalidates cached registrations. Normalize callback signs so `int.MinValue` remains correct in descending sorts. Built-in comparisons retain their direct path; value cells and projection operations remain 32 and 16 bytes. |
| Custom DISTINCT / partitions | SQLite's ephemeral comparison B-trees do not require an application-supplied hash. The managed fallback used a constant text hash to preserve arbitrary callback equality, degenerating into quadratic bucket searches. | Use an ordered set for custom-collation DISTINCT/compound membership, with the existing spill B-tree. Route custom window partitions through the bounded sorting pipeline, including in-memory sorting when it fits. Built-in hash paths remain. The comparison-count test enforces a subquadratic bound; mixed NULL/text, UTF-16, replacement, stale registration, large replacement keys and spills are tested. |
| Scalar context | `vdbe.c:OP_Function` retains the invocation context alongside the operation. Managed compiled callbacks still looked up that context by expression on every row. | Cache it in the compiled frame by execution-scope identity. Scope ownership still clears auxdata and results at reset/completion. Nested statements, partial reset, rebinding, expired callback access and registration replacement have dedicated tests. |
| Formatting | [printf.c](../../vendor/sqlite/source/src/printf.c), `sqlite3StrAccumInit`, starts with local storage. Managed formatting allocated an additional argument array, UTF-8 format array, buffer writer, initial buffer and final copy. | Pass format bytes separately, encode short public format strings on the stack, use 128 bytes of stack output, and grow into owned storage that transfers to the result. Boundary/limit, embedded NUL, Unicode/UTF-16, truncation, exact floating-point and builder sticky-error tests pass. Public signatures and SQL formatting semantics are unchanged. |

## Checkpoints retained during implementation

These are diagnostic checkpoints, not substitutes for the final matched pairs.
Their native timings vary between processes.

| Checkpoint | Native slowdown / allocation evidence |
| --- | --- |
| Fresh unchanged M10 (`benchmarks/results/m10-opt1-initial-api.json`) | Aggregate 5.36×, window 2.06×, custom sort 3.00×, format 2.09×. |
| Closure removal (`benchmarks/results/m10-opt1-aggregate-closure-api.json`) | Aggregate 4.79×; allocation 36,660.9 → 4,660.9 bytes/query. |
| Direct aggregate scan (`benchmarks/results/m10-opt1-aggregate-scan-api.json`) | Aggregate 3.21×. Subsequent final binding changes leave 3,836.9 bytes/query. |
| Window storage (`benchmarks/results/m10-opt1-window-api.json`) | Window 1.72×; allocation drops by about 299 KB/query. |
| Bound collation comparisons (`benchmarks/results/m10-opt1-collation-api.json`) | Top-16 custom sort 2.45×. |
| Expanded baseline (`benchmarks/results/m10-opt1-expanded-baseline-api.json`) / ordered custom keys (`benchmarks/results/m10-opt1-expanded-checkpoint-api.json`) | DISTINCT 105.93× → 3.10×; custom partitions 41.78× → 1.34×. |
| Scalar frame cache (`benchmarks/results/m10-opt1-scalar-cache-api.json`) | Full scalar scan 1.73×. |
| Final formatting and all changes (`benchmarks/results/m10-opt1-api-comparison-manifest.json`) | Format 1.47–1.65×; allocation 680 → 216 bytes/iteration; all fourteen result checks agree. |

## Earlier-layer impact

The [full tables](performance-m10-optimization-1-scenarios.md) retain both engine
measurements, all original dense/alternating/NULL-heavy controls, bounded codecs,
owned/caller-buffer variants, full SQL/tail ownership, short/sustained DML and
durability variants. These are current observations, not claims that unchanged
components improved because of this pass.

| Area | Current native slowdown | Observation |
| --- | --- | --- |
| M1 wide records | Dense/alternating encode 1.95× / 2.16×; decode 0.99× / 0.84× | Wide encode remains open; NULL-heavy header encode/decode 0.84× / 0.94×. |
| M1 conversion / bounded codecs | Short UTF-16LE/BE 1.46× / 1.46×; generic decoder 1.39–2.66× | Numeric/record layout unchanged. Follow-ups examine isolated comparison/conversion flags. |
| M2 I/O / locking | I/O/path/transitions 1.01–1.09× | Database owner churn 2.20×; generic owner churn 59.67×, a separate API contract. |
| M3 reads | Owned hot 1.99×; caller-buffer hot 1.02×; cyclic 1.08–1.11× | Managed changes −4.4% to +1.0%. |
| M3 NORMAL WAL | Batch 0.98×; growing 300/3,000 commits 1.68× / 1.64× | Managed changes −1.6% to +0.6%. |
| M3 FULL WAL | Batch 1.00×; growing 1.25× / 1.28× | Managed time decreases 1.4–2.6%; native timing also changes. Conservative PSOW 0.98–1.11×. |
| M4 original owned controls | Seek 1.30×; scan 1.63×; index prefix 1.41× | Native-owned diagnostics remain separate: 0.98× / 0.64× / 1.13×. |
| M5 prepare | Point 1.62–1.81×; wide-16 1.40–1.42×; named-64 0.61–0.63× | Long UTF-8 tail up to 2.55×; full SQL 2.60×; quoted tail up to 3.47×. |
| M6 execution | Expression/point/narrow scan 1.03–1.12×; wide 0.60× | Managed changes −1.2% to +3.5%. |
| M7 DML | Sustained 1.02–1.18×; short 0.93–1.25× | Sustained managed changes −1.2% to +0.6%; short −4.0% to +3.9%. |
| M8 queries | Execute 0.53–4.93×; prepare 1.47–11.45× | Ranking windows improve 11.7–13.2%; aggregate control 7.4–7.5%; ordinary frames 7.0–7.5%. No phase rises above 10% in either pair. |
| M9 built-ins | Execute 0.97–3.04×; prepare 1.76–13.44× | JSON aggregation improves about 10%, JSONB aggregation about 9%, integer formatting 9.4–11.9%. Short isolated increases are checked below. |

## Regression follow-ups

The original flagged measurements remain in the complete table. Additional paired
runs are recorded in the follow-up manifest (`benchmarks/results/m10-opt1-followup-manifest.json`).
They reverse engine order and use the same frozen engines/harnesses. Selected
preparation batches and built-in execution batches are enlarged 32-fold; codec
and maintenance fixtures keep their original operation counts.

| Originally flagged case | Original managed increase | Follow-up managed changes, first / second | Follow-up native slowdown |
| --- | ---: | ---: | ---: |
| JSON text extraction, prepare | +12.5% | +2.8% / +2.8% | 3.18–3.28× |
| JSON operators, prepare | +19.4% | −2.2% / +0.9% | 2.28–2.34× |
| JSON construction, execute | +12.5% | −0.3% / −0.9% | 1.64–1.67× |
| Mixed storage-class comparison | +12.4% | +1.4% / +4.1% | 1.26–1.32× |
| Long UTF-8 decimal conversion | +13.4% | −2.0% / −1.6% | 0.71× |
| Point-query prepare, UTF-8/autocommit | +10.1% | −1.5% / −1.3% | 1.67–1.68× |
| Late-Unicode tail prepare, UTF-8/autocommit | +12.3% | +0.0% / +0.0% | 2.31–2.33× |
| ADD COLUMN, 1,000 rows | +13.0% | −0.8% / −1.8% | 0.81–0.82× |
| CREATE INDEX with two existing indexes | +115.9% | +1.2% / −4.2% | 1.05–1.11× |

The original index-build batch was only about 0.10 ms. Its flagged run rose to
about 0.21 ms in both native and managed execution, while the native slowdown
remained 1.04×. The subsequent matched pairs do not reproduce an engine-specific
increase. Shuffled index creation has a new +83.9% flag in the second follow-up;
native time simultaneously rises 93.4%, giving 1.00× slowdown. Its original and
first follow-up managed changes are −4.9% and −0.5%.

The broad codec repeats retain new isolated flags: INTEGER/BLOB declared affinity
+14.3%/+10.2% in the first pair (both +0.0% in the second), and text/BLOB record
encoding +10.9%, mixed varint decoding +12.4%, packed-header encoding +10.3% in the
second (first-pair changes +3.6%, +0.2%, −7.5%). None also rises above 10% in the
original matrix. No repeatable engine-specific increase above 10% is established
by these controls. This is not a zero-regression guarantee: small consistent
increases, timing variability and the explicit allocation tradeoffs remain visible.

## Validation and remaining work

The complete suite passes **3,137 tests**, including 20 new optimization regression
cases. The focused callback/formatter/encoding run passes 290 tests. Generated
grammar/Lemon, function and runtime catalog checks pass. The native API helper
build verifies the archives, CRCs and all extracted upstream files. Production
execution does not call native SQLite. No file format, durability policy or
platform scope changes are introduced.

Next targets, in priority order:

1. **Remaining aggregate dispatch and general query pipeline.** The application
   aggregate is still about 3.12×. Bound evaluation, row decoding, callback guards,
   result/context work and larger grouped/retaining paths need separate profiles.
   Extend direct execution only where FILTER, bare-row, nested callback and error
   behavior can be proved equivalent. Keep the grouped aggregate control at
   4.10–4.23× visible.
2. **Custom-collation users outside these paths.** Automatic join lookups
   (`EphemeralLookup`) and scalar IN sets still have constant-hash fallbacks.
   Persistent B-tree comparisons still resolve custom entries through the
   registry. Introduce ordered alternatives/bound key metadata without increasing
   the size of every value, key field or instruction. DISTINCT is still 2.89–3.01×
   after eliminating quadratic behavior; key/node allocation and comparator
   dispatch remain candidates.
3. **Window retention.** One callback window still allocates about 915 KB/query;
   two allocate 1.68 MB. Compare compact per-partition result vectors and input
   retention with SQLite's window registers/ephemeral tables. Preserve peer,
   inverse/value/finalizer order, spill accounting and output ownership. The
   custom-partition allocation increase is a measured tradeoff to revisit.
4. **Scalar/formatting work.** Per-row context lookup is removed, but callback
   validation, auxdata invalidation and result ownership remain. Auxdata currently
   enumerates a copied key list. Format results still require UTF-8 ownership plus
   CLR decoding; direct span/builder output could avoid intermediate results.
   Exact floating conversion remains 2.33× in its SQL control and needs separate
   work without relaxing SQLite rounding semantics.
5. **Earlier structural gaps.** Dense wide record encoding, owned pager/B-tree
   cursors, long UTF-8 SQL/tail ownership, growing NORMAL WAL, advanced joins and
   correlated/derived queries, JSON mutation and virtual-table preparation remain
   open. This pass provides fresh controls, not completion of those targets.

The measurements qualify this warm local macOS configuration only; cross-platform
qualification remains M12. FTS4/FTS5/RTREE remain M11 and async API work remains M14.
