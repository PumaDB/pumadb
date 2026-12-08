#!/usr/bin/env python3
"""Compare frozen providers, or engine changes behind an identical provider/driver."""
import argparse
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import subprocess

ROOT = Path(__file__).resolve().parents[1]


def sha(path): return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--before", type=Path, required=True)
    parser.add_argument("--after", type=Path, required=True)
    parser.add_argument("--prefix", required=True)
    parser.add_argument("--default-runtime", action="store_true")
    parser.add_argument("--features", action="store_true")
    parser.add_argument("--engine-comparison", action="store_true",
                        help="Compare engine changes; require every other frozen provider/native/driver file to be identical.")
    args = parser.parse_args()
    directories = {"before": args.before.resolve(), "after": args.after.resolve()}
    shared = ("PumaDB.ProviderBench.dll",) if args.engine_comparison else ("PumaDB.ProviderBench.dll", "PumaDB.dll")
    for name in shared:
        assert sha(directories["before"] / name) == sha(directories["after"] / name), name
    if args.engine_comparison:
        unchanged = {str(p.relative_to(directories["before"])) for p in directories["before"].rglob("*")
                     if p.is_file() and p.name not in ("PumaDB.dll", "PumaDB.pdb")}
        assert unchanged == {str(p.relative_to(directories["after"])) for p in directories["after"].rglob("*")
                             if p.is_file() and p.name not in ("PumaDB.dll", "PumaDB.pdb")}
        for name in unchanged:
            assert sha(directories["before"] / name) == sha(directories["after"] / name), name
    inputs = {str(p.relative_to(ROOT)): sha(p) for folder in directories.values() for p in folder.rglob("*") if p.is_file()}
    report = dict(complete=False, startedUtc=datetime.now(timezone.utc).isoformat(),
                  defaultRuntime=args.default_runtime, features=args.features, inputs=inputs, runs=[])
    if args.engine_comparison: report['engineComparison'] = True
    manifest = ROOT / f"benchmarks/results/{args.prefix}-manifest.json"
    assert not manifest.exists()
    def save(): manifest.write_text(json.dumps(report, indent=2) + "\n")
    save()
    env = dict(os.environ); env.pop("PUMADB_PROVIDER_MATCHED_SQLITE", None)
    if args.default_runtime: env.pop("DOTNET_TieredCompilation", None)
    else: env["DOTNET_TieredCompilation"] = "0"
    observations = {}
    for repeat, order in enumerate((("before", "after"), ("after", "before")), 1):
        for candidate in order:
            # Native observations bracket the managed candidate in opposite orders.
            for engine in (("reference", "provider") if repeat == 1 else ("provider", "reference")):
                output = ROOT / f"benchmarks/results/{args.prefix}-{candidate}-{engine}-{repeat}.json"
                assert not output.exists()
                command = ["dotnet", str(directories[candidate] / "PumaDB.ProviderBench.dll"), engine, str(output),
                           *(["--steady"] if args.default_runtime else []), *(["--features"] if args.features else [])]
                subprocess.run(command, cwd=ROOT, env=env, check=True)
                run = json.loads(output.read_text())
                observations[candidate, engine, repeat] = {r["Scenario"]: r for r in run["Results"]}
                report["runs"].append(dict(candidate=candidate, engine=engine, repeat=repeat, path=str(output.relative_to(ROOT)), sha256=sha(output)))
                save()
    scenarios = set(observations["before", "provider", 1])
    assert all(set(rows) == scenarios for rows in observations.values())
    rows = []
    for scenario in sorted(scenarios):
        row = dict(scenario=scenario)
        for candidate in directories:
            row[candidate + "Ns"] = [observations[candidate, "provider", n][scenario]["Nanoseconds"] for n in (1, 2)]
            row[candidate + "Bytes"] = [observations[candidate, "provider", n][scenario]["AllocatedBytes"] for n in (1, 2)]
            row[candidate + "Ratio"] = [observations[candidate, "provider", n][scenario]["Nanoseconds"] /
                                        observations[candidate, "reference", n][scenario]["Nanoseconds"] for n in (1, 2)]
        for name, before, after in (("timeChange", "beforeNs", "afterNs"), ("ratioChange", "beforeRatio", "afterRatio")):
            row[name] = [a / b - 1 for a, b in zip(row[after], row[before])]
        row["repeated5PercentFlag"] = min(row["timeChange"]) > .05 or min(row["ratioChange"]) > .05
        rows.append(row)
    for name, digest in inputs.items(): assert sha(ROOT / name) == digest, name
    report.update(complete=True, completedUtc=datetime.now(timezone.utc).isoformat(), rows=rows)
    save()
    print(json.dumps({"scenarios":len(rows), "flags":[r for r in rows if r["repeated5PercentFlag"]]}, indent=2))


if __name__ == "__main__": main()
