# M14: macOS async performance follow-up

This follow-up optimizes only `PumaDB.Async`. The core engine's source and Release assembly are identical to the initial M14 qualification. Windows/Linux async qualification remains open.

## Changes and source comparison

SQLite's [`sqlite3_step`](../../vendor/sqlite/source/src/vdbeapi.c) retains the connection mutex, schema-retry and VM completion rules. [`sqlite3_exec`](../../vendor/sqlite/source/src/legacy.c) prepares and executes each statement in sequence. The facade still delegates to PumaDB's corresponding prepare/step/reset paths; it adds caller offloading, logical ownership, owned results and diagnostics. No VM, WAL, VFS, native I/O or durability behavior changed.

- Reuse immutable operation snapshots and transaction maps when their contents are unchanged. Avoid empty publication wrappers; count owned row bytes directly instead of through LINQ.
- Prefer the most recently idle worker. A 128-request probe previously changed worker on all 127 transitions; the optimized probe changed zero times. This demonstrates worker reuse, not CPU affinity or a guarantee of thread identity. Ready requests remain FIFO, workers sleep on events, and another connection progresses while one worker is blocked.
- Reserve once for a complete prepared batch, with cancellation handled by the executing request. Streaming retains cancellation once per batch boundary, rather than per row. Native-style step/reset, schema reprepare, partial-commit diagnostics and paused execution aborts remain intact.
- Copy prepared input arrays once after admission. Single-set execution avoids the nested batch arrays. A failed input copy now clears the statement's pending state so it remains reusable.
- Cache one successful unscoped script preflight, keyed by exact SQL and limit revision, capped at 16 KiB of UTF-8 plus the retained immutable string. Reuse that encoding for execution. Actual preparation and authorizers still run each time. The full-script transaction check precedes effects; a later semantic compilation error still allows earlier statements to have committed.

The [regression tests](../../tests/PumaDB.AsyncTests/AsyncOptimizationTests.cs) cover snapshot ownership across transaction/schema changes, byte backpressure and no prefetch, cancellation in a later stream batch, worker availability, partial batch commits, metadata reprepare, input-copy failure, limit changes and authorizers. Stream defaults remain 64 rows/64 KiB; no hidden transaction or additional prefetch was introduced.

## Method and implementation checkpoints

The exact frozen eight-case harness and core assembly are shared by old/new runs. Only the optional async DLL changes. Two process pairs execute in AB/BA order; each process uses two warmups and seven alternating sync/async rounds with tiering disabled. No tests or builds run during timing. Rows are checked, WAL writes include a PASSIVE checkpoint, and allocation plus p50/p95/p99 samples are retained. Async ratios below use the same managed synchronous operation as denominator, not native SQLite.

| Checkpoint | Comparison | Measured observations |
| --- | --- | --- |
| C1 (`benchmarks/results/m14-async-opt-c1-manifest.json`) | Initial implementation → snapshots/row bookkeeping | Materialized and streamed scans about 9–10% faster |
| C2 (`benchmarks/results/m14-async-opt-c2-manifest.json`) | C1 → idle-worker reuse | Single reads 12–23% faster; warm BLOB reads 7–17% faster |
| C3 (`benchmarks/results/m14-async-opt-c3-manifest.json`) | Initial implementation → all retained changes | Final paired results below; includes batch/input/preflight changes |

Checkpoint results have different anchors; their percentages must not be added. C3 reruns the original implementation immediately alongside the final implementation. Neither raw elapsed time nor the async/sync ratio increased by more than 10% in both C3 pairs.

## Final eight-case results

Each cell lists run 1 / run 2. Time change is final async elapsed divided by original async elapsed minus one; negative values are improvements. Ratios can move differently because the synchronous control also has timing variation.

| Scenario | Before async/sync | After async/sync | Async elapsed change | Final async µs/op |
| --- | ---: | ---: | ---: | ---: |
| prepared-read-1 | 20.092 / 20.046× | 15.344 / 15.585× | -29.6% / -23.8% | 4.215 / 4.374 |
| prepared-read-128 | 1.274 / 1.201× | 1.178 / 1.188× | -7.7% / -10.7% | 199.719 / 198.681 |
| query-scan-1024 | 1.224 / 1.203× | 1.084 / 1.105× | -9.3% / -9.7% | 243.562 / 243.188 |
| stream-scan-1024 | 2.615 / 2.581× | 2.215 / 2.212× | -11.1% / -13.1% | 404.656 / 406.263 |
| cpu-aggregate-65536 | 0.980 / 0.988× | 0.984 / 0.990× | +2.0% / +0.1% | 18587.250 / 18579.100 |
| blob-read-1MiB | 1.706 / 1.795× | 1.694 / 1.692× | -9.6% / -6.4% | 37.512 / 37.713 |
| commit-checkpoint-normal | 1.312 / 1.317× | 1.353 / 1.319× | +3.5% / +0.7% | 92.062 / 92.456 |
| commit-checkpoint-full | 1.303 / 1.275× | 1.262 / 1.253× | -2.8% / -4.7% | 88.466 / 90.912 |

