# M20.0–M20.4 provider performance

The thin provider is implemented over the existing managed engine. On local
macOS, reused point reads are **1.15–1.18× Microsoft.Data.Sqlite after longer
default-runtime warmup**, and **1.22–1.24× with tiering disabled**. Reused point
and indexed updates and mixed-result batches are faster than the reference in
both of these regimes. File opens and pool rental remain substantial relative
misses; short/default-runtime runs expose additional startup costs. This slice
establishes the measurements; it does not claim the final <1.2× gate is met.

See [qualification](../testing/m20-provider-qualification.md),
[reference pins](../testing/data-sqlite-reference.md),
[ownership design](../design/data-sqlite-provider-architecture.md) and
[remaining M20 work](../archive/todo-m20-2026-11-02.md). No production engine source was changed.

## Fixture and denominators

These **13 ADO.NET scenarios are separate from the original 448 engine scenarios**.
Each series contains two independent observations, each using fresh, sequential
processes in reference/provider/direct order and then reverse order. Each value
is the median of seven timed samples. Results/checksums are consumed. Raw JSON
retains all seven timings, iteration counts and managed allocation measurements.

The reference is Microsoft.Data.Sqlite/Core 10.0.14 with its shipping SQLitePCLRaw
2.1.13 bundle, SQLite **3.53.3**. PumaDB targets SQLite **3.54.0**. These are
end-to-end shipping-provider comparisons, not a matched native-engine build
experiment. Ratios are elapsed provider time / reference-provider time and
elapsed provider time / direct PumaDB time, separately. A ratio below 1 is faster.
There is no direct-engine pool API, so pooled rental has no invented direct
ratio. The wrapper really retains the physical Database handle; unit tests
verify its identity across logical connections.

The 1,000-row fixture has an integer primary key, text value and indexed integer
column. Both sides use WAL and foreign keys enabled. Reused update loops run
inside a transaction that is rolled back; committed single/50-update loops are
reported separately for NORMAL and FULL. The 50-update figure is per transaction,
not per row. Mixed batches consume both SELECT results and execute the UPDATE.
Changing-key reads bind parameters on every call. Preparation is excluded only
from explicitly reused scenarios. Pool setup is outside rental samples.

Runtime: .NET 10.0.12 / SDK 10.0.401, macOS 26.6.2 arm64. Each final series uses
provider assembly SHA-256
`e622e60cfea104d32fb52732d31769907ba06dc3a4500a63c00ecf89d675b92a`
and engine assembly SHA-256
`cbc7d3505a0a30bb3d31e7e94eb6507e6f9b1054f44378467bcc7ff15294a466`.
The longer-warmup harness was added after the first two series; provider and
engine binaries are identical across all three. All observations are retained.
The slice evidence manifest (`benchmarks/results/m20-foundation-evidence.json`)
ties final source hashes and test receipts to the three comparison reports.

Allocation figures use GC.GetAllocatedBytesForCurrentThread, **managed bytes
only**, excluding SQLite's native heap and other threads. They are not total
memory ratios. Separate child-process tests check streaming and pool retention.
Durable I/O remains noisy: two medians are observations, not confidence intervals.

## Tiering disabled

Warmup: min(iterations, 300) calls, DOTNET_TieredCompilation=0. This matches the
explicit untiered control policy used elsewhere in the project. Each cell lists
observation 1 / observation 2; ratios use unrounded underlying timings.

