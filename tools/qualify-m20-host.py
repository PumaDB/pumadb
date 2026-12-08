#!/usr/bin/env python3
"""Run M20 host checks serially with immutable receipts and a monitored disk reserve."""
import argparse
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import platform
import shutil
import signal
import subprocess
import time

ROOT = Path(__file__).resolve().parents[1]
PROJECTS = ["PumaDB.Data.Sqlite.Tests", "PumaDB.Tests", "PumaDB.SqliteParityTests", "PumaDB.SamplesTests", "PumaDB.AsyncTests"]
# M20 changes the ADO.NET wrapper. Keep the affected execution/ownership/storage
# replays explicit; the complete M19 Tcl qualification is a separate population.
PARITY_FILTER = "|".join("FullyQualifiedName~" + name for name in (
    "StatementHarnessTests", "OverlappingReadContractTests", "M19FileOpenContractTests",
    "M19ReadOnlyOpenTests", "M19RealStorageTests", "M19StatusOwnershipTests",
    "M19ReturningMetadataTests", "M19ResourceFaultVfsTests", "M19PowerLossVfsTests"))


def sha(path): return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--phase", choices=("build", "tests", "performance"), required=True)
    parser.add_argument("--configurations", nargs="+", default=["Release", "Debug"])
    parser.add_argument("--projects", nargs="+", default=PROJECTS)
    parser.add_argument("--prefix")
    args = parser.parse_args(); output = args.output.resolve(); output.mkdir(parents=True, exist_ok=False)
    report = dict(complete=False, phase=args.phase, platform=platform.platform(), architecture=platform.machine(),
                  startedUtc=datetime.now(timezone.utc).isoformat(), commands=[], disk=[])
    def save(): (output / "receipt.json").write_text(json.dumps(report, indent=2) + "\n")
    def space():
        disk = shutil.disk_usage(ROOT); fraction = disk.free / disk.total
        report["disk"].append(dict(utc=datetime.now(timezone.utc).isoformat(), free=disk.free, total=disk.total, fraction=fraction))
        return fraction
    def run(name, command):
        if space() < .22: save(); raise RuntimeError("Less than 22% free: preserve the 20% reserve before starting more work")
        log = output / (name + ".log"); started = time.monotonic()
        print(name, flush=True)
        with log.open("w", encoding="utf-8") as stream:
            child = subprocess.Popen(command, cwd=ROOT, stdout=stream, stderr=subprocess.STDOUT, start_new_session=os.name != "nt")
            try:
                while child.poll() is None:
                    if space() < .21:
                        if os.name == "nt": subprocess.run(["taskkill", "/PID", str(child.pid), "/T", "/F"], check=False, stdout=stream)
                        else: os.killpg(child.pid, signal.SIGTERM)
                        child.wait(timeout=30)
                        raise RuntimeError("Stopped before exhausting the 20% disk reserve")
                    save()
                    time.sleep(5)
            finally:
                if child.poll() is None: child.terminate(); child.wait(timeout=30)
        report["commands"].append(dict(name=name, command=command, exitCode=child.returncode, seconds=time.monotonic()-started, logSha256=sha(log)))
        save()
        print("\n".join(log.read_text(errors="replace").splitlines()[-7:]), flush=True)
        if child.returncode: raise RuntimeError(f"{name} failed; see {log}")
    save()
    if args.phase == "build":
        for configuration in args.configurations:
            run("build-" + configuration, ["dotnet", "build", "PumaDB.slnx", "-c", configuration, "-p:UseSharedCompilation=false", "-m:1", "-nr:false", "-v:q"])
    elif args.phase == "tests":
        for configuration in args.configurations:
            for project in args.projects:
                name = project + "-" + configuration
                run(name, ["dotnet", "test", "tests/" + project, "-c", configuration, "--no-build", "--no-restore", "-m:1", "-nr:false",
                           "--logger", "trx;LogFileName=" + name + ".trx", "--results-directory", str(output), "-v:q",
                           *(["--filter", PARITY_FILTER] if project == "PumaDB.SqliteParityTests" else [])])
    else:
        if not args.prefix: raise RuntimeError("Performance requires a unique prefix")
        for mode, flags in (("untiered", []), ("default", ["--default-runtime", "--steady"]), ("async", ["--default-runtime", "--steady", "--async-only"])):
            run("provider-" + mode, ["python" if os.name == "nt" else "python3", "tools/provider_performance.py", "run", args.prefix + "-provider-" + mode,
                                    *([] if mode == "async" else ["--features"]), *flags])
        run("full448", ["python" if os.name == "nt" else "python3", "tools/run-m15-baseline.py", "--prefix", args.prefix + "-engine", "--archive", "artifacts/performance/" + args.prefix])
        run("full448-report", ["python" if os.name == "nt" else "python3", "tools/report-m15-baseline.py", "--prefix", args.prefix + "-engine"])
    report.update(complete=True, completedUtc=datetime.now(timezone.utc).isoformat(), minimumFreeFraction=min(item["fraction"] for item in report["disk"]))
    report["files"] = {p.name: sha(p) for p in output.iterdir() if p.is_file() and p.name != "receipt.json"}
    save()


if __name__ == "__main__": main()
