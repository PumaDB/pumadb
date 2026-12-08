# M20.5–M20.9 provider performance

Local macOS arm64, .NET SDK 10.0.401/runtime 10.0.12. These **39 provider
scenarios** retain the original 13 M20 foundation fixtures and add 26 feature
fixtures. They are separate from the original 448 engine scenarios. The provider
oracle is Microsoft.Data.Sqlite **10.0.14 with its shipped SQLite 3.53.3**;
original engine controls use the project's pinned SQLite **3.54.0**. The provider
comparison is therefore an end-to-end shipping-bundle comparison, not a claim
that both providers use an identical SQLite build.

The [qualification record](../testing/m20-provider-features-qualification.md)
contains tests, source-case coverage, explicit exclusions and corrections.
Final provider receipts have **1,663 passes / 13 skips** in both Release and
Debug. The affected engine maintenance/rollback sets each have **355 passes**.
The full M20 replacement and M18 numerical gates remain open.

## Method and evidence

Each entry shows **observation 1 / observation 2**. Each observation uses seven
timed batches and reports the median. Processes run sequentially; observation 1
orders Microsoft/provider/direct and observation 2 reverses that order. Builds,
tests and other timed processes do not overlap measurements. Untiered and default
runtime histories remain separate. Default warmup adds 750 ms of repeated work,
a 100 ms tier-promotion pause and 300 calls before sampling.

Ratios are **PumaDB.Data.Sqlite time / Microsoft.Data.Sqlite time** and
**PumaDB.Data.Sqlite time / direct PumaDB time**. Lower is faster. A scan or
callback operation processes 1,000 rows; transaction-50 includes 50 writes;
chunk fixtures read the entire named value. Allocations are current-thread
managed bytes only: native SQLite malloc and background allocations are not
counted. Raw files retain all seven samples. This is not a transaction-tail
latency study or a GC-pause census.

Direct comparisons are omitted for pooling, ordinals, metadata, boxed reader
values, derived-command dispatch and reader chunk APIs where the engine does
not offer the same ADO.NET operation. A typed engine scan is not substituted for
an owned boxed-value scan. Neither provider has an externally accessible reader
constructor; the dispatch fixture uses a derived command and base reader APIs.

- Final untiered results (`benchmarks/results/m20-features-qualified-comparison.json`)
  and input/run hashes (`benchmarks/results/m20-features-qualified-run.json`).
- Final default-runtime results (`benchmarks/results/m20-features-qualified-default-comparison.json`)
  and input/run hashes (`benchmarks/results/m20-features-qualified-default-run.json`).
- Pre-optimization feature observations (`benchmarks/results/m20-features-preopt-comparison.json`)
  and first optimized observations (`benchmarks/results/m20-features-after-comparison.json`).
- Starting 13-scenario controls (`benchmarks/results/m20-features-baseline-comparison.json`),
  first 35-feature observations (`benchmarks/results/m20-feature-workloads-before-comparison.json`),
  intermediate final-driver measurements (`benchmarks/results/m20-features-final-comparison.json`)
  and their default-runtime control (`benchmarks/results/m20-features-default-v2-comparison.json`).

The first sustained-warmup probe overflowed an int offset counter before finishing
its first native process. Its partial log (`artifacts/m20-tests/m20-features-default.log`)
is retained and it contributes no complete observation. The corrected BLOB
driver uses a long counter, 10,000 operations per sample instead of 100, consumes
read bytes, and verifies written bytes outside timing. It covers the entire
large value. The earlier 100-operation BLOB timings are diagnostic history,
not a comparable full-range baseline. The first 35-fixture report also had a
typed direct denominator for boxed reads; that non-equivalent denominator is
removed from subsequent reports and is not used here.

## Current cumulative groups

Both observations must be strictly below the threshold. These counts describe
the **39 provider fixtures**, not the 448-engine census.

