#!/usr/bin/env python3
"""Export M20 receipts and raw measurements with hashes, without build trees or traces."""
import argparse
from datetime import datetime, timezone
import hashlib
import json
from pathlib import Path
import shutil
import tarfile

ROOT = Path(__file__).resolve().parents[1]


def sha(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--host", choices=("windows", "linux"), required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    output = args.output.resolve()
    assert not output.exists(), output
    assert shutil.disk_usage(ROOT).free / shutil.disk_usage(ROOT).total > .22
    paths = set()
    for path in (ROOT / "artifacts/m20-completion").rglob("*"):
        if not path.is_file():
            continue
        parts = path.relative_to(ROOT / "artifacts/m20-completion").parts
        # Preserve the complete test output, including failed provisional runs.
        # Deployment receipts already hash binaries; copying publish/cache trees
        # adds no execution evidence and needlessly spends the disk reserve.
        if {"bin", "obj", "payload", "pack-cache", "feed-v2", "packages", "consumer",
            "private-packages", "trimmed", "single-file", "aot"}.intersection(parts):
            continue
        if parts[0].startswith(("provider-controls", "engine-before")) and path.name != "provenance.json":
            continue
        if path.suffix in (".json", ".trx", ".log", ".txt"):
            paths.add(path)
    paths.update((ROOT / "benchmarks/results").glob(f"m20-completion-{args.host}*.json"))
    paths.update((ROOT / "docs/performance").glob(f"performance-m20-completion-{args.host}*.md"))
    for pattern in (f"artifacts/performance/m20-completion-{args.host}*/provenance.json",
                    f"artifacts/performance/m20-completion-{args.host}*.log",
                    "artifacts/native/provider-matched/*.json", "source-manifest*.json", "source-overlay*.json"):
        paths.update(ROOT.glob(pattern))
    source_manifest = ROOT / "source-manifest.json"
    frozen = json.loads(source_manifest.read_text())
    changes = []
    for name, digest in frozen["files"].items():
        actual = sha(ROOT / name)
        if actual != digest:
            changes.append(dict(path=name, before=digest, after=actual))
    assert all(item["path"] == "tools/PumaDB.ProviderReference/CallbackGenerator.cs" for item in changes), changes
    manifest = dict(host=args.host, createdUtc=datetime.now(timezone.utc).isoformat(), sourceRoot=str(ROOT),
                    freeFraction=shutil.disk_usage(ROOT).free / shutil.disk_usage(ROOT).total,
                    sourceAudit=dict(manifestSha256=sha(source_manifest), checked=len(frozen["files"]), changes=changes,
                                     reason="Generator normalizes host WriteLine output to LF; committed generated provider bytes unchanged."),
                    files={p.relative_to(ROOT).as_posix(): dict(bytes=p.stat().st_size, sha256=sha(p)) for p in sorted(paths)})
    sidecar = output.with_suffix(".manifest.json")
    assert not sidecar.exists(), sidecar
    sidecar.write_text(json.dumps(manifest, indent=2) + "\n")
    with tarfile.open(output, "w:gz") as archive:
        archive.add(sidecar, arcname="evidence-manifest.json")
        for path in sorted(paths):
            archive.add(path, arcname=path.relative_to(ROOT).as_posix())
    print(json.dumps(dict(path=str(output), bytes=output.stat().st_size, sha256=sha(output),
                          files=len(paths), freeFraction=manifest["freeFraction"])))


if __name__ == "__main__":
    main()
