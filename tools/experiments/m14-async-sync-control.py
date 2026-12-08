#!/usr/bin/env python3
"""Investigate the M14 async follow-up's historical SQL watchlist flag with identical binaries."""
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import subprocess

ROOT = Path(__file__).resolve().parents[2]
PREFIX = "m14-async-opt-sync-sql-control"


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    folders = {"before": ROOT / "artifacts/performance/m14-sync-after-r2",
               "after": ROOT / "artifacts/performance/m14-async-opt-sync"}
    historical_path = ROOT / "benchmarks/results/m14-async-opt-sync-manifest.json"
    historical = json.loads(historical_path.read_text())
    previous = json.loads((ROOT / historical["comparison"]["anchor"]).read_text())
    assert historical["complete"] and previous["complete"]
    assert historical["archiveFiles"] == previous["archiveFiles"], "Control requires identical binaries"
    for folder in folders.values():
        for name, digest in historical["archiveFiles"].items():
            assert sha(folder / name) == digest
    output = ROOT / f"benchmarks/results/{PREFIX}-manifest.json"
    assert not output.exists(), "Preserve the previous control evidence"
    report = dict(complete=False, startedUtc=datetime.now(timezone.utc).isoformat(),
                  engineSha256=historical["engineSha256"], harnessSha256=historical["harnessSha256"],
                  identicalArchiveFiles=historical["archiveFiles"], scriptSha256=sha(Path(__file__)),
                  historicalWatchlist=dict(path=historical_path.relative_to(ROOT).as_posix(), sha256=sha(historical_path)),
                  historicalFlags=historical["comparison"]["repeatedCandidates"],
                  method="Focused six-case SQL negative control. Identical frozen binaries in original/current archive paths, AB/BA order. Two processes each; existing four warmups and seven alternating native/managed pairs. No tests/builds during timing.", runs=[])
    def save():
        output.write_text(json.dumps(report, indent=2) + "\n")
    save()
    env = {k: v for k, v in os.environ.items() if not k.startswith(("PUMADB_", "DOTNET_Tiered"))}
    env.update(DOTNET_TieredCompilation="0", DOTNET_CLI_TELEMETRY_OPTOUT="1")
    results = {}
    for repeat in (1, 2):
        for side in (("before", "after") if repeat == 1 else ("after", "before")):
            path = ROOT / f"benchmarks/results/{PREFIX}-{side}-{repeat}.json"
            log = ROOT / f"artifacts/{PREFIX}-{side}-{repeat}.log"
            assert not path.exists() and not log.exists()
            command = ["dotnet", str(folders[side] / "PumaDB.SqlBench.dll"), str(path)]
            with log.open("x") as stream:
                subprocess.run(command, cwd=ROOT, env=env, stdout=stream, stderr=subprocess.STDOUT, check=True)
            data = json.loads(path.read_text())
            assert data["managedAssemblySha256"] == report["engineSha256"] and len(data["measurements"]) == 6
            results[side, repeat] = data["measurements"]
            report["runs"].append(dict(side=side, repeat=repeat, command=command,
                path=path.relative_to(ROOT).as_posix(), sha256=sha(path), logSha256=sha(log)))
            save()
            print(f"{side} {repeat}: six SQL cases validated", flush=True)
    comparisons = []
    for index in range(6):
        observations = []
        identities = set()
        for repeat in (1, 2):
            before, after = (results[side, repeat][index] for side in ("before", "after"))
            for row in (before, after):
                identities.add((row["workload"], row["durability"]))
                assert row.get("status", "measured") == "measured" and not row.get("error")
            observations.append(dict(repeat=repeat, beforeRatio=before["slowdown"], afterRatio=after["slowdown"],
                managedTimeChange=after["managed"]["elapsedMs"] / before["managed"]["elapsedMs"] - 1,
                nativeTimeChange=after["native"]["elapsedMs"] / before["native"]["elapsedMs"] - 1,
                normalizedRatioChange=after["slowdown"] / before["slowdown"] - 1))
        assert len(identities) == 1
        workload, durability = identities.pop()
        comparisons.append(dict(workload=workload, durability=durability, observations=observations,
            repeatedTimeRegression=all(o["managedTimeChange"] > .10 for o in observations),
            repeatedRatioRegression=all(o["normalizedRatioChange"] > .10 for o in observations)))
        print(workload, durability, observations, flush=True)
    report.update(complete=True, completedUtc=datetime.now(timezone.utc).isoformat(), comparisons=comparisons)
    save()


if __name__ == "__main__":
    main()