| Runtime | <1× | <1.2× | <1.6× | <2× | <5× | Population |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Untiered | 16 | 19 | 23 | 28 | 32 | 39 |
| Default, sustained warmup | 14 | 19 | 27 | 30 | 34 | 39 |

## Untiered results

| Scenario | Provider / Microsoft | Provider / direct | Provider µs/op | Managed B/op |
| --- | ---: | ---: | ---: | ---: |
| open-memory | 0.890 / 0.945 | 0.945 / 1.086 | 6.505 / 6.864 | 20537 / 20537 |
| open-file-unpooled | 5.112 / 6.783 | 1.032 / 0.940 | 210.209 / 244.989 | 15320 / 15320 |
| open-file-pooled | 8.033 / 9.005 | — | 1.871 / 1.841 | 496 / 496 |
| prepare-and-first-point | 1.444 / 1.586 | 1.229 / 1.218 | 3.014 / 3.035 | 4512 / 4512 |
| point-read-reused | 1.209 / 1.202 | 1.186 / 1.179 | 1.498 / 1.491 | 735 / 735 |
| indexed-read-reused | 1.623 / 1.605 | 1.141 / 1.144 | 2.169 / 2.164 | 3543 / 3543 |
| point-update-reused | 0.819 / 0.872 | 1.514 / 1.566 | 0.334 / 0.345 | 400 / 400 |
| indexed-update-reused | 0.873 / 0.921 | 1.305 / 1.330 | 0.518 / 0.537 | 466 / 466 |
| mixed-result-batch-reused | 0.908 / 0.915 | 1.568 / 1.556 | 0.706 / 0.697 | 1080 / 1080 |
| write-transaction-1-normal | 1.415 / 1.436 | 1.088 / 1.084 | 16.565 / 16.475 | 3912 / 3912 |
| write-transaction-50-normal | 1.155 / 1.164 | 1.153 / 1.146 | 39.085 / 38.950 | 15280 / 15280 |
| write-transaction-1-full | 1.145 / 1.113 | 1.065 / 0.785 | 53.380 / 52.380 | 3912 / 3912 |
| write-transaction-50-full | 1.181 / 1.130 | 1.083 / 1.093 | 74.980 / 75.760 | 15280 / 15280 |
| parameter-scalar-unchanged | 0.757 / 0.788 | 2.885 / 3.154 | 0.225 / 0.232 | 680 / 680 |
| parameter-scalar-changing | 0.771 / 0.764 | 3.075 / 3.022 | 0.223 / 0.224 | 680 / 680 |
| parameter-mutable-blob-65536 | 1.679 / 1.607 | 1.188 / 1.166 | 1.558 / 1.556 | 67936 / 67936 |
| parameter-mutable-blob-1048576 | 7.720 / 7.094 | 1.061 / 1.070 | 90.380 / 83.434 | 1052490 / 1052490 |
| parameter-blob-1m-truncated-256 | 1.738 / 1.712 | 1.463 / 1.468 | 0.556 / 0.558 | 2656 / 2656 |
| reader-narrow-typed-1000 | 0.498 / 0.502 | 1.093 / 1.215 | 39.383 / 39.567 | 392 / 392 |
| reader-wide-typed-1000 | 0.379 / 0.377 | 1.281 / 1.320 | 71.787 / 71.413 | 79608 / 79608 |
| reader-wide-boxed-1000 | 0.317 / 0.326 | — | 85.867 / 87.873 | 127608 / 127608 |
| reader-repeated-ordinal-1000 | 0.389 / 0.387 | — | 80.690 / 80.620 | 79872 / 79872 |
| reader-derived-command-1000 | 0.524 / 0.526 | — | 38.820 / 37.877 | 392 / 392 |
| reader-schema-table | 5.486 / 5.582 | — | 1875.742 / 1879.719 | 3205856 / 3205856 |
| write-autocommit-normal | 0.895 / 0.904 | 1.056 / 1.080 | 9.110 / 9.130 | 832 / 832 |
| write-autocommit-full | 0.886 / 0.913 | 1.208 / 0.781 | 38.980 / 33.240 | 832 / 832 |
| reader-getbytes-4k-chunks | 2.196 / 2.256 | — | 372.300 / 355.660 | 3324237 / 3324237 |
| reader-getchars-4k-chunks | 0.145 / 0.146 | — | 324.380 / 326.420 | 1570771 / 1570771 |
| callback-scalar-1000 | 0.974 / 0.965 | 2.378 / 2.399 | 173.067 / 172.740 | 192392 / 192392 |
| callback-aggregate-1000 | 0.931 / 0.940 | 2.484 / 2.496 | 67.110 / 68.020 | 92344 / 92344 |
| callback-collation-1000 | 1.283 / 1.276 | 1.073 / 1.070 | 476.717 / 471.817 | 1084640 / 1084640 |
| blob-random-write-128-of-65536 | 3.188 / 2.915 | 1.230 / 1.176 | 0.112 / 0.108 | 0 / 0 |
| blob-read-4k-of-65536 | 1.637 / 1.660 | 1.157 / 1.162 | 0.134 / 0.135 | 0 / 0 |
| blob-random-write-128-of-1048576 | 10.231 / 9.572 | 0.922 / 1.045 | 0.363 / 0.366 | 0 / 0 |
| blob-read-4k-of-1048576 | 1.722 / 1.713 | 1.155 / 1.152 | 0.143 / 0.142 | 0 / 0 |
| backup-65536-page512 | 3.048 / 2.974 | 0.988 / 1.011 | 34.260 / 34.500 | 19854 / 19854 |
| backup-1048576-page512 | 7.014 / 7.068 | 0.791 / 0.802 | 1316.800 / 1318.240 | 5419941 / 5419675 |
| backup-65536-page4096 | 2.122 / 2.107 | 0.948 / 1.006 | 12.860 / 13.020 | 5016 / 5016 |
| backup-1048576-page4096 | 5.803 / 6.027 | 1.258 / 1.314 | 515.560 / 534.720 | 2075307 / 2075307 |

