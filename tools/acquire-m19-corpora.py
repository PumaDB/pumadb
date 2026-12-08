#!/usr/bin/env python3
"""Acquire and verify the public M19 corpora without modifying imported fixtures."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import subprocess
import urllib.request

ROOT = Path(__file__).resolve().parents[1]
BASE = ROOT / "artifacts/m19-implementation"
STATE = ROOT / "tests/PumaDB.SqliteParityTests/UpstreamM19"
SLT_REVISION = "db57eba95d7c412bb413da5480c8be24109a8faf"
SLT_CURRENT = "ab599cbdd0976a63c5cfc7755588f716a7621f27"


def sha(path, algorithm="sha256"):
    h = hashlib.new(algorithm)
    with path.open("rb") as stream:
        for data in iter(lambda: stream.read(1024 * 1024), b""):
            h.update(data)
    return h.hexdigest()


def fossil_files(manifest):
    rows = []
    for line in manifest.decode().splitlines():
        if line.startswith("F "):
            _, name, content_hash, *_ = line.split()
            if "\\" in name or Path(name).is_absolute() or ".." in Path(name).parts:
                raise ValueError("Unexpected manifest path: " + name)
            rows.append((name, content_hash))
    return rows


def verify(path, fossil_hash):
    algorithm = "sha1" if len(fossil_hash) == 40 else "sha3_256"
    if sha(path, algorithm) != fossil_hash:
        raise ValueError("Fossil content mismatch: " + str(path))


def acquire_test_dbs(check):
    manifest_path = ROOT / "tests/PumaDB.SqliteParityTests/UpstreamAudit/test-dbs.manifest"
    manifest = manifest_path.read_bytes()
    snapshot = hashlib.sha3_256(manifest).hexdigest()
    destination = BASE / "corpora/test-dbs" / snapshot
    records = []
    # Download the small RBU scripts too: they document fixture creation and
    # remain excluded from engine execution, not silently missing from the pin.
    for name, content_hash in fossil_files(manifest):
        path = destination / name
        url = "https://sqlite.org/test-dbs/raw/" + content_hash
        if not path.exists() and not check:
            path.parent.mkdir(parents=True, exist_ok=True)
            temporary = path.with_name(path.name + ".download")
            with urllib.request.urlopen(url, timeout=60) as response, temporary.open("wb") as output:
                if "html" in response.headers.get("Content-Type", "").lower():
                    raise ValueError("HTML is not a corpus payload: " + url)
                for data in iter(lambda: response.read(1024 * 1024), b""):
                    output.write(data)
            verify(temporary, content_hash)
            temporary.replace(path)
        verify(path, content_hash)
        records.append(dict(path=name, fossilHash=content_hash, sha256=sha(path), bytes=path.stat().st_size,
                            executionScope="excluded-rbu" if name.startswith("rbu/") else "requires-case-review"))
        print("verified test-dbs/" + name, flush=True)
    return dict(snapshot=snapshot, manifestSha256=hashlib.sha256(manifest).hexdigest(),
                root=destination.relative_to(ROOT).as_posix(), files=records)


def acquire_slt(check):
    client = BASE / "tools/fossil"
    repository = BASE / "acquisition/sqllogictest.fossil"
    env = os.environ | {"FOSSIL_HOME": str(BASE / "fossil-config")}
    def run(*args):
        return subprocess.check_output([str(client), *args, "--repository", str(repository)], env=env)
    if not repository.exists():
        raise ValueError("Clone https://sqlite.org/sqllogictest with the official Fossil client first")
    recorded = run("artifact", SLT_REVISION)
    expected = json.loads((ROOT / "tests/PumaDB.SqliteParityTests/Upstream/sources.json").read_text())["sqllogictest"]["manifestSha256"]
    if hashlib.sha256(recorded).hexdigest() != expected:
        raise ValueError("Recorded SLT manifest differs from original provenance")
    current = run("artifact", SLT_CURRENT)
    records = []
    for label, revision, manifest in (("imported", SLT_REVISION, recorded), ("current", SLT_CURRENT, current)):
        algorithm = "sha1" if len(revision) == 40 else "sha3_256"
        if hashlib.new(algorithm, manifest).hexdigest() != revision:
            raise ValueError("SLT check-in identity mismatch")
        destination = BASE / "corpora/sqllogictest" / revision
        if not check:
            destination.mkdir(parents=True, exist_ok=True)
            (destination / "manifest").write_bytes(manifest)
        elif (destination / "manifest").read_bytes() != manifest:
            raise ValueError("SLT manifest changed")
        files = []
        for name, content_hash in fossil_files(manifest):
            path = destination / name
            if not path.exists() and not check:
                path.parent.mkdir(parents=True, exist_ok=True)
                run("artifact", content_hash, str(path))
            verify(path, content_hash)
            files.append(dict(path=name, fossilHash=content_hash, sha256=sha(path), bytes=path.stat().st_size))
        records.append(dict(label=label, revision=revision, manifestSha256=hashlib.sha256(manifest).hexdigest(),
                            root=destination.relative_to(ROOT).as_posix(), files=files))
        print(f"verified SLT {label}: {revision}, {len(files)} files", flush=True)
    return records


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("corpus", choices=("slt", "test-dbs"))
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    report = acquire_slt(args.check) if args.corpus == "slt" else acquire_test_dbs(args.check)
    output = STATE / (args.corpus + "-sources.json")
    text = json.dumps(report, indent=2) + "\n"
    if args.check:
        if output.read_text() != text:
            raise ValueError("Acquisition receipt drift: " + str(output))
    else:
        output.parent.mkdir(parents=True, exist_ok=True)
        output.write_text(text)


if __name__ == "__main__":
    main()
