#!/usr/bin/env python3
"""Reproduce isolated codec experiments; run without competing benchmarks."""
import argparse
import json
import os
import subprocess
from datetime import datetime, timezone
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
PROJECT = ROOT / "benchmarks/PumaDB.CodecInvestigation"
WORK = ROOT / "artifacts/native/codec-investigation"


def combine(paths, output):
    runs = [json.loads(Path(path).read_text()) for path in paths]
    assert len({run["nativeSourceId"] for run in runs}) == 1
    report = {
        "schemaVersion": 1,
        "kind": "codec-investigation-suite",
        "createdUtc": datetime.now(timezone.utc).isoformat(),
        "productionChanges": False,
        "nativeSourceId": runs[0]["nativeSourceId"],
        "slowdownFormula": "managedMedianMs/nativeMedianMs within each paired case",
        "experiments": runs,
    }
    Path(output).write_text(json.dumps(report, indent=2) + "\n")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--skip-build", action="store_true")
    parser.add_argument("--output", type=Path, default=ROOT / "benchmarks/results/codec-investigation-current.json")
    args = parser.parse_args()
    WORK.mkdir(parents=True, exist_ok=True)
    if not args.skip_build:
        subprocess.run(["cc", "-dynamiclib", "-O3", "-DNDEBUG", str(PROJECT / "native.c"), "-o", str(WORK / "libcodec-investigation.dylib")], check=True)
        subprocess.run(["dotnet", "build", str(PROJECT), "-c", "Release", "--disable-build-servers", "-m:1"], check=True)
    paths = []
    for name, tiering, options in [
        ("loop-and-read-candidates", "0", []),
        ("unrolled-write-candidates", "0", ["--unrolled-write"]),
        ("runtime-default-baseline", None, ["--baseline-only"]),
    ]:
        environment = os.environ.copy()
        environment.pop("DOTNET_TieredCompilation", None)
        environment.pop("COMPlus_TieredCompilation", None)
        if tiering is not None:
            environment["DOTNET_TieredCompilation"] = tiering
        output = WORK / (name + ".json")
        subprocess.run(["dotnet", str(PROJECT / "bin/Release/net10.0/PumaDB.CodecInvestigation.dll"), str(output), *options], check=True, env=environment)
        paths.append(output)
    combine(paths, args.output)


if __name__ == "__main__":
    main()
