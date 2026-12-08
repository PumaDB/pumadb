#!/usr/bin/env python3
"""Build the two pinned, unmodified macOS reference engines and capture their ABI/config."""
import argparse
import ctypes
import hashlib
import json
import platform
import subprocess
import sys
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
VENDOR = ROOT / "vendor/sqlite"
OUTPUT = ROOT / "artifacts/native"


def validate_source():
    provenance = json.loads((VENDOR / "upstream.json").read_text())
    for item in provenance["archives"]:
        archive = VENDOR / item["archive"]
        content = archive.read_bytes()
        assert len(content) == item["bytes"], str(archive)
        assert hashlib.sha3_256(content).hexdigest() == item["sha3_256"], str(archive)
        with zipfile.ZipFile(archive) as z:
            assert z.testzip() is None
            for entry in z.infolist():
                if entry.is_dir():
                    continue
                relative = Path(*Path(entry.filename).parts[1:])
                path = VENDOR / item["directory"] / relative
                assert path.read_bytes() == z.read(entry), f"Modified upstream source: {path}"
    assert hashlib.sha3_256((VENDOR / "amalgamation/sqlite3.c").read_bytes()).hexdigest() == provenance["sqlite3_c_sha3_256"]
    return provenance


def query(lib, db, sql):
    statement = ctypes.c_void_p()
    rc = lib.sqlite3_prepare_v2(db, sql.encode(), -1, ctypes.byref(statement), None)
    if rc:
        raise RuntimeError(f"prepare {rc}: {sql}")
    result = []
    try:
        while True:
            rc = lib.sqlite3_step(statement)
            if rc == 101:
                return result
            if rc != 100:
                raise RuntimeError(f"step {rc}: {sql}")
            row = []
            for i in range(lib.sqlite3_column_count(statement)):
                kind = lib.sqlite3_column_type(statement, i)
                if kind == 5:
                    row.append(None)
                elif kind == 1:
                    row.append(lib.sqlite3_column_int64(statement, i))
                elif kind == 2:
                    row.append(lib.sqlite3_column_double(statement, i))
                else:
                    n = lib.sqlite3_column_bytes(statement, i)
                    p = lib.sqlite3_column_text(statement, i)
                    row.append(ctypes.string_at(p, n).decode())
            result.append(row)
    finally:
        lib.sqlite3_finalize(statement)


def capture(path, name, flags, compiler, provenance, *, library_name="libsqlite3.dylib", exports=None):
    lib = ctypes.CDLL(str(path / library_name))
    for symbol in ("sqlite3_libversion", "sqlite3_sourceid"):
        getattr(lib, symbol).restype = ctypes.c_char_p
    lib.sqlite3_column_int64.restype = ctypes.c_int64
    lib.sqlite3_column_double.restype = ctypes.c_double
    lib.sqlite3_column_text.restype = ctypes.c_void_p
    db = ctypes.c_void_p()
    assert lib.sqlite3_open(b":memory:", ctypes.byref(db)) == 0
    try:
        assert lib.sqlite3_sourceid().decode() == provenance["source_id"]
        record = {
            "profile": name, "version": lib.sqlite3_libversion().decode(),
            "sourceId": lib.sqlite3_sourceid().decode(), "flags": flags,
            "compiler": compiler, "platform": platform.platform(), "architecture": platform.machine(),
            "compileOptions": query(lib, db, "PRAGMA compile_options"),
            "functions": query(lib, db, "SELECT name,builtin,type,enc,narg,flags FROM pragma_function_list ORDER BY 1,5,4"),
            "modules": query(lib, db, "SELECT name FROM pragma_module_list ORDER BY 1"),
            "pragmas": query(lib, db, "SELECT name FROM pragma_pragma_list ORDER BY 1"),
            "runtimeDefaults": {},
        }
        for pragma in ("foreign_keys", "recursive_triggers", "synchronous", "journal_mode", "auto_vacuum", "page_size", "cache_size", "threads", "trusted_schema", "fullfsync", "checkpoint_fullfsync", "wal_autocheckpoint", "locking_mode", "read_uncommitted", "temp_store"):
            record["runtimeDefaults"][pragma] = query(lib, db, "PRAGMA " + pragma)
        record["smoke"] = query(lib, db, "SELECT json_valid('{\"a\":1}'),typeof(jsonb('{}')),row_number() OVER (),unistr('\\0041')")
        if name == "enabled":
            for module, spec, insert, predicate in (("fts4", "body", "'hello world'", "body MATCH 'hello'"), ("fts5", "body", "'hello world'", "t MATCH 'hello'"), ("rtree", "id,x1,x2", "1,0,2", "x1<=1 AND x2>=1")):
                query(lib, db, f"CREATE VIRTUAL TABLE t USING {module}({spec})")
                query(lib, db, f"INSERT INTO t VALUES({insert})")
                assert query(lib, db, f"SELECT count(*) FROM t WHERE {predicate}") == [[1]]
                query(lib, db, "DROP TABLE t")
        if exports is None:
            exported = subprocess.check_output(["nm", "-gU", str(path / library_name)], text=True)
            exports = [line.split()[-1].removeprefix("_") for line in exported.splitlines() if line.split()[-1].startswith("_sqlite3")]
        record["exports"] = sorted(exports)
        (path / "metadata.json").write_text(json.dumps(record, indent=2) + "\n")
    finally:
        assert lib.sqlite3_close(db) == 0