NORMAL commit/checkpoint elapsed increased 3.5% / 0.7%; CPU aggregation increased 2.0% / 0.1%. These small movements remain visible and are not labelled speedups. FULL commit/checkpoint improved 2.8% / 4.7%. This small warm local workload does not establish real-device I/O scaling or durable-write tail latency.

| Scenario | Allocated B/op before | Allocated B/op after | Final async p95 µs | Final async p99 µs |
| --- | ---: | ---: | ---: | ---: |
| prepared-read-1 | 2033 / 2033 | 1233 / 1233 | 8.40 / 8.40 | 9.90 / 10.20 |
| prepared-read-128 | 1114350 / 1114170 | 1090314 / 1090314 | 368.90 / 360.90 | 368.90 / 360.90 |
| query-scan-1024 | 1274397 / 1274500 | 1240640 / 1240458 | 502.90 / 494.50 | 502.90 / 494.50 |
| stream-scan-1024 | 1340416 / 1340099 | 1256806 / 1256796 | 645.10 / 658.20 | 645.10 / 658.20 |
| cpu-aggregate-65536 | 95388716 / 95391718 | 95390116 / 95390692 | 18850.60 / 18792.50 | 18850.60 / 18792.50 |
| blob-read-1MiB | 1176 / 1176 | 712 / 712 | 46.00 / 44.80 | 46.00 / 44.80 |
| commit-checkpoint-normal | 16492 / 16468 | 14900 / 14932 | 105.70 / 96.60 | 119.10 / 112.50 |
| commit-checkpoint-full | 16460 / 16460 | 14900 / 14900 | 99.40 / 98.60 | 107.10 / 104.90 |

Allocations include engine execution and result ownership. They are not scheduler-only allocations. Whole-process allocation measurement can include unrelated runtime work; the small CPU-case allocation movement is within that measurement's noise. p95/p99 here are medians of the seven per-round observations, with only 4–32 operations per round for the larger workloads; they are not production tail estimates.

The blocked-callback probe confirmed incomplete caller tasks in both final runs; invocation returned in 2.20 / 1.70 µs. Completion still waits for an executing callback or OS call to drain safely.

## Synchronous protection

The full 448-scenario inventory is retained from M14, not freshly rerun for these async-only changes. Identical production source and Release core bytes support that reuse. Counts are cumulative, requiring both unrounded runs strictly below each threshold:

| Scenarios | <1× | <1.2× | <1.6× | <2× | <5× |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 448 | 81 | 179 | 256 | 343 | 440 |

A fresh 28-case synchronous watchlist (`benchmarks/results/m14-async-opt-sync-manifest.json`) uses the same frozen harness/core and native SQLite reference as the accepted M14 gate. It covers point reads, ordinary/indexed writes, scans, aggregation, sorting, joins, FTS and RTREE. The full retained inventory (`docs/performance/performance-m14-sync-final-scenarios.md`) keeps all original comparison caveats.

The historical point-lookup comparison flagged a 10.8% / 11.3% native-normalized increase: managed elapsed rose 6.2% / 5.9%, while native elapsed fell 4.1% / 4.9%. All frozen archive bytes are identical, so this cannot be attributed to an async code change. A focused six-case SQL control (`benchmarks/results/m14-async-opt-sync-sql-control-manifest.json`) reran the two archive paths in AB/BA order with four warmups and seven alternating rounds. Point-lookup managed time changed +0.8% / −3.7%, and its normalized ratio changed +2.3% / +2.8%. No control case has a repeated >10% time or ratio increase. The historical flag is retained as timing drift, not erased or counted as an engine optimization. One FULL batch control had a 49.8% native-time outlier; its 0.757× ratio is not claimed as a speedup.

