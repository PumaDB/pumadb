#!/usr/bin/env python3
"""Build a separate SQLite 3.54 provider oracle; preserve the shipping bundle and engine profiles."""
import ctypes
import hashlib
import json
import os
from pathlib import Path
import platform
import re
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools/native"))
import build


def main():
    provenance = build.validate_source()
    original = json.loads((ROOT / "artifacts/native/enabled/metadata.json").read_text())
    target = ROOT / "artifacts/native/provider-matched"
    target.mkdir(exist_ok=False)
    windows = os.name == "nt"; mac = platform.system() == "Darwin"
    compiler = "clang" if windows or mac else "cc"
    library = target / ("sqlite3.dll" if windows else "libsqlite3.dylib" if mac else "libsqlite3.so")
    # The ADO.NET metadata API requires these exports. Keep the shipping bundle's
    # foreign-key default while matching the engine oracle's source/compiler.
    flags = original["flags"] + ["-DSQLITE_ENABLE_COLUMN_METADATA", "-DSQLITE_DEFAULT_FOREIGN_KEYS=1"]
    command = [compiler, *flags, *(["-dynamiclib"] if mac else ["-shared"] if windows else ["-shared", "-fPIC"]),
               str(ROOT / "vendor/sqlite/amalgamation/sqlite3.c"), "-o", str(library),
               *([] if windows or mac else ["-lm", "-ldl", "-lpthread"])]
    subprocess.run(command, check=True)
    if windows:
        exports = re.findall(r"^\s*Name: (sqlite3\w*)$", subprocess.check_output(["llvm-readobj", "--coff-exports", str(library)], text=True), re.MULTILINE)
    else:
        output = subprocess.check_output(["nm", *(["-gU"] if mac else ["-D", "--defined-only"]), str(library)], text=True)
        exports = [line.split()[-1].removeprefix("_") for line in output.splitlines() if line.split()[-1].removeprefix("_").startswith("sqlite3")]
    assert "sqlite3_column_database_name" in exports and "sqlite3_column_origin_name" in exports
    build.capture(target, "provider-matched", flags, subprocess.check_output([compiler, "--version"], text=True).strip(), provenance,
                  library_name=library.name, exports=exports)
    metadata = target / "metadata.json"; record = json.loads(metadata.read_text())
    assert record["runtimeDefaults"]["foreign_keys"] == [[1]]
    record.update(librarySha256=hashlib.sha256(library.read_bytes()).hexdigest(), command=command,
                  baselineProfileSha256=hashlib.sha256((ROOT / "artifacts/native/enabled/metadata.json").read_bytes()).hexdigest(),
                  boundary="Separate provider attribution only: engine-oracle source/compiler plus column metadata and shipping-provider foreign-key default. Not the shipped Microsoft bundle or an original-448 replacement.")
    metadata.write_text(json.dumps(record, indent=2) + "\n")
    print(json.dumps({key:record[key] for key in ("profile", "sourceId", "flags", "librarySha256", "boundary")}, indent=2))


if __name__ == "__main__": main()
