#!/usr/bin/env python3
"""Validate M14 source, test, package, sync-performance and basic async evidence."""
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


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--sync-prefix", default="m14-sync-final")
    parser.add_argument("--watchlist", default="m14-sync-after-r2")
    parser.add_argument("--async-prefix", default="m14-async-basic")
    parser.add_argument("--debug-tests", default="artifacts/testing/m14-debug-final")
    parser.add_argument("--release-tests", default="artifacts/testing/m14-release-r3")
    parser.add_argument("--debug-async-tests", default="artifacts/testing/m14-async-qualified-debug-r2")
    parser.add_argument("--release-async-tests", default="artifacts/testing/m14-async-qualified-release-r2")
    parser.add_argument("--package", default="artifacts/release/m14-final-r2")
    args = parser.parse_args()
    output = ROOT / "docs/testing/results/m14"
    output.mkdir(parents=True, exist_ok=True)
    core_hash = sha(ROOT / "src/PumaDB/bin/Release/net10.0/PumaDB.dll")
    async_hash = sha(ROOT / "src/PumaDB.Async/bin/Release/net10.0/PumaDB.Async.dll")
    sync = read(f"benchmarks/results/{args.sync_prefix}-summary.json")
    watchlist = read(f"benchmarks/results/{args.watchlist}-manifest.json")
    basic = [read(f"benchmarks/results/{args.async_prefix}-{i}.json") for i in (1, 2)]
    package = read(args.package + "/validation.json")
    assert sync["scenarioCount"] == 448 and sync["engineSha256"] == core_hash
    assert watchlist["complete"] and watchlist["scenarioCount"] == 28 and watchlist["engineSha256"] == core_hash
    assert not watchlist["comparison"]["repeatedCandidates"], "Dispose of repeated sync regressions before declaring qualification complete"
    assert package["complete"] and package["assemblies"] == {"PumaDB": core_hash, "PumaDB.Async": async_hash}
    for run in basic:
        assert run["engineSha256"] == core_hash and run["asyncSha256"] == async_hash
        assert run["responsiveness"]["forcedSuspension"]
        assert len(run["measurements"]) == 8
    assert [r["name"] for r in basic[0]["measurements"]] == [r["name"] for r in basic[1]["measurements"]]
    ns = {"t": "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"}
    tests = []
    for configuration, folder in (("Debug", args.debug_tests), ("Release", args.release_tests)):
        found = []
        async_folder = args.debug_async_tests if configuration == "Debug" else args.release_async_tests
        paths = [(p, False) for p in sorted((ROOT / folder).glob("*.trx"))]
        paths += [(p, True) for p in sorted((ROOT / async_folder).glob("*.trx"))]
        for path, replacement in paths:
            tree = ET.parse(path)
            counters = {key: int(value) for key, value in tree.find(".//t:ResultSummary/t:Counters", ns).attrib.items()}
            assert counters["failed"] == 0 and counters["passed"] > 0, path
            suite = Path(tree.find(".//t:TestDefinitions/t:UnitTest", ns).attrib["storage"]).name
            if suite.lower() == "pumadb.asynctests.dll" and not replacement:
                continue  # Final async-only changes were checked without repeating unrelated engine tests.
            assert not replacement or suite.lower() == "pumadb.asynctests.dll", path
            results = tree.findall(".//t:UnitTestResult", ns)
            outcomes = dict(Counter(result.attrib["outcome"] for result in results))
            assert set(outcomes) <= {"Passed", "NotExecuted"}, (path, outcomes)
            assert outcomes["Passed"] == counters["passed"]
            skipped = [result.attrib["testName"] for result in results if result.attrib["outcome"] == "NotExecuted"]
            assert len(results) == counters["total"]
            found.append(suite)
            archive = output / f"{configuration.lower()}-{suite}.trx.gz"
            archive.write_bytes(gzip.compress(path.read_bytes(), mtime=0))
            tests.append(dict(configuration=configuration, suite=suite, counters=counters, outcomes=outcomes, skippedTests=skipped,
                              original=path.relative_to(ROOT).as_posix(), sha256=sha(path),
                              archived=archive.relative_to(ROOT).as_posix(), archiveSha256=sha(archive)))
        assert len(found) == 4 and len(set(found)) == 4, found
    sources = {p.relative_to(ROOT).as_posix(): sha(p) for folder in ("src/PumaDB", "src/PumaDB.Async")
               for p in sorted((ROOT / folder).rglob("*")) if p.is_file() and p.suffix in (".cs", ".csproj", ".c", ".h")
               and not {"bin", "obj"}.intersection(p.parts)}
    report = dict(complete=True, generatedUtc=datetime.now(timezone.utc).isoformat(), platform=basic[0]["platform"],
                  architecture=basic[0]["architecture"], runtime=basic[0]["runtime"], engineSha256=core_hash,
                  asyncSha256=async_hash, productionSources=sources, tests=tests, package=package,
                  testEvidence="Full Debug/Release solution runs, with the async component replaced by its final focused reruns; core unchanged between those runs",
                  synchronousThresholdCounts=sync["thresholdCounts"], watchlistComparison=watchlist["comparison"],
                  scope="Local macOS; synchronous 448-case native inventory and 28-case before/after gate; eight basic async/sync cases")
    (output / "validation.json").write_text(json.dumps(report, indent=2) + "\n")
    (output / "package-validation.json").write_text(json.dumps(package, indent=2) + "\n")
    scenario_report = ROOT / f"docs/performance/performance-{args.sync_prefix}-scenarios.md"
    heading, body = scenario_report.read_text().split("\n", 1)
    scenario_report.write_text("# M14: complete synchronous slowdown inventory\n" + body)
    counts = sync["thresholdCounts"]
    lines = ["# M14 performance: synchronous regression gates and basic async verification", "",
             "The established 448 native comparison identities remain **synchronous-only**. The separate async library has a smaller eight-case check, as requested. All new measurements are local macOS; Windows/Linux figures have not been rerun for M14.", "",
             "## Synchronous inventory", "", "Counts are cumulative: both independent, unrounded ratios must be strictly below the threshold. Slowdown is managed elapsed / pinned native SQLite elapsed.", "",
             "| Scenarios | <1× | <1.2× | <1.6× | <2× | <5× |", "| ---: | ---: | ---: | ---: | ---: | ---: |",
             "| 448 | " + " | ".join(str(counts[f"below{x:.1f}x"]) for x in (1, 1.2, 1.6, 2, 5)) + " |", "",
             f"[Every scenario and its comparison caveat](performance-{args.sync_prefix}-scenarios.md), [machine-readable inventory](../../benchmarks/results/{args.sync_prefix}-summary.json), [frozen provenance](../../benchmarks/results/{args.sync_prefix}-manifest.json). These are current measurements, not a claim that all scenarios meet the engine's <1.2× goal.", "",
             "## Synchronous before/after watchlist", "",
             "The 28-case gate uses the original frozen harness bytes, the same native reference/runtime policy, and a fresh pre-change engine baseline. It covers common point reads, writes, indexed writes, scans, aggregation, sorting, joins, FTS and RTREE. No scenario increased its native-normalized ratio by more than 10% in both runs. Raw managed times and dispersion remain in the reports.", "",
             "| Family / scenario | Native slowdown, run 1 / 2 | Managed time after / before, run 1 / 2 |", "| --- | ---: | ---: |"]
    before = read("benchmarks/results/m14-sync-before-manifest.json")
    anchors = {(r["family"], r["identity"], r["repeat"]): r for r in before["measurements"]}
    grouped = {}
    for row in watchlist["measurements"]:
        grouped.setdefault((row["family"], row["identity"]), {})[row["repeat"]] = row
    for (family, identity), values in grouped.items():
        ratios = " / ".join(f"{values[i]['slowdown']:.3f}×" for i in (1, 2))
        changes = " / ".join(f"{values[i]['managedMs']/anchors[(family, identity, i)]['managedMs']:.3f}×" for i in (1, 2))
        lines.append(f"| {family} / {identity.strip('/').replace('//','/')} | {ratios} | {changes} |")
    lines += ["", f"[Accepted watchlist comparison](../../benchmarks/results/{args.watchlist}-manifest.json). The earlier `m14-sync-after-r1` run retained valid raw timings but its comparison was rejected because rebuilding changed the harness hash. It is not used as the regression gate.", "",
              "## Basic async verification", "",
              "These ratios compare the async facade with the same managed synchronous workload, **not native SQLite**. Two warmups and seven alternating paired rounds are retained in each of two processes. Cached reads use prepared statements and owned result consumption; scans include result ownership; WAL writes include a PASSIVE checkpoint. BLOB reads use leased Memory. Async row/snapshot ownership and scheduling allocations remain included.", "",
              "| Workload | Async / sync, run 1 / 2 | Async p95 µs, run 1 / 2 | Async allocated B/op, run 1 / 2 |", "| --- | ---: | ---: | ---: |"]
    for first, second in zip(basic[0]["measurements"], basic[1]["measurements"]):
        ratios = f"{first['asyncOverSync']:.3f}× / {second['asyncOverSync']:.3f}×"
        latency = " / ".join(f"{statistics.median(s['P95Us'] for s in row['asyncSamples']):.2f}" for row in (first, second))
        allocations = " / ".join(f"{statistics.median(s['AllocatedBytesPerOperation'] for s in row['asyncSamples']):.0f}" for row in (first, second))
        lines.append(f"| {first['name']} | {ratios} | {latency} | {allocations} |")
    point = [run["measurements"][0] for run in basic]
    point_sync = " / ".join(f"{statistics.median(s['ElapsedMs'] for s in row['sync']) * 1000 / row['operations']:.3f} µs" for row in point)
    point_async = " / ".join(f"{statistics.median(s['ElapsedMs'] for s in row['asyncSamples']) * 1000 / row['operations']:.3f} µs" for row in point)
    lines += ["", f"The single cached lookup takes {point_sync} synchronously and {point_async} asynchronously (median batch elapsed / operations). Its 20–22× ratio reflects dispatch around a sub-microsecond operation. Batched lookup amortizes that dispatch but remains above the earlier 1.2× tuning target. Streaming retains a bounded snapshot and makes multiple worker handoffs, accounting for costs absent from one materialized query. BLOB results here are warm memory copies, not disk-latency measurements.", "",
              "Allocation figures include the underlying engine and result ownership; they are not all scheduler allocations. Both sync and async raw allocation samples are retained. CPU aggregation near 1× is not evidence of an engine speedup.", "",
              "The deterministic blocked-callback probe returned an incomplete operation in both runs. Invocation returned in " +
              " / ".join(f"{run['responsiveness']['invocationUs']:.2f} µs" for run in basic) +
              ". The worker remained blocked until released. This demonstrates caller responsiveness, not nonblocking storage or a cancellation deadline. Storage-call drain behavior is tested separately with a gated VFS.", "",
              "Small operations pay scheduling, snapshot, ownership and allocation costs. Batch requests amortize dispatch. Future async optimization targets are request/result pooling, reducing snapshot allocation, retaining parsed script preflight, and reducing per-row admission bookkeeping inside batches. These are tuning targets; the synchronous API remains the performance path for callers that do not need offloading.", "",
              f"[Async run 1](../../benchmarks/results/{args.async_prefix}-1.json), [run 2](../../benchmarks/results/{args.async_prefix}-2.json), [harness](../../benchmarks/PumaDB.AsyncBench/Program.cs). p95/p99 are per-operation observations on this host, with small sample counts for the larger workloads. The feasibility-only <1.2× batch and scheduler-allocation budgets are retained as future targets; this smaller delivery check does not claim those earlier exhaustive async budgets are met.", "",
              "## Reproduction", "", "```sh", "dotnet build PumaDB.slnx -c Release --disable-build-servers -m:1",
              f"python3 tools/run-m15-baseline.py --prefix {args.sync_prefix} --archive artifacts/performance/{args.sync_prefix}",
              f"python3 tools/report-m15-baseline.py --prefix {args.sync_prefix}",
              f"DOTNET_TieredCompilation=0 dotnet benchmarks/PumaDB.AsyncBench/bin/Release/net10.0/PumaDB.AsyncBench.dll benchmarks/results/{args.async_prefix}-1.json",
              f"DOTNET_TieredCompilation=0 dotnet benchmarks/PumaDB.AsyncBench/bin/Release/net10.0/PumaDB.AsyncBench.dll benchmarks/results/{args.async_prefix}-2.json",
              "python3 tools/report-m14.py", "```", "", "Use fresh output names when rerunning; preserve prior evidence. The watchlist's retained commands and binary/source hashes are in its manifest. Test/build processes were stopped before timing.", "",
              f"Release core SHA-256: `{core_hash}`. Async SHA-256: `{async_hash}`.", "",
              "[Functional, fault/recovery and package qualification](../testing/m14-async.md)."]
    (ROOT / "docs/performance/performance-m14.md").write_text("\n".join(lines) + "\n")
    print(json.dumps(dict(complete=True, tests=[dict(configuration=t["configuration"], suite=t["suite"], passed=t["counters"]["passed"], skipped=len(t["skippedTests"])) for t in tests], thresholds=counts), indent=2))


if __name__ == "__main__":
    main()
