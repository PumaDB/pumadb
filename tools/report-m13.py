#!/usr/bin/env python3
"""Publish the M13 recurring measurements alongside unchanged M12 full-inventory evidence."""
import hashlib
import json
from pathlib import Path
import statistics

ROOT = Path(__file__).resolve().parents[1]
HOSTS = ("macos", "windows", "linux")
PREFIXES = {"macos": "m13-macos-recurring", "windows": "m13-windows-package-confirm", "linux": "m13-linux-package"}


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def table(headers, rows):
    return "| " + " | ".join(headers) + " |\n| " + " | ".join("---" for _ in headers) + " |\n" + "".join(
        "| " + " | ".join(str(x).replace("|", "\\|") for x in row) + " |\n" for row in rows)


def main():
    package = json.loads((ROOT / "benchmarks/results/m13-package/package.json").read_text())
    summary = dict(schemaVersion=1, kind="m13-performance-release", engineSha256=package["engineSha256"], hosts={})
    overview, details, latencies, budgets = [], [], [], []
    counts = {}
    for host in HOSTS:
        path = ROOT / f"benchmarks/results/{PREFIXES[host]}-manifest.json"
        data = json.loads(path.read_text())
        assert data["complete"] and data["scenarioCount"] == 28 and data["engineSha256"] == package["engineSha256"]
        reports = {}
        for run in data["runs"]:
            source = ROOT / run["report"]
            assert digest(source) == run["sha256"], source
            reports[run["report"]] = json.loads(source.read_text())
        full_path = ROOT / f"benchmarks/results/m12-{host}-final-summary.json"
        full = json.loads(full_path.read_text())
        counts[host] = full["thresholdCounts"]
        scenarios = {}
        for row in data["measurements"]:
            scenarios.setdefault((row["family"], row["identity"]), []).append(row)
        host_rows, candidates = [], []
        for (family, identity), rows in scenarios.items():
            rows.sort(key=lambda r: r["repeat"])
            assert [r["repeat"] for r in rows] == [1, 2]
            label = " / ".join(p for p in identity.split("/") if p)
            raw = [next(r for r in reports[row["report"]]["measurements"] if
                        "/".join(str(r.get(k, "")) for k in ("module", "workload", "phase", "durability")) == identity) for row in rows]
            allocation = []
            for r in raw:
                values = r["managed"].get("allocatedBytesPerRepeat")
                allocation.append(statistics.median(values) / r["operationsPerRepeat"] if values is not None else
                                  r["managed"].get("allocatedBytesPerOperation"))
            record = dict(family=family, identity=identity, label=label, slowdown=[r["slowdown"] for r in rows],
                nativeMs=[r["nativeMs"] for r in rows], managedMs=[r["managedMs"] for r in rows],
                allocationBytesPerOperation=allocation,
                managedMadPercent=[100*r["managedDispersion"]["medianAbsoluteDeviationMs"]/r["managedMs"] for r in rows],
                reports=[r["report"] for r in rows])
            # These two families retain exactly the original full-family history.
            # Filtered query/extension histories must not masquerade as M12 deltas.
            if family in ("sql", "indexed-writes"):
                original = next(r for r in full["measurements"] if r["family"] == ("sql" if family == "sql" else "m7-dml-long")
                                and r["workload"] == raw[0]["workload"] and r["durability"] == raw[0]["durability"])
                record["m12RatioChange"] = [rows[i]["slowdown"] / original["slowdown"][i] - 1 for i in range(2)]
                record["m12ManagedTimeChange"] = [rows[i]["managedMs"] / original["managedMedianMs"][i] - 1 for i in range(2)]
                budget = .30 if host == "linux" else .10
                if all(x > budget for x in record["m12RatioChange"]):
                    candidates.append(record)
            host_rows.append(record)
            pair = lambda values, digits=3: " / ".join("unmeasured" if v is None else f"{v:.{digits}f}" for v in values)
            details.append([host, label, pair(record["nativeMs"]), pair(record["managedMs"]), pair(record["slowdown"]),
                            pair(allocation, 1), pair(record["managedMadPercent"], 2)])
        for row in host_rows:
            if row["family"] == "sql":
                overview.append([host, row["label"], " / ".join(f"{x:.3f}×" for x in row["slowdown"])])
        max_mad = max(max(r["managedMadPercent"]) for r in host_rows)
        median_mad = statistics.median(x for r in host_rows for x in r["managedMadPercent"])
        budgets.append([host, f"{median_mad:.2f}%", f"{max_mad:.2f}%", ">30%" if host == "linux" else ">10%", len(candidates)])
        # Actual transaction distributions and checkpoint-inclusive totals already
        # exist for this exact source checkpoint. Never infer p95 from seven batches.
        companion = []
        for repeat in (1, 2):
            pager_path = ROOT / f"benchmarks/results/m12-{host}-final-m3-pager-{repeat}.json"
            pager = json.loads(pager_path.read_text())
            for row in pager["measurements"]:
                if row["workload"] != "growing_wal_300_commits" or row["reference"] != "native-default":
                    continue
                latency, checkpoint = row["transactionLatencyDiagnostic"], row["checkpoint"]
                # Include checkpoint per sample, then median. A sum of independent
                # medians is not the median of the measured inclusive workload.
                n = statistics.median(a+b for a,b in zip(row["native"]["samplesMs"], checkpoint["nativeSamplesMs"], strict=True))
                m = statistics.median(a+b for a,b in zip(row["managed"]["samplesMs"], checkpoint["managedSamplesMs"], strict=True))
                item = dict(mode=row["durability"], repeat=repeat, nativeP50Ms=latency["native"]["p50Ms"],
                    nativeP95Ms=latency["native"]["p95Ms"], managedP50Ms=latency["managed"]["p50Ms"],
                    managedP95Ms=latency["managed"]["p95Ms"], p50Slowdown=latency["p50Slowdown"], p95Slowdown=latency["p95Slowdown"],
                    checkpointInclusiveNativeMs=n, checkpointInclusiveManagedMs=m, checkpointInclusiveSlowdown=m/n,
                    nativeWalBytes=statistics.median(row["native"]["walBytes"]), managedWalBytes=statistics.median(row["managed"]["walBytes"]),
                    source=pager_path.relative_to(ROOT).as_posix(), sha256=digest(pager_path))
                companion.append(item)
                latencies.append([host, row["durability"], repeat,
                    f"{item['nativeP50Ms']:.5f} / {item['nativeP95Ms']:.5f}",
                    f"{item['managedP50Ms']:.5f} / {item['managedP95Ms']:.5f}",
                    f"{item['p50Slowdown']:.3f} / {item['p95Slowdown']:.3f}", f"{m/n:.3f}",
                    f"{item['nativeWalBytes']:.0f} / {item['managedWalBytes']:.0f}"])
        summary["hosts"][host] = dict(manifest=path.relative_to(ROOT).as_posix(), manifestSha256=digest(path),
            fullInventory=full_path.relative_to(ROOT).as_posix(), fullInventorySha256=digest(full_path), thresholdCounts=counts[host],
            scenarios=host_rows, repeatedCommonIndexedCandidates=candidates, pagerCompanion=companion,
            packageComparison=data.get("comparison"))
    first_path = ROOT / "benchmarks/results/m13-windows-package-manifest.json"
    first = json.loads(first_path.read_text())
    assert first["complete"] and first["engineSha256"] == package["engineSha256"]
    for run in first["runs"]:
        assert digest(ROOT / run["report"]) == run["sha256"]
    initial_point = [r for r in first["measurements"] if "prepared_primary_key_lookup" in r["identity"]]
    confirmed_point = next(r for r in summary["hosts"]["windows"]["scenarios"] if "prepared_primary_key_lookup" in r["identity"])
    summary["windowsPointConfirmation"] = dict(initialManifest=first_path.relative_to(ROOT).as_posix(), sha256=digest(first_path),
        initialMeasurements=initial_point, confirmation=confirmed_point,
        disposition="Initial second process was 1.527x with higher raw managed times; same-binary full watchlist confirmation returned 1.255/1.263x. No repeated budget crossing; retain the outlier, not an attributed engine regression.")
    (ROOT / "benchmarks/results/m13-performance-summary.json").write_text(json.dumps(summary, indent=2) + "\n")
    text = """# M13 release performance evidence

The 28-case recurring set runs twice on each available host, with seven alternating
native/managed pairs per process after intentional warmup. All measured engines
are the exact **packaged PumaDB.dll**. On macOS this is also the M12-qualified
binary; Windows/Linux additionally compare it with their source-identical local
builds. Production source is unchanged. No engine optimization is claimed here.

The full 448-case inventory below is **retained M12 evidence**, not a new 448-case
run. The recurring set is a separate regression watchlist and never replaces those
identities or changes their denominator. Filtered query/extension histories are
new baselines; full SQL/indexed-write family histories remain comparable.

Ratios are managed/native median elapsed time, separately by host and mode.
Native batches execute in C through thin adapters; these are not standalone
native process startup measurements. All original fixture/checksum validation,
cache/page/mmap, compiler and checkpoint settings remain in the raw reports and
hash manifests. Prepared execution excludes prepare; reads are warm. Writes
include their stated transaction/commit boundary and exclude later checkpoints.
Default-tiered startup, cold FTS and standalone-native histories remain separately
labelled in the linked M15–M17 evidence; untiered steady-state numbers cannot
establish those targets. AOT deployment checks establish functionality, not
measured AOT throughput parity.

## Original 448 scenarios

Strict cumulative counts require both unrounded ratios below the threshold.
Windows has 447 measured plus one unsupported native HAS_MOVED identity; the
unavailable case never passes. Counts overlap and are not frequency weighted.

"""
    text += table(["Threshold", "macOS / 448", "Windows / 448", "Ubuntu VM / 448"],
                  [[key.replace("below", "<").replace("x", "×")] + [counts[h][key] for h in HOSTS] for key in counts["macos"]])
    text += "\n## Fresh common-operation measurements\n\nTwo independent ratios per row.\n\n" + table(["Host", "Workload / mode", "Slowdown pair"], overview)
    text += "\n## Noise and regression budget\n\n" + table(["Host", "Median within-process managed MAD", "Largest MAD", "Repeated ratio investigation trigger", "Common/indexed candidates vs M12"], budgets)
    text += """
MAD is median absolute deviation divided by the sample median. A repeated ratio
increase above 10% on macOS/Windows, or 30% on the lower-priority Linux host,
requires a matched confirmation and native/managed time analysis. Shared CI is
informational. A single noisy sample, faster/slower native reference or a
different workload history is not an attributed regression. Preserve raw flags
and rejected pilots. Allocation/GC and first-row/commit tails must also be
reviewed when changing ownership, caches, batching or durability. The existing
M12 Windows numeric-affinity timing watchpoint remains open.

The first exact-package Windows sweep had one point-lookup observation at
**1.527×** (2.9450 ms managed / 1.9282 ms native for 10,000 lookups), alongside
**1.212×** in its other process. An unchanged-binary full 28-case confirmation
returned **1.255 / 1.263×**, with no repeated >10% candidate against the initial
workspace watchlist. The confirmation supplies the Windows rows in this report;
the first sweep and the outlier remain in the machine-readable summary and raw
reports. This is a nonrepeating observation, not proof of a particular noise cause.
Linux's exact-package comparison has no repeated >30% candidate. All three
common/indexed families have no repeated platform-threshold ratio candidate
against their M12 full-family histories.

Release goals: protect these common cases below 2× in both repeats while reducing
them toward <1.2×; investigate every repeated comparable regression even below
2×. Long indexed-write cases above 2× and FTS/query misses remain explicit future
targets. A preview package is allowed with documented performance gaps; it is
not acceptance of the overall <1.2× goal. Do not relax workload semantics or
discard inconvenient cases to meet a number.

## Actual transaction tails and checkpoint-inclusive companion

Retained M12 pager evidence for 300 one-page commits, native-default PSOW, 128
separately clocked transactions after growing the WAL. These are storage-layer
diagnostics, not SQL statement latency. The diagnostic uses native then managed;
its fixed order is explicit. Inclusive ratios use the median of each foreground
sample plus its subsequent TRUNCATE checkpoint. Other pager/PSOW controls and all
raw distributions remain in the linked source reports.

"""
    text += table(["Host", "Mode", "Run", "Native p50 / p95 ms", "Managed p50 / p95 ms", "p50 / p95 ×", "Checkpoint-inclusive ×", "Native / managed WAL bytes"], latencies)
    text += """
I/O call/byte counts, GC pauses, FTS retained charges, first-row/completion tails
and merge endpoints are recorded in the [M17 FTS metrics](performance-m17-fts-c16-metrics.md),
[M17 late qualification](performance-m17-late.md), and
[M16 work attribution](performance-m16-tail-c10-work.md). They are historical
instrumented controls, not measurements added to the new uninstrumented timing.
No missing native allocation/I/O-time value is treated as zero. The
[benchmark guide](../../benchmarks/README.md) keeps standalone native baselines
separate from managed-host/C-batch and per-call P/Invoke diagnostics.

## All 28 recurring cases, by host

Values separated by `/` are the two independent runs. Times are milliseconds
per original batch; allocations are managed bytes per operation. MAD columns
describe batch dispersion, not p50/p95 transaction latency. Per-sample GC counts,
allocation arrays, SQL/fixture checks and raw native/managed samples are retained
in each report referenced by the [machine-readable summary](../../benchmarks/results/m13-performance-summary.json).

"""
    text += table(["Host", "Scenario / phase / mode", "Native ms", "Managed ms", "Slowdown ×", "Managed B/op", "Managed MAD %"], details)
    text += """
## Reproduce

Build the existing Release harnesses and native references, then run with no
concurrent builds, tests or profilers on that host:

```sh
python3 tools/run-m13-performance.py --prefix m13-host-next
python3 tools/run-m13-performance.py --prefix m13-host-followup --compare benchmarks/results/m13-host-next-manifest.json
# Separate default-runtime history; do not compare it with the untiered one:
python3 tools/run-m13-performance.py --prefix m13-host-default --runtime default
```

Use `python` on Windows after `tools/windows/enter-env.ps1`, and initialize
`tools/linux/enter-env.sh` on Ubuntu. `--engine /path/to/packaged/PumaDB.dll`
loads a candidate only in the frozen archive. It never overwrites workspace
assemblies. Reports refuse to overwrite prior evidence and verify source,
native and frozen-assembly hashes before completion. `python3 tools/report-m13.py`
regenerates this checkpoint's report from the retained manifests. Full sweeps,
fault tests and richer diagnostics are still required for engine changes.
"""
    (ROOT / "docs/performance/performance-m13.md").write_text(text)
    print("Wrote M13 performance summary and report.")


if __name__ == "__main__":
    main()
