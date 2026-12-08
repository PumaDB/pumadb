#!/usr/bin/env python3
"""Render the M20.5–M20.9 feature measurements without changing raw observations."""
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
RESULTS = ROOT / "benchmarks/results"


def load(name):
    return json.loads((RESULTS / (name + "-comparison.json")).read_text())


def pair(values, scale=1, digits=3):
    return " / ".join(f"{v / scale:.{digits}f}" for v in values) if values is not None else "—"


def table(rows):
    lines = ["| Scenario | Provider / Microsoft | Provider / direct | Provider µs/op | Managed B/op |",
             "| --- | ---: | ---: | ---: | ---: |"]
    for row in rows:
        lines.append(f"| {row['scenario']} | {pair(row['providerVsMicrosoft'])} | {pair(row['providerVsDirect'])} | {pair(row['providerNs'], 1000)} | {pair(row['providerBytes'], digits=0)} |")
    return "\n".join(lines)


def main():
    ordinary = load("m20-features-qualified")
    steady = load("m20-features-qualified-default")
    assert len(ordinary["rows"]) == len(steady["rows"]) == 39
    assert [r["scenario"] for r in ordinary["rows"]] == [r["scenario"] for r in steady["rows"]]
    groups = []
    for name, report in [("Untiered", ordinary), ("Default, sustained warmup", steady)]:
        counts = [sum(max(r["providerVsMicrosoft"]) < threshold for r in report["rows"]) for threshold in [1, 1.2, 1.6, 2, 5]]
        groups.append("| " + name + " | " + " | ".join(map(str, counts)) + " | 39 |")
    cold = ["| Engine | Untiered first open + SELECT, ms | Default first open + SELECT, ms |",
            "| --- | ---: | ---: |"]
    for engine in ["reference", "provider", "direct"]:
        cold.append(f"| {engine} | {pair(ordinary['firstOpenAndSelectMilliseconds'][engine])} | {pair(steady['firstOpenAndSelectMilliseconds'][engine])} |")
    text = """# M20.5–M20.9 provider performance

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

- [Final untiered results](../../benchmarks/results/m20-features-qualified-comparison.json)
  and [input/run hashes](../../benchmarks/results/m20-features-qualified-run.json).
- [Final default-runtime results](../../benchmarks/results/m20-features-qualified-default-comparison.json)
  and [input/run hashes](../../benchmarks/results/m20-features-qualified-default-run.json).
- [Pre-optimization feature observations](../../benchmarks/results/m20-features-preopt-comparison.json)
  and [first optimized observations](../../benchmarks/results/m20-features-after-comparison.json).
- [Starting 13-scenario controls](../../benchmarks/results/m20-features-baseline-comparison.json),
  [first 35-feature observations](../../benchmarks/results/m20-feature-workloads-before-comparison.json),
  [intermediate final-driver measurements](../../benchmarks/results/m20-features-final-comparison.json)
  and [their default-runtime control](../../benchmarks/results/m20-features-default-v2-comparison.json).

The first sustained-warmup probe overflowed an int offset counter before finishing
its first native process. Its [partial log](../../artifacts/m20-tests/m20-features-default.log)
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
""" + "\n".join(groups) + """

## Untiered results

""" + table(ordinary["rows"]) + """

## Default runtime with sustained warmup

""" + table(steady["rows"]) + """

## First use, separate from warm operation timings

These are first-open-plus-SELECT observations from fresh processes, including
assembly/JIT initialization; they are not pool-rental times.

""" + "\n".join(cold) + """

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

- [Common untiered](../../benchmarks/results/m20-feature-engine-common-untiered-manifest.json)
  and [common default](../../benchmarks/results/m20-feature-engine-common-default-manifest.json).
- [Maintenance untiered](../../benchmarks/results/m20-feature-engine-maintenance-untiered-manifest.json)
  and [maintenance default](../../benchmarks/results/m20-feature-engine-maintenance-default-manifest.json).

Default common controls and both maintenance modes have no repeated >5% time
or normalized-ratio loss. Initial untiered aggregate-0 elapsed times rose
6.49% / 5.24%, while normalized changes were 5.15% / 2.10%. The retained
[paired follow-up](../../benchmarks/results/m20-feature-engine-aggregate-followup-manifest.json)
and [identical-binary control](../../benchmarks/results/m20-feature-engine-aggregate-identical-manifest.json)
have no repeated >5% flag. The original observations remain in the record.

A separate [13-scenario provider control](../../benchmarks/results/m20-provider-protected-default-manifest.json)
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
"""
    (ROOT / "docs/performance/performance-m20-provider-features.md").write_text(text)


if __name__ == "__main__":
    main()
