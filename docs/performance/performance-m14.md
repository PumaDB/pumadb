# M14 performance: synchronous regression gates and basic async verification

The established 448 native comparison identities remain **synchronous-only**. The separate async library has a smaller eight-case check, as requested. All new measurements are local macOS; Windows/Linux figures have not been rerun for M14.

This report preserves the initial implementation checkpoint. The subsequent
[macOS async optimization report](performance-m14-async-optimization.md) has current
async ratios, paired before/after measurements, allocation changes and remaining
targets. It retains this full synchronous inventory with identical core source/bytes
and adds a fresh 28-case synchronous watchlist.

## Synchronous inventory

Counts are cumulative: both independent, unrounded ratios must be strictly below the threshold. Slowdown is managed elapsed / pinned native SQLite elapsed.

| Scenarios | <1× | <1.2× | <1.6× | <2× | <5× |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 448 | 81 | 179 | 256 | 343 | 440 |

Every scenario and its comparison caveat (`docs/performance/performance-m14-sync-final-scenarios.md`), machine-readable inventory (`benchmarks/results/m14-sync-final-summary.json`), frozen provenance (`benchmarks/results/m14-sync-final-manifest.json`). These are current measurements, not a claim that all scenarios meet the engine's <1.2× goal.

## Synchronous before/after watchlist

The 28-case gate uses the original frozen harness bytes, the same native reference/runtime policy, and a fresh pre-change engine baseline. It covers common point reads, writes, indexed writes, scans, aggregation, sorting, joins, FTS and RTREE. No scenario increased its native-normalized ratio by more than 10% in both runs. Raw managed times and dispersion remain in the reports.

| Family / scenario | Native slowdown, run 1 / 2 | Managed time after / before, run 1 / 2 |
| --- | ---: | ---: |
| sql / prepare_finalize/NORMAL | 1.082× / 1.140× | 0.942× / 1.089× |
| sql / prepared_primary_key_lookup/NORMAL | 1.028× / 1.058× | 1.005× / 1.010× |
| sql / batched_insert/NORMAL | 1.188× / 1.115× | 1.034× / 1.045× |
| sql / batched_insert/FULL | 1.092× / 1.124× | 0.915× / 0.974× |
| sql / single_insert_commits/NORMAL | 1.455× / 1.496× | 0.989× / 0.977× |
| sql / single_insert_commits/FULL | 1.196× / 1.085× | 0.981× / 1.052× |
| indexed-writes / indexed_update_same_rowid/NORMAL | 1.061× / 1.052× | 1.003× / 1.007× |
| indexed-writes / indexed_update_changed_rowid/NORMAL | 1.154× / 1.171× | 1.015× / 1.015× |
| indexed-writes / indexed_update_interior_pages/NORMAL | 1.035× / 1.043× | 0.990× / 0.995× |
| indexed-writes / indexed_update_moving_rowids/NORMAL | 1.009× / 1.004× | 0.999× / 0.993× |
| indexed-writes / indexed_update_all_values_changed/NORMAL | 1.064× / 1.055× | 1.007× / 0.993× |
| indexed-writes / indexed_update_interior_all_values_changed/NORMAL | 1.075× / 1.065× | 1.003× / 0.990× |
| indexed-writes / update_with_unaffected_index/NORMAL | 1.170× / 1.202× | 1.017× / 1.027× |
| query-scan / scan/prepare | 1.545× / 1.478× | 0.937× / 1.003× |
| query-scan / scan/execute | 0.761× / 0.724× | 1.044× / 0.983× |
| query-aggregate / aggregate/prepare | 2.449× / 2.495× | 1.004× / 0.861× |
| query-aggregate / aggregate/execute | 1.596× / 1.663× | 1.015× / 1.007× |
| query-sort_top100 / sort_top100/prepare | 1.789× / 1.866× | 0.998× / 0.871× |
| query-sort_top100 / sort_top100/execute | 1.862× / 1.861× | 0.978× / 0.957× |
| query-join / join/prepare | 4.021× / 3.925× | 0.996× / 0.998× |
| query-join / join/execute | 2.279× / 2.507× | 0.951× / 1.015× |
| fts / fts4/term/memory | 1.881× / 1.872× | 1.013× / 1.010× |
| fts / fts4/update-changing/memory | 0.974× / 0.966× | 0.993× / 0.991× |
| fts / fts5/term/memory | 2.587× / 2.700× | 0.993× / 1.003× |
| fts / fts5/update-changing/memory | 1.113× / 1.085× | 0.988× / 0.987× |
| rtree / rtree/range/memory | 1.924× / 1.879× | 1.043× / 1.006× |
| rtree / rtree/point/memory | 1.822× / 1.862× | 1.009× / 0.960× |
| rtree / rtree/update-changing/memory | 1.567× / 1.585× | 1.005× / 1.003× |

