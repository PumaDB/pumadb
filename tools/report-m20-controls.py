#!/usr/bin/env python3
"""Reconcile closely paired engine controls, retaining every time/ratio flag."""
import argparse
import hashlib
import importlib.util
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location("engine_report", ROOT / "tools/report-m15-baseline.py")
engine_report = importlib.util.module_from_spec(spec); spec.loader.exec_module(engine_report)


def main():
    parser = argparse.ArgumentParser(description=__doc__); parser.add_argument("prefix")
    args = parser.parse_args()
    manifest = ROOT / f"benchmarks/results/{args.prefix}-manifest.json"
    proof = json.loads(manifest.read_text()); assert proof.get("completedUtc")
    data = {}
    for run in proof["runs"]:
        for output in run["reports"]:
            path = ROOT / output["path"].replace("\\", "/")
            assert hashlib.sha256(path.read_bytes()).hexdigest() == output["sha256"]
            for row in json.loads(path.read_text())["measurements"]:
                key = (output["family"], *engine_report.identity(row))
                observations = data.setdefault(key, {})
                assert (run["role"], run["repeat"]) not in observations
                observations[run["role"], run["repeat"]] = row
    rows = []
    for key, observations in data.items():
        assert set(observations) == {(role, repeat) for role in ("baseline", "current") for repeat in (1,2)}
        row = dict(identity=key, scenario=engine_report.label(observations["current",1]))
        for role in ("baseline", "current"):
            samples = [observations[role, n] for n in (1,2)]
            row[role + "Ms"] = [s["managed"]["elapsedMs"] for s in samples]
            row[role + "Ratio"] = [s["slowdown"] for s in samples]
            row[role + "Bytes"] = [engine_report.allocation(s) for s in samples]
        for name, field in (("timeChangePercent", "Ms"), ("ratioChangePercent", "Ratio")):
            row[name] = [100*(a/b-1) for a,b in zip(row["current"+field],row["baseline"+field])]
        for threshold in (5,10,30):
            row[f"repeated{threshold}PercentFlag"] = min(row["timeChangePercent"]) > threshold or min(row["ratioChangePercent"]) > threshold
        rows.append(row)
    result = dict(manifest=str(manifest.relative_to(ROOT)),manifestSha256=hashlib.sha256(manifest.read_bytes()).hexdigest(),
                  baselineEngineSha256=proof["provenance"]["baseline"]["engineSha256"], currentEngineSha256=proof["provenance"]["current"]["engineSha256"],
                  scenarioCount=len(rows), rows=rows)
    (ROOT / f"benchmarks/results/{args.prefix}-review.json").write_text(json.dumps(result,indent=2)+"\n")
    print(json.dumps(dict(scenarios=len(rows),flags=[r for r in rows if r["repeated5PercentFlag"]]),indent=2))


if __name__ == "__main__": main()
