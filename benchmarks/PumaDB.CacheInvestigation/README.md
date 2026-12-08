# Resident cache investigation

This is a benchmark-only experiment. It does not change PumaDB's production cache or pager. Historical results are in `benchmarks/results/cache-investigation.json`. The original ownership/MRU changes are now integrated; see [production improvements](../../docs/performance/performance-improvements.md). The copied baseline and candidates remain frozen, while the actual `production_page_pager` row uses the current engine.

Run on the supported local macOS arm64 environment with .NET 10.0.401 and the native helper built by `python3 tools/native/build.py`. From the repository root:

```sh
dotnet restore benchmarks/PumaDB.CacheInvestigation/PumaDB.CacheInvestigation.csproj
dotnet build benchmarks/PumaDB.CacheInvestigation/PumaDB.CacheInvestigation.csproj -c Release --no-restore
DOTNET_TieredCompilation=0 dotnet run --project benchmarks/PumaDB.CacheInvestigation/PumaDB.CacheInvestigation.csproj -c Release --no-build -- --verify-only
DOTNET_TieredCompilation=0 dotnet run --project benchmarks/PumaDB.CacheInvestigation/PumaDB.CacheInvestigation.csproj -c Release --no-build
```

Run the final command without other benchmarks, builds or tests executing. It writes `benchmarks/results/cache-investigation-current.json`, preserving the historical result file. The native helper is the original SQLite 3.54.0 internal B-tree/pager helper used by `PumaDB.PagerBench`, compiled with `-O3 -DNDEBUG`. Native and managed database handles use separate copies of the same fixture. Timing excludes open, first page load and read-transaction setup. Each row performs one million acquire/read-user-version/release operations, with two untimed warmups and nine measured repetitions. The first case rotates each repetition. Ratios divide median elapsed time by the native median; bookkeeping and fixture checks are outside timing.

The following table describes the historical investigation, before production integration.

| Row | Meaning | Slowdown vs SQLite | Bytes/read |
| --- | --- | ---: | ---: |
| `production_page_pager` | Actual `PagePager.ReadPage()` path | 8.666× | 160 |
| `copied_baseline_cache` | Copied original cache source, different namespace; no pager checks | 7.948× | 160 |
| `single_object_lease` | One reference lease points directly to the cache entry | 4.013× | 24 |
| `single_object_lease_skip_redundant_mru` | Above, plus leave the already-first LRU node in place | 2.289× | 24 |
| `internal_scoped_callback_borrow` | Above cache behavior, nonescaping span callback instead of public lease | 1.436× | 0 |

The copied baseline isolates cache overhead from `PagePager`'s state, transaction and page validation. Candidate results are **not measured improvements to the production pager**. Against the copied baseline, the single lease reduced elapsed time by 49.5%; skipping redundant MRU work reduced it by 71.2%; the callback reduced it by 81.9%. These differences are cumulative. They do not separately measure the cost of an atomic instruction, delegate dispatch, JIT inlining or garbage collection.

The original cache allocated a capture object, `Action`, `PageLease` and `PageReadLease` on each hit: 160 bytes total. The direct lease allocates one 24-byte object and reduces the disposal path from two atomic exchanges plus a pin decrement to one exchange plus the decrement. It retains atomic exactly-once disposal. The callback performs no per-read allocation and retains pin release in `finally`.

This workload repeatedly accesses one page. SQLite's B-tree keeps page 1 pinned for the read transaction; native cache fetch can return an already-pinned page without LRU mutation. That gives the native baseline a particularly favorable hot path. The original cache's unconditional MRU relinking was especially wasteful here. Multi-page hits, misses, eviction, scans and later SQL execution need their own measurements before estimating general read throughput. The measured absolute medians were 3.1314 ms native, 27.1363 ms production pager, and 24.8871 ms copied cache. Run-to-run ratios can vary; the earlier pager baseline was 7.62× under a shorter, differently ordered run.

Ownership checks run before every benchmark and are also available through `--verify-only`. They cover sequential and concurrent repeated disposal of the same lease; rejecting span access through a disposed lease; retaining pinned bytes through cache invalidation and cache disposal; rejecting capacity exhaustion when the only page is pinned; releasing after a throwing callback; and keeping callback bytes valid when that callback invalidates the entry.

Cache operations remain serialized, as in the existing implementation. The direct lease does not add concurrent cache mutation support, and reading a span concurrently with disposing its lease is outside the contract. Previously obtained spans or memory must not be used after disposal. A reference-type owner avoids copied-struct double release. Reusing a disposed lease object from a pool would let a stale reference release a new pin, so this prototype does not pool leases.

The callback variant is an experiment for future internal traversal where the span cannot escape ordinary safe C#. It does not implement the current escaping `PageReadLease` API, so adopting it requires an explicit internal call path and reentrancy rules. The existing callback validates pin retention during invalidation; it is not approval to permit arbitrary concurrent mutations or writes through a borrowed span. Integration should preserve the public lease API and rerun the production ownership, storage and fault suites before recording a new production performance baseline.