| Scenario | Provider / Microsoft | Provider / direct PumaDB | Provider µs/op | Managed B/op |
| --- | ---: | ---: | ---: | ---: |
| `open-memory` | 0.968 / 1.033 | 1.141 / 1.199 | 6.844 / 7.267 | 20537.4 / 20537.4 |
| `open-file-unpooled` | 5.648 / 6.229 | 1.000 / 1.116 | 203.770 / 222.726 | 15320.0 / 15320.0 |
| `open-file-pooled` | 8.764 / 9.064 | — | 1.876 / 1.858 | 496.0 / 496.0 |
| `prepare-and-first-point` | 1.514 / 1.541 | 1.236 / 1.239 | 3.016 / 2.988 | 4512.0 / 4512.0 |
| `point-read-reused` | 1.235 / 1.216 | 1.220 / 1.196 | 1.518 / 1.484 | 735.2 / 735.2 |
| `indexed-read-reused` | 1.611 / 1.579 | 1.137 / 1.154 | 2.147 / 2.129 | 3543.2 / 3543.2 |
| `point-update-reused` | 0.835 / 0.854 | 1.504 / 1.549 | 0.340 / 0.349 | 400.0 / 400.0 |
| `indexed-update-reused` | 0.891 / 0.907 | 1.322 / 1.313 | 0.534 / 0.528 | 465.8 / 465.8 |
| `mixed-result-batch-reused` | 0.934 / 0.913 | 1.588 / 1.515 | 0.721 / 0.698 | 1080.0 / 1080.0 |
| `write-transaction-1-normal` | 1.472 / 1.445 | 1.102 / 1.086 | 16.665 / 16.570 | 3912.0 / 3912.0 |
| `write-transaction-50-normal` | 1.197 / 1.187 | 1.160 / 1.132 | 39.110 / 38.765 | 15280.0 / 15280.0 |
| `write-transaction-1-full` | 1.262 / 1.336 | 0.994 / 1.039 | 57.640 / 60.100 | 3912.0 / 3912.0 |
| `write-transaction-50-full` | 1.392 / 1.113 | 1.358 / 1.075 | 92.700 / 74.100 | 15280.0 / 15280.0 |

Comparison and six raw input hashes (`benchmarks/results/m20-final-untiered-comparison.json`).

## Default runtime after longer warmup

Warmup: the initial calls, 750 ms repeated work, 100 ms for background tier
promotion, then 300 additional calls. This is a separate steady-workload control;
it does not replace the short/default observations below. Mutating warmup loops
perform a variable number of operations, so do not interpret differences between
regimes as the gain from a source change. Tier promotion is an inference from the
runtime-policy experiment, not a sampled JIT profile.

| Scenario | Provider / Microsoft | Provider / direct PumaDB | Provider µs/op | Managed B/op |
| --- | ---: | ---: | ---: | ---: |
| `open-memory` | 0.793 / 0.816 | 1.047 / 1.108 | 8.868 / 9.141 | 20225.4 / 20225.4 |
| `open-file-unpooled` | 5.001 / 4.448 | 1.180 / 1.025 | 232.305 / 205.941 | 15008.0 / 15008.0 |
| `open-file-pooled` | 12.065 / 13.812 | — | 2.522 / 2.597 | 472.0 / 472.0 |
| `prepare-and-first-point` | 1.219 / 1.270 | 1.094 / 1.089 | 3.511 / 3.492 | 4512.0 / 4512.0 |
| `point-read-reused` | 1.150 / 1.182 | 1.062 / 1.095 | 1.708 / 1.712 | 735.2 / 735.2 |
| `indexed-read-reused` | 1.357 / 1.383 | 1.060 / 1.072 | 2.184 / 2.153 | 3543.2 / 3543.2 |
| `point-update-reused` | 0.656 / 0.833 | 1.167 / 1.309 | 0.439 / 0.512 | 400.0 / 400.0 |
| `indexed-update-reused` | 0.952 / 0.855 | 1.231 / 1.257 | 0.881 / 0.828 | 477.3 / 477.3 |
| `mixed-result-batch-reused` | 0.932 / 0.854 | 1.528 / 1.470 | 1.036 / 0.952 | 1080.0 / 1080.0 |
| `write-transaction-1-normal` | 1.418 / 1.455 | 1.072 / 1.087 | 19.370 / 19.280 | 3912.0 / 3912.0 |
| `write-transaction-50-normal` | 1.333 / 1.217 | 1.432 / 1.164 | 48.015 / 47.845 | 15280.0 / 15280.0 |
| `write-transaction-1-full` | 1.234 / 1.259 | 1.234 / 1.085 | 44.140 / 45.460 | 3912.0 / 3912.0 |
| `write-transaction-50-full` | 1.126 / 1.105 | 1.286 / 1.207 | 70.140 / 69.640 | 15280.0 / 15280.0 |

Comparison and six raw input hashes (`benchmarks/results/m20-steady-default-comparison.json`).

## Default runtime with short warmup

These use the original min(iterations, 300) warmup. They retain the cost seen by
short-lived/less-warmed workloads. In particular, prepare, indexed reads and
batched writes remain much slower here; steady-state numbers must not conceal it.