| Common synchronous scenario | Slowdown vs native SQLite, run 1 / 2 |
| --- | ---: |
| prepare_finalize/NORMAL | 1.035× / 1.150× |
| prepared_primary_key_lookup/NORMAL | 1.139× / 1.178× |
| batched_insert/NORMAL | 1.152× / 1.154× |
| batched_insert/FULL | 1.232× / 1.085× |
| single_insert_commits/NORMAL | 1.517× / 1.464× |
| single_insert_commits/FULL | 1.127× / 1.171× |
| indexed_update_same_rowid/NORMAL | 1.028× / 1.049× |
| indexed_update_changed_rowid/NORMAL | 1.148× / 1.185× |
| indexed_update_interior_pages/NORMAL | 1.026× / 1.113× |
| indexed_update_moving_rowids/NORMAL | 1.009× / 1.088× |
| indexed_update_all_values_changed/NORMAL | 1.047× / 1.061× |
| indexed_update_interior_all_values_changed/NORMAL | 1.077× / 1.148× |
| update_with_unaffected_index/NORMAL | 1.158× / 1.220× |

## Qualification and remaining targets

All 72 async tests and 99 sample tests pass in Debug and Release on macOS. Eight new optimization regressions are included. The 4,075 engine and 13,611 parity passes per configuration, with 203 existing non-executed cases, retain their original M14 evidence because the core is unchanged. This is composite qualification, not a new full-solution test run. Matching local preview packages pass an isolated package-only consumer; nothing is published. See the validation manifest (`docs/testing/results/m14-async-optimization/validation.json`) and package evidence (`docs/testing/results/m14-async-optimization/package-validation.json`).

- Tiny cached requests still cost about 4.2–4.4 µs versus about 0.28 µs directly. Dispatch, task continuation and owned-result contracts dominate. Consider pooled request/completion objects only with explicit reuse/cancellation lifetime tests; they cannot remove the thread handoff itself.
- The 128-read batch now meets 1.2× in both final runs. The synchronous denominator already owns copied values; the facade additionally creates row collections and diagnostics. Preserve coarse-grained requests and track this gate during future changes.
- Streaming remains about 2.21×. It includes 64-row worker handoffs, per-row async enumeration, owned row arrays and a bounded retained batch; its synchronous control copies column values and immediately discards them. Investigate an explicit owned-batch consumption API or cheaper enumeration, retaining backpressure and cancellation. Do not silently increase the default batch to improve a fixture.
- Warm 1 MiB BLOB copies remain about 1.69×: dispatch and memory/cache movement remain after worker reuse. Distinguish this from actual storage latency before prioritizing native I/O changes.
- NORMAL/FULL writes include two requests per operation: execute and checkpoint. A carefully specified combined operation could amortize dispatch, but would need separate commit/checkpoint outcomes. The current API keeps both outcomes visible and unchanged durability ordering.
- Preflight caches only one small script per connection and snapshots still allocate on real state changes. Measure alternating scripts, contention and cancellation-heavy workloads before extending caches or pooling. No broad async performance claim is inferred from these eight checks.

## Reproduction and hashes

```sh
dotnet test tests/PumaDB.AsyncTests/PumaDB.AsyncTests.csproj -c Release
python3 tools/run-m14-async-optimization.py --prefix m14-async-opt-new
python3 tools/run-m13-performance.py --prefix m14-async-opt-sync-new --harness-archive artifacts/performance/m14-sync-after-r2 --engine src/PumaDB/bin/Release/net10.0/PumaDB.dll --compare benchmarks/results/m14-sync-after-r2-manifest.json
python3 tools/package-m14.py --output artifacts/release/m14-async-opt-new
```

Build/test before timing and use fresh output paths. The async runner requires the retained frozen baseline under `artifacts/performance/m14-async-opt-before`; the synchronous runner requires its indicated archive. These local archives preserve the original executable bytes. The retained raw manifests record hashes, commands, source inventory and all individual results. `tools/report-m14-async-optimization.py` checks final measurements, unchanged core sources, package contents and test evidence before generating this report.

Core SHA-256: `7f1cdb7328a604f9de145b93a47e4798b51a0d7fc34119eb95d7f50b3351c576`. Original async SHA-256: `9fc534dd0fc1fb361a14446a3a4b560fc753d3f0cf3498a0303fd7616ea6f505`. Final async SHA-256: `27e759a1943cc745cff8bdbda363ed18b00117dcbd79452aaca028c0960a5190`. Frozen harness SHA-256: `46a1597f3543480a5f2975216e76f9f83f9a76fcd228ec3389bc53f30876b854`.