## Default runtime with sustained warmup

| Scenario | Provider / Microsoft | Provider / direct | Provider µs/op | Managed B/op |
| --- | ---: | ---: | ---: | ---: |
| open-memory | 0.657 / 0.942 | 0.900 / 1.095 | 7.350 / 9.113 | 20225 / 20225 |
| open-file-unpooled | 5.029 / 4.333 | 0.973 / 1.003 | 230.080 / 200.115 | 15008 / 15008 |
| open-file-pooled | 12.305 / 13.218 | — | 2.530 / 2.486 | 472 / 472 |
| prepare-and-first-point | 1.170 / 1.271 | 1.169 / 1.113 | 3.498 / 3.467 | 4512 / 4512 |
| point-read-reused | 1.137 / 1.162 | 1.086 / 1.014 | 1.703 / 1.701 | 735 / 735 |
| indexed-read-reused | 1.382 / 1.410 | 1.085 / 1.123 | 2.181 / 2.237 | 3543 / 3543 |
| point-update-reused | 0.729 / 0.526 | 1.988 / 1.280 | 0.488 / 0.314 | 400 / 400 |
| indexed-update-reused | 0.799 / 0.900 | 1.248 / 1.280 | 0.813 / 0.815 | 477 / 477 |
| mixed-result-batch-reused | 0.819 / 0.793 | 1.431 / 1.356 | 0.930 / 0.882 | 1080 / 1080 |
| write-transaction-1-normal | 1.394 / 1.275 | 1.022 / 0.936 | 18.580 / 16.555 | 3912 / 3912 |
| write-transaction-50-normal | 1.168 / 0.825 | 1.067 / 0.769 | 47.915 / 33.175 | 15280 / 15280 |
| write-transaction-1-full | 1.483 / 1.264 | 1.210 / 0.971 | 54.080 / 46.220 | 3912 / 3912 |
| write-transaction-50-full | 1.083 / 1.177 | 1.068 / 1.097 | 68.780 / 70.480 | 15280 / 15280 |
| parameter-scalar-unchanged | 0.704 / 0.719 | 2.636 / 2.588 | 0.260 / 0.260 | 656 / 656 |
| parameter-scalar-changing | 0.683 / 0.739 | 2.597 / 2.606 | 0.260 / 0.264 | 656 / 656 |
| parameter-mutable-blob-65536 | 1.464 / 1.575 | 1.154 / 1.083 | 2.374 / 2.230 | 67912 / 67912 |
| parameter-mutable-blob-1048576 | 4.950 / 5.252 | 1.015 / 0.997 | 98.454 / 96.094 | 1052608 / 1052356 |
| parameter-blob-1m-truncated-256 | 1.176 / 1.618 | 1.124 / 1.201 | 0.562 / 0.670 | 2632 / 2632 |
| reader-narrow-typed-1000 | 0.520 / 0.563 | 1.140 / 1.144 | 48.177 / 48.780 | 392 / 392 |
| reader-wide-typed-1000 | 0.406 / 0.406 | 1.303 / 1.057 | 74.540 / 68.493 | 79608 / 79608 |
| reader-wide-boxed-1000 | 0.360 / 0.393 | — | 88.050 / 90.150 | 127608 / 127608 |
| reader-repeated-ordinal-1000 | 0.452 / 0.484 | — | 83.723 / 85.657 | 79872 / 79872 |
| reader-derived-command-1000 | 0.538 / 0.592 | — | 47.023 / 47.820 | 392 / 392 |
| reader-schema-table | 3.911 / 4.096 | — | 1366.505 / 1364.406 | 3109088 / 3109016 |
| write-autocommit-normal | 1.215 / 1.155 | 1.130 / 1.194 | 14.040 / 14.170 | 832 / 832 |
| write-autocommit-full | 0.977 / 1.147 | 0.896 / 1.041 | 34.520 / 39.760 | 832 / 832 |
| reader-getbytes-4k-chunks | 2.121 / 2.069 | — | 348.260 / 358.660 | 3324211 / 3324211 |
| reader-getchars-4k-chunks | 0.215 / 0.217 | — | 310.900 / 306.940 | 1570797 / 1569219 |
| callback-scalar-1000 | 0.890 / 0.774 | 1.494 / 1.357 | 116.863 / 105.663 | 192392 / 192392 |
| callback-aggregate-1000 | 0.941 / 0.869 | 1.635 / 1.477 | 57.780 / 56.483 | 92344 / 92344 |
| callback-collation-1000 | 1.622 / 1.640 | 1.201 / 1.181 | 423.153 / 426.783 | 1084640 / 1084640 |
| blob-random-write-128-of-65536 | 1.516 / 1.479 | 1.222 / 1.125 | 0.080 / 0.079 | 0 / 0 |
| blob-read-4k-of-65536 | 1.191 / 1.174 | 1.231 / 1.120 | 0.148 / 0.135 | 0 / 0 |
| blob-random-write-128-of-1048576 | 8.568 / 5.853 | 1.054 / 0.691 | 0.476 / 0.314 | 0 / 0 |
| blob-read-4k-of-1048576 | 1.211 / 1.098 | 1.709 / 1.170 | 0.155 / 0.150 | 0 / 0 |
| backup-65536-page512 | 1.307 / 2.066 | 0.789 / 1.011 | 25.700 / 40.160 | 19843 / 19854 |
| backup-1048576-page512 | 5.647 / 6.016 | 1.040 / 0.774 | 1125.640 / 1110.900 | 5432438 / 5433011 |
| backup-65536-page4096 | 1.931 / 1.882 | 1.773 / 0.997 | 20.740 / 19.840 | 4960 / 4960 |
| backup-1048576-page4096 | 3.359 / 3.296 | 0.947 / 0.917 | 369.440 / 362.600 | 2075437 / 2088149 |

