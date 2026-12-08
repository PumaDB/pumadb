#!/usr/bin/env python3
"""Exercise current memory ownership and available capacity knobs, outside timing qualification."""
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import time

ROOT = Path(__file__).resolve().parents[1]
FOLDER = ROOT / "artifacts/performance/m21-memory"
RESULTS = ROOT / "benchmarks/results"


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def now():
    return datetime.now(timezone.utc).isoformat()


def main():
    assert not FOLDER.exists(), "Preserve prior memory evidence"
    FOLDER.mkdir()
    project = ROOT / "tools/PumaDB.FtsOwnership/PumaDB.FtsOwnership.csproj"
    files = [project, project.with_name("Program.cs"), project.with_name("M21MemoryProbe.cs"), Path(__file__)]
    inputs = {str(p.relative_to(ROOT)): sha(p) for p in files}
    for p in files:
        shutil.copy2(p, FOLDER / p.name)
    baseline = ROOT / "artifacts/performance/m21-start/PumaDB.SqlBench"
    build = FOLDER / "build"
    command = ["dotnet", "build", str(project), "-c", "Release", "--no-restore", "--disable-build-servers", "-m:1",
               "-p:PumaDBAssembly=" + str(baseline / "PumaDB.dll"), "-o", str(build), "--nologo"]
    with (FOLDER / "build.log").open("x") as log:
        subprocess.run(command, cwd=ROOT, stdout=log, stderr=subprocess.STDOUT, check=True)
    shutil.copy2(baseline / "libpumadb_vfs.dylib", build / "libpumadb_vfs.dylib")
    manifest = dict(kind="m21-memory-diagnostics", startedUtc=now(), sourceFiles=inputs, buildCommand=command,
                    engineSha256=sha(build / "PumaDB.dll"), harnessSha256=sha(build / "PumaDB.FtsOwnership.dll"),
                    timingIsAcceptance=False, runs=[])
    path = RESULTS / "m21-memory-manifest.json"
    assert not path.exists()
    def save():
        path.write_text(json.dumps(manifest, indent=2) + "\n")
    save()
    cases = [(connections, profile) for connections in (1, 8, 64) for profile in ("owners", "pressure")]
    cases += [(1, profile) for profile in ("capacity-base", "pager2", "pager4", "query2", "query4", "undo2", "undo4")]
    for connections, profile in cases:
        for backend in ("managed", "native"):
            stem = f"m21-memory-{backend}-{connections}-{profile}"
            output = RESULTS / (stem + ".json")
            assert not output.exists()
            command = ["dotnet", str(build / "PumaDB.FtsOwnership.dll"), "--m21-memory", str(output),
                       backend, str(connections), profile, str(ROOT)]
            env = {k:v for k,v in os.environ.items() if not k.startswith(("PUMADB_", "DOTNET_Tiered"))}
            env["DOTNET_TieredCompilation"] = "0"
            disks = []
            with (FOLDER / (stem + ".log")).open("x") as log:
                process = subprocess.Popen(command, cwd=ROOT, env=env, stdout=log, stderr=subprocess.STDOUT)
                try:
                    while True:
                        disk = shutil.disk_usage(ROOT)
                        disks.append(dict(atUtc=now(), freeBytes=disk.free, totalBytes=disk.total))
                        if disk.free / disk.total < .2:
                            raise RuntimeError("20% disk reserve reached")
                        if process.poll() is not None:
                            break
                        time.sleep(1)
                except BaseException:
                    process.terminate(); process.wait(); raise
            if process.returncode:
                manifest["failed"] = dict(command=command, exitCode=process.returncode)
                save()
                raise RuntimeError("Probe failed: " + stem)
            data = json.loads(output.read_text())
            assert data["engineSha256"] == manifest["engineSha256"]
            assert data["harnessSha256"] == manifest["harnessSha256"]
            assert len(data["samples"]) == 8 and data["samples"][-1]["stage"] == "disposed"
            closed = data["samples"][-1]
            assert closed["pagerCacheChargeBytes"] == closed["preparedStatements"] == 0
            assert closed["sqliteAllocatorCurrentBytes"] == 0 if backend == "native" else closed["managedVfsNativeReservedBytes"] == 0
            assert len(data["checks"]) == connections + 2
            manifest["runs"].append(dict(backend=backend, connections=connections, profile=profile,
                command=command, path=str(output.relative_to(ROOT)), sha256=sha(output), disks=disks))
            save()
            print(stem, "complete", flush=True)
    for name, digest in inputs.items():
        assert sha(ROOT / name) == digest, name
    manifest["completedUtc"] = now()
    save()


if __name__ == "__main__":
    main()
