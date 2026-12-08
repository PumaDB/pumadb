#!/usr/bin/env python3
"""Probe this Windows account's native SQLite WAL/filesystem/process access.

This validates the reference engine and host permissions, not PumaDB's VFS.
"""
import ctypes
import hashlib
import json
from pathlib import Path
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[2]


def main():
    if sys.platform != "win32":
        raise SystemExit("This host-permissions smoke check targets Windows.")
    library = ROOT / "artifacts/native/enabled/sqlite3.dll"
    shell = library.with_name("sqlite3.exe")
    native = ctypes.CDLL(str(library))
    native.sqlite3_open.argtypes = [ctypes.c_char_p, ctypes.POINTER(ctypes.c_void_p)]
    native.sqlite3_exec.argtypes = [ctypes.c_void_p, ctypes.c_char_p, ctypes.c_void_p,
                                  ctypes.c_void_p, ctypes.c_void_p]
    native.sqlite3_close.argtypes = [ctypes.c_void_p]
    native.sqlite3_errmsg.argtypes = [ctypes.c_void_p]
    native.sqlite3_errmsg.restype = ctypes.c_char_p
    native.sqlite3_sourceid.restype = ctypes.c_char_p
    provenance = json.loads((ROOT / "vendor/sqlite/upstream.json").read_text(encoding="utf-8"))
    assert native.sqlite3_sourceid().decode() == provenance["source_id"]

    def execute(db, sql):
        rc = native.sqlite3_exec(db, sql.encode(), None, None, None)
        if rc:
            raise RuntimeError(f"SQLite {rc}: {native.sqlite3_errmsg(db).decode()}")

    observations = []
    for mode in ("NORMAL", "FULL"):
        with tempfile.TemporaryDirectory(prefix="pumadb-wal-\u03bb-") as folder:
            path = Path(folder) / "host.db"
            db = ctypes.c_void_p()
            assert native.sqlite3_open(str(path).encode(), ctypes.byref(db)) == 0
            try:
                execute(db, f"PRAGMA journal_mode=WAL; PRAGMA synchronous={mode};"
                        "CREATE TABLE t(id INTEGER PRIMARY KEY, value TEXT);"
                        "CREATE INDEX ix ON t(value); INSERT INTO t VALUES(1,'committed');"
                        "BEGIN IMMEDIATE; INSERT INTO t VALUES(2,'pending');")
                reader = subprocess.run([str(shell), str(path), "SELECT count(*) FROM t"],
                                        text=True, capture_output=True)
                assert reader.returncode == 0, (reader.returncode, reader.stdout, reader.stderr)
                assert reader.stdout.strip() == "1", reader
                writer = subprocess.run([str(shell), str(path), "BEGIN IMMEDIATE"], text=True, capture_output=True)
                assert writer.returncode != 0 and "database is locked" in writer.stderr, writer
                execute(db, "COMMIT")
                reader = subprocess.run([str(shell), str(path),
                    "SELECT count(*) FROM t; PRAGMA wal_checkpoint(TRUNCATE); PRAGMA integrity_check;"],
                    text=True, capture_output=True, check=True)
                assert reader.stdout.splitlines() == ["2", "0|0|0", "ok"], reader
                observations.append({"mode": mode, "concurrentReader": "snapshot preserved",
                                     "crossProcessWriter": "busy", "checkpoint": [0, 0, 0],
                                     "integrity": "ok", "unicodePath": True})
            finally:
                assert native.sqlite3_close(db) == 0
    report = {"scope": "native SQLite host-access smoke; not PumaDB Windows WAL qualification",
              "sourceId": provenance["source_id"],
              "nativeSha256": hashlib.sha256(library.read_bytes()).hexdigest(), "observations": observations}
    target = ROOT / "artifacts/windows/verification/native-wal.json"
    target.parent.mkdir(parents=True, exist_ok=True)
    target.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(report, indent=2))


if __name__ == "__main__":
    main()
