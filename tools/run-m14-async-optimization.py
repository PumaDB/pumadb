#!/usr/bin/env python3
"""Compare async-only changes with a frozen eight-case harness and unchanged sync engine."""
import argparse
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import shutil
import statistics
import subprocess

ROOT = Path(__file__).resolve().parents[1]


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def write(path, value):
    path.write_text(json.dumps(value, indent=2) + "\n")


def median_time(row, side="asyncSamples"):
    return statistics.median(sample["ElapsedMs"] for sample in row[side])


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--prefix", required=True)
    parser.add_argument("--anchor", default="artifacts/performance/m14-async-opt-before")
    args = parser.parse_args()
    assert args.prefix and all(c.isalnum() or c in "-_" for c in args.prefix)
    anchor = ROOT / args.anchor
    archive = ROOT / "artifacts/performance" / args.prefix
    output = ROOT / "benchmarks/results" / (args.prefix + "-manifest.json")
    assert not archive.exists() and not output.exists(), "Use a fresh prefix; preserve earlier evidence"
    original = json.loads((anchor / "provenance.json").read_text())
    for name, digest in original["archiveFiles"].items():
        assert sha(anchor / name) == digest, name
    core_hash = sha(ROOT / "src/PumaDB/bin/Release/net10.0/PumaDB.dll")
    assert core_hash == sha(anchor / "PumaDB.dll"), "This runner qualifies async-only changes"
    # Reuse exact harness/runtime files, changing only the optional async assembly.
    shutil.copytree(anchor, archive, ignore=shutil.ignore_patterns("*.log", "provenance.json"))
    shutil.copy2(ROOT / "src/PumaDB.Async/bin/Release/net10.0/PumaDB.Async.dll", archive / "PumaDB.Async.dll")
    source = {p.relative_to(ROOT).as_posix(): sha(p) for folder in ("src/PumaDB", "src/PumaDB.Async")
              for p in (ROOT / folder).rglob("*") if p.is_file() and p.suffix in (".cs", ".csproj", ".c", ".h")
              and not {"bin", "obj"}.intersection(p.parts)}
    # Unchanged source as well as unchanged bytes protects the retained 448 sync inventory.
    core_sources = lambda sources: {name: digest for name, digest in sources.items() if name.startswith("src/PumaDB/")}
    assert core_sources(original["sourceFiles"]) == core_sources(source), "Core source inventory changed"
    frozen = {p.relative_to(archive).as_posix(): sha(p) for p in archive.rglob("*") if p.is_file()}
    write(archive / "provenance.json", dict(sourceFiles=source, archiveFiles=frozen))
    report = dict(complete=False, startedUtc=datetime.now(timezone.utc).isoformat(), anchor=args.anchor,
                  anchorProvenanceSha256=sha(anchor / "provenance.json"), engineSha256=core_hash,
                  beforeAsyncSha256=sha(anchor / "PumaDB.Async.dll"), afterAsyncSha256=sha(archive / "PumaDB.Async.dll"),
                  harnessSha256=sha(anchor / "PumaDB.AsyncBench.dll"), productionSources=source,
                  archiveFiles=frozen, runnerSha256=sha(Path(__file__)), runs=[],
                  method="Two before/after process pairs in AB/BA order; identical eight-case harness and sync engine. Each process retains two warmups and seven alternating async/sync rounds. No builds/tests during timing.")
    write(output, report)
    env = {k: v for k, v in os.environ.items() if not k.startswith(("PUMADB_", "DOTNET_Tiered"))}
    env.update(DOTNET_TieredCompilation="0", DOTNET_CLI_TELEMETRY_OPTOUT="1")
    measured = {}
    for repeat in (1, 2):
        for side in (("before", "after") if repeat == 1 else ("after", "before")):
            folder = anchor if side == "before" else archive
            path = ROOT / "benchmarks/results" / f"{args.prefix}-{side}-{repeat}.json"
            log = archive / f"{side}-{repeat}.log"
            assert not path.exists()
            command = ["dotnet", str(folder / "PumaDB.AsyncBench.dll"), str(path)]
            with log.open("x") as stream:
                subprocess.run(command, cwd=ROOT, env=env, stdout=stream, stderr=subprocess.STDOUT, check=True)
            run = json.loads(path.read_text())
            assert run["engineSha256"] == core_hash and run["benchmarkSha256"] == report["harnessSha256"]
            assert run["asyncSha256"] == report[side + "AsyncSha256"]
            assert run["responsiveness"]["forcedSuspension"] and len(run["measurements"]) == 8
            measured[side, repeat] = run
            report["runs"].append(dict(side=side, repeat=repeat, command=command,
                path=path.relative_to(ROOT).as_posix(), sha256=sha(path), logSha256=sha(log)))
            write(output, report)
            print(f"{side} {repeat}: eight cases validated", flush=True)
    comparisons = []
    for index in range(8):
        values = []
        names = set()
        for repeat in (1, 2):
            before, after = (measured[side, repeat]["measurements"][index] for side in ("before", "after"))
            names.update((before["name"], after["name"]))
            assert before["operations"] == after["operations"]
            values.append(dict(repeat=repeat, beforeRatio=before["asyncOverSync"], afterRatio=after["asyncOverSync"],
                asyncTimeChange=median_time(after) / median_time(before) - 1,
                normalizedRatioChange=after["asyncOverSync"] / before["asyncOverSync"] - 1,
                beforeUs=median_time(before) * 1000 / before["operations"], afterUs=median_time(after) * 1000 / after["operations"],
                beforeAllocatedBytes=statistics.median(s["AllocatedBytesPerOperation"] for s in before["asyncSamples"]),
                afterAllocatedBytes=statistics.median(s["AllocatedBytesPerOperation"] for s in after["asyncSamples"])))
        assert len(names) == 1
        comparisons.append(dict(name=names.pop(), observations=values,
            repeatedTimeRegression=all(v["asyncTimeChange"] > .10 for v in values),
            repeatedRatioRegression=all(v["normalizedRatioChange"] > .10 for v in values)))
    for name, digest in source.items():
        assert sha(ROOT / name) == digest, f"Production input changed during timing: {name}"
    for name, digest in frozen.items():
        assert sha(archive / name) == digest, name
    report.update(complete=True, completedUtc=datetime.now(timezone.utc).isoformat(), comparisons=comparisons)
    write(output, report)
    for row in comparisons:
        print(row["name"], "time change", "/".join(f"{r['asyncTimeChange']:+.1%}" for r in row["observations"]),
              "async/sync", "/".join(f"{r['afterRatio']:.3f}x" for r in row["observations"]))


if __name__ == "__main__":
    main()
