#!/usr/bin/env python3
"""Small, frozen release watchlist; reuse original SQL harnesses without changing the 448 identities."""
import argparse
from datetime import datetime, timezone
import hashlib
import json
import math
import os
from pathlib import Path
import platform
import shutil
import statistics
import subprocess

ROOT = Path(__file__).resolve().parents[1]
# Deliberately retain the entire common SQL and indexed-write families. Query and
# extension filters select existing fixtures; their process history is a NEW baseline.
CASES = [
    ("sql", [], {}, 6),
    ("indexed-writes", ["--dml-long"], {}, 7),
    *[("query-" + q, ["--queries"], {"PUMADB_QUERY_ONLY": q}, 2)
      for q in ("scan", "aggregate", "sort_top100", "join")],
    ("fts", ["--extensions"], {"PUMADB_EXTENSIONS_ONLY": "fts4,fts5",
                              "PUMADB_EXTENSION_CASES": "term,update-changing"}, 4),
    ("rtree", ["--extensions"], {"PUMADB_EXTENSIONS_ONLY": "rtree",
                                "PUMADB_EXTENSION_CASES": "point,range,update-changing"}, 3),
]


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def now():
    return datetime.now(timezone.utc).isoformat()


def save(path, data):
    path.write_text(json.dumps(data, indent=2) + "\n", encoding="utf-8")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--prefix", required=True)
    parser.add_argument("--runtime", choices=("untiered", "default"), default="untiered")
    parser.add_argument("--engine", type=Path, help="Use a packaged engine in the frozen copy; never overwrite the workspace binary")
    parser.add_argument("--harness-archive", type=Path, help="Reuse an earlier frozen harness and runtime files; pair with --engine for a new engine")
    parser.add_argument("--compare", type=Path, help="A previous SAME host/runtime/watchlist manifest")
    args = parser.parse_args()
    if not args.prefix or any(c not in "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-_" for c in args.prefix):
        parser.error("prefix must be a simple file stem")
    archive = ROOT / "artifacts/performance" / args.prefix
    output = ROOT / "benchmarks/results" / (args.prefix + "-manifest.json")
    if archive.exists() or output.exists():
        parser.error("Preserve existing evidence; choose a fresh prefix")
    binary = args.harness_archive.resolve() if args.harness_archive else ROOT / "benchmarks/PumaDB.SqlBench/bin/Release/net10.0"
    shutil.copytree(binary, archive, ignore=shutil.ignore_patterns("*.log"))
    if args.engine:
        shutil.copy2(args.engine.resolve(), archive / "PumaDB.dll")
    sources = [p for p in (ROOT / "src/PumaDB").rglob("*") if p.is_file()
               and p.suffix in (".cs", ".csproj", ".c", ".h") and not {"bin", "obj"}.intersection(p.parts)]
    native = [p for p in (ROOT / "artifacts/native").glob("*/*")
              if p.is_file() and p.suffix in (".dll", ".so", ".dylib", ".json")]
    helpers = list((ROOT / "tools/native").glob("*.c")) + list((ROOT / "tools/native").glob("*.h"))
    proof = {p.relative_to(ROOT).as_posix(): digest(p) for p in sorted(sources + native + helpers)}
    frozen = {p.relative_to(archive).as_posix(): digest(p) for p in archive.rglob("*") if p.is_file()}
    report = dict(schemaVersion=1, kind="m13-recurring-v1", startedUtc=now(), complete=False,
                  platform=platform.platform(), architecture=platform.machine(), runtimePolicy=args.runtime,
                  sdk=subprocess.check_output(["dotnet", "--version"], text=True).strip(),
                  runtimes=subprocess.check_output(["dotnet", "--list-runtimes"], text=True).splitlines(),
                  engineSha256=digest(archive / "PumaDB.dll"), harnessSha256=digest(archive / "PumaDB.SqlBench.dll"),
                  engineOverride=str(args.engine) if args.engine else None,
                  harnessArchive=str(args.harness_archive) if args.harness_archive else None,
                  runnerSha256=digest(Path(__file__)), sourceAndNativeFiles=proof, archiveFiles=frozen,
                  nativeMetadata=json.loads((ROOT / "artifacts/native/enabled/metadata.json").read_text()),
                  method="28 scenarios; two processes per family; reverse family order in second sweep. Existing 3/4 warmups and 7 alternating pairs. Filtered histories are a new baseline. Setup/result checks are outside timing. Foreground-only writes, not checkpoint-inclusive. Batch dispersion is NOT transaction p95; see M12/M17 companion latency/I/O qualification.",
                  runs=[], measurements=[])
    save(output, report)
    env = {k: v for k, v in os.environ.items() if not k.startswith(("PUMADB_", "DOTNET_Tiered"))}
    env["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1"
    if args.runtime == "untiered":
        env["DOTNET_TieredCompilation"] = "0"
    for repeat in (1, 2):
        for family, flags, settings, expected in (CASES if repeat == 1 else reversed(CASES)):
            path = ROOT / "benchmarks/results" / f"{args.prefix}-{family}-{repeat}.json"
            if path.exists():
                raise RuntimeError(f"Preserve existing report: {path}")
            log = archive / f"{family}-{repeat}.log"
            command = ["dotnet", str(archive / "PumaDB.SqlBench.dll"), *flags, str(path)]
            with log.open("x", encoding="utf-8") as stream:
                subprocess.run(command, cwd=ROOT, env=env | settings, stdout=stream, stderr=subprocess.STDOUT, check=True)
            data = json.loads(path.read_text())
            assert data["managedAssemblySha256"] == report["engineSha256"]
            assert len(data["measurements"]) == expected, (family, len(data["measurements"]))
            for row in data["measurements"]:
                assert row.get("status", "measured") == "measured" and not row.get("error"), row
                n, m = row["native"], row["managed"]
                assert n["elapsedMs"] > 0 and m["elapsedMs"] > 0
                assert math.isclose(row["slowdown"], m["elapsedMs"] / n["elapsedMs"], rel_tol=1e-9)
                identity = "/".join(str(row.get(k, "")) for k in ("module", "workload", "phase", "durability"))
                def spread(values):
                    median = statistics.median(values)
                    return dict(minimumMs=min(values), maximumMs=max(values), medianMs=median,
                                medianAbsoluteDeviationMs=statistics.median(abs(x - median) for x in values))
                report["measurements"].append(dict(family=family, identity=identity, repeat=repeat,
                    slowdown=row["slowdown"], nativeMs=n["elapsedMs"], managedMs=m["elapsedMs"],
                    nativeDispersion=spread(n["samplesMs"]), managedDispersion=spread(m["samplesMs"]),
                    report=path.relative_to(ROOT).as_posix()))
            report["runs"].append(dict(family=family, repeat=repeat, command=command, environment=settings,
                report=path.relative_to(ROOT).as_posix(), sha256=digest(path), logSha256=digest(log)))
            save(output, report)
            print(f"{family} repeat {repeat}: {expected} validated", flush=True)
    for name, sha in proof.items():
        assert digest(ROOT / name) == sha, f"Input changed during timing: {name}"
    for name, sha in frozen.items():
        assert digest(archive / name) == sha, f"Frozen binary changed: {name}"
    if args.compare:
        prior = json.loads(args.compare.read_text())
        for field in ("kind", "platform", "architecture", "runtimePolicy", "sdk", "runtimes", "harnessSha256"):
            assert prior[field] == report[field], f"Not comparable: {field}"
        assert prior["complete"]
        old_runs = {(r["family"], r["repeat"]): r for r in prior["runs"]}
        for run in report["runs"]:
            anchor = old_runs[(run["family"], run["repeat"])]
            assert anchor["environment"] == run["environment"], "Workload filter/runtime controls changed"
            assert digest(ROOT / anchor["report"]) == anchor["sha256"], "Prior raw report changed"
        native_names = [n for n in proof if n.startswith(("artifacts/native/", "tools/native/"))]
        assert all(prior["sourceAndNativeFiles"].get(n) == proof[n] for n in native_names), "Native reference drift"
        old = {(r["family"], r["identity"], r["repeat"]): r for r in prior["measurements"]}
        assert len(old) == len(report["measurements"])
        budget = .30 if platform.system() == "Linux" else .10
        flags = {}
        for row in report["measurements"]:
            key = (row["family"], row["identity"], row["repeat"])
            before = old[key]
            if row["slowdown"] > before["slowdown"] * (1 + budget):
                flags.setdefault(key[:2], []).append(dict(repeat=key[2], ratioChange=row["slowdown"] / before["slowdown"] - 1,
                    managedTimeChange=row["managedMs"] / before["managedMs"] - 1))
        report["comparison"] = dict(anchor=str(args.compare), sha256=digest(args.compare), budget=budget,
            repeatedCandidates=[dict(family=k[0], identity=k[1], observations=v) for k, v in flags.items() if len(v) == 2],
            disposition="Investigation required, not an automatic performance attribution. Shared CI is informational.")
    report.update(complete=True, completedUtc=now(), scenarioCount=sum(c[3] for c in CASES))
    save(output, report)
    print(f"{report['scenarioCount']} scenarios complete: {output}")


if __name__ == "__main__":
    main()
