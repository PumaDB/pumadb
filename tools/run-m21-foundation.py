#!/usr/bin/env python3
"""Run serial macOS M21 foundation controls using existing frozen harnesses."""
import argparse
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import time

ROOT = Path(__file__).resolve().parents[1]
FROZEN = ROOT / "artifacts/performance/m21-start"
RESULTS = ROOT / "benchmarks/results"


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def now():
    return datetime.now(timezone.utc).isoformat()


def disk():
    usage = shutil.disk_usage(ROOT)
    sample = dict(atUtc=now(), freeBytes=usage.free, totalBytes=usage.total,
                  freeFraction=usage.free / usage.total)
    if sample["freeFraction"] < .20:
        raise RuntimeError("The 20% free-space reserve has been reached")
    return sample


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("phase", choices=("controls", "probes", "companions", "followup", "attribution", "profiles"))
    args = parser.parse_args()
    directory = ROOT / "artifacts/performance" / ("m21-foundation-" + args.phase)
    directory.mkdir(exist_ok=True)
    path = RESULTS / ("m21-foundation-" + args.phase + "-jobs.json")
    manifest = json.loads(path.read_text()) if path.exists() else dict(
        kind="m21-foundation-jobs", phase=args.phase, startedUtc=now(),
        runnerSha256=sha(Path(__file__)), jobs=[])
    assert manifest["runnerSha256"] == sha(Path(__file__))
    saved_runner = directory / Path(__file__).name
    if not saved_runner.exists():
        shutil.copy2(__file__, saved_runner)
    assert sha(saved_runner) == manifest["runnerSha256"]

    def save():
        path.write_text(json.dumps(manifest, indent=2) + "\n")

    def run(name, command, settings=None):
        prior = next((job for job in manifest["jobs"] if job["name"] == name), None)
        if prior:
            assert prior["command"] == command and prior["exitCode"] == 0, name
            return
        record = dict(name=name, command=command, settings=settings or {}, startedUtc=now(), disk=[disk()])
        env = {k: v for k, v in os.environ.items() if not k.startswith(("PUMADB_", "DOTNET_Tiered"))}
        env.update(DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_CLI_HOME="/tmp/pumadb-dotnet")
        env.update(settings or {})
        log = directory / (name + ".log")
        assert not log.exists(), log
        with log.open("x") as stream:
            child = subprocess.Popen(command, cwd=ROOT, env=env, stdout=stream, stderr=subprocess.STDOUT)
            try:
                while child.poll() is None:
                    time.sleep(5)
                    record["disk"].append(disk())
            except BaseException:
                child.terminate()
                child.wait()
                raise
        record.update(completedUtc=now(), exitCode=child.returncode, log=str(log.relative_to(ROOT)), logSha256=sha(log))
        manifest["jobs"].append(record)
        save()
        print(name, "complete" if child.returncode == 0 else "FAILED", flush=True)
        if child.returncode:
            raise RuntimeError(f"{name} failed: {log}")

    if args.phase == "controls":
        run("baseline-report", ["python3", "tools/report-m15-baseline.py", "--prefix", "m21-baseline-macos",
             "--title", "M21.0 fresh macOS baseline: all 448 scenarios"])
        for runtime in ("untiered", "default"):
            prefix = "m21-common-" + runtime
            run(prefix, ["python3", "tools/run-m18-common-control.py", "--baseline",
                "artifacts/performance/m20-completion-macos-v2", "--current", str(FROZEN.relative_to(ROOT)),
                "--prefix", prefix, "--runtime", runtime])
            run(prefix + "-report", ["python3", "tools/report-m20-controls.py", prefix])
            provider = "m21-provider-common-" + runtime
            run(provider, ["python3", "tools/provider_candidate_compare.py", "--before",
                "artifacts/performance/m21-provider-start", "--after", "artifacts/performance/m21-provider-start",
                "--prefix", provider, *(["--default-runtime"] if runtime == "default" else [])])
    elif args.phase == "probes":
        # Conditional counters only: no production file edits or added phase hooks.
        source = ROOT / "artifacts/performance/m21-start-source"
        proof = json.loads((RESULTS / "m21-start-source-manifest.json").read_text())
        project = directory / "project"
        if not project.exists():
            for name, digest in proof["sourceFiles"].items():
                if name.startswith("src/PumaDB/") or name in ("Directory.Build.props", "global.json"):
                    original = source / name
                    assert sha(original) == digest
                    target = project / name
                    target.parent.mkdir(parents=True, exist_ok=True)
                    shutil.copy2(original, target)
        engine = directory / "engine"
        run("build", ["dotnet", "build", str(project / "src/PumaDB/PumaDB.csproj"), "-c", "Release",
            "--nologo", "--disable-build-servers", "-m:1", "--ignore-failed-sources",
            "-p:DefineConstants=PUMADB_WORK_DIAGNOSTICS%3BPUMADB_PREPARATION_DIAGNOSTICS", "-o", str(engine)])
        harness = directory / "harness"
        if not harness.exists():
            shutil.copytree(FROZEN / "PumaDB.SqlBench", harness)
            for name in ("PumaDB.dll", "PumaDB.pdb"):
                shutil.copy2(engine / name, harness / name)
        cases = [
            ("queries", "queries", {}), ("builtins", "builtins", {}), ("parity", "parity-functions", {}),
            ("point", "execution", {}),
            ("fts-cold", "fts-lookup", {"PUMADB_FTS_LOOKUP_ONLY": "common-large-cold,common-limit-rowid"}),
            ("fts-warm", "fts-lookup", {"PUMADB_FTS_LOOKUP_ONLY": "common-warm,phrase-warm"}),
            ("fts-writes", "extensions", {"PUMADB_EXTENSIONS_ONLY": "fts5", "PUMADB_EXTENSION_CASES": "insert,update-changing"}),
            ("rtree", "extensions", {"PUMADB_EXTENSIONS_ONLY": "rtree", "PUMADB_EXTENSION_CASES": "range,point,update-changing"}),
        ]
        for name, family, settings in cases:
            stem = RESULTS / ("m21-probes-" + name)
            settings = dict(settings, DOTNET_TieredCompilation="0", PUMADB_WORK_DIAGNOSTICS=str(stem) + "-work.json",
                            PUMADB_PREPARATION_DIAGNOSTICS=str(stem) + "-preparation.json")
            run(name, ["dotnet", str(harness / "PumaDB.SqlBench.dll"), "--" + family, str(stem) + ".json"], settings)
            data = json.loads(Path(str(stem) + ".json").read_text())
            assert data["measurements"] and all(r.get("error") is None for r in data["measurements"]), name
        manifest.update(engineSha256=sha(engine / "PumaDB.dll"), originalEngineSha256=proof["engineSha256"],
                        harnessSha256=sha(harness / "PumaDB.SqlBench.dll"),
                        timingIsAcceptance=False,
                        scope="Existing conditional preparation/work counters. Inclusive setup/warmup totals; instrumented timing is not acceptance.")
    elif args.phase == "companions":
        for repeat in (1, 2):
            for name, flag, settings in (
                ("fixed-wal", "m16-wal-diagnostics", {}),
                ("completion", "m15-merge-diagnostics", {}),
                ("wal-lifecycle", "m15-coverage-diagnostics", {}),
                ("long-gc", "fts-maintenance", {"PUMADB_FTS_MEMORY_INFO": "1", "PUMADB_FTS_MAINTENANCE_SCALE": "4"}),
                ("query-first", "queries", {"PUMADB_M17_FIRST_EXECUTION": "1"}),
                ("json-first", "builtins", {"PUMADB_M17_FIRST_EXECUTION": "1"}),
            ):
                output = RESULTS / f"m21-{name}-{repeat}.json"
                run(f"{name}-{repeat}", ["dotnet", str(FROZEN / "PumaDB.SqlBench/PumaDB.SqlBench.dll"), "--" + flag, str(output)],
                    dict(settings, DOTNET_TieredCompilation="0"))
                data = json.loads(output.read_text())
                assert data["measurements"] and all(r.get("error") is None for r in data["measurements"])
    elif args.phase == "followup":
        prefix = "m21-historical-calibration"
        run(prefix, ["python3", "tools/run-m15-foundations.py", "--baseline",
            "artifacts/performance/m20-completion-macos-v2", "--current", str(FROZEN.relative_to(ROOT)),
            "--prefix", prefix, "--only", "m1-codecs", "m2-vfs", "m3-pager-basic", "m3-pager",
            "sql", "queries", "fts-lookup", "parity-maintenance"])
        run(prefix + "-report", ["python3", "tools/report-m20-controls.py", prefix])
        run("provider-followup", ["python3", "tools/provider_candidate_compare.py", "--before",
            "artifacts/performance/m21-provider-start", "--after", "artifacts/performance/m21-provider-start",
            "--prefix", "m21-provider-common-untiered-followup"])
        harness = ROOT / "artifacts/performance/m21-first-prepare-harness"
        run("lifecycle-build", ["python3", "tools/build-m18-lifecycle-harness.py", "--output", str(harness),
            "--source-manifest", "benchmarks/results/m21-start-source-manifest.json", "--engine",
            str(FROZEN / "PumaDB.SqlBench/PumaDB.dll")])
        for runtime in ("untiered", "default"):
            run("lifecycle-" + runtime, ["python3", "tools/run-m17-preparation-lifecycle.py", "--baseline",
                str(FROZEN.relative_to(ROOT)), "--current", str(FROZEN.relative_to(ROOT)), "--prefix",
                "m21-lifecycle-" + runtime, "--runtime", runtime, "--harness",
                str(harness / "benchmarks/PumaDB.SqlBench/bin/Release/net10.0"),
                "--overview", "performance-m21-foundation.md", "--title", "M21 identical-engine lifecycle controls"])
    elif args.phase == "attribution":
        # The first followup receipt retains a launcher-path failure, before
        # any ownership test ran. This job supplies its corrected evidence.
        run("fts-ownership", ["dotnet", "artifacts/performance/m21-memory/build/PumaDB.FtsOwnership.dll",
            "benchmarks/results/m21-fts-ownership.json"], {"DOTNET_TieredCompilation": "0"})
        for repeat in (1, 2):
            run("query-first-row-" + str(repeat), ["dotnet", str(FROZEN / "PumaDB.SqlBench/PumaDB.SqlBench.dll"),
                "--m15-query-diagnostics", str(RESULTS / f"m21-query-first-row-{repeat}.json")],
                {"DOTNET_TieredCompilation": "0"})
        harness = ROOT / "artifacts/performance/m21-first-prepare-harness/benchmarks/PumaDB.SqlBench/bin/Release/net10.0"
        for runtime in ("untiered", "default"):
            run("isolated-json-" + runtime, ["python3", "tools/run-m18-cold-control.py", "--baseline",
                str(FROZEN.relative_to(ROOT)), "--current", str(FROZEN.relative_to(ROOT)), "--prefix",
                "m21-isolated-json-" + runtime, "--harness", str(harness), "--case", "json_each", "--runtime", runtime])
        manifest.update(timingIsAcceptance=False,
            scope="Existing first-row/ownership/clean-process companions, separate from the original 448.")
    else:
        for name, flag, settings in (
            ("queries", "queries", {}),
            ("fts-read", "fts-lookup", {"PUMADB_FTS_LOOKUP_ONLY": "common-large-cold,common-warm,common-limit-rowid"}),
            ("fts-write", "extensions", {"PUMADB_EXTENSIONS_ONLY": "fts5", "PUMADB_EXTENSION_CASES": "insert,update-changing"}),
        ):
            trace = directory / (name + ".nettrace")
            run("trace-" + name, ["artifacts/tools/dotnet-trace", "collect", "--profile", "dotnet-sampled-thread-time,gc-verbose",
                "--output", str(trace), "--", "dotnet", str(FROZEN / "PumaDB.SqlBench/PumaDB.SqlBench.dll"),
                "--" + flag, str(RESULTS / ("m21-trace-" + name + "-timing.json"))], dict(settings, DOTNET_TieredCompilation="0"))
            run("analyze-" + name, ["dotnet", "tools/PumaDB.PreparationProfile/bin/Release/net10.0/PumaDB.PreparationProfile.dll",
                str(trace), str(RESULTS / ("m21-trace-" + name + ".json")),
                "PumaDB.Api.Database.PrepareCore" if name == "queries" else "PumaDB.Extensions."])
        manifest.update(timingIsAcceptance=False,
            scope="Sampled thread/allocation profiles. Trace timing is diagnostic only; inclusive setup and safepoint-biased samples are not exact CPU shares.")
    manifest["completedUtc"] = now()
    save()


if __name__ == "__main__":
    main()
