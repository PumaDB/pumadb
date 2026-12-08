#!/usr/bin/env python3
"""Run final M21 checks serially through the existing disk/process guard."""
import argparse
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys
import uuid

ROOT = Path(__file__).resolve().parents[1]
PROJECTS = ("PumaDB.Tests", "PumaDB.Data.Sqlite.Tests", "PumaDB.SqliteParityTests",
            "PumaDB.SamplesTests", "PumaDB.AsyncTests")
PARITY_FILTER = "TestCategory=SqliteFast|FullyQualifiedName~M19WalCrashEncodingTests|FullyQualifiedName~M19WalAbandonedWriterTests"


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("stage", choices=("build", "tests", "public", "performance", "companions", "deployment"))
    parser.add_argument("--prefix", required=True)
    parser.add_argument("--configurations", nargs="+", default=["Release", "Debug"])
    parser.add_argument("--projects", nargs="+", default=PROJECTS)
    parser.add_argument("--parity-filter", default=PARITY_FILTER)
    parser.add_argument("--baseline", default="artifacts/performance/m21-final-baseline-v2")
    parser.add_argument("--current", default="artifacts/performance/m21-final-current-v2")
    parser.add_argument("--selection", default="artifacts/m21-final/public-selection.json")
    parser.add_argument("--feed", default="artifacts/m21-final/package/feed")
    args = parser.parse_args()
    output = ROOT / "artifacts/m21-final" / (args.prefix + "-" + args.stage)
    output.mkdir(parents=True, exist_ok=False)
    receipt = output / "receipt.json"
    sources = {p.relative_to(ROOT).as_posix(): sha(p) for p in (ROOT / "src").rglob("*")
               if p.is_file() and p.suffix in (".cs", ".csproj", ".c", ".h") and not {"bin", "obj"}.intersection(p.parts)}
    report = dict(complete=False, configuration=vars(args), startedUtc=datetime.now(timezone.utc).isoformat(),
                  productionSources=sources, commands=[])
    def save():
        receipt.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    def run(name, command, settings=None):
        print(name, flush=True)
        folder = output / name
        scratch = (["--scratch", str(Path.home() / "pumadb/tmp" / ("m21-" + uuid.uuid4().hex[:8]))]
                   if os.name == "nt" else [])
        guarded = [sys.executable, "tools/run-disk-guarded.py", "--output", str(folder),
                   "--reserve-percent", "21", "--timeout", "21600", *scratch, "--", *map(str, command)]
        with (output / (name + ".log")).open("x", encoding="utf-8") as log:
            result = subprocess.run(guarded, cwd=ROOT, env=os.environ | (settings or {}), stdout=log, stderr=subprocess.STDOUT)
        proof = folder / "summary.json"
        report["commands"].append(dict(name=name, command=list(map(str, command)), settings=settings or {},
            exitCode=result.returncode, guard=proof.relative_to(ROOT).as_posix(), guardSha256=sha(proof)))
        save()
        if result.returncode:
            raise RuntimeError(f"{name} failed: {folder / 'run.log'}")
    save()
    if args.stage == "build":
        for config in args.configurations:
            run("build-" + config, ["dotnet", "build", "PumaDB.slnx", "-c", config,
                "--disable-build-servers", "-m:1", "-p:UseSharedCompilation=false", "-v:q"])
        run("inventories", [sys.executable, "tools/generate-inventories.py", "--artifacts-only"])
        run("provider-audit", [sys.executable, "tools/provider_reference.py", "verify", "--static-only"])
    elif args.stage in ("tests", "public"):
        selection = json.loads((ROOT / args.selection).read_text()) if args.stage == "public" else None
        if selection:
            report["publicSelection"] = dict(path=args.selection, sha256=sha(ROOT / args.selection))
        for config in args.configurations:
            jobs = [(p, args.parity_filter if p == "PumaDB.SqliteParityTests" else None, p) for p in args.projects]
            if selection:
                jobs = [("PumaDB.SqliteParityTests", group["filter"], group["name"]) for group in selection["groups"]]
            for project, filter_, label in jobs:
                name = config + "-" + label
                command = ["dotnet", "test", f"tests/{project}/{project}.csproj", "-c", config,
                    "--no-build", "--no-restore", "--logger", f"trx;LogFileName={name}.trx",
                    "--results-directory", str(output), "-m:1", "-nr:false", "-v:q"]
                if filter_:
                    command += ["--filter", filter_]
                run(name, command)
                report["commands"][-1]["engineSha256"] = sha(ROOT / f"tests/{project}/bin/{config}/net10.0/PumaDB.dll")
                report["commands"][-1]["trxSha256"] = sha(output / (name + ".trx"))
                save()
    elif args.stage == "performance":
        for suffix, tool, flags in (("full", "run-m15-foundations.py", []),
                ("common-untiered", "run-m18-common-control.py", ["--runtime", "untiered"]),
                ("common-default", "run-m18-common-control.py", ["--runtime", "default"])):
            prefix = args.prefix + "-" + suffix
            run(suffix, [sys.executable, "tools/" + tool, "--baseline", args.baseline,
                         "--current", args.current, "--prefix", prefix, *flags])
            run(suffix + "-report", [sys.executable, "tools/report-m15-foundations.py", "--prefix", prefix,
                "--allow-plan-changes", "--title", "M21 final " + suffix, "--overview", "performance-m21-final.md"])
        for mode in ("untiered", "default"):
            run("provider-controls-" + mode, [sys.executable, "tools/provider_candidate_compare.py",
                "--before", "artifacts/performance/m21-final-provider-baseline", "--after", "artifacts/performance/m21-final-provider-current",
                "--prefix", args.prefix + "-provider-controls-" + mode, "--engine-comparison",
                *(["--default-runtime"] if mode == "default" else [])])
        run("provider42", [sys.executable, "tools/provider_performance.py", "run", args.prefix + "-provider42", "--features"])
        run("provider42-report", [sys.executable, "tools/provider_performance.py", "report", args.prefix + "-provider42"])
        for repeat in (1, 2):
            run("async-" + str(repeat), ["dotnet", "benchmarks/PumaDB.AsyncBench/bin/Release/net10.0/PumaDB.AsyncBench.dll",
                ROOT / "benchmarks/results" / (args.prefix + "-async-" + str(repeat) + ".json")], {"DOTNET_TieredCompilation": "0"})
    elif args.stage == "companions":
        for runtime in ("untiered", "default"):
            run("lifecycle-" + runtime, [sys.executable, "tools/run-m17-preparation-lifecycle.py",
                "--baseline", args.baseline, "--current", args.current, "--prefix", args.prefix + "-lifecycle-" + runtime,
                "--runtime", runtime, "--harness", "artifacts/performance/m21-final-lifecycle-driver",
                "--title", "M21 final lifecycle", "--overview", "performance-m21-final.md"])
        run("memory-consumers", [sys.executable, "tools/run-m21-final-companions.py", "--baseline", args.baseline,
            "--current", args.current, "--prefix", args.prefix + "-memory"])
    else:
        run("provider-package", [sys.executable, "tools/verify-m20-package.py", "--feed", args.feed,
            "--output", str(output / "consumers/provider")])
        run("async-package", [sys.executable, "tools/package-m14.py", "--output", str(output / "consumers/async")])
        run("engine-package", [sys.executable, "tools/verify-m13-package.py", "--package",
            output / "consumers/async/packages/PumaDB.0.1.0-preview.m14.nupkg", "--output", output / "consumers/engine"])
    for path, digest in sources.items():
        assert sha(ROOT / path) == digest, path
    report.update(complete=True, completedUtc=datetime.now(timezone.utc).isoformat())
    save()


if __name__ == "__main__":
    main()