## First use, separate from warm operation timings

These are first-open-plus-SELECT observations from fresh processes, including
assembly/JIT initialization; they are not pool-rental times.

| Engine | Untiered first open + SELECT, ms | Default first open + SELECT, ms |
| --- | ---: | ---: |
| reference | 19.770 / 19.248 | 12.193 / 12.170 |
| provider | 97.849 / 98.110 | 43.123 / 42.006 |
| direct | 83.121 / 83.118 | 34.761 / 34.812 |

## Improvements and attribution

`GetChars` previously skipped/count-decoded one UTF-16 character per call.
Bounded StreamReader block reads preserve BOM handling, replacement fallback,
offset/error ordering and incremental-stream invalidation. In the direct
before/after experiment, the 128 KiB text fixture falls from
**2,399.64 / 2,423.88 µs to 323.14 / 340.76 µs**, a **86.5% / 85.9% reduction**.
It still re-decodes the prefix on each independent call, matching stream
lifetime semantics; there is no stale cross-call stream/result cache.

Truncating a 1 MiB parameter to 256 bytes now passes a span to the engine's
existing owned binding. The extra 256-byte array disappears: **2,936 → 2,656
managed B/op**, a 280-byte saving. The same before/after fixture moves from
562 / 562 ns to 552 / 546 ns. Large untruncated mutable buffers still require
the engine-owned copy so caller mutation cannot affect an executing statement.