def build_api(provenance, compiler, flags):
    api = OUTPUT / "api"
    api.mkdir(parents=True, exist_ok=True)
    source = ROOT / "tools/native/api-benchmark.c"
    library = api / "libpumadb_api_bench.dylib"
    subprocess.run(["xcrun", "clang", *flags, str(source), "-o", str(library)], check=True)
    (api / "metadata.json").write_text(json.dumps({"sourceId": provenance["source_id"], "compiler": compiler, "flags": flags, "helperSourceSha256": hashlib.sha256(source.read_bytes()).hexdigest(), "librarySha256": hashlib.sha256(library.read_bytes()).hexdigest()}, indent=2) + "\n")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--validate-only", action="store_true")
    parser.add_argument("--api-only", action="store_true", help="Validate upstream and rebuild only the API benchmark helper.")
    parser.add_argument("--extensions-only", action="store_true", help="Validate upstream and rebuild only the extension benchmark helper.")
    args = parser.parse_args()
    provenance = validate_source()
    if args.validate_only:
        print("Verified archives, CRCs and every extracted upstream file.")
        return
    if sys.platform != "darwin":
        raise SystemExit("The current development harness targets local macOS only.")
    compiler = subprocess.check_output(["xcrun", "clang", "--version"], text=True).strip()
    retained_definitions = ["-DSQLITE_ENABLE_FTS4", "-DSQLITE_ENABLE_FTS5", "-DSQLITE_ENABLE_RTREE", "-DSQLITE_ENABLE_MATH_FUNCTIONS", "-DSQLITE_ENABLE_PERCENTILE"]
    query_flags = ["-O3", "-DNDEBUG", *retained_definitions, "-dynamiclib"]
    extension = OUTPUT / "extensions"
    extension.mkdir(parents=True, exist_ok=True)
    extension_source = ROOT / "tools/native/extensions-benchmark.c"
    extension_library = extension / "libpumadb_extensions_bench.dylib"
    subprocess.run(["xcrun", "clang", *query_flags, str(extension_source), "-o", str(extension_library)], check=True)
    (extension / "metadata.json").write_text(json.dumps({"sourceId": provenance["source_id"], "compiler": compiler, "flags": query_flags, "helperSourceSha256": hashlib.sha256(extension_source.read_bytes()).hexdigest(), "librarySha256": hashlib.sha256(extension_library.read_bytes()).hexdigest()}, indent=2) + "\n")
    if args.extensions_only:
        print("Verified upstream sources and built the extension reference helper.")
        return
    build_api(provenance, compiler, query_flags)
    if args.api_only:
        print("Verified upstream sources and built the API reference helper.")
        return
    query = OUTPUT / "query"
    query.mkdir(parents=True, exist_ok=True)
    query_source = ROOT / "tools/native/query-benchmark.c"
    query_library = query / "libpumadb_query_bench.dylib"
    subprocess.run(["xcrun", "clang", *query_flags, str(query_source), "-o", str(query_library)], check=True)
    (query / "metadata.json").write_text(json.dumps({"sourceId": provenance["source_id"], "compiler": compiler,
        "flags": query_flags, "helperSourceSha256": hashlib.sha256(query_source.read_bytes()).hexdigest(),
        "librarySha256": hashlib.sha256(query_library.read_bytes()).hexdigest()}, indent=2) + "\n")
    builtins = OUTPUT / "builtins"
    builtins.mkdir(parents=True, exist_ok=True)
    builtins_source = ROOT / "tools/native/builtins-benchmark.c"
    builtins_library = builtins / "libpumadb_builtins_bench.dylib"
    subprocess.run(["xcrun", "clang", *query_flags, str(builtins_source), "-o", str(builtins_library)], check=True)
    (builtins / "metadata.json").write_text(json.dumps({"sourceId": provenance["source_id"], "compiler": compiler,
        "flags": query_flags, "helperSourceSha256": hashlib.sha256(builtins_source.read_bytes()).hexdigest(),
        "includedHelperSourceSha256": hashlib.sha256(query_source.read_bytes()).hexdigest(),
        "librarySha256": hashlib.sha256(builtins_library.read_bytes()).hexdigest()}, indent=2) + "\n")
    source = VENDOR / "amalgamation"
    for name, definitions in (("default", []), ("enabled", retained_definitions)):
        target = OUTPUT / name
        target.mkdir(parents=True, exist_ok=True)
        flags = ["-O3", "-DNDEBUG", *definitions]
        command = ["xcrun", "clang", *flags, "-I", str(source)]
        subprocess.run([*command, "-dynamiclib", str(source / "sqlite3.c"), "-o", str(target / "libsqlite3.dylib")], check=True)
        subprocess.run([*command, str(source / "shell.c"), str(source / "sqlite3.c"), "-o", str(target / "sqlite3")], check=True)
        macros = subprocess.check_output([*command, "-dM", "-E", str(source / "sqlite3.c")], text=True)
        (target / "macros.txt").write_text(macros)
        capture(target, name, flags, compiler, provenance)
        print(f"Built and smoke-tested {name}: {target.relative_to(ROOT)}")
    codec = OUTPUT / "codec"
    codec.mkdir(parents=True, exist_ok=True)
    subprocess.run(["xcrun", "clang", "-O3", "-DNDEBUG", "-dynamiclib",
                    str(ROOT / "tools/native/codec-benchmark.c"), "-o", str(codec / "libsqlite3-codec.dylib")], check=True)
    print(f"Built internal codec oracle: {codec.relative_to(ROOT)}")
    vfs = OUTPUT / "vfs"
    vfs.mkdir(parents=True, exist_ok=True)
    vfs_flags = ["-O3", "-DNDEBUG", "-dynamiclib"]
    vfs_helper = ROOT / "tools/native/vfs-benchmark.c"
    vfs_library = vfs / "libpumadb_vfs_bench.dylib"
    subprocess.run(["xcrun", "clang", *vfs_flags, str(vfs_helper), "-o", str(vfs_library)], check=True)
    (vfs / "metadata.json").write_text(json.dumps({
        "sourceId": provenance["source_id"], "sqlite3CSha3_256": provenance["sqlite3_c_sha3_256"],
        "compiler": compiler, "flags": vfs_flags, "platform": platform.platform(), "architecture": platform.machine(),
        "vfs": "unix-posix", "boundary": "test-only original SQLite VFS positional I/O, file metadata and lock batches; no production SQLite dependency",
        "helpersSha256": {"vfs-benchmark.c": hashlib.sha256(vfs_helper.read_bytes()).hexdigest()},
        "librarySha256": hashlib.sha256(vfs_library.read_bytes()).hexdigest(),
    }, indent=2) + "\n")
    print(f"Built VFS oracle: {vfs.relative_to(ROOT)}")
    pager = OUTPUT / "pager"
    pager.mkdir(parents=True, exist_ok=True)
    pager_flags = ["-O3", "-DNDEBUG", "-DSQLITE_ENABLE_FTS4", "-DSQLITE_ENABLE_FTS5", "-DSQLITE_ENABLE_RTREE", "-dynamiclib"]
    subprocess.run(["xcrun", "clang", *pager_flags, str(ROOT / "tools/native/pager-benchmark.c"),
                    "-o", str(pager / "libpumadb_pager_bench.dylib")], check=True)
    (pager / "metadata.json").write_text(json.dumps({"sourceId": provenance["source_id"], "compiler": compiler,
        "flags": pager_flags, "boundary": "test-only internal Btree/Pager shim; no production SQLite dependency"}, indent=2) + "\n")
    print(f"Built internal pager oracle: {pager.relative_to(ROOT)}")
    workloads = OUTPUT / "pager-workloads"
    workloads.mkdir(parents=True, exist_ok=True)
    subprocess.run(["xcrun", "clang", *pager_flags, str(ROOT / "tools/native/pager-workloads.c"),
                    "-o", str(workloads / "libpumadb_pager_workloads.dylib")], check=True)
    (workloads / "metadata.json").write_text(json.dumps({"sourceId": provenance["source_id"], "compiler": compiler,
        "flags": pager_flags, "boundary": "test-only multi-page Btree/Pager shim; no production SQLite dependency",
        "helpersSha256": {name: hashlib.sha256((ROOT / "tools/native" / name).read_bytes()).hexdigest()
                          for name in ("pager-workloads.c", "pager-investigation.c", "pager-benchmark.c")}}, indent=2) + "\n")
    print(f"Built multi-page pager oracle: {workloads.relative_to(ROOT)}")

    btree = OUTPUT / "btree"
    btree.mkdir(parents=True, exist_ok=True)
    subprocess.run(["xcrun", "clang", *pager_flags, str(ROOT / "tools/native/btree-benchmark.c"),
                    "-o", str(btree / "libpumadb_btree_bench.dylib")], check=True)
    (btree / "metadata.json").write_text(json.dumps({"sourceId": provenance["source_id"], "compiler": compiler,
        "flags": pager_flags, "boundary": "test-only Btree cursor/seek/insert/payload shim with caller-buffer and owned-payload controls; no production SQLite dependency",
        "librarySha256": hashlib.sha256((btree / "libpumadb_btree_bench.dylib").read_bytes()).hexdigest(),
        "helpersSha256": {name: hashlib.sha256((ROOT / "tools/native" / name).read_bytes()).hexdigest()
                          for name in ("btree-benchmark.c", "btree-index-benchmark.c", "pager-benchmark.c")}}, indent=2) + "\n")
    print(f"Built B-tree oracle: {btree.relative_to(ROOT)}")


    sql = OUTPUT / "sql"
    sql.mkdir(parents=True, exist_ok=True)
    subprocess.run(["xcrun", "clang", *pager_flags, str(ROOT / "tools/native/sql-benchmark.c"),
                    "-o", str(sql / "libpumadb_sql_bench.dylib")], check=True)
    (sql / "metadata.json").write_text(json.dumps({"sourceId": provenance["source_id"], "compiler": compiler,
        "flags": pager_flags, "boundary": "test-only original SQLite prepare/bind/step/reset batch API; no production dependency",
        "librarySha256": hashlib.sha256((sql / "libpumadb_sql_bench.dylib").read_bytes()).hexdigest(),
        "helpersSha256": {name: hashlib.sha256((ROOT / "tools/native" / name).read_bytes()).hexdigest()
                          for name in ("sql-benchmark.c", "prepare-benchmark.c", "execution-benchmark.c", "dml-benchmark.c", "maintenance-benchmark.c")}}, indent=2) + "\n")
    print(f"Built SQL benchmark oracle: {sql.relative_to(ROOT)}")


if __name__ == "__main__":
    main()
