#!/usr/bin/env python3
"""Qualify the macOS async-only optimization without relabelling retained sync evidence."""
import argparse
from collections import Counter
from datetime import datetime, timezone
import gzip
import hashlib
import json
from pathlib import Path
import statistics
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def read(path):
    return json.loads((ROOT / path).read_text())


def evidence(path):
    return dict(path=path, sha256=sha(ROOT / path))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--prefix", default="m14-async-opt-c3")
    parser.add_argument("--watchlist", default="m14-async-opt-sync")
    parser.add_argument("--package", default="artifacts/release/m14-async-opt-final")
    args = parser.parse_args()
    output = ROOT / "docs/testing/results/m14-async-optimization"
    output.mkdir(parents=True, exist_ok=True)
    manifest_path = f"benchmarks/results/{args.prefix}-manifest.json"
    measured = read(manifest_path)
    initial = read("docs/testing/results/m14/validation.json")
    inventory = read("benchmarks/results/m14-sync-final-summary.json")
    watchlist_path = f"benchmarks/results/{args.watchlist}-manifest.json"
    watchlist = read(watchlist_path)
    package = read(args.package + "/validation.json")
    core_hash = sha(ROOT / "src/PumaDB/bin/Release/net10.0/PumaDB.dll")
    async_hash = sha(ROOT / "src/PumaDB.Async/bin/Release/net10.0/PumaDB.Async.dll")
    assert measured["complete"] and measured["afterAsyncSha256"] == async_hash
    assert measured["beforeAsyncSha256"] == initial["asyncSha256"]
    assert measured["engineSha256"] == initial["engineSha256"] == inventory["engineSha256"] == core_hash
    current_sources = {p.relative_to(ROOT).as_posix(): sha(p) for folder in ("src/PumaDB", "src/PumaDB.Async")
                       for p in (ROOT / folder).rglob("*") if p.is_file() and p.suffix in (".cs", ".csproj", ".c", ".h")
                       and not {"bin", "obj"}.intersection(p.parts)}
    assert current_sources == measured["productionSources"], "Production changed after timing"
    core_sources = lambda sources: {k: v for k, v in sources.items() if k.startswith("src/PumaDB/")}
    assert core_sources(current_sources) == core_sources(initial["productionSources"])
    assert inventory["scenarioCount"] == 448
    assert watchlist["complete"] and watchlist["scenarioCount"] == 28 and watchlist["engineSha256"] == core_hash
    control_path = "benchmarks/results/m14-async-opt-sync-sql-control-manifest.json"
    control = read(control_path)
    assert control["complete"] and control["engineSha256"] == core_hash
    assert control["historicalWatchlist"] == evidence(watchlist_path)
    assert control["identicalArchiveFiles"] == watchlist["archiveFiles"]
    prior_watchlist = read(watchlist["comparison"]["anchor"])
    assert prior_watchlist["archiveFiles"] == watchlist["archiveFiles"]
    assert all(flag["family"] == "sql" for flag in watchlist["comparison"]["repeatedCandidates"])
    assert not any(c["repeatedTimeRegression"] or c["repeatedRatioRegression"] for c in control["comparisons"])
    for run in control["runs"]:
        assert sha(ROOT / run["path"]) == run["sha256"]
        data = read(run["path"])
        assert data["managedAssemblySha256"] == core_hash
        assert "four full warmups" in data["method"]["timing"]
    assert not any(c["repeatedTimeRegression"] or c["repeatedRatioRegression"] for c in measured["comparisons"])
    assert package["complete"] and package["assemblies"] == {"PumaDB": core_hash, "PumaDB.Async": async_hash}
    runs = {}
    for run in measured["runs"]:
        assert sha(ROOT / run["path"]) == run["sha256"]
        data = read(run["path"])
        assert data["engineSha256"] == core_hash and data["benchmarkSha256"] == measured["harnessSha256"]
        assert data["asyncSha256"] == measured[run["side"] + "AsyncSha256"]
        assert data["responsiveness"]["forcedSuspension"]
        assert len(data["measurements"]) == 8
        runs[run["side"], run["repeat"]] = data
    assert len(runs) == 4

    ns = {"t": "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"}
    tests = []
    paths = [
        ("Debug", "Async", 72, "artifacts/testing/m14-async-opt-debug/async-opt-debug.trx"),
        ("Release", "Async", 72, "artifacts/testing/m14-async-opt-c3-r2/async-opt-c3-r2.trx"),
        ("Debug", "Samples", 99, "artifacts/testing/m14-async-opt-samples-debug/samples-opt-debug.trx"),
        ("Release", "Samples", 99, "artifacts/testing/m14-async-opt-samples-release/samples-opt-release.trx"),
    ]
    for configuration, suite, expected, name in paths:
        path = ROOT / name
        tree = ET.parse(path)
        outcomes = dict(Counter(r.attrib["outcome"] for r in tree.findall(".//t:UnitTestResult", ns)))
        assert outcomes == {"Passed": expected}, (name, outcomes)
        archive = output / f"{configuration.lower()}-{suite.lower()}.trx.gz"
        archive.write_bytes(gzip.compress(path.read_bytes(), mtime=0))
        tests.append(dict(configuration=configuration, suite=suite, outcomes=outcomes,
                          original=evidence(name), archived=evidence(archive.relative_to(ROOT).as_posix())))
    retained_tests = [t for t in initial["tests"] if t["suite"].lower() in ("pumadb.tests.dll", "pumadb.sqliteparitytests.dll")]
    for test in retained_tests:
        assert sha(ROOT / test["archived"]) == test["archiveSha256"]
    dispatch = []
    for label, name in (("C1 before worker reuse", "artifacts/testing/m14-async-dispatch-before/dispatch-before.trx"),
                        ("Final Release", "artifacts/testing/m14-async-opt-c3-r2/async-opt-c3-r2.trx")):
        tree = ET.parse(ROOT / name)
        probes = [json.loads(line.removeprefix("Dispatch probe: ")) for node in tree.findall(".//t:StdOut", ns)
                  for line in (node.text or "").splitlines() if line.startswith("Dispatch probe: ")]
        assert probes and all(p == probes[0] for p in probes)
        archive = output / ("dispatch-before.trx.gz" if label.startswith("C1") else "release-async.trx.gz")
        archive.write_bytes(gzip.compress((ROOT / name).read_bytes(), mtime=0))
        dispatch.append(dict(label=label, observation=probes[0], original=evidence(name),
                             archived=evidence(archive.relative_to(ROOT).as_posix())))
    report = dict(complete=True, generatedUtc=datetime.now(timezone.utc).isoformat(),
                  scope="Local macOS async-only optimization; fresh async/sample tests, eight paired async cases and 28 sync cases. Full 448 inventory and unchanged core/parity suites retained from M14.",
                  engineSha256=core_hash, asyncSha256=async_hash, productionSources=current_sources,
                  unchangedCoreSourceCount=len(core_sources(current_sources)), tests=tests, retainedTests=retained_tests,
                  dispatchProbe=dispatch,
                  initialQualification=evidence("docs/testing/results/m14/validation.json"),
                  asyncPerformance=evidence(manifest_path), synchronousWatchlist=evidence(watchlist_path),
                  synchronousControl=evidence(control_path),
                  synchronousDisposition="Historical point-read ratio flag retained. Identical core/harness/runtime archive bytes; focused AB/BA identical-binary control has no repeated >10% time or ratio regression. Timing drift is not attributed to an async implementation effect.",
                  synchronousControlMethodNote="The control manifest's original method prose said three warmups; the actual harness and all four raw reports record four. The runner description is corrected; raw evidence is preserved.",
                  retainedSynchronousInventory=evidence("benchmarks/results/m14-sync-final-summary.json"),
                  synchronousThresholdCounts=inventory["thresholdCounts"], package=package)
    (output / "validation.json").write_text(json.dumps(report, indent=2) + "\n")
    (output / "package-validation.json").write_text(json.dumps(package, indent=2) + "\n")

    lines = ["# M14: macOS async performance follow-up", "",
        "This follow-up optimizes only `PumaDB.Async`. The core engine's source and Release assembly are identical to the initial M14 qualification. Windows/Linux async qualification remains open.", "",
        "## Changes and source comparison", "",
        "SQLite's [`sqlite3_step`](../../vendor/sqlite/source/src/vdbeapi.c) retains the connection mutex, schema-retry and VM completion rules. [`sqlite3_exec`](../../vendor/sqlite/source/src/legacy.c) prepares and executes each statement in sequence. The facade still delegates to PumaDB's corresponding prepare/step/reset paths; it adds caller offloading, logical ownership, owned results and diagnostics. No VM, WAL, VFS, native I/O or durability behavior changed.", "",
        "- Reuse immutable operation snapshots and transaction maps when their contents are unchanged. Avoid empty publication wrappers; count owned row bytes directly instead of through LINQ.",
        "- Prefer the most recently idle worker. A 128-request probe previously changed worker on all 127 transitions; the optimized probe changed zero times. This demonstrates worker reuse, not CPU affinity or a guarantee of thread identity. Ready requests remain FIFO, workers sleep on events, and another connection progresses while one worker is blocked.",
        "- Reserve once for a complete prepared batch, with cancellation handled by the executing request. Streaming retains cancellation once per batch boundary, rather than per row. Native-style step/reset, schema reprepare, partial-commit diagnostics and paused execution aborts remain intact.",
        "- Copy prepared input arrays once after admission. Single-set execution avoids the nested batch arrays. A failed input copy now clears the statement's pending state so it remains reusable.",
        "- Cache one successful unscoped script preflight, keyed by exact SQL and limit revision, capped at 16 KiB of UTF-8 plus the retained immutable string. Reuse that encoding for execution. Actual preparation and authorizers still run each time. The full-script transaction check precedes effects; a later semantic compilation error still allows earlier statements to have committed.", "",
        "The [regression tests](../../tests/PumaDB.AsyncTests/AsyncOptimizationTests.cs) cover snapshot ownership across transaction/schema changes, byte backpressure and no prefetch, cancellation in a later stream batch, worker availability, partial batch commits, metadata reprepare, input-copy failure, limit changes and authorizers. Stream defaults remain 64 rows/64 KiB; no hidden transaction or additional prefetch was introduced.", "",
        "## Method and implementation checkpoints", "",
        "The exact frozen eight-case harness and core assembly are shared by old/new runs. Only the optional async DLL changes. Two process pairs execute in AB/BA order; each process uses two warmups and seven alternating sync/async rounds with tiering disabled. No tests or builds run during timing. Rows are checked, WAL writes include a PASSIVE checkpoint, and allocation plus p50/p95/p99 samples are retained. Async ratios below use the same managed synchronous operation as denominator, not native SQLite.", "",
        "| Checkpoint | Comparison | Measured observations |",
        "| --- | --- | --- |",
        "| [C1](../../benchmarks/results/m14-async-opt-c1-manifest.json) | Initial implementation → snapshots/row bookkeeping | Materialized and streamed scans about 9–10% faster |",
        "| [C2](../../benchmarks/results/m14-async-opt-c2-manifest.json) | C1 → idle-worker reuse | Single reads 12–23% faster; warm BLOB reads 7–17% faster |",
        f"| [C3](../../{manifest_path}) | Initial implementation → all retained changes | Final paired results below; includes batch/input/preflight changes |", "",
        "Checkpoint results have different anchors; their percentages must not be added. C3 reruns the original implementation immediately alongside the final implementation. Neither raw elapsed time nor the async/sync ratio increased by more than 10% in both C3 pairs.", "",
        "## Final eight-case results", "",
        "Each cell lists run 1 / run 2. Time change is final async elapsed divided by original async elapsed minus one; negative values are improvements. Ratios can move differently because the synchronous control also has timing variation.", "",
        "| Scenario | Before async/sync | After async/sync | Async elapsed change | Final async µs/op |",
        "| --- | ---: | ---: | ---: | ---: |"]
    for row in measured["comparisons"]:
        observations = row["observations"]
        pair = lambda key, form: " / ".join(format(o[key], form) for o in observations)
        lines.append(f"| {row['name']} | {pair('beforeRatio', '.3f')}× | {pair('afterRatio', '.3f')}× | {pair('asyncTimeChange', '+.1%')} | {pair('afterUs', '.3f')} |")
    lines += ["", "NORMAL commit/checkpoint elapsed increased 3.5% / 0.7%; CPU aggregation increased 2.0% / 0.1%. These small movements remain visible and are not labelled speedups. FULL commit/checkpoint improved 2.8% / 4.7%. This small warm local workload does not establish real-device I/O scaling or durable-write tail latency.", "",
        "| Scenario | Allocated B/op before | Allocated B/op after | Final async p95 µs | Final async p99 µs |",
        "| --- | ---: | ---: | ---: | ---: |"]
    for index, row in enumerate(measured["comparisons"]):
        before = " / ".join(f"{o['beforeAllocatedBytes']:.0f}" for o in row["observations"])
        after = " / ".join(f"{o['afterAllocatedBytes']:.0f}" for o in row["observations"])
        quantile = lambda field: " / ".join(f"{statistics.median(s[field] for s in runs['after', i]['measurements'][index]['asyncSamples']):.2f}" for i in (1, 2))
        lines.append(f"| {row['name']} | {before} | {after} | {quantile('P95Us')} | {quantile('P99Us')} |")
    responsiveness = " / ".join(f"{runs['after', i]['responsiveness']['invocationUs']:.2f}" for i in (1, 2))
    lines += ["", "Allocations include engine execution and result ownership. They are not scheduler-only allocations. Whole-process allocation measurement can include unrelated runtime work; the small CPU-case allocation movement is within that measurement's noise. p95/p99 here are medians of the seven per-round observations, with only 4–32 operations per round for the larger workloads; they are not production tail estimates.", "",
        f"The blocked-callback probe confirmed incomplete caller tasks in both final runs; invocation returned in {responsiveness} µs. Completion still waits for an executing callback or OS call to drain safely.", "",
        "## Synchronous protection", "",
        "The full 448-scenario inventory is retained from M14, not freshly rerun for these async-only changes. Identical production source and Release core bytes support that reuse. Counts are cumulative, requiring both unrounded runs strictly below each threshold:", "",
        "| Scenarios | <1× | <1.2× | <1.6× | <2× | <5× |", "| ---: | ---: | ---: | ---: | ---: | ---: |",
        "| 448 | " + " | ".join(str(inventory["thresholdCounts"][f"below{x:.1f}x"]) for x in (1, 1.2, 1.6, 2, 5)) + " |", "",
        f"A [fresh 28-case synchronous watchlist](../../{watchlist_path}) uses the same frozen harness/core and native SQLite reference as the accepted M14 gate. It covers point reads, ordinary/indexed writes, scans, aggregation, sorting, joins, FTS and RTREE. The [full retained inventory](performance-m14-sync-final-scenarios.md) keeps all original comparison caveats.", "",
        f"The historical point-lookup comparison flagged a 10.8% / 11.3% native-normalized increase: managed elapsed rose 6.2% / 5.9%, while native elapsed fell 4.1% / 4.9%. All frozen archive bytes are identical, so this cannot be attributed to an async code change. A [focused six-case SQL control](../../{control_path}) reran the two archive paths in AB/BA order with four warmups and seven alternating rounds. Point-lookup managed time changed +0.8% / −3.7%, and its normalized ratio changed +2.3% / +2.8%. No control case has a repeated >10% time or ratio increase. The historical flag is retained as timing drift, not erased or counted as an engine optimization. One FULL batch control had a 49.8% native-time outlier; its 0.757× ratio is not claimed as a speedup.", "",
        "| Common synchronous scenario | Slowdown vs native SQLite, run 1 / 2 |", "| --- | ---: |"]
    groups = {}
    for row in watchlist["measurements"]:
        groups.setdefault((row["family"], row["identity"]), {})[row["repeat"]] = row["slowdown"]
    for (family, identity), values in groups.items():
        if family in ("sql", "indexed-writes"):
            lines.append(f"| {identity.strip('/').replace('//', '/')} | {values[1]:.3f}× / {values[2]:.3f}× |")
    lines += ["", "## Qualification and remaining targets", "",
        "All 72 async tests and 99 sample tests pass in Debug and Release on macOS. Eight new optimization regressions are included. The 4,075 engine and 13,611 parity passes per configuration, with 203 existing non-executed cases, retain their original M14 evidence because the core is unchanged. This is composite qualification, not a new full-solution test run. Matching local preview packages pass an isolated package-only consumer; nothing is published. See the [validation manifest](../testing/results/m14-async-optimization/validation.json) and [package evidence](../testing/results/m14-async-optimization/package-validation.json).", "",
        "- Tiny cached requests still cost about 4.2–4.4 µs versus about 0.28 µs directly. Dispatch, task continuation and owned-result contracts dominate. Consider pooled request/completion objects only with explicit reuse/cancellation lifetime tests; they cannot remove the thread handoff itself.",
        "- The 128-read batch now meets 1.2× in both final runs. The synchronous denominator already owns copied values; the facade additionally creates row collections and diagnostics. Preserve coarse-grained requests and track this gate during future changes.",
        "- Streaming remains about 2.21×. It includes 64-row worker handoffs, per-row async enumeration, owned row arrays and a bounded retained batch; its synchronous control copies column values and immediately discards them. Investigate an explicit owned-batch consumption API or cheaper enumeration, retaining backpressure and cancellation. Do not silently increase the default batch to improve a fixture.",
        "- Warm 1 MiB BLOB copies remain about 1.69×: dispatch and memory/cache movement remain after worker reuse. Distinguish this from actual storage latency before prioritizing native I/O changes.",
        "- NORMAL/FULL writes include two requests per operation: execute and checkpoint. A carefully specified combined operation could amortize dispatch, but would need separate commit/checkpoint outcomes. The current API keeps both outcomes visible and unchanged durability ordering.",
        "- Preflight caches only one small script per connection and snapshots still allocate on real state changes. Measure alternating scripts, contention and cancellation-heavy workloads before extending caches or pooling. No broad async performance claim is inferred from these eight checks.", "",
        "## Reproduction and hashes", "", "```sh",
        "dotnet test tests/PumaDB.AsyncTests/PumaDB.AsyncTests.csproj -c Release",
        "python3 tools/run-m14-async-optimization.py --prefix m14-async-opt-new",
        "python3 tools/run-m13-performance.py --prefix m14-async-opt-sync-new --harness-archive artifacts/performance/m14-sync-after-r2 --engine src/PumaDB/bin/Release/net10.0/PumaDB.dll --compare benchmarks/results/m14-sync-after-r2-manifest.json",
        "python3 tools/package-m14.py --output artifacts/release/m14-async-opt-new", "```", "",
        "Build/test before timing and use fresh output paths. The async runner requires the retained frozen baseline under `artifacts/performance/m14-async-opt-before`; the synchronous runner requires its indicated archive. These local archives preserve the original executable bytes. The retained raw manifests record hashes, commands, source inventory and all individual results. `tools/report-m14-async-optimization.py` checks final measurements, unchanged core sources, package contents and test evidence before generating this report.", "",
        f"Core SHA-256: `{core_hash}`. Original async SHA-256: `{measured['beforeAsyncSha256']}`. Final async SHA-256: `{async_hash}`. Frozen harness SHA-256: `{measured['harnessSha256']}`."]
    (ROOT / "docs/performance/performance-m14-async-optimization.md").write_text("\n".join(lines) + "\n")
    print(json.dumps(dict(complete=True, unchangedCoreSources=report["unchangedCoreSourceCount"],
                         tests=[dict(configuration=t["configuration"], suite=t["suite"], outcomes=t["outcomes"]) for t in tests],
                         thresholdCounts=inventory["thresholdCounts"]), indent=2))


if __name__ == "__main__":
    main()
