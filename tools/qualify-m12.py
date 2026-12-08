#!/usr/bin/env python3
"""Reproducible M12 functional qualification on the current host.

Initialize tools/windows/enter-env.ps1 or tools/linux/enter-env.sh as appropriate.
Native references must already be built. Run performance separately after all
test/build processes have exited; fuzz/stress wall times are not benchmarks.
"""
import argparse
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import platform
import subprocess
import sys
import time
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
DOMAINS = ("sql", "pages", "wal", "json", "jsonb", "extensions")
SEEDS = (12012, 12107)


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("job", choices=("environment", "build", "test", "fuzz", "deployment", "all"))
    parser.add_argument("--output", required=True)
    parser.add_argument("--configuration", choices=("Debug", "Release", "both"), default="both")
    parser.add_argument("--fuzz-cases", type=int, default=256)
    args = parser.parse_args()
    output = (ROOT / args.output).resolve()
    output.mkdir(parents=True, exist_ok=True)
    report_path = output / (args.job + ".json")
    if report_path.exists():
        parser.error(f"Preserve previous evidence: {report_path}")
    env = {k: v for k, v in os.environ.items() if not k.startswith("PUMADB_")}
    env.update(DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE="true", PYTHONUTF8="1")
    report = dict(startedUtc=datetime.now(timezone.utc).isoformat(), platform=platform.platform(),
                  architecture=platform.machine(), job=args.job, commands=[], complete=False,
                  productionSources={p.relative_to(ROOT).as_posix(): digest(p) for p in sorted((ROOT / "src/PumaDB").rglob("*"))
                                     if p.is_file() and p.suffix in (".cs", ".csproj", ".c", ".h") and not {"bin", "obj"}.intersection(p.parts)})

    def save():
        report_path.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")

    def run(name, command, timeout=1800, extra_env=None):
        command = list(map(str, command))
        log = output / (name + ".log")
        print(name, flush=True)
        start = time.monotonic()
        with log.open("w", encoding="utf-8") as stream:
            try:
                result = subprocess.run(command, cwd=ROOT, env=env | (extra_env or {}),
                                        stdout=stream, stderr=subprocess.STDOUT, timeout=timeout)
                code = result.returncode
            except subprocess.TimeoutExpired:
                code = -999
        record = dict(name=name, command=command, exitCode=code, elapsedSeconds=time.monotonic() - start,
                      log=log.relative_to(ROOT).as_posix(), logSha256=digest(log))
        report["commands"].append(record)
        save()
        print("\n".join(log.read_text(encoding="utf-8", errors="replace").splitlines()[-8:]), flush=True)
        if code:
            raise SystemExit(f"{name} failed ({code}); evidence: {log}")
        return record

    save()
    if args.job in ("environment", "all"):
        # --info probes workload/SCM state that the restricted Windows SSH
        # account cannot inspect. Enumerate the actual SDK/runtime separately.
        run("dotnet", ["dotnet", "--version"])
        run("dotnet-sdks", ["dotnet", "--list-sdks"])
        run("dotnet-runtimes", ["dotnet", "--list-runtimes"])
        run("git", ["git", "status", "--short"])
        run("compiler", ["clang", "--version"])
        if sys.platform == "win32":
            run("hardware-filesystem", [sys.executable, "tools/windows/platform-info.py"])
        elif sys.platform == "darwin":
            run("os", ["sw_vers"])
            run("hardware", ["sysctl", "machdep.cpu.brand_string", "hw.memsize", "hw.ncpu"])
            run("filesystem", ["df", "-h", str(ROOT)])
            run("filesystem-detail", ["diskutil", "info", "/System/Volumes/Data"])
        else:
            run("hardware", ["lscpu"])
            run("filesystem", ["findmnt", "-T", str(ROOT), "-o", "SOURCE,FSTYPE,OPTIONS,SIZE,AVAIL"])
            run("os", ["cat", "/etc/os-release"])
    configurations = ("Debug", "Release") if args.configuration == "both" else (args.configuration,)
    if args.job in ("build", "all"):
        for config in configurations:
            run("build-" + config, ["dotnet", "build", "PumaDB.slnx", "-c", config,
                                    "--disable-build-servers", "-m:1", "-p:UseSharedCompilation=false"])
    if args.job in ("test", "all"):
        for config in configurations:
            for name, project in (("engine", "PumaDB.Tests"), ("parity", "PumaDB.SqliteParityTests")):
                stem = name + "-" + config
                run(stem, ["dotnet", "test", f"tests/{project}/{project}.csproj", "-c", config,
                           "--no-build", "--no-restore", "--blame-hang-timeout", "5m",
                           "--results-directory", output / "tests", "--logger", f"trx;LogFileName={stem}.trx"])
                trx = output / "tests" / (stem + ".trx")
                tree = ET.parse(trx)
                ns = {"t": "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"}
                report.setdefault("tests", {})[stem] = dict(counters=tree.find(".//t:Counters", ns).attrib,
                    trxSha256=digest(trx),
                    skipped=[{"name": r.attrib["testName"], "reason": " ".join(r.itertext()).strip()}
                             for r in tree.findall(".//t:UnitTestResult", ns) if r.attrib.get("outcome") == "NotExecuted"])
                save()
                if name == "parity":
                    run("parity-audit-" + config, [sys.executable, "tests/PumaDB.SqliteParityTests/audit-results.py", trx])
    if args.job in ("fuzz", "all"):
        worker = ROOT / "tools/PumaDB.QualificationWorker/bin/Release/net10.0/PumaDB.QualificationWorker.dll"
        for seed in SEEDS:
            for domain in DOMAINS:
                name = f"fuzz-{domain}-{seed}"
                evidence = output / name
                run(name, ["dotnet", worker, domain, seed, args.fuzz_cases, evidence], timeout=120,
                    extra_env={"DOTNET_GCHeapHardLimit": "0x20000000"})
                report.setdefault("fuzz", []).append(json.loads((evidence / "result.json").read_text()))
                save()
    if args.job in ("deployment", "all"):
        rid = ("win" if sys.platform == "win32" else "osx" if sys.platform == "darwin" else "linux") + ("-arm64" if platform.machine().lower() in ("arm64", "aarch64") else "-x64")
        project = ROOT / "tools/PumaDB.PlatformSmoke/PumaDB.PlatformSmoke.csproj"
        run("jit-smoke", ["dotnet", project.parent / "bin/Release/net10.0/PumaDB.PlatformSmoke.dll"])
        for mode, properties in (("aot", ["-p:PublishAot=true", "-p:IlcTreatWarningsAsErrors=true"]), ("trimmed", ["-p:PublishTrimmed=true"])):
            target = output / mode
            run("publish-" + mode, ["dotnet", "publish", project, "-c", "Release", "-r", rid,
                "--self-contained", "true", "--disable-build-servers", "-m:1", "-p:ILLinkTreatWarningsAsErrors=true", *properties, "-o", target])
            exe = target / ("PumaDB.PlatformSmoke.exe" if sys.platform == "win32" else "PumaDB.PlatformSmoke")
            run("run-" + mode, [exe])
            report.setdefault("deployments", {})[mode] = dict(rid=rid, files={p.name: digest(p) for p in sorted(target.iterdir()) if p.is_file()})
            save()
    report["complete"] = True
    report["completedUtc"] = datetime.now(timezone.utc).isoformat()
    save()
    print(f"M12 {args.job} passed: {report_path}", flush=True)


if __name__ == "__main__":
    main()