Small BLOB reads/writes remain allocation-free in the measured loops. The
longer full-range 1 MiB write fixture crosses the engine's **1 MiB private undo
budget**, including record/overflow overhead; the 64 KiB fixture does not.
The [bounded-I/O test](../../tests/PumaDB.Data.Sqlite.Tests/BlobAndBackupContractTests.cs)
confirms this with the public MemoryVfs. After the full range is dirty, a
128-byte edit transfers **0 bytes / 2,048 bytes** through that VFS respectively,
then verifies its contents and rolls back. The provider/direct ratios and
zero allocations locate the large-value cost mainly in existing engine undo
spill/dirty-page handling, not whole-value replacement in the provider.

Backup uses the existing atomic backup session. Source/destination page sizes
are matched explicitly. Large page-512 copies have substantial allocation and
sample variability; preserve both observations rather than choosing the faster
one. Wrapper overhead is small for several untiered cases but default-runtime
large-copy ratios also expose JIT/GC history sensitivity. Do not treat a favorable
provider/direct ratio below one as evidence that wrapping intrinsically makes
the engine faster.

## Protected engine and provider controls

The one engine edit corrects rollback error state, without adding work to
successful reads/writes. An isolated baseline build uses byte-verified frozen
engine sources; the current build uses the reviewed change. Both load the exact
same SQL benchmark harness and pinned native libraries. The full 28-scenario
common watchlist and five affected maintenance scenarios run twice against each
engine in **both runtime modes**:

- Common untiered (`benchmarks/results/m20-feature-engine-common-untiered-manifest.json`)
  and common default (`benchmarks/results/m20-feature-engine-common-default-manifest.json`).
- Maintenance untiered (`benchmarks/results/m20-feature-engine-maintenance-untiered-manifest.json`)
  and maintenance default (`benchmarks/results/m20-feature-engine-maintenance-default-manifest.json`).

Default common controls and both maintenance modes have no repeated >5% time
or normalized-ratio loss. Initial untiered aggregate-0 elapsed times rose
6.49% / 5.24%, while normalized changes were 5.15% / 2.10%. The retained
paired follow-up (`benchmarks/results/m20-feature-engine-aggregate-followup-manifest.json`)
and identical-binary control (`benchmarks/results/m20-feature-engine-aggregate-identical-manifest.json`)
have no repeated >5% flag. The original observations remain in the record.

