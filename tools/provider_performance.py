#!/usr/bin/env python3
"""Run isolated provider/direct/reference observations and report both denominators."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import subprocess
from datetime import datetime, timezone

ROOT = Path(__file__).resolve().parents[1]
BENCH = ROOT / "benchmarks/PumaDB.ProviderBench/bin/Release/net10.0/PumaDB.ProviderBench.dll"
SCENARIOS = ROOT / "tests/PumaDB.Data.Sqlite.Tests/Reference/benchmark-scenarios.json"


def run(prefix, tiered, steady, features=False, async_only=False, matched=None, bench=None):
    bench = Path(bench).resolve() if bench else BENCH
    outputs = [ROOT / f"benchmarks/results/{prefix}-{engine}-{observation}.json"
               for observation in (1, 2) for engine in ("reference", "provider", "direct")]
    if any(path.exists() for path in outputs):
        raise RuntimeError("Preserve existing observations; choose a fresh prefix")
    manifest = ROOT / f"benchmarks/results/{prefix}-run.json"
    if manifest.exists():
        raise RuntimeError("Preserve the existing run manifest")
    files = [p for p in bench.parent.rglob("*") if p.is_file()]
    if bench == BENCH:
        files += [p for p in (ROOT / "src/PumaDB.Data.Sqlite").rglob("*.cs") if not {"bin", "obj"}.intersection(p.parts)]
    if matched:
        matched = str(Path(matched).resolve())
        files.append(Path(matched))
    files += [ROOT / "benchmarks/PumaDB.ProviderBench/Program.cs", ROOT / "benchmarks/PumaDB.ProviderBench/FeatureWorkloads.cs", ROOT / "benchmarks/PumaDB.ProviderBench/ConsumerWorkloads.cs", SCENARIOS, Path(__file__)]
    digests = {str(p.relative_to(ROOT)): hashlib.sha256(p.read_bytes()).hexdigest() for p in files}
    proof = dict(startedUtc=datetime.now(timezone.utc).isoformat(), inputs=digests, defaultRuntime=tiered, steady=steady, features=features, asyncOnly=async_only, matchedNative=matched, executable=str(bench.relative_to(ROOT)), runs=[])
    manifest.write_text(json.dumps(proof, indent=2) + "\n")
    env = dict(os.environ)
    if tiered:
        env.pop("DOTNET_TieredCompilation", None)
    else:
        env["DOTNET_TieredCompilation"] = "0"
    if matched:
        env["PUMADB_PROVIDER_MATCHED_SQLITE"] = matched
    else:
        env.pop("PUMADB_PROVIDER_MATCHED_SQLITE", None)
    for observation, order in enumerate([("reference", "provider", "direct"), ("direct", "provider", "reference")], 1):
        for engine in order:
            output = ROOT / f"benchmarks/results/{prefix}-{engine}-{observation}.json"
            # Sequential, fresh processes: never overlap a benchmark with another run.
            subprocess.run(["dotnet", str(bench), engine, str(output), *(["--steady"] if steady else []), *(["--features"] if features else []), *(["--async-only"] if async_only else [])], cwd=ROOT, env=env, check=True)
            proof["runs"].append(dict(engine=engine, observation=observation, path=str(output.relative_to(ROOT)), sha256=hashlib.sha256(output.read_bytes()).hexdigest()))
            manifest.write_text(json.dumps(proof, indent=2) + "\n")
    for path, digest in digests.items():
        if hashlib.sha256((ROOT / path).read_bytes()).hexdigest() != digest:
            raise RuntimeError("Input changed during measurement: " + path)
    proof["completedUtc"] = datetime.now(timezone.utc).isoformat()
    manifest.write_text(json.dumps(proof, indent=2) + "\n")


def report(prefix):
    reports, input_hashes = {}, {}
    for engine in ("reference", "provider", "direct"):
        reports[engine] = []
        for observation in (1, 2):
            path = ROOT / f"benchmarks/results/{prefix}-{engine}-{observation}.json"
            content = path.read_bytes()
            input_hashes[str(path.relative_to(ROOT))] = hashlib.sha256(content).hexdigest()
            reports[engine].append(json.loads(content))
    tables = {engine: [{row["Scenario"]: row for row in run["Results"]} for run in observations] for engine, observations in reports.items()}
    expected = set(tables["provider"][0])
    assert expected == set(tables["provider"][1]) == set(tables["reference"][0]) == set(tables["reference"][1])
    catalog = json.loads(SCENARIOS.read_text())
    assert expected in (set(catalog["original39"][:13]), set(catalog["original39"] + catalog["consumers"]), set(catalog["asyncOnly"])), expected
    for observations in reports.values():
        for run in observations:
            assert len(run["Results"]) == len({row["Scenario"] for row in run["Results"]}), "Duplicate scenario identity"
    rows = []
    for scenario in tables["provider"][0]:
        row = {"scenario": scenario}
        for engine in tables:
            row[engine + "Ns"] = [r[scenario]["Nanoseconds"] for r in tables[engine]] if scenario in tables[engine][0] else None
            row[engine + "Bytes"] = [r[scenario]["AllocatedBytes"] for r in tables[engine]] if scenario in tables[engine][0] else None
            row[engine + "Diagnostics"] = [{key: r[scenario].get(key) for key in ("Samples", "AllocationSamples", "GcCollections", "RetainedManagedBytes", "HandlesBefore", "HandlesAfter", "Checksum")}
                                           for r in tables[engine]] if scenario in tables[engine][0] else None
        row["providerVsMicrosoft"] = [p / n for p, n in zip(row["providerNs"], row["referenceNs"])]
        row["providerVsDirect"] = [p / n for p, n in zip(row["providerNs"], row["directNs"])] if row["directNs"] else None
        rows.append(row)
    result = {"population": f"{len(rows)} separate ADO.NET provider fixtures; does not replace the original 448", "inputs": input_hashes,
              "firstOpenAndSelectMilliseconds": {engine: [r["FirstOpenAndSelectMilliseconds"] for r in observations] for engine, observations in reports.items()},
              "rows": rows}
    output = ROOT / f"benchmarks/results/{prefix}-comparison.json"
    output.write_text(json.dumps(result, indent=2) + "\n")
    print("| Scenario | Provider / Microsoft | Provider / direct | Provider ns/op | Provider B/op |")
    print("|---|---:|---:|---:|---:|")
    for row in rows:
        pair = lambda values: " / ".join(f"{v:.3f}" for v in values) if values else "n/a"
        print(f"| {row['scenario']} | {pair(row['providerVsMicrosoft'])} | {pair(row['providerVsDirect'])} | {pair(row['providerNs'])} | {pair(row['providerBytes'])} |")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=["run", "report"])
    parser.add_argument("prefix")
    parser.add_argument("--default-runtime", action="store_true")
    parser.add_argument("--steady", action="store_true")
    parser.add_argument("--features", action="store_true")
    parser.add_argument("--async-only", action="store_true")
    parser.add_argument("--matched-native", type=Path)
    parser.add_argument("--bench", type=Path)
    args = parser.parse_args()
    if args.action == "run":
        run(args.prefix, args.default_runtime, args.steady, args.features, args.async_only, args.matched_native, args.bench)
    report(args.prefix)
