#!/usr/bin/env python3
"""Linux build, full tests, NativeAOT/trimmed smoke and paired benchmarks.

Run from a shell initialized with tools/linux/enter-env.sh. Each command
retains its full output and exit code under artifacts/linux/verification.
"""
import argparse
from datetime import datetime, timezone
import json
import os
from pathlib import Path
import platform
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[1]
OUTPUT = ROOT / "artifacts/linux/verification"
PORTABLE_CLASSES = (
    "PrimitiveTests", "ValueTests", "ValueOptimizationTests", "ValueNativeEncodingTests",
    "VarintNativeTests", "ChecksumOptimizationTests", "SqlParserTests", "PageCacheHashTests",
    "BtreeRecordComparerTests", "BaselineTests",
)
PARITY_METHODS = (
    "FinishingNamedReadersOwnsCleanupAndEnforcesBudgets",
    "FinishingAbortedReadersDiscardsPartialResultsAndClosesBothProviders",
    "ManagedEvalRunsNestedCommandsAtExpressionTimeAndPropagatesErrors",
    "NamedStatementsPreserveBindingsMetadataRowsAndReuse",
    "NamedStatementReferenceScheduleActuallyKeepsThreeReadersOpen",
    "LogicControlsPreserveConditionalHaltAndSourceLines",
    "LogicGrammarRejectsUnknownControlsTypesSortsAndMalformedHashes",
    "LogicReaderEnforcesByteRecordAndValueBounds",
    "LogicLabelsIncludeSkippedGoldensAndRemainFileLocal",
    "LogicRenderingMatchesOriginalSqliteAdapterConversions",
    "LogicSortsAndHashesRetainLexicalOrderAndDuplicates",
    "LogicHashThresholdCountAndGoldenFailuresAreNotIgnored",
)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("job", choices=("build", "test", "smoke", "aot", "benchmark", "benchmark-smoke", "profile", "all"))
    parser.add_argument("--helpers-only", action="store_true", help="For build: reuse already validated SQLite reference libraries/CLIs and rebuild helpers.")
    args = parser.parse_args()
    if sys.platform != "linux":
        parser.error("Use tools/verify-local.sh on macOS; this entry point validates Linux.")
    OUTPUT.mkdir(parents=True, exist_ok=True)
    env = dict(os.environ, PYTHONUTF8="1", DOTNET_CLI_TELEMETRY_OPTOUT="1",
               DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE="true")
    report = {"createdUtc": datetime.now(timezone.utc).isoformat(), "job": args.job,
              "platform": platform.platform(), "architecture": platform.machine(), "commands": []}

    def run(name, command, extra_env=None):
        command = [str(part) for part in command]
        log = OUTPUT / f"{name}.log"
        print(f"{name}: {' '.join(command)}", flush=True)
        with log.open("w", encoding="utf-8") as stream:
            result = subprocess.run(command, cwd=ROOT, env=env | (extra_env or {}),
                                    stdout=stream, stderr=subprocess.STDOUT)
        report["commands"].append({"name": name, "command": command, "exitCode": result.returncode,
                                   "log": log.relative_to(ROOT).as_posix()})
        (OUTPUT / f"{args.job}.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
        print("\n".join(log.read_text(encoding="utf-8", errors="replace").splitlines()[-18:]), flush=True)
        if result.returncode:
            raise SystemExit(result.returncode)

    if args.job in ("build", "all"):
        run("native", [sys.executable, ROOT / "tools/native/build-linux.py", *(["--helpers-only"] if args.helpers_only else [])])
        run("inventories", [sys.executable, ROOT / "tools/generate-inventories.py", "--artifacts-only"])
        for script in ("generate", "generate-functions", "generate-runtime", "generate-fts-unicode"):
            run(script, [sys.executable, ROOT / f"tools/parser/{script}.py", "--check",
                         *(["--verify-lemon"] if script == "generate" else [])])
        run("restore", ["dotnet", "restore", "PumaDB.slnx", "--disable-parallel"])
        run("build", ["dotnet", "build", "PumaDB.slnx", "-c", "Release", "--no-restore",
                      "--disable-build-servers", "-m:1", "-p:UseSharedCompilation=false"])
        run("engine-smoke", ["dotnet", ROOT / "tools/PumaDB.PlatformSmoke/bin/Release/net10.0/PumaDB.PlatformSmoke.dll"])
    if args.job in ("test", "all"):
        for name, project in (("engine", "PumaDB.Tests"), ("parity", "PumaDB.SqliteParityTests")):
            run(name, ["dotnet", "test", f"tests/{project}/{project}.csproj", "-c", "Release",
                       "--no-build", "--no-restore", "--results-directory", OUTPUT / "tests",
                       "--logger", f"trx;LogFileName={name}.trx"])
        run("parity-audit", [sys.executable, ROOT / "tests/PumaDB.SqliteParityTests/audit-results.py",
                             OUTPUT / "tests/parity.trx"])
    if args.job == "smoke":
        for name, project, selectors in (
            ("portable", "PumaDB.Tests", PORTABLE_CLASSES),
            ("parity-smoke", "PumaDB.SqliteParityTests", PARITY_METHODS),
        ):
            run(name, ["dotnet", "test", f"tests/{project}/{project}.csproj", "-c", "Release",
                       "--no-build", "--no-restore", "--filter",
                       "|".join(f"FullyQualifiedName~{item}" for item in selectors),
                       "--results-directory", OUTPUT / "tests", "--logger", f"trx;LogFileName={name}.trx"])
    benchmark = ["dotnet", ROOT / "benchmarks/PumaDB.PrimitiveBench/bin/Release/net10.0/PumaDB.PrimitiveBench.dll"]
    if args.job in ("benchmark", "all"):
        # Unique immutable archives retain both independent runs and all 448
        # original identities with both independent Linux timings.
        stamp = datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%S%fZ")
        prefix = f"linux-{stamp}"
        run("paired-benchmarks", [sys.executable, ROOT / "tools/run-m15-baseline.py", "--prefix", prefix,
                                  "--archive", f"artifacts/performance/{prefix}"])
        run("benchmark-report", [sys.executable, ROOT / "tools/report-m15-baseline.py", "--prefix", prefix])
    if args.job == "benchmark-smoke":
        run("primitive-benchmark", [*benchmark, OUTPUT / "primitives.json"], {"DOTNET_TieredCompilation": "0"})
    if args.job in ("aot", "all"):
        project = ROOT / "tools/PumaDB.PlatformSmoke/PumaDB.PlatformSmoke.csproj"
        for name, properties in (("aot", ["-p:PublishAot=true", "-p:IlcTreatWarningsAsErrors=true"]),
                                  ("trimmed", ["-p:PublishTrimmed=true"])):
            output = OUTPUT / name
            run(f"publish-{name}", ["dotnet", "publish", project, "-c", "Release", "-r", ("linux-arm64" if platform.machine() == "aarch64" else "linux-x64"),
                                   "--self-contained", "true", "--disable-build-servers", "-m:1",
                                   "-p:ILLinkTreatWarningsAsErrors=true", *properties, "-o", output])
            run(f"run-{name}", [output / "PumaDB.PlatformSmoke"])
    if args.job == "profile":
        # Profile output is distinct from performance evidence: tracing changes timing.
        run("eventpipe-profile", ["dotnet-trace", "collect", "--duration", "00:00:05",
                                  "--output", OUTPUT / "primitives.nettrace", "--",
                                  *benchmark, OUTPUT / "profile-primitives.json"],
            {"DOTNET_TieredCompilation": "0", "PUMADB_VARINT_ONLY": "1"})
    print(f"Linux {args.job} checks passed. Broader durability, stress and hardware qualification remain in M12.")


if __name__ == "__main__":
    main()
