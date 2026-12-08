#!/usr/bin/env python3
"""Run native baseline workloads; SQL managed timings remain explicitly pending until M6."""
import argparse
import datetime
import json
import platform
import statistics
import subprocess
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
parser = argparse.ArgumentParser()
parser.add_argument("--output", default="artifacts/benchmarks/native-baseline.json")
args = parser.parse_args()
native = ROOT / "artifacts/native/enabled"
subprocess.run(["xcrun", "clang", "-O3", "-DNDEBUG", "-I", str(ROOT / "vendor/sqlite/amalgamation"),
                str(ROOT / "tools/native/benchmark.c"), str(native / "libsqlite3.dylib"), "-o", str(native / "benchmark")], check=True)
with tempfile.TemporaryDirectory(prefix="pumadb-native-benchmark-") as directory:
    rows = [json.loads(line) for line in subprocess.check_output([str(native / "benchmark"), str(Path(directory) / "benchmark.db")], text=True).splitlines()]
metadata = json.loads((native / "metadata.json").read_text())
measurements = []
for workload, mode in dict.fromkeys((row["workload"], row["mode"]) for row in rows):
    samples = [row for row in rows if (row["workload"], row["mode"]) == (workload, mode)]
    elapsed = [row["elapsedMs"] for row in samples]
    checkpoints = [row["checkpointMs"] for row in samples]
    native_ms = statistics.median(elapsed)
    measurements.append({"workload": workload, "durability": mode, "status": "managed-pending-M6",
                         "operationsPerRepeat": samples[0]["operations"], "repeats": len(samples),
                         "native": {"elapsedMs": native_ms, "samplesMs": elapsed, "minimumMs": min(elapsed),
                                    "maximumMs": max(elapsed), "standardDeviationMs": statistics.stdev(elapsed),
                                    "operationsPerSecond": samples[0]["operations"] * 1000 / native_ms,
                                    "checkpointSamplesMs": checkpoints, "checkpointInclusiveMedianMs": statistics.median([a+b for a,b in zip(elapsed,checkpoints)])},
                         "managed": None, "slowdown": None, "allocations": None, "gcCollections": None})
report = {"schemaVersion": 1, "kind": "standalone-native-SQL-baseline", "createdUtc": datetime.datetime.now(datetime.timezone.utc).isoformat(),
          "nativeSourceId": metadata["sourceId"], "managedRevision": None,
          "environment": {"os": platform.platform(), "architecture": platform.machine(), "compiler": metadata["compiler"], "flags": metadata["flags"]},
          "fixture": {"version": "native-sql-v1", "rows": 4096, "seed": "sequential-1-through-4096", "pageSize": 4096, "cacheSizeKiB": 2000, "mmapBytes": 0, "threads": 1},
          "method": {"warmupRepeats": 1, "cacheState": "warm", "timing": "standalone C, excludes prepare/startup and result validation", "checkpointPolicy": "autocheckpoint=0; TRUNCATE before each repeat and measured separately after each write repeat", "pairOrder": "pending managed implementation", "slowdownFormula": "managed.elapsedMs / native.elapsedMs", "throughputSlowdownFormula": "native.operationsPerSecond / managed.operationsPerSecond"},
          "measurements": measurements}
for item in measurements:
    assert len(item["native"]["samplesMs"]) == 7
    assert item["native"]["elapsedMs"] > 0
    assert item["managed"] is None and item["slowdown"] is None
destination = ROOT / args.output
destination.parent.mkdir(parents=True, exist_ok=True)
destination.write_text(json.dumps(report, indent=2) + "\n")
print(f"Wrote {len(measurements)} native baseline measurements: {destination.relative_to(ROOT)}")
for item in measurements:
    print(f"{item['workload']} {item['durability'] or 'memory'}: {item['native']['elapsedMs']:.3f} ms; managed slowdown pending")
