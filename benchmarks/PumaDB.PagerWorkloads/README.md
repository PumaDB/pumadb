# Broader production pager checks

This small local macOS suite compares the production `PagePager` with SQLite's
original B-tree/pager internals. It covers a rotating 16-page hot set, cyclic
64-page reads with an eight-page cache, 16-page transaction batches, and WAL growth
over 300 and 3000 commits in NORMAL and FULL. FULL includes separate native-default
and conservative `psow=0` references. Both engines now use their native disk
defaults in the first series and explicitly disable PSOW in the conservative
series. FULL synchronization remains enabled in both.

The fixture contains 64 native-created empty tables. Their root pages remain valid
empty leaves while an unused four-byte region at offset 100 is changed. SQL fixture
creation, file copies, warmup, open/close, marker verification and native
`integrity_check` are outside timing. No SQL executes in the measured loop. Native
mutates pages in place; managed uses its public copy/write API. Cyclic misses are
page-cache misses over a warm OS file cache, not cold-disk measurements. SQLite's
B-tree keeps page 1 pinned, which consumes part of its cache budget.

```sh
python3 benchmarks/PumaDB.PagerWorkloads/build-native.py
dotnet restore benchmarks/PumaDB.PagerWorkloads/PumaDB.PagerWorkloads.csproj
dotnet run -c Release --project benchmarks/PumaDB.PagerWorkloads -- --validate-only
DOTNET_TieredCompilation=0 dotnet run -c Release --no-build --project benchmarks/PumaDB.PagerWorkloads
```

Use `-- --output benchmarks/results/my-run.json` to retain another result series.
The seed fixture is copied separately for every sample and hash-checked unchanged.

The historical M3 local run measured the following slowdown ratios versus SQLite. Values
are workload-specific medians, not an aggregate engine score.

| Workload | NORMAL / read | FULL, native default | FULL, native `psow=0` |
| --- | ---: | ---: | ---: |
| 16-page hot set | 2.95× | — | — |
| 64-page cyclic reads, cache 8 | 1.76× | — | — |
| 16-page transaction batches | 1.26× | 1.14× | 1.14× |
| 300 single-leaf commits | 1.54× | 1.38× | 1.16× |
| 3000 single-leaf commits | 1.53× | 1.42× | 1.12× |

The intermediate report (`benchmarks/results/pager-workloads-before-header-elision.json`)
was captured after the first optimization pass, before intrusive LRU links and
conditional page-1 updates. It measured 7.13× for the hot set and 2.39× for NORMAL
single-leaf commits. It is not the original M0–M3 baseline. The final run allocates
24 bytes per hot read and 128 bytes per miss. NORMAL and
conservative-FULL WAL byte counts now match native for every write workload.
Native-default FULL still does less physical work because its device contract
permits omitting sector padding; at the time of that historical run, the managed
default was conservative. Current runs use matching PSOW policies as described above.

Validation mode exercises every case with reduced counts and does not write a
performance report. Measurement mode uses four full untimed warmups and seven
paired samples with alternating engine order. The report at
`benchmarks/results/pager-workloads.json` records raw
samples, median slowdown (`managed / native`), managed allocations/collections,
WAL byte counts, actual native padding state, and source/build fingerprints.

Autocheckpoint is disabled. Each write sample reports foreground batch time and
its subsequent TRUNCATE checkpoint separately. Checkpoint samples are individual
short calls and can be noisy; batch sample distributions are not individual
transaction latency distributions. These are storage subsystem measurements,
not SQL throughput or a single engine-wide score. Run them serially on an idle
machine without overlapping builds or other benchmarks.

Write workloads also run a separate diagnostic on fresh files: grow the WAL by
the workload's commit count, then time 128 individual transactions. Its raw
samples and p50/p95/p99 are recorded separately, with p50/p95 slowdown ratios.
This diagnostic runs native before managed, includes native per-transaction
mutex boundaries and excludes per-sample P/Invoke. It neither changes nor derives
its percentiles from the paired throughput samples.
