#!/usr/bin/env python3
"""Recheck existing memory/first-use consumers with final host-native binaries."""
import argparse
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[1]


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--baseline", required=True)
    p.add_argument("--current", required=True)
    p.add_argument("--prefix", required=True)
    a = p.parse_args()
    folder = ROOT / "artifacts/performance" / a.prefix
    folder.mkdir()
    archives = {role: ROOT / getattr(a, role) for role in ("baseline", "current")}
    proof = {role: json.loads((path / "provenance.json").read_text()) for role, path in archives.items()}
    build = folder / "build"
    command = ["dotnet", "build", "tools/PumaDB.FtsOwnership/PumaDB.FtsOwnership.csproj", "-c", "Release",
               "--disable-build-servers", "-m:1", "-p:PumaDBAssembly=" + str(archives["current"] / "PumaDB.SqlBench/PumaDB.dll"), "-o", str(build)]
    with (folder / "build.log").open("x") as log:
        subprocess.run(command, cwd=ROOT, stdout=log, stderr=subprocess.STDOUT, check=True)
    inputs = {p.relative_to(ROOT).as_posix():sha(p) for p in (ROOT / "tools/PumaDB.FtsOwnership").glob("*.cs")}
    report = dict(startedUtc=datetime.now(timezone.utc).isoformat(), sourceFiles=inputs, buildCommand=command,
        caveat="Existing ownership/pressure/first-use diagnostics, with forced-GC snapshots and reflection. These are outside the 448 and cannot establish throughput acceptance. Default memory budgets are unchanged; pressure settings remain explicit.", runs=[])
    manifest = ROOT / "benchmarks/results" / (a.prefix + "-manifest.json")
    assert not manifest.exists()
    def save():manifest.write_text(json.dumps(report, indent=2) + "\n")
    for role, archive in archives.items():
        dest = folder / role
        shutil.copytree(build, dest)
        for name in ("PumaDB.dll", "PumaDB.pdb", "libpumadb_vfs.dylib", "libpumadb_vfs.so"):
            if (archive / "PumaDB.SqlBench" / name).exists():shutil.copy2(archive / "PumaDB.SqlBench" / name, dest / name)
    env = {k:v for k,v in os.environ.items() if not k.startswith(("PUMADB_", "DOTNET_Tiered"))}
    env["DOTNET_TieredCompilation"] = "0"
    profiles = [("owners-" + str(n) + "-" + profile, "--m21-memory", [str(n), profile])
                for n in (1, 8, 64) for profile in ("owners", "pressure")]
    profiles += [("locality-" + profile + "-" + str(pages), "--m21-locality", [profile, str(pages)])
                 for profile in ("rtree2", "rtree5", "blob-local", "blob-overflow") for pages in (1, 483)]
    profiles += [("fts-" + profile, "--m21-fts", [profile, "8" if profile.startswith("read") else "1"])
                 for profile in ("read-bytes", "read-entries", "pending-normal", "pending-full")]
    for label, switch, flags in profiles:
        for role, backend in (("baseline", "managed"), ("current", "managed"), ("current", "native")):
            stem = a.prefix + "-" + label + "-" + role + "-" + backend
            output = ROOT / "benchmarks/results" / (stem + ".json")
            command = ["dotnet", str(folder / role / "PumaDB.FtsOwnership.dll"), switch, str(output), backend, *flags, str(ROOT)]
            with (folder / (stem + ".log")).open("x") as log:
                subprocess.run(command, cwd=ROOT, env=env, stdout=log, stderr=subprocess.STDOUT, check=True)
            data = json.loads(output.read_text())
            assert data["engineSha256"] == proof[role]["engineSha256"]
            last = data["samples"][-1]
            assert last["stage"] == "disposed"
            if switch == "--m21-memory":
                assert last["pagerCacheChargeBytes"] == last["preparedStatements"] == 0
                assert last["sqliteAllocatorCurrentBytes"] == 0 if backend == "native" else last["managedVfsNativeReservedBytes"] == 0
            else:
                assert last["cacheChargeBytes"] == last["nativeAllocatorBytes"] == 0
                if switch == "--m21-fts":assert last["pendingChargeBytes"] == last["undoEntries"] == 0
            report["runs"].append(dict(label=label, role=role, backend=backend, command=command,
                path=output.relative_to(ROOT).as_posix(), sha256=sha(output)))
            save()
            print(stem, "complete", flush=True)
    for name, digest in inputs.items():assert sha(ROOT / name) == digest, name
    report["completedUtc"] = datetime.now(timezone.utc).isoformat()
    save()


if __name__ == "__main__":main()
