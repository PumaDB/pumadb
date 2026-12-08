#!/usr/bin/env python3
"""Reconcile M21.0/M21.1 evidence, including failed launches and their successful recovery."""
import argparse
import hashlib
import json
import math
from pathlib import Path
import subprocess

ROOT = Path(__file__).resolve().parents[1]
RESULTS = ROOT / "benchmarks/results"
OUTPUT = RESULTS / "m21-foundation-qualification.json"


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def read(name):
    return json.loads((RESULTS / (name + ".json")).read_text())


def verified(path, expected):
    assert sha(ROOT / path) == expected, path


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    for script in ("report-m21-planning.py", "report-m21-foundation.py"):
        subprocess.run(["python3", str(ROOT / "tools" / script), "--check"], cwd=ROOT, check=True, stdout=subprocess.DEVNULL)
    ledger = read("m21-foundation-ledger")
    engine = ledger["engineSha256"]
    jobs, disks, artifacts = {}, [], {}
    phases = ("controls", "probes", "companions", "followup", "attribution", "profiles")
    recovered = {
        ("followup", "fts-ownership"): dict(exitCode=1, recovery=("attribution", "fts-ownership"),
            reason="Launcher named nonexistent harness directory; no test ran. Correct build-directory launch passed all nine histories."),
        ("attribution", "trace-queries"): dict(exitCode=2, recovery=("profiles", "trace-queries"),
            reason="Sandbox denied local diagnostic IPC socket. Permitted local profile launch and analysis passed."),
    }
    for phase in phases:
        manifest = read("m21-foundation-" + phase + "-jobs")
        saved = ROOT / "artifacts/performance" / ("m21-foundation-" + phase) / "run-m21-foundation.py"
        assert sha(saved) == manifest["runnerSha256"], saved
        artifacts[str(saved.relative_to(ROOT))] = sha(saved)
        if phase not in ("followup", "attribution"): assert manifest.get("completedUtc"), phase
        for job in manifest["jobs"]:
            identity = (phase, job["name"])
            assert identity not in jobs
            jobs[identity] = job
            verified(job["log"], job["logSha256"])
            artifacts[job["log"]] = job["logSha256"]
            if job["exitCode"]:
                assert identity in recovered and job["exitCode"] == recovered[identity]["exitCode"], identity
            disks.extend(s["freeBytes"] / s["totalBytes"] for s in job["disk"])
    for attempt, recovery in recovered.items():
        assert jobs[attempt]["exitCode"] == recovery["exitCode"]
        assert jobs[recovery["recovery"]]["exitCode"] == 0

    probe = read("m21-foundation-probes-jobs")
    assert probe["originalEngineSha256"] == engine and not probe["timingIsAcceptance"]
    verified("artifacts/performance/m21-foundation-probes/engine/PumaDB.dll", probe["engineSha256"])
    verified("artifacts/performance/m21-foundation-probes/harness/PumaDB.SqlBench.dll", probe["harnessSha256"])
    for name in ("queries", "builtins", "parity", "point", "fts-cold", "fts-warm", "fts-writes", "rtree"):
        data = read("m21-probes-" + name)
        assert data["managedAssemblySha256"] == probe["engineSha256"]
        assert data["measurements"] and all(r.get("error") is None for r in data["measurements"])
        assert read("m21-probes-" + name + "-work")["counters"]
        assert "measurements" in read("m21-probes-" + name + "-preparation")

    # Every manifest's explicit report/binary receipts must still match. Do
    # not compare old launcher hashes to the revised live launcher: saved
    # versions above identify the code that actually ran each phase.
    for manifest_path in RESULTS.glob("m21-*-manifest.json"):
        manifest = json.loads(manifest_path.read_text())
        for run in manifest.get("runs", []):
            if "path" in run and "sha256" in run: verified(run["path"], run["sha256"])
            for output in run.get("reports", []): verified(output["path"], output["sha256"])
        for field in ("files", "inputs"):
            for name, digest in manifest.get(field, {}).items(): verified(name, digest)

    memory = read("m21-memory-manifest")
    assert memory.get("completedUtc") and len(memory["runs"]) == 26
    assert memory["engineSha256"] == engine
    for name, digest in memory["sourceFiles"].items():
        saved = ROOT / "artifacts/performance/m21-memory" / Path(name).name
        assert sha(saved) == digest
        artifacts[str(saved.relative_to(ROOT))] = digest
    histories = {}
    for run in memory["runs"]:
        data = json.loads((ROOT / run["path"]).read_text())
        assert data["engineSha256"] == engine and data["harnessSha256"] == memory["harnessSha256"]
        assert len(data["samples"]) == 8
        assert all(c.get("passed", True) for c in data["checks"])
        stages = {s["stage"]: s for s in data["samples"]}
        closed = stages["disposed"]
        assert closed["preparedStatements"] == closed["pagerCacheChargeBytes"] == 0
        if run["backend"] == "native":
            assert closed["sqliteAllocatorCurrentBytes"] == 0
        else:
            for field in ("managedVfsNativeReservedBytes", "privateUndoRetainedBufferBytes", "ftsPendingEstimatedBytes",
                          "ftsUndoEntries", "ftsReadCacheEstimatedBytes", "rtreeReadCacheEstimatedBytes",
                          "jsonEntries", "activeStatements", "activeBorrowingVirtualTables"):
                assert closed[field] == 0, (run["path"], field)
            assert stages["four-active-statements"]["activeBorrowingVirtualTables"] == run["connections"]
            assert stages["hot-rotating-unique-with-borrower"]["activeBorrowingVirtualTables"] == run["connections"]
            assert stages["after-complete-reset"]["activeBorrowingVirtualTables"] == stages["after-complete-reset"]["jsonEntries"] == 0
        histories[run["backend"], run["connections"], run["profile"]] = data
        disks.extend(s["freeBytes"] / s["totalBytes"] for s in run["disks"])
    for (backend, connections, profile), data in histories.items():
        if backend == "managed":
            assert data["checks"] == histories["native", connections, profile]["checks"], (connections, profile)
    ownership = read("m21-fts-ownership")
    assert ownership["engineSha256"] == engine and len(ownership["measurements"]) == 9
    for row in ownership["measurements"]:
        assert row["checksum"] == 768 * 769 // 2
        state = next(s for s in row["states"] if s["stage"] == "committed-restored")
        assert state["pendingEstimatedBytes"] == state["undoEntries"] == state["savepoints"] == 0

    controls = {}
    for runtime in ("untiered", "default"):
        data = read("m21-common-" + runtime + "-review")
        assert data["scenarioCount"] == len(data["rows"]) == 28
        assert data["baselineEngineSha256"] == data["currentEngineSha256"] == engine
        controls["engine-" + runtime] = dict(cases=28, flags=[r["scenario"] for r in data["rows"] if r["repeated5PercentFlag"]])
    for runtime in ("untiered", "default", "untiered-followup"):
        data = read("m21-provider-common-" + runtime + "-manifest")
        assert data["complete"] and len(data["rows"]) == 13
        controls["provider-" + runtime] = dict(cases=13, flags=[r["scenario"] for r in data["rows"] if r["repeated5PercentFlag"]])
    calibration = read("m21-historical-calibration-review")
    assert calibration["scenarioCount"] == len(calibration["rows"]) == 202
    calibration_by_id = {tuple(r["identity"]): r for r in calibration["rows"]}
    old_large_flags = [r for r in ledger["measurements"] if r["historical"]["flags"]["10"]]
    assert len(old_large_flags) == 15
    reproduced = [r["id"] for r in old_large_flags if calibration_by_id[tuple(r["identity"])]["repeated5PercentFlag"]]
    assert not reproduced

    companion_counts = {"fixed-wal":12, "completion":6, "long-gc":12, "query-first-row":32}
    for name, count in companion_counts.items():
        for repeat in (1,2):
            data = read(f"m21-{name}-{repeat}")
            assert len(data["measurements"]) == count and data["managedAssemblySha256"] == engine
            for row in data["measurements"]:
                assert row.get("error") is None
                assert math.isclose(row["slowdown"], row["managed"]["elapsedMs"] / row["native"]["elapsedMs"], rel_tol=1e-9)
    for runtime in ("untiered", "default"):
        data = read("m21-lifecycle-" + runtime + "-cold-summary")
        assert data["workloads"] == len(data["measurements"]) == 63
        for row in data["measurements"]:
            for key in ("baselineCold", "currentCold", "baselineFirstPrepare", "currentFirstPrepare"):
                assert len(row[key]) == 2
                for sample in row[key]:
                    assert sample["nativeMs"] > 0 and sample["managedMs"] > 0
                    assert math.isclose(sample["slowdown"], sample["managedMs"] / sample["nativeMs"], rel_tol=1e-9)
        assert read("m21-isolated-json-" + runtime + "-manifest").get("completedUtc")
    for name in ("queries", "fts-read", "fts-write"):
        data = read("m21-trace-" + name)
        assert data["allocationSamples"] > 0 and data["cpuSamples"] > 0
        trace = Path(data["trace"])
        assert sha(trace) == data["traceSha256"]
        artifacts[str(trace.relative_to(ROOT))] = data["traceSha256"]
    for name in ("Program.cs", "PumaDB.PreparationProfile.csproj", "bin/Release/net10.0/PumaDB.PreparationProfile.dll"):
        path = ROOT / "tools/PumaDB.PreparationProfile" / name
        artifacts[str(path.relative_to(ROOT))] = sha(path)
    assert min(disks) >= .20

    evidence = {str(p.relative_to(ROOT)): sha(p) for p in sorted(RESULTS.glob("m21-*.json")) if p != OUTPUT}
    result = dict(kind="m21-foundation-qualification", complete=True, engineSha256=engine,
        originalScenarios=448, independentObservations=2, thresholdCounts=ledger["thresholdCounts"],
        netAdditionalPassesRequired=ledger["netAdditionalPassesRequired"], controls=controls,
        historicalCalibration=dict(cases=202, historicalLargeFlags=15, reproduced=reproduced,
            newRepeated5PercentFlags=[r["scenario"] for r in calibration["rows"] if r["repeated5PercentFlag"]]),
        memoryHistories=26, nestedFtsOwnershipHistories=9, preparationLifecycleWorkloadsPerRuntime=63,
        firstRowCompanionsPerRun=32, conditionalProbeProcesses=8, sampledTraces=3,
        minimumObservedFreeDiskFraction=min(disks), recoveredLaunches=[dict(phase=p, job=j, **r) for (p,j),r in recovered.items()],
        productionPolicyChanged=False, numericalGoalComplete=False, platformsRun=["macos"],
        evidence=evidence, artifacts=artifacts,
        caveats=["Diagnostic and alternative-budget rows never count toward 448.",
            "Two launcher failures are preserved and reconciled to successful recovery jobs.",
            "Owner charges, sampled managed heap/RSS and SQLite allocator high-water are distinct measures; free global pools are not attributed.",
            "Identical-binary calibration does not authorize future causal regressions."])
    text = json.dumps(result, indent=2) + "\n"
    if args.check: assert OUTPUT.read_text() == text, "Stale qualification receipt"
    else: OUTPUT.write_text(text)
    print(json.dumps({k:v for k,v in result.items() if k not in ("evidence", "artifacts", "caveats", "recoveredLaunches")}))


if __name__ == "__main__":
    main()