| Scenario | Provider / Microsoft | Provider / direct PumaDB | Provider µs/op | Managed B/op |
| --- | ---: | ---: | ---: | ---: |
| `open-memory` | 2.058 / 2.141 | 1.058 / 1.079 | 15.676 / 15.857 | 20537.4 / 20537.4 |
| `open-file-unpooled` | 6.112 / 5.961 | 0.913 / 1.014 | 219.775 / 217.580 | 15320.0 / 15320.0 |
| `open-file-pooled` | 6.874 / 6.816 | — | 2.163 / 2.148 | 496.0 / 496.0 |
| `prepare-and-first-point` | 4.158 / 4.192 | 1.204 / 1.209 | 10.926 / 10.967 | 4560.0 / 4560.0 |
| `point-read-reused` | 1.972 / 1.929 | 1.359 / 1.360 | 3.312 / 3.325 | 783.2 / 783.2 |
| `indexed-read-reused` | 3.276 / 3.225 | 1.206 / 1.182 | 5.813 / 5.768 | 3591.2 / 3591.2 |
| `point-update-reused` | 2.235 / 2.208 | 1.397 / 1.418 | 1.869 / 1.859 | 448.0 / 448.0 |
| `indexed-update-reused` | 3.066 / 3.070 | 1.202 / 1.223 | 3.125 / 3.084 | 513.8 / 513.8 |
| `mixed-result-batch-reused` | 2.392 / 2.451 | 1.359 / 1.378 | 3.071 / 3.121 | 1128.0 / 1128.0 |
| `write-transaction-1-normal` | 2.109 / 2.131 | 1.055 / 1.137 | 27.980 / 28.060 | 4056.0 / 4056.0 |
| `write-transaction-50-normal` | 3.419 / 3.436 | 1.111 / 1.162 | 162.910 / 162.440 | 17776.0 / 17776.0 |
| `write-transaction-1-full` | 1.377 / 1.025 | 0.900 / 0.916 | 64.980 / 63.520 | 4056.0 / 4056.0 |
| `write-transaction-50-full` | 2.371 / 2.514 | 1.015 / 1.175 | 202.400 / 208.240 | 17776.0 / 17776.0 |

Comparison and six raw input hashes (`benchmarks/results/m20-final-default-comparison.json`).

## First use and remaining costs

Process-first in-memory open, SELECT 1 and disposal are timed separately from
warmed operations. Process creation itself is excluded. These figures include
assembly/JIT initialization and are not pool-rental timings.

| Runtime policy | Microsoft ms | Provider ms | Direct PumaDB ms |
| --- | ---: | ---: | ---: |
| Tiering disabled | 20.571 / 19.292 | 98.118 / 98.386 | 83.181 / 82.862 |
| Default, short protocol | 12.714 / 12.554 | 42.738 / 42.777 | 39.734 / 35.112 |
| Default, longer protocol | 13.809 / 13.576 | 42.843 / 42.834 | 43.443 / 35.571 |

The longer protocol happens after first use; its first-use row is another
independent default-runtime observation, not a warmed cold-start result.

- **Unpooled file open:** 204–233 µs in the steady/untiered measurements,
  4.45–6.23× Microsoft. Provider/direct ratios of 1.00–1.18× locate most of this
  cost in the existing managed engine open path, not the ADO.NET wrapper.
- **Pool rental:** 1.86–2.60 µs, 8.76–13.81× Microsoft's very small rental cost.
  This is still about 79–120× cheaper than the provider's own unpooled open in
  matched observations. One existing file-identity control checks for a replaced
  or deleted database on rent. On macOS it issues a stat through PathIdentity;
  the reference pool has no equivalent check. This is a structural attribution,
  not a measured percentage of rental time. Keep the check until an equally
  safe, simpler alternative is demonstrated. Bounded bookkeeping and ownership
  also remain real provider costs.
- **Point/indexed reads:** steady-default wrapper overhead over direct PumaDB
  is approximately 6–10% / 6–7%; untiered is 20–22% / 14–15%. Each owns the
  returned string and creates ADO.NET reader/iterator state. The incremental
  480 managed B/op over direct calls is visible in both read fixtures. Indexed
  reads also allocate more inside the engine than primary-key reads.