A separate 13-scenario provider control (`benchmarks/results/m20-provider-protected-default-manifest.json`)
loads the same final driver with the HEAD and candidate provider/engine bundles.
It predates only the final callback-name/diagnostic terminators and primary I/O
code fixes; the two 39-fixture tables above use the final assemblies. No common
provider operation has a repeated >5% elapsed-time loss in that paired control.
Point-read elapsed time moves +3.9% / +3.4%; point updates improve about 10% / 9%.
Normalized point/indexed-update/mixed-batch ratios do flag changes because the
native denominator also moves; these are retained, not silently discarded.
Compare the final absolute timings and both denominators, not historical ratios
alone. The older foundation default-runtime update timings are not substituted
for this fresh matched control.

## Remaining targets

These are measured gaps for M20.13 and later engine work, not completed
performance goals:

- **Metadata:** `GetSchemaTable` queries uniqueness and the most common runtime
  storage type for each column, as the reference does. Whole-table aggregation
  and repeated engine work dominate its roughly 3.2 MB allocation. Preserve
  mixed/empty-column and callback/error semantics when reducing that work.
- **Large owned parameters/chunk reads:** track engine value materialization and
  mandatory owned copies separately. Do not borrow mutable caller arrays or
  retain every result row to improve the ratio.
- **Full-range BLOB writes:** profile undo-spill residency and page bookkeeping;
  preserve the bounded memory budget and rollback guarantees. A larger budget
  would be an explicit configuration comparison, not a hidden default change.
- **Backup geometry:** reduce allocations/staging costs in the existing engine
  backup session while preserving partial-failure atomicity and native integrity.
- **Scalar callbacks:** the wrapper's argument/context/conversion allocations
  remain visible versus direct typed engine callbacks, despite competitive
  end-to-end reference timings. Optimize shared conversions without per-row
  reflection or unsafe borrowed callback values.
- **Common indexed reads and single NORMAL commits:** end-to-end ratios still
  exceed 1.2× in several histories. Keep point/indexed-write controls alongside
  any proposed improvement.
- **Pool/open:** existing file-identity validation and physical engine open costs
  remain much slower than Microsoft's pool fast path. Do not remove replacement
  detection or introduce a second global execution lock to improve a microcase.

FULL I/O timings and large-copy samples vary; these measurements neither prove
durability-tail parity nor close M18's numerical target. M20.13 retains the
complete provider/consumer cost work and final original-engine sweep.

## Original 448 census: historical, not rerun here

These are the carried-forward M19/v315 counts, cumulative and requiring both
observations below each threshold. This slice reruns affected/common families;
it does **not** replace or relabel any of the 448 observations.

| Platform | <1× | <1.2× | <1.6× | <2× | <5× | Measured / population |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| macOS | 72 | 164 | 262 | 330 | 441 | 448 / 448 |
| Windows | 73 | 114 | 216 | 306 | 443 | 447 / 448 |
| Ubuntu | 52 | 101 | 188 | 244 | 430 | 448 / 448 |

Sources: [frozen identities/census](../../tests/PumaDB.Data.Sqlite.Tests/Reference/original-448.json)
and [three-platform qualification](../testing/m19-three-platform-qualification.md).
There are no new Windows/Linux timings in this slice. Fresh full-448 and
three-platform confirmation remain M20.13/M20.14 tasks.

## Reproduction

```sh
dotnet build benchmarks/PumaDB.ProviderBench -c Release --no-restore -p:UseSharedCompilation=false -m:1 -nr:false
python3 tools/provider_performance.py run NEW_PREFIX --features
python3 tools/provider_performance.py run NEW_DEFAULT_PREFIX --features --default-runtime --steady
```

Choose fresh prefixes; the runner rejects overwritten observations and records
input hashes before measuring, verifies them afterward, and marks only completed
runs. `tools/provider_feature_report.py` renders this report from the preserved
qualified JSON. See the manifests for original-engine commands and binary hashes.
