#!/usr/bin/env python3
"""Retain the native driver disassembly beside the complete managed captures."""
import argparse
import hashlib
import json
import re
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--prefix", required=True)
    args = parser.parse_args()
    archive = ROOT / "artifacts/performance" / args.prefix
    proof = json.loads((archive / "provenance.json").read_text())
    folder = ROOT / "artifacts/performance" / (args.prefix + "-vfs-driver-code")
    binary = ROOT / "artifacts/native/vfs/libpumadb_vfs_bench.dylib"
    assert sha(binary) == proof["nativeFiles"][str(binary.relative_to(ROOT))]
    command = ["xcrun", "llvm-objdump", "--macho", "--disassemble", str(binary)]
    listing = folder / "native-vfs-assembly.txt"
    with listing.open("w") as output:
        subprocess.run(command, check=True, cwd=ROOT, stdout=output)
    version = subprocess.check_output(
        ["xcrun", "llvm-objdump", "--version"], text=True, cwd=ROOT)
    text = listing.read_text()
    evidence = [listing, binary, archive / "provenance.json",
                Path(__file__).resolve(), ROOT / "benchmarks/PumaDB.VfsBench/Program.cs",
                ROOT / "tools/native/vfs-benchmark.c",
                ROOT / "vendor/sqlite/amalgamation/sqlite3.c"]
    evidence.extend(ROOT / "vendor/sqlite/source/src" / name
                    for name in ("os_unix.c", "pager.c", "wal.c", "util.c", "vdbe.c"))
    extracts = {}
    for symbol in ("pumadb_vfs_run", "unixLock"):
        match = re.search(r"^_" + symbol + r":\n(.*?)(?=^_[^\n]+:\n|\Z)",
                          text, re.MULTILINE | re.DOTALL)
        assert match, symbol
        target = folder / (symbol + "-arm64.txt")
        target.write_text(match.group(0))
        extracts[symbol] = str(target.relative_to(ROOT))
        evidence.append(target)
    captures = []
    for suffix in ("record-code", "vfs-driver-code", "codecs-code"):
        path = ROOT / "benchmarks/results" / (args.prefix + "-" + suffix + "-codegen.json")
        capture = json.loads(path.read_text())
        assert capture["current"]["engineSha256"] == proof["engineSha256"]
        evidence.append(path)
        for run in capture["runs"]:
            for key in ("log", "consoleLog"):
                if key in run:
                    source = ROOT / run[key]
                    assert sha(source) == run[key + "Sha256"]
                    evidence.append(source)
        captures.append(dict(path=str(path.relative_to(ROOT)), runs=[
            dict(role=run["role"], scenarios=run["scenarios"], code=run["code"])
            for run in capture["runs"]]))
    result = dict(
        kind="m17-finish-code-comparison", engineSha256=proof["engineSha256"],
        command=command, llvmVersion=version, extracts=extracts, captures=captures,
        observations=[
            "Native mode 4 dispatch occurs before its xLock loop; managed Managed "
            "returns to IG03 and dispatches through its switch each iteration.",
            "Both drivers retain indirect method calls. Native unixLock tests the "
            "held level before its prologue; managed hot methods retain their frame.",
            "TryLock shrinks 436 to 96 bytes after slow-helper extraction; "
            "TryLockDatabaseShared shrinks 84 to 52 bytes. These are individual "
            "method sizes, not the total reachable slow-path code.",
            "Record EncodeCore individual/grouped listings retain 4404/5632 bytes "
            "and RecordBench.Managed retains 404 bytes. Equal size and unchanged "
            "encoder source do not prove identical CPU behavior.",
            "WriteNumeric retains a null validated size because the strict listing "
            "check fails; its reported footer alone is not a validated size.",
        ],
        caveat="Diagnostic code and source evidence only. No disassembly timing "
               "is acceptance, and no driver change or overhead subtraction "
               "is applied to the original 448 scenarios.",
        evidence={str(path.relative_to(ROOT)): sha(path) for path in evidence})
    destination = ROOT / "benchmarks/results" / (args.prefix + "-code-comparison.json")
    destination.write_text(json.dumps(result, indent=2) + "\n")
    print(json.dumps(dict(report=str(destination.relative_to(ROOT)),
                          extracts=extracts, verifiedFiles=len(result["evidence"])), indent=2))


if __name__ == "__main__":
    main()
