#!/usr/bin/env python3
"""Build Windows x64 SQLite references and the portable codec oracle.

Uses LLVM-MinGW's clang/llvm-readobj on PATH. Reference helpers embed the pinned,
unmodified SQLite source, independently of the managed production engine.
"""
import argparse
import hashlib
import json
import platform
import re
import subprocess
import sys

import build


def run(arguments):
    subprocess.run([str(arg) for arg in arguments], check=True, cwd=build.ROOT)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--helpers-only", action="store_true", help="Keep existing reference engines and rebuild benchmark helpers.")
    args = parser.parse_args()
    if sys.platform != "win32" or platform.machine().lower() not in ("amd64", "x86_64"):
        raise SystemExit("This reference builder currently qualifies Windows x64 only.")
    provenance = build.validate_source()
    compiler = subprocess.check_output(["clang", "--version"], text=True).strip()
    common = ["-O3", "-DNDEBUG", "-DSQLITE_API=__declspec(dllexport)"]
    retained = ["-DSQLITE_ENABLE_FTS4", "-DSQLITE_ENABLE_FTS5", "-DSQLITE_ENABLE_RTREE",
                "-DSQLITE_ENABLE_MATH_FUNCTIONS", "-DSQLITE_ENABLE_PERCENTILE"]
    source = build.VENDOR / "amalgamation"
    for profile, definitions in (() if args.helpers_only else (("default", []), ("enabled", retained))):
        target = build.OUTPUT / profile
        target.mkdir(parents=True, exist_ok=True)
        flags = common + definitions
        library = target / "sqlite3.dll"
        run(["clang", *flags, "-shared", source / "sqlite3.c", "-o", library])
        run(["clang", *flags, "-municode", build.ROOT / "tools/native/windows-shell.c",
             source / "sqlite3.c", "-o", target / "sqlite3.exe"])
        exported = subprocess.check_output(["llvm-readobj", "--coff-exports", str(library)], text=True)
        exports = re.findall(r"^\s*Name: (sqlite3\w*)$", exported, re.MULTILINE)
        if not exports:
            raise RuntimeError("No SQLite exports in the Windows reference DLL")
        build.capture(target, profile, flags, compiler, provenance, library_name=library.name, exports=exports)
        macros = subprocess.check_output(["clang", *flags, "-dM", "-E", str(source / "sqlite3.c")], text=True)
        (target / "macros.txt").write_text(macros, encoding="utf-8")
        print(f"Built and smoke-tested {profile}: {library}", flush=True)
    target = build.OUTPUT / "codec"
    target.mkdir(parents=True, exist_ok=True)
    helper = build.ROOT / "tools/native/codec-benchmark.c"
    library = target / "sqlite3-codec.dll"
    run(["clang", *common, "-shared", helper, "-o", library])
    (target / "metadata.json").write_text(json.dumps({
        "sourceId": provenance["source_id"], "compiler": compiler, "flags": common,
        "platform": platform.platform(), "architecture": platform.machine(),
        "librarySha256": hashlib.sha256(library.read_bytes()).hexdigest(),
        "boundary": "test-only original SQLite codec oracle; no production SQLite dependency",
    }, indent=2) + "\n", encoding="utf-8")
    print(f"Built codec oracle: {library}", flush=True)
    helpers = (
        ("vfs", "vfs-benchmark.c", "pumadb_vfs_bench", []),
        ("pager", "pager-benchmark.c", "pumadb_pager_bench", retained[:3]),
        ("pager-workloads", "pager-workloads.c", "pumadb_pager_workloads", retained[:3]),
        ("pager-investigation", "pager-investigation.c", "pumadb_pager_investigation", retained[:3]),
        ("btree", "btree-benchmark.c", "pumadb_btree_bench", retained[:3]),
        ("sql", "sql-benchmark.c", "pumadb_sql_bench", retained[:3]),
        ("query", "query-benchmark.c", "pumadb_query_bench", retained),
        ("builtins", "builtins-benchmark.c", "pumadb_builtins_bench", retained),
        ("extensions", "extensions-benchmark.c", "pumadb_extensions_bench", retained),
        ("api", "api-benchmark.c", "pumadb_api_bench", retained),
        ("m15-diagnostics", "m15-diagnostics.c", "pumadb_m15_diagnostics", retained),
        ("m16-diagnostics", "m16-diagnostics.c", "pumadb_m16_diagnostics", retained),
    )
    helper_hashes = {p.name: hashlib.sha256(p.read_bytes()).hexdigest()
                     for p in sorted((build.ROOT / "tools/native").iterdir()) if p.suffix in (".c", ".h")}
    for folder, source_name, name, definitions in helpers:
        target = build.OUTPUT / folder
        target.mkdir(parents=True, exist_ok=True)
        library = target / (name + ".dll")
        flags = [*common, *definitions, "-shared", "-Wl,--export-all-symbols",
                 "-include", str(build.ROOT / "tools/native/benchmark-clock.h")]
        run(["clang", *flags, build.ROOT / "tools/native" / source_name, "-o", library])
        (target / "metadata.json").write_text(json.dumps({
            "sourceId": provenance["source_id"], "sqlite3CSha3_256": provenance["sqlite3_c_sha3_256"],
            "compiler": compiler, "flags": flags, "platform": platform.platform(), "architecture": platform.machine(),
            "vfs": "win32", "helperSource": source_name, "helpersSha256": helper_hashes,
            "librarySha256": hashlib.sha256(library.read_bytes()).hexdigest(),
            "boundary": "test-only original SQLite reference; no production SQLite dependency",
        }, indent=2) + "\n", encoding="utf-8")
        print(f"Built {folder}: {library}", flush=True)


if __name__ == "__main__":
    main()
