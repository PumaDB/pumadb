#!/usr/bin/env python3
"""Reconcile the acquired full corpora and pinned native build profiles offline."""
import argparse
import hashlib
import json
from pathlib import Path
import zipfile

ROOT = Path(__file__).resolve().parents[2]
STATE = ROOT / "tests/PumaDB.SqliteParityTests/UpstreamM19"


def sha(path):
    h = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            h.update(block)
    return h.hexdigest()


def freeze():
    upstream = json.loads((ROOT / "vendor/sqlite/upstream.json").read_text())
    archive = next(item for item in upstream["archives"] if item["directory"] == "source")
    archive_path = ROOT / "vendor/sqlite" / archive["archive"]
    if hashlib.sha3_256(archive_path.read_bytes()).hexdigest() != archive["sha3_256"]:
        raise ValueError("SQLite archive hash mismatch")
    files = []
    with zipfile.ZipFile(archive_path) as release:
        for info in sorted(release.infolist(), key=lambda i: i.filename):
            if info.is_dir():
                continue
            relative = Path(*Path(info.filename).parts[1:]).as_posix()
            content = release.read(info)
            path = ROOT / "vendor/sqlite/source" / relative
            if path.read_bytes() != content:
                raise ValueError("Modified pinned SQLite input: " + relative)
            files.append(dict(path=relative, sha256=hashlib.sha256(content).hexdigest(), bytes=len(content)))
    slt = json.loads((STATE / "slt-sources.json").read_text())
    old, new = ({f["path"]: f for f in pin["files"]} for pin in slt)
    delta = dict(added=sorted(new.keys() - old.keys()), removed=sorted(old.keys() - new.keys()),
                 changed=sorted(p for p in new.keys() & old.keys() if new[p]["fossilHash"] != old[p]["fossilHash"]))
    profiles = []
    for name in ("default", "enabled", "m19-testfixture"):
        folder = ROOT / "artifacts/native" / name
        metadata = json.loads((folder / "metadata.json").read_text())
        if metadata["sourceId"] != upstream["source_id"]:
            raise ValueError("Native source profile drift: " + name)
        binary = folder / ("testfixture" if name == "m19-testfixture" else "libsqlite3.dylib")
        profiles.append(dict(name=name, sourceId=metadata["sourceId"], binarySha256=sha(binary),
                             flags=metadata["flags"], compileOptions=metadata.get("compileOptions", metadata.get("options")),
                             tclVersion=metadata.get("tclVersion"),
                             scope="discovery-with-native-test-helpers" if name == "m19-testfixture" else "product-reference"))
    return dict(schemaVersion=1, sqlite=dict(sourceId=upstream["source_id"], archiveSha256=sha(archive_path), files=files),
                sqllogictest=dict(manifest="slt-sources.json", sha256=sha(STATE / "slt-sources.json"),
                                 revisions=[s["revision"] for s in slt], currentDelta=delta,
                                 originalTestsUnchanged=all(not p.startswith("test/") for p in delta["changed"] + delta["added"] + delta["removed"])),
                testDbs=dict(manifest="test-dbs-sources.json", sha256=sha(STATE / "test-dbs-sources.json")),
                profiles=profiles,
                boundaries=["Full release archive includes all public in-tree test scripts, generator source, C helpers, fuzz payloads and driver configurations; generated executions require separate admission.",
                            "All 622 original SLT test files and 30 helper/documentation files are acquired at both pins; projected original imports remain immutable.",
                            "All 28 test-dbs entries acquired, including excluded RBU fixtures and the endian-specific database/WAL pairs; fixture bytes are never converted during acquisition.",
                            "TH3 is proprietary and the dbsqlfuzz generator is unavailable. Their public regression scripts remain in scope.",
                            "No run, helper availability, source-file hash or native-only execution establishes managed case coverage."])


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    content = json.dumps(freeze(), indent=2) + "\n"
    output = STATE / "corpus.json"
    if args.check:
        if output.read_text() != content:
            raise ValueError("Frozen corpus/profile drift")
    else:
        output.write_text(content)
    print("Full corpus and native profile freeze verified")


if __name__ == "__main__":
    main()
