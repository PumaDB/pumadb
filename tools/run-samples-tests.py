#!/usr/bin/env python3
"""Run the real sample tests and retain platform, source hashes, log and TRX counters."""
import argparse
from datetime import datetime, timezone
import hashlib
import json
from pathlib import Path
import platform
import subprocess
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--configuration", choices=("Debug", "Release"), default="Release")
    parser.add_argument("--output", type=Path, required=True, help="Fresh evidence directory")
    args = parser.parse_args()
    output = args.output.resolve()
    output.mkdir(parents=True, exist_ok=False)
    files = [ROOT / name for name in ("Directory.Build.props", "global.json", "PumaDB.slnx")]
    for folder in ("src/PumaDB", "samples", "tests/PumaDB.SamplesTests"):
        files.extend(p for p in (ROOT / folder).rglob("*") if p.is_file() and
                     not {"bin", "obj"}.intersection(p.parts) and p.suffix in (".cs", ".csproj", ".props", ".c", ".h", ".json"))
    sources = {p.relative_to(ROOT).as_posix(): digest(p) for p in sorted(files)}
    report = dict(schemaVersion=1, startedUtc=datetime.now(timezone.utc).isoformat(), complete=False,
                  platform=platform.platform(), architecture=platform.machine(), configuration=args.configuration,
                  sdk=subprocess.check_output(["dotnet", "--version"], cwd=ROOT, text=True).strip(),
                  runtimes=subprocess.check_output(["dotnet", "--list-runtimes"], cwd=ROOT, text=True).splitlines(),
                  sourceSha256=sources)
    command = ["dotnet", "test", "tests/PumaDB.SamplesTests/PumaDB.SamplesTests.csproj", "-c", args.configuration,
               "--nologo", "--disable-build-servers", "-m:1", "--logger", "trx;LogFileName=samples.trx", "--results-directory", str(output)]
    report["command"] = command
    print(f"Running {args.configuration} sample suite; log: {output / 'test.log'}", flush=True)
    with (output / "test.log").open("w", encoding="utf-8") as log:
        result = subprocess.run(command, cwd=ROOT, stdout=log, stderr=subprocess.STDOUT)
    report["exitCode"] = result.returncode
    trx = output / "samples.trx"
    if trx.exists():
        tree = ET.parse(trx)
        ns = {"t": "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"}
        report["counters"] = tree.find("t:ResultSummary/t:Counters", ns).attrib
        report["outcomes"] = {}
        for row in tree.findall("t:Results/t:UnitTestResult", ns):
            key = row.attrib["outcome"]
            report["outcomes"][key] = report["outcomes"].get(key, 0) + 1
        report["trxSha256"] = digest(trx)
    report["logSha256"] = digest(output / "test.log")
    report["unchangedDuringRun"] = all(digest(ROOT / p) == value for p, value in sources.items())
    report["complete"] = result.returncode == 0 and report.get("outcomes", {}).get("Passed", 0) > 0 and all(
        key == "Passed" for key in report.get("outcomes", {})) and report["unchangedDuringRun"]
    report["finishedUtc"] = datetime.now(timezone.utc).isoformat()
    (output / "summary.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({k: report.get(k) for k in ("complete", "exitCode", "counters", "outcomes")}))
    raise SystemExit(0 if report["complete"] else 1)


if __name__ == "__main__":
    main()