- **Writes and mixed batches:** reused updates beat Microsoft but still cost
  17–55% more than direct calls in these regimes. ADO.NET command/reader state,
  parameter conversion and transaction wrappers remain targets. NORMAL commit
  is approximately 1.42–1.47× Microsoft for one update; batching amortizes it.
  FULL results vary with durable I/O; retain the 50-update untiered 1.39×/1.11×
  pair rather than selecting the favorable observation.
- **Short-run/JIT costs:** most short-runtime ratios are worse on direct PumaDB
  too. Reuse and normal application warmup help, but do not promise steady-state
  performance to one-shot applications. Additional cold-start work belongs in
  the engine/runtime investigation, with the default controls retained.

## Improvements made during implementation

The first working prototype is preserved in
provider (`benchmarks/results/m20-provider-initial-1.json`),
direct (`benchmarks/results/m20-direct-initial-1.json`) and
reference (`benchmarks/results/m20-reference-1.json`) receipts. The initial
provider/direct processes may have briefly overlapped: their timings are
**diagnostic, not a matched before/after performance claim**. The final series
above are sequential and independently repeated.

Review against the Microsoft provider removed duplicate file-identity checks
and reset work that incorrectly discarded reference-persistent settings.
Parameter ordinals are cached per prepared statement, with a 256-name bound and
normal invalidation; the engine still owns preparation and reprepare. Compared
with the prototype's allocation receipts, reused one-parameter reads drop from
759.216 to 735.216 B/op and two-parameter point updates from 456 to 400 B/op.
The tuple's additional ordinal-map field adds 16 B to first preparation. Pooled
rental drops from 584 to 496 B/op in untiered measurements. These are specific
allocation changes, not claims of statistically established time improvements.

Safe next targets for later M20 slices are reducing repeated reader/enumerator
allocation without changing derived virtual dispatch or lazy error timing;
keeping CLR conversion at the boundary; profiling the existing engine open path;
and measuring replacement-safe pool rental alternatives. Avoid a duplicate
statement execution pipeline, VM/result cache, or extra global execution lock.
Require matched observations and affected lifecycle/conversion tests before
accepting any further optimization.

## Existing engine regression protection and 448 census

The source freeze verifies **380 existing engine/build/benchmark/report inputs**
and all **448 identities**, plus 56 default/untiered common controls. No engine
source changed, and direct controls in this slice use the same current engine
DLL. For context only, the diagnostic initial/direct untiered point read was
1,240.5 ns versus final 1,244.6/1,240.8 ns; point update 222.4 versus
226.1/225.3 ns; indexed update 403.0 versus 403.8/402.2 ns. These do not indicate
an obvious common-path loss, but the initial scheduling limitation prevents
claiming a formal <5% regression pass from that comparison alone.

The following are **historical, carried-forward M19/v315 counts**, not fresh M20
runs. Counts are cumulative; both original observations must be strictly below
the threshold. The denominator remains 448, including an unavailable Windows
identity. Current M20 engine DLL provenance differs from that archived build;
source preservation is verified, binary identity to the archive is not claimed.

| Platform | <1× | <1.2× | <1.6× | <2× | <5× | Measured / population |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| macOS | 72 | 164 | 262 | 330 | 441 | 448 / 448 |
| Windows | 73 | 114 | 216 | 306 | 443 | 447 / 448 |
| Ubuntu | 52 | 101 | 188 | 244 | 430 | 448 / 448 |

Sources: [frozen macOS census](../../tests/PumaDB.Data.Sqlite.Tests/Reference/original-448.json),
[established three-platform record](../testing/m19-three-platform-qualification.md)
and [engine performance overview](performance-status.md).
M18's 241-below-1.2× / 361-below-1.6× goals remain open. M20.13–M20.14 retain the
fresh full 448 sweep and final three-platform provider qualification. There were
no remote test runs in this slice, and the local disk retained over 25% free.

## Reproduction

Build once before running sequential observations. Do not run tests or other
benchmarks concurrently with timed processes.

```sh
dotnet build benchmarks/PumaDB.ProviderBench -c Release -m:1 -nr:false
python3 tools/provider_performance.py run my-m20-untiered
python3 tools/provider_performance.py run my-m20-short --default-runtime
python3 tools/provider_performance.py run my-m20-steady --default-runtime --steady
python3 tools/provider_performance.py report my-m20-steady
```

The report tool writes ratios with both denominators and hashes every raw input.
The reference manifest fixes packages, source, native build, API and test
identities; changing those requires an explicit reviewed baseline update.
