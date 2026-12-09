"""Restore the frozen M19 evidence consumed by release qualification."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import tarfile
import tempfile
import urllib.request

from release_packages import ROOT, check, digest

QUALIFICATION = ROOT / "tests/PumaDB.SqliteParityTests/Qualification"
ARCHIVES = {
    "m21-audit-inputs-v1.tar.gz": "9f088581fb49efa7da0fa6a17b85d55db3db01944b9038ba1e0208be65f28ffd",
    "audit-inputs-v2-overlay.tar.gz": "f6ee9b7fb34941d5b15d3b9221624913cd0814a103e9099c68177c541a92e3f5",
}


def verified_archives(directory, mirror):
    directory.mkdir(parents=True, exist_ok=True)
    paths = []
    for name, expected in ARCHIVES.items():
        path = directory / name
        if not path.exists() and mirror:
            check(mirror.startswith("https://"), "Use an HTTPS input mirror")
            with tempfile.TemporaryDirectory(dir=directory) as work:
                candidate = Path(work) / name
                with urllib.request.urlopen(mirror.rstrip("/") + "/" + name, timeout=120) as response, candidate.open("wb") as out:
                    shutil.copyfileobj(response, out, 1024 * 1024)
                check(digest(candidate) == expected, f"{name}: downloaded SHA-256 mismatch, expected {expected}")
                os.replace(candidate, path)
        check(path.is_file(), f"Missing release input {path}. Supply --inputs or --input-url (SHA-256 {expected}).")
        check(digest(path) == expected, f"{path}: archive SHA-256 mismatch, expected {expected}")
        paths.append(path)
    return paths


def restore(inputs, mirror=None, evidence_tree=None):
    manifest = QUALIFICATION / "audit-inputs.json"
    files = json.loads(manifest.read_text())["files"]
    missing = {}
    for name, item in files.items():
        dest = ROOT / name
        check(dest.resolve().is_relative_to(ROOT) and Path(name).parts[0] in ("artifacts", "benchmarks"), f"Invalid fixture path: {name}")
        if dest.exists():
            check(dest.is_file() and dest.stat().st_size == item["bytes"] and digest(dest) == item["sha256"],
                  f"Existing fixture {name}: expected {item['bytes']} bytes, SHA-256 {item['sha256']}")
            continue
        origin = evidence_tree / name if evidence_tree else None
        if origin and origin.is_file():
            check(origin.stat().st_size == item["bytes"] and digest(origin) == item["sha256"], f"Historical fixture mismatch: {origin}")
            dest.parent.mkdir(parents=True, exist_ok=True)
            # These exact files are read-only inputs to the audits. Live test output uses fresh paths.
            try:
                os.link(origin, dest)
            except OSError:
                with tempfile.TemporaryDirectory(dir=dest.parent) as work:
                    copy = Path(work) / "copy"
                    shutil.copyfile(origin, copy)
                    check(digest(copy) == item["sha256"], f"Copied fixture mismatch: {name}")
                    os.replace(copy, dest)
        else:
            missing[name] = item
    if missing:
        archives = verified_archives(inputs, mirror)
        space = shutil.disk_usage(ROOT)
        required = sum(f["bytes"] for f in missing.values())
        check(space.free - required > space.total * .20, f"Restoring {required} bytes would breach the 20% disk reserve")
        for archive in archives:
            with tarfile.open(archive, "r|gz") as members:
                for member in members:
                    item = missing.get(member.name)
                    if item is None:
                        continue
                    check(member.isfile() and member.size == item["bytes"], f"{archive.name}: invalid member {member.name}")
                    dest = ROOT / member.name
                    dest.parent.mkdir(parents=True, exist_ok=True)
                    with tempfile.TemporaryDirectory(dir=dest.parent) as work:
                        pending = Path(work) / "fixture"
                        hasher = hashlib.sha256()
                        with members.extractfile(member) as source, pending.open("wb") as output:
                            while chunk := source.read(1024 * 1024):
                                output.write(chunk)
                                hasher.update(chunk)
                        check(hasher.hexdigest() == item["sha256"], f"{archive.name}: fixture SHA-256 mismatch: {member.name}")
                        os.replace(pending, dest)
                    del missing[member.name]
        check(not missing, "Missing required fixture(s): " + ", ".join(missing))
    result = {"manifestSha256": digest(manifest), "files": len(files), "bytes": sum(x["bytes"] for x in files.values())}
    print(f"Verified {result['files']} historical inputs ({result['bytes']} bytes)", flush=True)
    return result


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--inputs", type=Path, default=ROOT / "artifacts/release/inputs")
    parser.add_argument("--input-url")
    parser.add_argument("--evidence-tree", type=Path)
    args = parser.parse_args()
    restore(args.inputs, args.input_url, args.evidence_tree)
