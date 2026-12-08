#!/usr/bin/env python3
"""Build Linux SQLite references and all codec/benchmark/diagnostic helpers.

The pinned SQLite source remains unmodified; native libraries are test-only.
"""
import argparse
from concurrent.futures import ThreadPoolExecutor
import hashlib
import json
import platform
import os
import subprocess
import sys

import build


def run(arguments):
    subprocess.run([str(arg) for arg in arguments], check=True, cwd=build.ROOT)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--helpers-only", action="store_true", help="Keep existing reference engines and rebuild benchmark helpers.")
    parser.add_argument("--jobs", type=int, default=min(4, os.cpu_count() or 1), help="Concurrent independent helper builds; benchmarks remain serial.")
    parser.add_argument("--only", nargs="+", help="With --helpers-only, rebuild selected helper folders (excluding codec).")
    args = parser.parse_args()
    if args.only and not args.helpers_only:
        parser.error("--only requires --helpers-only")
    if sys.platform != "linux":
        raise SystemExit("Run this reference builder on Linux.")
    provenance = build.validate_source()
    compiler = subprocess.check_output(["clang", "--version"], text=True).strip()
    common = ["-O3", "-DNDEBUG", "-fPIC"]
    retained = ["-DSQLITE_ENABLE_FTS4", "-DSQLITE_ENABLE_FTS5", "-DSQLITE_ENABLE_RTREE",
                "-DSQLITE_ENABLE_MATH_FUNCTIONS", "-DSQLITE_ENABLE_PERCENTILE"]
    source = build.VENDOR / "amalgamation"
    for profile, definitions in (() if args.helpers_only else (("default", []), ("enabled", retained))):
        target = build.OUTPUT / profile
        target.mkdir(parents=True, exist_ok=True)
        flags = common + definitions
        library = target / "libsqlite3.so"
        run(["clang", *flags, "-shared", source / "sqlite3.c", "-o", library, "-lm", "-ldl", "-lpthread"])
        run(["clang", *flags, source / "shell.c",
             source / "sqlite3.c", "-o", target / "sqlite3", "-lm", "-ldl", "-lpthread"])
        exported = subprocess.check_output(["nm", "-D", "--defined-only", str(library)], text=True)
        exports = [line.split()[-1] for line in exported.splitlines() if line.split()[-1].startswith("sqlite3")]
        if not exports:
            raise RuntimeError("No SQLite exports in the Linux reference library")
        build.capture(target, profile, flags, compiler, provenance, library_name=library.name, exports=exports)
        macros = subprocess.check_output(["clang", *flags, "-dM", "-E", str(source / "sqlite3.c")], text=True)
        (target / "macros.txt").write_text(macros, encoding="utf-8")
        print(f"Built and smoke-tested {profile}: {library}", flush=True)
    target = build.OUTPUT / "codec"
    target.mkdir(parents=True, exist_ok=True)
    helper = build.ROOT / "tools/native/codec-benchmark.c"
    library = target / "libsqlite3-codec.so"
    if not args.only:
        run(["clang", *common, "-shared", helper, "-o", library, "-lm", "-ldl", "-lpthread"])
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
    if args.only:
        unknown = set(args.only) - {item[0] for item in helpers}
        if unknown:
            parser.error(f"Unknown helper folders: {sorted(unknown)}")
        helpers = tuple(item for item in helpers if item[0] in args.only)
    helper_hashes = {p.name: hashlib.sha256(p.read_bytes()).hexdigest()
                     for p in sorted((build.ROOT / "tools/native").iterdir()) if p.suffix in (".c", ".h")}
    def compile_helper(item):
        folder, source_name, name, definitions = item
        target = build.OUTPUT / folder
        target.mkdir(parents=True, exist_ok=True)
        library = target / ("lib" + name + ".so")
        # Feature macros must precede the forced-included clock header. The
        # amalgamation normally defines _GNU_SOURCE before its own headers.
        flags = [*common, *definitions, "-D_GNU_SOURCE", "-shared",
                 "-include", str(build.ROOT / "tools/native/benchmark-clock.h")]
        run(["clang", *flags, build.ROOT / "tools/native" / source_name, "-o", library, "-lm", "-ldl", "-lpthread"])
        (target / "metadata.json").write_text(json.dumps({
            "sourceId": provenance["source_id"], "sqlite3CSha3_256": provenance["sqlite3_c_sha3_256"],
            "compiler": compiler, "flags": flags, "platform": platform.platform(), "architecture": platform.machine(),
            "vfs": "unix", "lockingStyle": "POSIX", "helperSource": source_name, "helpersSha256": helper_hashes,
            "librarySha256": hashlib.sha256(library.read_bytes()).hexdigest(),
            "boundary": "test-only original SQLite reference; no production SQLite dependency",
        }, indent=2) + "\n", encoding="utf-8")
        print(f"Built {folder}: {library}", flush=True)
    with ThreadPoolExecutor(max_workers=max(1, args.jobs)) as pool:
        list(pool.map(compile_helper, helpers))


if __name__ == "__main__":
    main()