Accepted watchlist comparison (`benchmarks/results/m14-sync-after-r2-manifest.json`). The earlier `m14-sync-after-r1` run retained valid raw timings but its comparison was rejected because rebuilding changed the harness hash. It is not used as the regression gate.

## Basic async verification

These ratios compare the async facade with the same managed synchronous workload, **not native SQLite**. Two warmups and seven alternating paired rounds are retained in each of two processes. Cached reads use prepared statements and owned result consumption; scans include result ownership; WAL writes include a PASSIVE checkpoint. BLOB reads use leased Memory. Async row/snapshot ownership and scheduling allocations remain included.

| Workload | Async / sync, run 1 / 2 | Async p95 µs, run 1 / 2 | Async allocated B/op, run 1 / 2 |
| --- | ---: | ---: | ---: |
| prepared-read-1 | 20.883× / 21.376× | 8.80 / 9.20 | 2033 / 2033 |
| prepared-read-128 | 1.247× / 1.276× | 400.50 / 410.50 | 1114542 / 1114069 |
| query-scan-1024 | 1.194× / 1.184× | 553.70 / 552.20 | 1274514 / 1274708 |
| stream-scan-1024 | 2.574× / 2.566× | 780.00 / 727.70 | 1340202 / 1340771 |
| cpu-aggregate-65536 | 0.985× / 0.999× | 19027.40 / 18916.00 | 95392572 / 95388662 |
| blob-read-1MiB | 1.811× / 1.782× | 43.40 / 44.00 | 1176 / 1176 |
| commit-checkpoint-normal | 1.365× / 1.390× | 104.80 / 105.70 | 16468 / 16468 |
| commit-checkpoint-full | 1.269× / 1.296× | 101.10 / 101.50 | 16460 / 16460 |

The single cached lookup takes 0.277 µs / 0.284 µs synchronously and 6.165 µs / 6.191 µs asynchronously (median batch elapsed / operations). Its 20–22× ratio reflects dispatch around a sub-microsecond operation. Batched lookup amortizes that dispatch but remains above the earlier 1.2× tuning target. Streaming retains a bounded snapshot and makes multiple worker handoffs, accounting for costs absent from one materialized query. BLOB results here are warm memory copies, not disk-latency measurements.

Allocation figures include the underlying engine and result ownership; they are not all scheduler allocations. Both sync and async raw allocation samples are retained. CPU aggregation near 1× is not evidence of an engine speedup.

The deterministic blocked-callback probe returned an incomplete operation in both runs. Invocation returned in 1.80 µs / 1.80 µs. The worker remained blocked until released. This demonstrates caller responsiveness, not nonblocking storage or a cancellation deadline. Storage-call drain behavior is tested separately with a gated VFS.

Small operations pay scheduling, snapshot, ownership and allocation costs. Batch requests amortize dispatch. Future async optimization targets are request/result pooling, reducing snapshot allocation, retaining parsed script preflight, and reducing per-row admission bookkeeping inside batches. These are tuning targets; the synchronous API remains the performance path for callers that do not need offloading.

Async run 1 (`benchmarks/results/m14-async-basic-1.json`), run 2 (`benchmarks/results/m14-async-basic-2.json`), [harness](../../benchmarks/PumaDB.AsyncBench/Program.cs). p95/p99 are per-operation observations on this host, with small sample counts for the larger workloads. The feasibility-only <1.2× batch and scheduler-allocation budgets are retained as future targets; this smaller delivery check does not claim those earlier exhaustive async budgets are met.

## Reproduction

```sh
dotnet build PumaDB.slnx -c Release --disable-build-servers -m:1
python3 tools/run-m15-baseline.py --prefix m14-sync-final --archive artifacts/performance/m14-sync-final
python3 tools/report-m15-baseline.py --prefix m14-sync-final
DOTNET_TieredCompilation=0 dotnet benchmarks/PumaDB.AsyncBench/bin/Release/net10.0/PumaDB.AsyncBench.dll benchmarks/results/m14-async-basic-1.json
DOTNET_TieredCompilation=0 dotnet benchmarks/PumaDB.AsyncBench/bin/Release/net10.0/PumaDB.AsyncBench.dll benchmarks/results/m14-async-basic-2.json
python3 tools/report-m14.py
```

Use fresh output names when rerunning; preserve prior evidence. The watchlist's retained commands and binary/source hashes are in its manifest. Test/build processes were stopped before timing.

Release core SHA-256: `7f1cdb7328a604f9de145b93a47e4798b51a0d7fc34119eb95d7f50b3351c576`. Async SHA-256: `9fc534dd0fc1fb361a14446a3a4b560fc753d3f0cf3498a0303fd7616ea6f505`.

[Functional, fault/recovery and package qualification](../testing/m14-async.md).
